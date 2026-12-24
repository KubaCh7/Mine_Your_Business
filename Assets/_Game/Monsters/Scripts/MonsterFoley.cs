using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    // Local playback driven by the replicated creature's actual animation contacts.
    // Its own feet and wall echoes must never feed back into NoiseMade.
    internal sealed class MonsterFoley
    {
        private readonly MonsterSettings settings;
        private readonly AudioSource[] voices = new AudioSource[12];
        private readonly SoundVariation[] sounds = new SoundVariation[6];
        private GameObject pool;
        private float nextStep, nextTouch;
        private int reaching = -1;
        private Collider touched;
        private bool heavy;

        internal MonsterFoley(MonsterSettings settings) => this.settings = settings;

        internal void Clear()
        {
            if (pool) Object.Destroy(pool);
            nextStep = nextTouch = 0;
            touched = null;
            reaching = -1;
        }

        private void Play(int cue, AudioClip clip, Vector3 point, float gain, float pitch)
        {
            if (!clip || gain <= 0 || !Camera.main) return;
            for (int i = 0; i < voices.Length; i++)
            {
                var voice = voices[i];
                if (!voice)
                {
                    if (!pool) pool = new GameObject("Monster sounds");
                    voice = voices[i] = new GameObject("Claw").AddComponent<AudioSource>();
                    voice.transform.SetParent(pool.transform);
                    voice.playOnAwake = false;
                    voice.spatialBlend = 1;
                    voice.dopplerLevel = 0;
                    voice.minDistance = 2.4f;
                    voice.maxDistance = 32;
                }
                if (voice.isPlaying) continue;
                voice.transform.position = point;
                sounds[cue].Play(voice, clip, pitch, gain, .105f);
                return;
            }
        }

        private void Tap(Collider surface, Vector3 point, float volume, float pitch)
        {
            var footing = surface.GetComponentInParent<Footing>();
            var kind = footing ? footing.surface : Footing.MaterialKind.Stone;
            var clip = kind switch
            {
                Footing.MaterialKind.Metal => settings.clawMetal,
                Footing.MaterialKind.Wood => settings.clawWood,
                Footing.MaterialKind.Dust => settings.clawDust,
                _ => settings.clawStone
            };
            Play((int)kind, clip, point, volume * Footing.Loudness(kind), pitch);
        }

        internal void Step(Collider surface, Vector3 point, float pace)
        {
            if (Time.time < nextStep || pace < .045f) return;
            nextStep = Time.time + Mathf.Lerp(.27f, .125f, pace);
            heavy = !heavy;
            float gain = settings.movementVolume * Mathf.Lerp(.48f, 1, pace);
            float pitch = Mathf.Lerp(.76f, 1.09f, pace);
            Play(heavy ? 4 : 5, heavy ? settings.scuttle : settings.joint, point,
                gain * (heavy ? 1 : .68f), pitch);
            Tap(surface, point, gain * (heavy ? .38f : .52f), pitch * .86f);
        }

        internal void Feel(MonsterAI.ProbePose pose)
        {
            if (pose.weight < .4f)
            {
                touched = null;
                reaching = -1;
                return;
            }
            if (pose.limb != reaching)
            {
                reaching = pose.limb;
                touched = null;
                Play(5, settings.joint, pose.tip, settings.movementVolume * .52f, .72f);
            }
            var hit = pose.contact;
            if (!hit.collider) { touched = null; return; }
            if (hit.collider == touched || Time.time < nextTouch) return;
            touched = hit.collider;
            nextTouch = Time.time + .16f;
            Tap(touched, hit.point + hit.normal * .025f, settings.touchVolume, 1.07f);
        }
    }
}
