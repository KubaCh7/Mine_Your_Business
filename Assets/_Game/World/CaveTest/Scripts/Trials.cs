// Przeszkody, ktore sa tylko na jednej mapie. Rusty: rozpedzony wozek. Fungal: uginajace sie kapelusze, wyskok, spiace purchawki, zywe wrota. Flooded: tratwa.
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    public partial class World
    {
        public readonly List<Ram> rams = new List<Ram>(); public readonly List<SinkCap> caps = new List<SinkCap>(); public readonly List<Puffball> puffs = new List<Puffball>(); public readonly List<Ferry> ferries = new List<Ferry>(); public readonly List<Vector3[]> springs = new List<Vector3[]>();

        // ---------- Rusty: wozek i zabite przejscie ----------
        /// Deski sa za grube na rece. Trzeba rozpedzic wozek [E] i wjechac nim w blokade.
        void RamWay(Tunnel t)
        {
            Vector3 g, sd, q; float l, r, h; var d = Along(t, t.mid); if (!Section(t.mid, d, out g, out sd, out l, out r, out h)) return; h = Mathf.Min(h, 3.4f); var o = new GameObject("Zabite przejscie"); o.transform.SetParent(transform, false); var m = o.AddComponent<Ram>(); m.w = this; m.t = t; m.wall = g; m.dir = d;
            for (int i = 0; i < 8; i++) { var bd = new Boards(); float y = Mathf.Lerp(.2f, h - .2f, (i + .5f) / 8), tl = Rf(-.4f, .4f); var c = g + d * Rf(-.12f, .12f); bd.Beam(c - sd * (l + .12f) + Vector3.up * (y - tl), c + sd * (l + .12f) + Vector3.up * (y + tl), Rf(.24f, .34f), P(.25f) ? "rust" : Wood[cave.Ri(0, 4)]); var b = bd.Flush("Deska", deco, 0); Center(b); m.boards.Add(b); }
            var po = new Boards(); for (int e = -1; e <= 1; e += 2) po.Beam(g + sd * (l - .1f) * e - Vector3.up * .2f + d * .24f, g + sd * (l - .1f) * e + Vector3.up * h + d * .24f, .26f, "plank2"); po.Flush("Slupy", deco, 0); Claim(g - d * .6f, g + d * .6f, l + 1, -1, h);
            var x = new GameObject("Blokada"); x.transform.SetParent(deco, false); x.transform.position = g + Vector3.up * 3; x.transform.rotation = Quaternion.LookRotation(d); x.AddComponent<BoxCollider>().size = new Vector3(l * 2 + 1.5f, 7, .5f); m.block = x; t.shut = true;
            // tor od wejscia az za blokade
            var path = new List<Vector3>(); int k0 = Mathf.Max(1, t.from - 2), k1 = Mathf.Min(t.pts.Count - 1, t.to + 1); for (int i = k0; i < k1; i++) for (int j = 0; j < 2; j++) if (cave.Ground(Vector3.Lerp(t.pts[i], t.pts[i + 1], j * .5f) + Vector3.up * 1.4f, out q)) path.Add(q); for (int k = 0; k < 3; k++) for (int i = 1; i < path.Count - 1; i++) path[i] = new Vector3(path[i].x, Mathf.Max(path[i].y, (path[i - 1].y + path[i + 1].y) * .5f), path[i].z);
            float left = 0; for (int i = 1; i < path.Count; i++) { left += (path[i] - path[i - 1]).magnitude; if (left < 1.9f && i < path.Count - 1) continue; var a = path[i] - (path[i] - path[i - 1]).normalized * left; Props.Put("rail", (a + path[i]) * .5f + Vector3.up * .02f, Quaternion.LookRotation(path[i] - path[i - 1]), new Vector3(1, 1, left / 2 + .02f), deco, false); left = 0; } foreach (var z in path) Take(z, 1);
            m.path = path; float len = 0; m.at = new float[path.Count]; for (int i = 1; i < path.Count; i++) m.at[i] = len += (path[i] - path[i - 1]).magnitude; m.stop = len; for (int i = 1; i < path.Count; i++) if (Vector3.Dot(path[i] - g, d) > 0) { m.stop = m.at[i - 1] - .9f; break; } m.start = Mathf.Min(1.6f, m.stop * .2f); m.s = m.start;
            m.cart = Props.Put("cart", path[0], Quaternion.identity, Vector3.one * 1.05f, transform); Props.Box(m.cart); m.use = Add(path[0], "hazard", null, () => m.open ? null : m.Behind ? m.v > .4f ? "[E] Push! Faster!" : "[E] Push the cart into the planks" : null, () => m.Push(), 2.5f); m.use.gap = .22f; Add(g, "hazard", null, () => m.open ? null : "Planks too thick. Ram them with the cart", () => { }, 2.2f).hidden = true; Shine(g - d * 1.8f + Vector3.up * 2.3f, "warm", .8f, null); Fire(g - d * 1.4f + sd * (l - .45f), .75f); rams.Add(m); m.Place();
        }

        // ---------- Fungal: kapelusze nad rozpadlina ----------
        void CapWay(Tunnel t)
        {
            Vector3 a = t.p0, b = t.p1, d = Flat(b - a), sd = Vector3.Cross(Vector3.up, d), g; float L = Flat2(a, b); int n = Mathf.Max(3, Mathf.RoundToInt(L / 4.7f)); string[] kind = { "mush3", "mush1", "mush3", "mush0" }; for (int i = 1; i <= n; i++)
            {
                float k = i / (n + 1f); string m = kind[i % 4]; var bo = Props.mesh[m].bounds; float R = 1.62f, s = R * 2 / Mathf.Max(bo.size.x, bo.size.z); var p = Vector3.Lerp(a, b, k) + sd * (i % 2 == 0 ? .5f : -.5f) + Vector3.down * .15f; if (!cave.March(p, Vector3.down, 40, out g)) g = p + Vector3.down * 17; var root = new GameObject("Kapelusz"); root.transform.SetParent(transform, false); root.transform.position = p;
                var o = Props.Put(m, new Vector3(-bo.center.x * s, -bo.max.y * s, -bo.center.z * s), Quaternion.identity, Vector3.one * s, root.transform); o.layer = 0; Props.Solid(o, false); var bd = new Boards(); bd.Beam(Vector3.down * (bo.size.y * s - .3f), Vector3.down * (p.y - g.y + 8), .34f, "stalk"); bd.Flush("Nozka", root.transform, 0); var c = root.AddComponent<SinkCap>(); c.w = this; c.R = R; caps.Add(c); if (i % 2 == 1) Shine(p + Vector3.up * 1.4f, "glow", .7f, null);
            }
            var mid = (a + b) * .5f; Shine(mid + Vector3.down * 9, "deep", .8f, null).haze = 7; pits.Add(new Vector4(mid.x, mid.y, mid.z, 10)); brinks.Add(a); brinks.Add(b); Add(a, "swing", null, () => "The caps sink. Keep jumping!", () => { }, 2).hidden = true;
        }
        /// Brzegi rozpadlin: po upadku ekipa stawia gracza wlasnie tutaj
        readonly List<Vector3> brinks = new List<Vector3>();

        // ---------- Fungal: wyskok z napecznialego grzyba ----------
        void SpringWay(Tunnel t)
        {
            var d = Flat(t.p1 - t.p0); float H = t.p1.y - t.p0.y; Vector3 g; var p = t.p0 - d * 1.5f; if (cave.Ground(p + Vector3.up * 1.5f, out g)) p = g; Bouncer(p, Mathf.Sqrt(36 * (H + 1.7f))); springs.Add(new[] { p, t.p1 }); Shine(t.p1 + Vector3.up * 1.6f, "glow", 1.1f, null); var sd = Vector3.Cross(Vector3.up, d); for (int e = -1; e <= 1; e += 2) if (cave.Ground(t.p1 + d * .5f + sd * e * 1.3f + Vector3.up * 1.4f, out g)) Drop("mclus", g, Rf(0, 360), .8f, -9);
        }

        // ---------- Fungal: spiace purchawki ----------
        void PuffWay(Tunnel t)
        {
            Vector3 g, sd; float l, r, h; int e = 1; for (int k = t.from + 2; k < t.to - 1; k++)
            {
                var d = Along(t, t.pts[k]); if (!Section(t.pts[k], d, out g, out sd, out l, out r, out h)) continue; e = -e; Vector3 q; if (!cave.Ground(g + sd * e * Mathf.Max(.9f, l - .95f) + Vector3.up * 1.2f, out q) || !Free(q, .6f, -99)) continue; var o = Put("sporev", q + Vector3.down * .05f, Rf(0, 360), Rf(.75f, 1.15f)); var p = o.AddComponent<Puffball>(); p.w = this; puffs.Add(p); Take(q, 1); if (e > 0) Shine(q + Vector3.up * 1.1f, "green", .35f, null);
            }
            for (int i = 0; i < 2; i++) { var a = t.pts[i == 0 ? t.from : t.to]; Add(a, "hazard", null, () => "Shh. They are asleep. Walk, do not run", () => { }, 3).hidden = true; }
        }

        // ---------- Fungal: zywe wrota ----------
        /// Zwieracz z platkow. Otworzy sie, gdy dostanie trzy swiecace bulwy z okolicznych komor.
        void DoorWay(Tunnel t)
        {
            Vector3 g, sd, at; float l, r, h; var d = Along(t, t.mid); if (!Section(t.mid, d, out g, out sd, out l, out r, out h)) return; h = Mathf.Min(h, 5.4f); var o = new GameObject("Zywe wrota"); o.transform.SetParent(transform, false); var m = o.AddComponent<Maw>(); m.w = this; float rx = l + .25f, ry = h * .5f + .2f; var c = g + Vector3.up * (h * .5f); const int N = 9; string[] col = { "cap_v", "cap_r", "cap2" };
            for (int i = 0; i < N; i++)
            {
                float a = (i + .5f) * 6.283f / N, w = 3.3f / N; System.Func<float, float, Vector3> rim = (x, k) => sd * Mathf.Cos(x) * rx * k + Vector3.up * Mathf.Sin(x) * ry * k; var root = rim(a, 1); var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>(); var ix = new List<int>(); const int K = 4; System.Func<int, int, Vector3> P3 = (j, e) => { float f = j / (float)K; return rim(a + w * e * (1 - f * .55f), 1 - f * .97f) - d * (Mathf.Sin(f * 2.6f) * .55f + (e == 0 ? .16f : 0)) - root; };
                for (int side = 0; side < 2; side++) for (int j = 0; j < K; j++) for (int e = -1; e < 1; e++) { Vector3 A = P3(j, e), B = P3(j, e + 1), C = P3(j + 1, e + 1), D = P3(j + 1, e); var no = Vector3.Cross(B - A, C - A).normalized; bool flip = Vector3.Dot(no, d) > 0 != (side == 1); if (flip) no = -no; int b = v.Count; foreach (var q in new[] { A, B, C, D }) { v.Add(q); n.Add(no); u.Add(Props.Uv(side == 1 ? "gill" : j == K - 1 ? "cream" : col[i % 3], .95f)); } ix.AddRange(flip ? new[] { b, b + 2, b + 1, b, b + 3, b + 2 } : new[] { b, b + 1, b + 2, b, b + 2, b + 3 }); }
                var p = new GameObject("Platek"); p.transform.SetParent(o.transform, false); p.transform.position = c + root; p.AddComponent<MeshFilter>().sharedMesh = Props.Build("platek", v, n, u, ix.ToArray()); p.AddComponent<MeshRenderer>().sharedMaterial = Props.mat; m.petals.Add(p.transform); m.axis.Add(Vector3.Cross(root.normalized, d));
            }
            for (int i = 0; i < 12; i++) { float a = i * .5236f; Vector3 q; var f = sd * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a); if (f.y < -.6f || !cave.March(c, f, 8, out q)) continue; Put("caps" + cave.Ri(0, 3), q - f * .05f + d * Rf(-.5f, .3f), Quaternion.FromToRotation(Vector3.up, -f), Vector3.one * Rf(.7f, 1.2f)); }
            Claim(g - d * .9f, g + d * .9f, l + 1, -1, h); var bl = new GameObject("Blokada"); bl.transform.SetParent(o.transform, false); bl.transform.position = g + Vector3.up * 3; bl.transform.rotation = Quaternion.LookRotation(d); bl.AddComponent<BoxCollider>().size = new Vector3(l * 2 + 1.5f, 7, .5f); m.block = bl; t.shut = true; m.t = t; m.lamp = Shine(c - d * 1.4f, "red", .5f, null);
            var dist = cave.Dist(cave.station, t); var near = cave.rooms.FindAll(z => !z.open && !z.pocket && z != cave.station && z != t.b && z != cave.exit && dist[z.id] < 90); near.Sort((p, q) => Flat2(p.pos, t.a.pos).CompareTo(Flat2(q.pos, t.a.pos))); int need = Mathf.Min(3, near.Count); m.need = need;
            for (int i = 0; i < need; i++) { var room = near[i]; at = room.pos; for (int k = 0; k < 24; k++) if (cave.Spot(room, .35f, .85f, out at) && Free(at, .8f, .2f) && cave.Sample(at + Vector3.up * 1.2f) > .4f) break; var b = Put("mclus", at + Vector3.down * .05f, Rf(0, 360), .75f); var top = Put("bulb", at + Vector3.up * 1.05f, Rf(0, 360), 1.5f); Take(at, .9f); var s = Shine(at + Vector3.up * 1.3f, "warm", 1.3f, null); Use u = null; u = Add(at, "valve", room, () => "[E] Pick the glowing bulb", () => { u.gone = true; m.held++; game.Note("Glowing bulb " + (m.held + m.fed) + "/" + need + ". The living door is hungry", 3.5f); s.alive = false; if (s.l) Destroy(s.l.gameObject); Destroy(top); }); m.bulbs.Add(u); }
            Use y = null; y = Add(g - d * .8f, "hazard", null, () => m.held > 0 ? "[E] Feed the door " + (m.fed + 1) + "/" + need : "A living door. It wants " + (need - m.fed) + " glowing bulbs [M]", () => { m.Feed(); if (m.fed >= need) { y.gone = true; events.Say("THE DOOR OPENS", "", 3); game.MapChanged(); } }, 2.8f); y.gap = .7f; maws.Add(m);
        }
        public readonly List<Maw> maws = new List<Maw>();

        // ---------- Flooded: tratwa na linie ----------
        /// W wodzie lezy zerwany kabel, wiec nie da sie przeplynac. Tratwe ciagnie sie po linie [E].
        void RaftWay(Tunnel t)
        {
            Vector3 a = t.p0, b = t.p1, d = Flat(b - a), sd = Vector3.Cross(Vector3.up, d), g, c; float L = Flat2(a, b); var o = new GameObject("Prom"); o.transform.SetParent(transform, false); var f = o.AddComponent<Ferry>(); f.w = this; f.a = a; f.b = b; f.d = d; f.sd = sd; f.half = t.width * .5f + 4; f.L = L; var ra = Props.Put("raft", Vector3.zero, Quaternion.LookRotation(d) * Quaternion.Euler(0, 90, 0), Vector3.one, transform); ra.layer = 0; Props.Solid(ra, false); f.raft = ra.transform;
            for (int e = 0; e < 2; e++) { var q = (e == 0 ? a - d * .6f : b + d * .6f) + sd * 1.25f; if (cave.Ground(q + Vector3.up * 1.3f, out g)) Put("post", g + Vector3.down * .05f, Rf(0, 360), 1.35f, 2); } wires.Sag(a - d * .6f + sd * 1.25f + Vector3.up * 1.35f, b + d * .6f + sd * 1.25f + Vector3.up * 1.35f, .3f, .03f, "rope");
            // zerwany kabel w polowie drogi
            var m = (a + b) * .5f - sd * 1.6f; if (cave.Ceiling(m + Vector3.up, out c)) { var low = new Vector3(m.x, water - .5f, m.z); wires.Sag(c, low, 1.1f, .035f, "black"); f.spark = new Vector3(m.x, water, m.z); Shine(f.spark + Vector3.up * .8f, "cold", .8f, null).f = Flick.Broken; } f.Reset(); f.use = Add(a, "swing", null, () => f.Hint, () => f.Pull(), 2.6f); f.use.gap = .3f; ferries.Add(f); for (int e = -1; e <= 1; e += 2) if (cave.Ground((e < 0 ? a : b) + d * e * 1.4f - sd * 1.2f + Vector3.up * 1.3f, out g)) Drop("lantern", g, 0, 1.3f, -9); brinks.Add(a); brinks.Add(b);
        }
    }

    /// Wozek do rozbicia blokady. Kazde pchniecie dodaje predkosci; za wolny odbija sie, ale deski i tak pekaja.
    public class Ram : MonoBehaviour
    {
        public World w; public Tunnel t; public List<GameObject> boards = new List<GameObject>(); public GameObject block, cart; public Vector3 wall, dir; public List<Vector3> path; public float[] at; public float s, start, stop, v; public Use use; public bool open; float hurt, spin; const float Break = 4.4f;
        public bool Behind { get { var p = w.game.player.transform.position - cart.transform.position; return Vector3.Dot(p, Heading) < .3f; } }
        Vector3 Heading { get { int i = Seg(s); return (path[i + 1] - path[i]).normalized; } }
        int Seg(float x) { int i = 0; while (i < path.Count - 2 && at[i + 1] < x) i++; return i; }
        public void Push() { v = Mathf.Min(7, Mathf.Max(v, 0) + 1.35f); }
        public void Place() { int i = Seg(s); float k = Mathf.Clamp01((s - at[i]) / Mathf.Max(.01f, at[i + 1] - at[i])); var p = Vector3.Lerp(path[i], path[i + 1], k); cart.transform.position = p + Vector3.up * .2f; cart.transform.rotation = Quaternion.LookRotation(path[i + 1] - path[i]) * Quaternion.Euler(0, 90, Mathf.Sin(spin * 2.2f) * Mathf.Min(1.5f, Mathf.Abs(v) * .3f)); use.p = p; }
        void Update()
        {
            if (Mathf.Abs(v) < .01f && !(s > start + .1f && !open)) return; float dt = Mathf.Min(Time.deltaTime, .05f), was = v; var pl = w.game.player; v = Mathf.MoveTowards(v, 0, dt * .75f);
            if (Mathf.Abs(v) < .05f && !open && s > start + .1f && (pl.transform.position - cart.transform.position).sqrMagnitude > 36) v = -1.1f; // zostawiony wozek stacza sie na poczatek
            var h = Heading; var q = pl.transform.position - cart.transform.position; float ahead = Vector3.Dot(q, h); if (q.sqrMagnitude < 2.4f && ahead * v > .8f && Mathf.Abs(q.y) < 1.5f) { if (Mathf.Abs(v) > 3) w.game.Hit(h * (Mathf.Sign(v) * 5) + Vector3.up * 2, 12, true, "Run over by your own cart."); v = 0; }
            s += v * dt; spin += v * dt; if (s < start) { s = start; v = 0; }
            if (!open && s >= stop && v > 0) { s = stop; hurt += v / Break; w.Rumble(wall, .35f + v * .1f, 22); var c = wall + Vector3.up; if (hurt >= 1 || v >= Break) Open(); else { v = -v * .32f; int k = Mathf.Min(boards.Count - 3, 1 + (int)(v * -1.5f)); for (int i = 0; i < k; i++) { var b = boards[boards.Count - 1]; boards.RemoveAt(boards.Count - 1); w.Smash(b, c - dir, 3, 2); } foreach (var b in boards) if (b) b.transform.rotation = Quaternion.AngleAxis(Random.Range(-3f, 3f), dir) * b.transform.rotation; w.game.Note("They cracked. Hit them harder!", 2.5f); } }
            if (open && s > at[path.Count - 1] - .7f) { s = at[path.Count - 1] - .7f; v = 0; } Place();
        }
        void Open() { open = true; var c = cart.transform.position + Vector3.up * .7f; for (int i = 0; i < boards.Count; i++) { var b = boards[i]; if (i % 3 == 2) w.Crack(b, Random.Range(.12f, .45f), c, 5, 2); else w.Smash(b, c, 8.5f, 3); } boards.Clear(); Destroy(block); t.shut = false; use.gone = true; w.Rumble(wall, 1, 26); v *= .55f; w.events.Boom2(wall + Vector3.up * 1.2f); w.game.MapChanged(); }
    }
    /// Kapelusz ugina sie pod graczem i powoli wraca
    public class SinkCap : MonoBehaviour
    {
        public World w; public float R; Vector3 home; float d, v, on; bool stood; void Start() { home = transform.position; }
        void Update()
        {
            var p = w.game.player.transform.position; float x = p.x - home.x, z = p.z - home.z; if (x * x + z * z > 900) return; float dt = Mathf.Min(Time.deltaTime, .05f); bool now = x * x + z * z < R * R * 1.1f && Mathf.Abs(p.y - transform.position.y) < .9f && w.game.player.Grounded; if (now && !stood) v = 1.1f; stood = now; on = now ? on + dt : 0;
            if (now) { v = Mathf.MoveTowards(v, on > .55f ? 1.9f : .55f, dt * 4); d += v * dt; } else { v = 0; d = Mathf.MoveTowards(d, 0, dt * 1.7f); } d = Mathf.Min(d, 9); transform.position = home + Vector3.down * d; transform.rotation = Quaternion.Euler(now ? z * 5 : Mathf.Sin(Time.time * .8f + home.x) * 1.2f, 0, now ? -x * 5 : Mathf.Cos(Time.time * .7f + home.z) * 1.2f);
        }
    }
    /// Purchawka: spi, dopoki ktos nie biegnie obok. Potem peka i zostawia trujaca chmure.
    public class Puffball : MonoBehaviour
    {
        public World w; public int state; float t, size, near; Vector3 at; public const float Hear = 4.2f;
        void Start() { size = transform.localScale.x; at = transform.position; t = Random.value * 9; }
        void Update()
        {
            var pl = w.game.player; var q = pl.transform.position - at; float d = q.magnitude; if (d > 40) return; float dt = Time.deltaTime; t += dt; if (state == 0) { var v = pl.Want; v.y = 0; bool loud = v.magnitude > 5; transform.localScale = new Vector3(1, 1 + .07f * Mathf.Sin(t * 1.4f), 1) * size; if (loud && d < Hear || d < .75f) { state = 1; t = 0; } }
            else if (state == 1) { float k = Mathf.Min(1, t / .45f); transform.localScale = Vector3.one * size * (1 + .55f * k * k) + Random.insideUnitSphere * .05f; if (k >= 1) { state = 2; t = 0; w.Rumble(at, .45f, 12); w.events.Puff(w.events.Fx("Zarodniki", at + Vector3.up * .8f, new Color(.55f, .75f, .35f, .4f), 90, 3.6f, 2.6f, 1.6f, -.01f, Vector3.one), .3f, 6); w.events.Puff(w.events.Fx("Pylki", at + Vector3.up, new Color(.85f, 1, .5f, 1), 500, 1.4f, .06f, 5, .2f, Vector3.one * .4f, true, 1), .12f, 3); foreach (var o in w.puffs) if (o.state == 0 && (o.at - at).sqrMagnitude < 12) { o.state = 1; o.t = -.25f; } } }
            else { transform.localScale = Vector3.Lerp(new Vector3(1.15f, .3f, 1.15f), Vector3.one, Mathf.Clamp01((t - 16) / 8)) * size; if (t < 4.5f && d < 2.9f) { pl.Hurt(dt * 13, Vector3.zero); w.game.haze = Mathf.MoveTowards(w.game.haze, 1, dt * 1.4f); } if (t > 24) { state = 0; t = 0; } }
        }
    }
    /// Zywe wrota: oddychaja, polykaja bulwy, na koniec rozwijaja platki
    public class Maw : MonoBehaviour
    {
        public World w; public Tunnel t; public readonly List<Transform> petals = new List<Transform>(); public readonly List<Vector3> axis = new List<Vector3>(); public readonly List<Use> bulbs = new List<Use>(); public GameObject block; public Lamp lamp; public int held, fed, need; float gulp, open; bool go;
        public void Feed() { if (held <= 0) return; held--; fed++; gulp = 1; w.Rumble(transform.position, .2f, 999); if (fed < need) return; go = true; Destroy(block); t.shut = false; if (lamp != null && lamp.l) lamp.l.color = new Color(.4f, 1, .7f); }
        void Update()
        {
            if (go && open >= 1 || (petals[0].position - w.game.player.transform.position).sqrMagnitude > 1600) return; gulp = Mathf.MoveTowards(gulp, 0, Time.deltaTime * 1.2f); if (go) open = Mathf.MoveTowards(open, 1, Time.deltaTime * .55f); float o = open * open * (3 - 2 * open); for (int i = 0; i < petals.Count; i++) { float a = Mathf.Sin(Time.time * 1.1f + i * .35f) * 2.2f + Mathf.Sin(gulp * 12 + i) * gulp * 11 + o * 96; petals[i].rotation = Quaternion.AngleAxis(a, axis[i]); petals[i].localScale = Vector3.one * Mathf.Lerp(1, .5f, o); }
        }
    }
    /// Tratwa ciagnieta po linie. Wiezie gracza, a woda pod nia kopie pradem.
    public class Ferry : MonoBehaviour
    {
        public World w; public Vector3 a, b, d, sd, spark; public float half, L; public Transform raft; public Use use; public float k, v; float next; ParticleSystem ps; Vector3 last;
        float Lo { get { return 1.5f; } } float Hi { get { return L - 1.5f; } } public void Reset() { k = Lo; Set(); last = raft.position; }
        void Set() { var p = a + d * k; p.y = w.water + .02f + Mathf.Sin(Time.time * 1.2f) * .03f; raft.position = p; }
        public bool Aboard { get { var q = w.game.player.transform.position - raft.position; return Mathf.Abs(Vector3.Dot(q, d)) < 1.5f && Mathf.Abs(Vector3.Dot(q, sd)) < 1.25f && q.y > -.4f && q.y < 1.4f; } }
        bool Deep { get { return w.water > Mathf.Max(a.y, b.y) + .7f; } }
        public string Hint { get { if (Deep) return null; return Aboard ? "[E] Pull the rope" : "[E] Pull the raft over"; } }
        public void Pull() { var p = w.game.player.transform.position; float to = Aboard ? w.game.player.Want.sqrMagnitude > .1f && Vector3.Dot(w.game.player.Want, d) < -.5f || k > Hi - .3f && Vector3.Dot(w.game.player.transform.forward, d) < 0 ? Lo : Hi : Vector3.Dot(p - a, d) < L * .5f ? Lo : Hi; v = Mathf.Clamp(v + Mathf.Sign(to - k) * 1.5f, -3.2f, 3.2f); }
        void Update()
        {
            var pl = w.game.player; var p = pl.transform.position; var m = (a + b) * .5f; if ((p - m).sqrMagnitude > 3600) return; float dt = Mathf.Min(Time.deltaTime, .05f); bool on = Aboard; v = Mathf.MoveTowards(v, 0, dt * .8f); k += v * dt; if (k < Lo) { k = Lo; v = 0; } if (k > Hi) { k = Hi; v = 0; } Set(); var mv = raft.position - last; last = raft.position; if (on && pl.cc.enabled && !pl.locked) pl.cc.Move(new Vector3(mv.x, 0, mv.z));
            use.p = on ? p : Vector3.Dot(p - a, d) < L * .5f ? a : b; if (Deep || !w.events) { if (ps) { var e = ps.emission; e.rateOverTime = 0; } return; }
            if (spark != Vector3.zero) { if (!ps) ps = w.events.Fx("Iskry z kabla", spark + Vector3.up * .15f, new Color(.6f, .85f, 1, 1), 0, .5f, .05f, 2.6f, .8f, Vector3.one * .2f, true, 1); if (Time.time > next) { next = Time.time + Random.Range(.12f, 1.1f); ps.Emit(Random.Range(10, 40)); } }
            var q = p - m; if (!on && !pl.fly && p.y < w.water - .5f && Mathf.Abs(Vector3.Dot(q, d)) < L * .5f - .8f && Mathf.Abs(Vector3.Dot(q, sd)) < half) { pl.Hurt(dt * 34, Vector3.zero); w.game.Note("The water is live! Get out!", 1); }
        }
    }
}
