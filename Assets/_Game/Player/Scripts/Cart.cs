using System;
using System.Collections.Generic;
using CaveTest;
using MineYourBusiness.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // One thing in the cart: an ore or a stack of cash, as numbers.
    internal struct CartLoad : INetworkSerializeByMemcpy, IEquatable<CartLoad>
    {
        public byte Kind;
        public int Seed, Dollars;
        public float Kg, Condition;

        internal CartLoad(SavedLoad load)
        {
            Kind = (byte)load.kind;
            Seed = load.seed;
            Dollars = load.dollars;
            Kg = load.kg;
            Condition = load.condition;
        }

        internal SavedLoad Saved => new() { kind = Kind, seed = Seed, dollars = Dollars, kg = Kg, condition = Condition };

        public bool Equals(CartLoad other) => Kind == other.Kind && Seed == other.Seed && Dollars == other.Dollars &&
                                              Kg == other.Kg && Condition == other.Condition;
    }

    // The mine cart from the shop. Whoever holds the right button on it pushes it, and it carries up to six ores or
    // stacks of cash. They are only data while they lie in it: every machine draws them itself, and taking one out
    // makes a new OreItem from the same numbers.
    //
    // It is ICargo, so CargoKeeper takes it along in the train and on the lift, a cart left in a cave is gone, and the
    // ore in it counts for the board. While somebody pushes, every machine places it in front of its own copy of that
    // player. Let go, it belongs to the host again: no real wheels, it stands where it is and falls when there is no floor.
    // The pivot is on the floor, the handle is at local -Z.
    //
    // The old shopping trolley of the lobby (Old) is the same thing with another look: DayManager.Trolley.cs keeps one, for
    // free. It holds more, one can run with it and tip it out with the left button, but it never leaves the lobby.
    [RequireComponent(typeof(NetworkObject), typeof(Rigidbody), typeof(NetworkTransform))]
    public sealed class Cart : NetworkBehaviour, ICargo, IInteractable, IOreInfo, ICashMark
    {
        private const int SmallRoom = 6, OldRoom = 25;
        private const ulong Free = ulong.MaxValue;
        internal const float Ahead = 1.56f;                     // metres from the pusher to the middle of the cart
        private const float Closest = .8f;
        private const float Axle = .28f, BoxHeight = .6f;       // of the wheels, and the middle of the box that must fit
        private const float FloorBelow = .5f, HeaviestKg = 60f, OldHeaviestKg = 120f;
        private const float TipEvery = .22f, TipDelay = .3f, TipAngle = 20f, TipBack = .4f, TipHeight = 1.05f, TipSpeed = 1.2f;
        private const float RattleEvery = 1.1f, RattleRadius = 7f;
        private static readonly Vector3 Box = new(.38f, .2f, .58f);
        private static readonly RaycastHit[] Hits = new RaycastHit[24];
        private static readonly List<Cart> All = new();
        private const float PourReach = 1.5f, PourAside = 40f, PourFrom = 1.15f;
        private const float DropTime = .22f, DropFrom = .5f;

        [SerializeField] private OreItem itemPrefab;
        [SerializeField] private Transform basin;               // the raised floor in the basin
        [SerializeField] private Transform leftGrip, rightGrip;

        private readonly NetworkVariable<ulong> pusher = new(Free);
        private readonly NetworkVariable<ulong> lastPusher = new(Free);
        private readonly NetworkVariable<bool> old = new();
        private readonly NetworkVariable<bool> tipping = new();
        private NetworkList<CartLoad> loads;
        private readonly List<GameObject> drawn = new();
        private readonly List<Mesh> meshes = new();
        private Collider[] solids;
        private BoxCollider mouth;                              // the trigger over the basin
        private Rigidbody body;
        private PlayerCarry hands;
        private CharacterController walker;
        private Vector3 startPosition, rattledAt;
        private Quaternion startRotation;
        private float swing = 1f, fall;
        private Transform look;                                 // of the old trolley
        private float tilt, tipAt, shutUntil;
        private Transform dropping;                             // the newest thing in it, still on its way down
        private Vector3 dropTo;
        private float dropAge;

        public int Count => loads.Count;
        public bool Old => old.Value;
        public int Room => Old ? OldRoom : SmallRoom;
        internal bool Tipping => tipping.Value;
        internal string Called => Old ? "old trolley" : "cart";
        public bool IsCarried => pusher.Value != Free;
        public ulong LastCarrierId => lastPusher.Value;
        public int OreTypeId => 0;
        internal string Load => Count + "/" + Room;
        internal Vector3 Grip(float side) => (side < 0f ? leftGrip : rightGrip).position;
        internal float PushSpeed => Old ? Mathf.Lerp(1f, .8f, WeightKg / OldHeaviestKg) : Mathf.Lerp(.85f, .6f, WeightKg / HeaviestKg);

        public float WeightKg
        {
            get
            {
                float kg = 0f;
                for (int i = 0; i < loads.Count; i++) kg += loads[i].Kg;
                return kg;
            }
        }

        public int Value
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < loads.Count; i++)
                    if (loads[i].Dollars == 0) sum += OreCatalog.Main.ValueOf(loads[i].Kind, loads[i].Kg, loads[i].Condition);
                return sum;
            }
        }

        public int Dollars
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < loads.Count; i++) sum += loads[i].Dollars;
                return sum;
            }
        }

        // Money that lies in it is on the map too. Hidden with everything the crew is not with right now (CargoKeeper).
        Vector3 ICashMark.Point => transform.position;
        bool ICashMark.Shown => IsSpawned && Dollars > 0 && Array.Exists(solids, s => s && s.enabled);

        bool IOreInfo.HasInfo => IsSpawned && Count > 0;
        float IOreInfo.Condition => 1f;
        Vector3 IOreInfo.LabelPoint => transform.position + Vector3.up * (Old ? 1.3f : 1.15f);

        private void Awake()
        {
            loads = new NetworkList<CartLoad>();
            body = GetComponent<Rigidbody>();
            solids = Array.FindAll(GetComponentsInChildren<Collider>(), c => !c.isTrigger);
            mouth = Array.Find(GetComponents<BoxCollider>(), c => c.isTrigger);
        }

        public override void OnNetworkSpawn()
        {
            body.constraints = RigidbodyConstraints.FreezeAll;
            body.useGravity = false;
            body.isKinematic = !IsServer;
            fall = 0f;
            if (Old) Dress();
            pusher.OnValueChanged += Changed;
            loads.OnListChanged += Filled;
            Changed(Free, pusher.Value);
            Draw();
            OreHologram.Ensure();
            All.Add(this);
            CashMarks.Add(this);
        }

        public override void OnNetworkDespawn()
        {
            pusher.OnValueChanged -= Changed;
            loads.OnListChanged -= Filled;
            All.Remove(this);
            CashMarks.Remove(this);
            Detach();
            Clean();
        }

        public override void OnDestroy()
        {
            Clean();
            base.OnDestroy();
        }

        // ---------- the hands ----------

        // On a full cart the handle pushes and the basin gives something back. An empty one can be pushed anywhere.
        internal bool TakesOut(IInteractable spot) => Count > 0 && spot is not CartHandle;

        public void ServerInteract(ulong clientId) => ServerUse(clientId, Count > 0);

        internal void ServerUse(ulong clientId, bool takeOut)
        {
            if (!IsServer || !IsSpawned || IsCarried || Old && !AtHome || !NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) ||
                !client.PlayerObject || !client.PlayerObject.TryGetComponent<PlayerCarry>(out var player) || player.Loose) return;
            if (takeOut)
            {
                TakeOut(player);
                return;
            }
            // Both hands are needed on the handle.
            if (player.Left != null) return;
            lastPusher.Value = clientId;
            body.isKinematic = true;
            fall = 0f;
            rattledAt = transform.position;
            pusher.Value = player.NetworkObjectId;
        }

        internal void ServerLetGo()
        {
            if (!IsServer || !IsSpawned || !IsCarried) return;
            tipping.Value = false;
            pusher.Value = Free;
            body.isKinematic = false;
        }

        internal bool ServerLoad(OreItem item)
        {
            if (!IsServer || !IsSpawned || Count >= Room || !item || !item.IsSpawned || item.Heavy || item.Broken) return false;
            loads.Add(item.Pack());
            item.ServerConsume();
            return true;
        }

        // ---------- a backpack poured out over it ----------

        // The cart in front of who stands there and looks that way, full or not. Whoever pours stands a step away from it,
        // so what counts is that its basin is ahead and within reach, not that the ore would fall exactly into it.
        internal static Cart Before(Vector3 feet, Vector3 ahead)
        {
            Cart best = null;
            float near = PourReach;
            foreach (var cart in All)
            {
                if (!cart || !cart.mouth || Mathf.Abs(cart.transform.position.y - feet.y) > .6f) continue;
                var box = cart.mouth;
                var at = cart.transform.InverseTransformPoint(feet + ahead * .95f);
                at.x = Mathf.Clamp(at.x, box.center.x - box.size.x * .4f, box.center.x + box.size.x * .4f);
                at.z = Mathf.Clamp(at.z, box.center.z - box.size.z * .4f, box.center.z + box.size.z * .4f);
                at.y = box.center.y;
                at = cart.transform.TransformPoint(at);
                var way = Vector3.ProjectOnPlane(at - feet, Vector3.up);
                if (way.magnitude > near || Vector3.Angle(way, ahead) > PourAside || cart.Behind(feet + Vector3.up * PourFrom, at)) continue;
                near = way.magnitude;
                best = cart;
            }
            return best;
        }

        // A wall or a post stands in between.
        private bool Behind(Vector3 from, Vector3 to)
        {
            int count = Physics.RaycastNonAlloc(from, (to - from).normalized, Hits, Vector3.Distance(from, to), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (Solid(Hits[i].collider)) return true;
            return false;
        }

        // Host: one thing straight out of the backpack. It never becomes a loose ore on the way, so it can't miss.
        internal bool ServerPour(CartLoad load)
        {
            if (!IsServer || !IsSpawned || Count >= Room || tipping.Value || Time.time < shutUntil) return false;
            loads.Add(load);
            return true;
        }

        // Host: for the saved game, and out of it.
        internal void ServerTake(List<SavedLoad> into)
        {
            for (int i = 0; i < loads.Count; i++) into.Add(loads[i].Saved);
        }

        internal void ServerFill(List<SavedLoad> from)
        {
            foreach (var load in from) loads.Add(new CartLoad(load));
        }

        // Ore thrown or dropped into the basin stays in it.
        private void OnTriggerEnter(Collider other)
        {
            // What has just been tipped out must not jump back in.
            if (!IsSpawned || !IsServer || tipping.Value || Time.time < shutUntil) return;
            var item = other.GetComponentInParent<OreItem>();
            if (item && !item.IsCarried) ServerLoad(item);
        }

        private void TakeOut(PlayerCarry player)
        {
            if (Count == 0 || !itemPrefab) return;
            int last = loads.Count - 1;
            var item = Instantiate(itemPrefab, player.WorldGrip, player.transform.rotation);
            item.ServerUnpack(loads[last]);
            item.NetworkObject.Spawn(true);
            item.SetCarrier(player);
            loads.RemoveAt(last);
        }

        private void Changed(ulong before, ulong now)
        {
            Detach();
            if (now == Free) return;
            startPosition = transform.position;
            startRotation = transform.rotation;
            swing = 0f;
            Resolve();
        }

        private void Detach()
        {
            if (hands && hands.Cart == this) hands.Cart = null;
            Avoid(false);
            hands = null;
            walker = null;
        }

        // On a late join the cart can arrive before its pusher.
        private void Resolve()
        {
            if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(pusher.Value, out var player) || !player.TryGetComponent(out hands)) return;
            hands.Cart = this;
            hands.GetComponent<Pickaxe>().Stow();
            walker = hands.GetComponent<CharacterController>();
            Avoid(true);
        }

        private void Avoid(bool ignore)
        {
            if (!walker || !walker.enabled) return;
            foreach (var solid in solids)
                if (solid && solid.enabled) Physics.IgnoreCollision(solid, walker, ignore);
        }

        // ---------- the way ----------

        private void LateUpdate()
        {
            if (!IsSpawned || !IsCarried) return;
            if (!hands) Resolve();
            if (!hands) return;
            var feet = hands.transform.position;
            var ahead = hands.transform.forward;
            float far = Reach(feet, ahead);
            Stand(feet + ahead * far, ahead, feet.y, out var position, out var rotation);
            if (swing < 1f)
            {
                // Seized from another side it swings round into place instead of jumping there.
                swing = Mathf.MoveTowards(swing, 1f, Time.deltaTime / .3f);
                float t = Mathf.SmoothStep(0f, 1f, swing);
                position = Vector3.Lerp(startPosition, position, t);
                rotation = Quaternion.Slerp(startRotation, rotation, t);
            }
            transform.SetPositionAndRotation(position, rotation);
            if (!IsServer || Vector3.ProjectOnPlane(position - rattledAt, Vector3.up).magnitude < RattleEvery) return;
            rattledAt = position;
            GameEvents.RaiseNoiseMade(new NoiseInfo
            {
                Kind = NoiseKind.CrystalDrag, Position = position, Radius = RattleRadius, SourceClientId = lastPusher.Value
            });
        }

        // How far ahead the cart fits: up to a wall, never into it.
        private float Reach(Vector3 feet, Vector3 ahead)
        {
            Stand(feet + ahead * Ahead, ahead, feet.y, out var target, out var rotation);
            var from = feet + Vector3.up * BoxHeight;
            var way = target + Vector3.up * BoxHeight - from;
            if (!Blocked(from, rotation, way, out var hit)) return Ahead;
            return Mathf.Clamp(hit.distance / way.magnitude * Ahead - .02f, Closest, Ahead);
        }

        // Takes the part out of a movement that would push the cart into a wall.
        internal Vector3 Clear(Vector3 velocity, float dt)
        {
            for (int i = 0; i < 2; i++)
            {
                var step = velocity * dt;
                if (step.sqrMagnitude < 1e-10f) return velocity;
                var way = step + step.normalized * .04f;
                if (!Blocked(transform.position + Vector3.up * BoxHeight, transform.rotation, way, out var hit)) return velocity;
                var wall = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
                if (Vector3.Dot(velocity, wall) >= 0f) return velocity;
                velocity = Vector3.ProjectOnPlane(velocity, wall);
            }
            return Vector3.zero;
        }

        private bool Blocked(Vector3 from, Quaternion rotation, Vector3 way, out RaycastHit nearest)
        {
            nearest = default;
            float length = way.magnitude;
            if (length < 1e-5f) return false;
            int count = Physics.BoxCastNonAlloc(from, Box, way / length, Hits, rotation, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                // Distance 0: the box already touches it at the start. A slope is no wall.
                if (Hits[i].distance <= 0f || Hits[i].normal.y > FloorBelow || !Solid(Hits[i].collider)) continue;
                if (found && Hits[i].distance >= nearest.distance) continue;
                nearest = Hits[i];
                found = true;
            }
            return found;
        }

        // Players and loose ore do not stop a cart.
        private bool Solid(Collider other) => other is not CharacterController && !other.transform.IsChildOf(transform) &&
                                              !(other.attachedRigidbody && other.attachedRigidbody.GetComponent<OreItem>());

        // On its wheels on the floor at that place. False when there is no floor below.
        private bool Stand(Vector3 at, Vector3 ahead, float level, out Vector3 position, out Quaternion rotation)
        {
            ahead = Vector3.ProjectOnPlane(ahead, Vector3.up).normalized;
            if (ahead == Vector3.zero) ahead = Vector3.forward;
            at.y = level;
            bool front = Floor(at + ahead * Axle, out float high), back = Floor(at - ahead * Axle, out float low);
            if (!front) high = back ? low : level;
            if (!back) low = high;
            position = new Vector3(at.x, (high + low) * .5f, at.z);
            float slope = Mathf.Clamp(Mathf.Atan2(high - low, 2f * Axle) * Mathf.Rad2Deg, -38f, 38f);
            rotation = Quaternion.LookRotation(ahead) * Quaternion.Euler(-slope, 0f, 0f);
            return front || back;
        }

        private bool Floor(Vector3 at, out float height)
        {
            const float above = .9f;
            height = float.NegativeInfinity;
            int count = Physics.RaycastNonAlloc(at + Vector3.up * above, Vector3.down, Hits, above + 1.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (Hits[i].point.y > height && Solid(Hits[i].collider)) height = Hits[i].point.y;
            return !float.IsNegativeInfinity(height);
        }

        // Kinematic means that somebody pushes it or that CargoKeeper holds it still.
        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || IsCarried || body.isKinematic) return;
            var here = transform.position;
            bool floor = Stand(here, transform.forward, here.y, out var position, out var rotation);
            if (floor && here.y - position.y < .02f && fall <= 0f)
            {
                if ((position - here).sqrMagnitude > .000004f || Quaternion.Angle(rotation, transform.rotation) > .5f)
                    transform.SetPositionAndRotation(position, Quaternion.RotateTowards(transform.rotation, rotation, 180f * Time.fixedDeltaTime));
                return;
            }
            fall += 9.81f * Time.fixedDeltaTime;
            float y = here.y - fall * Time.fixedDeltaTime;
            if (floor && y <= position.y)
            {
                y = position.y;
                if (fall > 1.5f)
                    GameEvents.RaiseNoiseMade(new NoiseInfo
                    {
                        Kind = NoiseKind.ItemDrop, Position = position, Radius = Mathf.Clamp(fall * 2.5f, 5f, 18f), SourceClientId = LastCarrierId
                    });
                fall = 0f;
            }
            transform.position = new Vector3(here.x, y, here.z);
            if (Old)
            {
                if (LooseKeeper.World && LooseKeeper.World.Fallen(transform.position)) ServerGoHome();
            }
            else if (y < -200f && !(GameServices.Day is DayManager day && day.ServerRescue(this))) NetworkObject.Despawn();
        }

        public void ServerTeleport(Vector3 position)
        {
            if (!IsServer || !IsSpawned) return;
            ServerLetGo();
            fall = 0f;
            GetComponent<NetworkTransform>().Teleport(position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), transform.localScale);
        }

        public void ServerConsume()
        {
            if (IsServer && IsSpawned) NetworkObject.Despawn();
        }

        // ---------- the old trolley ----------

        // Host, between Instantiate and Spawn.
        internal void ServerMakeOld() => old.Value = true;

        // The lobby stands here and the crew is in it, or is just getting on the train. Without a day (test scenes) always.
        private static bool AtHome => GameServices.Day is not DayManager day ||
                                      (day.CrewInLobby || day.Stage == TrainStage.Boarding) && GameServices.World is { Ready: true, CaveReady: false };

        // The prefab is the cart of the shop: its look goes, the handle and the wheels stay where the hands and the floor expect them.
        private void Dress()
        {
            if (look) return;
            foreach (var part in GetComponentsInChildren<MeshRenderer>(true)) part.enabled = false;
            look = new GameObject("Old trolley").transform;
            look.SetParent(transform, false);
            look.gameObject.AddComponent<MeshFilter>().sharedMesh = ShopTrolley.Shape;
            look.gameObject.AddComponent<MeshRenderer>().sharedMaterial = Props.mat;
            basin.SetParent(look, false);
            basin.localPosition = new Vector3(0f, ShopTrolley.Bottom + .012f, 0f);
            // They go up with the handle when it is tipped.
            leftGrip.SetParent(look, true);
            rightGrip.SetParent(look, true);
            foreach (var box in GetComponents<BoxCollider>())
            {
                float width = box.isTrigger ? .56f : .7f, length = ShopTrolley.Front - ShopTrolley.Back;
                float low = box.isTrigger ? ShopTrolley.Rim + .02f : .06f, high = box.isTrigger ? ShopTrolley.Rim + .34f : ShopTrolley.Rim + .02f;
                box.center = new Vector3(0f, (low + high) * .5f, (ShopTrolley.Front + ShopTrolley.Back) * .5f);
                box.size = new Vector3(width, high - low, length - (box.isTrigger ? .14f : 0f));
            }
        }

        private void Update()
        {
            if (!IsSpawned) return;
            Drop();
            if (!Old) return;
            if (tipping.Value || tilt > 0f)
            {
                tilt = Mathf.MoveTowards(tilt, tipping.Value ? 1f : 0f, Time.deltaTime * 3.5f);
                // It rolls back a little under the hands, so the nose does not go into the counter in front of it.
                float t = Mathf.SmoothStep(0f, 1f, tilt);
                var turn = Quaternion.Euler(TipAngle * t, 0f, 0f);
                look.SetLocalPositionAndRotation(ShopTrolley.Axle - turn * ShopTrolley.Axle + Vector3.back * (TipBack * t), turn);
            }
            if (!IsServer) return;
            if (IsCarried && !AtHome) ServerLetGo();
            if (tipping.Value) Tip();
            // Before the doors shut: what stands in the train when it starts to move goes to the mine.
            if (GameServices.World is { Ready: true, CaveReady: false } world && GameServices.Train is { Stage: TrainStage.Waiting or TrainStage.Boarding or TrainStage.Closing } &&
                world.InTrain(transform.position + Vector3.up * .3f))
            {
                TurnedAwayRpc(transform.position + Vector3.up * 1.4f);
                ServerGoHome();
            }
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void TurnedAwayRpc(Vector3 at) => OrePopup.Show(at, "THE TROLLEY STAYS HERE", GameFont.Green, 2f);

        // Back to its place in the lobby, with everything in it.
        internal void ServerGoHome()
        {
            if (!IsServer || !IsSpawned || GameServices.World == null || !GameServices.World.GetLobbyPlace(LobbyPlaces.Trolley, out var place, out float yaw)) return;
            ServerLetGo();
            fall = 0f;
            GetComponent<NetworkTransform>().Teleport(place + Vector3.up * .05f, Quaternion.Euler(0f, yaw, 0f), transform.localScale);
        }

        // Host: whoever pushes it holds the left button down, or let it go.
        internal void ServerTip(bool on)
        {
            on &= Old && IsCarried;
            if (!IsServer || !IsSpawned || tipping.Value == on) return;
            tipping.Value = on;
            tipAt = Time.time + TipDelay;
            shutUntil = Time.time + .8f;
        }

        // One after another over the front edge, high enough for the intake of the boss.
        private void Tip()
        {
            if (Count == 0 || Time.time < tipAt || !itemPrefab) return;
            tipAt = Time.time + TipEvery;
            int last = loads.Count - 1;
            float radius = loads[last].Dollars > 0 ? .15f : OreCatalog.RadiusOf(loads[last].Kg);
            var from = transform.TransformPoint(0f, TipHeight + radius, 0f);
            var to = transform.TransformPoint(Count % 2 == 0 ? .1f : -.1f, TipHeight + radius, ShopTrolley.Front + .04f + radius);
            var way = to - from;
            // A wall right in front of it: nothing may end up behind that.
            int count = Physics.SphereCastNonAlloc(from, radius * .8f, way.normalized, Hits, way.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (Solid(Hits[i].collider)) return;
            var item = Instantiate(itemPrefab, to, transform.rotation);
            item.ServerUnpack(loads[last]);
            item.NetworkObject.Spawn(true);
            item.Throw(transform.forward * TipSpeed);
            loads.RemoveAt(last);
            shutUntil = Time.time + .8f;
        }

        // ---------- what lies in it ----------

        private void Filled(NetworkListEvent<CartLoad> change)
        {
            Draw();
            LocalSounds.Play(SoundId.OrePickup, transform.position + Vector3.up * .7f);
            if (change.Type != NetworkListEvent<CartLoad>.EventType.Add || drawn.Count == 0) return;
            dropping = drawn[drawn.Count - 1].transform;
            dropTo = dropping.localPosition;
            dropAge = 0f;
            Drop();
        }

        // What has just been put in falls the last bit to its place.
        private void Drop()
        {
            if (!dropping) return;
            dropAge += Time.deltaTime / DropTime;
            dropping.localPosition = dropTo + Vector3.up * (DropFrom * Mathf.Max(0f, 1f - dropAge * dropAge));
            if (dropAge >= 1f) dropping = null;
        }

        private void Draw()
        {
            Clean();
            if (!itemPrefab) return;
            var template = itemPrefab.Template;
            for (int i = 0; i < loads.Count; i++)
            {
                var load = loads[i];
                bool cash = load.Dollars > 0;
                Mesh mesh;
                Material[] paint;
                float size;
                if (cash)
                {
                    mesh = CashStack.Build(load.Dollars);
                    paint = CashStack.Materials(template);
                    size = .19f;
                }
                else
                {
                    float radius = OreCatalog.RadiusOf(load.Kg);
                    mesh = OreShapes.Build(OreCatalog.Main.Get(load.Kind).shape, load.Seed, radius, 1f - load.Condition);
                    paint = OreShapes.Materials(load.Kind, template);
                    size = radius;
                }
                meshes.Add(mesh);
                var thing = new GameObject("Load");
                thing.transform.SetParent(basin, false);
                // Two rows of three. A big piece is drawn smaller and nearer to the middle, so nothing pokes through the slanted walls.
                if (Old)
                {
                    // Three layers of two rows of four, a little untidy, and the last one on top in the middle.
                    const int perLayer = 8;
                    float small = Mathf.Min(1f, .125f / size), jolt = (load.Seed % 7 - 3) * .005f;
                    int layer = i / perLayer;
                    bool top = i == OldRoom - 1;
                    thing.transform.localScale = Vector3.one * small;
                    thing.transform.localPosition = new Vector3(top ? 0f : (i % 2 == 0 ? -1f : 1f) * (.11f + .02f * layer) + jolt, size * small + layer * .165f,
                        top ? 0f : (i % perLayer / 2 - 1.5f) * .22f + (layer % 2 == 0 ? .02f : -.02f) - jolt);
                    thing.transform.localRotation = Quaternion.Euler(0f, cash ? 90f : load.Seed % 360, 0f);
                    thing.AddComponent<MeshFilter>().sharedMesh = mesh;
                    thing.AddComponent<MeshRenderer>().sharedMaterials = paint;
                    drawn.Add(thing);
                    continue;
                }
                float fit = Mathf.Min(1f, (cash ? .16f : .2f) / size);
                thing.transform.localScale = Vector3.one * fit;
                float drawnSize = size * fit;
                float across = cash ? .13f : Mathf.Min(.15f, .29f - .78f * drawnSize), along = cash ? .29f : Mathf.Min(.29f, .455f - .7f * drawnSize);
                thing.transform.localPosition = new Vector3(i % 2 == 0 ? -across : across, cash ? Mathf.Max(.08f, CashStack.Height(load.Dollars) * .5f * fit) : drawnSize, (i / 2 - 1) * along);
                thing.transform.localRotation = Quaternion.Euler(0f, cash ? 90f : load.Seed % 360, 0f);
                thing.AddComponent<MeshFilter>().sharedMesh = mesh;
                thing.AddComponent<MeshRenderer>().sharedMaterials = paint;
                drawn.Add(thing);
            }
        }

        private void Clean()
        {
            foreach (var thing in drawn) if (thing) Destroy(thing);
            foreach (var mesh in meshes) if (mesh) Destroy(mesh);
            drawn.Clear();
            meshes.Clear();
        }
    }
}
