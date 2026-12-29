using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace CaveTest
{
    /// Automatic test of what only Flooded Shaft has, in the solo scene. Runs only when Unity or the game was started with -flooded.
    /// The solo miner cannot swim, so a probe swims: a body of the same size with the swimming of the network player (Swim),
    /// against the real rock and models. It goes with and against the current through every channel, dives through every
    /// sump and back, and climbs out. Then the gate is opened and the water rises to the top.
    /// The gate between two machines (GateNet) is not tested here.
    /// Result: Logs/CaveTest/flooded, last line of flooded.txt is "END errors n". Editor: CaveTest.EditorTools.FloodedRun.Run
    public class FloodedTest : MonoBehaviour
    {
        const int Wide = 960, High = 540, Cols = 3, Solid = 1 | 1 << 28 | 1 << 29;
        Game g; StreamWriter log; int errors; string dir; RenderTexture rt; readonly List<Texture2D> shots = new List<Texture2D>(); CharacterController body;
        Player p { get { return g.player; } } World w { get { return g.world; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ask() { if (Array.IndexOf(Environment.GetCommandLineArgs(), "-flooded") >= 0 && FindAnyObjectByType<Game>()) new GameObject("Flooded test").AddComponent<FloodedTest>(); }
        static string F(float x) { return x.ToString("0.0", CultureInfo.InvariantCulture); }
        void W(string s) { log.WriteLine(F(Time.realtimeSinceStartup) + " " + s); }
        void Ok(bool ok, string s) { W((ok ? "OK   " : "FAIL ") + s); if (!ok) errors++; }
        void Got(string m, string st, LogType t) { if (st.Contains("UnityEditor.Search")) return; if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; if (errors < 40) W("ERROR " + m + "\n" + st); } }

        IEnumerator Start()
        {
            g = FindAnyObjectByType<Game>(); dir = Path.Combine(AutoTest.Dir, "flooded"); Directory.CreateDirectory(dir); log = new StreamWriter(Path.Combine(dir, "flooded.txt"), false) { AutoFlush = true }; Application.logMessageReceived += Got; Inp.test = true; W("START " + Application.unityVersion + " " + SystemInfo.graphicsDeviceName);
            StartCoroutine(Guard()); rt = new RenderTexture(Wide, High, 24, RenderTextureFormat.ARGB32); yield return new WaitForSeconds(2);
            foreach (int seed in new[] { 3, 7, 11 })
            {
                g.Hub(); yield return null; g.Go(CaveType.FloodedShaft, seed); while (g.busy || !g.world) yield return null; w.events.next = float.MaxValue; p.health = 100; yield return new WaitForSeconds(1.5f); shots.Clear(); W("CAVE " + seed + " (" + w.cave.seed + ")"); if (w.plan == null) { Ok(false, "the cave has no plan"); continue; }
                var o = new GameObject("Swimmer"); o.transform.SetParent(w.transform, false); body = o.AddComponent<CharacterController>(); body.height = p.cc.height; body.radius = p.cc.radius; body.center = p.cc.center; body.stepOffset = p.cc.stepOffset; body.slopeLimit = p.cc.slopeLimit;
                yield return Views(); yield return Channels(); yield return Sumps(); Destroy(o); yield return Gate(); yield return Rise(); Page("flooded_" + seed);
            }
            End();
        }
        /// A coroutine that dies must not leave the computer busy for ever
        IEnumerator Guard() { yield return new WaitForSecondsRealtime(900); W("FAIL out of time"); errors++; End(); }
        void End()
        {
            W("END errors " + errors); log.Close(); Application.logMessageReceived -= Got; StopAllCoroutines();
#if UNITY_EDITOR
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(errors == 0 ? 0 : 1); else UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(errors == 0 ? 0 : 1);
#endif
        }

        // ---------- the swimmer ----------
        struct Trip { public bool there; public float time, under, longest; public Vector3 end; }
        static Vector3 Level(Vector3 v) { v.y = 0; return v; }
        /// Follows the points at the pace of a swimmer who does not hurry. dive: looks at the points themselves, otherwise stays at the surface.
        Trip Follow(List<Vector3> way, bool dive, bool fast, float limit)
        {
            const float dt = 1 / 50f; var r = new Trip(); var s = new Swim(); float fall = 0, under = 0, stuck = 0, best = 1e9f; int k = 1; bool swims = false; body.enabled = false; body.transform.position = way[0]; body.enabled = true; Physics.SyncTransforms();
            while (r.time < limit && k < way.Count)
            {
                r.time += dt; var at = body.transform.position; float depth = w.water - at.y; var to = way[k] - at; float far = Level(to).magnitude; if (far < (dive ? .8f : 1.6f)) { k++; best = 1e9f; stuck = 0; continue; }
                if (far < best - .05f) { best = far; stuck = 0; } else if ((stuck += dt) > 6) break; var look = dive ? to.normalized : Level(to).normalized; var right = Vector3.Cross(Vector3.up, Level(to).normalized); var keys = new Vector2(stuck > 1.5f ? Mathf.Sin(r.time * 1.5f) : 0, 1);
                swims = depth > (swims ? Swim.Out : Swim.In); if (swims) { fall = 0; bool low = dive && to.y < -.6f, high = dive && to.y > .6f || stuck > 1; body.Move(s.Move(depth, look, right, keys, high, low, fast, 1, w.cave.Current(at), dt)); }
                else { fall = body.isGrounded ? -2 : fall - 20 * dt; var v = (Level(to).normalized + right * keys.x * .7f) * 4; s.Speed = v; body.Move((v + Vector3.up * fall) * dt); }
                under = depth > 1.66f ? under + dt : 0; r.under += depth > 1.66f ? dt : 0; r.longest = Mathf.Max(r.longest, under);
            }
            r.there = k >= way.Count; r.end = body.transform.position; return r;
        }
        IEnumerator Channels()
        {
            int n = 0; foreach (var c in w.cave.canals)
            {
                if (!c.cut) continue; n++; var way = c.pts.ConvertAll(q => q + Vector3.down * Swim.Float); float len = way.Count - 1; var a = Follow(way, false, false, 120); yield return null; way.Reverse(); var b = Follow(way, false, false, 120); yield return null;
                Ok(a.there, "channel " + n + ", " + F(len) + " m with the current of " + F(c.speed) + " m/s in " + F(a.time) + " s" + (a.there ? "" : ", stuck at " + a.end)); Ok(b.there, "channel " + n + " against it in " + F(b.time) + " s" + (b.there ? "" : ", stuck at " + b.end)); if (a.there && b.there) Ok(a.time < b.time, "the current helps one way");
            }
            Ok(n > 0, "channels: " + n);
        }
        IEnumerator Sumps()
        {
            int n = 0; foreach (var t in w.cave.tunnels)
            {
                if (t.bar != Bar.Sump) continue; n++; bool out_ = t.b.use == RoomUse.Sump; var way = new List<Vector3>(); for (int i = 0; i < t.pts.Count; i++) { var q = t.pts[out_ ? i : t.pts.Count - 1 - i]; Vector3 f; way.Add((w.cave.Ground(q + Vector3.up * 1.4f, out f) ? f : q) + Vector3.up * .25f); }
                var a = Follow(way, true, false, 90); yield return null; way.Reverse(); var b = Follow(way, true, false, 90); yield return null;
                Ok(a.there && a.longest < Breath.Lasts * .85f, "sump " + n + ": in after " + F(a.time) + " s, longest without air " + F(a.longest) + " s of " + F(Breath.Lasts) + (a.there ? "" : ", stuck at " + a.end)); Ok(b.there && b.longest < Breath.Lasts * .85f, "sump " + n + ": out after " + F(b.time) + " s, longest without air " + F(b.longest) + " s" + (b.there ? "" : ", stuck at " + b.end));
            }
            W("sumps: " + n + ", places for ore one has to dive or open a gate for: " + w.RopeSpots.Count);
        }

        // ---------- the gate ----------
        IEnumerator Gate()
        {
            if (w.plan.gates.Count == 0) { W("this cave has no gate"); yield break; } var gate = w.plan.gates[0]; var f = w.plan.things[gate.frame]; var d = f.q * Vector3.back; Ok(gate.t.shut && Blocked(f.p, d), "the gate is down and nobody gets through");
            yield return Shot(f.p + d * 4 + Vector3.up * 1.7f, f.p + Vector3.up * 1.6f); var u = w.uses.Find(x => x.icon == "valve" && !x.gone); Ok(u != null, "there is a valve"); if (u == null) yield break; Ok(!Physics.CheckCapsule(gate.hand + Vector3.up * .6f, gate.hand + Vector3.up * 1.5f, .3f, Solid, QueryTriggerInteraction.Ignore), "a miner can stand at the valve"); yield return Shot(gate.hand + (gate.hand - w.plan.things[gate.valve].p).normalized + Vector3.up * 1.7f, w.plan.things[gate.valve].p + Vector3.up * .8f);
            u.act(); yield return new WaitForSeconds(3.5f); Ok(!gate.t.shut && !Blocked(f.p, d), "the valve opens the gate and the way is free"); yield return Shot(f.p + d * 4 + Vector3.up * 1.7f, f.p + Vector3.up * 1.6f);
        }
        /// Is every lane through the gate closed for a miner?
        static bool Blocked(Vector3 at, Vector3 d)
        {
            var s = Vector3.Cross(Vector3.up, d); for (float x = -.9f; x <= .9f; x += .3f) { var a = at + s * x + d * 1.1f; if (!Physics.CapsuleCast(a + Vector3.up * .75f, a + Vector3.up * 1.5f, .28f, -d, 2.2f, Solid, QueryTriggerInteraction.Ignore)) return false; } return true;
        }

        // ---------- the water rises ----------
        IEnumerator Rise()
        {
            var craft = w.GetComponentsInChildren<Bob>(); var tide = w.GetComponent<Tide>(); Ok(tide && tide.sheets.Count > 0, "sheets of water: " + (tide ? tide.sheets.Count : 0)); if (!tide) yield break; float from = w.water; var q = craft.Length > 0 ? craft[0].transform.position : w.cave.landmark.pos;
            foreach (var c in craft) if (c.name != "fs_buoy") { q = c.transform.position; break; } var eye = View(q, 6, 2); yield return Shot(eye, q); w.waterTarget = w.cave.waterline + Cave.Rise_; yield return new WaitForSeconds(4); Ok(Mathf.Abs(w.water - w.cave.waterline - Cave.Rise_) < .02f, "the water rose from " + F(from) + " to " + F(w.water));
            int off = 0, sunk = 0, stone = 0; foreach (var s in tide.sheets) if (Mathf.Abs(s.Level - w.water) > .01f) off++; foreach (var c in craft) { if (Mathf.Abs(c.transform.position.y - w.water) > .15f) sunk++; if (w.cave.Sample(c.transform.position + Vector3.up * .4f) < 0) stone++; }
            Ok(off == 0, "every sheet has the new level"); Ok(sunk == 0 && stone == 0, craft.Length + " boats, rafts and buoys rose with it, " + sunk + " did not, " + stone + " stand in rock"); int dry = 0, all = 0; foreach (var r in w.cave.rooms) if (r.use == RoomUse.Quay) { all++; Vector3 f; if (w.cave.Ground(r.pos + Vector3.up * 2, out f) && f.y > w.water) dry++; } Ok(dry == all, "quays still dry: " + dry + " of " + all); int planks = 0, wet = 0; foreach (var t in w.plan.things) if (t.model.StartsWith("fs_pier_") && t.model != "fs_pier_leg") { planks++; if (t.p.y < w.water + .05f) wet++; } Ok(wet == 0, "jetty planks above the water: " + (planks - wet) + " of " + planks);
            yield return Shot(eye + Vector3.up * Cave.Rise_, q + Vector3.up * Cave.Rise_); yield return Shot(w.cave.landmark.pos + Vector3.up * 1.7f + Vector3.right * 6, w.cave.landmark.pos + Vector3.up * 2.5f);
        }

        // ---------- pictures ----------
        /// A place in free air some way off a point that sees it
        Vector3 View(Vector3 at, float far, float up)
        {
            for (float r = far; r > 2; r -= 1) for (int i = 0; i < 16; i++) { var e = at + Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward * r + Vector3.up * up; if (w.cave.Sample(e) > 1.2f && !Physics.Linecast(e, at + Vector3.up * .9f, 1, QueryTriggerInteraction.Ignore)) return e; } return at + Vector3.up * 4;
        }
        IEnumerator Views()
        {
            var c = w.cave; var l = c.landmark.pos; yield return Shot(View(l, 15, 3), l + Vector3.up * 3); foreach (var r in c.rooms) if (r.use == RoomUse.Quay) { var z = r.zone.pos; var d = Level(z - r.pos).normalized; yield return Shot(r.pos - d + Vector3.up * 2.2f, new Vector3(z.x, c.waterline, z.z)); break; }
            foreach (var k in c.canals) if (k.cut) { int m = k.pts.Count / 2; yield return Shot(k.pts[m] + Vector3.up * .5f, k.pts[m + 4] + Vector3.up * .4f); break; }
            foreach (var t in c.tunnels) if (t.bar == Bar.Sump) { int m = t.pts.Count / 2; yield return Shot(t.pts[m] + Vector3.up * 1.4f, t.pts[m + 1] + Vector3.up * 1.4f); break; }
            foreach (var f in w.plan.cascades) { yield return Shot(View(f.hit, 13, 3), f.hit + Vector3.up * 3); break; }
        }
        IEnumerator Shot(Vector3 from, Vector3 to)
        {
            p.auto = Vector2.zero; p.health = 100; p.locked = true; p.cc.enabled = false; p.transform.position = from - Vector3.up * 1.62f; p.transform.rotation = Quaternion.identity; var c = p.cam; c.transform.localPosition = Vector3.up * 1.62f; c.transform.rotation = Quaternion.LookRotation(to - from); Physics.SyncTransforms(); yield return new WaitForSeconds(.5f);
            c.targetTexture = rt; c.Render(); var old = RenderTexture.active; RenderTexture.active = rt; var one = new Texture2D(Wide, High, TextureFormat.RGB24, false); one.ReadPixels(new Rect(0, 0, Wide, High), 0, 0); RenderTexture.active = old; c.targetTexture = null; shots.Add(one);
        }
        void Page(string name)
        {
            if (shots.Count == 0) return; int rows = (shots.Count + Cols - 1) / Cols; var page = new Texture2D(Wide * Cols, High * rows, TextureFormat.RGB24, false); for (int i = 0; i < shots.Count; i++) { page.SetPixels32(i % Cols * Wide, (rows - 1 - i / Cols) * High, Wide, High, shots[i].GetPixels32()); Destroy(shots[i]); } File.WriteAllBytes(Path.Combine(dir, name + ".jpg"), page.EncodeToJPG(85)); Destroy(page); shots.Clear();
        }
    }
}
