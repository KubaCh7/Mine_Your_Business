using System.Collections.Generic;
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

        public void Play(float strength)
        {
            var hit = GetComponent<AudioSource>();
            hit.volume = Mathf.Lerp(.16f, 1f, Mathf.Sqrt(strength));
            hit.pitch = Mathf.Lerp(1.24f, .77f, strength);
            hit.maxDistance = Mathf.Lerp(6f, 22f, strength);
            hit.Play();

            grit.volume = hit.volume * .18f;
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
                grit.pitch = Random.Range(1.65f, 2.05f);
                grit.Play();
                nextTick = Time.time + .09f;
                break;
            }
        }
    }
}
