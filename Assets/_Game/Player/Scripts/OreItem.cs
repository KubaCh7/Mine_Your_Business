using MineYourBusiness.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace MineYourBusiness.Player
{
    [RequireComponent(typeof(NetworkObject), typeof(Rigidbody), typeof(NetworkTransform))]
    public sealed class OreItem : NetworkBehaviour, ICargo, IInteractable
    {
        private const ulong Free = ulong.MaxValue;
        [SerializeField, Min(1)] private int oreTypeId = 1;
        [SerializeField] private MeshRenderer model;
        [SerializeField] private OreImpact impactEffect;
        private readonly NetworkVariable<ulong> carrierId = new(Free);
        private readonly NetworkVariable<ulong> lastCarrier = new(Free);
        private readonly NetworkVariable<bool> grounded = new();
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
        private float releaseBlend;
        private Vector3 gripPosition, gripScale;
        private Quaternion gripRotation;

        public int OreTypeId => oreTypeId;
        public bool IsCarried => carrierId.Value != Free;
        public bool CanPickUp => IsSpawned && !IsCarried && grounded.Value;
        public ulong LastCarrierId => lastCarrier.Value;
        internal Transform Visual => model.transform;
        internal HeavyCrystal Heavy { get; private set; }
        internal PlayerCarry Carrier => carrier;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            shape = GetComponent<Collider>();
            Heavy = GetComponent<HeavyCrystal>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) ClearSupport();
            carrierId.OnValueChanged += ChangeCarrier;
            ChangeCarrier(Free, carrierId.Value);
        }

        public override void OnNetworkDespawn()
        {
            carrierId.OnValueChanged -= ChangeCarrier;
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
                    gripPosition = Visual.position;
                    gripRotation = Visual.rotation;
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
                return;
            }
            // Ease the small first-person mesh into the released body without moving physics.
            if (releaseBlend > 0f)
            {
                releaseBlend = Mathf.MoveTowards(releaseBlend, 0f, Time.deltaTime / .12f);
                float t = Mathf.SmoothStep(0f, 1f, releaseBlend);
                Visual.SetPositionAndRotation(
                    Vector3.Lerp(transform.position, gripPosition, t),
                    Quaternion.Slerp(transform.rotation, gripRotation, t));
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
            if (!IsCarried)
            {
                if (IsServer) grounded.Value = HasSupport();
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
            // Sleeping bodies stop receiving collision callbacks until they wake.
            return !body.isKinematic && support && support.enabled && support.gameObject.activeInHierarchy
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
                || player.Occupied) return;

            if (Heavy && IsCarried)
            {
                if (Heavy.TryJoin(player)) PickupRpc(transform.position);
                return;
            }
            if (!CanPickUp || !HasSupport()) return;
            ClearSupport();
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            SetCarrier(player);
            PickupRpc(transform.position);
        }

        internal void SetCarrier(PlayerCarry player)
        {
            heavySetDown = false;
            lastCarrier.Value = player.OwnerClientId;
            carrierId.Value = player.NetworkObjectId;
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PickupRpc(Vector3 point) => LocalSounds.Play(SoundId.OrePickup, point);

        public void Launch(Vector3 direction)
        {
            if (!IsServer) return;
            ClearSupport();
            body.linearVelocity = Vector3.up * 2.65f + direction * .66f;
            body.angularVelocity = new Vector3(3.2f, 1.7f, -2.6f);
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

        private Vector3 previousProjectile;
        private bool trackingProjectile, hitWolf;
        private void FixedUpdate()
        {
            if(IsServer && IsSpawned)
            {
                var position=body.position;
                if(!IsCarried && !body.isKinematic)
                {
                    if(trackingProjectile && !hitWolf)
                    {
                        var ring=Monsters.BriarRing.Active;
                        if(ring && ring.ServerProjectile(previousProjectile,position,
                            body.linearVelocity.magnitude,LastCarrierId,shape.bounds.extents.magnitude*.4f))
                        {
                            hitWolf=true;
                            body.linearVelocity=-body.linearVelocity*.24f+Vector3.up;
                        }
                    }
                    trackingProjectile=true;
                }
                else { trackingProjectile=false; hitWolf=false; }
                previousProjectile=position;
            }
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
                Instantiate(impactEffect, point, Quaternion.FromToRotation(Vector3.up, normal)).Play(strength);
        }

        public void ServerTeleport(Vector3 position)
        {
            if (!IsServer || !IsSpawned) return;
            nextImpact = 0;
            Place(position, body.rotation);
        }

        private void Place(Vector3 position, Quaternion rotation)
        {
            previousProjectile=position;
            trackingProjectile=true;
            hitWolf=false;
            heavySetDown = false;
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
