// Trzecia czesc generatora: zamienia gladkie pole skaly na duze, plaskie, ostro ciete scianki (styl low-poly).
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Kroj skaly: jak duze sa plaszczyzny, w ktora strone sa wyciagniete i jak mocno odstaja od siebie
    public enum RockCut { Blocks, Plates, Shards, Layers, Splinters }

    public partial class Cave
    {
        /// Jedna plaska scianka: punkt na skale, kierunek i losowy odcien
        class Face { public Vector3 c, n, u; public bool ok, dyed; public float shade, warm; public Color col; public List<Vector3> pts; /* corners of its triangles, for CaveCrust */ }
        struct Cut { public float size, tilt, step, lump, bulge, loose; public Vector3 scale; public Quaternion q, iq; }
        /// Do ktorych scianek nalezy wierzcholek siatki; b = odleglosc od krawedzi w metrach, e = jak ostra krawedz (plus wypukla, minus wklesla)
        struct Corner { public Face f0, f1, f2; public bool on0, on1, on2; public float b, e; }
        /// A triangle of the wall between two facets, for CaveCrust
        struct Fold { public Vector3 a, b, d, n; public int q; public Color32 look; }
        readonly List<Fold> folds = new List<Fold>();
        readonly Dictionary<long, Face> faces = new Dictionary<long, Face>(); Cut[] cuts; readonly List<Corner> VC = new List<Corner>(); readonly List<Vector3> V0 = new List<Vector3>(), N0 = new List<Vector3>(); int wayA, wayB;

        void Cuts()
        {
            float dip = Rf(6, 20), turn = Rf(0, 360); cuts = new Cut[5]; var flat = Quaternion.Euler(0, turn, 0); var lean = Quaternion.Euler(dip, turn, Rf(-6, 6));
            // wielkosc scianki, przechyl, uskok, wielkosc bryly, jak mocno bryly wystaja, proporcje, obrot, nieregularnosc
            if (Rusty)
            {
                // wykute kilofem: plyty ustawione mniej wiecej rowno z chodnikami, ale kazda troche krzywo. 3 i 4 to dzika skala w przepasci
                var grid = Quaternion.Euler(0, -landmark.yaw * Mathf.Rad2Deg, 0); cuts[0] = Make(3.0f, .11f, .20f, 4, 0, new Vector3(1.1f, .9f, 1.1f), grid, .34f); cuts[1] = Make(2.6f, .10f, .22f, 4, 0, new Vector3(1.5f, .7f, 1.5f), grid, .30f); cuts[2] = Make(2.4f, .13f, .22f, 4, 0, new Vector3(.8f, 1.6f, .8f), grid, .34f);
                cuts[3] = Make(3.0f, .20f, .24f, 3.8f, 1.5f, new Vector3(1.1f, 1, 1.1f), flat); cuts[4] = Make(2.4f, .22f, .26f, 2.8f, 1.5f, new Vector3(.85f, 2.2f, .85f), flat);
            }
            else if (Fungal)
            {
                // zywa nora: drobne, lagodne scianki na okraglych, wypuklych bryzach
                cuts[0] = Make(1.55f, .07f, .03f, 3.4f, 1.1f, Vector3.one, flat); cuts[1] = Make(1.8f, .09f, .04f, 5.0f, 1.5f, Vector3.one, flat); cuts[2] = Make(1.4f, .06f, .03f, 2.6f, 1.2f, Vector3.one, lean);
                cuts[3] = Make(1.7f, .08f, .04f, 3.0f, 1.0f, new Vector3(1, 1.7f, 1), flat); cuts[4] = Make(1.6f, .10f, .05f, 4.2f, 1.3f, new Vector3(1.4f, .9f, 1.4f), lean);
            }
            else
            {
                // wyplukana przez wode: poziome warstwy i polki. 4 to gladki beton pompowni
                cuts[0] = Make(3.0f, .06f, .16f, 4, 1, new Vector3(1.6f, .42f, 1.6f), flat); cuts[1] = Make(3.6f, .05f, .20f, 4, 1, new Vector3(1.5f, .5f, 1.5f), flat); cuts[2] = Make(2.6f, .08f, .18f, 4, 1.2f, new Vector3(1.9f, .5f, 1.9f), flat); cuts[3] = Make(4.0f, .07f, .14f, 4, .8f, new Vector3(1.3f, .4f, 1.3f), flat);
                cuts[4] = Make(5.0f, .012f, .03f, 4, 0, new Vector3(1, .7f, 1), flat, .06f);
            }
        }
        static Cut Make(float size, float tilt, float step, float lump, float bulge, Vector3 scale, Quaternion q, float loose = .47f) { return new Cut { loose = loose, size = size, tilt = tilt, step = step, lump = lump, bulge = bulge, scale = scale, q = q, iq = Quaternion.Inverse(q) }; }
        static Vector3 Local(Cut a, Vector3 p) { p = a.iq * p; return new Vector3(p.x / (a.scale.x * a.size), p.y / (a.scale.y * a.size), p.z / (a.scale.z * a.size)); }
        /// Kroj skaly w danym miejscu: kazda komora ma swoj, w tunelach na zmiane dwa
        int CutAt(Vector3 p) { Room r; return CutAt(p, out r); }
        int CutAt(Vector3 p, out Room room)
        {
            float best = 1.7f; room = null; foreach (var s in secrets) if (D2(p, s.room.pos) < s.room.R * 1.3f && Mathf.Abs(p.y - s.room.pos.y) < 7) { room = s.room; return (int)room.cut; }
            foreach (var s in shafts) if (D2(p, s.room.pos) < s.room.R * 1.3f && p.y < s.host.pos.y - 3.5f) { room = s.room; return (int)room.cut; }
            foreach (var r in rooms) { if (p.y > r.pos.y + (r.open ? 5 : r.h + 3) || p.y < r.pos.y - (r.open ? 60 : 11)) continue; float q = r.Q(p.x, p.z); q *= q; if (q < best) { best = q; room = r; } }
            if (room != null) return (int)room.cut; foreach (var z in zones) if (z.Q(p.x, p.z) < 1.5f) return zoneCut[z.id]; return Noise(p.x * .021f, 5, p.z * .021f) > 0 ? wayA : wayB;
        }
        Face Facet(int cut, int i, int j, int k)
        {
            long key = ((long)(i + 2048) << 36) | ((long)(j + 2048) << 24) | ((long)(k + 2048) << 12) | (uint)cut; Face a; if (faces.TryGetValue(key, out a)) return a; a = new Face(); faces[key] = a; var t = cuts[cut];
            int h = i * 5 + cut * 977, g = j * 5, l = k * 5; var u = new Vector3(i + .5f + Hash(h, g, l) * t.loose, j + .5f + Hash(h + 1, g, l) * t.loose, k + .5f + Hash(h, g + 1, l) * t.loose); var c = t.q * new Vector3(u.x * t.scale.x * t.size, u.y * t.scale.y * t.size, u.z * t.scale.z * t.size);
            if (Mathf.Abs(Sample(c)) > t.size * 1.15f) return a; float v = 0; for (int n = 0; n < 9; n++) { v = Sample(c); if (Mathf.Abs(v) < .02f) break; c -= Normal(c) * Mathf.Clamp(v, -.7f, .7f); } if (Mathf.Abs(v) > .22f) return a;
            var no = Normal(c, 1.15f); float walk = Smooth(.55f, .82f, no.y); var r = new Vector3(Hash(h + 2, g, l), Hash(h, g + 2, l), Hash(h, g, l + 2)); r -= no * Vector3.Dot(r, no); a.c = c + no * (Hash(h + 3, g, l) * t.step * (1 - walk)); a.n = (no + r * (t.tilt * (1 - .88f * walk))).normalized;
            a.u = Local(t, a.c); a.ok = true; a.shade = Hash(h, g + 3, l); a.warm = Hash(h, g, l + 3); return a;
        }
        const float Fit = 7, Turn = 1.1f;
        /// Podloga pilnuje swojej plaszczyzny mocniej niz sciany, zeby w waskich chodnikach nie robily sie doly od narozy
        static float Level1(Vector3 no) { return 1 + 4 * Smooth(.55f, .85f, no.y); }
        /// Trzy najlepiej pasujace scianki. Liczy sie bliskosc, odleglosc od plaszczyzny i zgodny kierunek.
        void Nearest(int cut, Vector3 p, Vector3 no, out Corner o, out float m0, out float m1, out float m2)
        {
            var t = cuts[cut]; var u = Local(t, p); int i = Mathf.FloorToInt(u.x), j = Mathf.FloorToInt(u.y), k = Mathf.FloorToInt(u.z); o = new Corner(); m0 = m1 = m2 = 1e9f; float w = Fit / (t.size * t.size), up = Level1(no), turn = Turn * up; w *= up;
            for (int z = k - 1; z <= k + 1; z++) for (int y = j - 1; y <= j + 1; y++) for (int x = i - 1; x <= i + 1; x++)
                    {
                        var a = Facet(cut, x, y, z); if (!a.ok) continue; float dot = Vector3.Dot(a.n, no); if (dot < .1f) continue; float d = Vector3.Dot(p - a.c, a.n), m = (u - a.u).sqrMagnitude + w * d * d + turn * (1 - dot);
                        if (m < m0) { m2 = m1; o.f2 = o.f1; m1 = m0; o.f1 = o.f0; m0 = m; o.f0 = a; } else if (m < m1) { m2 = m1; o.f2 = o.f1; m1 = m; o.f1 = a; } else if (m < m2) { m2 = m; o.f2 = a; }
                    }
        }
        /// Odleglosc po powierzchni od granicy dwoch scianek
        float Border(Cut t, Vector3 p, Vector3 no, Face a, Face b, float dm)
        {
            var e = a.u - b.u; e = t.q * new Vector3(e.x / (t.scale.x * t.size), e.y / (t.scale.y * t.size), e.z / (t.scale.z * t.size)); float w = Fit / (t.size * t.size) * Level1(no); var g = 2 * e + b.n * (2 * w * Vector3.Dot(p - b.c, b.n)) - a.n * (2 * w * Vector3.Dot(p - a.c, a.n)); g -= no * Vector3.Dot(g, no); return dm / Mathf.Max(.05f, g.magnitude);
        }
        /// Dociaga wierzcholek do plaszczyzny, a przy granicy do przeciecia dwoch lub trzech plaszczyzn
        Corner Snap(ref Vector3 w, Vector3 no)
        {
            Corner o; float m0, m1, m2, bed; if (no.y > .6f && OnBed(w, out bed)) { w.y = bed; return new Corner { b = .3f }; } int cut = CutAt(w); Nearest(cut, w, no, out o, out m0, out m1, out m2); if (o.f0 == null) { o.b = .3f; return o; } var t = cuts[cut]; var a = o.f0; var p = w - a.n * Vector3.Dot(w - a.c, a.n); o.b = 1; const float near = S * .56f, max = S * .62f;
            if (o.f1 != null)
            {
                var b = o.f1; float k = Vector3.Dot(a.n, b.n), det = 1 - k * k, b1 = Border(t, w, no, a, b, m1 - m0); o.b = Mathf.Clamp(b1, 0, 1); o.e = Mathf.Clamp((1 - k) * 4, 0, 1) * (Vector3.Dot(b.c - a.c, a.n) + Vector3.Dot(a.c - b.c, b.n) < 0 ? 1 : -1);
                if (b1 < near && det > .012f)
                {
                    float e0 = Vector3.Dot(a.c - w, a.n), e1 = Vector3.Dot(b.c - w, b.n); var q = w + a.n * ((e0 - k * e1) / det) + b.n * ((e1 - k * e0) / det); bool done = false;
                    if (o.f2 != null && Border(t, w, no, a, o.f2, m2 - m0) < near) { var c = o.f2; var x = Vector3.Cross(b.n, c.n); float D = Vector3.Dot(a.n, x); if (Mathf.Abs(D) > .05f) { var z = (x * Vector3.Dot(a.c, a.n) + Vector3.Cross(c.n, a.n) * Vector3.Dot(b.c, b.n) + Vector3.Cross(a.n, b.n) * Vector3.Dot(c.c, c.n)) / D; if ((z - p).magnitude < max) { p = z; done = true; } } }
                    if (!done) { var d = q - p; float l = d.magnitude; p = l > max ? p + d * (max / l) : q; }
                }
            }
            var mv = p - w; if (mv.sqrMagnitude > .81f) p = w + mv.normalized * .9f; w = p; o.on0 = On(o.f0, p); o.on1 = On(o.f1, p); o.on2 = On(o.f2, p); return o;
        }
        static bool On(Face a, Vector3 p) { if (a == null) return false; float d = Vector3.Dot(p - a.c, a.n); return d < .03f && d > -.03f; }
        static bool Has(Corner c, Face f) { return f != null && (c.on0 && c.f0 == f || c.on1 && c.f1 == f || c.on2 && c.f2 == f); }
        /// Wspolna scianka trzech wierzcholkow (null = trojkat na zalamaniu)
        Face Common(int a, int b, int d) { var x = VC[a]; var y = VC[b]; var z = VC[d]; if (x.on0 && Has(y, x.f0) && Has(z, x.f0)) return x.f0; if (x.on1 && Has(y, x.f1) && Has(z, x.f1)) return x.f1; if (x.on2 && Has(y, x.f2) && Has(z, x.f2)) return x.f2; return null; }

        /// Po wybuchu scianki w poblizu dziury licza sie od nowa
        void Forget(Vector3 a, Vector3 b) { var l = new List<long>(); foreach (var k in faces) { var c = k.Value.ok ? k.Value.c : a; if (!k.Value.ok || c.x > a.x && c.y > a.y && c.z > a.z && c.x < b.x && c.y < b.y && c.z < b.z) l.Add(k.Key); } foreach (long k in l) faces.Remove(k); }

        /// Ten sam promien, ale trafia dokladnie w plaska scianke, a nie w gladka skale pod nia
        bool Flatten(ref Vector3 hit, Vector3 dir)
        {
            if (cuts == null) return true; Corner o; float m0, m1, m2, bed; if (dir.y < -.9f && OnBed(hit, out bed)) { hit.y = bed; return true; } Nearest(CutAt(hit), hit, Normal(hit), out o, out m0, out m1, out m2); if (o.f0 == null) return true; float k = Vector3.Dot(dir, o.f0.n); if (Mathf.Abs(k) < .25f) return true;
            hit += dir * Mathf.Clamp(Vector3.Dot(o.f0.c - hit, o.f0.n) / k, -.8f, .8f); return true;
        }

        // ---------- skladanie siatki ----------
        /// Przekatna tak, zeby oba trojkaty lezaly na plaskich sciankach
        bool Diag(int[] p)
        {
            int g0 = (Common(p[0], p[1], p[2]) != null ? 1 : 0) + (Common(p[0], p[2], p[3]) != null ? 1 : 0), g1 = (Common(p[0], p[1], p[3]) != null ? 1 : 0) + (Common(p[1], p[2], p[3]) != null ? 1 : 0);
            return g0 != g1 ? g0 > g1 : (V[p[0]] - V[p[2]]).sqrMagnitude < (V[p[1]] - V[p[3]]).sqrMagnitude;
        }
        /// Tam, gdzie dociaganie do plaszczyzn zawinelo trojkat na druga strone, wierzcholki wracaja w strone gladkiej skaly
        void Relax(int first, int x0, int x1, int y0, int y1, int z0, int z1)
        {
            int sx = 1, sy = nx, sz = nx * ny; var p = new int[4]; var bad = new HashSet<int>();
            for (int pass = 0; pass < 5; pass++)
            {
                bad.Clear();
                for (int z = Mathf.Max(1, z0); z <= z1; z++) for (int y = Mathf.Max(1, y0); y <= y1; y++) for (int x = Mathf.Max(1, x0); x <= x1; x++)
                        {
                            int i = x + nx * (y + ny * z); if (vid[i] == 0) continue; bool a = f[i] > 0;
                            for (int ax = 0; ax < 3; ax++)
                            {
                                int st = ax == 0 ? sx : ax == 1 ? sy : sz, u = ax == 0 ? sy : sx, v = ax == 2 ? sy : sz; if (a == f[i + st] > 0) continue; p[0] = vid[i - u - v] - 1; p[1] = vid[i - v] - 1; p[2] = vid[i] - 1; p[3] = vid[i - u] - 1; if (p[0] < 0 || p[1] < 0 || p[3] < 0) continue;
                                float s = a != (ax == 1) ? -1 : 1; if (Diag(p)) { Flip(p[0], p[1], p[2], s, bad); Flip(p[0], p[2], p[3], s, bad); } else { Flip(p[0], p[1], p[3], s, bad); Flip(p[1], p[2], p[3], s, bad); }
                            }
                        }
                if (bad.Count == 0) return; foreach (int i in bad) { if (i < first) continue; V[i] = pass > 2 ? V0[i] : Vector3.Lerp(V[i], V0[i], .55f); var c = VC[i]; c.on0 = On(c.f0, V[i]); c.on1 = On(c.f1, V[i]); c.on2 = On(c.f2, V[i]); VC[i] = c; }
            }
        }
        void Flip(int a, int b, int c, float s, HashSet<int> bad) { var n = Vector3.Cross(V[b] - V[a], V[c] - V[a]) * s; var m = N0[a] + N0[b] + N0[c]; float l = n.magnitude * m.magnitude; if (l < 1e-4f || Vector3.Dot(n, m) > .28f * l) return; bad.Add(a); bad.Add(b); bad.Add(c); }
        void Tri(ChunkMesh c, Dictionary<long, int> map, int a, int b, int d)
        {
            if (InMouth((V[a] + V[b] + V[d]) / 3)) return;
            var f = Common(a, b, d); Vector3 A = V[a], B = V[b], D = V[d], n = Vector3.Cross(B - A, D - A); float l = n.magnitude; n = l < 1e-6f ? Vector3.up : n / l; if (f != null && Vector3.Dot(n, f.n) < .985f) f = null; if (f != null && f.n.y < .6f) { if (f.pts == null) f.pts = new List<Vector3>(); f.pts.Add(A); f.pts.Add(B); f.pts.Add(D); } else if (f == null && n.y < .55f) folds.Add(new Fold { a = A, b = B, d = D, n = n, q = c.id, look = VL[a] });
            c.t.Add(Put(c, map, a, f, n)); c.t.Add(Put(c, map, b, f, n)); c.t.Add(Put(c, map, d, f, n));
        }
        Color[] dye; public static Color Hx(string h) { return new Color(System.Convert.ToInt32(h.Substring(0, 2), 16) / 255f, System.Convert.ToInt32(h.Substring(2, 2), 16) / 255f, System.Convert.ToInt32(h.Substring(4, 2), 16) / 255f); }
        /// Jeden czysty kolor na scianke: jasna albo ciemna skala, zylka, pyl na podlodze, mech
        Color Base(Vector3 c, Vector3 n, float shade)
        {
            if (dye == null) { dye = new Color[5]; for (int i = 0; i < 5; i++) dye[i] = Hx(spec.rock[i]); }
            float mo; Look(c, out mo); float big = Noise(c.x * .045f, c.y * .06f + 20, c.z * .045f), vein = Noise(c.x * .07f + 50, c.y * .17f, c.z * .07f); var k = Flooded && n.y < .7f ? Color.Lerp(dye[1], dye[0], .5f + .5f * Hash(Mathf.FloorToInt(Strata(c)), 71, seed % 89)) : Color.Lerp(dye[1], dye[0], Smooth(-.6f, .6f, big * 1.15f + shade * .32f));
            if (n.y < .7f && vein + shade * .09f > .30f) k = Color.Lerp(k, dye[2], .8f); if (n.y > .70f) k = Color.Lerp(k, dye[3], .75f); if (Mossy(mo, n, shade, big)) k = Color.Lerp(k, dye[4], .85f); return k;
        }
        int Put(ChunkMesh c, Dictionary<long, int> map, int g, Face f, Vector3 n)
        {
            var k = VC[g]; int slot = f == null ? 3 : f == k.f0 ? 0 : f == k.f1 ? 1 : 2, l; long key = ((long)g << 2) | (uint)slot; if (f != null && map.TryGetValue(key, out l)) return l; l = c.v.Count; if (f != null) map[key] = l;
            var w = V[g]; var q = VL[g]; float s = 1; if (f != null) { var up = Vector3.up - f.n * f.n.y; float ul = up.magnitude; s = 1 + .13f * f.shade + (ul > .2f ? .18f * Mathf.Clamp(Vector3.Dot(w - f.c, up) / (ul * 1.7f), -1, 1) : 0); }
            if (f != null && !f.dyed) { f.dyed = true; f.col = Base(f.c, f.n, f.shade); } var b = f != null ? f.col : Base(w, n, 0); s *= 510; float hue = f == null ? 0 : f.warm * .06f; c.v.Add(w); c.n.Add(f != null ? f.n : n); int on = (k.on0 ? 1 : 0) + (k.on1 ? 1 : 0) + (k.on2 ? 1 : 0); c.uv.Add(new Vector4(VA[g].x, VA[g].y, f == null ? .22f : on > 1 ? 0 : k.b, f == null ? 0 : k.e)); c.look.Add(new Color32(By(b.r * (q.r / 255f) * s * (1 + hue)), By(b.g * (q.g / 255f) * s), By(b.b * (q.b / 255f) * s * (1 - hue)), q.a)); return l;
        }
        static byte By(float v) { return (byte)Mathf.Clamp(v, 0, 255); }
    }
}
