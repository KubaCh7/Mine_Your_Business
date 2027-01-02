using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Carrying, support and impacts. Type, weight, value and damage are in OreGem.cs.
    [RequireComponent(typeof(NetworkObject), typeof(Rigidbody), typeof(NetworkTransform))]
    public sealed partial class OreItem : NetworkBehaviour, ICargo, IResting, IInteractable, IHandItem
    {
        private const ulong Free = ulong.MaxValue;
        [SerializeField] private MeshRenderer model;
        [SerializeField] private OreImpact impactEffect;
        private readonly NetworkVariable<ulong> carrierId = new(Free);
        private readonly NetworkVariable<ulong> lastCarrier = new(Free);
        private readonly NetworkVariable<bool> grounded = new();
        private readonly NetworkVariable<bool> free = new();    // physics moves it: it flies, falls, rolls or lies
        private const float Flew = .4f;      // seconds after landing in which a catch still counts, the others see it late
        private static readonly System.Collections.Generic.List<OreItem> all = new();
        private float flewAt = float.NegativeInfinity;
        private double supportTime = double.NegativeInfinity;
        private Collider support;
        private PlayerCarry carrier;
        private Rigidbody body;
        private Collider shape;
        private CharacterController formerOwner;
        internal const double HoverSeconds = .5;
        private double fallAt;
        private double nextImpact;
        private bool heavySetDown;
        private bool resting;                // host: it lies still in an ore cart or on the moving train or lift, which holds it
        private float releaseBlend;
        private Vector3 gripPosition, gripScale;
        private Quaternion gripRotation;
        private Transform gripFloor;         // the train or the lift the hand was on, null = solid ground

        public bool IsCarried => carrierId.Value != Free;
        bool IResting.Resting { set => resting = value; }
        public bool CanPickUp => IsSpawned && !IsCarried && !broken.Value && !pledged.Value && grounded.Value;
        // It can also be caught in the air. Only the big crystal has to lie.
        internal bool CanGrab => CanPickUp || IsSpawned && !IsCarried && !broken.Value && !pledged.Value && !Heavy && free.Value;
        // It is the stake of a running game of roulette: nobody takes it and nothing damages it.
        private readonly NetworkVariable<bool> pledged = new();
        internal bool Pledged { get => pledged.Value; set => pledged.Value = value; }
        internal static IReadOnlyList<OreItem> All => all;
        internal bool InAir => CanGrab && !grounded.Value;
        public ulong LastCarrierId => lastCarrier.Value;
        internal Transform Visual => model.transform;
        internal HeavyCrystal Heavy { get; private set; }
        internal PlayerCarry Carrier => carrier;

        // IHandItem
        Transform IHandItem.Visual => Visual;
        string IHandItem.ShortName => amount.Value > 0 ? "CASH" : "ORE";
        bool IHandItem.IsTool => false;
        bool IHandItem.OneHanded => !Heavy;
        Vector3 IHandItem.Size => look ? look.bounds.size : Vector3.one * (OreCatalog.RadiusOf(WeightKg) * 2f);
        Vector3 IHandItem.Middle => look ? look.bounds.center : Vector3.zero;
        void IHandItem.ShowInHand(bool on) { }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            shape = GetComponent<Collider>();
            Heavy = GetComponent<HeavyCrystal>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                ClearSupport();
                pledged.Value = false;
            }
            all.Add(this);
            flewAt = float.NegativeInfinity;
            SpawnGem();
            carrierId.OnValueChanged += ChangeCarrier;
            ChangeCarrier(Free, carrierId.Value);
        }

        public override void OnNetworkDespawn()
        {
            carrierId.OnValueChanged -= ChangeCarrier;
            all.Remove(this);
            DespawnGem();
            RestoreCollision();
            fallAt = 0;
            nextImpact = 0;
            releaseBlend = 0f;
            if (carrier) carrier.Detach(this);
            carrier = null;
        }

        private void ChangeCarrier(ulong previous, ulong next)
        {
            RestoreCollision();
            fallAt = 0;
            releaseBlend = 0f;
            nextImpact = 0;
            if (carrier)
            {
                if (!IsCarried && carrier.IsOwner)
                {
                    formerOwner = carrier.GetComponent<CharacterController>();
                    // On a moving floor the place in the world would be left behind, and the ore would fly after it.
                    gripFloor = Platforms.Get(Platforms.Riding);
                    gripPosition = gripFloor ? gripFloor.InverseTransformPoint(Visual.position) : Visual.position;
                    gripRotation = gripFloor ? Quaternion.Inverse(gripFloor.rotation) * Visual.rotation : Visual.rotation;
                    gripScale = Visual.localScale;
                    releaseBlend = Heavy ? 0f : 1f;
                }
                carrier.Detach(this);
            }
            carrier = null;
            if (Heavy) shape.isTrigger = IsCarried;
            else shape.enabled = !IsCarried;
            // Hands can be closer than the player's collision radius, especially at a wall.
            if (formerOwner && formerOwner.enabled) Physics.IgnoreCollision(shape, formerOwner);
            if (IsServer) body.isKinematic = IsCarried;
            if (IsCarried) ResolveCarrier();
            else
            {
                Visual.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                Visual.localScale = Vector3.one;
                model.enabled = true;
            }
        }

        private void RestoreCollision()
        {
            if (formerOwner && formerOwner.enabled && shape.enabled)
                Physics.IgnoreCollision(shape, formerOwner, false);
            formerOwner = null;
        }

        private void LateUpdate()
        {
            if (IsCarried) return;
            if (!formerOwner)
            {
                if (releaseBlend > 0f)
                {
                    Visual.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    Visual.localScale = Vector3.one;
                    releaseBlend = 0f;
                }
                Punch();
                return;
            }
            // Ease the small first-person mesh into the released body without moving physics.
            if (releaseBlend > 0f)
            {
                releaseBlend = Mathf.MoveTowards(releaseBlend, 0f, Time.deltaTime / .12f);
                float t = Mathf.SmoothStep(0f, 1f, releaseBlend);
                Visual.SetPositionAndRotation(
                    Vector3.Lerp(transform.position, gripFloor ? gripFloor.TransformPoint(gripPosition) : gripPosition, t),
                    Quaternion.Slerp(transform.rotation, gripFloor ? gripFloor.rotation * gripRotation : gripRotation, t));
                Visual.localScale = Vector3.Lerp(Vector3.one, gripScale, t);
            }
            if (releaseBlend == 0f && (!formerOwner.enabled || !shape.bounds.Intersects(formerOwner.bounds)))
                RestoreCollision();
        }

        private void ResolveCarrier()
        {
            // On a late join the ore can arrive before its carrier.
            if (NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(carrierId.Value, out var player)
                && player.TryGetComponent(out carrier)) carrier.Attach(this);
            model.enabled = carrier != null;
        }

        private void Update()
        {
            if (!IsSpawned) return;
            TickBroken();
            if (!IsSpawned) return;
            if (!IsCarried)
            {
                // Out of the world, like a LooseItem: nobody can reach it, and it would fall and count as money for ever.
                if (IsServer && !body.isKinematic && transform.position.y < -20f && LooseKeeper.World && LooseKeeper.World.Fallen(transform.position))
                {
                    // Off the platform or down the shaft in the lobby: it turns up beside the old trolley.
                    if (GameServices.Day is DayManager day && day.ServerRescue(this)) return;
                    NetworkObject.Despawn();
                    return;
                }
                if (IsServer)
                {
                    grounded.Value = HasSupport();
                    free.Value = !body.isKinematic;
                    if (free.Value && !grounded.Value) flewAt = Time.time;
                }
                if (grounded.Value) fresh = false;
                return;
            }
            if (!carrier) ResolveCarrier();
            if (IsServer && carrier && !Heavy) body.position = carrier.WorldGrip;
        }

        private void ClearSupport()
        {
            support = null;
            supportTime = double.NegativeInfinity;
            grounded.Value = false;
        }

        private bool HasSupport()
        {
            if (body.isKinematic) return resting;
            // Sleeping bodies stop receiving collision callbacks until they wake.
            return support && support.enabled && support.gameObject.activeInHierarchy
                && (body.IsSleeping() || supportTime == Time.fixedTimeAsDouble)
                && Mathf.Abs(body.linearVelocity.y) < .6f;
        }

        private void OnCollisionStay(Collision collision)
        {
            if (heavySetDown) OnCollisionEnter(collision);
            else RecordSupport(collision);
        }

        private void RecordSupport(Collision collision)
        {
            if (!IsSpawned || !IsServer || body.isKinematic || collision.collider is CharacterController) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                // Ignore walls, ceilings and speculative contacts above the ground.
                if (contact.normal.y < .55f || contact.separation > .02f) continue;
                support = collision.collider;
                supportTime = Time.fixedTimeAsDouble;
                return;
            }
        }

        public void ServerInteract(ulong clientId)
        {
            if (!IsServer || !IsSpawned ||
                !NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) ||
                !client.PlayerObject || !client.PlayerObject.TryGetComponent<PlayerCarry>(out var player)
                || player.Loose || Heavy && player.Left != null) return;

            if (Heavy && IsCarried)
            {
                if (Heavy.TryJoin(player)) PickupRpc(transform.position);
                return;
            }
            // Two players may reach for it in the same moment. The first one has it, IsCarried turns the second one away.
            if (!CanGrab || !HasSupport() && (Heavy || body.isKinematic)) return;
            ClearSupport();
            if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
            SetCarrier(player);
            PickupRpc(transform.position);
        }

        // The ore in the air nearest to the aim, at most that far beside it. A small thing that flies is hard to point at.
        internal static OreItem Flying(Vector3 from, Vector3 aim, float reach, float beside)
        {
            OreItem best = null;
            foreach (var ore in all)
            {
                if (!ore || !ore.InAir || ore.Beside(from, aim, reach) is var off && off > beside) continue;
                beside = off;
                best = ore;
            }
            return best;
        }

        // Host: a player who sees the ore a moment late caught it where it was then.
        internal bool CaughtLate(Vector3 from, Vector3 aim, float reach, float beside) =>
            !Heavy && Time.time - flewAt < Flew && Beside(from, aim, reach) <= beside;

        // Metres between the ore and the way the hand reaches.
        private float Beside(Vector3 from, Vector3 aim, float reach)
        {
            var at = shape.bounds.center - from;
            return Vector3.Distance(at, aim * Mathf.Clamp(Vector3.Dot(at, aim), 0f, reach));
        }

        internal void SetCarrier(PlayerCarry player)
        {
            heavySetDown = resting = fresh = false;
            lastCarrier.Value = player.OwnerClientId;
            carrierId.Value = player.NetworkObjectId;
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PickupRpc(Vector3 point) => LocalSounds.Play(SoundId.OrePickup, point);

        public void Launch(Vector3 direction)
        {
            if (!IsServer) return;
            ClearSupport();
            fresh = true;
            body.linearVelocity = Vector3.up * 2.65f + direction * .66f;
            body.angularVelocity = new Vector3(3.2f, 1.7f, -2.6f);
        }

        // Host, right after ServerRelease.
        internal void Throw(Vector3 velocity)
        {
            body.linearVelocity = velocity;
            body.angularVelocity = Vector3.Cross(Vector3.up, velocity) * .5f;
        }

        internal void ServerRelease(Vector3 position, Quaternion rotation, bool hover)
        {
            if (!IsServer || !IsSpawned || !IsCarried) return;
            Place(position, rotation);
            heavySetDown = Heavy && hover;
            if (!hover) return;

            // The host waits before starting gravity. Pickup stays locked until landing.
            body.isKinematic = true;
            fallAt = Time.timeAsDouble + HoverSeconds;
        }

        private void FixedUpdate()
        {
            if (fallAt == 0 || !IsServer || !IsSpawned || Time.fixedTimeAsDouble < fallAt) return;
            fallAt = 0;
            body.isKinematic = false;
            body.WakeUp();
        }

        private void OnCollisionEnter(Collision collision)
        {
            RecordSupport(collision);
            if (!IsSpawned || !IsServer || body.isKinematic || collision.contactCount == 0 ||
                Time.fixedTimeAsDouble < nextImpact) return;
            var contact = collision.GetContact(0);
            // Normal speed reflects the actual fall, including shorter secondary bounces.
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            bool putDown = heavySetDown && contact.normal.y > .4f;
            if (speed < .65f && !putDown) return;
            if (putDown) heavySetDown = false;
            nextImpact = Time.fixedTimeAsDouble + .065;
            float strength = Mathf.InverseLerp(.65f, 10f, speed);
            if (putDown) strength = Mathf.Max(.67f, strength);
            // Speculative contacts can start just above a surface.
            var point = contact.point - contact.normal * Mathf.Max(0f, contact.separation);
            ImpactRpc(point, contact.normal, strength);
            if (!putDown) ServerDamage(speed, point);
            GameEvents.RaiseNoiseMade(new NoiseInfo
            {
                Kind = NoiseKind.ItemDrop, Position = point,
                Radius = putDown ? Mathf.Lerp(10f, 16f, strength) :
                    Mathf.Lerp(1.3f, Heavy ? 14f : 12f, Mathf.Sqrt(strength)), SourceClientId = LastCarrierId
            });
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void ImpactRpc(Vector3 point, Vector3 normal, float strength)
        {
            if (impactEffect)
                Instantiate(impactEffect, point, Quaternion.FromToRotation(Vector3.up, normal)).Play(strength, ChipLook, Amount > 0 ? "drop_cash" : "drop_ore", this);
        }

        public void ServerTeleport(Vector3 position)
        {
            if (!IsServer || !IsSpawned) return;
            nextImpact = 0;
            Place(position, body.rotation);
        }

        private void Place(Vector3 position, Quaternion rotation)
        {
            heavySetDown = resting = false;
            if (Heavy) Heavy.ClearPartner();
            ClearSupport();
            fallAt = 0;
            carrierId.Value = Free;
            body.isKinematic = false;
            body.position = position;
            body.rotation = rotation;
            GetComponent<NetworkTransform>().Teleport(position, rotation, transform.localScale);
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.WakeUp();
        }

        public void ServerConsume()
        {
            if (IsServer && IsSpawned) NetworkObject.Despawn();
        }
    }
}
