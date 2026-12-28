using MineYourBusiness.Core;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    // Server-only perception. A sound supplies a position, never a live player target.
    public sealed class MonsterHearing : MonoBehaviour
    {
        private MonsterAI listener;
        private float heardAt, nextPulse, priority, nextHint;
        private Vector3 bearing;
        public float Anger { get; private set; }
        public bool Silent => Time.time - heardAt > listener.Settings.silenceDelay;

        internal void Listen(MonsterAI owner)
        {
            Forget();
            listener = owner;
            heardAt = float.NegativeInfinity;
            nextPulse = priority = Anger = nextHint = 0;
            GameEvents.NoiseMade += OnNoise;
            LocalSounds.Requested += OnLocalSound;
        }

        internal void Forget()
        {
            GameEvents.NoiseMade -= OnNoise;
            LocalSounds.Requested -= OnLocalSound;
            listener = null;
        }

        private void OnDestroy() => Forget();

        internal void CoolDown(float dt)
        {
            if (Silent) Anger = Mathf.Max(0, Anger - dt / listener.Settings.calmSeconds);
        }

        private void OnLocalSound(SoundId id, Vector3 point)
        {
            // Pickup has no dedicated NoiseKind. Steps and mining already raise their own events.
            if (id == SoundId.OrePickup) OnNoise(new NoiseInfo { Position = point, Radius = .22f });
        }

        private void Hint(Vector3 direction, float clarity, bool investigate)
        {
            if (Time.time < nextHint || Time.time < nextPulse) return;
            nextHint = Time.time + listener.Settings.faintInterval;
            // Never replace a live pursuit, identify a player, or reset the silence timer.
            if (listener.CueAge < listener.Settings.earHold && Mathf.Abs(listener.EarCue.w) > .18f) return;
            listener.Glance(direction, Mathf.Clamp01(clarity));
            if (investigate)
            {
                float bias = Random.Range(.48f, .9f) * listener.Settings.bearingError * (1 - clarity);
                var guess = Quaternion.AngleAxis(Random.value < .5f ? -bias : bias, transform.up) * direction;
                listener.Investigate(guess, clarity);
            }
        }

        private void OnNoise(NoiseInfo noise)
        {
            if (!listener || !listener.IsSpawned || !listener.IsServer || !listener.isActiveAndEnabled) return;
            bool voice = noise.Kind == NoiseKind.Voice;
            var receiver = transform.position + (voice ? transform.up * .92f : Vector3.zero);
            Vector3 delta = noise.Position - receiver;
            float distance = delta.magnitude;
            var cfg = listener.Settings;
            if (!(noise.Radius > 0) || !float.IsFinite(noise.Radius) || !float.IsFinite(distance)) return;
            bool sneak = noise.Kind == NoiseKind.Footstep && noise.Radius < 1;
            float range = sneak ? cfg.crouchRange * Mathf.Clamp(noise.Radius / .72f, .8f, 1.15f)
                                : noise.Radius * cfg.hearingMultiplier;
            // Faint footsteps can guide a short investigation, not one across the entire mine.
            if (noise.Kind == NoiseKind.Footstep && distance > range * 1.65f) return;
            bool faint = noise.Radius < .4f || distance >= range;
            bool direct = AcousticWall.Trace(noise.Position, receiver, faint ?
                Mathf.Min(48, distance + 6) : range,
                out var echo, out var secondary);
            if (listener.LocateScrape(noise, direct, distance)) return;
            float transmission = direct ? 1f : .21f;
            if (!direct && echo.gain > .08f)
            {
                delta = echo.point - receiver;
                distance = delta.magnitude;
                transmission = Mathf.Max(transmission, echo.gain + .34f);
            }
            else if (!direct && distance > range * transmission) faint = true;
            if (faint)
            {
                float clarity = Mathf.Min(1, noise.Radius / .72f) * transmission / (1 + distance / Mathf.Max(1, range));
                bool enough = voice ? clarity > .24f && noise.Radius >= 2 && distance < range * 1.65f
                                    : noise.Radius >= .4f;
                Hint(delta, clarity, enough && distance >= cfg.distantRange);
                return;
            }
            float proximity = 1 - Mathf.Clamp01(distance / range);
            float intensity = Mathf.Clamp01(noise.Radius / cfg.loudRadius) * (.66f + .34f * proximity);
            if (voice)
            {
                // Speech loses definition at the edge of its range. A close whisper still turns ears.
                intensity = Mathf.Clamp01(noise.Radius / cfg.loudRadius) * (.18f + .82f * proximity);
            }
            // Near-field steps and heavy drops stand out even if their range is modest.
            if (noise.Kind == NoiseKind.Footstep && noise.Radius > 1)
                intensity = Mathf.Max(intensity, .48f + .52f * proximity);
            if (sneak) intensity = .22f + .51f * proximity;
            if (noise.Kind == NoiseKind.ItemDrop || noise.Kind == NoiseKind.CrystalDrag)
                intensity = Mathf.Max(intensity, .42f + .58f * proximity);
            intensity = Mathf.Clamp01(intensity * (transmission + .18f * (echo.gain + secondary.gain)));
            if (voice && intensity < .12f)
            {
                Hint(delta, intensity / .12f, false);
                return;
            }
            // Ears follow the arriving wave, even when the current action cannot be interrupted.
            listener.RecordLoudness(noise.Radius / cfg.loudRadius * transmission * (.48f + .52f * proximity));
            listener.SignalEars(delta, intensity, direct && distance < cfg.probeReach + .65f);
            // A sharp break cuts through recent footsteps. With no direct path, follow the reflection.
            if (noise.Kind == NoiseKind.ItemDrop && noise.Radius >= cfg.crashRadius && intensity >= .2f)
            {
                heardAt = Time.time;
                nextPulse = Time.time + .16f;
                bearing = delta.normalized;
                priority = intensity;
                Anger = Mathf.Max(Anger, Mathf.Lerp(cfg.moveThreshold, 1, intensity * .9f));
                listener.InvestigateCrash(transform.position + delta);
                return;
            }
            float memory = Mathf.Clamp01(1 - (Time.time - heardAt) / cfg.silenceDelay);
            // Collapse simultaneous bounces and continuous voice samples into pulses.
            if (Time.time < nextPulse && intensity <= priority) return;
            if (intensity < priority * memory * .72f) return;
            float gain = Mathf.Pow(intensity, 1.15f) * cfg.angerPerHit;
            if (voice && direct && intensity > .76f)
                gain = Mathf.Max(gain, cfg.moveThreshold + .06f);
            // A clear nearby stride is enough to interrupt patrol. Crouching stays quiet.
            if (direct && !sneak && noise.Kind == NoiseKind.Footstep &&
                (distance < cfg.chargeRange + .8f || noise.Radius >= 9f))
                gain = Mathf.Max(gain, cfg.moveThreshold + .12f);
            // A heavy landing or a boulder hitting the ground nearby warrants immediate movement.
            if (direct && distance < 4.5f && noise.Radius >= 10 &&
                (noise.Kind == NoiseKind.ItemDrop || noise.Kind == NoiseKind.Footstep))
                gain = Mathf.Max(gain, cfg.moveThreshold + .08f);
            if (sneak && direct && distance < 1.65f) gain = Mathf.Max(gain, .25f);
            if (Time.time < nextPulse) gain = Mathf.Max(0, gain - Mathf.Pow(priority, 1.15f) * cfg.angerPerHit);
            if (Time.time - heardAt > cfg.silenceDelay) bearing = Vector3.zero;
            nextPulse = Time.time + .16f;
            heardAt = Time.time;
            priority = intensity;
            Anger = Mathf.Clamp01(Anger + gain);

            // Repeated loud pulses resolve the bearing. Quiet sounds give a biased, imprecise turn.
            float cue = direct ? Mathf.Clamp01(echo.gain + secondary.gain) : 0;
            float uncertainty = cfg.bearingError * (1 - Anger) * (1 - .72f * intensity) * (1 - .36f * cue);
            if (direct && Anger >= cfg.moveThreshold)
                uncertainty *= Mathf.InverseLerp(1f, 5f, distance);
            float error = Random.Range(.52f, 1f) * uncertainty * (Random.value < .5f ? -1 : 1);
            var perceived = Quaternion.AngleAxis(error, transform.up) * delta.normalized;
            bearing = Vector3.Dot(bearing, perceived) > .4f ? Vector3.Slerp(bearing, perceived, .58f) : perceived;
            var direction = Vector3.Slerp(bearing, delta.normalized, Mathf.SmoothStep(0, 1, Anger));
            listener.Hear(transform.position + direction * distance, noise, direct);
        }
    }
}
