using UnityEngine;

namespace MineYourBusiness.Player
{
    internal interface IVaultReceiver
    {
        void ServerPush(Vector3 push, float seconds, float pitch);
    }

    // Integrate displacement rather than velocity. A blocked step is consumed
    // immediately, so no stored force can launch the miner when the wall ends.
    internal struct VaultImpact
    {
        private readonly Vector3 displacement;
        private readonly float seconds, pitch;
        private float progress;
        internal bool Active => seconds > 0 && progress < 1;
        internal float Pitch => Active ? pitch * PlayerHealth.Ease(0, .2f, progress) *
            (1 - PlayerHealth.Ease(.2f, 1, progress)) : 0;

        internal VaultImpact(Vector3 push, float seconds, float pitch)
        {
            displacement = push;
            this.seconds = seconds;
            this.pitch = pitch;
            progress = 0;
        }

        internal Vector3 Advance(float dt)
        {
            if (!Active) return Vector3.zero;
            float before = 1 - progress;
            progress = Mathf.Clamp01(progress + dt / seconds);
            float after = 1 - progress;
            return displacement * (before * before * before - after * after * after);
        }
    }
}
