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
        private readonly NetworkVariable<ulong> carrierId = new(Free);
        private readonly NetworkVariable<ulong> lastCarrier = new(Free);
        private PlayerCarry carrier;
        private Rigidbody body;
        private Collider shape;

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
            if (carrier) carrier.Detach(this);
            carrier = null;
        }

        private void ChangeCarrier(ulong previous, ulong next)
        {
            if (carrier) carrier.Detach(this);
            carrier = null;
            shape.enabled = !IsCarried;
            if (IsServer) body.isKinematic = IsCarried;
            if (IsCarried) ResolveCarrier();
            else
            {
                Visual.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                Visual.localScale = Vector3.one;
                model.enabled = true;
            }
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

            body.linearVelocity = body.angularVelocity = Vector3.zero;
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

        public void ServerTeleport(Vector3 position)
        {
            if (!IsServer || !IsSpawned) return;
            carrierId.Value = Free;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.position = position;
            GetComponent<NetworkTransform>().Teleport(position, body.rotation, transform.localScale);
            body.WakeUp();
        }

        public void ServerConsume()
        {
            if (IsServer && IsSpawned) NetworkObject.Despawn();
        }
    }
}
