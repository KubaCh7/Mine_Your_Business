using MineYourBusiness.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace MineYourBusiness.Player
{
    [RequireComponent(typeof(NetworkObject), typeof(Rigidbody), typeof(NetworkTransform))]
    public sealed class OreItem : NetworkBehaviour, ICargo
    {
        [SerializeField, Min(1)] private int oreTypeId = 1;
        public int OreTypeId => oreTypeId;
        public bool IsCarried => false;
        public ulong LastCarrierId => ulong.MaxValue;

        public void Launch(Vector3 direction)
        {
            if (!IsServer) return;
            var body = GetComponent<Rigidbody>();
            body.linearVelocity = Vector3.up * 2.65f + direction * .66f;
            body.angularVelocity = new Vector3(3.2f, 1.7f, -2.6f);
        }

        public void ServerTeleport(Vector3 position)
        {
            if (!IsServer || !IsSpawned) return;
            var body = GetComponent<Rigidbody>();
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.position = position;
            GetComponent<NetworkTransform>().Teleport(position, body.rotation, transform.localScale);
        }

        public void ServerConsume()
        {
            if (IsServer && IsSpawned) NetworkObject.Despawn();
        }
    }
}
