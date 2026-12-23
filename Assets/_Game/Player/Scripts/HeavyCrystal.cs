using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // OreItem owns the first grip, ground checks, impacts and the ICargo lifecycle.
    [RequireComponent(typeof(OreItem))]
    public sealed class HeavyCrystal : NetworkBehaviour
    {
        private const ulong Empty = ulong.MaxValue;
        [SerializeField] private CrystalSettings settings;
        private readonly NetworkVariable<ulong> partnerId = new(Empty);
        private readonly RaycastHit[] hits = new RaycastHit[12];
        private PlayerCarry partner;
        private OreItem ore;
        private Rigidbody body;
        private Vector3 previous;
        private float dragged;
        public bool Paired => partnerId.Value != Empty;
        public float DragSpeed => settings.dragSpeed;

        private void Awake()
        {
            ore = GetComponent<OreItem>();
            body = GetComponent<Rigidbody>();
        }

        public override void OnNetworkSpawn()
        {
            partnerId.OnValueChanged += ChangePartner;
            ChangePartner(Empty, partnerId.Value);
        }

        public override void OnNetworkDespawn()
        {
            partnerId.OnValueChanged -= ChangePartner;
            if (partner) partner.Detach(ore);
            partner = null;
        }

        private void ChangePartner(ulong before, ulong after)
        {
            if (partner && partner != ore.Carrier) partner.Detach(ore);
            partner = null;
            if (Paired && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(after, out var obj)
                && obj.TryGetComponent(out partner)) partner.Attach(ore);
        }

        internal bool TryJoin(PlayerCarry player)
        {
            if (!IsServer || Paired || !ore.Carrier || player.Holding ||
                Vector3.Distance(ore.Carrier.transform.position, player.transform.position) > settings.maxSeparation)
                return false;
            partnerId.Value = player.NetworkObjectId;
            return true;
        }

        internal void ClearPartner() => partnerId.Value = Empty;

        internal void Leave(PlayerCarry player, bool hover)
        {
            if (!IsServer || !ore.IsCarried) return;
            if (player == partner) ClearPartner();
            else if (player == ore.Carrier)
            {
                if (partner && partner.IsSpawned)
                {
                    ore.SetCarrier(partner);
                    ClearPartner();
                }
                else ore.ServerRelease(body.position, body.rotation, hover);
            }
        }

        private void Update()
        {
            if (Paired && !partner && IsSpawned) ChangePartner(Empty, partnerId.Value);
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !ore.Carrier)
            {
                dragged = 0f;
                previous = body.position;
                return;
            }
            var first = ore.Carrier.transform;
            if (Paired && (!partner || !partner.IsSpawned ||
                Vector3.Distance(first.position, partner.transform.position) > settings.maxSeparation))
                ClearPartner();

            var start = first.position + Vector3.up;
            var target = first.position + first.forward * 1.12f + Vector3.up * .52f;
            if (partner)
            {
                target = (first.position + partner.transform.position) * .5f + Vector3.up * 1.05f;
                // Side by side, hold it out in front. Facing each other, hold it between players.
                target += (first.forward + partner.transform.forward) * .43f;
            }
            var offset = target - start;
            float distance = offset.magnitude;
            int count = Physics.SphereCastNonAlloc(start, .48f, offset.normalized, hits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider is CharacterController) continue;
                distance = Mathf.Min(distance, Mathf.Max(0, hits[i].distance - .02f));
            }
            target = start + offset.normalized * distance;
            if (!partner && Physics.Raycast(target + Vector3.up * .4f, Vector3.down, out var floor,
                    1.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                target.y = floor.point.y + .51f;

            body.position = Vector3.MoveTowards(body.position, target, 10f * Time.fixedDeltaTime);
            if (!partner)
            {
                dragged += Vector3.ProjectOnPlane(body.position - previous, Vector3.up).magnitude;
                if (dragged >= .8f)
                {
                    dragged = 0;
                    GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.CrystalDrag,
                        Position = body.position, Radius = settings.noiseRadius, SourceClientId = ore.Carrier.OwnerClientId });
                }
            }
            else dragged = 0;
            previous = body.position;
        }
    }
}
