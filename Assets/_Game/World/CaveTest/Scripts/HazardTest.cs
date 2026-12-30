using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace CaveTest
{
    /// Automatic test of the cave events in the solo scene. Runs only when Unity or the game was started with -hazards.
    /// One cave for pictures (every event as a row of frames), then more caves without pictures: does the heap close the
    /// passage, does the bridge go down, does the cart hit, does the power come back, how long is the longest frame.
    /// Result: Logs/CaveTest/hazards, last line of hazards.txt is "END errors n". Editor: CaveTest.EditorTools.HazardRun.Run
    public class HazardTest : MonoBehaviour
    {
        Game g; StreamWriter log; int errors; RenderTexture rt; Texture2D page; string dir; float worst; bool timing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ask() { if (Array.IndexOf(Environment.GetCommandLineArgs(), "-hazards") >= 0 && FindAnyObjectByType<Game>()) new GameObject("Hazard test").AddComponent<HazardTest>(); }
        void W(string s) { log.WriteLine(Time.realtimeSinceStartup.ToString("0.0", CultureInfo.InvariantCulture) + " " + s); }
        void Ok(bool ok, string s) { W((ok ? "OK   " : "FAIL ") + s); if (!ok) errors++; }
        void Got(string m, string st, LogType t) { if (st.Contains("UnityEditor.Search")) return; if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; if (errors < 40) W("ERROR " + m + "\n" + st); } else if (m.StartsWith("Cave events")) W(m); }
        void Update() { if (timing) worst = Mathf.Max(worst, Time.unscaledDeltaTime * 1000); }

        IEnumerator Start()
        {
            g = FindAnyObjectByType<Game>(); dir = Path.Combine(AutoTest.Dir, "hazards"); Directory.CreateDirectory(dir); log = new StreamWriter(Path.Combine(dir, "hazards.txt"), false) { AutoFlush = true }; Application.logMessageReceived += Got; Inp.test = true; W("START " + Application.unityVersion + " " + SystemInfo.graphicsDeviceName);
            StartCoroutine(Guard()); yield return new WaitForSeconds(2); yield return Pictures(CaveType.RustyVein, 201); foreach (int seed in new[] { 7, 58, 311 }) yield return Checks(CaveType.RustyVein, seed); yield return Checks(CaveType.FloodedShaft, 12); yield return Drop(91); yield return Death(90); yield return Pictures(CaveType.FungalHollow, 14);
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

        IEnumerator Cave_(CaveType t, int seed) { g.Hub(); yield return null; g.Go(t, seed); while (g.busy || !g.world) yield return null; g.world.events.next = float.MaxValue; g.player.health = 100; yield return new WaitForSeconds(1.5f); int[] n = new int[5]; foreach (var h in g.world.cave.hazards) n[(int)h.kind]++; W("CAVE " + t + " " + seed + " rooms " + g.world.cave.rooms.Count + " places: ceiling " + n[(int)SiteKind.Ceiling] + ", bridge " + n[(int)SiteKind.Bridge] + ", vent " + n[(int)SiteKind.Vent] + ", track " + g.world.track.Count); }

        // ---------- the eye ----------
        void Eye(Vector3 p, Vector3 to) { var l = g.player; l.locked = true; l.cc.enabled = false; l.transform.position = p - Vector3.up * 1.62f; l.transform.rotation = Quaternion.identity; l.cam.transform.localPosition = Vector3.up * 1.62f; l.cam.transform.rotation = Quaternion.LookRotation(to - p); Physics.SyncTransforms(); }
        /// Stands on the floor some way off, with nothing in between
        bool From(Vector3 at, Vector3 way, float dist, float up)
        {
            var c = g.world.cave; for (float f = dist; f > 3; f -= .5f) for (int a = 0; a < 12; a++) { var d = Quaternion.Euler(0, (a + 1) / 2 * 15 * (a % 2 == 0 ? 1 : -1), 0) * way; Vector3 h; if (!c.Ground(at + d * f + Vector3.up * 1.5f, out h) || Mathf.Abs(h.y - at.y) > 3) continue; var e = h + Vector3.up * 1.65f; if (c.Sample(e) < .35f || Physics.Linecast(e, at + Vector3.up * up, 1, QueryTriggerInteraction.Ignore)) continue; Eye(e, at + Vector3.up * up); return true; } return false;
        }
        /// Next to the rails, where the most of them can be seen
        int Beside(World w)
        {
            int best = 40; float most = -1; Vector3 eye = w.track[40] + Vector3.up * 1.7f; for (int a = Mathf.Max(32, w.events.Parked() + 34); a < w.track.Count - 8; a += 2) foreach (float s in new[] { -1.5f, -1, 1, 1.5f })
            {
                var e = w.track[a] + Vector3.up * 1.7f + Vector3.Cross((w.track[a + 1] - w.track[a]).normalized, Vector3.up) * s; if (w.cave.Sample(e) < .5f) continue; int far = 0; for (int i = 3; i < 26 && !Physics.Linecast(e, w.track[a - i] + Vector3.up * .8f, 1, QueryTriggerInteraction.Ignore); i++) far = i; if (far <= most) continue; most = far; best = a; eye = e;
            }
            W("CART seen over " + most + " m of rails"); Eye(eye, w.track[best - 10] + Vector3.up * .7f); return best;
        }
        const int Wide = 640, High = 360, Cols = 3;
        IEnumerator Row(string name, float every, int count)
        {
            if (!rt) rt = new RenderTexture(Wide, High, 24, RenderTextureFormat.ARGB32); int rows = (count + Cols - 1) / Cols; page = new Texture2D(Wide * Cols, High * rows, TextureFormat.RGB24, false); var one = new Texture2D(Wide, High, TextureFormat.RGB24, false); var c = g.player.cam; float t0 = Time.time;
            for (int i = 0; i < count; i++) { while (Time.time - t0 < i * every) yield return null; g.player.health = 100; c.targetTexture = rt; c.Render(); var old = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, Wide, High), 0, 0); RenderTexture.active = old; c.targetTexture = null; page.SetPixels32(i % Cols * Wide, (rows - 1 - i / Cols) * High, Wide, High, one.GetPixels32()); }
            File.WriteAllBytes(Path.Combine(dir, name + ".jpg"), page.EncodeToJPG(86)); Destroy(page); Destroy(one);
        }

        IEnumerator Pictures(CaveType t, int seed)
        {
            yield return Cave_(t, seed); var w = g.world; var c = w.cave; var ev = w.events; string n = t + "_";
            var site = c.hazards.FindAll(h => h.kind == SiteKind.Ceiling); if (t == CaveType.RustyVein)
            {
                foreach (var h in site) if (From(h.pos, h.dir, 9, 1.3f) || From(h.pos, -h.dir, 9, 1.3f)) { ev.Order(HazardKind.CeilingFall, c.hazards.IndexOf(h), 1); yield return Row(n + "ceiling", .75f, 15); break; }
                site = c.hazards.FindAll(h => h.kind == SiteKind.Bridge); foreach (var h in site) { var tn = c.tunnels[h.tunnel]; var mid = tn.Deck(.5f); var back = Cave.Way2(tn.p1, tn.p0); Eye(tn.p0 + back * 2.2f + Vector3.up * 2.1f + new Vector3(-back.z, 0, back.x) * 1.4f, tn.Deck(.35f)); { ev.Order(HazardKind.BridgeTear, c.hazards.IndexOf(h), 1); yield return new WaitForSeconds(3.5f); yield return Row(n + "bridge", .35f, 15); break; } }
                if (w.track.Count > 50) { int a = Beside(w); ev.Order(HazardKind.RunawayCart, Mathf.Max(1, a - 30), 1); yield return new WaitForSeconds(3); yield return Row(n + "cart", .35f, 15); yield return new WaitForSeconds(9); }
                site = c.hazards.FindAll(h => h.kind == SiteKind.Vent); foreach (var h in site) if (From(h.pos, h.dir, 9, .8f) || From(h.pos, -h.dir, 9, .8f)) { ev.Order(HazardKind.GasBlast, c.hazards.IndexOf(h), 1); yield return new WaitForSeconds(4.6f); yield return Row(n + "gas", .22f, 15); break; }
            }
            if (t == CaveType.FungalHollow)
            {
                foreach (var h in c.hazards) if (h.kind == SiteKind.Vent && (From(h.pos, h.dir, 11, 1.5f) || From(h.pos, -h.dir, 11, 1.5f))) { ev.Order(HazardKind.Spores, c.hazards.IndexOf(h), 1); yield return Row(n + "spores", .8f, 12); Ok(ev.cloudR > 5, "the spore cloud grew to " + ev.cloudR + " m"); break; }
            }
            // where the bats come past: a passage on their way, seen along it
            var from = c.station; var walk = c.WalkHome(); foreach (var r in c.rooms) if (walk[r.id] > walk[from.id]) from = r; var way = c.Route(from, c.station); var pass = way[way.Count - 1]; bool inward = pass.b == c.station; int p0 = pass.pts.Count / 2; Vector3 floor; if (c.Ground(pass.pts[p0] + Vector3.up * 1.5f, out floor)) { int look = Mathf.Clamp(p0 + (inward ? -6 : 6), 0, pass.pts.Count - 1); Eye(floor + Vector3.up * 1.65f, pass.pts[look] + Vector3.up * 1.9f); }
            float len = 0; foreach (var x in way) len += x.Length; ev.Order(HazardKind.Bats, -1, 1); yield return new WaitForSeconds(Mathf.Max(0, (len - pass.Length * .5f) / 11 - 1)); yield return Row(n + "bats", .3f, 15); yield return new WaitForSeconds(5);
            ev.Order(HazardKind.Tremor, -1, 1); yield return Row(n + "tremor", .7f, 9); yield return new WaitForSeconds(3);
            Ok(string.IsNullOrEmpty(ev.banner) && string.IsNullOrEmpty(ev.sub), "no event wrote on the screen in " + t);
            ev.Order(HazardKind.Blackout, -1, 1); yield return Row(n + "blackout", .4f, 12); Ok(w.dark, "the power stays off");
        }

        // ---------- does it do what it should ----------
        IEnumerator Checks(CaveType t, int seed)
        {
            yield return Cave_(t, seed); var w = g.world; var c = w.cave; var ev = w.events; var p = g.player; yield return new WaitForSeconds(7);
            for (int k = 0; k < 2; k++)
            {
                var h = c.hazards.Find(x => x.kind == SiteKind.Ceiling && !c.tunnels[x.tunnel].blocked); if (h == null) break; Eye(h.pos + h.dir * 14 + Vector3.up * 1.6f, h.pos + Vector3.up); Begin(); ev.Order(HazardKind.CeilingFall, c.hazards.IndexOf(h), 5 + k); yield return new WaitForSeconds(10); Stop_("ceiling"); Ok(c.tunnels[h.tunnel].blocked, "the passage counts as shut"); Ok(!Through(h), "nobody fits through the heap at " + h.pos);
            }
            if (c.hazards.Exists(x => x.kind == SiteKind.Bridge))
            {
                var h = c.hazards.Find(x => x.kind == SiteKind.Bridge); var span = w.spans.Find(x => x.t == c.tunnels[h.tunnel]); Eye(span.t.Deck(0) + Vector3.up * 1.7f, span.t.Deck(.5f)); Begin(); ev.Order(HazardKind.BridgeTear, c.hazards.IndexOf(h), 5); int parts = 0; float deck = span.t.Deck(.5f).y, low = deck; for (float e = Time.time + 10; Time.time < e;) { int on = 0; foreach (Transform x in w.transform) if (x.name == "Przeslo" || x.name.StartsWith("rv_bridge")) { on++; if (x.GetComponent<Rigidbody>()) low = Mathf.Min(low, x.position.y); } parts = Mathf.Max(parts, on); yield return null; } Stop_("bridge"); Ok(span.down, "the bridge is down"); Ok(parts > 3 && low < deck - 2, "the bridge came apart and fell: " + parts + " pieces, " + (deck - low).ToString("0.0", CultureInfo.InvariantCulture) + " m deep"); Ok(!Physics.Raycast(c.tunnels[h.tunnel].Deck(.5f) + Vector3.up * .6f, Vector3.down, 1.4f, 1, QueryTriggerInteraction.Ignore), "nothing to stand on where the bridge was");
            }
            if (t == CaveType.RustyVein && w.track.Count > 60)
            {
                int from = Mathf.Max(20, ev.Parked() + 6), stand = Mathf.Min(from + 25, w.track.Count - 3); W("CART of the crew at point " + ev.Parked() + " of the rails"); Eye(w.track[stand] + Vector3.up * 1.7f, w.track[stand - 5] + Vector3.up); p.health = 100; Begin(); ev.Order(HazardKind.RunawayCart, from, 5); float low = 100; bool seen = false, flew = false; for (float e = Time.time + 17; Time.time < e;) { flew |= p.Fallen; low = Mathf.Min(low, p.health); seen |= ev.cart; yield return null; } Stop_("cart"); Ok(seen && low < 100, "the cart hit who stood on the rails, health " + low); Ok(flew, "the cart threw the body as a ragdoll"); Ok(!p.Fallen, "and the player got up again"); Ok(!ev.cart, "the cart is wrecked in the end"); yield return Shoved_();
                Eye(w.track[stand] + Vector3.up * 1.7f + Vector3.Cross((w.track[stand + 1] - w.track[stand]).normalized, Vector3.up) * 2, w.track[stand - 5] + Vector3.up); bool past = false; p.health = 100; low = 100; ev.Order(HazardKind.RunawayCart, from, 6); for (float e = Time.time + 9; Time.time < e;) { low = Mathf.Min(low, p.health); past |= ev.cart && (ev.cart.position - w.track[stand]).sqrMagnitude < 4; yield return null; } Ok(past && low > 99, "two metres beside the rails is safe, health " + low); yield return new WaitForSeconds(6);
            }
            var v = c.hazards.Find(x => x.kind == SiteKind.Vent); if (v != null) { Eye(v.pos + v.dir * 2 + Vector3.up * 1.65f, v.pos + Vector3.up); p.health = 100; Begin(); ev.Order(HazardKind.GasBlast, c.hazards.IndexOf(v), 5); yield return new WaitForSeconds(4); float before = p.health; bool blown = false; for (float e = Time.time + 9; Time.time < e;) { blown |= p.Fallen; yield return null; } Stop_("gas"); Ok(blown && !p.Fallen, "the blast threw the body as a ragdoll and the player got up again"); Ok(before > 99, "the gas alone does no harm, it warns"); Ok(p.health < 80, "the blast hits two metres away, health " + p.health); }
            p.health = 100; Begin(); ev.Order(HazardKind.Bats, -1, 5); int most = 0, inRock = 0, all = 0; for (float e = Time.time + 6; Time.time < e;) { int on = 0; foreach (var b in ev.Bats) if (b && b.gameObject.activeSelf) { on++; all++; if (c.Sample(b.position) < 0) inRock++; } most = Mathf.Max(most, on); yield return null; } Stop_("bats"); Ok(most > 20, "bats in the air: " + most); Ok(inRock < all * .06f, "bats inside rock: " + inRock + " of " + all);
            Begin(); ev.Order(HazardKind.Tremor, -1, 5); yield return new WaitForSeconds(7); Stop_("tremor");
            Begin(); ev.Order(HazardKind.Blackout, -1, 5, 0); yield return new WaitForSeconds(6); Stop_("blackout"); Ok(w.dark, "the power is off"); Time.timeScale = 4; yield return new WaitForSeconds(38); Time.timeScale = 1; Ok(!w.dark, "the power came back"); Ok(string.IsNullOrEmpty(ev.banner), "no event wrote on the screen");
        }
        /// The wreck lies on the rails. E shoves it off, and the crew's cart gets through
        IEnumerator Shoved_()
        {
            var x = CaveRig.LastWreck; Ok(x, "a wreck is left on the rails"); if (!x) yield break; var p = g.player; var at = x.transform.position; Ok(!x.Free, "it is in the way of a cart");
            Eye(at + Vector3.up * 1.7f - x.transform.right * 1.9f, at); yield return new WaitForSeconds(.3f); System.Action act; string says = CaveRig.Hint(p.transform.position, out act); Ok(says == "[E] Shove it off the rails" && act != null, "the wreck offers to be shoved: " + says); if (act == null) yield break;
            act(); yield return new WaitForSeconds(1.5f); Ok(x.Free, "the rails are free, the wreck moved " + (x.transform.position - at).magnitude.ToString("0.0", CultureInfo.InvariantCulture) + " m"); Vector3 floor; Ok(g.world.cave.Ground(x.transform.position + Vector3.up * 1.2f, out floor) && Mathf.Abs(floor.y - x.transform.position.y) < .5f, "it lies on the floor beside them");
        }
        /// Right under the falling roof: the body flies, stays down, and the solo game wakes up in the lobby
        IEnumerator Death(int seed)
        {
            yield return Cave_(CaveType.RustyVein, seed); var c = g.world.cave; var p = g.player; var h = c.hazards.Find(x => x.kind == SiteKind.Ceiling); Eye(h.pos + Vector3.up * 1.65f, h.pos + h.dir * 5 + Vector3.up * 1.5f); p.health = 100; g.world.events.Order(HazardKind.CeilingFall, c.hazards.IndexOf(h), 5);
            bool flew = false; float far = 0; var at = h.pos + Vector3.up; for (float e = Time.time + 25; Time.time < e && g.world;) { if (p.Fallen) { flew = true; far = Mathf.Max(far, (p.body.rag.Hips.position - at).magnitude); } yield return null; } Ok(flew, "the falling roof threw the body as a ragdoll, " + far.ToString("0.0", CultureInfo.InvariantCulture) + " m"); Ok(!g.world, "who stood right under it did not get up in the cave");
        }
        /// On the bridge when it goes: a tumbling body, then out of the chasm again
        IEnumerator Drop(int seed)
        {
            yield return Cave_(CaveType.RustyVein, seed); var c = g.world.cave; var p = g.player; var h = c.hazards.Find(x => x.kind == SiteKind.Bridge); if (h == null) { W("no bridge in cave " + seed); yield break; } var t = c.tunnels[h.tunnel]; p.locked = false; p.cc.enabled = true; p.Teleport(t.Deck(.4f) + Vector3.up * .3f, 0); yield return new WaitForSeconds(1); Ok(Mathf.Abs(p.transform.position.y - t.Deck(.4f).y) < 1.5f, "the player stands on the bridge"); p.health = 100;
            g.world.events.Order(HazardKind.BridgeTear, c.hazards.IndexOf(h), 5); bool flew = false; float low = 999; for (float e = Time.time + 25; Time.time < e && g.world;) { flew |= p.Fallen; low = Mathf.Min(low, p.transform.position.y); yield return null; } Ok(flew, "the bridge took the player down as a ragdoll, lowest point " + low.ToString("0", CultureInfo.InvariantCulture)); Ok(!p.Fallen && !g.busy, "afterwards the player stands again");
        }
        void Begin() { worst = 0; timing = true; }
        void Stop_(string n) { timing = false; W("FRAME longest during " + n + ": " + worst.ToString("0", CultureInfo.InvariantCulture) + " ms"); }
        /// Is there a straight way through the heap for a body, also when it crouches or stands on the lower stones
        bool Through(HazardSite h)
        {
            var side = new Vector3(-h.dir.z, 0, h.dir.x); for (float s = -h.width * .5f; s <= h.width * .5f; s += .25f) for (float y = .5f; y < 2.6f; y += .3f) { var a = h.pos + side * s + Vector3.up * y - h.dir * 3; if (g.world.cave.Sample(h.pos + side * s + Vector3.up * y) < .3f) continue; if (!Physics.SphereCast(a, .3f, h.dir, out _, 6, 1, QueryTriggerInteraction.Ignore)) return true; } return false;
        }
    }
    public partial class EventRunner
    {
        /// For tests: exactly this event at this place, now
        public void Order(HazardKind k, int site, int seed, int way = 1) { Play(new HazardOrder { id = (ushort)(9000 + seed), kind = k, site = (short)site, way = (sbyte)way, seed = seed, start = HazardNet.Now }); }
        public IEnumerable<Transform> Bats { get { foreach (Transform t in fx) if (t.name.Contains("batfly")) yield return t; } }
    }
}
