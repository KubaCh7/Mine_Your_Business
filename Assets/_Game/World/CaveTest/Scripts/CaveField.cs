// Druga czesc generatora: skala jako pole gestosci (> 0 powietrze, < 0 skala), siatka, ukryte komory i wybuchy.
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Kawalek skaly 16 x 16 komorek. uv.x = jak gleboko w zakamarku lezy punkt (0 ciemny kat, 1 otwarta sciana), uv.y = mech,
    /// uv.z = odleglosc od krawedzi scianki w metrach, uv.w = krawedz wypukla (+) albo wklesla (-). look = odcien (128 = bez zmian), alfa = wilgoc.
    public class ChunkMesh { public int id; public List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public List<Vector4> uv = new List<Vector4>(); public List<Color32> look = new List<Color32>(); public List<int> t = new List<int>(); }

    public partial class Cave
    {
        const float S = .92f; const int C = 16;
        float[] f; int nx, ny, nz, cx, cz; Vector3 org;
        int[] vid; readonly List<Vector3> V = new List<Vector3>(); readonly List<Vector2> VA = new List<Vector2>(); readonly List<Color32> VL = new List<Color32>();
        public ChunkMesh[] chunks; public int triangles; public List<Secret> secrets = new List<Secret>();
        /// Dziury po wybuchach (do rysowania na mapie)
        public List<Vector4> holes = new List<Vector4>();

        // ---------- szum ----------
        static float Hash(int x, int y, int z) { unchecked { int h = x * 374761393 + y * 668265263 + z * 1274126177; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xFFFFFF) / 8388607.5f - 1f; } }
        public static float Noise(float x, float y, float z)
        {
            int a = Mathf.FloorToInt(x), b = Mathf.FloorToInt(y), c = Mathf.FloorToInt(z);
            float u = x - a, v = y - b, w = z - c; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); w = w * w * (3 - 2 * w);
            float p = Hash(a, b, c) * (1 - u) + Hash(a + 1, b, c) * u, q = Hash(a, b + 1, c) * (1 - u) + Hash(a + 1, b + 1, c) * u;
            float r = Hash(a, b, c + 1) * (1 - u) + Hash(a + 1, b, c + 1) * u, s = Hash(a, b + 1, c + 1) * (1 - u) + Hash(a + 1, b + 1, c + 1) * u;
            return (p * (1 - v) + q * v) * (1 - w) + (r * (1 - v) + s * v) * w;
        }
        float FloorN(float x, float z)
        {
            float k = Mathf.Clamp01((D2(new Vector3(x, 0, z), station.pos) - 8) / 6); return k * (.55f * Noise(x * .15f, 3.3f + seed % 97, z * .15f) + .22f * Noise(x * .5f, 9.1f, z * .5f));
        }
        static float Smooth(float a, float b, float x) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3 - 2 * x); }

        // ---------- rzezbienie ----------
        void Fill()
        {
            Vector3 mn = Vector3.one * 1e9f, mx = -mn; foreach (var z in zones) { float m = z.a * 1.36f; mn = Vector3.Min(mn, new Vector3(z.pos.x - m, z.floor - 3, z.pos.z - m)); mx = Vector3.Max(mx, new Vector3(z.pos.x + m, z.top + 11, z.pos.z + m)); }
            foreach (var r in rooms) if (!r.open) { float m = r.R * 1.4f + 1, dn = 3; foreach (var o in r.bumps) if (o.kind == BumpKind.Lake) dn = Mathf.Max(dn, o.h + 2); mn = Vector3.Min(mn, new Vector3(r.pos.x - m, r.pos.y - dn, r.pos.z - m)); mx = Vector3.Max(mx, new Vector3(r.pos.x + m, r.pos.y + r.h * 1.3f + (r == landmark ? 9 : 0), r.pos.z + m)); } foreach (var s in shafts) mn = Vector3.Min(mn, s.room.pos - new Vector3(s.room.R + 4, 3, s.room.R + 4)); foreach (var t in tunnels) foreach (var p in t.pts) { mn = Vector3.Min(mn, p - new Vector3(6, Pit(t.bar) && t.way == Way.Gorge ? Trench + 2 : 3, 6)); mx = Vector3.Max(mx, p + new Vector3(6, t.height + 3, 6)); }
            org = mn - new Vector3(9, 4, 9); var sz = mx - org + new Vector3(9, 4, 9); nx = Mathf.CeilToInt(sz.x / S) + 1; ny = Mathf.CeilToInt(sz.y / S) + 1; nz = Mathf.CeilToInt(sz.z / S) + 1; f = new float[nx * ny * nz]; for (int i = 0; i < f.Length; i++) f[i] = -2;
            if (Fungal) Even();
            foreach (var z in zones) Hollow(z); foreach (var k in skies) Shaft(k); foreach (var r in rooms) if (r.open) Island(r); else Dome(r); foreach (var r in rooms) foreach (var b in r.bumps) Solid(r, b); foreach (var t in tunnels) if (t.way == Way.Gorge) Clear(t, t.width * .5f, t.height); foreach (var h in hides) Clear(new List<Vector3> { h[0], h[1] }, 1.35f, 2.9f, .02f); Crags();
            // sciezki na koncu, zeby bryly na scianach ich nie zwezily
            foreach (var t in tunnels) if (t.way != Way.Bridge) Ridge(t.pts, t.width * .5f + .5f, t.way == Way.Arch ? t : null); foreach (var d in descents) Ridge(d, 1.9f, null); foreach (var q in stones) Stone(q); foreach (var t in tunnels) Clear(t, t.way == Way.Bridge ? 1.7f : t.width * .5f + .2f, 3.2f); foreach (var d in descents) Clear(d, 1.6f, 3.2f, .3f);
            foreach (var h in hides) Clear(new List<Vector3> { h[0], h[1] }, 1.15f, 2.6f, .02f); CarveShafts();
            if (Flooded) CarveWater();
            foreach (var t in tunnels) if (t.way == Way.Gorge && t.bar != Bar.None) Notch(t); foreach (var t in tunnels) if (t.way == Way.Bridge) Span(t); rail = Rail();
        }
        /// Tor pociagu na stacji: railP = punkt na torze naprzeciw srodka groty, railF = kierunek jazdy, railD = w strone peronu.
        /// railA = ile metrow za railP jest wlot tunelu, railB = ile przed nim konczy sie tor.
        public Vector3 railP, railF, railD; public float railA, railB; public bool rail;
        const float Tail = 74;
        bool Rail()
        {
            Tunnel t = null; foreach (var e in tunnels) if (e.a == station || e.b == station) { t = e; break; } if (t == null) return false; var d = To(station.pos, t.a == station ? t.b.pos : t.a.pos);
            foreach (float turn in new[] { 0, 12, -12, 24, -24, 38, -38 }) for (int k = 0; k < 2; k++)
                {
                    railD = Quaternion.Euler(0, turn, 0) * d; railF = Quaternion.Euler(0, k == 0 ? 90 : -90, 0) * railD; railP = station.pos - railD * 5.3f; railA = 7; railB = 9.5f;
                    for (float s = 5; s < 19; s += .5f) { if (Air(railP - railF * s)) railA = s + .8f; if (Air(railP + railF * s)) railB = Mathf.Max(railB, s + .5f); } if (railA > 15 || railB > 16) continue; bool solid = true;
                    for (float s = railA + 1.6f; s < railA + Tail && solid; s += 1.8f) for (int i = 0; i < 8 && solid; i++) { float a = i * .785f; if (Sample(railP - railF * s + railD * Mathf.Cos(a) * 4.1f + Vector3.up * (2.6f + Mathf.Sin(a) * 4.1f)) > -.25f) solid = false; }
                    if (!solid) continue; float y = station.pos.y; Clear(new List<Vector3> { railP - railF * (railA + 1), railP, railP + railF * railB }, 2.75f, 6.6f, .02f); Clear(new List<Vector3> { railP - railF * (railA - 1.4f) + railD * 2.6f, railP + railF * (railB - 1.2f) + railD * 2.8f }, 2.5f, 5.2f, .02f); return true;
                }
            return false;
        }
        bool Air(Vector3 p) { for (int i = -1; i <= 1; i++) for (float h = .8f; h < 6.4f; h += 1.4f) if (Sample(p + railD * i * 2.6f + Vector3.up * h) > 0) return true; return false; }
        /// Otwor w siatce skaly tam, gdzie wjezdza pociag. Dalej biegnie gotowy model tunelu, a krawedz zaslania kamienny portal.
        public bool InMouth(Vector3 p) { if (!rail) return false; var q = p - railP; float s = q.x * railF.x + q.z * railF.z, w = q.x * railD.x + q.z * railD.z; return s < -(railA - .45f) && s > -(railA + 6) && Mathf.Abs(w) < 3.7f && q.y > -.7f && q.y < 7.6f; }
        /// Jak daleko od tunelu pociagu (zeby nic innego tam nie wykuc)
        public bool NearRail(Vector3 p, float r) { float t; return rail && Mathf.Abs(p.y - railP.y) < 11 && SegD(p, railP - railF * (railA + Tail), railP + railF * railB, out t) < r; }
        /// Przepasc: nierowna elipsa, sciany lekko wychylone, dno i strop pofalowane
        void Hollow(Zone r)
        {
            int x0, x1, y0, y1, z0, z1; float m = r.a * 1.36f, B = r.b, mid = (r.floor + r.top) * .5f, half = (r.top - r.floor) * .5f; Range(new Vector3(r.pos.x - m, r.floor - 2, r.pos.z - m), new Vector3(r.pos.x + m, r.top + 7, r.pos.z + m), out x0, out x1, out y0, out y1, out z0, out z1);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    float wx = org.x + x * S, wz = org.z + z * S, q0 = r.Q(wx, wz); if (q0 > 1.6f) continue; q0 *= 1 + .26f * Noise(wx * .042f, 11 + r.id, wz * .042f) + .11f * Noise(wx * .12f, 23 + r.id, wz * .12f); if (q0 > 1.3f) continue;
                    float fl = r.floor + Bed(r, wx, wz, q0), top = r.top + 5.5f * Noise(wx * .06f, 31 + r.id, wz * .06f) - (r.top - mid) * .62f * q0 * q0;
                    for (int y = y0; y <= y1; y++)
                    {
                        float wy = org.y + y * S, v = Mathf.Min(wy - fl, top - wy); if (v < -2) continue; float w = (1 - q0 - (Rusty ? 0 : .07f) * (wy - mid) / half) * B; if (Rusty) w += 1.1f * Mathf.Clamp(Mathf.Floor((wy - mid) / 5.5f + .5f), -3, 3); /* odkrywka: sciany schodza stopniami */ if (w < 9 && w > -7) w += B * .16f * Noise(wx * .055f, wy * .085f, wz * .055f); v = Mathf.Min(v, w); int i = x + nx * (y + ny * z); if (v > f[i]) f[i] = v;
                    }
                }
        }
        /// Dno przepasci: przy scianach wyzej, na srodku koryto rzeki
        float Bed(Zone r, float x, float z, float q)
        {
            float h = 5.5f * Smooth(.5f, 1.15f, q) + 1.5f * Noise(x * .09f, 47 + r.id, z * .09f) + .5f * Noise(x * .3f, 49 + r.id, z * .3f); if (r.bottom != Bottom.River) return h; float dx = x - r.pos.x, dz = z - r.pos.z, c = Mathf.Cos(r.turn), s = Mathf.Sin(r.turn), u = dx * c + dz * s, v = dz * c - dx * s; v += 7 * Mathf.Sin(u * .07f + r.id) + 3 * Mathf.Sin(u * .17f); return h - 2.6f * (1 - Smooth(2.5f, 6.5f, Mathf.Abs(v)));
        }
        /// Wysokosc dna przepasci w danym miejscu i lustra rzeki
        public float BedAt(Zone r, float x, float z) { return r.floor + Bed(r, x, z, r.Q(x, z)); }
        /// Where the river on the floor of a chasm really is: a grid of K x K squares over 2h metres, true where the water can flow from the middle.
        /// Rooms behind the rock can lie lower than the river, and no water may show in them.
        public bool[,] Stream(Zone z, out float h, out int K)
        {
            h = z.a * 1.25f; K = Mathf.CeilToInt(h * 2 / .8f); var o = new bool[K + 1, K + 1]; var q = new Queue<int>(); float y = River(z), w = h * 2 / K;
            for (int j = 0; j <= K; j++) for (int i = 0; i <= K; i++) { float x = z.pos.x - h + i * w, u = z.pos.z - h + j * w; if (z.Q(x, u) < .8f && Sample(new Vector3(x, y, u)) > 0) { o[i, j] = true; q.Enqueue(i + j * (K + 1)); } }
            while (q.Count > 0) { int k = q.Dequeue(), i0 = k % (K + 1), j0 = k / (K + 1); for (int d = 0; d < 4; d++) { int i = i0 + (d == 0 ? 1 : d == 1 ? -1 : 0), j = j0 + (d == 2 ? 1 : d == 3 ? -1 : 0); if (i < 0 || j < 0 || i > K || j > K || o[i, j]) continue; float x = z.pos.x - h + i * w, u = z.pos.z - h + j * w; if (z.Q(x, u) > 1.2f || Sample(new Vector3(x, y, u)) <= 0) continue; o[i, j] = true; q.Enqueue(i + j * (K + 1)); } }
            return o;
        }
        /// Is that the bottom of a chasm nobody walks out of: just above its bed or its river, or standing on something down there.
        /// Slopes and ledges near the rooms around it do not count.
        public bool Deep(Vector3 p, bool stands)
        {
            foreach (var z in zones) if (!z.exit && p.y < z.floor + 4.5f && z.Q(p.x, p.z) < 1.15f && (stands || p.y < Mathf.Max(BedAt(z, p.x, p.z), River(z)) + 1.5f)) return true; return false;
        }
        public static float River(Zone r) { return r.bottom == Bottom.River ? r.floor - 1.1f : -999; }
        /// Dziura w stropie, przez ktora wpada swiatlo
        void Shaft(Vector4 q)
        {
            int x0, x1, y0, y1, z0, z1; float R = q.w; Range(new Vector3(q.x - R * 2, q.y - 14, q.z - R * 2), new Vector3(q.x + R * 2, q.y + 11, q.z + R * 2), out x0, out x1, out y0, out y1, out z0, out z1);
            for (int z = z0; z <= z1; z++) for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) { float wx = org.x + x * S, wy = org.y + y * S, wz = org.z + z * S, d = D2(new Vector3(wx, 0, wz), new Vector3(q.x, 0, q.z)), v = Mathf.Min(R * (1 + .3f * Noise(wx * .3f, wy * .2f, wz * .3f)) - d, q.y + 9 - wy); int i = x + nx * (y + ny * z); if (v > f[i]) f[i] = v; }
        }
        /// Nierownosc podlogi: garby i jeden wyrazny uskok
        float Relief(Room r, float wx, float wz)
        {
            float n = r == station ? 0 : .38f * Noise(wx * .24f, 77 + r.id, wz * .24f) + .16f * Noise(wx * .6f, 79 + r.id, wz * .6f); if (r.step <= 0) return n; float dx = wx - r.pos.x, dz = wz - r.pos.z, m = Mathf.Min(r.rx, r.rz), ca = Mathf.Cos(r.turn), sa = Mathf.Sin(r.turn), s = (dx * ca + dz * sa) / m + .16f * Noise(wx * .2f, 81 + r.id, wz * .2f), side = (dz * ca - dx * sa) / m; return n + r.step * Smooth(.10f, .10f + Mathf.Lerp(.08f, .7f, Smooth(-.3f, .4f, side)), s);
        }
        /// Wyspa albo polka: plaska gora z uskokiem, wciecie pod spodem i podstawa na dnie przepasci
        void Island(Room r)
        {
            float bottom = r.zone.floor - 2, tall = Mathf.Max(4, r.pos.y - r.zone.floor), R = r.R, m = R * 1.9f + 2; int x0, x1, y0, y1, z0, z1; Range(new Vector3(r.pos.x - m, bottom, r.pos.z - m), new Vector3(r.pos.x + m, r.pos.y + r.h + 3, r.pos.z + m), out x0, out x1, out y0, out y1, out z0, out z1); float ca = Mathf.Cos(r.turn), sa = Mathf.Sin(r.turn);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    float wx = org.x + x * S, wz = org.z + z * S, dx = wx - r.pos.x, dz = wz - r.pos.z, u = dx * ca + dz * sa, v = (dz * ca - dx * sa) * (r.rx / r.rz), d = Mathf.Sqrt(u * u + v * v); if (d > m) continue; float e = R * (1 + .20f * Noise(dx * .16f + r.id * 7, 5, dz * .16f)), T = r.pos.y + Relief(r, wx, wz);
                    for (int y = y0; y <= y1; y++)
                    {
                        float wy = org.y + y * S, hh = T - wy; int i = x + nx * (y + ny * z);
                        if (hh < 0) { float a = Mathf.Min(e + 2.4f - d, r.h * (1 - .3f * d / R) + hh); if (a > f[i]) f[i] = a; if (hh < -2) continue; }
                        float k = Mathf.Clamp01(hh / tall), rr = e * (1 - r.neck * Mathf.Sin(Mathf.PI * Mathf.Min(1, k * 1.5f)) + r.flare * k * k) * (1 + (hh > 1 ? .10f * Noise(wx * .2f, wy * .2f, wz * .2f) : 0)), s = Mathf.Max(d - rr, -hh); if (s < f[i]) f[i] = s;
                    }
                }
        }
        /// Zamknieta komora: kopula, kanciaste wyrobisko z plaskim stropem albo kilka zlepionych kopul
        void Dome(Room r)
        {
            int x0, x1, y0, y1, z0, z1; float m = r.R * (r.shape == Shape.Box ? 1.45f : 1.4f) + 1, dn = 3, B = Mathf.Min(r.rx, r.rz); foreach (var o in r.bumps) if (o.kind == BumpKind.Lake) dn = Mathf.Max(dn, o.h + 2); Range(r.pos - new Vector3(m, dn, m), r.pos + new Vector3(m, r.h * 1.35f, m), out x0, out x1, out y0, out y1, out z0, out z1);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    float wx = org.x + x * S, wz = org.z + z * S, q0 = r.Q(wx, wz); if (q0 > 1.5f) continue; float n0 = Noise(wx * .13f, 60 + r.id, wz * .13f), n1 = Noise(wx * .16f, 40 + r.id, wz * .16f), fl = Floor(r, wx, wz);
                    if (r.shape == Shape.Lobes)
                    {
                        float side = -9, roof = -9; foreach (var l in r.lobes) { float dx = wx - r.pos.x - l.x, dz = wz - r.pos.z - l.y, q = Mathf.Sqrt(dx * dx + dz * dz) / l.z * (1 + .16f * n0); if (q > 1.5f) continue; side = Mathf.Max(side, (1 - q) * l.z); roof = Mathf.Max(roof, l.w * Mathf.Sqrt(Mathf.Max(0, 1 - q * q * .9f)) * (1 + .2f * n1)); }
                        Air(x, z, y0, y1, side, fl, r.pos.y + roof); continue;
                    }
                    { float q = q0 * (1 + (r.shape == Shape.Box ? .015f : .20f) * n0), c = r.h * (r.shape == Shape.Box ? 1 : Flooded ? Mathf.Min(1, 1.35f * Mathf.Sqrt(Mathf.Max(0, 1 - q * q * .9f))) : Mathf.Sqrt(Mathf.Max(0, 1 - q * q * .9f))) * (1 + (r.shape == Shape.Box ? .02f : Flooded ? .08f : .22f) * n1); Air(x, z, y0, y1, (1 - q) * B, fl, r.pos.y + c); }
                }
        }
        void Air(int x, int z, int y0, int y1, float side, float floor, float roof) { for (int y = y0; y <= y1; y++) { float wy = org.y + y * S, v = Mathf.Min(side, Mathf.Min(wy - floor, roof - wy)); int i = x + nx * (y + ny * z); if (v > f[i]) f[i] = v; } }
        /// Podloga komory razem z podwyzszeniami i misami jezior
        float Floor(Room r, float wx, float wz)
        {
            float h = r.pos.y + Relief(r, wx, wz) * (r.shape == Shape.Box && r.step <= 0 ? .22f : .8f); foreach (var b in r.bumps)
            {
                if (b.kind == BumpKind.Lake) { float q = b.Q(wx, wz) * (1 + .18f * Noise(wx * .11f, 90 + r.id, wz * .11f)); if (q < 1.25f) h = Mathf.Lerp(h, Mathf.Min(h, r.pos.y - b.h), 1 - Smooth(.55f, 1.12f, q)); }
                else if (b.kind == BumpKind.Mesa) { float dx = wx - b.p.x, dz = wz - b.p.z, q = b.Q(wx, wz) * (1 + .16f * Noise(wx * .2f, 95, wz * .2f)); if (q > 2.2f) continue; var u = To(b.p, r.pos); float s = (dx * u.x + dz * u.z) / Mathf.Max(.01f, Mathf.Sqrt(dx * dx + dz * dz)); h += b.h * (1 - Smooth(.82f, Mathf.Lerp(1.04f, 1.95f, Smooth(.35f, .85f, s)), q)); } // lagodny podjazd od strony srodka, reszta to skarpa
            }
            return h;
        }
        /// Filar do stropu albo niska skala-oslona
        void Solid(Room r, Bump b)
        {
            if (b.kind != BumpKind.Pillar && b.kind != BumpKind.Rock) return; bool tall = b.kind == BumpKind.Pillar; int x0, x1, y0, y1, z0, z1; float m = b.a * (tall ? 2.3f : 1.5f) + 1; Range(new Vector3(b.p.x - m, r.pos.y - 9, b.p.z - m), new Vector3(b.p.x + m, r.pos.y + (tall ? r.h * 1.4f : b.h + 2), b.p.z + m), out x0, out x1, out y0, out y1, out z0, out z1);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    float wx = org.x + x * S, wz = org.z + z * S, q = b.Q(wx, wz); if (q > 2.4f) continue; float top = r.pos.y + b.h * (1 - .45f * q * q) + .5f * Noise(wx * .5f, 7, wz * .5f);
                    for (int y = y0; y <= y1; y++) { float wy = org.y + y * S, k = Mathf.Clamp01((wy - r.pos.y) / r.h), fl = tall ? 1 + .55f * Mathf.Pow(Mathf.Abs(2 * k - .9f), 3) : 1.12f - .25f * Mathf.Clamp01((wy - r.pos.y) / b.h), s = b.box ? (q - 1) * b.b : (q - fl * (1 + .18f * Noise(wx * .3f, wy * .22f, wz * .3f))) * b.b; if (!tall) s = Mathf.Max(s, wy - top); int i = x + nx * (y + ny * z); if (s < f[i]) f[i] = s; }
                }
        }
        /// Pierwsze pewne miejsce na brzegu rozpadliny, liczac od srodka
        Vector3 Brink(Vector3 mid, Vector3 d, float half) { Vector3 g, u; for (float s = half - .8f; s < half + 3; s += .2f) { var p = mid + d * s + Vector3.up * 1.4f; if (Ground(p, out g) && Mathf.Abs(g.y - mid.y) < .9f && Ground(p + d * .5f, out u) && Mathf.Abs(u.y - g.y) < .35f && Ground(p + d * 1.1f, out u) && Mathf.Abs(u.y - g.y) < .6f) return g + d * .25f; } return mid + d * (half + 1); }
        const float Trench = 17;
        /// Miejsce na przeszkode w tunelu: rozpadlina w poprzek przejscia albo pionowy prog
        void Notch(Tunnel t)
        {
            int k = 0; for (int i = 1; i < t.pts.Count - 1; i++) if (D2(t.pts[i], t.mid) < D2(t.pts[k], t.mid)) k = i; var d = To(t.pts[Mathf.Max(0, k - 2)], t.pts[Mathf.Min(t.pts.Count - 1, k + 2)]); var s = new Vector3(-d.z, 0, d.x); Vector3 g;
            if (Ledge(t.bar))
            {
                float top = t.b.pos.y - t.mid.y; for (float y = 0; y <= top; y += 2) Clear(new List<Vector3> { t.mid - d * (t.bar == Bar.Spring ? 4 : 2) + Vector3.up * y, t.mid + Vector3.up * y }, t.bar == Bar.Spring ? 2.5f : Mathf.Min(2.1f, t.width * .5f), 3.6f, .02f); if (!March(t.mid - d + Vector3.up * 1.1f, d, 8, out g)) return; var foot = g; bool ok = false; for (float o = .5f; o < 2.2f && !ok; o += .25f) if (Ground(foot - d * o + Vector3.up * .5f, out g) && Mathf.Abs(g.y - t.mid.y) < .9f) { t.p0 = g; ok = true; } if (!ok) return; for (float o = 1.1f; o < 5; o += .3f) if (Ground(new Vector3(t.p0.x, t.b.pos.y + 1.6f, t.p0.z) + d * o, out g) && Mathf.Abs(g.y - t.b.pos.y) < 1) { t.p1 = g + d * .3f; return; } return;
            }
            if (!Pit(t.bar)) { t.p0 = t.mid - d; t.p1 = t.mid + d; return; }
            float half = Half(t.bar), Trench = t.bar == Bar.Raft ? t.mid.y - waterline + 4.5f : Cave.Trench; float wide = t.width * .5f + (t.bar == Bar.Raft ? 3.6f : 2.2f); int x0, x1, y0, y1, z0, z1; float m = half + wide; Range(t.mid - new Vector3(m, Trench + 1, m), t.mid + new Vector3(m, 11, m), out x0, out x1, out y0, out y1, out z0, out z1);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++)
                    {
                        float wx = org.x + x * S, wy = org.y + y * S, wz = org.z + z * S, u = (wx - t.mid.x) * d.x + (wz - t.mid.z) * d.z, w = (wx - t.mid.x) * s.x + (wz - t.mid.z) * s.z, hh = wy - t.mid.y, n = .7f * Noise(wx * .3f, wy * .2f, wz * .3f), e = hh > 0 ? half + 1.2f - hh * .1f : half - .9f * Mathf.Clamp01(-hh / Trench) * 2, top = t.bar == Bar.Raft ? 6 : 9.5f, v = Mathf.Min(Mathf.Min(e - Mathf.Abs(u) + n * (hh < -1 ? 1 : 0), wide - Mathf.Abs(w) + n), Mathf.Min(hh + Trench + 2 * n, top - hh + n)); int i = x + nx * (y + ny * z); if (v > f[i]) f[i] = v;
                    }
            t.p0 = Brink(t.mid, -d, half); t.p1 = Brink(t.mid, d, half);
        }
        /// Skalna grobla pod sciezka. arch = naturalny luk (cienki na srodku), inaczej nasyp do samego dna
        void Ridge(List<Vector3> pts, float hw, Tunnel arch)
        {
            Vector3 mn = Vector3.one * 1e9f, mx = -mn; foreach (var p in pts) { mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); } int x0, x1, y0, y1, z0, z1; float low = arch != null ? mn.y - 7 : mn.y - 34, m = hw + (arch != null ? 3 : 11); Range(new Vector3(mn.x - m, low, mn.z - m), new Vector3(mx.x + m, mx.y + 1.5f, mx.z + m), out x0, out x1, out y0, out y1, out z0, out z1); float n = Mathf.Max(1, pts.Count - 1);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    float wx = org.x + x * S, wz = org.z + z * S, best = 1e9f, D = 0, along = 0, t; var p = new Vector3(wx, 0, wz); for (int k = 1; k < pts.Count; k++) { float d = SegD(p, pts[k - 1], pts[k], out t); if (d < best) { best = d; D = Mathf.Lerp(pts[k - 1].y, pts[k].y, t); along = k - 1 + t; } } if (best > m) continue; D += .14f * Noise(wx * .5f, 3, wz * .5f);
                    float g = 1; if (arch != null) { float a = Mathf.InverseLerp(arch.from - 1, arch.to + 1, along); g = 1.5f + 5 * Mathf.Pow(Mathf.Abs(2 * a - 1), 2.2f); } float wob = .45f * Noise(wx * .28f, 8, wz * .28f);
                    for (int y = y0; y <= y1; y++) { float hh = D - (org.y + y * S), s = Mathf.Max(best - hw - wob - (arch != null ? 0 : Mathf.Max(0, hh) * .30f), -hh); if (arch != null) s = Mathf.Max(s, hh - g); int i = x + nx * (y + ny * z); if (s < f[i]) f[i] = s; }
                }
        }
        /// Powietrze nad sciezka. W szczelinie sciany schodza sie ku gorze.
        void Clear(Tunnel t, float hw, float height) { Clear(t.pts, hw, height, t.way == Way.Bridge ? -.5f : .02f, t); }
        /// Przekroj: Rusty prostokat, Fungal okragla rura z pierscieniami, Flooded szeroka plaska szczelina z polkami
        void Clear(List<Vector3> pts, float hw0, float height0, float lift, Tunnel slim = null)
        {
            for (int k = 1; k < pts.Count; k++)
            {
                Vector3 a = pts[k - 1], b = pts[k]; int x0, x1, y0, y1, z0, z1; float m = hw0 + 2, hw = hw0, height = height0; Range(Vector3.Min(a, b) - new Vector3(m, 1.6f, m), Vector3.Max(a, b) + new Vector3(m, height0 + 1.6f, m), out x0, out x1, out y0, out y1, out z0, out z1);
                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                    {
                        float wx = org.x + x * S, wz = org.z + z * S, t, d = SegD(new Vector3(wx, 0, wz), a, b, out t); if (d > m) continue; float sq = 0; if (slim != null && slim.tight) { sq = slim.Sq(k - 1 + t); hw = Mathf.Lerp(hw0, Mathf.Min(hw0, 1.32f), sq); height = Mathf.Lerp(height0, Mathf.Min(height0, 2.75f), sq); } float D = Mathf.Lerp(a.y, b.y, t) + lift + (lift > 0 ? .14f * Noise(wx * .5f, 3, wz * .5f) : 0);
                        for (int y = y0; y <= y1; y++) { float wy = org.y + y * S, hh = wy - D, w = hw, v; if (slim != null && Fungal && slim.way == Way.Gorge) { float mid = height * .42f, u = hh > mid ? (hh - mid) / (height - mid) : (mid - hh) / mid * .55f; w = hw * (1 + (height0 > 4 ? .09f * (1 - sq) * Mathf.Sin((k - 1 + t) * 1.25f) : 0)) * Mathf.Sqrt(Mathf.Max(0, 1 - u * u * .92f)); v = Mathf.Min(w - d, Mathf.Min(hh, height - hh)); } else if (slim != null && Rusty && slim.way == Way.Gorge && slim.a != station && slim.b != station) v = Mathf.Min(Mathf.Min(w - d, hh), height - hh); else { w += (height0 > 4 ? .5f * (1 - .75f * sq) : .2f) * Noise(wx * .2f, wy * .16f, wz * .2f); v = Mathf.Min(Mathf.Min(w - d, hh), height * (1.05f - .2f * d / hw) - hh); } int i = x + nx * (y + ny * z); if (v > f[i]) f[i] = v; }
                    }
            }
        }
        void Stone(Vector4 q)
        {
            int x0, x1, y0, y1, z0, z1; float m = q.w * 2.2f; Range(new Vector3(q.x - m, floorMin - 30, q.z - m), new Vector3(q.x + m, q.y + 1.5f, q.z + m), out x0, out x1, out y0, out y1, out z0, out z1);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) { float wx = org.x + x * S, wy = org.y + y * S, wz = org.z + z * S, hh = q.y - wy, d = D2(new Vector3(wx, 0, wz), new Vector3(q.x, 0, q.z)), s = Mathf.Max(d - q.w * (1 + .16f * Noise(wx * .4f, wy * .15f, wz * .4f) + Mathf.Min(.8f, Mathf.Max(0, hh) * .03f)), -hh); int i = x + nx * (y + ny * z); if (s < f[i]) f[i] = s; }
        }
        /// Szuka brzegow przepasci pod mostem i zapamietuje, gdzie go zaczepic
        void Span(Tunnel t) { t.p0 = Shore(t.a.pos, t.b.pos); t.p1 = Shore(t.b.pos, t.a.pos); }
        Vector3 Shore(Vector3 a, Vector3 b)
        {
            var u = To(a, b); Vector3 g, last; if (!Ground(a + Vector3.up * 2, out last)) last = a; float L = D2(a, b) * .62f; for (float s = .5f; s < L; s += .4f) { if (!Smoothly(new Vector3(a.x, last.y + 1.3f, a.z) + u * s, Vector3.down, 2.6f, out g) || Mathf.Abs(g.y - last.y) > .85f || Flooded && g.y < a.y - 1) break; last = g; } return last - u * .55f;
        }

        void Range(Vector3 a, Vector3 b, out int x0, out int x1, out int y0, out int y1, out int z0, out int z1)
        {
            x0 = Mathf.Clamp(Mathf.FloorToInt((a.x - org.x) / S), 1, nx - 2); x1 = Mathf.Clamp(Mathf.CeilToInt((b.x - org.x) / S), 1, nx - 2);
            y0 = Mathf.Clamp(Mathf.FloorToInt((a.y - org.y) / S), 1, ny - 2); y1 = Mathf.Clamp(Mathf.CeilToInt((b.y - org.y) / S), 1, ny - 2);
            z0 = Mathf.Clamp(Mathf.FloorToInt((a.z - org.z) / S), 1, nz - 2); z1 = Mathf.Clamp(Mathf.CeilToInt((b.z - org.z) / S), 1, nz - 2);
        }
        /// Sciany i strop z wystajacych bryl: srodek bryly wychodzi ze sciany, miedzy brylami zostaja szczeliny.
        /// Podloga zostaje rowna, zeby dobrze sie chodzilo.
        void Crags()
        {
            int sy = nx, sz = nx * ny; var at = new List<int>(150000); var add = new List<float>(150000);
            for (int z = 1; z < nz - 1; z++) for (int y = 1; y < ny - 1; y++) for (int x = 1; x < nx - 1; x++)
                    {
                        int i = x + nx * (y + ny * z); float v = f[i]; if (v < -1.8f || v > 1.8f) continue;
                        float gx = f[i + 1] - f[i - 1], gy = f[i + sy] - f[i - sy], gz = f[i + sz] - f[i - sz], l = Mathf.Sqrt(gx * gx + gy * gy + gz * gz); if (l < 1e-3f) continue;
                        float wall = Mathf.Clamp01((.72f - gy / l) / .4f); if (wall < .03f) continue; var p = new Vector3(org.x + x * S, org.y + y * S, org.z + z * S);
                        Room r; int k = CutAt(p, out r); if (cuts[k].bulge == 0) { at.Add(i); add.Add(wall * .10f * Noise(p.x * .35f, p.y * .5f, p.z * .35f)); continue; } if (Flooded) { at.Add(i); add.Add(wall * cuts[k].bulge * (.85f * Shelf(p) + .4f * Noise(p.x * .16f, 7, p.z * .16f))); continue; } float big = r == null ? 1.35f : r.open ? 1 : .8f, a = cuts[k].bulge * (r == null ? 1.5f : r.open ? .8f : .7f); at.Add(i); if (Fungal) { float m = Mathf.Min(1, Lump(k, p, big)); add.Add(wall * a * (m * m - .55f)); } else add.Add(wall * Mathf.Max(-.40f * a, a * (Lump(k, p, big) - .50f) + .22f * Noise(p.x * .8f, p.y * .95f, p.z * .8f + 30)));
                    }
            for (int k = 0; k < at.Count; k++) f[at[k]] += add[k];
        }
        /// Numer poziomej warstwy skaly (Flooded). Warstwy lekko faluja.
        static float Strata(Vector3 p) { return p.y / 1.9f + .55f * Noise(p.x * .03f, 3, p.z * .03f); }
        /// Jak bardzo dana warstwa wystaje: co druga polka jest cofnieta
        float Shelf(Vector3 p) { float s = Strata(p); int i = Mathf.FloorToInt(s); return .55f * Hash(i, 71, seed % 89) + ((i & 1) == 0 ? .5f : -.5f); }
        /// Odleglosc od srodka najblizszej bryly (0 srodek, ok. 1 szczelina)
        float Lump(int cut, Vector3 p, float big)
        {
            var t = cuts[cut]; float s = t.lump * big; p = t.iq * p; p = new Vector3(p.x / (t.scale.x * s), p.y / (Mathf.Lerp(1, t.scale.y, .7f) * s), p.z / (t.scale.z * s)); int i = Mathf.FloorToInt(p.x), j = Mathf.FloorToInt(p.y), k = Mathf.FloorToInt(p.z); float m = 9;
            for (int z = k - 1; z <= k + 1; z++) for (int y = j - 1; y <= j + 1; y++) for (int x = i - 1; x <= i + 1; x++) { float dx = x + .5f + .42f * Hash(x * 3 + cut * 577, y * 3, z * 3) - p.x, dy = y + .5f + .42f * Hash(x * 3, y * 3 + 1, z * 3) - p.y, dz = z + .5f + .42f * Hash(x * 3, y * 3, z * 3 + 1) - p.z, d = dx * dx + dy * dy + dz * dz; if (d < m) m = d; }
            return Mathf.Sqrt(m) * 1.15f;
        }

        // ---------- ukryte komory ----------
        void Secrets()
        {
            int want = Ri(3, 6);
            for (int tr = 0; tr < 900 && secrets.Count < want; tr++)
            {
                Vector3 from, g, a, n; float an = Rf(0, 6.283f); var d = new Vector3(Mathf.Cos(an), 0, Mathf.Sin(an));
                if (Chance(.7f)) { var h = rooms[Ri(0, rooms.Count)]; if (h == station || h == vault || h == exit) continue; from = h.pos; }
                else { var t = tunnels[Ri(0, tunnels.Count)]; if (t.way != Way.Gorge || t.tight || t.pts.Count < 9) continue; from = t.pts[Ri(4, t.pts.Count - 4)]; }
                if (!Ground(from + Vector3.up * 1.6f, out g) || !March(g + Vector3.up * 1.3f, d, 16, out a) || !Ground(a - d * 1.1f, out g)) continue;
                if (Mathf.Abs(g.y + 1.3f - a.y) > 1.6f || g.y < waterline + .5f) continue; n = Normal(a); if (Vector3.Dot(n, d) > -.8f || D2(a, station.pos) < 22) continue;
                bool near = true; for (float u = .8f; u < 4 && near; u += .5f) { Vector3 f0; if (!Ground(a - d * u, out f0) || Mathf.Abs(f0.y - g.y) > 1.1f) near = false; } if (!near) continue; // przed sciana musi byc rowna podloga, nie dziura
                bool far = true; foreach (var s in secrets) if (D2(s.wall, a) < 26) far = false; if (!far) continue;
                float r = Rf(3.3f, 5.3f), H = Rf(3.6f, 4.8f); var c = new Vector3(a.x, g.y, a.z) + d * (2.2f + r * 1.2f); if (!Rock(c, r * 1.2f + 1.5f, H * 1.15f + 1.4f) || NearRail(c, r + 6)) continue;
                var room = new Room { id = 900 + secrets.Count, kind = RoomKind.Small, cut = (RockCut)Ri(0, 3), pos = c, rx = r, rz = r * Rf(.82f, 1.1f), h = H, name = "Hidden room", tint = new Color(.8f, .78f, .8f), wet = Rf(0, .6f), moss = Rf(0, .6f) }; Dome(room);
                var q = new Secret { room = room, wall = new Vector3(a.x, g.y, a.z), dir = d, loot = Ri(0, 100), sign = rnd.NextDouble() < .55 };
                // korytarzyk od srodka tak, zeby do wysadzenia zostalo niecale 2 m skaly
                Clear(new List<Vector3> { c, q.wall + d * 4.2f }, 1.2f, 3, .02f); q.way.Add(q.wall - d * 2); q.way.Add(c); secrets.Add(q);
            }
        }
        /// Czy w walcu jest sama skala?
        bool Rock(Vector3 c, float r, float h)
        {
            int x0 = Mathf.FloorToInt((c.x - r - org.x) / S), x1 = Mathf.CeilToInt((c.x + r - org.x) / S), y0 = Mathf.FloorToInt((c.y - 2.2f - org.y) / S), y1 = Mathf.CeilToInt((c.y + h - org.y) / S), z0 = Mathf.FloorToInt((c.z - r - org.z) / S), z1 = Mathf.CeilToInt((c.z + r - org.z) / S);
            if (x0 < 3 || y0 < 2 || z0 < 3 || x1 > nx - 4 || y1 > ny - 3 || z1 > nz - 4) return false;
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) { float dx = org.x + x * S - c.x, dz = org.z + z * S - c.z; if (dx * dx + dz * dz > r * r) continue; for (int y = y0; y <= y1; y++) if (f[x + nx * (y + ny * z)] > -.05f) return false; }
            return true;
        }
        public bool Hidden(Vector3 p) { foreach (var s in secrets) if (!s.open && D2(p, s.room.pos) < s.room.R * 1.35f && p.y > s.room.pos.y - 2 && p.y < s.room.pos.y + s.room.h * 1.3f) return true; return false; }

        // ---------- siatka (surface nets) ----------
        void Mesh()
        {
            cx = nx / C + 1; cz = nz / C + 1; chunks = new ChunkMesh[cx * cz]; vid = new int[f.Length]; Vertices(0, nx - 2, 0, ny - 2, 0, nz - 2);
            for (int q = 0; q < chunks.Length; q++) { chunks[q] = Build(q); if (chunks[q] != null) triangles += chunks[q].t.Count / 3; }
        }
        void Vertices(int x0, int x1, int y0, int y1, int z0, int z1)
        {
            int first = V.Count, sx = 1, sy = nx, sz = nx * ny; var off = new[] { 0, sx, sy, sx + sy, sz, sx + sz, sy + sz, sx + sy + sz };
            for (int z = z0; z <= z1; z++) for (int y = y0; y <= y1; y++)
                {
                    int i = x0 + nx * (y + ny * z) - 1; // cztery krawedzie wzdluz x przesuwane o komorke: polowa odczytow
                    int lo = (f[i + 1] > 0 ? 1 : 0) | (f[i + 1 + sy] > 0 ? 4 : 0) | (f[i + 1 + sz] > 0 ? 16 : 0) | (f[i + 1 + sy + sz] > 0 ? 64 : 0);
                    for (int x = x0; x <= x1; x++)
                    {
                        i++; vid[i] = 0; int hi = (f[i + 1] > 0 ? 1 : 0) | (f[i + 1 + sy] > 0 ? 4 : 0) | (f[i + 1 + sz] > 0 ? 16 : 0) | (f[i + 1 + sy + sz] > 0 ? 64 : 0), mask = lo | hi << 1; lo = hi; if (mask == 0 || mask == 255) continue;
                        float px = 0, py = 0, pz = 0; int n = 0;
                        for (int k = 0; k < 8; k++) for (int ax = 0; ax < 3; ax++)
                            {
                                int l = k | (1 << ax); if (l == k || ((mask >> k) & 1) == ((mask >> l) & 1)) continue; float a = f[i + off[k]], b = f[i + off[l]], t = a / (a - b);
                                px += (k & 1) + (ax == 0 ? t : 0); py += ((k >> 1) & 1) + (ax == 1 ? t : 0); pz += ((k >> 2) & 1) + (ax == 2 ? t : 0); n++;
                            }
                        var w = org + new Vector3(x + px / n, y + py / n, z + pz / n) * S; var no = Normal(w); V0.Add(w); N0.Add(no); VC.Add(Snap(ref w, no)); float ao = Mathf.Clamp01(Sample(w + no * .9f) / .75f) * .42f + Mathf.Clamp01(Sample(w + no * 2.2f) / 1.8f) * .33f + Mathf.Clamp01(Sample(w + no * 4.5f) / 3.2f) * .25f;
                        float mo; VL.Add(Look(w, out mo)); V.Add(w); VA.Add(new Vector2(ao, mo)); vid[i] = V.Count;
                    }
                }
            Relax(first, x0, x1, y0, y1, z0, z1);
        }
        /// Kolor, wilgoc i mech w danym miejscu: wyglad najblizszej komory plynnie przechodzi w wyglad tunelu
        Color32 Look(Vector3 p, out float moss)
        {
            float best = 0; Room b = null; foreach (var r in rooms) { if (p.y > r.pos.y + (r.open ? 6 : r.h + 3) || p.y < r.pos.y - (r.open ? 20 : 11)) continue; float q = r.Q(p.x, p.z); q *= q; if (q > 2.9f) continue; float k = (1 - Smooth(1.05f, 2.8f, q)) * (r.open ? 1 - Smooth(9, 20, r.pos.y - p.y) : 1); if (k > best) { best = k; b = r; } }
            foreach (var s in secrets) { float d = D2(p, s.room.pos) / s.room.R; if (d < 1.35f && Mathf.Abs(p.y - s.room.pos.y) < 7) { best = 1; b = s.room; } } foreach (var s in shafts) if (D2(p, s.room.pos) < s.room.R * 1.35f && p.y < s.host.pos.y - 3.5f) { best = 1; b = s.room; }
            float n = Noise(p.x * .05f + 9, p.y * .07f, p.z * .05f + 4), wet = Mathf.Clamp01(.25f + n * .5f) * (spec.type == CaveType.FloodedShaft ? 1 : .5f); moss = Mathf.Clamp01(.2f - n * .7f) * (spec.type == CaveType.FungalHollow ? 1 : .4f); var c = new Color(.95f, .95f, .96f);
            if (b != null) { c = Color.Lerp(c, b.tint, best); wet = Mathf.Lerp(wet, b.wet, best); moss = Mathf.Lerp(moss, b.moss, best); }
            // sadza dookola wybuchu
            foreach (var h in holes) { float r = h.w / .8f, d = (p - new Vector3(h.x, h.y, h.z)).magnitude / r; if (d > 1.6f) continue; float k = Mathf.Clamp01(1 - Smooth(.85f, 1.55f, d) + n * .35f) * .72f; c *= 1 - k; moss *= 1 - k; }
            return new Color(c.r * .5f, c.g * .5f, c.b * .5f, wet);
        }
        ChunkMesh Build(int q)
        {
            int x0 = Mathf.Max(1, (q % cx) * C), x1 = Mathf.Min(nx - 2, (q % cx) * C + C - 1), z0 = Mathf.Max(1, (q / cx) * C), z1 = Mathf.Min(nz - 2, (q / cx) * C + C - 1), sx = 1, sy = nx, sz = nx * ny; ChunkMesh c = null; var map = new Dictionary<long, int>(); var p = new int[4];
            for (int z = z0; z <= z1; z++) for (int y = 1; y < ny - 1; y++) for (int x = x0; x <= x1; x++)
                    {
                        int i = x + nx * (y + ny * z); if (vid[i] == 0) continue; bool a = f[i] > 0;
                        for (int ax = 0; ax < 3; ax++)
                        {
                            int st = ax == 0 ? sx : ax == 1 ? sy : sz, u = ax == 0 ? sy : sx, v = ax == 2 ? sy : sz; if (a == f[i + st] > 0) continue; if (c == null) c = new ChunkMesh { id = q };
                            p[0] = vid[i - u - v] - 1; p[1] = vid[i - v] - 1; p[2] = vid[i] - 1; p[3] = vid[i - u] - 1; if (p[0] < 0 || p[1] < 0 || p[3] < 0) continue;
                            // kolejnosc rogow wynika z osi, wiec siatka jest szczelna takze na zakladkach
                            bool turn = a != (ax == 1); int k1 = turn ? 3 : 1, k3 = turn ? 1 : 3;
                            if (Diag(p)) { Tri(c, map, p[0], p[k1], p[2]); Tri(c, map, p[0], p[2], p[k3]); } else { Tri(c, map, p[0], p[k1], p[k3]); Tri(c, map, p[k1], p[2], p[k3]); }
                        }
                    }
            return c;
        }

        // ---------- dynamit ----------
        /// Wybija dziure w skale i zwraca kawalki siatki do podmiany. Ten sam punkt daje u kazdego gracza te sama dziure.
        public List<int> Blast(Vector3 p, float r, float floor)
        {
            int x0, x1, y0, y1, z0, z1; var m = Vector3.one * (r * 1.25f + 1); Range(p - m, p + m, out x0, out x1, out y0, out y1, out z0, out z1);
            for (int z = z0; z <= z1; z++) for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                    {
                        var w = org + new Vector3(x, y, z) * S; float d = (w - p).magnitude, flat = D2(w, p), v = r * (1 + .2f * Noise(w.x * .5f, w.y * .5f, w.z * .5f)) - d;
                        v = Mathf.Min(v, w.y - floor + .5f * Mathf.Exp(-flat * flat * .45f)); int i = x + nx * (y + ny * z); if (v > f[i]) f[i] = v;
                    }
            // wybuch przy ukrytej komorze zawsze robi wygodne przejscie do srodka
            foreach (var s in secrets) if (!s.open && D2(s.wall, p) < r + .4f && Mathf.Abs(s.wall.y - p.y) < 4)
                {
                    Clear(new List<Vector3> { s.wall - s.dir * 1.2f, s.room.pos }, 1.25f, 2.9f, .02f); int a0, a1, b0, b1, c0, c1; var e = new Vector3(3, 3, 3); Range(Vector3.Min(s.wall, s.room.pos) - e, Vector3.Max(s.wall, s.room.pos) + e + Vector3.up, out a0, out a1, out b0, out b1, out c0, out c1);
                    x0 = Mathf.Min(x0, a0); x1 = Mathf.Max(x1, a1); y0 = Mathf.Min(y0, b0); y1 = Mathf.Max(y1, b1); z0 = Mathf.Min(z0, c0); z1 = Mathf.Max(z1, c1);
                }
            holes.Add(new Vector4(p.x, p.y, p.z, r * .8f)); const int far = 5; x0 = Mathf.Max(1, x0 - far); y0 = Mathf.Max(1, y0 - far); z0 = Mathf.Max(1, z0 - far); x1 = Mathf.Min(nx - 2, x1 + far); y1 = Mathf.Min(ny - 2, y1 + far); z1 = Mathf.Min(nz - 2, z1 + far);
            var pad = Vector3.one * 2.5f; Forget(org + new Vector3(x0, y0, z0) * S + pad, org + new Vector3(x1, y1, z1) * S - pad); Vertices(Mathf.Max(0, x0 - 2), Mathf.Min(nx - 2, x1 + 1), Mathf.Max(0, y0 - 2), Mathf.Min(ny - 2, y1 + 1), Mathf.Max(0, z0 - 2), Mathf.Min(nz - 2, z1 + 1));
            var o = new List<int>(); for (int b = Mathf.Max(0, z0 - 2) / C; b <= (z1 + 2) / C && b < cz; b++) for (int a = Mathf.Max(0, x0 - 2) / C; a <= (x1 + 2) / C && a < cx; a++) { int q = a + cx * b; chunks[q] = Build(q); o.Add(q); }
            return o;
        }
        /// Czy wybuch przebil sie juz do ukrytej komory?
        public bool Pierced(Secret s) { for (int k = -1; k <= 1; k++) { var side = new Vector3(-s.dir.z, 0, s.dir.x) * k * .8f; bool ok = true; for (float t = -1.2f; t < 6; t += .35f) if (Sample(s.wall + side + s.dir * t + Vector3.up * 1.1f) <= .15f) { ok = false; break; } if (ok) return true; } return false; }

        int Key(Vector3 n) { return Mathf.RoundToInt((n.x - org.x) / .8f) + 1000 * Mathf.RoundToInt((n.z - org.z) / .8f) + 1000000 * Mathf.RoundToInt((n.y - org.y) / 3); }
        void Cross(Vector3 to, Queue<Vector3> q, HashSet<int> seen) { Vector3 g; if (Smoothly(to + Vector3.up, Vector3.down, 3, out g) && seen.Add(Key(g + Vector3.up) + 500000000)) q.Enqueue(g); }
        /// Czy na calej dlugosci mostu jest miejsce dla gracza i czy nie jest za stromy
        public bool Clearly(Tunnel t) { float L = (t.p1 - t.p0).magnitude; if (L < 1.5f || L > 40 || Mathf.Abs(t.p1.y - t.p0.y) > L * .45f) return false; for (float k = .06f; k < .95f; k += .7f / L) { var p = t.Deck(k); if (Sample(p + Vector3.up * .9f) <= .1f || Sample(p + Vector3.up * 1.9f) <= .05f) return false; } return true; }
        /// Obchodzi cala jaskinie krokami gracza i sprawdza, czy da sie wejsc do kazdej komory
        public bool Walkable() { foreach (var t in tunnels) if (t.way == Way.Bridge && !Clearly(t)) { fault = "most " + t.a.Name + "-" + t.b.Name; return false; } foreach (var t in tunnels) if (Ledge(t.bar) || Pit(t.bar)) foreach (var e in new[] { t.p0, t.p1 }) { Vector3 u; if (!Ground(e + Vector3.up, out u) || Mathf.Abs(u.y - e.y) > .7f) { fault = "krzywy brzeg " + t.bar; return false; } } var a = new HashSet<Room>(); Walk(a); foreach (var r in rooms) if (!a.Contains(r)) { fault = "brak drogi do " + r.kind + " " + r.id + (r.pocket ? " schowek " + tunnels.Find(t => t.b == r).bar : "") + (r.open ? " wyspa" : ""); return false; } return true; }
        public List<Vector3> Walk(HashSet<Room> reach)
        {
            var q = new Queue<Vector3>(); var o = new List<Vector3>(); var seen = new HashSet<int>(); Vector3 g; if (!Ground(station.pos + Vector3.up * 2, out g)) return o; q.Enqueue(g);
            while (q.Count > 0)
            {
                var p = q.Dequeue(); o.Add(p); foreach (var t in tunnels) if (t.way == Way.Bridge || Pit(t.bar) || Ledge(t.bar)) { if ((p - t.p0).sqrMagnitude < 2.6f) Cross(t.p1, q, seen); else if ((p - t.p1).sqrMagnitude < 2.6f) Cross(t.p0, q, seen); }
                foreach (var r in rooms) if (Mathf.Abs(p.x - r.pos.x) < 2.6f && Mathf.Abs(p.z - r.pos.z) < 2.6f && Mathf.Abs(p.y - r.pos.y) < 3.4f) reach.Add(r);
                foreach (var s in secrets) if (Mathf.Abs(p.x - s.room.pos.x) < 1.5f && Mathf.Abs(p.z - s.room.pos.z) < 1.5f && Mathf.Abs(p.y - s.room.pos.y) < 2.5f) reach.Add(s.room);
                for (int k = 0; k < 4; k++)
                {
                    var n = p + new Vector3(k == 0 ? .8f : k == 1 ? -.8f : 0, 1, k == 2 ? .8f : k == 3 ? -.8f : 0); int key = Key(n); if (seen.Contains(key)) continue;
                    Vector3 h; if (Sample(n) <= 0 || !Smoothly(n, Vector3.down, 2.2f, out h) || h.y - p.y > .75f || Sample(h + Vector3.up * 1.75f) <= 0) continue; seen.Add(key); q.Enqueue(h);
                }
            }
            return o;
        }

        // ---------- pytania o teren ----------
        public float Sample(Vector3 p)
        {
            float x = (p.x - org.x) / S, y = (p.y - org.y) / S, z = (p.z - org.z) / S; int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y), k = Mathf.FloorToInt(z); if (i < 0 || j < 0 || k < 0 || i >= nx - 1 || j >= ny - 1 || k >= nz - 1) return -2;
            x -= i; y -= j; z -= k; int o = i + nx * (j + ny * k), a = nx, b = nx * ny;
            float p0 = (f[o] * (1 - x) + f[o + 1] * x) * (1 - y) + (f[o + a] * (1 - x) + f[o + a + 1] * x) * y, p1 = (f[o + b] * (1 - x) + f[o + b + 1] * x) * (1 - y) + (f[o + a + b] * (1 - x) + f[o + a + b + 1] * x) * y; return p0 * (1 - z) + p1 * z;
        }
        public bool Ground(Vector3 p, out Vector3 hit) { return March(p, Vector3.down, 14, out hit); }
        public bool Ceiling(Vector3 p, out Vector3 hit) { return March(p, Vector3.up, 45, out hit); }
        public bool March(Vector3 p, Vector3 dir, float max, out Vector3 hit) { return Smoothly(p, dir, max, out hit) && Flatten(ref hit, dir); }
        bool Smoothly(Vector3 p, Vector3 dir, float max, out Vector3 hit)
        {
            hit = p; if (Sample(p) <= 0) return false;
            for (float t = 0; t < max; t += .3f)
            {
                if (Sample(p + dir * t) > 0) continue; float a = t - .3f, b = t;
                for (int i = 0; i < 6; i++) { float m = (a + b) * .5f; if (Sample(p + dir * m) <= 0) b = m; else a = m; }
                hit = p + dir * a; return true;
            }
            return false;
        }
        public Vector3 Normal(Vector3 p, float e = .7f)
        {
            var n = new Vector3(Sample(p + Vector3.right * e) - Sample(p - Vector3.right * e), Sample(p + Vector3.up * e) - Sample(p - Vector3.up * e), Sample(p + Vector3.forward * e) - Sample(p - Vector3.forward * e)); return n.sqrMagnitude < 1e-6f ? Vector3.up : n.normalized;
        }
        /// Losowy punkt na podlodze komory; e: 0 = srodek, 1 = przy scianie
        public bool Spot(Room r, float e0, float e1, out Vector3 p)
        {
            for (int i = 0; i < 16; i++) { float a = Rf(0, 6.283f), q = Rf(e0, e1); if (!r.open && r.R > 12) q = Mathf.Sqrt(Mathf.Lerp(e0 * e0, e1 * e1, (q - e0) / Mathf.Max(.01f, e1 - e0))); if (Ground(r.At(a, q) + Vector3.up * 3.6f, out p) && Mathf.Abs(p.y - r.pos.y) < 3.6f && p.y > waterline + .15f) return true; }
            p = r.pos; return false;
        }
        /// Punkt na brzegu wyspy w danym kierunku
        public Vector3 Edge(Room r, Vector3 d) { return Shore(r.pos, r.pos + d * r.R * 2.8f) + d * .5f; }
        public static float Near(Vector3 p, Vector3 a, Vector3 b, out float t) { return SegD(p, a, b, out t); }
        public static Vector3 Way2(Vector3 a, Vector3 b) { return To(a, b); }
        /// Odleglosc od krawedzi najblizszego przejscia (ujemna = na sciezce)
        public float PathDist(Vector3 p) { float m = 1e9f, t; foreach (var e in tunnels) for (int i = 1; i < e.pts.Count; i++) if (Mathf.Abs(e.pts[i].y - p.y) < 6) m = Mathf.Min(m, SegD(p, e.pts[i - 1], e.pts[i], out t) - e.width * .5f); return m; }
        public Room RoomAt(Vector3 p)
        {
            foreach (var r in rooms) { if (r.Q(p.x, p.z) < 1.05f && p.y > r.pos.y - (r.open ? 3 : 9) && p.y < r.pos.y + r.h + 2) return r; }
            foreach (var s in secrets) if (D2(s.room.pos, p) < s.room.R * 1.2f && Mathf.Abs(p.y - s.room.pos.y) < 6) return s.room; return null;
        }
        public Tunnel TunnelAt(Vector3 p, out float along)
        {
            Tunnel b = null; float bd = 5, k; along = 0;
            foreach (var e in tunnels) for (int i = 1; i < e.pts.Count; i++) if (Mathf.Abs(e.pts[i].y - p.y) < 5) { float d = SegD(p, e.pts[i - 1], e.pts[i], out k); if (d < bd) { bd = d; b = e; along = (i - 1 + k) / (e.pts.Count - 1); } }
            return b;
        }
        /// Obrys komory z gory (do mapy): od zewnatrz szuka pierwszego miejsca z powietrzem, wiec kolumny w srodku nie przeszkadzaja
        public List<Vector2> Outline(Room r, int rays)
        {
            Vector3 c; if (!Ground(r.pos + Vector3.up * 2, out c)) c = r.pos; if (r.open) { var e = new List<Vector2>(); for (int i = 0; i < rays; i++) { float a = i * 6.283f / rays; var q = Shore(c, c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r.R * 2.6f); q += new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * .55f; e.Add(new Vector2(q.x, q.z)); } return e; }
            c += Vector3.up * 1.7f; var L = new float[rays]; var A = new float[rays];
            for (int i = 0; i < rays; i++)
            {
                A[i] = (i + .30f * Hash(r.id, i, seed)) * 6.283f / rays; var d = new Vector3(Mathf.Cos(A[i]), 0, Mathf.Sin(A[i])); float want = r.Ext(d); L[i] = want;
                for (float t = want * 1.4f; t > want * .5f; t -= .4f) { var p = c + d * t; float g = Floor(r, p.x, p.z) + 1.5f; if (Sample(new Vector3(p.x, g, p.z)) > 0) { L[i] = t; break; } }
            }
            // wylot tunelu to nie nisza: pojedynczy dlugi promien skraca sie do sasiadow
            var o = new List<Vector2>(); for (int i = 0; i < rays; i++) { float a = L[(i + rays - 1) % rays], b = L[(i + 1) % rays], l = Mathf.Min(L[i], Mathf.Max(a, b) * (r.R > 12 ? 1.3f : 1.12f)); o.Add(new Vector2(r.pos.x + Mathf.Cos(A[i]) * l, r.pos.z + Mathf.Sin(A[i]) * l)); }
            return o;
        }
    }
}
