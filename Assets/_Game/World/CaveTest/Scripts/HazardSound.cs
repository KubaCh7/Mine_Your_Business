using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// The sounds of cave events, worked out in code like the piano and the billiard balls (Synth). Those in HazardSound.Files are recordings, the code is their spare.
    /// The events have no captions: each one has to be told apart by its sound before it can be seen.
    /// This class is plain arithmetic, so the sounds can be written to files and listened to without the game.
    public static class HazardTone
    {
        public const int Rate = 22050;
        class Noise { uint s; float low, band; public Noise(uint seed) { s = seed * 2654435761u + 1; } public float White() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s / 2147483648f - 1; } public float Low(float k) { return low += (White() - low) * k; } public float Band(float k1, float k2) { band += (Low(k1) - band) * k2; return low - band; } public float Unit() { return White() * .5f + .5f; } }
        static float Sin(double x) { return (float)Math.Sin(x * 2 * Math.PI); }
        static float Exp(float x) { return (float)Math.Exp(x); }
        static float[] New(float seconds) { return new float[(int)(seconds * Rate)]; }
        /// Same loudness for all, soft edges
        static float[] Trim(float[] d, float inS, float outS)
        {
            float top = 1e-4f; foreach (float x in d) top = Math.Max(top, Math.Abs(x)); int a = Math.Max(1, (int)(inS * Rate)), b = Math.Max(1, (int)(outS * Rate));
            for (int i = 0; i < d.Length; i++) d[i] *= .88f / top * Math.Min(1, Math.Min(i / (float)a, (d.Length - 1 - i) / (float)b)); return d;
        }
        /// The end runs into the beginning, for sounds that go on as long as they are needed
        static float[] Loop(float[] d, float blend) { int k = (int)(blend * Rate), n = d.Length - k; var o = new float[n]; Array.Copy(d, o, n); for (int i = 0; i < k; i++) { float t = i / (float)k; o[i] = d[i] * (float)Math.Sqrt(t) + d[n + i] * (float)Math.Sqrt(1 - t); } float top = 1e-4f; foreach (float x in o) top = Math.Max(top, Math.Abs(x)); for (int i = 0; i < n; i++) o[i] *= .88f / top; return o; }
        /// One blow added at a time: noise through a falling filter and a low thump
        static void Hit(float[] d, float at, float power, float dull, float thump, float fall, uint seed)
        {
            var r = new Noise(seed); int s = (int)(at * Rate); double ph = 0; for (int i = 0; s + i < d.Length; i++) { float t = i / (float)Rate, e = Exp(-t / fall); if (e < .002f) break; ph += (thump * (1 + 1.4f * Exp(-t * 28))) / Rate; d[s + i] += power * (r.Low(dull * (.25f + .75f * e)) * e * 1.7f + Sin(ph) * Exp(-t / (fall * .8f)) * .8f); }
        }

        /// Timber under too much weight: a stick-slip squeal that climbs, with ticks of splitting fibres
        public static float[] Creak()
        {
            var d = New(1.5f); var r = new Noise(11); double ph = 0; float a = 0, b = 0; for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, u = t / 1.5f, f = 34 + 46 * u + 11 * Sin(t * 2.3) + 5 * Sin(t * 7.1); ph += f / Rate; float saw = (float)(ph - Math.Floor(ph)), kick = saw < .09f ? 1 - saw / .09f : 0; float x = kick * (.7f + .3f * r.White()); float w = .19f; a += w * (x - a - b * .8f); b += w * a; if (r.Unit() > .99985f) Hit(d, t, .5f, .8f, 900, .008f, (uint)i); d[i] += a * (.35f + .65f * Math.Abs(Sin(u * 1.5))); }
            return Trim(d, .04f, .25f);
        }
        /// Rock snapping
        public static float[] Crack() { var d = New(.7f); Hit(d, 0, 1, .9f, 210, .035f, 5); Hit(d, .03f, .7f, .8f, 320, .02f, 6); Hit(d, .075f, .5f, .6f, 150, .06f, 7); Hit(d, .19f, .25f, .7f, 420, .015f, 8); return Trim(d, .0005f, .1f); }
        /// A ceiling coming down: many blows, big ones first, rubble settling after
        public static float[] Collapse()
        {
            var d = New(4.6f); var r = new Noise(21); for (int i = 0; i < 46; i++) { float u = i / 46f, at = 2.6f * u * u + r.Unit() * .12f; Hit(d, at, (1 - u * .75f) * (.55f + .45f * r.Unit()), .10f + .25f * r.Unit(), 46 + 40 * r.Unit(), .12f + .22f * (1 - u), (uint)(100 + i)); }
            var g = new Noise(22); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; d[i] += g.Low(.05f) * 1.8f * Exp(-t / 1.3f); } for (int i = 0; i < 40; i++) Hit(d, 1.6f + 2.6f * r.Unit(), .05f + .06f * r.Unit(), .75f, 600 + 500 * r.Unit(), .012f, (uint)(300 + i)); return Trim(d, .002f, .8f);
        }
        /// The whole mountain shakes: very low, felt more than heard, with stones ticking in it
        public static float[] Rumble()
        {
            var d = New(7); var r = new Noise(31); var q = new Noise(32); double a = 0, b = 0; for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, e = (float)Math.Sin(Math.PI * Math.Min(1, t / 7)); a += (31 + 4 * Sin(t * .7)) / Rate; b += (47 + 5 * Sin(t * 1.1)) / Rate; d[i] = e * (r.Low(.018f) * 5 + r.Low(.018f) * 3 + .5f * Sin(a) + .35f * Sin(b) + q.Low(.12f) * .35f * (.5f + .5f * Sin(t * 5.3))); }
            for (int i = 0; i < 30; i++) Hit(d, .8f + 5.4f * q.Unit(), .10f + .08f * q.Unit(), .6f, 300 + 500 * q.Unit(), .015f, (uint)(400 + i)); return Trim(d, .4f, 1.2f);
        }
        /// Rails singing before the cart is there: bright ringing steel, loop
        public static float[] Rails()
        {
            var d = New(2.4f); var r = new Noise(41); float[] f = { 1240, 1873, 2690, 3411, 4275 }; for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, x = 0; for (int k = 0; k < f.Length; k++) x += Sin(f[k] * t + .4 * Sin(3.1 * t + k)) * (.5f + .5f * Sin(t * (4.1 + k * 1.7) + k * .3)) / (k + 1.5f); d[i] = x * .5f + r.Band(.8f, .3f) * .25f * (.6f + .4f * Sin(t * 9)); } return Loop(d, .4f);
        }
        /// A loaded cart at speed: rolling iron and two axles over every joint, loop
        public static float[] Wheels()
        {
            var d = New(2.4f); var r = new Noise(51); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; d[i] = r.Low(.09f) * 1.3f + r.Band(.6f, .2f) * .22f + .12f * Sin(83 * t); } for (int i = 0; i < 10; i++) { Hit(d, i * .235f, .9f, .4f, 180, .035f, (uint)(500 + i)); Hit(d, i * .235f + .07f, .75f, .45f, 160, .03f, (uint)(520 + i)); } return Loop(d, .05f);
        }
        /// The cart leaves the rail: steel on steel, then the wreck
        public static float[] Wreck()
        {
            var d = New(2.6f); var r = new Noise(61); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; if (t < .55f) { float e = t / .55f; d[i] = (Sin(t * (2100 + 500 * e)) + Sin(t * 3170)) * .22f * e + r.Band(.9f, .3f) * .5f * e; } } Hit(d, .5f, 1.2f, .35f, 90, .2f, 62); float[] at = { .62f, .8f, .93f, 1.15f, 1.32f, 1.6f, 1.9f }; for (int i = 0; i < at.Length; i++) { Hit(d, at[i], .7f - i * .07f, .5f, 200 + 60 * i, .05f, (uint)(63 + i)); for (int k = 0; k < Rate / 3 && (int)(at[i] * Rate) + k < d.Length; k++) { float t = k / (float)Rate; d[(int)(at[i] * Rate) + k] += (Sin(t * (640 + 97 * i)) + .6f * Sin(t * (1511 + 60 * i))) * .16f * Exp(-t * 14); } } return Trim(d, .02f, .5f);
        }
        /// Gas under pressure, loop
        public static float[] Hiss() { var d = New(2.2f); var r = new Noise(71); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; d[i] = r.Band(.95f, .45f) * (.8f + .2f * Sin(t * 6.3)) + r.Low(.2f) * .12f; } return Loop(d, .4f); }
        /// Firedamp going off: a short hush, a hard front, a long tail in the tunnels
        public static float[] Blast() { var d = New(3.8f); Hit(d, .02f, 1.7f, .5f, 44, .28f, 81); Hit(d, .05f, 1, .16f, 33, .7f, 82); Hit(d, .31f, .45f, .10f, 38, .5f, 83); Hit(d, .72f, .28f, .07f, 36, .6f, 84); var r = new Noise(85); for (int i = 0; i < 26; i++) Hit(d, .7f + 2.4f * r.Unit(), .05f * r.Unit() + .02f, .7f, 500, .012f, (uint)(86 + i)); return Trim(d, .001f, .8f); }
        /// A transformer that has had enough, loop
        public static float[] Buzz() { var d = New(1.2f); var r = new Noise(91); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, s = Sin(50 * t); d[i] = (s > 0 ? 1 : -1) * .3f + Sin(100 * t) * .4f + Sin(300 * t) * .15f + (Math.Abs(s) > .92f ? r.White() * .55f : 0); } return Loop(d, .2f); }
        /// The light dies: a pop, and every motor in the mine running down
        public static float[] PowerDown() { var d = New(3.2f); Hit(d, 0, .8f, .9f, 140, .05f, 95); double a = 0; for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, f = 26 + 190 * Exp(-t * 1.15f); a += f / Rate; d[i] += (Sin(a) * .4f + Sin(a * 2) * .25f + Sin(a * 3) * .15f) * Exp(-t * .75f); } return Trim(d, .001f, .6f); }
        /// A big relay closes and the hum comes back
        public static float[] PowerUp() { var d = New(2); Hit(d, 0, 1, .7f, 120, .05f, 97); Hit(d, .09f, .6f, .8f, 260, .025f, 98); double a = 0; for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, f = 100 * (1 - Exp(-t * 3)) + 8; a += f / Rate; d[i] += (Sin(a) * .22f + Sin(a * 2) * .12f) * Math.Min(1, t * 4) * Exp(-t); } return Trim(d, .001f, .5f); }
        /// Hundreds of leather wings and thin squeaks, loop
        public static float[] Bats()
        {
            var d = New(3); var r = new Noise(101); for (int k = 0; k < 90; k++) { int s = (int)(r.Unit() * (d.Length - 2500)); float p = .10f + .22f * r.Unit(), b = .10f + .2f * r.Unit(); var q = new Noise((uint)(200 + k)); for (int i = 0; i < 1500; i++) { float t = i / 1500f; d[s + i] += q.Low(b) * p * 3 * (float)Math.Sin(Math.PI * t) * (t < .5f ? 1 : .6f); } }
            for (int k = 0; k < 26; k++) { int s = (int)(r.Unit() * (d.Length - 2500)), n = 500 + (int)(900 * r.Unit()); float f0 = 4200 + 3200 * r.Unit(), p = .05f + .13f * r.Unit(); double a = 0; for (int i = 0; i < n; i++) { float t = i / (float)n; a += (f0 * (1 + .28f * (float)Math.Sin(Math.PI * t))) / Rate; d[s + i] += Sin(a) * p * (float)Math.Sin(Math.PI * t); } } return Loop(d, .3f);
        }
        /// Ropes and planks of a bridge that gives way: deeper than a pit prop, with a rope snapping at the end
        public static float[] Groan() { var d = New(2.2f); var r = new Noise(111); double a = 0; float l = 0; for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; a += (58 + 20 * Sin(t * .9) + 9 * Sin(t * 3.7)) / Rate; float saw = (float)(a - Math.Floor(a)) * 2 - 1; l += (saw * (.8f + .2f * r.White()) - l) * .16f; d[i] = l * (.4f + .6f * Math.Abs(Sin(t * .7))); } Hit(d, 1.75f, 1.1f, .85f, 380, .03f, 112); return Trim(d, .08f, .25f); }
        /// A wall of water
        public static float[] Surge() { var d = New(5); var r = new Noise(121); var q = new Noise(122); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, e = Math.Min(1, t / 1.4f) * Exp(-Math.Max(0, t - 2) * .8f); d[i] = e * (r.Low(.12f) * 1.6f + q.Band(.7f, .3f) * .5f * (.7f + .3f * Sin(t * 2.7)) + Sin(41 * t) * .12f); } return Trim(d, .3f, 1); }
    }

    /// Plays the sounds of events in the cave. One per cave, made by EventRunner.
    public class HazardSound : MonoBehaviour
    {
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static readonly KeyValuePair<string, Func<float[]>>[] All =
        {
            Of("creak", HazardTone.Creak), Of("rumble", HazardTone.Rumble), Of("bats", HazardTone.Bats), Of("crack", HazardTone.Crack), Of("collapse", HazardTone.Collapse), Of("buzz", HazardTone.Buzz), Of("down", HazardTone.PowerDown), Of("up", HazardTone.PowerUp),
            Of("rails", HazardTone.Rails), Of("wheels", HazardTone.Wheels), Of("wreck", HazardTone.Wreck), Of("shove", HazardTone.Wreck), Of("hiss", HazardTone.Hiss), Of("blast", HazardTone.Blast), Of("groan", HazardTone.Groan), Of("surge", HazardTone.Surge)
        };
        /// Real recordings, in Audio/Resources/GameSounds. Authors and licences: Audio/CREDITS.md
        static readonly Dictionary<string, string> Files = new Dictionary<string, string> { { "buzz", "blackout_buzz_1" }, { "down", "blackout_1" }, { "up", "power_back_1" }, { "shove", "cart_bang_1" } };
        static KeyValuePair<string, Func<float[]>> Of(string n, Func<float[]> f) { return new KeyValuePair<string, Func<float[]>>(n, f); }

        Transform ear; float next; int made;
        public void Init(Transform listener) { ear = listener; }
        /// The sounds are worked out during the calm part, one every now and then, so no event starts with a stutter
        void Update() { if (made >= All.Length || Time.time < next) return; next = Time.time + .4f; Clip(All[made++].Key); }
        /// A recording from Files, else GameSounds/hazard_<name>_1, else the sound made in code
        static AudioClip Clip(string n)
        {
            AudioClip c; if (clips.TryGetValue(n, out c) && c) return c; string file; if (!Files.TryGetValue(n, out file)) file = "hazard_" + n + "_1"; c = Resources.Load<AudioClip>("GameSounds/" + file); if (c) { clips[n] = c; return c; } foreach (var a in All) if (a.Key == n) { var d = a.Value(); c = AudioClip.Create("Cave " + n, d.Length, 1, HazardTone.Rate, false); c.SetData(d, 0); clips[n] = c; return c; } return null;
        }
        /// Plays once at a point. far = how many metres away it can still be heard
        public HazardVoice Play(string n, Vector3 p, float volume, float far, float pitch = 1, bool loop = false)
        {
            var a = Synth.Source(transform, Mathf.Min(6, far * .12f), far); a.transform.position = p; a.clip = Clip(n); a.pitch = pitch; a.loop = loop; var v = a.gameObject.AddComponent<HazardVoice>(); v.Begin(a, ear, volume); return v;
        }
        /// Heard everywhere at the same loudness: the mountain itself, the power
        public HazardVoice Around(string n, float volume, float pitch = 1, bool loop = false) { var v = Play(n, ear ? ear.position : Vector3.zero, volume, 500, pitch, loop); v.Everywhere(); return v; }
    }

    /// One playing sound. Rock between it and the listener makes it dull and quieter, so a far event sounds far.
    public class HazardVoice : MonoBehaviour
    {
        AudioSource a; AudioLowPassFilter dull; Transform ear; float volume, muffle = 1, want = 1, look, fade = 1, speed; bool around;
        /// 0-1, on top of the volume it was started with
        public float level = 1;
        public float Pitch { set { if (a) a.pitch = value; } }
        public void Begin(AudioSource s, Transform listener, float v) { a = s; ear = listener; volume = v; dull = gameObject.AddComponent<AudioLowPassFilter>(); Listen(); muffle = want; Apply(); a.Play(); }
        public void Everywhere() { around = true; a.spatialBlend = 0; want = muffle = 1; Apply(); }
        /// Fades out in that many seconds and goes away
        public void End(float seconds) { speed = 1 / Mathf.Max(.01f, seconds); }
        void Listen() { look = Time.time + .2f; want = around || !ear || !Physics.Linecast(ear.position, transform.position, 1, QueryTriggerInteraction.Ignore) ? 1 : 0; }
        void Apply() { a.volume = volume * level * fade * Options.Effects * Mathf.Lerp(.5f, 1, muffle); dull.cutoffFrequency = Mathf.Lerp(1100, 21000, muffle * muffle); }
        void Update() { if (!a) return; if (Time.time > look) Listen(); muffle = Mathf.MoveTowards(muffle, want, Time.deltaTime * 4); if (speed > 0) fade = Mathf.MoveTowards(fade, 0, Time.deltaTime * speed); Apply(); if (fade <= 0 || !a.loop && !a.isPlaying) Destroy(gameObject); }
    }
}
