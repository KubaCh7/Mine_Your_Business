using System;
using System.Collections;
using System.Collections.Generic;
using CaveTest;
using MineYourBusiness.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The ore backpack. It is worn on the back, held in both hands (G) or stands open on the floor (Q). Whatever small ore
    // falls into it on the floor is swallowed by the dark inside, up to MiningSettings.packRoom. Held in the hands it is
    // tipped over with the left button and the ores tumble out one after another. On the floor the right button takes
    // out one.
    //
    // Like in the cart the ore in it is only numbers, so nothing falls out by itself or gets lost on a ride. It is
    // ICargo: CargoKeeper takes it along in the train and on the lift, one left in a cave is gone, and its ore counts
    // for the board. The prefab is built by Mine Your Business > Build Main scene, the look and the hull are made here.
    [DefaultExecutionOrder(60)]   // LateUpdate after the bodies and the arms are posed
    [RequireComponent(typeof(NetworkObject), typeof(Rigidbody), typeof(NetworkTransform))]
    [RequireComponent(typeof(NetworkRigidbody))]
    public sealed class Backpack : NetworkBehaviour, ICargo, IInteractable, IHandItem
    {
        private const ulong Free = ulong.MaxValue;
        private const float EmptyKg = 4f;
        private const float PourEvery = .35f, PourTilt = 118f, PourAhead = .95f, PourHeight = 1.15f, PourSpeed = .8f;
        private const float FallTime = .3f;

        [SerializeField] private MiningSettings settings;
        [SerializeField] private OreItem itemPrefab;

        private readonly NetworkVariable<ulong> carrierId = new(Free);
        private readonly NetworkVariable<bool> worn = new();
        private readonly NetworkVariable<bool> pouring = new();
        private NetworkList<CartLoad> loads;
        private Rigidbody body;
        private BoxCollider hull, mouth;
        private Transform visual;
        private PlayerCarry carrier;
        private CharacterController formerOwner;
        private readonly List<GameObject> hidden = new();   // what the wardrobe put on the same back
        private ulong lastCarrier = Free;
        private float tilt, pourAt, restoreAt;

        internal int Count => loads.Count;
        internal int Room => settings.packRoom;
        internal string Load => Count + "/" + Room;
        internal bool Worn => worn.Value;
        internal bool Pouring => pouring.Value;
        internal PlayerCarry Carrier => carrier;
        internal bool Drawn => visual && visual.gameObject.activeInHierarchy;

        // ICargo
        public bool IsCarried => carrierId.Value != Free;
        public ulong LastCarrierId => lastCarrier;
        public int OreTypeId => 0;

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
                for (int i = 0; i < loads.Count; i++) sum += OreCatalog.Main.ValueOf(loads[i].Kind, loads[i].Kg, loads[i].Condition);
                return sum;
            }
        }

        // IHandItem
        Transform IHandItem.Visual => visual;
        string IHandItem.ShortName => "BACKPACK";
        bool IHandItem.IsTool => false;
        bool IHandItem.OneHanded => false;
        Vector3 IHandItem.Size => new(BackpackModel.Wide, BackpackModel.Tall, BackpackModel.Deep);
        Vector3 IHandItem.Middle => new(0f, BackpackModel.Tall * .5f, 0f);
        void IHandItem.ShowInHand(bool on) { }

        private void Awake()
        {
            loads = new NetworkList<CartLoad>();
            body = GetComponent<Rigidbody>();
            body.mass = 25f;
            body.constraints = RigidbodyConstraints.FreezeRotation;   // it always stands with the hole at the top
            body.maxDepenetrationVelocity = 1.2f;
            hull = gameObject.AddComponent<BoxCollider>();
            hull.center = new Vector3(0f, BackpackModel.Tall * .5f, 0f);
            hull.size = new Vector3(BackpackModel.Wide + .06f, BackpackModel.Tall, BackpackModel.Deep + .06f);
            // Just over the rim, a little wider than the hole: a big ore touches it before it can balance on the edge.
            mouth = gameObject.AddComponent<BoxCollider>();
            mouth.isTrigger = true;
            mouth.center = new Vector3(0f, BackpackModel.Tall + .09f, 0f);
            mouth.size = new Vector3(BackpackModel.Wide, .18f, BackpackModel.Deep);
            visual = new GameObject("Visual").transform;
            visual.SetParent(transform, false);
        }

        public override void OnNetworkSpawn()
        {
            if (visual.childCount == 0) Part(visual, BackpackModel.Shape, Props.mat);
            carrierId.OnValueChanged += ChangeCarrier;
            worn.OnValueChanged += ChangePlace;
            Backpacks.Out++;
            if (IsServer) GameEvents.RunStarted += NewRun;
            Change();
        }

        public override void OnNetworkDespawn()
        {
            carrierId.OnValueChanged -= ChangeCarrier;
            worn.OnValueChanged -= ChangePlace;
            GameEvents.RunStarted -= NewRun;
            Backpacks.Out--;
            RestoreCollision();
            LeaveCarrier();
        }

        // Host: a new run starts with nothing.
        private void NewRun()
        {
            if (IsSpawned && IsServer) NetworkObject.Despawn();
        }

        private static Transform Part(Transform parent, Mesh mesh, params Material[] paint)
        {
            var part = new GameObject(mesh.name).transform;
            part.SetParent(parent, false);
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.gameObject.AddComponent<MeshRenderer>().sharedMaterials = paint;
            return part;
        }

        // ---------- back, hands, floor ----------

        // Host: onto the back of that player, or into the hands.
        internal void ServerGive(PlayerCarry player, bool onBack)
        {
            if (!IsServer || !IsSpawned) return;
            if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
            lastCarrier = player.OwnerClientId;
            pouring.Value = false;
            worn.Value = onBack;
            carrierId.Value = player.NetworkObjectId;
        }

        // Host: stands on its foot at that point, or falls onto it.
        internal void ServerRelease(Vector3 foot, float yaw)
        {
            if (!IsServer || !IsSpawned || !IsCarried) return;
            var turn = Quaternion.Euler(0f, yaw, 0f);
            pouring.Value = false;
            carrierId.Value = Free;      // first, or it would go into the hands for a moment
            worn.Value = false;
            body.isKinematic = false;
            body.position = foot;
            body.rotation = turn;
            GetComponent<NetworkTransform>().Teleport(foot, turn, transform.localScale);
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.WakeUp();
        }

        private void ChangeCarrier(ulong before, ulong now) => Change();

        // Both variables can change in one frame, in any order. Without a carrier the place says nothing.
        private void ChangePlace(bool before, bool now)
        {
            if (IsCarried) Change();
        }

        private void Change()
        {
            RestoreCollision();
            if (carrier && !IsCarried && carrier.IsOwner) formerOwner = carrier.GetComponent<CharacterController>();
            LeaveCarrier();
            hull.enabled = mouth.enabled = !IsCarried;
            if (IsServer) body.isKinematic = IsCarried;
            tilt = 0f;
            visual.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            visual.localScale = Vector3.one;
            visual.gameObject.SetActive(true);
            if (IsCarried)
            {
                Resolve();
                return;
            }
            if (!formerOwner || !formerOwner.enabled) return;
            Physics.IgnoreCollision(hull, formerOwner);
            restoreAt = Time.time + .5f;
        }

        private void LeaveCarrier()
        {
            foreach (var part in hidden) if (part) part.SetActive(true);
            hidden.Clear();
            if (!carrier) return;
            if (carrier.Pack == this) carrier.Pack = null;
            carrier.Detach(this);
            carrier = null;
        }

        // On a late join it can arrive before its carrier.
        private void Resolve()
        {
            if (carrier || !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(carrierId.Value, out var player) || !player.TryGetComponent(out carrier)) return;
            if (worn.Value) carrier.Pack = this;
            else carrier.Attach(this);
        }

        private void RestoreCollision()
        {
            if (formerOwner && formerOwner.enabled && hull.enabled) Physics.IgnoreCollision(hull, formerOwner, false);
            formerOwner = null;
        }

        private void Update()
        {
            if (!IsSpawned) return;
            if (IsCarried)
            {
                Resolve();
                if (!IsServer || !carrier) return;
                body.position = carrier.WorldGrip;
                if (pouring.Value) Pour();
                return;
            }
            if (formerOwner && Time.time >= restoreAt && !hull.bounds.Intersects(formerOwner.bounds)) RestoreCollision();
            // Kinematic: CargoKeeper holds it still.
            if (IsServer && !body.isKinematic && LooseKeeper.World && LooseKeeper.World.Fallen(transform.position)) NetworkObject.Despawn();
        }

        private void LateUpdate()
        {
            if (!IsSpawned || !IsCarried || !carrier) return;
            if (!worn.Value)
            {
                // The arms have just placed it. It tips away from the player around the hands at its sides.
                tilt = Mathf.MoveTowards(tilt, pouring.Value ? 1f : 0f, Time.deltaTime * 3.5f);
                if (tilt <= 0f) return;
                var middle = visual.TransformPoint(0f, BackpackModel.Tall * .5f, 0f);
                visual.RotateAround(middle, carrier.transform.right, PourTilt * Mathf.SmoothStep(0f, 1f, tilt));
                return;
            }
            var figure = carrier.GetComponent<PlayerMiner>();
            bool shown = figure && figure.Shown;
            if (visual.gameObject.activeSelf != shown) visual.gameObject.SetActive(shown);
            if (!shown) return;
            // One thing on the back is enough.
            foreach (var part in figure.Body.parts)
                if (part.gameObject.activeSelf && part.name.StartsWith("Back_", StringComparison.Ordinal))
                {
                    part.gameObject.SetActive(false);
                    hidden.Add(part.gameObject);
                }
            OnBack(figure.Body, figure.Body.pose.BackDepth);
        }

        // Also for the reflection in a mirror, which is a second body. The spine says how the body leans or lies.
        internal void OnBack(Miner miner, float depth)
        {
            var pose = miner.pose;
            var up = (pose.chest.position - pose.hips.position).normalized;
            var behind = Vector3.ProjectOnPlane(-miner.transform.forward, up);
            if (behind.sqrMagnitude < .001f) behind = Vector3.ProjectOnPlane(miner.transform.up, up);
            var turn = Quaternion.LookRotation(behind, up);
            var at = Vector3.Lerp(pose.hips.position, pose.chest.position, .85f) + turn * new Vector3(0f, -BackpackModel.Tall * .5f, depth + BackpackModel.Deep * .5f + .02f);
            visual.SetPositionAndRotation(at, turn);
            visual.localScale = Vector3.one;
        }

        // ---------- the ore ----------

        // With the right button on the floor: one ore comes out into the hand.
        public void ServerInteract(ulong clientId)
        {
            if (!IsServer || !IsSpawned || IsCarried || Count == 0 ||
                !NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) ||
                !client.PlayerObject || !client.PlayerObject.TryGetComponent<PlayerCarry>(out var player) || player.Loose) return;
            var item = Last(player.WorldGrip, player.transform.rotation);
            if (item) item.SetCarrier(player);
        }

        internal bool ServerLoad(OreItem item)
        {
            if (!IsServer || !IsSpawned || IsCarried || Count >= Room || !item || !item.IsSpawned || item.Heavy || item.Broken || item.Amount > 0) return false;
            var load = item.Pack();
            loads.Add(load);
            SwallowRpc(load, transform.InverseTransformPoint(item.IsCarried ? item.Carrier.WorldGrip : item.transform.position));
            item.ServerConsume();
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

        private void OnTriggerEnter(Collider other)
        {
            if (!IsSpawned || !IsServer) return;
            var item = other.GetComponentInParent<OreItem>();
            if (item && !item.IsCarried) ServerLoad(item);
        }

        // Host: the left button is held down or let go.
        internal void ServerPour(bool on)
        {
            if (!IsServer || !IsSpawned || !IsCarried || worn.Value || pouring.Value == on) return;
            pouring.Value = on;
            pourAt = Time.time + .35f;      // it has to tip over first
        }

        private void Pour()
        {
            if (Count == 0 || Time.time < pourAt) return;
            var ahead = carrier.transform.forward;
            var feet = carrier.transform.position;
            // Over a cart or the old trolley everything goes into it. A full one takes nothing, and the rest stays in here.
            var cart = Cart.Before(feet, ahead);
            if (cart)
            {
                if (!cart.ServerPour(loads[Count - 1])) return;
                loads.RemoveAt(Count - 1);
                pourAt = Time.time + PourEvery;
                return;
            }
            pourAt = Time.time + PourEvery;
            float radius = OreCatalog.RadiusOf(loads[Count - 1].Kg);
            // The cart on the rails: its own rule for what a hand lets go over it.
            var over = feet + Vector3.up * PourHeight;
            foreach (float far in new[] { PourAhead, PourAhead - .25f, PourAhead + .25f })
            {
                if (!CaveRig.IntoCart(over + Vector3.up * .35f, ahead, over + ahead * far, radius, out var inCart, out var along)) continue;
                var ore = Last(inCart, carrier.transform.rotation);
                if (ore && along != Vector3.zero) ore.Throw(along);
                return;
            }
            var side = carrier.transform.right * (Count % 2 == 0 ? .07f : -.07f);
            var item = Last(carrier.ReleasePoint(over + ahead * PourAhead + side, PourHeight, radius), carrier.transform.rotation);
            if (item) item.Throw(ahead * PourSpeed);
        }

        // The last one that went in, as a real ore again.
        private OreItem Last(Vector3 at, Quaternion rotation)
        {
            if (!itemPrefab) return null;
            int last = loads.Count - 1;
            var item = Instantiate(itemPrefab, at, rotation);
            item.ServerUnpack(loads[last]);
            item.NetworkObject.Spawn(true);
            loads.RemoveAt(last);
            return item;
        }

        // Everybody sees the ore fall through the hole into the dark.
        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void SwallowRpc(CartLoad load, Vector3 from)
        {
            LocalSounds.Play(SoundId.OrePickup, transform.position + Vector3.up * BackpackModel.Tall);
            StartCoroutine(Swallow(load, from));
        }

        private IEnumerator Swallow(CartLoad load, Vector3 from)
        {
            float radius = OreCatalog.RadiusOf(load.Kg);
            var mesh = OreShapes.Build(OreCatalog.Main.Get(load.Kind).shape, load.Seed, radius, 1f - load.Condition);
            var lump = Part(visual, mesh, OreShapes.Materials(load.Kind, itemPrefab.Template));
            // It has to fit through the hole, and below the dark nothing of it may look out at the sides.
            float fit = Mathf.Min(1f, (BackpackModel.Deep * .5f - .035f) / radius);
            var over = new Vector3(0f, BackpackModel.Tall + radius * fit + .06f, 0f);
            var under = new Vector3(0f, BackpackModel.Dark - radius * fit - .02f, 0f);
            for (float t = 0f; t < 1f && lump; t += Time.deltaTime / FallTime)
            {
                float a = Mathf.Clamp01(t / .45f), b = Mathf.Clamp01((t - .45f) / .55f);
                lump.localPosition = b > 0f ? Vector3.Lerp(over, under, b * b) : Vector3.Lerp(from, over, a);
                lump.localScale = Vector3.one * Mathf.Lerp(1f, fit, a);
                yield return null;
            }
            if (lump) Destroy(lump.gameObject);
            Destroy(mesh);
        }

        public void ServerTeleport(Vector3 position)
        {
            if (!IsServer || !IsSpawned) return;
            if (IsCarried) ServerRelease(position, transform.eulerAngles.y);
            else GetComponent<NetworkTransform>().Teleport(position, transform.rotation, transform.localScale);
        }

        public void ServerConsume()
        {
            if (IsServer && IsSpawned) NetworkObject.Despawn();
        }
    }
}
