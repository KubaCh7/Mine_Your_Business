using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace CaveTest
{
    /// Automatic tour of the planned caves in the solo scene. Runs only when Unity or the game was started with -tour.
    /// Every cave: does a miner fit through every passage with everything built in it, does every room have a floor, how
    /// many places for ore there are, how long it takes to build and to draw, and one page of pictures.
    /// Result: Logs/CaveTest/tour, last line of tour.txt is "END errors n". Editor: CaveTest.EditorTools.TourRun.Run
    public class CaveTour : MonoBehaviour
    {
        const int Wide = 960, High = 540, Cols = 3;
        Game g; StreamWriter log; int errors; string dir; RenderTexture rt; readonly List<Texture2D> shots = new List<Texture2D>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ask() { if (Array.IndexOf(Environment.GetCommandLineArgs(), "-tour") >= 0 && FindAnyObjectByType<Game>()) new GameObject("Cave tour").AddComponent<CaveTour>(); }
        static string F(float x) { return x.ToString("0.0", CultureInfo.InvariantCulture); }
        void W(string s) { log.WriteLine(F(Time.realtimeSinceStartup) + " " + s); }
        void Ok(bool ok, string s) { W((ok ? "OK   " : "FAIL ") + s); if (!ok) errors++; }
        void Got(string m, string st, LogType t) { if (st.Contains("UnityEditor.Search")) return; if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; if (errors < 40) W("ERROR " + m + "\n" + st); } else if (m.StartsWith("CaveTest:")) W(m); }

        IEnumerator Start()
        {
            g = FindAnyObjectByType<Game>(); dir = Path.Combine(AutoTest.Dir, "tour"); Directory.CreateDirectory(dir); log = new StreamWriter(Path.Combine(dir, "tour.txt"), false) { AutoFlush = true }; Application.logMessageReceived += Got; Inp.test = true; W("START " + Application.unityVersion + " " + SystemInfo.graphicsDeviceName);
            StartCoroutine(Guard()); rt = new RenderTexture(Wide, High, 24, RenderTextureFormat.ARGB32); yield return new WaitForSeconds(2);
            foreach (CaveType t in Enum.GetValues(typeof(CaveType))) foreach (int seed in t == CaveType.FungalHollow ? new[] { 5, 9, 28 } : new[] { 3, 7, 11 }) { yield return Go(t, seed); if (g.world.plan == null) { W("SKIP " + t + " has no plan yet"); break; } Check(); yield return Stay(); yield return Pictures(t + "_" + g.world.cave.seed); }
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
        IEnumerator Go(CaveType t, int seed)
        {
            g.Hub(); yield return null; g.Go(t, seed); while (g.busy || !g.world) yield return null; g.world.events.next = float.MaxValue; g.player.health = 100; yield return new WaitForSeconds(1.5f);
            var w = g.world; int solid = w.GetComponentsInChildren<Collider>().Length; W("CAVE " + t + " " + seed + " rooms " + w.cave.rooms.Count + ", passages " + w.cave.tunnels.Count + ", models " + w.props + ", drawn " + w.GetComponentsInChildren<Renderer>().Length + ", colliders " + solid + ", lamps " + w.look.lamps.Count);
        }

        // ---------- can a miner get through ----------
        static readonly Collider[] hits = new Collider[16];
        void Check()
        {
            var w = g.world; var c = w.cave; int shut = 0, seen = 0; string first = null; Vector3 f;
            foreach (var t in c.tunnels)
            {
                if (t.bar != Bar.None || t.way == Way.Bridge) continue; int run = 0; for (int i = Mathf.Max(1, t.from); i < Mathf.Min(t.pts.Count - 1, t.to); i++)
                {
                    seen++; if (Fits(t.pts[i], Side(t, i), t.width * .5f, out f)) { run = 0; continue; } if (++run == 1) { shut++; if (first == null) { int n = Physics.OverlapCapsuleNonAlloc(t.pts[i] + Vector3.up * .6f, t.pts[i] + Vector3.up * 1.6f, .3f, hits, 1 | 1 << 28 | 1 << 29, QueryTriggerInteraction.Ignore); first = " first at " + t.pts[i] + " by " + (n > 0 ? hits[0].name : "?"); } }
                }
            }
            Ok(shut == 0, "a miner fits through " + (seen - shut) + " of " + seen + " places in the passages" + first);
            int none = 0; foreach (var r in c.rooms) { RaycastHit h; if (!Physics.Raycast(r.pos + Vector3.up * 2, Vector3.down, out h, 8, 1 | 1 << 28 | 1 << 29, QueryTriggerInteraction.Ignore)) none++; } Ok(none == 0, "rooms without a floor in the middle: " + none);
            Ok(w.WallSpots.Count >= 60, "places for ore in the walls " + w.WallSpots.Count + ", free places on the floor " + w.Spots.Count + ", " + w.Walk);
            if (w.cart) W("CART on " + c.track.Count + " m of rails");
        }
        static Vector3 Side(Tunnel t, int i) { var d = t.pts[i + 1] - t.pts[i - 1]; return new Vector3(-d.z, 0, d.x).normalized; }
        bool Fits(Vector3 p, Vector3 side, float half, out Vector3 floor)
        {
            floor = p; for (float x = 0; x < half; x += .25f) for (int e = -1; e <= 1; e += 2) { RaycastHit h; if (!Physics.Raycast(p + side * (x * e) + Vector3.up * 1.3f, Vector3.down, out h, 3, 1 | 1 << 28 | 1 << 29, QueryTriggerInteraction.Ignore)) continue; floor = h.point; if (!Physics.CheckCapsule(h.point + Vector3.up * .42f, h.point + Vector3.up * 1.5f, .3f, 1 | 1 << 28 | 1 << 29, QueryTriggerInteraction.Ignore)) return true; }
            return false;
        }

        /// Nobody who just stands in the lowest room, at the bottom of a shaft or in the main hall may be pulled out of it
        IEnumerator Stay()
        {
            var w = g.world; var c = w.cave; var pl = g.player; var low = c.landmark; foreach (var r in c.rooms) if (!r.open && r.pos.y < low.pos.y) low = r; var at = new List<Vector3> { c.landmark.pos, low.pos }; foreach (var s in c.shafts) at.Add(s.floor);
            foreach (var p in at) { Vector3 q; if (!c.Ground(p + Vector3.up * 1.7f, out q)) q = p; for (int i = 0; i < 12 && Physics.CheckCapsule(q + Vector3.up * .45f, q + Vector3.up * 1.5f, .35f, 1, QueryTriggerInteraction.Ignore); i++) { Vector3 z; var d = Quaternion.Euler(0, i * 60, 0) * Vector3.forward * (1.5f + i * .3f); if (c.Ground(p + d + Vector3.up * 1.7f, out z)) q = z; } pl.locked = false; pl.cc.enabled = true; pl.Teleport(q + Vector3.up * .3f, 0); yield return new WaitForSeconds(2.5f); var e = pl.transform.position; Ok((e - q).magnitude < 2.5f, "stands at " + q + (e - q).magnitude.ToString(" 0.0", CultureInfo.InvariantCulture) + " m away after 2.5 s"); }
        }

        // ---------- pictures ----------
        void Eye(Vector3 p, Vector3 to) { var l = g.player; l.locked = true; l.cc.enabled = false; l.transform.position = p - Vector3.up * 1.62f; l.transform.rotation = Quaternion.identity; l.cam.transform.localPosition = Vector3.up * 1.62f; l.cam.transform.rotation = Quaternion.LookRotation(to - p); Physics.SyncTransforms(); }
        IEnumerator Shot(Vector3 p, Vector3 to)
        {
            Eye(p, to); yield return new WaitForSeconds(.7f); g.player.health = 100; float worst = 0; for (int i = 0; i < 20; i++) { yield return null; worst += Time.unscaledDeltaTime * 50; } var c = g.player.cam; c.targetTexture = rt; c.Render(); var old = RenderTexture.active; RenderTexture.active = rt; var one = new Texture2D(Wide, High, TextureFormat.RGB24, false); one.ReadPixels(new Rect(0, 0, Wide, High), 0, 0); RenderTexture.active = old; c.targetTexture = null; shots.Add(one); W("VIEW " + shots.Count + " from " + p + " frame " + F(worst) + " ms");
        }
        /// From the way in that sees farthest, across the room
        IEnumerator Into(Room r)
        {
            var c = g.world.cave; Vector3 best = r.pos + Vector3.up * 1.7f; float far = 0; foreach (var t in c.tunnels) { if (t.a != r && t.b != r) continue; bool a = t.a == r; for (int i = 0; i < t.pts.Count; i++) { var p = t.pts[a ? i : t.pts.Count - 1 - i]; var o = p - r.pos; o.y = 0; Vector3 q; if (o.magnitude < r.R * .7f) continue; if (c.Ground(p + Vector3.up * 1.5f, out q) && !Physics.Linecast(q + Vector3.up * 1.7f, r.pos + Vector3.up * 1.8f, 1, QueryTriggerInteraction.Ignore) && o.magnitude > far) { far = o.magnitude; best = q + Vector3.up * 1.7f; } break; } }
            yield return Shot(best, far > 0 ? r.pos + Vector3.up * Mathf.Min(3, r.h * .3f) : best + Vector3.forward);
        }
        IEnumerator Pictures(string name)
        {
            var w = g.world; var c = w.cave; shots.Clear(); var turn = Quaternion.Euler(0, w.spawnYaw, 0); yield return Shot(w.spawn + Vector3.up * 1.7f, w.spawn + Vector3.up * 1.6f + turn * Vector3.forward * 5);
            foreach (var s in w.plan.signs) { var q = Quaternion.Euler(0, s.yaw, 0); yield return Shot(s.p + q * new Vector3(.4f, 1.7f, -3.2f), s.p + Vector3.up * 1.3f); }
            if (c.track.Count > 60) foreach (int i in new[] { 12, c.track.Count / 2 }) yield return Shot(c.track[i] + Vector3.up * 1.7f, c.track[i + 9] + Vector3.up * 1.2f);
            yield return Into(c.landmark); foreach (RoomUse u in Enum.GetValues(typeof(RoomUse))) { if (u == RoomUse.None || u == RoomUse.Hall) continue; var r = c.rooms.FindLast(x => x.use == u && !x.pocket && !x.open); if (r != null) yield return Into(r); }
            foreach (var t in c.tunnels) if (t.way == Way.Bridge) { yield return Shot(t.p0 + (t.p0 - t.p1).normalized * .8f + Vector3.up * 1.8f, t.Deck(.6f)); break; }
            foreach (var s in c.shafts) { var o = (s.top - s.mouth); o.y = 0; yield return Shot(s.top + o.normalized * 2.5f + Vector3.up * 2, s.mouth); yield return Shot(s.floor - o.normalized + Vector3.up * 1.7f, s.floor + o.normalized * 4 + Vector3.up * 1.5f); break; }
            if (c.rooms.Exists(r => r.open)) yield return Into(c.rooms.Find(r => r.open));
            int rows = (shots.Count + Cols - 1) / Cols; var page = new Texture2D(Wide * Cols, High * rows, TextureFormat.RGB24, false); for (int i = 0; i < shots.Count; i++) { page.SetPixels32(i % Cols * Wide, (rows - 1 - i / Cols) * High, Wide, High, shots[i].GetPixels32()); Destroy(shots[i]); } File.WriteAllBytes(Path.Combine(dir, name + ".jpg"), page.EncodeToJPG(85)); Destroy(page);
        }
    }
}
