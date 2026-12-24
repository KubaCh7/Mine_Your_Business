using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    // Server-only perception. A sound supplies a position, never a live player target.
    public sealed class MonsterHearing : MonoBehaviour
    {
        private MonsterAI listener;
        private float heardAt, nextPulse, priority;
        private Vector3 bearing;
        public float Anger { get; private set; }
        public bool Silent => Time.time - heardAt > listener.Settings.silenceDelay;

        internal void Listen(MonsterAI owner)
        {
            Forget();
            listener = owner;
            heardAt = float.NegativeInfinity;
            nextPulse = priority = Anger = 0;
            GameEvents.NoiseMade += OnNoise;
        }

        internal void Forget()
        {
            GameEvents.NoiseMade -= OnNoise;
            listener = null;
        }

        private void OnDestroy() => Forget();

        internal void CoolDown(float dt)
        {
            if (Silent) Anger = Mathf.Max(0, Anger - dt / listener.Settings.calmSeconds);
        }

        private void OnNoise(NoiseInfo noise)
        {
            if (!listener || !listener.IsSpawned || !listener.IsServer || !listener.isActiveAndEnabled) return;
            Vector3 delta = noise.Position - transform.position;
            float distance = delta.magnitude;
            if (!(distance < noise.Radius) || float.IsInfinity(noise.Radius)) return;

            var cfg = listener.Settings;
            float intensity = Mathf.Clamp01(noise.Radius / cfg.loudRadius) * (1f - .38f * distance / noise.Radius);
            float memory = Mathf.Clamp01(1 - (Time.time - heardAt) / cfg.silenceDelay);
            // Collapse simultaneous bounces and continuous voice samples into pulses.
            if (Time.time < nextPulse && intensity <= priority) return;
            if (intensity < priority * memory * .72f) return;
            float gain = Mathf.Pow(intensity, 1.35f) * cfg.angerPerHit;
            if (Time.time < nextPulse) gain = Mathf.Max(0, gain - Mathf.Pow(priority, 1.35f) * cfg.angerPerHit);
            if (Time.time - heardAt > cfg.silenceDelay) bearing = Vector3.zero;
            nextPulse = Time.time + .16f;
            heardAt = Time.time;
            priority = intensity;
            Anger = Mathf.Clamp01(Anger + gain);

            // Repeated loud pulses resolve the bearing. Quiet sounds give a biased, imprecise turn.
            float uncertainty = cfg.bearingError * (1 - Anger) * (1 - .5f * intensity);
            float error = Random.Range(.52f, 1f) * uncertainty * (Random.value < .5f ? -1 : 1);
            var perceived = Quaternion.AngleAxis(error, transform.up) * delta.normalized;
            bearing = Vector3.Dot(bearing, perceived) > .4f ? Vector3.Slerp(bearing, perceived, .58f) : perceived;
            var direction = Vector3.Slerp(bearing, delta.normalized, Mathf.SmoothStep(0, 1, Anger));
            listener.Hear(transform.position + direction * distance);
        }
    }
}
