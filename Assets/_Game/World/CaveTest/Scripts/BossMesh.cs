using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Material sciany w pokoju pracodawcy: kolor, swiecenie, polysk i metal. Wszystko siedzi w wierzcholkach, wiec caly pokoj to jedna siatka.
    public struct Mt
    {
        public Color c; public float glow, smooth, metal;
        public Mt(int hex, float smooth = .5f, float metal = 0, float glow = 0) { c = new Color(Lin(hex >> 16), Lin(hex >> 8), Lin(hex)); this.smooth = smooth; this.metal = metal; this.glow = glow; }
        static float Lin(int b) { return Mathf.Pow((b & 255) / 255f, 2.2f); }
    }

    /// Prosty budowniczy siatek: skrzynki ze scietymi krawedziami, pierscienie, profile i krysztaly. Kazda scianka ma wlasna normalna (low poly).
    public class Slab
    {
        public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public readonly List<Color> c = new List<Color>(); public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<int> t = new List<int>();
        Vector3 at; float cs = 1, sn;
        /// Wszystko, co powstanie pozniej, stoi w tym miejscu i jest obrocone o yaw stopni
        public Slab At(Vector3 p, float yaw = 0) { at = p; cs = Mathf.Cos(yaw * Mathf.Deg2Rad); sn = Mathf.Sin(yaw * Mathf.Deg2Rad); return this; }
        public Slab At() { return At(Vector3.zero); }
        Vector3 Dir(Vector3 p) { return new Vector3(p.x * cs + p.z * sn, p.y, p.z * cs - p.x * sn); }
        /// Wielokat wypukly; o = w ktora strone patrzy
        public void Poly(Vector3 o, Mt m, params Vector3[] p)
        {
            int k = v.Count; var nn = Vector3.zero; for (int i = 1; i + 1 < p.Length; i++) nn += Vector3.Cross(p[i] - p[0], p[i + 1] - p[0]); if (nn.sqrMagnitude < 1e-12f) return; bool flip = Vector3.Dot(nn, o) < 0; nn = Dir(nn.normalized) * (flip ? -1 : 1);
            foreach (var q in p) { v.Add(at + Dir(q)); n.Add(nn); c.Add(new Color(m.c.r, m.c.g, m.c.b, m.metal)); uv.Add(new Vector2(m.glow, m.smooth)); }
            for (int i = 1; i + 1 < p.Length; i++) { t.Add(k); t.Add(k + (flip ? i + 1 : i)); t.Add(k + (flip ? i : i + 1)); }
        }
        /// Skrzynka: srodek, wymiary i szerokosc sciecia krawedzi
        public void Box(Vector3 p, Vector3 s, Mt m, float b = 0)
        {
            var h = s * .5f; b = Mathf.Min(b, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * .9f); Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
            Face(p, X, Y, Z, h.x, h.y, h.z, b, m); Face(p, Y, Z, X, h.y, h.z, h.x, b, m); Face(p, Z, X, Y, h.z, h.x, h.y, b, m); if (b <= 0) return;
            Edge(p, X, Y, Z, h.x, h.y, h.z, b, m); Edge(p, Y, Z, X, h.y, h.z, h.x, b, m); Edge(p, Z, X, Y, h.z, h.x, h.y, b, m);
            for (int i = 0; i < 8; i++) { float x = (i & 1) * 2 - 1, y = (i >> 1 & 1) * 2 - 1, z = (i >> 2) * 2 - 1; Poly(new Vector3(x, y, z), m, p + new Vector3(x * h.x, y * (h.y - b), z * (h.z - b)), p + new Vector3(x * (h.x - b), y * h.y, z * (h.z - b)), p + new Vector3(x * (h.x - b), y * (h.y - b), z * h.z)); }
        }
        void Face(Vector3 p, Vector3 a, Vector3 u, Vector3 w, float ha, float hu, float hw, float b, Mt m) { for (int k = -1; k <= 1; k += 2) { var o = p + a * ha * k; var U = u * (hu - b); var W = w * (hw - b); Poly(a * k, m, o - U - W, o + U - W, o + U + W, o - U + W); } }
        void Edge(Vector3 p, Vector3 a, Vector3 u, Vector3 w, float ha, float hu, float hw, float b, Mt m)
        {
            for (int i = -1; i <= 1; i += 2) for (int j = -1; j <= 1; j += 2) { var A = a * (ha - b); var e = p + u * hu * i + w * (hw - b) * j; var f = p + u * (hu - b) * i + w * hw * j; Poly(u * i + w * j, m, e - A, e + A, f + A, f - A); }
        }
        static Vector3 P(float a, float r, float y) { return new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); }
        /// Sciana walca albo stozka wokol pionu; inside = widac ja od srodka
        public void Tube(Vector3 p, float r0, float r1, float y0, float y1, int k, Mt m, bool inside = false) { for (int i = 0; i < k; i++) { float a = i * Mathf.PI * 2 / k, b = (i + 1) * Mathf.PI * 2 / k; Poly(P((a + b) / 2, inside ? -1 : 1, 0), m, p + P(a, r0, y0), p + P(b, r0, y0), p + P(b, r1, y1), p + P(a, r1, y1)); } }
        /// Kawalek rury od a do b, dowolnie pochylony; inside = widac go od srodka
        public void Pipe(Vector3 a, Vector3 b, float ra, float rb, int k, Mt m, bool inside = false)
        {
            var d = (b - a).normalized; var x = Vector3.Cross(Mathf.Abs(d.y) > .9f ? Vector3.forward : Vector3.up, d).normalized; var y = Vector3.Cross(d, x);
            for (int i = 0; i < k; i++) { float s = i * Mathf.PI * 2 / k, e = (i + 1) * Mathf.PI * 2 / k; Vector3 p = x * Mathf.Cos(s) + y * Mathf.Sin(s), q = x * Mathf.Cos(e) + y * Mathf.Sin(e); Poly((p + q) * (inside ? -1 : 1), m, a + p * ra, a + q * ra, b + q * rb, b + p * rb); }
        }
        /// Plaski pierscien; up = 1 widac z gory, -1 z dolu
        public void Ring(Vector3 p, float r0, float r1, int k, Mt m, float up = 1) { for (int i = 0; i < k; i++) { float a = i * Mathf.PI * 2 / k, b = (i + 1) * Mathf.PI * 2 / k; if (r0 <= 0) Poly(Vector3.up * up, m, p, p + P(a, r1, 0), p + P(b, r1, 0)); else Poly(Vector3.up * up, m, p + P(a, r0, 0), p + P(a, r1, 0), p + P(b, r1, 0), p + P(b, r0, 0)); } }
        /// Obrecz stojaca pionowo (os wzdluz Z)
        public void Hoop(Vector3 p, float r0, float r1, float d, int k, Mt m)
        {
            Func<float, float, float, Vector3> Q = (a, r, z) => p + new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z);
            for (int i = 0; i < k; i++) { float a = i * Mathf.PI * 2 / k, b = (i + 1) * Mathf.PI * 2 / k; var o = Q((a + b) / 2, 1, 0) - p; Poly(Vector3.back, m, Q(a, r0, -d / 2), Q(a, r1, -d / 2), Q(b, r1, -d / 2), Q(b, r0, -d / 2)); Poly(Vector3.forward, m, Q(a, r0, d / 2), Q(a, r1, d / 2), Q(b, r1, d / 2), Q(b, r0, d / 2)); Poly(o, m, Q(a, r1, -d / 2), Q(a, r1, d / 2), Q(b, r1, d / 2), Q(b, r1, -d / 2)); Poly(-o, m, Q(a, r0, -d / 2), Q(a, r0, d / 2), Q(b, r0, d / 2), Q(b, r0, -d / 2)); }
        }
        /// Profil z boku (z, y), wypukly, rozciagniety w poziomie od x0 do x1
        public void Prof(float x0, float x1, Mt m, params Vector2[] q)
        {
            var mid = Vector2.zero; foreach (var a in q) mid += a / q.Length; var L = new Vector3[q.Length]; var R = new Vector3[q.Length]; for (int i = 0; i < q.Length; i++) { L[i] = new Vector3(x0, q[i].y, q[i].x); R[i] = new Vector3(x1, q[i].y, q[i].x); }
            Poly(Vector3.left, m, L); Poly(Vector3.right, m, R); for (int i = 0; i < q.Length; i++) { int j = (i + 1) % q.Length; var o = (q[i] + q[j]) / 2 - mid; Poly(new Vector3(0, o.y, o.x), m, L[i], L[j], R[j], R[i]); }
        }
        /// Krysztal: podwojny ostroslup o k bokach
        public void Gem(Vector3 p, float r, float up, float down, int k, Mt m, float turn = 0) { for (int i = 0; i < k; i++) { float a = i * Mathf.PI * 2 / k + turn, b = (i + 1) * Mathf.PI * 2 / k + turn; var o = P((a + b) / 2, 1, .3f); Poly(o, m, p + P(a, r, 0), p + P(b, r, 0), p + Vector3.up * up); o.y = -.3f; Poly(o, m, p + P(a, r, 0), p + P(b, r, 0), p + Vector3.down * down); } }
        /// Sztabka: na dole szersza niz na gorze
        public void Bar(Vector3 p, Vector3 s, Mt m) { var h = s * .5f; float k = .72f; Func<float, float, float, Vector3> Q = (x, y, z) => p + new Vector3(x * h.x * (y > 0 ? k : 1), y * h.y, z * (h.z - (y > 0 ? h.x * (1 - k) : 0))); Poly(Vector3.up, m, Q(-1, 1, -1), Q(1, 1, -1), Q(1, 1, 1), Q(-1, 1, 1)); for (int i = -1; i <= 1; i += 2) { Poly(Vector3.right * i, m, Q(i, -1, -1), Q(i, -1, 1), Q(i, 1, 1), Q(i, 1, -1)); Poly(Vector3.forward * i, m, Q(-1, -1, i), Q(1, -1, i), Q(1, 1, i), Q(-1, 1, i)); } }
        public Mesh Build(string name) { var me = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; me.SetVertices(v); me.SetNormals(n); me.SetColors(c); me.SetUVs(0, uv); me.SetTriangles(t, 0); me.RecalculateBounds(); return me; }
    }

    /// Plan pokoju pracodawcy: sama geometria, bez Unity API, wiec mozna go tez obejrzec poza silnikiem.
    /// Uklad: podloga na y = 0, winda staje w (0, 0), dalej wzdluz +Z chodnik, miejsce dla pracownika, lada i biurko.
    public class BossPlan
    {
        public const float X = 13, Z0 = -9, Z1 = 44, H = 13, Hole = 5.78f, Shaft = 6.36f, Top = 18.4f, Front = 29, Dais = 1.6f;
        /// Miejsce pracownika, punkt sprzedazy (na pozniej), stopy pracodawcy
        public static readonly Vector3 Mark = new Vector3(0, 0, 24), Tray = new Vector3(0, 1.0f, 28.55f), Seat = new Vector3(0, 1.75f, 33.9f), Halo = new Vector3(0, 6.6f, 43.2f), Holo = new Vector3(0, 9.0f, 12.3f);
        /// Wylot rury z gotowka i predkosc, z jaka wypada z niej stos: laduje na platformie windy, ktora stoi na dole
        public static readonly Vector3 Mouth = new Vector3(0, 6.2f, -6.35f), Blow = new Vector3(0, -.5f, 3.6f);
        /// Pokrywa szuflady na urobek: zamknieta i schowana w podescie
        public static readonly Vector3 LidShut = new Vector3(0, .965f, 28.55f), LidOpen = new Vector3(0, .965f, 29.42f);
        /// Czy szuflada zabiera rzecz z tego miejsca: z otworu albo z pola na podlodze tuz przed nia
        public static bool Takes(Vector3 p) { return Mathf.Abs(p.x) < 1.05f && (p.z > 28 && p.z < 29.15f && p.y > .2f && p.y < 1.45f || p.z > 26.9f && p.z <= 28 && p.y > -.3f && p.y < .8f); }
        public struct Solid { public Vector3 p, s; } public struct Bulb { public Vector3 p; public Color c; public float i, r, glow; public bool spot; public Vector3 to; } public struct Panel { public string name; public Vector3 p, right, up; public float w, h; public int pw, ph; }
        public readonly Slab room = new Slab(), glass = new Slab(), floor = new Slab(), pit = new Slab(), holo = new Slab(), head = new Slab(), lid = new Slab(); public readonly List<Solid> solid = new List<Solid>(); public readonly List<Bulb> bulb = new List<Bulb>(); public readonly List<Panel> panel = new List<Panel>(); public readonly List<Vector3> heads = new List<Vector3>(); public Vector3 duck;

        static readonly Mt Wall = new Mt(0x6A6C70, .55f, .1f), Dark = new Mt(0x434548, .8f, .1f), Black = new Mt(0x222325, .92f, .1f), Mid = new Mt(0x898C90, .6f, .3f), Steel = new Mt(0x8C929A, .72f, .9f), Gold = new Mt(0xE0A848, .78f, 1), GoldD = new Mt(0xA8772A, .6f, 1), Lit = new Mt(0xF4F6FA, .5f, 0, 2.6f), Soft = new Mt(0xDDE3EA, .5f, 0, .9f), Warm = new Mt(0xFFC978, .5f, 0, 1.6f), Red = new Mt(0xFF3A28, .5f, 0, 2.2f), Pane = new Mt(0x9FB4C8, .95f, 0);

        void Block(Slab s, Vector3 p, Vector3 d, Mt m, float b = 0) { s.Box(p, d, m, b); solid.Add(new Solid { p = p, s = d }); }
        void Light_(float x, float y, float z, int hex, float i, float r, float glow = 0) { bulb.Add(new Bulb { p = new Vector3(x, y, z), c = Srgb(hex), i = i, r = r, glow = glow }); }
        void Spot(Vector3 p, Vector3 to, int hex, float i, float r) { bulb.Add(new Bulb { p = p, to = to, c = Srgb(hex), i = i, r = r, spot = true }); }
        static Color Srgb(int h) { return new Color((h >> 16 & 255) / 255f, (h >> 8 & 255) / 255f, (h & 255) / 255f); }
        static Vector3 V(float x, float y, float z) { return new Vector3(x, y, z); }

        public BossPlan() { Pit(); Floor(); Shell(); Walk(); Halls(); Vault(); Counter(); Throne(); Sky(); Lamps(); Payout(); }

        // ---------- zjazd ----------
        void Pit()
        {
            // studzienka, w ktorej chowa sie spod platformy, i gladki czarny szyb nad sufitem
            pit.Tube(Vector3.zero, Hole, Hole, -2.3f, 0, 48, Dark, true); pit.Ring(V(0, -2.3f, 0), 0, Hole, 48, Black); pit.Tube(Vector3.zero, Hole - .01f, Hole - .01f, -.16f, -.08f, 48, Lit, true);
            room.Tube(Vector3.zero, Shaft, Shaft, H, Top, 48, Black, true); room.Ring(V(0, 18, 0), 5.88f, Shaft, 48, Mid, -1); room.Tube(Vector3.zero, 5.88f, 5.88f, 18, 18.35f, 48, Lit, true); room.Ring(V(0, 18.35f, 0), 5.88f, Shaft, 48, Mid); for (int i = 0; i < 4; i++) { float y = H + .55f + i * 1.35f; room.Tube(Vector3.zero, Shaft - .10f, Shaft - .10f, y - .11f, y + .11f, 48, Mid, true); room.Ring(V(0, y - .11f, 0), Shaft - .10f, Shaft, 48, Mid, -1); room.Ring(V(0, y + .11f, 0), Shaft - .10f, Shaft, 48, Mid); room.Tube(Vector3.zero, Shaft - .11f, Shaft - .11f, y - .035f, y + .035f, 48, Lit, true); }
            // cztery prowadnice: platforma ma sie czego trzymac takze w pokoju
            for (int i = 0; i < 4; i++) { float a = 45 + i * 90, r = 6.25f; var p = V(Mathf.Cos(a * Mathf.Deg2Rad) * r, H / 2, Mathf.Sin(a * Mathf.Deg2Rad) * r); room.At(p, 90 - a); room.Box(Vector3.zero, V(.62f, H, .5f), Dark, .07f); room.Box(V(0, 0, -.26f), V(.07f, H - .8f, .03f), Lit); room.Box(V(0, -H / 2 + .2f, 0), V(.9f, .4f, .8f), Mid, .08f); room.At(); solid.Add(new Solid { p = p, s = V(.7f, H, .7f) }); }
        }
        void Floor()
        {
            // szklana tafla z okraglym otworem; pod nia jest odbicie calego pokoju
            const int N = 48; float q = 8.5f; Func<float, Vector3> sq = a => { float c = Mathf.Cos(a), s = Mathf.Sin(a), k = q / Mathf.Max(Mathf.Abs(c), Mathf.Abs(s)); return V(c * k, 0, s * k); };
            for (int i = 0; i < N; i++) { float a = i * Mathf.PI * 2 / N, b = (i + 1) * Mathf.PI * 2 / N; floor.Poly(Vector3.up, Black, V(Mathf.Cos(a) * Hole, 0, Mathf.Sin(a) * Hole), sq(a), sq(b), V(Mathf.Cos(b) * Hole, 0, Mathf.Sin(b) * Hole)); }
            floor.Poly(Vector3.up, Black, V(-X, 0, Z0), V(-q, 0, Z0), V(-q, 0, Front), V(-X, 0, Front)); floor.Poly(Vector3.up, Black, V(X, 0, Z0), V(q, 0, Z0), V(q, 0, Front), V(X, 0, Front)); floor.Poly(Vector3.up, Black, V(-q, 0, Z0), V(q, 0, Z0), V(q, 0, -q), V(-q, 0, -q)); floor.Poly(Vector3.up, Black, V(-q, 0, q), V(q, 0, q), V(q, 0, Front), V(-q, 0, Front));
            pit.Tube(Vector3.zero, Hole + .03f, Hole + .03f, .02f, .03f, 48, Lit); pit.Ring(V(0, .03f, 0), Hole + .03f, Hole + .13f, 48, Lit); pit.Tube(Vector3.zero, Hole + .13f, Hole + .13f, 0, .03f, 48, Lit); pit.Ring(V(0, .012f, 0), Hole + .13f, Hole + .75f, 48, Mid); pit.Tube(Vector3.zero, Hole + .75f, Hole + .75f, 0, .012f, 48, Mid);
        }
        // ---------- sciany i sufit ----------
        void Shell()
        {
            room.Poly(Vector3.forward, Wall, V(-X, 0, Z0), V(X, 0, Z0), V(X, H, Z0), V(-X, H, Z0)); room.Poly(Vector3.back, Black, V(-X, 0, Z1), V(X, 0, Z1), V(X, H, Z1), V(-X, H, Z1));
            // lewa sciana ma okno do skarbca: z od 9 do 26, y od .9 do 6
            foreach (float s in new[] { -1f, 1f })
            {
                var o = V(-s, 0, 0); float x = X * s; if (s > 0) room.Poly(o, Wall, V(x, 0, Z0), V(x, 0, Z1), V(x, H, Z1), V(x, H, Z0));
                else { room.Poly(o, Wall, V(x, 0, Z0), V(x, 0, 9), V(x, H, 9), V(x, H, Z0)); room.Poly(o, Wall, V(x, 0, 26), V(x, 0, Z1), V(x, H, Z1), V(x, H, 26)); room.Poly(o, Wall, V(x, 0, 9), V(x, 0, 26), V(x, .9f, 26), V(x, .9f, 9)); room.Poly(o, Wall, V(x, 6, 9), V(x, 6, 26), V(x, H, 26), V(x, H, 9)); }
                // zebra i cienkie swiecace szczeliny
                for (int i = 0; i < 15; i++)
                {
                    float z = Z0 + 2 + i * 3.5f; if (z > 8.4f && z < 26.6f) { room.Box(V(x - s * .18f, 9.6f, z), V(.36f, 6.8f, .5f), Dark, .06f); room.Box(V(x - s * .365f, 9.6f, z), V(.02f, 5.6f, .04f), Soft); continue; }
                    room.Box(V(x - s * .18f, H / 2, z), V(.36f, H, .5f), Dark, .06f); if (i % 2 == 0) room.Box(V(x - s * .365f, H / 2 + .4f, z), V(.02f, 9.5f, .05f), Soft); else room.Box(V(x - s * .365f, 3.1f, z), V(.02f, .06f, .5f), Gold);
                }
                room.Box(V(x - s * .1f, .12f, (Z0 + Front) / 2), V(.2f, .24f, Front - Z0), Black, .03f); room.Box(V(x - s * .21f, .06f, (Z0 + Front) / 2), V(.02f, .03f, Front - Z0), Soft);
                solid.Add(new Solid { p = V(x + s * .5f, H / 2, (Z0 + Z1) / 2), s = V(1, H, Z1 - Z0) });
            }
            solid.Add(new Solid { p = V(0, H / 2, Z0 - .5f), s = V(X * 2, H, 1) }); solid.Add(new Solid { p = V(0, H / 2, Z1 + .5f), s = V(X * 2, H, 1) });
            // tylna sciana za winda: pionowe pasy
            for (int i = 0; i < 9; i++) { float x = -10.4f + i * 2.6f; room.Box(V(x, H / 2, Z0 + .15f), V(1.7f, H, .3f), i % 2 == 0 ? Dark : Wall, .08f); if (i % 2 == 0) room.Box(V(x, 4.2f, Z0 + .32f), V(.05f, 6.4f, .03f), Soft); }
        }
        void Sky()
        {
            // sufit z otworem na szyb
            const int N = 48; float q = 8.8f; Func<float, Vector3> sq = a => { float c = Mathf.Cos(a), s = Mathf.Sin(a), k = q / Mathf.Max(Mathf.Abs(c), Mathf.Abs(s)); return V(c * k, H, s * k); };
            for (int i = 0; i < N; i++) { float a = i * Mathf.PI * 2 / N, b = (i + 1) * Mathf.PI * 2 / N; room.Poly(Vector3.down, Wall, V(Mathf.Cos(a) * Shaft, H, Mathf.Sin(a) * Shaft), sq(a), sq(b), V(Mathf.Cos(b) * Shaft, H, Mathf.Sin(b) * Shaft)); }
            room.Poly(Vector3.down, Wall, V(-X, H, Z0), V(-q, H, Z0), V(-q, H, Z1), V(-X, H, Z1)); room.Poly(Vector3.down, Wall, V(X, H, Z0), V(q, H, Z0), V(q, H, Z1), V(X, H, Z1)); room.Poly(Vector3.down, Wall, V(-q, H, Z0), V(q, H, Z0), V(q, H, -q), V(-q, H, -q)); room.Poly(Vector3.down, Wall, V(-q, H, q), V(q, H, q), V(q, H, Z1), V(-q, H, Z1));
            room.Tube(V(0, H, 0), Shaft, Shaft + .5f, -.02f, -.02f, 48, Lit); room.Ring(V(0, H - .04f, 0), Shaft + .02f, Shaft + .16f, 48, Lit, -1); room.Ring(V(0, H - .03f, 0), Shaft + .16f, Shaft + .8f, 48, Dark, -1);
            // belki, a miedzy nimi dwie dlugie linie swiatla prowadzace do biurka
            for (int i = 0; i < 8; i++) { float z = 10.2f + i * 4.3f; room.Box(V(0, H - .35f, z), V(X * 2, .7f, .7f), Dark, .08f); }
            foreach (float s in new[] { -1f, 1f }) { room.Box(V(s * 3.4f, H - .8f, 24.8f), V(.30f, .22f, 31), Black, .03f); room.Box(V(s * 3.4f, H - .92f, 24.8f), V(.16f, .03f, 30.6f), Lit); room.Box(V(s * 9.8f, H - .75f, 24.8f), V(.10f, .10f, 31), GoldD, .02f); }
            // hologram nad chodnikiem: krysztal w dwoch obreczach
            holo.Gem(Vector3.zero, .95f, 1.7f, 1.7f, 6, new Mt(0xE0A848, .9f, 1, .10f)); holo.Hoop(Vector3.zero, 2.25f, 2.32f, .06f, 48, Soft); for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3; holo.Gem(V(Mathf.Cos(a) * 1.65f, .1f, Mathf.Sin(a) * 1.65f), .11f, .26f, .26f, 4, Gold); }
        }
        // ---------- chodnik ----------
        void Walk()
        {
            float z0 = Hole + .5f, z1 = 25.6f, w = 1.75f; int n = 8; for (int i = 0; i < n; i++) { float d = (z1 - z0) / n; room.Box(V(0, .012f, z0 + d * (i + .5f)), V(w * 2 - .12f, .025f, d - .05f), new Mt(0x606266, .35f, .1f)); }
            foreach (float s in new[] { -1f, 1f }) { room.Box(V(s * w, .02f, (z0 + z1) / 2), V(.05f, .04f, z1 - z0), Lit); for (int i = 0; i < 5; i++) { float z = 9 + i * 3.6f; room.Box(V(s * (w + .35f), .32f, z), V(.12f, .64f, .12f), Dark, .02f); room.Box(V(s * (w + .35f), .66f, z), V(.13f, .04f, .13f), Soft); } }
            // krag, w ktorym ma stac pracownik
            room.Ring(Mark + Vector3.up * .030f, 1.02f, 1.10f, 40, Lit); room.Ring(Mark + Vector3.up * .030f, 1.22f, 1.25f, 40, Soft); panel.Add(new Panel { name = "mark", p = Mark + V(0, .032f, 0), right = Vector3.right, up = Vector3.forward, w = 1.7f, h = .85f, pw = 96, ph = 48 });
        }
        // ---------- kolumny i gabloty ----------
        void Halls()
        {
            string[] tag = { "duck", "pick", "bonus", "gem", "bars", "rent" }; int g = 0;
            foreach (float s in new[] { -1f, 1f })
            {
                for (int i = 0; i < 4; i++)
                {
                    float x = s * 7.6f, z = 9.4f + i * 5.6f; Block(room, V(x, H / 2, z), V(1.25f, H, 1.25f), Black, .16f); room.Box(V(x - s * .63f, H / 2, z), V(.02f, H - 1.6f, .08f), Lit); room.Box(V(x, .2f, z), V(1.5f, .4f, 1.5f), Mid, .08f); foreach (float y in new[] { 2.9f, 9.8f }) room.Box(V(x, y, z), V(1.28f, .05f, 1.28f), Gold); room.Box(V(x, H - .5f, z), V(1.6f, .5f, 1.6f), Dark, .1f);
                }
                for (int i = 0; i < 3; i++)
                {
                    float x = s * 6.6f, z = 12.2f + i * 5.6f; var p = V(x, 0, z); Block(room, p + Vector3.up * .5f, V(1.1f, 1, 1.1f), Dark, .07f); room.Box(p + Vector3.up * .07f, V(1.13f, .03f, 1.13f), Soft); room.Box(p + Vector3.up * 1.01f, V(1.0f, .02f, 1.0f), Soft); solid.Add(new Solid { p = p + Vector3.up * 1.6f, s = V(1.0f, 1.2f, 1.0f) });
                    glass.Box(p + Vector3.up * 1.62f, V(.98f, 1.2f, .98f), Pane); room.Box(p + Vector3.up * 2.24f, V(1.02f, .05f, 1.02f), Dark, .01f);
                    panel.Add(new Panel { name = tag[g], p = p + V(-s * .565f, .62f, 0), right = V(0, 0, -s), up = Vector3.up, w = .84f, h = .28f, pw = 96, ph = 32 }); Show(tag[g++], p + Vector3.up * 1.03f, s); Light_(x - s * .1f, 2.0f, z, g == 2 ? 0xF4F6FA : 0xFFD9A0, .9f, 3.2f);
                }
            }
        }
        void Show(string what, Vector3 p, float s)
        {
            if (what == "duck") duck = p;
            else if (what == "gem") { room.Gem(p + Vector3.up * .52f, .30f, .30f, .48f, 8, new Mt(0xBFE4FF, .98f, .2f, .25f)); room.Tube(p, .16f, .08f, 0, .10f, 12, Steel); }
            else if (what == "bars") for (int y = 0; y < 4; y++) for (int i = 0; i < 4 - y; i++) room.Bar(p + V(0, .07f + y * .13f, (i - (3 - y) / 2f) * .19f), V(.17f, .12f, .17f), Gold);
            else if (what == "pick")
            {
                // zwykly, zuzyty kilof w najdrozszej gablocie
                var wood = new Mt(0x6B4A2F, .2f); var iron = new Mt(0x5E4A40, .3f, .4f); room.At(p, 90 - s * 90); for (int i = 0; i < 9; i++) { float k = i / 8f; room.Box(V(-.30f + k * .52f, .08f + k * .72f, 0), V(.075f, .12f, .06f), wood, .012f); } room.Box(V(.20f, .82f, 0), V(.16f, .13f, .11f), iron, .02f); for (int d = -1; d <= 1; d += 2) for (int i = 0; i < 4; i++) { float k = i / 3f; room.Box(V(.20f + d * (.12f + k * .2f), .83f - k * k * .16f, 0), V(.10f, .10f - k * .06f, .08f - k * .05f), iron, .01f); } room.At();
            }
            else if (what == "rent") { room.Tube(p, .07f, .07f, 0, .02f, 10, new Mt(0x8A5A3A, .4f, .9f)); room.Ring(p + Vector3.up * .02f, 0, .07f, 10, new Mt(0x9A6844, .4f, .9f)); }
        }
        // ---------- skarbiec ----------
        void Vault()
        {
            float x0 = -X, x1 = -X - 2.6f, y0 = .9f, y1 = 6, z0 = 9, z1 = 26; var inn = new Mt(0x34373C, .6f, .1f); room.Poly(Vector3.right, inn, V(x1, y0, z0), V(x1, y0, z1), V(x1, y1, z1), V(x1, y1, z0)); room.Poly(Vector3.up, inn, V(x0, y0, z0), V(x0, y0, z1), V(x1, y0, z1), V(x1, y0, z0)); room.Poly(Vector3.down, inn, V(x0, y1, z0), V(x0, y1, z1), V(x1, y1, z1), V(x1, y1, z0)); room.Poly(Vector3.forward, inn, V(x0, y0, z0), V(x1, y0, z0), V(x1, y1, z0), V(x0, y1, z0)); room.Poly(Vector3.back, inn, V(x0, y0, z1), V(x1, y0, z1), V(x1, y1, z1), V(x0, y1, z1));
            foreach (float y in new[] { y0, y1 }) room.Box(V(x0 + .05f, y, (z0 + z1) / 2), V(.22f, .16f, z1 - z0 + .2f), GoldD, .03f); foreach (float z in new[] { z0, z1 }) room.Box(V(x0 + .05f, (y0 + y1) / 2, z), V(.22f, y1 - y0, .16f), GoldD, .03f); for (int i = 1; i < 4; i++) room.Box(V(x0, (y0 + y1) / 2, z0 + i * 4.25f), V(.12f, y1 - y0, .10f), Dark, .02f);
            glass.Poly(Vector3.right, Pane, V(x0, y0, z0), V(x0, y0, z1), V(x0, y1, z1), V(x0, y1, z0));
            for (int f = 0; f < 3; f++)
            {
                float y = y0 + .05f + f * 1.68f; if (f > 0) room.Box(V(x1 + 1.0f, y - .08f, (z0 + z1) / 2), V(1.7f, .10f, z1 - z0 - .3f), Dark, .02f); room.Box(V(x1 + .06f, y + 1.45f, (z0 + z1) / 2), V(.05f, .05f, z1 - z0 - .4f), Warm);
                for (int k = 0; k < 17; k++) { float z = z0 + .75f + k * .97f; int hgt = 2 + (k * 7 + f * 5) % 5; for (int h = 0; h < hgt; h++) { bool turn = h % 2 == 1; for (int j = 0; j < 3; j++) { float o = (j - 1) * .27f; room.At(V(x1 + 1.05f, y + .09f + h * .165f, z), turn ? 90 : 0); room.Bar(V(o, 0, 0), V(.24f, .155f, .80f), (k + h + j) % 4 == 0 ? GoldD : Gold); } } } room.At();
            }
        }
        // ---------- lada, straznicy, biurko ----------
        void Counter()
        {
            // podest: za wysoki, zeby na niego wejsc
            Block(room, V(0, Dais / 2, (Front + Z1) / 2), V(X * 2, Dais, Z1 - Front), Dark); room.Box(V(0, Dais - .05f, Front + .02f), V(X * 2, .14f, .16f), Mid, .03f); room.Box(V(0, .05f, Front - .02f), V(X * 2, .05f, .05f), Lit); solid.Add(new Solid { p = V(0, Dais + 5, Front + .3f), s = V(X * 2, 10, .4f) });
            for (int i = 0; i < 12; i++) { float x = -X + 1.1f + i * 2.16f; if (Mathf.Abs(x) < 2) continue; room.Box(V(x, .8f, Front - .03f), V(1.9f, 1.2f, .08f), Black, .03f); }
            // szuflada na urobek: skrzynia otwarta od gory, z pokrywa, ktora chowa sie w podescie (BossRoom), i polem na podlodze dla rzeczy zbyt ciezkich, zeby je podniesc
            Block(room, V(0, .15f, Front - .45f), V(1.9f, .3f, .9f), Black); Block(room, V(0, .48f, Front - .85f), V(1.9f, .96f, .1f), Mid, .03f); Block(room, V(0, .48f, Front - .05f), V(1.9f, .96f, .1f), Mid, .03f); foreach (float s in new[] { -1f, 1f }) Block(room, V(s * .9f, .48f, Front - .45f), V(.1f, .96f, .9f), Mid, .03f);
            room.Box(V(0, .32f, Front - .45f), V(1.6f, .02f, .03f), Red); lid.Box(Vector3.zero, V(1.72f, .05f, .72f), Black, .01f); lid.Box(V(0, .03f, 0), V(1.36f, .02f, .03f), Red);
            foreach (float s in new[] { -1f, 1f }) room.Box(V(s * 1.05f, .02f, 27.5f), V(.05f, .03f, 1.2f), Warm); room.Box(V(0, .02f, 26.9f), V(2.15f, .03f, .05f), Warm);
            room.Box(V(0, .80f, Front - .905f), V(1.6f, .025f, .02f), Gold);
            room.Box(V(0, .47f, Front - .902f), V(1.52f, .56f, .02f), Black); panel.Add(new Panel { name = "tray", p = V(0, .47f, Front - .92f), right = Vector3.right, up = Vector3.up, w = 1.44f, h = .48f, pw = 144, ph = 48 });
            // dwaj straznicy; glowy sa osobno, bo patrza za graczem
            foreach (float s in new[] { -1f, 1f })
            {
                var p = V(s * 4.3f, 0, Front - 1.3f); room.Box(p + Vector3.up * .10f, V(1.3f, .2f, 1.1f), Mid, .05f); foreach (float d in new[] { -.24f, .24f }) { room.Box(p + V(d, .75f, 0), V(.30f, 1.2f, .42f), Dark, .06f); room.Box(p + V(d, .32f, -.05f), V(.36f, .28f, .62f), Black, .06f); } room.Box(p + V(0, 1.45f, 0), V(.72f, .34f, .42f), Black, .08f); room.Box(p + V(0, 2.05f, 0), V(1.12f, .95f, .56f), Dark, .14f); room.Box(p + V(0, 2.12f, -.29f), V(.05f, .55f, .02f), Soft); room.Box(p + V(0, 1.72f, -.285f), V(.5f, .03f, .02f), Gold);
                foreach (float d in new[] { -1f, 1f }) { room.Box(p + V(d * .72f, 2.28f, 0), V(.36f, .56f, .58f), Black, .10f); room.Box(p + V(d * .74f, 1.58f, 0), V(.24f, .95f, .30f), Dark, .06f); room.Box(p + V(d * .74f, 1.02f, -.02f), V(.28f, .26f, .34f), Mid, .06f); } room.Tube(p, .14f, .14f, 2.5f, 2.66f, 10, Steel); heads.Add(p + Vector3.up * 2.64f); solid.Add(new Solid { p = p + Vector3.up * 1.5f, s = V(1.7f, 3, 1.1f) });
            }
            head.Box(V(0, .27f, 0), V(.50f, .52f, .54f), Dark, .11f); head.Box(V(0, .29f, -.25f), V(.42f, .13f, .07f), Black, .03f); head.Box(V(0, .29f, -.292f), V(.34f, .035f, .02f), Red); head.Box(V(0, .52f, .04f), V(.10f, .10f, .36f), GoldD, .03f);
        }
        void Throne()
        {
            // biurko: jeden wielki klin nachylony w strone petenta
            float d = Dais; room.Prof(-3.9f, 3.9f, Black, new Vector2(30.9f, d), new Vector2(30.1f, d + .98f), new Vector2(32.6f, d + .98f), new Vector2(32.2f, d)); room.Prof(-4.05f, 4.05f, Dark, new Vector2(30.0f, d + .98f), new Vector2(30.02f, d + 1.07f), new Vector2(32.7f, d + 1.07f), new Vector2(32.7f, d + .98f)); room.Prof(-3.95f, 3.95f, Gold, new Vector2(30.06f, d + .925f), new Vector2(30.04f, d + .975f), new Vector2(30.3f, d + .975f), new Vector2(30.3f, d + .925f)); room.Prof(-3.7f, 3.7f, Lit, new Vector2(30.80f, d + .05f), new Vector2(30.76f, d + .09f), new Vector2(31, d + .09f), new Vector2(31, d + .05f));
            // na blacie: cienkie szyby z wykresami (tylem do pracownika), sztabka jako przycisk, dlugopis, kubek z herbata za pol wyplaty
            float t = d + 1.07f; foreach (float s in new[] { -1f, 1f }) { room.Box(V(s * 2.5f, t + .02f, 31.5f), V(.6f, .04f, .3f), Steel, .01f); room.Box(V(s * 2.5f, t + .42f, 31.5f), V(1.5f, .72f, .03f), Dark, .01f); room.Box(V(s * 2.5f, t + .42f, 31.478f), V(.22f, .22f, .01f), Gold); } room.At(V(-1.2f, t + .06f, 30.8f), 20); room.Bar(Vector3.zero, V(.2f, .12f, .5f), Gold); room.At(); room.Tube(V(1.25f, 0, 30.9f), .07f, .09f, t, t + .16f, 10, Steel); 
            // fotel z oparciem wyzszym niz drzwi pracownika
            var c = Seat + V(0, 0, .85f); room.Box(c + V(0, 2.5f, .1f), V(2.8f, 4.6f, .30f), Black, .12f); room.Box(c + V(0, 2.5f, -.06f), V(2.2f, 4.0f, .10f), new Mt(0x4A4F56, .4f), .05f); foreach (float s in new[] { -1f, 1f }) { room.Box(c + V(s * 1.42f, 2.5f, .02f), V(.05f, 4.5f, .10f), Gold, .01f); room.Box(c + V(s * 1.5f, 1.15f, -.55f), V(.30f, .24f, 1.4f), Black, .06f); } room.Box(c + V(0, 4.83f, .02f), V(2.88f, .05f, .10f), Gold, .01f); room.Box(V(0, (Dais + Seat.y) / 2, Seat.z + .4f), V(4, Seat.y - Dais, 2.6f), Mid, .04f);
            // aureola na tylnej scianie
            room.Hoop(Halo, 4.35f, 4.62f, .16f, 72, Lit); room.Hoop(Halo + Vector3.forward * .10f, 4.05f, 4.35f, .3f, 72, Black); room.Hoop(Halo + Vector3.forward * .10f, 4.62f, 5.0f, .3f, 72, Dark); room.Hoop(Halo + Vector3.forward * .3f, 0.01f, 4.1f, .1f, 72, Black);
            for (int i = 0; i < 9; i++) { float x = 5.9f + i * .82f; foreach (float s in new[] { -1f, 1f }) { float h = 11.5f - i * .75f; room.Box(V(s * x, Dais + h / 2 - .4f, Z1 - .45f), V(.42f, h, .5f), i % 2 == 0 ? Dark : Wall, .07f); if (i % 3 == 0) room.Box(V(s * x, Dais + h / 2 - .4f, Z1 - .71f), V(.04f, h - 1, .02f), Soft); } }
            // rzezby z rudy po bokach podestu
            foreach (float s in new[] { -1f, 1f }) { room.Box(V(s * 9.2f, Dais + .3f, 34), V(2.2f, .6f, 2.2f), Black, .1f); room.Box(V(s * 9.2f, Dais + .61f, 34), V(1.9f, .03f, 1.9f), Warm); for (int i = 0; i < 6; i++) { float a = i * 1.05f + s, r = i == 0 ? 0 : .55f; room.Gem(V(s * 9.2f + Mathf.Cos(a) * r, Dais + .9f + (i == 0 ? .5f : 0), 34 + Mathf.Sin(a) * r), i == 0 ? .5f : .28f, (i == 0 ? 2.6f : 1.1f + i * .14f), .7f, 5, i % 2 == 0 ? Gold : GoldD, a); } }
        }
        /// Rura z gotowka za winda: schodzi z sufitu po tylnej scianie i celuje w srodek platformy
        void Payout()
        {
            var a = V(0, H, -8.15f); var p = new[] { V(0, 7.7f, -8.15f), V(0, 7.05f, -7.85f), V(0, 6.6f, -7.25f), V(0, 6.3f, -6.5f) }; room.Pipe(a, p[0], .55f, .55f, 20, Steel); for (int i = 0; i < 3; i++) room.Pipe(p[i], p[i + 1], .55f, .55f, 20, Steel);
            foreach (float y in new[] { 12.2f, 10.1f, 8.0f }) { room.Tube(V(0, 0, a.z), .64f, .64f, y - .09f, y + .09f, 20, Dark); room.Ring(V(0, y + .09f, a.z), .55f, .64f, 20, Dark); room.Ring(V(0, y - .09f, a.z), .55f, .64f, 20, Dark, -1); room.Box(V(0, y, -8.55f), V(.3f, .16f, .5f), Dark, .02f); }
            // kolnierz i ciemne wnetrze wylotu
            var d = (p[3] - p[2]).normalized; room.Pipe(p[3] - d * .22f, p[3], .66f, .66f, 20, Gold); room.Pipe(p[3], p[3] + d * .001f, .66f, .46f, 20, Gold); room.Pipe(p[3] - d * .22f, p[3] - d * .221f, .66f, .55f, 20, Gold); room.Pipe(p[3], p[3] - d * .6f, .46f, .46f, 20, Black, true); room.Pipe(p[3] - d * .6f, p[3] - d * .601f, .46f, .001f, 20, Black, true);
            room.Box(V(2.5f, 6.6f, Z0 + .42f), V(2.7f, 1.5f, .16f), Black, .04f); panel.Add(new Panel { name = "pipe", p = V(2.5f, 6.6f, Z0 + .51f), right = Vector3.left, up = Vector3.up, w = 2.4f, h = 1.2f, pw = 96, ph = 48 }); Light_(0, 6.4f, -5.4f, 0xFFD9A0, 5, 7); /* the cash on the platform, for eyes that come from the room */ Light_(0, 3.2f, 4.6f, 0xFFE6C4, 26, 11);
        }
        void Lamps()
        {
            // wielki ekran naprzeciwko skarbca
            panel.Add(new Panel { name = "wall", p = V(X - .30f, 4.6f, 17.6f), right = V(0, 0, -1), up = Vector3.up, w = 11.2f, h = 5.6f, pw = 256, ph = 128 }); room.Box(V(X - .16f, 4.6f, 17.6f), V(.24f, 6.0f, 11.6f), Black, .06f);
            // tabliczka przy windzie
            Block(room, V(2.6f, .7f, 7.4f), V(.10f, 1.4f, .10f), Dark, .02f); room.At(V(2.6f, 1.45f, 7.4f), 0); room.Box(Vector3.zero, V(.96f, .5f, .06f), Black, .02f); room.At(); panel.Add(new Panel { name = "boots", p = V(2.6f, 1.45f, 7.365f), right = Vector3.right, up = Vector3.up, w = .88f, h = .44f, pw = 96, ph = 48 });
            Spot(V(0, 10.5f, 22.5f), Mark, 0xF2F3F5, 260, 18); Light_(0, 8.5f, 0, 0xDFE3E8, 34, 19); foreach (float s in new[] { -1f, 1f }) { Light_(s * 4.4f, 6.4f, 12, 0xD6DADF, 20, 16); Light_(s * 4.4f, 6.4f, 21, 0xD6DADF, 20, 16); Light_(s * 5.8f, 6.2f, 29.5f, 0xDCDFE4, 24, 16); Light_(s * 9.2f, Dais + 1.1f, 32.6f, 0xFFB960, 5, 6); }
            Light_(-X - .5f, 3.6f, 13, 0xFFB24E, 9, 9, .5f); Light_(-X - .5f, 3.6f, 22, 0xFFB24E, 9, 9, .5f); Light_(0, 5.8f, 31, 0xFFE9CF, 11, 8); Light_(0, 6.6f, 40.6f, 0xEEF0F4, 40, 17, .8f); Light_(0, 9.0f, 12.3f, 0xFFC66E, 4, 7, .4f); Light_(X - 2.2f, 4.6f, 17.6f, 0x9FC4E8, 5, 11);
        }
    }
}
