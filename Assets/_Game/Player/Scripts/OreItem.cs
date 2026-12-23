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
        [SerializeField] private AudioClip impactClip;
        private readonly NetworkVariable<ulong> carrierId = new(Free);
        private readonly NetworkVariable<ulong> lastCarrier = new(Free);
        private PlayerCarry carrier;
        private Rigidbody body;
        private Collider shape;
        private CharacterController formerOwner;
        private const double HoverSeconds = .5;
        private double fallAt;
        private bool awaitingImpact;
        private float releaseBlend;
        private Vector3 gripPosition, gripScale;
        private Quaternion gripRotation;

        public int OreTypeId => oreTypeId;
        public bool IsCarried => carrierId.Value != Free;
        public ulong LastCarrierId => lastCarrier.Value;
        internal Transform Visual => model.transform;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            shape = GetComponent<Collider>();
        }

        public override void OnNetworkSpawn()
        {
            carrierId.OnValueChanged += ChangeCarrier;
            ChangeCarrier(Free, carrierId.Value);
        }

        public override void OnNetworkDespawn()
        {
            carrierId.OnValueChanged -= ChangeCarrier;
            RestoreCollision();
            fallAt = 0;
            awaitingImpact = false;
            releaseBlend = 0f;
            if (carrier) carrier.Detach(this);
            carrier = null;
        }

        private void ChangeCarrier(ulong previous, ulong next)
        {
            RestoreCollision();
            fallAt = 0;
            releaseBlend = 0f;
            awaitingImpact = false;
            if (carrier)
            {
                if (!IsCarried && carrier.IsOwner)
                {
                    formerOwner = carrier.GetComponent<CharacterController>();
                    gripPosition = Visual.position;
                    gripRotation = Visual.rotation;
                    gripScale = Visual.localScale;
                    releaseBlend = 1f;
                }
                carrier.Detach(this);
            }
            carrier = null;
            shape.enabled = !IsCarried;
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
            if (!IsSpawned || !IsCarried) return;
            if (!carrier) ResolveCarrier();
            if (IsServer && carrier) body.position = carrier.WorldGrip;
        }

        public void ServerInteract(ulong clientId)
        {
            if (!IsServer || !IsSpawned || IsCarried ||
                !NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) ||
                !client.PlayerObject || !client.PlayerObject.TryGetComponent<PlayerCarry>(out var player)
                || player.Holding) return;

            if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
            lastCarrier.Value = clientId;
            carrierId.Value = player.NetworkObjectId;
            PickupRpc(transform.position);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PickupRpc(Vector3 point) => LocalSounds.Play(SoundId.OrePickup, point);

        public void Launch(Vector3 direction)
        {
            if (!IsServer) return;
            body.linearVelocity = Vector3.up * 2.65f + direction * .66f;
            body.angularVelocity = new Vector3(3.2f, 1.7f, -2.6f);
        }

        internal void ServerRelease(Vector3 position, Quaternion rotation, bool hover)
        {
            if (!IsServer || !IsSpawned || !IsCarried) return;
            Place(position, rotation);
            awaitingImpact = !hover;
            if (!hover) return;

            // The ore is already free to pick up. Only the host controls when gravity starts.
            body.isKinematic = true;
            fallAt = Time.timeAsDouble + HoverSeconds;
        }

        private void FixedUpdate()
        {
            if (fallAt == 0 || !IsServer || !IsSpawned || Time.fixedTimeAsDouble < fallAt) return;
            fallAt = 0;
            body.isKinematic = false;
            body.WakeUp();
            awaitingImpact = true;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!IsServer || !awaitingImpact || collision.contactCount == 0) return;
            awaitingImpact = false;
            var contact = collision.GetContact(0);
            // Speculative contacts can start just above a surface.
            var point = contact.point - contact.normal * Mathf.Max(0f, contact.separation);
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            ImpactRpc(point, Mathf.InverseLerp(1f, 8f, speed));
            GameEvents.RaiseNoiseMade(new NoiseInfo
            {
                Kind = NoiseKind.ItemDrop, Position = point,
                Radius = 4f, SourceClientId = LastCarrierId
            });
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void ImpactRpc(Vector3 point, float strength)
        {
            if (!impactClip) return;
            // Keep the tail at the contact point even if the ore is picked up immediately.
            var source = new GameObject("Ore impact").AddComponent<AudioSource>();
            source.transform.position = point;
            source.clip = impactClip;
            source.spatialBlend = .85f;
            source.dopplerLevel = 0f;
            source.minDistance = 2f;
            source.maxDistance = 15f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.volume = Mathf.Lerp(.38f, 1f, strength);
            source.pitch = Mathf.Lerp(1.03f, .87f, strength);
            source.Play();
            Destroy(source.gameObject, impactClip.length / source.pitch + .1f);
        }

        public void ServerTeleport(Vector3 position)
        {
            if (!IsServer || !IsSpawned) return;
            awaitingImpact = false;
            Place(position, body.rotation);
        }

        private void Place(Vector3 position, Quaternion rotation)
        {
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
