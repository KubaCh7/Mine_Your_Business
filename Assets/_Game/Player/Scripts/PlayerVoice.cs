using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Optional level-only input. A voice chat provider can instead raise NoiseMade directly.
    [RequireComponent(typeof(PlayerHealth))]
    public sealed class PlayerVoice : NetworkBehaviour
    {
        [SerializeField] private PlayerSettings settings;
        private PlayerHealth health;
        private double nextAllowed;
        internal bool CanReport => IsSpawned && IsOwner && health && health.IsAlive;

        public override void OnNetworkSpawn()
        {
            health = GetComponent<PlayerHealth>();
            nextAllowed = 0;
        }

        internal void Report(byte level)
        {
            if (level != 0 && CanReport) LevelRpc(level);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Unreliable)]
        private void LevelRpc(byte level)
        {
            if (level == 0 || !IsSpawned || !health.IsAlive || !NetworkObject.IsPlayerObject) return;
            double now = Time.unscaledTimeAsDouble;
            if (now < nextAllowed) return;
            nextAllowed = now + .16;
            // Both the position and the maximum audible radius are determined by the host.
            float strength = level / 255f;
            GameEvents.RaiseNoiseMade(new NoiseInfo
            {
                Kind = NoiseKind.Voice, SourceClientId = OwnerClientId,
                Position = transform.position + Vector3.up * (health.ChestHeight + .45f),
                Radius = Mathf.Lerp(.15f, settings.voiceNoiseRadius, strength * strength) * health.NoiseMultiplier
            });
        }
    }
}
