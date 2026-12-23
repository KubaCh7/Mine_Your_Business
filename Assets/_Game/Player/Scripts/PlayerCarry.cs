using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    public sealed class PlayerCarry : NetworkBehaviour
    {
        private const float GripDistance = .52f;
        private const float OreRadius = .32f;
        private readonly RaycastHit[] obstacles = new RaycastHit[8];
        public OreItem Held { get; private set; }
        public bool Holding => Held != null;
        public Vector3 WorldGrip => transform.TransformPoint(0, 1.08f, GripDistance);

        internal void Attach(OreItem item)
        {
            Held = item;
            GetComponent<Pickaxe>().Stow();
        }

        internal void Detach(OreItem item)
        {
            if (Held == item) Held = null;
        }

        public override void OnNetworkDespawn()
        {
            if (Holding && Held.IsServer && Held.IsSpawned && !NetworkManager.ShutdownInProgress)
                Held.ServerRelease(ReleasePoint(), transform.rotation, hover: false);
            Held = null;
        }

        private Vector3 ReleasePoint()
        {
            // Only retract the grip if it would put the ore through a wall. No floor required.
            Vector3 forward = transform.forward;
            Vector3 start = WorldGrip - forward * GripDistance;
            float distance = GripDistance;
            int count = Physics.SphereCastNonAlloc(start, OreRadius, forward, obstacles, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == obstacles.Length) return start;
            for (int i = 0; i < count; i++)
            {
                if (obstacles[i].collider.transform.IsChildOf(transform)) continue;
                distance = Mathf.Min(distance, Mathf.Max(0f, obstacles[i].distance - .01f));
            }
            return start + forward * distance;
        }

        internal void ServerDrop()
        {
            if (!IsServer || !Holding) return;
            Held.ServerRelease(ReleasePoint(), transform.rotation, hover: true);
        }
    }
}
