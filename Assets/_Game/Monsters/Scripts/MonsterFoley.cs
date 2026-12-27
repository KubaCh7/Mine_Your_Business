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
        private AudioSource airway, roar;
        private SoundVariation roarVariation;
        private float nextTrace, muffling = 1, rest, breathPitch, breathGain;
        private bool exhaling;
        internal float Gape { get; private set; }

        internal MonsterFoley(MonsterSettings settings) => this.settings = settings;

        internal void Clear()
        {
            if (pool) Object.Destroy(pool);
            nextStep = nextTouch = 0;
            touched = null;
            reaching = -1;
            exhaling = false;
            rest = nextTrace = Gape = 0;
            muffling = 1;
        }

        private AudioSource Source(string name, float near)
        {
            if (!pool) pool = new GameObject("Monster sounds");
            var source = new GameObject(name).AddComponent<AudioSource>();
            source.transform.SetParent(pool.transform);
            source.playOnAwake = false;
            source.spatialBlend = 1;
            source.dopplerLevel = 0;
            source.minDistance = near;
            // End the falloff at silence, even in mines hundreds of metres across.
            source.maxDistance = near * 8;
            source.rolloffMode = AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, new AnimationCurve(
                new Keyframe(0, 1), new Keyframe(.125f, 1), new Keyframe(.25f, .5f),
                new Keyframe(.5f, .2f), new Keyframe(1, 0)));
            return source;
        }

        internal void Roar(Vector3 mouth)
        {
            if (!settings.chargeRoar || !Camera.main) return;
            if (!roar) roar = Source("Charge roar", 4);
            roar.transform.position = mouth;
            if (airway) airway.Stop();
            exhaling = false;
            rest = .15f;
            roarVariation.Play(roar, settings.chargeRoar, .94f, settings.roarVolume, .05f);
        }

        internal float Breathe(Vector3 mouth, float anger, float dt)
        {
            var camera = Camera.main;
            if (!camera || !settings.breath) return 0;
            if (roar) roar.transform.position = mouth;
            bool roaring = roar && roar.isPlaying;
            Gape = Mathf.MoveTowards(Gape, roaring ? 1 : 0, dt * (roaring ? 12 : 4));
            if (roaring) return 0;
            if (!airway)
            {
                airway = Source("Creature breath", 2.1f);
                airway.clip = settings.breath;
            }
            airway.transform.position = mouth;
            if (Time.time >= nextTrace)
            {
                nextTrace = Time.time + .18f;
                var ears = camera.transform.position;
                bool clear = AcousticWall.Trace(mouth, ears, 32, out _, out _);
                muffling = clear ? 1 : .21f;
                AcousticWall.ApplyOcclusion(airway, clear, Vector3.Distance(mouth, ears));
            }
            // The first half is the inhale. Follow playback so changes of pace also move the ribs.
            bool starting = !airway.isPlaying;
            if (starting)
            {
                if (exhaling)
                {
                    rest = Random.Range(.94f, 1.13f);
                    exhaling = false;
                }
                rest -= dt / Mathf.Lerp(1.05f, .09f, anger);
                if (rest > 0) return -1;
                breathPitch = Random.Range(.973f, 1.027f);
                breathGain = Random.Range(.92f, 1);
                exhaling = true;
            }
            float blend = starting ? 1 : 1 - Mathf.Exp(-8 * dt);
            airway.pitch = Mathf.Lerp(airway.pitch, breathPitch * Mathf.Lerp(settings.calmRate, settings.angryRate, anger), blend);
            airway.volume = Mathf.Lerp(airway.volume, breathGain * muffling *
                Mathf.Lerp(settings.calmVolume, settings.angryVolume, anger), blend);
            if (starting) airway.Play();
            return -Mathf.Cos(2 * Mathf.PI * airway.time / airway.clip.length);
        }

        private void Play(int cue, AudioClip clip, Vector3 point, float gain, float pitch)
        {
            if (!clip || gain <= 0 || !Camera.main) return;
            for (int i = 0; i < voices.Length; i++)
            {
                var voice = voices[i];
                if (!voice) voice = voices[i] = Source("Claw", 2.4f);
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

        internal void Launch(Vector3 point) =>
            Play(5, settings.joint, point, settings.movementVolume, .76f);

        internal void Impact(Vector3 point)
        {
            Play(5, settings.joint, point, settings.touchVolume, .69f);
            Play(4, settings.scuttle, point, settings.touchVolume * .9f, .48f);
        }

        internal void Bite(Vector3 point)
        {
            Play(5, settings.joint, point, settings.touchVolume, .54f);
            Play(4, settings.scuttle, point, settings.movementVolume, .68f);
        }

        internal void Land(Vector3 point, Vector3 direction)
        {
            Play(4, settings.scuttle, point, settings.touchVolume, .63f);
            if (Physics.Raycast(point, direction, out var hit, .85f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                Tap(hit.collider, hit.point, settings.touchVolume, .7f);
            nextStep = Time.time + .18f;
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
