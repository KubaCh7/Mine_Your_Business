using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    [RequireComponent(typeof(NetworkObject))]
    public sealed class OreDeposit : NetworkBehaviour
    {
        [SerializeField] private MiningSettings settings;
        [SerializeField] private OreItem orePrefab;
        [SerializeField] private GameObject[] solids;
        [SerializeField] private ParticleSystem debris;
        private readonly NetworkVariable<int> strikes = new();

        public int OreTypeId => orePrefab.OreTypeId;
        public bool Depleted => strikes.Value >= settings.hitsToBreak;

        public override void OnNetworkSpawn()
        {
            strikes.OnValueChanged += OnDamage;
            SetVisible(!Depleted);
        }

        public override void OnNetworkDespawn() => strikes.OnValueChanged -= OnDamage;

        private void SetVisible(bool visible)
        {
            foreach (var solid in solids) solid.SetActive(visible);
        }

        private void OnDamage(int previous, int current)
        {
            if (!Depleted) return;
            SetVisible(false);
            // Late joiners start with the correct state without replaying the collapse.
            debris.Emit(38);
        }

        public bool ServerHit(Vector3 point)
        {
            if (!IsServer || !IsSpawned || Depleted) return false;
            strikes.Value++;
            if (!Depleted) return false;

            // Spawn once, inside the space vacated by the deposit. Only the server simulates the fall.
            var origin = transform.position + Vector3.up * 1.05f;
            var direction = Vector3.ProjectOnPlane(point - origin, Vector3.up).normalized;
            var item = Instantiate(orePrefab, origin, transform.rotation);
            item.NetworkObject.Spawn(true);
            item.Launch(direction);
            return true;
        }
    }
}
