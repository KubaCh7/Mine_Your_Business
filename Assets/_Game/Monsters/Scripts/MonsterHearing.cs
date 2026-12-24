using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    // Only the server subscribes. Remember the sound, never the player who made it.
    public sealed class MonsterHearing : MonoBehaviour
    {
        private MonsterAI listener;
        private float strength, heardAt;

        internal void Listen(MonsterAI owner)
        {
            Forget();
            listener = owner;
            GameEvents.NoiseMade += OnNoise;
        }

        internal void Forget()
        {
            GameEvents.NoiseMade -= OnNoise;
            listener = null;
            strength = 0;
        }

        private void OnDestroy() => Forget();

        private void OnNoise(NoiseInfo noise)
        {
            if (!listener || !listener.IsSpawned || !listener.IsServer || !listener.isActiveAndEnabled) return;
            float distance = Vector3.Distance(transform.position, noise.Position);
            if (!(distance < noise.Radius) || float.IsInfinity(noise.Radius)) return;

            // Strong nearby sounds hold attention briefly. A weak bounce cannot steal a fresh strike.
            float score = noise.Radius - .75f * distance;
            float remaining = 1 - Mathf.Clamp01((Time.time - heardAt) / listener.Settings.attentionTime);
            if (score < strength * remaining || !listener.Investigate(noise.Position)) return;
            strength = score;
            heardAt = Time.time;
        }
    }
}
