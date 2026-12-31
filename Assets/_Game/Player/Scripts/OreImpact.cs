using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    [RequireComponent(typeof(ParticleSystem), typeof(AudioSource))]
    public sealed class OreImpact : MonoBehaviour
    {
        private readonly List<ParticleCollisionEvent> contacts = new();
        private ParticleSystem chips;
        [SerializeField] private AudioSource grit;
        private float nextTick;
        private static SoundVariation impacts, fragments;
        private float gritGain;

        // Impacts that still ring. When a backpack is poured out, ores land on one another and every one of them has its
        // own sound: together they were louder than a computer can play.
        private struct Ringing { public AudioSource Source; public Component Thing; public string Name; public Vector3 Point; public float At, Length, Gain; }
        private static readonly List<Ringing> ringing = new();
        private const float Together = .8f, Near = 6f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget() => ringing.Clear();

        // How loud the same sound of other things still is around a point, 0 = quiet.
        internal static float Crowd(string name, Vector3 point, Component except = null)
        {
            float sum = 0;
            for (int i = ringing.Count - 1; i >= 0; i--)
            {
                var one = ringing[i];
                float left = 1 - (Time.time - one.At) / one.Length;
                if (!one.Source || left <= 0) { ringing.RemoveAt(i); continue; }
                if (Among(one, name, point, except)) sum += one.Gain * left * left;
            }
            return sum;
        }

        private static bool Among(Ringing one, string name, Vector3 point, Component except) =>
            one.Name == name && (!except || one.Thing != except) && (one.Point - point).sqrMagnitude < Near * Near;

        // The loudness that fits next to the others. The louder one wins: either the others step back or the new one does.
        // A thing never competes with itself, so a single ore sounds as it always did.
        private static float Fit(string name, Vector3 point, Component thing, float gain)
        {
            float others = Crowd(name, point, thing);
            if (others <= 0 || others + gain <= Together) return gain;
            if (gain <= others) return Mathf.Max(0, Together - others);
            float back = Mathf.Max(.2f, (Together - gain) / others);
            for (int i = 0; i < ringing.Count; i++)
            {
                var one = ringing[i];
                if (!Among(one, name, point, thing)) continue;
                one.Source.volume *= back;
                one.Gain *= back;
                ringing[i] = one;
            }
            return gain;
        }

        // recording: a sound of SoundFiles that is heard instead of the own one
        // thing: what has fallen
        public void Play(float strength, Material chipLook = null, string recording = null, Component thing = null)
        {
            if (chipLook) GetComponent<ParticleSystemRenderer>().sharedMaterial = chipLook;
            var hit = GetComponent<AudioSource>();
            hit.maxDistance = Mathf.Lerp(6f, 22f, strength);
            var recorded = recording != null ? Audio.SoundBank.Get(recording) : null;
            float gain = Fit(recording, transform.position, thing, Mathf.Lerp(.16f, 1f, Mathf.Sqrt(strength)));
            impacts.Play(hit, recorded ? recorded : hit.clip, recorded ? Mathf.Lerp(1.1f, .86f, strength) : Mathf.Lerp(1.24f, .77f, strength),
                gain * CaveTest.Options.Effects, .047f);
            if (hit.clip) ringing.Add(new Ringing { Source = hit, Thing = thing, Name = recording, Point = transform.position,
                At = Time.time, Length = hit.clip.length / hit.pitch, Gain = gain });
            Audio.SoundCheck.Write(recording ?? "impact", transform.position, hit.volume, false);

            gritGain = hit.volume * .18f;
            nextTick = Time.time + .09f;
            chips = GetComponent<ParticleSystem>();
            var main = chips.main;
            float size = Mathf.Lerp(.032f, .115f, strength);
            main.startSize = new ParticleSystem.MinMaxCurve(size * .45f, size);
            float speed = Mathf.Lerp(1.1f, 4.3f, strength);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * .55f, speed);
            chips.Emit(Mathf.RoundToInt(Mathf.Lerp(3, 38, strength)));
            Destroy(gameObject, 1.8f);
        }

        private void OnParticleCollision(GameObject other)
        {
            // Group chips landing together into one quiet tick, without spawning more debris.
            if (Time.time < nextTick || other.GetComponentInParent<OreItem>() ||
                other.GetComponentInParent<PlayerCarry>()) return;
            int count = chips.GetCollisionEvents(other, contacts);
            for (int i = 0; i < count; i++)
            {
                var contact = contacts[i];
                if (contact.normal.y < .45f || contact.velocity.y > -.65f) continue;
                grit.transform.position = contact.intersection;
                fragments.Play(grit, grit.clip, 1.85f, gritGain, .12f);
                if (NetworkManager.Singleton && NetworkManager.Singleton.IsServer)
                    GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.ItemDrop,
                        Position = contact.intersection, Radius = .12f });
                nextTick = Time.time + .09f;
                break;
            }
        }
    }
}
