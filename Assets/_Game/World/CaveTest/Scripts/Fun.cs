using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Smaczki: pnacza, nietoperze, ukryte kaczki, tabliczki, gejzery i spadajace sople.
    public partial class World
    {
        /// Kazda mapa ma swoje pnacza: zielone, uschniete albo morskie
        string Vine { get { return (Fung ? "vine" : Rust ? "dvine" : "svine") + cave.Ri(0, 3); } }
        string Ivy { get { return (Fung ? "ivy" : Rust ? "divy" : "sivy") + cave.Ri(0, 2); } }
        void Extras()
        {
            Vector3 p, a, n, c, g; foreach (var z in cave.zones)
            {
                float area = z.a * z.b; int k = Fung ? Mathf.RoundToInt((z.a + z.b) * 1.1f) : 0;
                for (int i = 0; i < k; i++) { float an = Rf(0, 6.283f); var f = z.At(an, .5f); f.y = Mathf.Lerp(z.floor + 3, z.top - 5, Rf(0, 1)); if (cave.Sample(f) < .5f || !cave.March(f, Flat(z.At(an, 1) - z.At(an, 0)), z.a, out a)) continue; n = cave.Normal(a); if (Mathf.Abs(n.y) > .55f) continue; Put(Ivy, a - Flat(n) * .1f, Yaw(-n), Rf(1.6f, 3.6f)); }
                for (int i = 0, m = Fung ? Mathf.RoundToInt(area * .030f) : 0; i < m; i++) { p = z.At(Rf(0, 6.283f), Mathf.Sqrt(Rf(0, 1)) * .95f); p.y = z.pos.y + 4; if (cave.Sample(p) < .4f || !cave.Ceiling(p, out c)) continue; string v = Vine; float s = Mathf.Min(Rf(1.4f, 3.6f), (c.y - Highest(p) - 4.5f) / Props.mesh[v].bounds.size.y); if (s > .7f) Put(v, c + Vector3.up * .15f, Rf(0, 360), s); }
                if (Rust) for (int i = 0; i < 4; i++) { p = z.At(Rf(0, 6.283f), Rf(.1f, .85f)); p.y = z.pos.y + 4; if (cave.Sample(p) < .4f || !cave.Ceiling(p, out c)) continue; float y = Highest(p) + Rf(4, 8); if (y < -500) y = z.pos.y; if (c.y - y < 3) continue; wires.Line(new Vector3(c.x, y, c.z), c, .045f, "iron"); Put("hook", new Vector3(c.x, y + .05f, c.z), Rf(0, 360), 1.9f); }
            }
            foreach (var t in cave.tunnels)
            {
                if (t.way == Way.Arch) for (int i = t.from; i <= t.to; i++) { if (P(.45f)) continue; if (cave.Sample(t.pts[i] + Vector3.down * 9) > .3f && cave.Ceiling(t.pts[i] + Vector3.down * 9, out c) && c.y < t.pts[i].y) { if (P(.2f)) Bats(c, 5); else if (Fung) Put(Vine, c + Vector3.up * .1f, Rf(0, 360), Rf(.7f, 1.5f)); } }
                if (t.way == Way.Gorge) for (int i = t.from; i <= t.to; i++) { if (!cave.Ground(t.pts[i] + Vector3.up * 1.6f, out g)) continue; if (Fung && P(.5f) && Wall(g + Vector3.up * Rf(1.2f, 3.2f), Side(t, i) * (P(.5f) ? 1 : -1), 8, out a, out n)) Put(Ivy, a - n * .08f, Yaw(-n), Rf(.8f, 1.8f)); if (Fung && P(.35f) && cave.Ceiling(g + Vector3.up, out c)) { string v = Vine; float s = Mathf.Min(Rf(.7f, 1.8f), (c.y - g.y - 2.4f) / Props.mesh[v].bounds.size.y); if (s > .3f) Put(v, c + Vector3.up * .1f + Side(t, i) * Rf(-1, 1), Rf(0, 360), s); } if (P(.09f) && cave.Ceiling(g + Vector3.up, out c)) Bats(c, cave.Ri(5, 11)); }
                if (t.way == Way.Bridge && P(.34f)) { var d = Cave.Way2(t.p0, t.p1); if (P(.5f)) d = -d; var e = d == Cave.Way2(t.p0, t.p1) ? t.p0 : t.p1; if (cave.Ground(e - d * .9f + Vector3.Cross(Vector3.up, d) * (t.width * .5f + .95f) * (P(.5f) ? 1 : -1) + Vector3.up * 1.5f, out g) && Mathf.Abs(g.y - e.y) < 1.1f) Drop("sign_j" + joke.Next(), g, Yaw(d) + Rf(-14, 14), .85f, -.9f); }
            }
            foreach (var r in cave.rooms) if (!r.open && r != cave.station) { if (P(.6f) && cave.Spot(r, .1f, .7f, out p) && cave.Ceiling(p + Vector3.up, out c)) Bats(c, cave.Ri(4, 9)); for (int i = 0; Fung && i < 5; i++) if (Wall(r.pos + Vector3.up * Rf(1.6f, 3), Dir(Rf(0, 6.283f)), r.R * 1.7f, out a, out n)) Put(Ivy, a - n * .08f, Yaw(-n), Rf(.8f, 1.7f)); }
            Ducks(); if (Wet) Geysers(); if (Rust) Ore();
        }
        /// Zylki rudy w scianach kopalni: male, lsniace bryly miedzi i zlota
        void Ore()
        {
            Vector3 g, a, n; foreach (var t in cave.tunnels) { if (t.way != Way.Gorge) continue; var bd = new Boards(); int got = 0; for (int i = t.from; i <= t.to; i++) { if (P(.55f) || !cave.Ground(t.pts[i] + Vector3.up * 1.6f, out g) || !Wall(g + Vector3.up * Rf(.6f, 2.4f), Side(t, i) * (P(.5f) ? 1 : -1), 6, out a, out n)) continue; Vein(bd, a, n, P(.25f) ? "gold" : "copper"); got++; } if (got > 0) bd.Flush("Zyla", deco, 28); }
            foreach (var r in cave.rooms) { if (r.open || r == cave.station) continue; var bd = new Boards(); int got = 0; for (int i = 0; i < 7; i++) if (Wall(r.pos + Vector3.up * Rf(.8f, 3.4f), Dir(Rf(0, 6.283f)), r.R * 1.7f, out a, out n)) { Vein(bd, a, n, P(.3f) ? "gold" : "copper"); got++; } if (got > 0) bd.Flush("Zyla", deco, 28); }
        }
        void Vein(Boards bd, Vector3 a, Vector3 n, string m) { Vector3 q, u; var s = Vector3.Cross(Vector3.up, n); float lean = Rf(-.9f, .9f); for (int i = 0, k = cave.Ri(4, 9); i < k; i++) { float x = (i - k * .5f) * Rf(.18f, .3f); var p = a + s * x + Vector3.up * (x * lean + Rf(-.12f, .12f)) + n * .8f; if (!cave.March(p, -n, 2.2f, out q)) continue; u = Vector3.one * Rf(.035f, .13f); u.x *= Rf(.7f, 1.6f); bd.Box(q - n * (Mathf.Min(u.x, u.y) * .55f), Quaternion.Euler(Rf(0, 360), Rf(0, 360), Rf(0, 360)), u, m); } }
        Vector3 Side(Tunnel t, int i) { var d = Flat(t.pts[Mathf.Min(i + 1, t.pts.Count - 1)] - t.pts[Mathf.Max(i - 1, 0)]); return new Vector3(-d.z, 0, d.x); }
        Cave.Bag<int> joke_; Cave.Bag<int> joke { get { return joke_ ?? (joke_ = new Cave.Bag<int>(cave.rnd, 0, 1, 2, 3, 4, 5, 6)); } }

        // ---------- nietoperze ----------
        void Bats(Vector3 c, int n)
        {
            var g = new GameObject("Nietoperze"); g.transform.SetParent(transform, false); g.transform.position = c; var f = g.AddComponent<Flock>(); f.w = this; for (int i = 0; i < n; i++) { var p = c + new Vector3(Rf(-.9f, .9f), 0, Rf(-.9f, .9f)); Vector3 h; if (cave.Sample(p + Vector3.down * .6f) <= .1f || !cave.Ceiling(p + Vector3.down * .6f, out h) || h.y - c.y > 1.5f) continue; p = h; f.bats.Add(Props.Put("bat", p + Vector3.up * .03f, Quaternion.Euler(0, Rf(0, 360), 0), Vector3.one * Rf(.85f, 1.3f), g.transform, false).transform); }
        }

        // ---------- kaczki ----------
        public int ducks, duckTotal; static readonly string[] Quacks = { "It judges you silently.", "How did it get here?", "It was here before the mine.", "Gary's best friend.", "It knows the way out. It won't tell.", "Certified safety inspector.", "It never blinked.", "It owes you nothing.", "Still waiting for the train.", "Employee of the month." };
        /// Siedem kaczek w glupich miejscach: na slupach, pod mostami, na dnie, w katach
        void Ducks()
        {
            var at = new List<Vector3>(); Vector3 g; foreach (var s in cave.stones) if (P(.3f)) at.Add(new Vector3(s.x, s.y + 1, s.z)); foreach (var t in cave.tunnels) if (t.way == Way.Bridge && P(.25f)) at.Add(t.Deck(.5f) + Vector3.down * 2); foreach (var z in cave.zones) for (int i = 0; i < 2; i++) at.Add(new Vector3(z.At(Rf(0, 6.283f), Rf(.2f, .8f)).x, z.floor + 8, z.At(Rf(0, 6.283f), Rf(.2f, .8f)).z)); foreach (var r in cave.rooms) if (r != cave.station && cave.Spot(r, .75f, 1, out g)) at.Add(g + Vector3.up);
            for (int i = at.Count - 1; i > 0; i--) { int k = cave.Ri(0, i + 1); var x = at[i]; at[i] = at[k]; at[k] = x; }
            foreach (var q in at) { if (duckTotal >= 7) break; if (cave.Sample(q) < .1f || !cave.March(q, Vector3.down, 60, out g)) continue; bool abyss = false; foreach (var z in cave.zones) if ((!z.exit || Wet) && g.y < z.floor + 8 && z.Q(g.x, g.z) < 1.2f) abyss = true; if (abyss) continue; var o = Put("duck", g + Vector3.down * .02f, Rf(0, 360), 1.5f); duckTotal++; Use u = null; var d = o; u = Add(g, "star", null, () => "[E] Quack?", () => { u.gone = true; ducks++; Destroy(d); game.Earn(7); if (ducks == duckTotal) { int all = game.Earn(777); events.Say("DUCK LORD", "You found all " + duckTotal + " ducks. +$" + all, 6); } else game.Note("Duck " + ducks + "/" + duckTotal + ". " + Quacks[Random.Range(0, Quacks.Length)], 4); }, 2.4f); u.hidden = true; }
        }

        // ---------- gejzery ----------
        void Geysers()
        {
            Vector3 p; int n = cave.Ri(4, 7); foreach (var r in Pool(x => x.open && x != cave.landmark)) { if (n <= 0) break; for (int i = 0; i < 10; i++) if (cave.Spot(r, .2f, .75f, out p) && Free(p, 1.3f, .5f) && Firm(p, 1.1f)) { var o = Put("geyser", p + Vector3.down * .05f, Rf(0, 360), 1); Take(p, 1.6f); var g = o.AddComponent<Geyser>(); g.w = this; g.next = Rf(2, 11); n--; break; } }
        }
        /// Po wybuchu najblizsze sople odpadaja od stropu
        void Shake(Vector3 c) { int left = 4; foreach (Transform t in deco) { if (left <= 0) break; if (!(t.name.StartsWith("fang") || t.name.StartsWith("tite")) || (t.position - c).sqrMagnitude > 900 || Random.value < .5f || t.GetComponent<Drop_>()) continue; var d = t.gameObject.AddComponent<Drop_>(); d.w = this; d.wait = Random.Range(.3f, 1.6f); left--; } }
    }

    /// Stado: wisi pod stropem, a gdy ktos podejdzie, zrywa sie i odlatuje
    public class Flock : MonoBehaviour
    {
        public World w; public readonly List<Transform> bats = new List<Transform>(); float t = -1; Vector3 dir;
        void Update()
        {
            var p = w.game.player.transform.position; if (t < 0) { var q = p - transform.position; if (q.x * q.x + q.z * q.z > 36 || Mathf.Abs(q.y) > 14) return; t = 0; dir = new Vector3(q.x, 0, q.z).normalized; for (int i = 0; i < bats.Count; i++) { var o = Props.Put("batfly", bats[i].position + Vector3.down * .3f, Quaternion.identity, bats[i].localScale * 1.25f, transform, false); Destroy(bats[i].gameObject); bats[i] = o.transform; } }
            t += Time.deltaTime; for (int i = 0; i < bats.Count; i++) { float a = i * 2.4f + t * (3 + i % 3), s = 1 + t * 2.2f; var v = (dir * (5 + i % 4) + new Vector3(Mathf.Cos(a), Mathf.Sin(t * 5 + i) * .5f - (t < .8f ? 1.4f : -.8f), Mathf.Sin(a)) * 4) * Time.deltaTime; var b = bats[i]; if (w.cave.Sample(b.position + v) < .3f) v = Vector3.up * .5f * Time.deltaTime; b.position += v; if (v.sqrMagnitude > 1e-6f) b.rotation = Quaternion.LookRotation(-v); float k = b.localScale.x; b.localScale = new Vector3(k, k * 1, k); b.rotation *= Quaternion.Euler(0, 0, Mathf.Sin(t * 26 + i * 2) * 38); }
            if (t > 6) Destroy(gameObject);
        }
    }
    /// Gejzer: najpierw bulgocze, potem wyrzuca kazdego, kto na nim stoi
    public class Geyser : MonoBehaviour
    {
        public World w; public float next; bool warned; float until; ParticleSystem jet; bool hit;
        void Update()
        {
            var pl = w.game.player; var p = transform.position; if ((pl.transform.position - p).sqrMagnitude > 4900) { next = Mathf.Max(next, .5f); return; } next -= Time.deltaTime; if (next < 1.5f && !warned) { warned = true; var b = w.events.Fx("Bulgot", p + Vector3.up * .3f, new Color(.7f, .95f, 1, .7f), 60, .5f, .14f, 1.2f, .3f, new Vector3(.7f, .1f, .7f), true, 1); w.events.Puff(b, 1.4f, 1); }
            if (next < 0) { next = Random.Range(7f, 13); warned = hit = false; until = Time.time + 1.3f; jet = w.events.Fx("Gejzer", p + Vector3.up * .4f, new Color(.8f, .95f, 1, .75f), 170, 1.1f, .9f, 1, -1.6f, new Vector3(.5f, .2f, .5f)); }
            if (Time.time < until && !hit) { var d = pl.transform.position - p; if (d.y > -.6f && d.y < 3 && d.x * d.x + d.z * d.z < 2) { hit = true; pl.Bounce(Random.Range(14f, 19f)); pl.shake = .5f; } } else if (jet && Time.time > until) { w.events.Stop(jet, 2); jet = null; }
        }
    }
    /// Sopel, ktory odpadl od stropu
    public class Drop_ : MonoBehaviour
    {
        public World w; public float wait; float v; Vector3 at; bool set; void Update()
        {
            if (!set) { set = true; at = transform.position; } if ((wait -= Time.deltaTime) > 0) { transform.position = at + Random.insideUnitSphere * .05f; return; } v += 18 * Time.deltaTime; var p = transform.position + Vector3.down * v * Time.deltaTime; transform.position = p; float len = GetComponent<MeshFilter>().sharedMesh.bounds.size.y * transform.localScale.y; var tip = p + Vector3.down * len * .8f; var q = w.game.player.transform.position; if (Mathf.Abs(q.x - p.x) < 1.1f && Mathf.Abs(q.z - p.z) < 1.1f && tip.y < q.y + 1.6f && p.y > q.y) { w.game.Hit(new Vector3(q.x - p.x, 0, q.z - p.z).normalized * 6 + Vector3.up * 3, 35, true, "Something fell on your head."); End(tip); return; }
            if (w.cave.Sample(tip) < .1f && v > 3) End(tip);
        }
        void End(Vector3 p) { for (int i = 0; i < 6; i++) { var o = Props.Put("boulder" + Random.Range(0, 4), p + Random.insideUnitSphere * .5f, Random.rotation, Vector3.one * Random.Range(.12f, .35f), w.transform); Fling.Add(o, w, p + Vector3.down, 6); } var f = w.events.Fx("Kurz", p, new Color(.55f, .48f, .42f, .5f), 60, 2, 1.6f, 1, 0, Vector3.one); w.events.Puff(f, .3f, 3); w.game.player.shake = Mathf.Max(w.game.player.shake, Mathf.Clamp01(.7f - (w.game.player.transform.position - p).magnitude / 25)); Destroy(gameObject); enabled = false; }
    }
}
