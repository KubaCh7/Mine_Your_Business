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

        // recording: a sound of SoundFiles that is heard instead of the own one
        public void Play(float strength, Material chipLook = null, string recording = null)
        {
            if (chipLook) GetComponent<ParticleSystemRenderer>().sharedMaterial = chipLook;
            var hit = GetComponent<AudioSource>();
            hit.maxDistance = Mathf.Lerp(6f, 22f, strength);
            var recorded = recording != null ? Audio.SoundBank.Get(recording) : null;
            impacts.Play(hit, recorded ? recorded : hit.clip, recorded ? Mathf.Lerp(1.1f, .86f, strength) : Mathf.Lerp(1.24f, .77f, strength),
                Mathf.Lerp(.16f, 1f, Mathf.Sqrt(strength)) * CaveTest.Options.Effects, .047f);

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
