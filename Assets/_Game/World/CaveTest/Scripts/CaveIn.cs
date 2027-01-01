using System.Collections;
using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// The end of the shift: the whole mine comes down. Network game only, by ITrain.CaveInAge.
    /// Before zero the mountain shakes harder and harder and small stones fall, which hurt nobody. At zero the roof goes: big
    /// boulders rain down, one of them on everybody who is not in the train when its doors are shut, and the lights die.
    /// It is a picture only: the host decides who dies (DayManager.LeaveBehind). Stones have no colliders, and none falls
    /// near the rails: the one on a player who stands close to the train lands just beside it. They are a fixed number of objects used again and again, and the dust comes out of two emitters.
    public partial class EventRunner
    {
        /// Doors shut and everybody outside dead: the seconds of TrainStage.Closing
        const float Doom = 2.2f;
        const int Stones = 48;
        /// When the mountain shakes as a whole, in shares of the warning that are left
        static readonly float[] Quakes = { 1, .6f, .3f, .12f };

        class Boulder { public Transform t; public Transform over; public Vector3 from, to, spin; public Quaternion rest; public float at, size, wide; public bool falling; }
        readonly List<Boulder> stones = new List<Boulder>(); ParticleSystem doomDust, doomGrit, doomCloud; HazardVoice moan;
        bool caving, crashed, doomed, unlit; int quake; float nextStone, nextBang, lastAge;

        void CaveIn()
        {
            var line = net != null ? GameServices.Train : null; float age = line != null ? line.CaveInAge : float.NegativeInfinity;
            if (float.IsNegativeInfinity(age)) { if (caving) Calm(); return; }
            if (!caving) Begin(age);
            // the team menu can turn the clock back or on
            if (Mathf.Abs(age - lastAge) > 3) nextStone = age; lastAge = age;

            float warning = Mathf.Max(1, line.CaveInWarning), k = age < 0 ? Mathf.Pow(Mathf.Clamp01(1 + age / warning), 1.6f) : 1;
            bool riding = w.game.train.Aboard, due = false;
            while (quake < Quakes.Length && age >= -warning * Quakes[quake]) { quake++; due = true; }
            if (due && age < 0) StartCoroutine(Tremor(new HazardOrder { kind = HazardKind.Tremor, site = -1, start = HazardNet.Now }));
            moan.level = .15f + .85f * k;
            // it comes in waves, so the way back can still be walked
            float wave = .5f + .5f * Mathf.Sin(age * 1.9f), power = age < 0 ? (.12f + .38f * k) * (.3f + .7f * wave) : .85f; var pl = w.game.player; pl.shake = Mathf.Max(pl.shake, power * (riding ? .45f : 1));

            if (age >= 0) Down(age);
            // who rides sees the platform go, not the rock around the tunnel
            var eye = riding && age > 0 ? w.Platform + Vector3.up * 1.6f : pl.cam.transform.position;
            if (age >= nextStone) { nextStone = age + (age < 0 ? Mathf.Lerp(1.3f, .22f, k) : .07f); Loosen(eye, age); }
            Fall(age);
        }

        void Begin(float age)
        {
            caving = true; crashed = doomed = unlit = false; quake = 0; nextStone = lastAge = age; nextBang = 0; moan = sound.Around("rumble", .7f, .8f, true); moan.level = 0;
            if (doomDust) return;
            doomDust = Fx("Pyl zawalu", P, Haze, 0, 2.6f, 2, .9f, -.01f, Vector3.one); doomGrit = Fx("Okruchy zawalu", P, new Color(Haze.r, Haze.g, Haze.b, 1), 0, .9f, .06f, 3.4f, 1, Vector3.one * .6f); StartCoroutine(Quarry());
        }
        /// The stones are made a few at a time during the first second
        IEnumerator Quarry()
        {
            for (int i = 0; i < Stones; i++) { var g = Props.Put("boulder" + i % 4, Vector3.zero, Quaternion.identity, Vector3.one, fx, false); Darken(g); g.SetActive(false); var e = g.GetComponentInChildren<MeshFilter>(true).sharedMesh.bounds.extents; stones.Add(new Boulder { t = g.transform, wide = Mathf.Max(e.x, e.y, e.z) }); if (i % 2 == 1) yield return null; }
        }
        void Calm() { caving = false; if (moan) moan.End(2); foreach (var s in stones) { s.falling = false; s.over = null; s.t.gameObject.SetActive(false); } if (doomCloud) Stop(doomCloud, 4); }

        /// The clock is at zero
        void Down(float age)
        {
            if (!crashed)
            {
                crashed = true; sound.Around("collapse", 1, .75f); doomCloud = Fx("Chmura zawalu", P + Vector3.up * 2, Haze, 22, 4, 4.2f, 1.2f, 0, new Vector3(22, 5, 22));
                doomCloud.gameObject.AddComponent<Follow>().t = w.game.player.transform;
            }
            // one for everybody who is still outside. It follows the body, and misses who gets through the doors
            if (!doomed && age > .9f) { doomed = true; if (age < Doom) foreach (var p in PlayerRegistry.All) if (p.IsAlive && p.Body && !w.game.train.Inside(p.Body.position)) Crush(p.Body); }
            if (!unlit && age > 3.2f) { unlit = true; gone = true; outs++; Spit(); sound.Around("down", .7f); w.Power(false); }
        }
        void Crush(Transform body)
        {
            Vector3 top; var at = body.position; float high = w.cave.Ceiling(at + Vector3.up, out top) ? Mathf.Clamp(top.y - at.y, 2.5f, 7) : 5; var s = Idle(at, true); if (s == null) return;
            // 1.2 q + 9 q^2 = high: the time it falls, so that it lands when the doors are shut
            float fall = (-1.2f + Mathf.Sqrt(1.44f + 36 * high)) / 18; Throw(s, at + Vector3.up * high, at, 1.7f, Doom - fall); s.over = body;
        }

        /// One more stone from the roof somewhere around that point
        void Loosen(Vector3 eye, float age)
        {
            // most places around somebody in a passage are rock, so it gets a few tries
            Vector3 top = eye, floor = eye; bool found = false; for (int i = 0; i < 4 && !found; i++)
            {
                float a = Random.Range(0, 6.283f), r = age < 0 ? Random.Range(3.5f, 13) : Random.Range(2.5f, 15); var q = eye + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                found = w.cave.Sample(q) > .3f && !w.cave.NearRail(q, 4.2f) && !w.game.train.Inside(q) && w.cave.Ceiling(q, out top) && w.cave.Ground(q, out floor);
            }
            if (!found) return;
            var s = Idle(eye, age >= 0); if (s == null) return; float size = age < 0 ? Random.Range(.12f, .42f) : Random.Range(.7f, 2.3f);
            top.y = Mathf.Min(top.y - .2f, floor.y + 11); if (age < 0) Dusting(top, 2, 3); Throw(s, top, floor + Vector3.up * size * .15f, size, age);
        }
        /// A stone that lies still out of sight, or any that lies when it has to be
        Boulder Idle(Vector3 eye, bool must)
        {
            Boulder old = null; var look = w.game.player.cam.transform; foreach (var s in stones)
            {
                if (s.falling) continue; if (!s.t.gameObject.activeSelf) return s; if (old != null && s.at >= old.at) continue;
                if (must || (s.t.position - eye).sqrMagnitude > 400 || Vector3.Dot(s.t.position - look.position, look.forward) < 0) old = s;
            }
            return old;
        }
        void Throw(Boulder s, Vector3 from, Vector3 to, float size, float at)
        {
            s.from = from; s.to = to; s.size = size; s.at = at; s.over = null; s.falling = true; s.spin = Random.insideUnitSphere * 220; s.rest = Random.rotation; s.t.localScale = Vector3.one * size; s.t.gameObject.layer = size < .9f ? 29 : 0; s.t.gameObject.SetActive(false);
        }
        void Fall(float age)
        {
            foreach (var s in stones)
            {
                if (!s.falling) continue; float q = age - s.at; if (q < 0) { if (q < -3) { s.falling = false; s.t.gameObject.SetActive(false); } continue; }
                if (s.over) { var b = s.over.position; if (w.game.train.Inside(b)) { s.falling = false; s.t.gameObject.SetActive(false); continue; } b = w.game.train.Beside(b, s.wide * s.size); s.from = new Vector3(b.x, b.y + s.from.y - s.to.y, b.z); s.to = b; }
                if (!s.t.gameObject.activeSelf) s.t.gameObject.SetActive(true); float y = s.from.y - 1.2f * q - 9 * q * q;
                if (y > s.to.y) { s.t.position = new Vector3(s.to.x, y, s.to.z); s.t.rotation = Quaternion.Euler(s.spin * q) * s.rest; continue; }
                s.falling = false; s.over = null; s.t.position = s.to; Land(s);
            }
        }
        void Land(Boulder s)
        {
            Dusting(s.to, s.size > .6f ? 5 : 1, s.size > .6f ? 14 : 4); w.Rumble(s.to, .15f + .4f * s.size, 22);
            if (Time.time < nextBang) return; bool big = s.size > .6f; nextBang = Time.time + (big ? .8f : .4f); sound.Play(big ? "collapse" : "crack", s.to, big ? .8f : .45f, big ? 70 : 35, Random.Range(.75f, 1.2f));
        }
        void Dusting(Vector3 p, int dust, int grit) { doomDust.transform.position = p; doomDust.Emit(dust); doomGrit.transform.position = p; doomGrit.Emit(grit); }
    }
}
