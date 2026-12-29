using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace CaveTest
{
    /// Automatic test of what only Fungal Hollow has, in the solo scene. Runs only when Unity or the game was started with -fungal.
    /// A miner walks from the train to the Mother cap, jumps on the springy cap, crosses the sinking caps, falls into the hole
    /// under them, walks and runs past a puffball, and the pools are measured. Swimming and ropes belong to the network player.
    /// Result: Logs/CaveTest/fungal, last line of fungal.txt is "END errors n". Editor: CaveTest.EditorTools.FungalRun.Run
    public class FungalTest : MonoBehaviour
    {
        const int Wide = 960, High = 540, Cols = 3;
        Game g; StreamWriter log; int errors; string dir; RenderTexture rt; readonly List<Texture2D> shots = new List<Texture2D>();
        Player p { get { return g.player; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ask() { if (Array.IndexOf(Environment.GetCommandLineArgs(), "-fungal") >= 0 && FindAnyObjectByType<Game>()) new GameObject("Fungal test").AddComponent<FungalTest>(); }
        static string F(float x) { return x.ToString("0.0", CultureInfo.InvariantCulture); }
        void W(string s) { log.WriteLine(F(Time.realtimeSinceStartup) + " " + s); }
        void Ok(bool ok, string s) { W((ok ? "OK   " : "FAIL ") + s); if (!ok) errors++; }
        void Got(string m, string st, LogType t) { if (st.Contains("UnityEditor.Search")) return; if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; if (errors < 40) W("ERROR " + m + "\n" + st); } }

        IEnumerator Start()
        {
            g = FindAnyObjectByType<Game>(); dir = Path.Combine(AutoTest.Dir, "fungal"); Directory.CreateDirectory(dir); log = new StreamWriter(Path.Combine(dir, "fungal.txt"), false) { AutoFlush = true }; Application.logMessageReceived += Got; Inp.test = true; W("START " + Application.unityVersion + " " + SystemInfo.graphicsDeviceName);
            StartCoroutine(Guard()); rt = new RenderTexture(Wide, High, 24, RenderTextureFormat.ARGB32); yield return new WaitForSeconds(2);
            foreach (int seed in new[] { 5, 9, 28 })
            {
                g.Hub(); yield return null; g.Go(CaveType.FungalHollow, seed); while (g.busy || !g.world) yield return null; g.world.events.next = float.MaxValue; p.health = 100; yield return new WaitForSeconds(1.5f); shots.Clear(); W("CAVE " + seed + " (" + g.world.cave.seed + ")");
                Pools(); yield return Springs(); yield return Caps(); yield return Puffs(); yield return Walk(); Page("fungal_" + seed);
            }
            End();
        }
        /// A coroutine that dies must not leave the computer busy for ever
        IEnumerator Guard() { yield return new WaitForSecondsRealtime(900); W("FAIL out of time"); errors++; End(); }
        void End()
        {
            Inp.fast = false; W("END errors " + errors); log.Close(); Application.logMessageReceived -= Got; StopAllCoroutines();
#if UNITY_EDITOR
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(errors == 0 ? 0 : 1); else UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(errors == 0 ? 0 : 1);
#endif
        }

        // ---------- the miner ----------
        void Free(Vector3 at, Vector3 d) { p.auto = Vector2.zero; p.autoJump = false; p.health = 100; p.locked = false; p.cc.enabled = true; p.Teleport(at, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg); p.cam.transform.localPosition = Vector3.up * 1.62f; }
        static Vector3 Level(Vector3 v) { v.y = 0; return v; }
        static Vector3 Way(Vector3 a, Vector3 b) { return Level(b - a).normalized; }
        /// Turns towards a place and walks. Says how far it still is.
        float Go(Vector3 to) { var o = Level(to - p.transform.position); if (o.sqrMagnitude > .01f) p.Face(o); p.auto = o.magnitude > .15f ? new Vector2(0, 1) : Vector2.zero; return o.magnitude; }

        // ---------- the springy cap ----------
        IEnumerator Springs()
        {
            var w = g.world; Ok(w.springs.Count == w.cave.tunnels.FindAll(t => t.bar == Bar.Spring).Count, "ledges with a springy cap: " + w.springs.Count);
            foreach (var s in w.springs)
            {
                var d = Way(s[0], s[1]); var from = s[0] - d * 3.2f; Vector3 q; if (w.cave.Ground(from + Vector3.up * .8f, out q)) from = q; yield return Shot(from - d * 1.5f + Vector3.up * 1.7f, s[1]); Free(from + Vector3.up * .1f, d); yield return new WaitForSeconds(.4f);
                int before = w.bounces; float t = 0, high = -999, next = 0; bool there = false; while (t < 14 && !there)
                {
                    t += Time.deltaTime; var at = p.transform.position; high = Mathf.Max(high, at.y); bool up = at.y > s[1].y + .1f; float far = Go(up ? s[1] + d * 2 : s[0]); if (!up && w.bounces > before && !p.Grounded) p.auto = Vector2.zero;
                    if (!up && p.Grounded && at.y < s[0].y - .3f && far < 2.4f && t > next) { p.autoJump = true; next = t + 1.2f; } there = p.Grounded && w.bounces > before && at.y > s[1].y - .6f && t > 1; yield return null;
                }
                p.auto = Vector2.zero; Ok(w.bounces > before, "jumped onto the cap from the floor and was thrown"); Ok(there, "landed on the ledge, " + F(s[1].y - s[0].y) + " m above the cap, highest " + F(high - s[0].y) + ", after " + F(t) + " s");
            }
        }

        // ---------- the sinking caps ----------
        IEnumerator Caps()
        {
            var w = g.world; foreach (var t in w.cave.tunnels)
            {
                if (t.bar != Bar.Caps) continue; var d = Way(t.p0, t.p1); yield return Shot(t.p0 - d * 2.4f + Vector3.up * 1.7f, t.p1 + Vector3.up * .3f);
                var goal = new List<Vector3>(); foreach (var s in w.caps) if (Level(s.transform.position - t.mid).magnitude < 12) goal.Add(s.transform.position); goal.Sort((a, b) => Vector3.Dot(a, d).CompareTo(Vector3.Dot(b, d))); goal.Add(t.p1 + d * 1.2f);
                Free(t.p0 - d * 1.5f + Vector3.up * .2f, d); yield return new WaitForSeconds(.4f); int at = 0; float tm = 0, edge = Vector3.Dot(t.p0, d) + .1f;
                while (tm < 14 && at < goal.Count && p.transform.position.y > t.mid.y - 6) { tm += Time.deltaTime; float far = Go(goal[at]); if (p.Grounded && Vector3.Dot(p.transform.position, d) > edge && far > 1.7f) p.autoJump = true; if (p.Grounded && far < .6f) { edge = Vector3.Dot(goal[at], d) + .9f; at++; } yield return null; }
                p.auto = Vector2.zero; Ok(at >= goal.Count, at >= goal.Count ? "crossed " + (goal.Count - 1) + " sinking caps in " + F(tm) + " s" : "fell off sinking cap " + (at + 1) + " of " + (goal.Count - 1));
                // now somebody who misses: the crew has to pull them out
                Free(t.p0 - d * 1.2f + Vector3.up * .2f, d); yield return new WaitForSeconds(1.2f); var hole = (t.p0 + goal[0]) * .5f; p.Teleport(new Vector3(hole.x, t.mid.y - 3, hole.z), 0); float y = 0; tm = 0; while (tm < 8) { tm += Time.deltaTime; y = p.transform.position.y; if (tm > .5f && y > t.mid.y - 1.5f) break; yield return null; }
                Ok(y > t.mid.y - 1.5f, "pulled out of the hole after " + F(tm) + " s"); p.health = 100;
            }
        }

        // ---------- puffballs ----------
        IEnumerator Puffs()
        {
            var w = g.world; Puffball o = null; Vector3 a = Vector3.zero, b = a; foreach (var x in w.puffs)
            {
                // a free lane past it, close enough to be heard
                var at = x.transform.position; for (int i = 0; i < 12 && !o; i++) { var d = Quaternion.Euler(0, i * 30, 0) * Vector3.forward; var s = new Vector3(-d.z, 0, d.x) * 1.9f; Vector3 q, r; if (!w.cave.Ground(at + s - d * 3.4f + Vector3.up * 1.4f, out q) || !w.cave.Ground(at + s + d * 3.4f + Vector3.up * 1.4f, out r) || Mathf.Abs(q.y - r.y) > 1 || Mathf.Abs(q.y - at.y) > 1 || Physics.CapsuleCast(q + Vector3.up * .7f, q + Vector3.up * 1.4f, .32f, (r - q).normalized, (r - q).magnitude, 1 | 1 << 28 | 1 << 29, QueryTriggerInteraction.Ignore)) continue; a = q; b = r; o = x; } if (o) break;
            }
            Ok(o, "a puffball with room to walk past, of " + w.puffs.Count); if (!o) yield break; var way = Way(a, b); Free(a + Vector3.up * .1f, way); yield return new WaitForSeconds(.4f); float t = 0; while (t < 4 && Go(b) > .5f) { t += Time.deltaTime; yield return null; } p.auto = Vector2.zero; Ok(o.state == 0, "it sleeps while a miner walks past, state " + o.state);
            Free(a + Vector3.up * .1f, way); yield return new WaitForSeconds(.4f); t = 0; bool open = false; var skin = o.GetComponent<PuffSkin>(); while (t < 3) { t += Time.deltaTime; if (Go(b) > .5f) p.auto = new Vector2(0, 1.6f); else p.auto = Vector2.zero; Inp.fast = true; if (o.state == 2) { open = true; break; } yield return null; } Inp.fast = false; p.auto = Vector2.zero; yield return null; yield return null;
            Ok(open, "it bursts when a miner runs past"); Ok(skin && skin.open.activeSelf, "the open model shows"); yield return Shot(a + Vector3.up * 1.7f, o.transform.position + Vector3.up * .5f);
        }

        // ---------- pools ----------
        void Pools()
        {
            var w = g.world; foreach (var q in w.cave.pools)
            {
                float deep = 0, dry = 99; const int Mask = 1; RaycastHit h; for (int i = 0; i < 40; i++) { float a = i * 2.4f, r = q.w * .8f * Mathf.Sqrt(i / 40f); if (Physics.Raycast(new Vector3(q.x + Mathf.Cos(a) * r, q.y + 1.2f, q.z + Mathf.Sin(a) * r), Vector3.down, out h, 5, Mask, QueryTriggerInteraction.Ignore)) deep = Mathf.Max(deep, q.y - h.point.y); }
                // on the rim and beyond, rock has to stand above the water, or its edge would hang in the air
                for (int i = 0; i < 36; i++) { float a = i * .1745f; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); float best = -9; for (float r = q.w * .6f; r < q.w * 1.15f; r += .2f) { var s = new Vector3(q.x, q.y + 1.2f, q.z) + d * r; if (Physics.CheckSphere(s, .05f, Mask)) { best = 9; break; } if (Physics.Raycast(s, Vector3.down, out h, 5, Mask, QueryTriggerInteraction.Ignore)) best = Mathf.Max(best, h.point.y - q.y); } dry = Mathf.Min(dry, best); }
                Ok(deep > .2f && deep < 1.1f, "pool " + F(deep) + " m deep, it is waded"); Ok(dry > 0, "rock closes the water all round, lowest rim " + dry.ToString("0.00", CultureInfo.InvariantCulture) + " m above it");
            }
        }

        // ---------- from the train to the Mother cap ----------
        IEnumerator Walk()
        {
            var c = g.world.cave; var path = new List<Vector3>(); var at = c.station; var odd = c.tunnels.FindAll(t => t.bar != Bar.None && !t.blocked); foreach (var t in odd) t.blocked = true; var way = c.Route(c.station, c.landmark); foreach (var t in odd) t.blocked = false; // the plain way, without obstacles
            foreach (var t in way) { bool on = t.a == at; at = on ? t.b : t.a; for (int i = 0; i < t.pts.Count; i++) path.Add(t.pts[on ? i : t.pts.Count - 1 - i]); }
            if (path.Count < 2) { Ok(false, "no way from the train to the Mother cap"); yield break; } Free(g.world.spawn + Vector3.up * .3f, Way(g.world.spawn, path[1])); yield return new WaitForSeconds(.6f); int k = 0; float tm = 0, stuck = 0, worst = 0; Vector3 last = p.transform.position; bool pulled = false; Inp.fast = true;
            // the middle of a room may hold a mushroom, so the path only has to be followed from passage to passage
            while (tm < 150 && k < path.Count)
            {
                tm += Time.deltaTime; worst = Mathf.Max(worst, Time.unscaledDeltaTime * 1000); p.health = 100; var pos = p.transform.position; while (k < path.Count && Level(path[k] - pos).magnitude < 1.2f) { k++; stuck = 0; } if (k >= path.Count || Level(c.landmark.pos - pos).magnitude < c.landmark.R * .7f && k > path.Count - 40) { k = path.Count; break; }
                Go(path[k]); stuck += Time.deltaTime; if (stuck > 1.2f) p.auto = new Vector2(Mathf.Sin(tm * 1.1f) > 0 ? 1 : -1, .7f); if (stuck > 1 && p.Grounded && (int)(stuck * 2) % 3 == 0) p.autoJump = true; if (stuck > 2.4f) { k = Mathf.Min(k + 1, path.Count); stuck = 1; } if ((pos - last).magnitude > 6) { pulled = true; break; } last = pos; yield return null;
            }
            Inp.fast = false; p.auto = Vector2.zero; float left = Level(c.landmark.pos - p.transform.position).magnitude; Ok(!pulled, "nobody was pulled away on the way"); Ok(left < c.landmark.R + 2, "ran from the train to the Mother cap in " + F(tm) + " s, " + F(left) + " m left, now at height " + F(p.transform.position.y) + ", longest frame " + F(worst) + " ms"); yield return Shot(p.transform.position + Vector3.up * 1.7f, c.landmark.pos + Vector3.up * 6);
        }

        // ---------- pictures ----------
        IEnumerator Shot(Vector3 from, Vector3 to)
        {
            p.auto = Vector2.zero; p.locked = true; p.cc.enabled = false; p.transform.position = from - Vector3.up * 1.62f; p.transform.rotation = Quaternion.identity; var c = p.cam; c.transform.localPosition = Vector3.up * 1.62f; c.transform.rotation = Quaternion.LookRotation(to - from); Physics.SyncTransforms(); yield return new WaitForSeconds(.5f);
            c.targetTexture = rt; c.Render(); var old = RenderTexture.active; RenderTexture.active = rt; var one = new Texture2D(Wide, High, TextureFormat.RGB24, false); one.ReadPixels(new Rect(0, 0, Wide, High), 0, 0); RenderTexture.active = old; c.targetTexture = null; shots.Add(one);
        }
        void Page(string name)
        {
            if (shots.Count == 0) return; int rows = (shots.Count + Cols - 1) / Cols; var page = new Texture2D(Wide * Cols, High * rows, TextureFormat.RGB24, false); for (int i = 0; i < shots.Count; i++) { page.SetPixels32(i % Cols * Wide, (rows - 1 - i / Cols) * High, Wide, High, shots[i].GetPixels32()); Destroy(shots[i]); } File.WriteAllBytes(Path.Combine(dir, name + ".jpg"), page.EncodeToJPG(85)); Destroy(page);
        }
    }
}
