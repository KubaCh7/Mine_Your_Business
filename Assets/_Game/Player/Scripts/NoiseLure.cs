using MineYourBusiness.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace MineYourBusiness.Player
{
    internal static class GlassSounds
    {
        private static AudioClip snap, clink, chip, burst;
        internal static AudioClip Break => burst ? burst : burst = Make("Glass shatter", 3);
        internal static void Play(Vector3 point, bool finger, bool damage)
        {
            if (!snap) snap = Make("Finger snap", 0);
            if (!clink) clink = Make("Glass tap", 1);
            if (!chip) chip = Make("Glass chip", 2);
            var clip = finger ? snap : damage ? chip : clink;
            var audio = new GameObject(clip.name).AddComponent<AudioSource>();
            audio.transform.position = point;
            audio.spatialBlend = 1;
            audio.minDistance = 1.8f;
            audio.maxDistance = 22;
            audio.clip = clip;
            audio.volume = finger ? .96f : damage ? .83f : .52f;
            AcousticWall.Play(audio);
            Object.Destroy(audio.gameObject, 1.8f);
        }

        // Dry palm impulse for the snap, decaying inharmonic resonances for glass.
        private static AudioClip Make(string name, int type)
        {
            const int rate = 44100;
            var samples = new float[type == 0 ? 8800 : type == 3 ? 38000 : 18500];
            var random = new System.Random(763 + type);
            int count = type == 3 ? 29 : type == 2 ? 5 : 1;
            for (int j = 0; j < count; j++)
            {
                int offset = j == 0 ? 0 : random.Next(120, type == 3 ? 18500 : 2900);
                float hz = j == 0 ? 1480 : random.Next(1700, 6200);
                float gain = j == 0 ? 1f : .35f / (1 + j * .08f);
                for (int i = offset; i < samples.Length; i++)
                {
                    float t = (i - offset) / (float)rate;
                    float hiss = 2f * (float)random.NextDouble() - 1f;
                    float phase = t * 2f * Mathf.PI;
                    float v = type == 0
                        ? .73f * hiss * Mathf.Exp(-158 * t) + .62f * Mathf.Sin(phase * (940 - 3200 * t)) * Mathf.Exp(-92 * t)
                            + .4f * Mathf.Sin(phase * 435) * Mathf.Exp(-49 * t)
                        : .45f * hiss * Mathf.Exp(-192 * t) + (.36f * Mathf.Sin(phase * hz)
                            + .22f * Mathf.Sin(phase * hz * 1.73f)) * Mathf.Exp(-(type == 1 ? 14 : 28) * t);
                    samples[i] = Mathf.Clamp(samples[i] + gain * v, -1, 1);
                }
            }
            var clip = AudioClip.Create(name, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }

    [RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(SphereCollider))]
    public sealed class NoiseLure : NetworkBehaviour, IInteractable, IGoods
    {
        private const ulong Ready = ulong.MaxValue, Flying = Ready - 1, Spent = Ready - 2, Falling = Ready - 3;
        [SerializeField] private MiningSettings settings;
        [SerializeField] private Transform model;
        [SerializeField] private ParticleSystem shards;
        [SerializeField] private GameObject pickaxeModel;
        // Small pickups share one registered prefab and the same server-owned holder state.
        internal enum Kind : byte { Lure, Beer, Vodka, Mystery, Whisky, Bandage, Pickaxe }
        private readonly NetworkVariable<Kind> kind = new();
        private readonly NetworkVariable<int> mix = new();
        private int spawnMix;
        internal int Mix => mix.Value;
        private Kind spawnKind;
        private readonly NetworkVariable<bool> empty = new(), cracked = new(), spilled = new();
        private readonly NetworkVariable<Vector3> spillPoint = new(), spillNormal = new(Vector3.up);
        private readonly NetworkVariable<double> pickedUpAt = new(-1d);
        private Rigidbody glassBody;
        private BoxCollider solid;
        private double lastSupport, nextImpact;
        private Vector3 push;
        private bool snapped, hovering;
        internal bool Available => state.Value == Ready;
        internal bool Empty => empty.Value;
        internal bool Cracked => cracked.Value;
        internal bool Spilled => spilled.Value;
        internal bool Recalling => Spilled && pickedUpAt.Value >= 0 && state.Value < Falling;
        internal float SnapAge => Recalling
            ? (float)(NetworkManager.ServerTime.Time - pickedUpAt.Value) - settings.snapDelay
            : float.NegativeInfinity;
        internal float RecallProgress => Mathf.Clamp01(SnapAge / settings.returnSeconds);
        internal Vector3 SpillPoint => spillPoint.Value;
        internal Vector3 SpillNormal => spillNormal.Value;
        internal float SnapGesture => Recalling ? Mathf.SmoothStep(0, 1, 1 + SnapAge / settings.snapDelay)
            * Mathf.SmoothStep(1, 0, (SnapAge - .12f) / .32f) : 0;
        internal float Flick => Recalling ? Mathf.SmoothStep(0, 1, (SnapAge + .045f) / .085f) : 0;

        private DrinkGlass tableGlass;
        internal bool IsBandage => kind.Value == Kind.Bandage;
        internal bool IsPickaxe => kind.Value == Kind.Pickaxe;
        internal bool IsDrink => kind.Value != Kind.Lure && !IsBandage && !IsPickaxe;
        private Material gauze, ribbon, core;
        private Transform roll;

        // Its head is down and the handle up, the middle of it in the middle of this thing. The hook on the wall of the
        // shop is turned upside down, so there it hangs with the head up. Everywhere else it lies: see ServerPlace.
        private void BuildPickaxe()
        {
            roll = new GameObject("Pickaxe").transform;
            roll.SetParent(transform, false);
            if (!pickaxeModel) return;
            var tool = Instantiate(pickaxeModel, roll).transform;
            tool.localPosition = new Vector3(0f, .083f, .053f);
            tool.localRotation = Quaternion.Euler(180f, 0f, 0f);
        }

        // The registered prefab of all these things, for code that makes a new one.
        internal static NoiseLure PrefabOf(NetworkManager manager)
        {
            foreach (var entry in manager.NetworkConfig.Prefabs.Prefabs)
                if (entry.Prefab && entry.Prefab.TryGetComponent<NoiseLure>(out var found)) return found;
            return null;
        }

        private void BuildRoll()
        {
            var sample = model.GetComponentInChildren<Renderer>(true).sharedMaterial;
            gauze = new Material(sample) { color = new Color(.97f, .94f, .8f) };
            ribbon = new Material(sample) { color = new Color(.81f, .13f, .075f) };
            core = new Material(sample) { color = new Color(.32f, .22f, .15f) };
            roll = new GameObject("Bandaż").transform;
            roll.SetParent(transform, false);
            void Ring(float y, float diameter, float height, Material material)
            {
                var part = new GameObject("Gaza");
                part.transform.SetParent(roll, false);
                part.transform.localPosition = Vector3.up * y;
                part.transform.localScale = new Vector3(diameter * .77f, height * .5f, diameter * .77f);
                part.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
                part.AddComponent<MeshRenderer>().sharedMaterial = material;
            }
            Ring(0, .206f, .18f, gauze);
            Ring(0, .21f, .054f, ribbon);
            Ring(.091f, .127f, .004f, gauze);
            Ring(.094f, .066f, .005f, core);
            Ring(-.068f, .208f, .008f, ribbon);
            Ring(.068f, .208f, .008f, ribbon);
        }
        internal Kind ItemKind => kind.Value;
        internal string ShortName => Empty ? "GLASS" : ItemKind switch
        {
            Kind.Beer => "BEER", Kind.Vodka => "VODKA", Kind.Whisky => "WHISKY", Kind.Mystery => "???", Kind.Bandage => "BANDAGE", Kind.Pickaxe => "PICKAXE", _ => "RATTLE"
        };
        internal bool IsShot => kind.Value == Kind.Vodka;
        internal void Configure(Kind value, int recipe = 0)
        {
            spawnKind = value;
            spawnMix = recipe;
        }

        // ---------- Shop goods (IGoods) ----------
        private readonly NetworkVariable<bool> paid = new(true);
        private bool spawnPaid = true;
        private bool travels;             // came from the shop or the storage, so it has no home table
        private bool stored, hasShelf;
        private Vector3 shelf;
        private Quaternion shelfRotation;
        private ulong lastHolder = Goods.Nobody;

        internal static int IdOf(Kind value) => (int)value + 1;
        public int ItemId => IdOf(kind.Value);
        public bool IsPaid => paid.Value;
        public bool IsCarried => state.Value < Falling;
        public bool IsStored => stored;
        public bool IsUsedUp => Empty || state.Value == Flying || state.Value == Spent;
        public ulong LastCarrierId => lastHolder;

        // A pickaxe on its side, the head towards the one who stands in front of that place.
        private const float FlatHeight = .065f;
        private static readonly Quaternion Lying = Quaternion.LookRotation(Vector3.right, Vector3.forward);

        private float RestHeight => ItemKind switch
        {
            Kind.Beer => .125f, Kind.Vodka => .063f, Kind.Whisky => .081f,
            Kind.Mystery => .096f, Kind.Bandage => .09f, Kind.Pickaxe => .347f, _ => .138f
        };

        public void ServerSetup(int itemId, bool isPaid)
        {
            int used = 0;
            var value = (Kind)(itemId - 1);
            Configure(value, value == Kind.Mystery ? MysteryMix.Roll(ref used) : 0);
            spawnPaid = isPaid;
            travels = true;
        }

        public void ServerPlace(Vector3 surface, Quaternion rotation)
        {
            if (!IsServer || !IsSpawned || IsUsedUp) return;
            if (!paid.Value && !hasShelf)
            {
                hasShelf = true;
                shelf = surface;
                shelfRotation = rotation;
            }
            if (IsPickaxe && (rotation * Vector3.up).y > .5f) Rest(surface, rotation * Lying, FlatHeight);
            else Rest(surface, rotation, RestHeight);
            stored = true;
        }

        public void ServerPutBack()
        {
            if (hasShelf) ServerPlace(shelf, shelfRotation);
        }

        public void ServerMarkPaid()
        {
            if (IsServer && IsSpawned) paid.Value = true;
        }

        public void ServerRemove()
        {
            if (IsServer && IsSpawned) NetworkObject.Despawn();
        }

        // Lies still on a surface until somebody picks it up. A spilled drink is full again.
        private void Rest(Vector3 surface, Quaternion rotation, float height)
        {
            travels = true;
            var point = surface + Vector3.up * height;
            if (glassBody)
            {
                glassBody.isKinematic = true;
                glassBody.position = point;
                glassBody.rotation = rotation;
                solid.enabled = false;
            }
            spilled.Value = false;
            pickedUpAt.Value = -1;
            state.Value = Ready;
            GetComponent<NetworkTransform>().Teleport(point, rotation, Vector3.one);
        }

        private readonly NetworkVariable<ulong> state = new(Ready);
        private readonly RaycastHit[] hits = new RaycastHit[12];
        private static SoundVariation breaks;
        private PlayerCarry holder;
        private SphereCollider shape;
        private Vector3 velocity, home;
        private Vector3 launchPoint, launchVelocity;
        private double launchedAt = -1;
        private ulong thrower;
        private float expires;
        internal Transform Visual => roll ? roll : model;
        internal bool InFlight => state.Value == Flying;

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                kind.Value = spawnKind;
                mix.Value = spawnMix;
                paid.Value = spawnPaid;
            }
            if (IsDrink) tableGlass = new DrinkGlass(transform, model.GetComponentInChildren<Renderer>(true), ItemKind, Mix);
            shape = GetComponent<SphereCollider>();
            if (IsBandage)
            {
                shape.radius = .12f;
                BuildRoll();
            }
            if (IsPickaxe)
            {
                shape.radius = .2f;
                BuildPickaxe();
            }
            if (IsShot) shape.radius = .067f;
            if (Mix != 0 || ItemKind == Kind.Whisky) shape.radius = .092f;
            home = transform.position;
            state.OnValueChanged += Changed;
            stowed.OnValueChanged += Tucked;
            Changed(Ready, state.Value);
        }

        public override void OnNetworkDespawn()
        {
            state.OnValueChanged -= Changed;
            stowed.OnValueChanged -= Tucked;
            if (gauze) Destroy(gauze);
            if (ribbon) Destroy(ribbon);
            if (core) Destroy(core);
            tableGlass?.Dispose();
            tableGlass = null;
            Detach();
        }

        private void Detach()
        {
            if (holder && holder.Lure == this) holder.Lure = null;
            if (holder && IsServer) holder.ServerForget(this);
            holder = null;
        }

        // Carried in a tool slot, but not in the hand right now. Nobody sees it then.
        private readonly NetworkVariable<bool> stowed = new();
        private bool Away => stowed.Value && state.Value < Falling;

        internal void ServerStow(bool away)
        {
            if (IsServer && state.Value < Falling && stowed.Value != away) stowed.Value = away;
        }

        private void Tucked(bool before, bool now)
        {
            if (state.Value >= Falling || !holder) return;
            if (now && holder.Lure == this) holder.Lure = null;
            // The tool it replaces may be put away a moment later, so it does not wait for an empty hand.
            else if (!now) TakeInHand();
            ShowModel();
        }

        private void TakeInHand()
        {
            holder.Lure = this;
            holder.GetComponent<Pickaxe>().Stow();
        }

        private void ShowModel()
        {
            model.gameObject.SetActive(ItemKind == Kind.Lure && state.Value != Spent && !Away);
            if (roll) roll.gameObject.SetActive(!Away);
        }

        private void Changed(ulong old, ulong next)
        {
            if (next == Flying && holder) holder.ThrowTime = Time.time;
            Detach();
            if (IsServer) stowed.Value = false;
            shape.enabled = next == Ready;
            model.localScale = Vector3.one;
            model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            if (roll)
            {
                roll.localScale = Vector3.one;
                roll.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
            ShowModel();
            tableGlass?.SetOnTable(next == Ready || next == Falling || next == Flying);
            ResolveHolder();
        }

        private void ResolveHolder()
        {
            if (state.Value >= Falling || holder ||
                !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(state.Value, out var owner)) return;
            if (!owner.TryGetComponent(out holder)) return;
            if (!Away) TakeInHand();
        }

        public void ServerInteract(ulong clientId)
        {
            // PlayerInteractor also checks aim and occlusion on the host.
            if (!IsServer || !IsSpawned || state.Value != Ready ||
                !NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) ||
                !client.PlayerObject || !client.PlayerObject.TryGetComponent<PlayerCarry>(out var carry) ||
                carry.Loose || !carry.GetComponent<PlayerHealth>().IsAlive ||
                Vector3.Distance(carry.transform.position, transform.position) > settings.reach + .3f) return;
            if (IsBandage && IsPaid)
            {
                if (carry.GetComponent<PlayerHealth>().StoreBandage()) NetworkObject.Despawn();
                return;
            }
            if (IsPickaxe && IsPaid)
            {
                if (carry.ServerGivePickaxe()) NetworkObject.Despawn();
                return;
            }
            if (glassBody)
            {
                glassBody.isKinematic = true;
                solid.enabled = false;
            }
            if (Spilled)
            {
                pickedUpAt.Value = NetworkManager.ServerTime.Time;
                snapped = false;
            }
            stored = false;
            lastHolder = clientId;
            state.Value = carry.NetworkObjectId;
        }

        internal void ReturnUnused(PlayerCarry player)
        {
            if (!IsServer || holder != player) return;
            if (!IsPaid)
            {
                ServerPutBack();
                return;
            }
            if (IsDrink)
            {
                ReleaseGlass(player, player.WorldGrip, player.transform.rotation);
                return;
            }
            if (travels)
            {
                // A bought decoy stays where its owner fell.
                SetDown(player, player.transform.position + Vector3.up * .5f);
                return;
            }
            state.Value = Ready;
            GetComponent<NetworkTransform>().Teleport(home, Quaternion.identity, Vector3.one);
        }

        // Stands on whatever is below that point.
        internal void SetDown(PlayerCarry player, Vector3 from)
        {
            if (!IsServer || holder != player) return;
            var place = player.transform.position;
            if (Physics.Raycast(from, Vector3.down, out var ground, 6f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) place = ground.point;
            Rest(place, Quaternion.Euler(0, player.transform.eulerAngles.y, 0), RestHeight);
        }

        internal void ReleaseGlass(PlayerCarry player, Vector3 point, Quaternion rotation, Vector3 speed = default)
        {
            if (!IsServer || !IsDrink || !IsPaid || holder != player) return;
            LetFall(player.OwnerClientId, point, rotation, speed);
        }

        // Host, right after the spawn: a pickaxe somebody threw away.
        internal void ServerToss(ulong clientId, Vector3 point, Quaternion rotation, Vector3 speed)
        {
            if (!IsServer || !IsSpawned) return;
            lastHolder = clientId;
            LetFall(clientId, point, rotation, speed);
        }

        private void LetFall(ulong clientId, Vector3 point, Quaternion rotation, Vector3 speed)
        {
            if (!glassBody)
            {
                // The prefab's trigger remains the forgiving pickup target. Only the server
                // adds a physical hull, shaped for the base and sides of this particular glass.
                solid = gameObject.AddComponent<BoxCollider>();
                solid.size = IsPickaxe ? new Vector3(.07f, .69f, .52f) : tableGlass.Hull;
                glassBody = gameObject.AddComponent<Rigidbody>();
                glassBody.mass = IsPickaxe ? 3f : .34f;
                glassBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            }
            thrower = clientId;
            pickedUpAt.Value = -1;
            state.Value = Falling;
            glassBody.isKinematic = true;
            glassBody.position = point;
            glassBody.rotation = rotation;
            GetComponent<NetworkTransform>().Teleport(point, rotation, Vector3.one);
            solid.enabled = true;
            foreach (var client in NetworkManager.ConnectedClientsList)
                if (client.PlayerObject && client.PlayerObject.TryGetComponent<CharacterController>(out var cc))
                    Physics.IgnoreCollision(solid, cc);
            lastSupport = double.NegativeInfinity;
            nextImpact = 0;
            hovering = true;
            push = speed;
        }

        private void StepDrop()
        {
            double now = Time.fixedTimeAsDouble;
            if (glassBody.isKinematic)
            {
                // Let go once, in the next physics step. Held still at any other time, it stays so (CargoKeeper).
                if (!hovering) return;
                hovering = false;
                glassBody.isKinematic = false;
                glassBody.linearVelocity = push;
                glassBody.angularVelocity = Vector3.Cross(Vector3.up, push) * .6f;
                glassBody.WakeUp();
            }
            if (glassBody.position.y < -100f) { NetworkObject.Despawn(); return; }
            bool resting = glassBody.IsSleeping() || (now - lastSupport < .06
                && glassBody.linearVelocity.sqrMagnitude < .35f && glassBody.angularVelocity.sqrMagnitude < 1f);
            if (resting != Available) state.Value = resting ? Ready : Falling;
        }

        private void OnCollisionEnter(Collision hit) => Contact(hit, true);
        private void OnCollisionStay(Collision hit) => Contact(hit, false);

        private void Contact(Collision hit, bool entering)
        {
            if (!IsSpawned || !IsServer || !glassBody || glassBody.isKinematic || hit.contactCount == 0) return;
            double now = Time.fixedTimeAsDouble;
            var first = hit.GetContact(0);
            float speed = Mathf.Abs(Vector3.Dot(hit.relativeVelocity, first.normal));
            if (entering && speed > .65f && now >= nextImpact)
            {
                nextImpact = now + .12;
                bool chip = IsDrink && !Cracked && speed >= settings.glassCrackSpeed;
                if (chip) cracked.Value = true;
                GlassCue(first.point, false, chip, Mathf.Lerp(2f, 10f, Mathf.InverseLerp(.65f, 7f, speed)), thrower);
            }
            for (int i = 0; i < hit.contactCount; i++)
            {
                var c = hit.GetContact(i);
                if (c.normal.y < .55f || c.separation > .02f) continue;
                lastSupport = now;
                if (IsDrink && !Empty && !Spilled && Vector3.Dot(transform.up, Vector3.up) < .64f)
                {
                    spillNormal.Value = c.normal;
                    spillPoint.Value = c.point + Vector3.ProjectOnPlane(transform.up, c.normal).normalized * .09f
                        + c.normal * .007f;
                    spilled.Value = true;
                }
                break;
            }
        }

        private void StepRecall()
        {
            if (!snapped && SnapAge >= 0f)
            {
                snapped = true;
                var health = holder.GetComponent<PlayerHealth>();
                var point = holder.transform.position + Vector3.up * (health.ChestHeight + .22f);
                GlassCue(point, true, false, settings.snapRadius * health.NoiseMultiplier, holder.OwnerClientId);
            }
            if (RecallProgress < 1) return;
            spilled.Value = false;
            pickedUpAt.Value = -1;
        }

        private void GlassCue(Vector3 point, bool snap, bool chip, float radius, ulong source)
        {
            GlassCueRpc(point, snap, chip);
            GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.ItemDrop,
                Position = point, Radius = radius, SourceClientId = source });
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void GlassCueRpc(Vector3 point, bool snap, bool chip)
        {
            if (IsPickaxe) LocalSounds.Play(SoundId.PickaxeHit, point);
            else GlassSounds.Play(point, snap, chip);
        }

        internal void Drink(PlayerCarry player)
        {
            if (!IsServer || !IsDrink || !IsPaid || holder != player || state.Value != player.NetworkObjectId) return;
            if (!player.GetComponent<PlayerHealth>().ServerDrink(this)) return;
            empty.Value = true;
        }

        // power 0-1. A full glass flies like any other thing and spills. The rattle and an empty glass burst.
        internal void Throw(PlayerCarry player, Vector3 origin, Vector3 release, Vector3 aim, float power)
        {
            if (!IsServer || !IsPaid || holder != player || state.Value != player.NetworkObjectId
                || Recalling || player.GetComponent<PlayerHealth>().Drinking) return;
            float strength = Mathf.Lerp(.3f, 1f, power);
            if (IsDrink && !Empty)
            {
                ReleaseGlass(player, release, Quaternion.LookRotation(aim) * PlayerCarry.GripRotation,
                    aim * (settings.throwSpeed * strength) + Vector3.up * settings.throwLift);
                return;
            }
            thrower = player.OwnerClientId;
            state.Value = Flying;
            velocity = aim * (settings.throwSpeed * strength) + Vector3.up * settings.throwLift;
            expires = Time.time + 8;
            GetComponent<NetworkTransform>().Teleport(origin, Quaternion.identity, Vector3.one);
            Advance(aim * .55f);
            if (InFlight) LaunchRpc(transform.position, velocity);
        }

        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
        private void LaunchRpc(Vector3 start, Vector3 speed)
        {
            launchPoint = start;
            launchVelocity = speed;
            // Both the launch and impact arrive on the same reliable channel. The interpolated
            // server clock would apply its render delay again and leave the jar behind the burst.
            launchedAt = Time.timeAsDouble;
        }

        private void LateUpdate()
        {
            if (IsSpawned && IsDrink)
            {
                tableGlass.SyncWorld(this);
                if (!IsServer && InFlight && launchedAt >= 0)
                {
                    float age = Mathf.Max(0, (float)(Time.timeAsDouble - launchedAt));
                    tableGlass.Track(launchPoint + (launchVelocity + Physics.gravity * (.5f * age)) * age);
                }
                return;
            }
            // Render the same parabola between network ticks. Only the server tests for impact.
            if (!IsSpawned || IsServer || !InFlight || launchedAt < 0 || !model.gameObject.activeSelf) return;
            float t = Mathf.Max(0, (float)(Time.timeAsDouble - launchedAt));
            model.position = launchPoint + (launchVelocity + Physics.gravity * (.5f * t)) * t;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned) return;
            if (state.Value < Falling)
            {
                ResolveHolder();
                if (IsServer && holder)
                {
                    if (!IsDrink) transform.position = holder.WorldGrip;
                    else if (Recalling) StepRecall();
                }
                return;
            }
            if (!IsServer) return;
            if (state.Value == Falling || state.Value == Ready)
            {
                if (glassBody && !stored) StepDrop();
                return;
            }
            if (Time.time >= expires) { NetworkObject.Despawn(); return; }
            if (!InFlight) return;
            float dt = Time.fixedDeltaTime;
            Advance((velocity + Physics.gravity * (.5f * dt)) * dt);
            velocity += Physics.gravity * dt;
            transform.Rotate(470 * dt, 210 * dt, 0);
        }

        private void Advance(Vector3 delta)
        {
            // Sweep the full ballistic segment, including the first half metre from the camera.
            int count = Physics.SphereCastNonAlloc(transform.position, shape.radius, delta.normalized, hits,
                delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            RaycastHit contact = default;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.collider is CharacterController cc && cc.TryGetComponent<PlayerCarry>(out var player)
                    && player.OwnerClientId == thrower) continue;
                if (!contact.collider || hit.distance < contact.distance) contact = hit;
            }
            if (!contact.collider) { transform.position += delta; return; }

            var point = contact.point + contact.normal * .045f;
            transform.position = point;
            state.Value = Spent;
            expires = Time.time + .25f;
            ShatterRpc(point, contact.normal);
            GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.ItemDrop, Position = point,
                Radius = settings.breakRadius, SourceClientId = thrower });
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void ShatterRpc(Vector3 point, Vector3 normal)
        {
            model.gameObject.SetActive(false);
            tableGlass?.Hide();
            var fx = shards.transform;
            fx.SetParent(null, true);
            fx.SetPositionAndRotation(point, Quaternion.FromToRotation(Vector3.forward, normal));
            var audio = fx.GetComponent<AudioSource>();
            if (IsDrink)
            {
                var main = shards.main;
                main.startColor = new Color(.78f, .94f, 1f);
                breaks.Play(audio, GlassSounds.Break, 1f, 1f);
            }
            else breaks.Play(audio, audio.clip, .93f, 1, .075f);
            shards.Play();
            Destroy(fx.gameObject, 3f);
        }
    }
}
