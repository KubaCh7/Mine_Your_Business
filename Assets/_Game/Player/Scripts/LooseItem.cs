using System;
using CaveTest;
using MineYourBusiness.Core;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // What a loose thing is: the same for everybody, set once by the host. No mesh means a pickaxe.
    public struct LooseShape : INetworkSerializeByMemcpy, IEquatable<LooseShape>
    {
        public FixedString128Bytes Mesh;
        public FixedString32Bytes Name;
        public Vector3 Scale;
        public float Kg;
        public byte Form, Glass, Floats;   // Form: b box, c convex, s ball, as in CaveTest.Loose
        public byte Place;                 // Loose.InLobby or Loose.InCave, and the number of the thing there
        public int Index, Seed;

        public bool Equals(LooseShape other) => Place == other.Place && Index == other.Index && Seed == other.Seed && Mesh == other.Mesh;
    }

    // A pickaxe, or a mug, stool or barrel of the world that somebody has touched. The host moves it, everybody sees it.
    // The things of the lobby and the cave start as plain CaveTest.Loose, built by every machine on its own. LooseKeeper
    // turns one into a LooseItem the first time it moves, and from then on the original only follows, unseen.
    // A pickaxe is the same thing everywhere: on the rack by the lift, in a slot, thrown away, and on the hook of the shop (IGoods).
    // The prefab is built by Mine Your Business > Build Main scene.
    [RequireComponent(typeof(NetworkObject), typeof(Rigidbody), typeof(NetworkTransform))]
    [RequireComponent(typeof(NetworkRigidbody))]
    public sealed class LooseItem : NetworkBehaviour, IInteractable, ILoose, IGoods, IHandItem
    {
        private const ulong Free = ulong.MaxValue;
        internal const float ModelScale = 1.35f;
        private const float PickaxeKg = 3f, BreakSpeed = 4.6f, Regrow = 40f;
        // The pickaxe at ModelScale: the grip is the middle of the thing, the head is above it.
        private static readonly Vector3 HandleAt = new(0f, .10f, 0f), HandleSize = new(.055f, .92f, .065f),
            HeadAt = new(0f, .45f, .07f), HeadSize = new(.09f, .12f, .70f);

        [SerializeField] private MiningSettings settings;
        [SerializeField] private GameObject pickaxe;
        [SerializeField] private OreImpact impactEffect;

        private readonly NetworkVariable<LooseShape> shape = new();
        private readonly NetworkVariable<ulong> carrierId = new(Free);
        private LooseShape setup;
        private Rigidbody body;
        private Transform visual;
        private readonly System.Collections.Generic.List<Collider> hull = new();
        private PlayerCarry carrier;
        private CharacterController formerOwner;
        private Loose original;
        private Vector3 size, middle;
        private double nextImpact;
        private float nextLook, restoreAt;
        private bool smashed;
        private ulong lastCarrier = Goods.Nobody;

        // ---------- goods of the shop (IGoods), only a pickaxe ----------
        private readonly NetworkVariable<bool> paid = new(true), stored = new();
        private bool spawnPaid = true, hasShelf;
        private Vector3 shelf;
        private Quaternion shelfRotation;
        // Half its length on the hook, half its thickness on a counter.
        private const float HangHeight = .347f, FlatHeight = .065f;
        // On its side, the head towards the one who stands in front of that place.
        private static readonly Quaternion Lying = Quaternion.LookRotation(Vector3.right, Vector3.forward), Flipped = Quaternion.Euler(180f, 0f, 0f);

        public int ItemId => IsPickaxe ? Goods.Pickaxe : 0;
        public bool IsPaid => paid.Value;
        public bool IsStored => stored.Value;
        public bool IsUsedUp => !IsPickaxe;   // a mug or a crate of the world is nothing to sell or to store
        public ulong LastCarrierId => lastCarrier;

        public void ServerSetup(int itemId, bool isPaid)
        {
            setup = PickaxeShape;
            spawnPaid = isPaid;
        }

        // The hook on the wall of the shop is turned upside down, so there it hangs with the head up. Elsewhere it lies.
        public void ServerPlace(Vector3 surface, Quaternion rotation)
        {
            if (!IsServer || !IsSpawned || !IsPickaxe) return;
            if (!paid.Value && !hasShelf)
            {
                hasShelf = true;
                shelf = surface;
                shelfRotation = rotation;
            }
            bool lies = (rotation * Vector3.up).y > .5f;
            var turn = rotation * (lies ? Lying : Quaternion.identity) * Flipped;
            var point = surface + Vector3.up * (lies ? FlatHeight : HangHeight) - turn * middle;
            carrierId.Value = Free;
            stored.Value = true;
            if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            body.position = point;
            body.rotation = turn;
            GetComponent<NetworkTransform>().Teleport(point, turn, transform.localScale);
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

        private static PhysicsMaterial wood, ball;

        public bool IsPickaxe => shape.Value.Mesh.Length == 0;
        public bool IsCarried => carrierId.Value != Free;
        internal float Kg => shape.Value.Kg;
        internal string Called => IsPickaxe ? "pickaxe" : shape.Value.Name.ToString();
        internal Vector3 Size => size;
        internal Rigidbody Body => body;
        internal bool Is(int place, int index, int seed) =>
            !IsPickaxe && shape.Value.Place == place && shape.Value.Index == index && (place == Loose.InLobby || shape.Value.Seed == seed);

        Transform IHandItem.Visual => visual;
        string IHandItem.ShortName => Called.ToUpperInvariant();
        bool IHandItem.IsTool => IsPickaxe && IsPaid;
        bool IHandItem.OneHanded => IsPaid && !HandItems.Big(this);
        Vector3 IHandItem.Size => size;
        Vector3 IHandItem.Middle => middle;
        void IHandItem.ShowInHand(bool on)
        {
            if (visual && visual.gameObject.activeSelf != on) visual.gameObject.SetActive(on);
        }

        // Host, between Instantiate and Spawn.
        internal void ServerSetup(LooseShape value) => setup = value;
        internal static LooseShape PickaxeShape => new() { Kg = PickaxeKg, Scale = Vector3.one, Form = (byte)'b' };

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.maxAngularVelocity = 18f;
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                shape.Value = setup;
                paid.Value = spawnPaid;
            }
            FindOriginal();
            Build();
            carrierId.OnValueChanged += ChangeCarrier;
            ChangeCarrier(Free, carrierId.Value);
        }

        public override void OnNetworkDespawn()
        {
            carrierId.OnValueChanged -= ChangeCarrier;
            RestoreCollision();
            if (carrier) carrier.Detach(this);
            carrier = null;
            if (original) original.Give(smashed ? Regrow : 0f);
            original = null;
        }

        // ---------- the look ----------

        private void FindOriginal()
        {
            if (IsPickaxe || original) return;
            var game = LooseKeeper.World;
            if (!game) return;
            var value = shape.Value;
            original = game.FindLoose(value.Place, value.Index, value.Seed);
            if (original) original.Take();
        }

        private void Build()
        {
            var value = shape.Value;
            visual = new GameObject("Visual").transform;
            visual.SetParent(transform, false);
            body.mass = Mathf.Max(.05f, value.Kg);
            body.maxDepenetrationVelocity = 1.2f;
            if (!wood)
            {
                wood = new PhysicsMaterial("Loose thing") { dynamicFriction = .55f, staticFriction = .6f, bounciness = .12f };
                ball = new PhysicsMaterial("Loose ball") { dynamicFriction = .08f, staticFriction = .08f, bounciness = .75f, bounceCombine = PhysicsMaterialCombine.Maximum };
            }
            if (IsPickaxe)
            {
                var model = Instantiate(pickaxe, visual).transform;
                model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                model.localScale = Vector3.one * ModelScale;
                foreach (var part in model.GetComponentsInChildren<MeshRenderer>()) part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                Box(HandleAt, HandleSize);
                Box(HeadAt, HeadSize);
                size = new Vector3(.12f, .94f, .71f);
                middle = new Vector3(0f, .11f, .07f);
                gameObject.layer = Loose.Small;
                return;
            }

            Props.Load();
            if (!Props.mesh.TryGetValue(value.Mesh.ToString(), out var mesh)) mesh = Props.mesh["crate"];
            if (original)
            {
                var root = original.transform;
                foreach (var part in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!part.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                    var copy = Part(filter.sharedMesh, part.sharedMaterial, part.gameObject.layer);
                    copy.localPosition = Quaternion.Inverse(root.rotation) * (part.transform.position - root.position);
                    copy.localRotation = Quaternion.Inverse(root.rotation) * part.transform.rotation;
                    copy.localScale = part.transform.lossyScale;
                }
            }
            // Brought from a cave this machine has never seen, or already left.
            else Part(mesh, Props.mat, value.Kg < 3.5f ? 28 : 29).localScale = value.Scale;

            size = Vector3.Scale(mesh.bounds.size, value.Scale);
            middle = Vector3.Scale(mesh.bounds.center, value.Scale);
            if (value.Kg < 3.5f) gameObject.layer = Loose.Small;
            var solid = new GameObject("Hull") { layer = gameObject.layer };
            solid.transform.SetParent(transform, false);
            solid.transform.localScale = value.Scale;
            Collider collider;
            if (value.Form == 's')
            {
                var sphere = solid.AddComponent<SphereCollider>();
                sphere.center = mesh.bounds.center;
                sphere.radius = Mathf.Max(mesh.bounds.extents.x, mesh.bounds.extents.y, mesh.bounds.extents.z);
                body.linearDamping = .35f;
                body.angularDamping = .6f;
                collider = sphere;
            }
            else
            {
                body.linearDamping = .05f;
                body.angularDamping = .25f;
                if (value.Form == 'c')
                {
                    var convex = solid.AddComponent<MeshCollider>();
                    convex.convex = true;
                    convex.sharedMesh = mesh;
                    collider = convex;
                }
                else
                {
                    var box = solid.AddComponent<BoxCollider>();
                    box.center = mesh.bounds.center;
                    box.size = mesh.bounds.size * .98f;
                    collider = box;
                }
            }
            collider.sharedMaterial = value.Form == 's' ? ball : wood;
            hull.Add(collider);
        }

        private Transform Part(Mesh mesh, Material material, int layer)
        {
            var part = new GameObject(mesh.name) { layer = layer };
            part.transform.SetParent(visual, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterial = material;
            return part.transform;
        }

        private void Box(Vector3 at, Vector3 extent)
        {
            var box = gameObject.AddComponent<BoxCollider>();
            box.center = at;
            box.size = extent;
            box.sharedMaterial = wood;
            hull.Add(box);
        }

        // ---------- carrying ----------

        public void ServerInteract(ulong clientId)
        {
            // PlayerInteractor also checks aim and occlusion on the host.
            if (!IsServer || !IsSpawned || IsCarried || smashed ||
                !NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) ||
                !client.PlayerObject || !client.PlayerObject.TryGetComponent<PlayerCarry>(out var player) ||
                player.Loose || !player.GetComponent<PlayerHealth>().IsAlive) return;
            ServerGive(player);
            PickupRpc(transform.position);
        }

        // Host: to that player, without asking whether it is in reach.
        internal void ServerGive(PlayerCarry player)
        {
            if (!IsServer || !IsSpawned || IsCarried || smashed) return;
            if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
            lastCarrier = player.OwnerClientId;
            stored.Value = false;
            carrierId.Value = player.NetworkObjectId;
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PickupRpc(Vector3 point) => LocalSounds.Play(SoundId.OrePickup, point);

        internal void ServerRelease(Vector3 position, Quaternion rotation, Vector3 velocity)
        {
            if (!IsServer || !IsSpawned || !IsCarried) return;
            // The middle of the thing goes to that point, not its foot.
            position -= rotation * middle;
            carrierId.Value = Free;
            body.isKinematic = false;
            body.position = position;
            body.rotation = rotation;
            GetComponent<NetworkTransform>().Teleport(position, rotation, transform.localScale);
            body.linearVelocity = velocity;
            body.angularVelocity = Vector3.Cross(Vector3.up, velocity) * (IsPickaxe ? 1.1f : .5f);
            body.WakeUp();
        }

        private void ChangeCarrier(ulong before, ulong now)
        {
            RestoreCollision();
            if (carrier)
            {
                if (!IsCarried && carrier.IsOwner) formerOwner = carrier.GetComponent<CharacterController>();
                carrier.Detach(this);
            }
            carrier = null;
            foreach (var part in hull) part.enabled = !IsCarried;
            if (IsServer) body.isKinematic = IsCarried;
            if (IsCarried)
            {
                Resolve();
                return;
            }
            visual.gameObject.SetActive(true);
            visual.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            visual.localScale = Vector3.one;
            if (!formerOwner || !formerOwner.enabled) return;
            // Hands are closer than the player's own collision radius.
            foreach (var part in hull) Physics.IgnoreCollision(part, formerOwner);
            restoreAt = Time.time + .5f;
        }

        private void RestoreCollision()
        {
            if (formerOwner && formerOwner.enabled)
                foreach (var part in hull)
                    if (part.enabled) Physics.IgnoreCollision(part, formerOwner, false);
            formerOwner = null;
        }

        // On a late join the thing can arrive before its carrier.
        private void Resolve()
        {
            if (carrier || !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(carrierId.Value, out var player)) return;
            if (player.TryGetComponent(out carrier)) carrier.Attach(this);
        }

        private void Update()
        {
            if (!IsSpawned) return;
            if (!original && !IsPickaxe && Time.unscaledTime >= nextLook)
            {
                // The lobby or the cave may be built after this thing arrived.
                nextLook = Time.unscaledTime + .5f;
                FindOriginal();
            }
            if (IsCarried)
            {
                Resolve();
                if (IsServer && carrier) body.position = carrier.WorldGrip;
                return;
            }
            if (formerOwner && Time.time >= restoreAt)
            {
                bool inside = false;
                foreach (var part in hull) inside |= part.bounds.Intersects(formerOwner.bounds);
                if (!inside) RestoreCollision();
            }
            // Kinematic: CargoKeeper holds it still. A thing that waits in the room below the lobby lies deeper than most caves.
            if (IsServer && !body.isKinematic && LooseKeeper.World && LooseKeeper.World.Fallen(transform.position)) NetworkObject.Despawn();
        }

        // The lamp of a lantern belongs to the original and goes where it goes.
        private void LateUpdate()
        {
            if (IsSpawned && original && visual) original.transform.SetPositionAndRotation(visual.position, visual.rotation);
        }

        // ---------- physics, host only ----------

        internal void Kick(Vector3 velocity)
        {
            if (!IsServer || IsCarried || body.isKinematic) return;
            body.WakeUp();
            body.linearVelocity = Vector3.Lerp(body.linearVelocity, velocity, .6f);
            body.angularVelocity += new Vector3(velocity.z, 0f, -velocity.x) * (Kg < 3.5f ? 2.2f : .3f);
        }

        // The same water as for the things nobody has touched (World.FixedUpdate in Junk.cs).
        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || IsCarried || shape.Value.Floats == 0 || body.isKinematic || !LooseKeeper.World) return;
            float deep = LooseKeeper.World.WaterAt(body.position) - body.position.y;
            if (deep < -.4f || body.IsSleeping() && deep <= .12f) return;
            float k = Mathf.Clamp01((deep + .1f) * 2.2f);
            body.AddForce(Vector3.up * (k * 13.5f + (k > 0f ? Mathf.Sin(Time.time * 1.3f + body.position.x) * .25f : 0f)), ForceMode.Acceleration);
            body.linearVelocity *= 1f - k * .045f;
            body.angularVelocity *= 1f - k * .05f;
        }

        private void OnCollisionEnter(Collision hit)
        {
            if (!IsSpawned || !IsServer || smashed || body.isKinematic || hit.contactCount == 0 || Time.fixedTimeAsDouble < nextImpact) return;
            var contact = hit.GetContact(0);
            float speed = Mathf.Abs(Vector3.Dot(hit.relativeVelocity, contact.normal));
            if (shape.Value.Glass != 0 && speed > BreakSpeed)
            {
                smashed = true;
                SmashRpc(contact.point);
                Noise(contact.point, settings.breakRadius);
                NetworkObject.Despawn();
                return;
            }
            // A mug that rolls off a table is quiet. A thrown barrel is not.
            if (speed < 1.4f) return;
            nextImpact = Time.fixedTimeAsDouble + .15;
            float strength = Mathf.InverseLerp(1f, 10f, speed) * Mathf.Lerp(.45f, 1f, Mathf.InverseLerp(.3f, 12f, Kg));
            ImpactRpc(contact.point, contact.normal, strength);
            Noise(contact.point, Mathf.Lerp(1.3f, 12f, Mathf.Sqrt(strength)));
        }

        private void Noise(Vector3 point, float radius) => GameEvents.RaiseNoiseMade(new NoiseInfo
        {
            Kind = NoiseKind.ItemDrop, Position = point, Radius = radius, SourceClientId = lastCarrier
        });

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void ImpactRpc(Vector3 point, Vector3 normal, float strength)
        {
            if (!impactEffect) return;
            Audio.Ground.Made(this, out var made);
            string recording = shape.Value.Glass != 0 ? "glass_clink" : made == Audio.Ground.Kind.Metal ? "drop_metal" :
                made == Audio.Ground.Kind.Dirt || made == Audio.Ground.Kind.Carpet ? "drop_soft" : "drop_wood";
            Instantiate(impactEffect, point, Quaternion.FromToRotation(Vector3.up, normal)).Play(strength, null, recording, this);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void SmashRpc(Vector3 point)
        {
            smashed = true;
            if (LooseKeeper.World) LooseKeeper.World.Shards(point);
            GlassSounds.Smash(point);
        }
    }
}
