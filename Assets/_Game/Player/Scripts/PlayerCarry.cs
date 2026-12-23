using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    public sealed class PlayerCarry : NetworkBehaviour
    {
        // Clearance for the convex ore collider in any orientation.
        private const float Radius = .34f;
        private readonly RaycastHit[] obstacles = new RaycastHit[8];
        public OreItem Held { get; private set; }
        public bool Holding => Held != null;
        public Vector3 WorldGrip => transform.TransformPoint(0, 1.08f, .52f);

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
            {
                if (!TryDropPoint(out var point)) point = transform.position + Vector3.up * .65f;
                Held.ServerTeleport(point);
            }
            Held = null;
        }

        public bool TryDropPoint(out Vector3 point)
        {
            // Sweep out from the chest first, then down to the nearest supporting surface.
            var start = transform.position + Vector3.up * 1.18f;
            var forward = transform.forward;
            const float distance = 1.24f;
            point = default;
            float clear = distance;
            int count = Physics.SphereCastNonAlloc(start, Radius, forward, obstacles, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == obstacles.Length) return false;
            for (int i = 0; i < count; i++)
            {
                if (obstacles[i].collider.transform.IsChildOf(transform)) continue;
                clear = Mathf.Min(clear, obstacles[i].distance - .045f);
            }
            if (clear < .78f) return false;

            var above = start + forward * clear;
            if (!Physics.SphereCast(above, Radius, Vector3.down, out var ground, 2.25f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            point = above + Vector3.down * Mathf.Max(0, ground.distance - .045f);
            return !Physics.CheckSphere(point, Radius, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
        }

        internal void ServerDrop()
        {
            if (!IsServer || !Holding || !TryDropPoint(out var point)) return;
            Held.ServerTeleport(point);
            GameEvents.RaiseNoiseMade(new NoiseInfo
            {
                Kind = NoiseKind.ItemDrop, Position = point, Radius = 4f, SourceClientId = OwnerClientId
            });
        }
    }
}
