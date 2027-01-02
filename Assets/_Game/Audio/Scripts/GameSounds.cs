using System;
using System.Collections.Generic;
using CaveTest;
using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Audio
{
    // Plays the sounds that nobody else plays. It only watches the game: no other script has to call it, and nothing in
    // the scene or in the prefabs belongs to it.
    //
    // The monster hears the game through GameEvents.NoiseMade and LocalSounds. This folder must never call
    // GameEvents.RaiseNoiseMade or LocalSounds.Play: what is played here is for the players' ears only.
    [DefaultExecutionOrder(500)]
    public sealed partial class GameSounds : MonoBehaviour
    {
        private const int Voices = 20;

        private sealed class Voice
        {
            public AudioSource Source;
            public AudioLowPassFilter Dull;
            public float Rock;   // 0 = open air, 1 = behind a lot of rock
        }

        // A sound that goes on for as long as somebody asks for it in every frame.
        private sealed class Lasting
        {
            public Voice Voice;
            public string Name;
            public float Want, Now, Pitch, LookAt;
            public bool Asked, Tune;
        }

        private struct Later { public float At; public Action Play; }

        private readonly Voice[] voices = new Voice[Voices];
        private readonly Dictionary<object, Lasting> lasting = new Dictionary<object, Lasting>();
        private readonly List<object> finished = new List<object>();
        private readonly List<Later> later = new List<Later>();
        private int nextVoice;
        private Game game;
        private NetMenu menu;
        private Transform ear;
        private AudioListener listener;
        private float searchAt, listenerAt;

        private Vector3 Ear => ear ? ear.position : Vector3.zero;
        private bool InCave => game && game.world && !game.busy;
        private bool Under => game && game.player && game.player.underwater;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            var holder = new GameObject("Game sounds");
            DontDestroyOnLoad(holder);
            holder.AddComponent<GameSounds>();
        }

        private void Awake()
        {
            SoundCheck.Begin(gameObject);
            for (int i = 0; i < Voices; i++) voices[i] = NewVoice("Sound " + (i + 1), 150);
        }

        private void OnEnable()
        {
            LocalSounds.Requested += Heard;
            MineYourBusiness.Player.Pickaxe.SurfaceHit += Struck;
            MineYourBusiness.Player.Pickaxe.Stuck += Stuck;
        }

        private void OnDisable()
        {
            LocalSounds.Requested -= Heard;
            MineYourBusiness.Player.Pickaxe.SurfaceHit -= Struck;
            MineYourBusiness.Player.Pickaxe.Stuck -= Stuck;
        }

        private void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, .1f);
            FindGame();
            if (!game && !menu) { Settle(dt); return; }   // a test scene of somebody else
            SoundBank.Begin();
            SoundBank.Tick();
            FindEar();
            for (int i = later.Count - 1; i >= 0; i--)
                if (Time.time >= later[i].At)
                {
                    var play = later[i].Play;
                    later.RemoveAt(i);
                    if (game) play();
                }
            TickMenu();
            if (game && game.player && game.lobby && game.train)
            {
                TickTrain();
                TickLift();
                TickAir();
                TickCrew(dt);
                TickCarts(dt);
                TickMoney();
                TickDesks();
                TickPacks();
                TickScreens();
            }
            Settle(dt);
        }

        // A new game starts with everything as it stands: what is already open or paid makes no sound.
        private void FindGame()
        {
            if (game && menu || Time.unscaledTime < searchAt) return;
            searchAt = Time.unscaledTime + .5f;
            if (!menu) menu = FindAnyObjectByType<NetMenu>();
            if (game) return;
            game = FindAnyObjectByType<Game>();
            if (!game) return;
            later.Clear();
            ForgetPlaces();
            ForgetCrew();
            ForgetMoney();
        }

        private void FindEar()
        {
            if (listener && listener.isActiveAndEnabled && Time.unscaledTime < listenerAt) return;
            listenerAt = Time.unscaledTime + 1;
            if (!listener || !listener.isActiveAndEnabled) listener = FindAnyObjectByType<AudioListener>();
            ear = listener ? listener.transform : null;
            SoundCheck.Listen(listener);
        }

        // ---------- playing ----------

        private Voice NewVoice(string label, int priority)
        {
            var o = new GameObject(label);
            o.transform.SetParent(transform, false);
            var source = o.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.dopplerLevel = 0;
            source.priority = priority;   // the higher, the sooner it gives way: the monster and the steps come first
            source.rolloffMode = AudioRolloffMode.Linear;
            return new Voice { Source = source, Dull = o.AddComponent<AudioLowPassFilter>() };
        }

        // Once, at a point. Quieter with every metre and silent at "far".
        private AudioSource At(string sound, Vector3 point, float volume, float far, float pitch = 1, float spread = .04f, float near = 1.5f)
        {
            if (!ear || (point - Ear).sqrMagnitude > far * far) return null;
            return Once(sound, point, volume, far, pitch, spread, near, false);
        }

        // Once, in the player's own ears.
        private void Own(string sound, float volume, float pitch = 1, float spread = .03f) =>
            Once(sound, Ear, volume, 500, pitch, spread, 400, true);

        private AudioSource Once(string sound, Vector3 point, float volume, float far, float pitch, float spread, float near, bool own, float rock = 1)
        {
            var clip = SoundBank.Get(sound);
            if (!clip) return null;
            Voice voice = null;
            for (int i = 0; i < Voices && voice == null; i++)
            {
                nextVoice = (nextVoice + 1) % Voices;
                if (!voices[nextVoice].Source.isPlaying) voice = voices[nextVoice];
            }
            if (voice == null) return null;   // too much at once: what already plays goes on
            var source = voice.Source;
            source.transform.position = point;
            source.clip = clip;
            source.loop = false;
            source.pitch = pitch * UnityEngine.Random.Range(1 - spread, 1 + spread);
            Range(source, near, far, own);
            voice.Rock = own ? 0 : Rock(point) * rock;
            source.volume = volume * Options.Effects * Mathf.Lerp(1, .45f, voice.Rock);
            Dampen(voice, own);
            source.Play();
            SoundCheck.Write(sound, point, source.volume, own);
            return source;
        }

        private void After(float seconds, Action play) => later.Add(new Later { At = Time.time + seconds, Play = play });

        // Call it in every frame in which the sound should be heard. key says which one it is.
        private void Keep(object key, string sound, Vector3 point, float volume, float far, float pitch = 1, float near = 3) =>
            Lay(key, sound, point, volume, far, pitch, near, false, false);

        private void KeepAround(object key, string sound, float volume, float pitch = 1, bool tune = false) =>
            Lay(key, sound, Ear, volume, 500, pitch, 400, true, tune);

        private void Lay(object key, string sound, Vector3 point, float volume, float far, float pitch, float near, bool own, bool tune)
        {
            if (!lasting.TryGetValue(key, out var one))
            {
                if (volume < .004f || !own && (point - Ear).sqrMagnitude > far * far) return;
                var clip = SoundBank.Get(sound);
                if (!clip) return;
                one = new Lasting { Voice = NewVoice("Loop " + sound, own ? 100 : 170), Name = sound };
                one.Voice.Source.clip = clip;
                one.Voice.Source.loop = true;
                one.Voice.Source.volume = 0;
                one.Voice.Source.time = tune ? 0 : UnityEngine.Random.Range(0, clip.length * .95f);
                Range(one.Voice.Source, near, far, own);
                one.Pitch = pitch;
                lasting[key] = one;
                one.Voice.Source.Play();
                SoundCheck.Write(sound + " starts", point, volume, own);
            }
            one.Asked = true;
            one.Tune = tune;
            one.Want = volume;
            one.Pitch = Mathf.MoveTowards(one.Pitch, pitch, Time.deltaTime * .8f);
            one.Voice.Source.transform.position = point;
            one.Voice.Source.pitch = one.Pitch;
            if (own || Time.time < one.LookAt) return;
            one.LookAt = Time.time + .3f;
            one.Voice.Rock = Mathf.Lerp(one.Voice.Rock, Rock(point), .6f);
        }

        // Every loop glides to its loudness. One that nobody asked for fades out and goes away.
        private void Settle(float dt)
        {
            foreach (var pair in lasting)
            {
                var one = pair.Value;
                float want = one.Asked ? one.Want : 0;
                one.Now = Mathf.MoveTowards(one.Now, want, dt * (one.Tune ? .35f : Mathf.Max(.5f, one.Now * 2.5f)));
                one.Voice.Source.volume = one.Now * (one.Tune ? Options.Music : Options.Effects) * Mathf.Lerp(1, .45f, one.Voice.Rock);
                Dampen(one.Voice, one.Tune || one.Voice.Source.spatialBlend < .5f);
                if (!one.Asked && one.Now <= .001f) finished.Add(pair.Key);
                one.Asked = false;
            }
            foreach (var key in finished)
            {
                SoundCheck.Write(lasting[key].Name + " ends", Ear, 0, true);
                Destroy(lasting[key].Voice.Source.gameObject);
                lasting.Remove(key);
            }
            finished.Clear();
        }

        private static void Range(AudioSource source, float near, float far, bool own)
        {
            source.spatialBlend = own ? 0 : 1;
            source.minDistance = near;
            source.maxDistance = far;
            source.spread = 25;
            if (own) return;
            // like real air: loud close by, long and thin further off, nothing at the end
            source.rolloffMode = AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Fall(near / far));
        }

        private static readonly Dictionary<int, AnimationCurve> falls = new Dictionary<int, AnimationCurve>();

        private static AnimationCurve Fall(float near)
        {
            int k = Mathf.Clamp(Mathf.RoundToInt(near * 100), 1, 90);
            if (falls.TryGetValue(k, out var curve)) return curve;
            var keys = new Keyframe[13];
            for (int i = 0; i < keys.Length; i++)
            {
                float x = i / 12f, d = Mathf.Lerp(k / 100f, 1, x * x);
                keys[i] = new Keyframe(d, k / 100f / d * (1 - x * x * x * x));
            }
            curve = new AnimationCurve(keys);
            for (int i = 0; i < keys.Length; i++) curve.SmoothTangents(i, 0);
            return falls[k] = curve;
        }

        private float Rock(Vector3 point)
        {
            var world = GameServices.World;
            return world == null || !InCave || !ear ? 0 : Mathf.InverseLerp(1.5f, 14, world.RockBetween(point, Ear));
        }

        private void Dampen(Voice voice, bool own)
        {
            float open = Mathf.Lerp(20000, 900, Mathf.Sqrt(voice.Rock));
            voice.Dull.cutoffFrequency = Under && !own ? Mathf.Min(open, 520) : open;
        }
    }
}
