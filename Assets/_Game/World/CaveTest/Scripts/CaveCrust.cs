// Fourth part of the generator: life on the walls. The big flat facets are broken into layers, blocks and cracks,
// thin veins run around a room at one height, and stones that came down lie at the foot of the wall.
//
// The rock itself does not change: the pieces only stick out a little from it (a hand's width where a miner can touch
// them, more above the head). They are for the eye, so passages, ground and collisions stay exactly as they were.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    public partial class Cave
    {
        /// How the rock breaks: thickness of a layer, length of a block, how far it sticks out, how much more its upper side stands out (a ledge), slant of the joints
        struct Grain { public float layer, length, lift, shelf, slant, vein; public bool lumps; }
        /// How far a piece may stick out where a miner walks by
        const float Out = .15f, Root = .28f;

        Grain GrainOf(int cut)
        {
            if (Fungal) return new Grain { layer = 1.3f, length = 1.3f, lift = .24f, shelf = .6f, lumps = true, vein = 0 };
            if (Flooded) return cut == 4 ? new Grain { layer = 1.7f, length = 3.2f, lift = .05f, shelf = .6f, slant = .01f, vein = 0 } : new Grain { layer = .62f, length = 2.6f, lift = .42f, shelf = .6f, slant = .10f, vein = .16f };
            if (cut == 2 || cut == 4) return new Grain { layer = 2.1f, length = .75f, lift = .32f, shelf = .6f, slant = .14f, vein = .10f }; // standing splinters
            return new Grain { layer = cut == 1 ? .70f : 1.0f, length = cut == 1 ? 1.9f : 1.35f, lift = .34f, shelf = .6f, slant = .09f, vein = .20f };
        }

        /// One mesh for every chunk of rock (null = nothing there). free: may a piece of this size be here, or does something hang on the wall
        public ChunkMesh[] Crust(Func<Vector3, float, bool> free)
        {
            var o = new ChunkMesh[cx * cz]; var dip = new Vector3(Hash(seed, 5, 1), 0, Hash(seed, 5, 2)) * .10f; var hull = new List<Vector2>(); var cut = new List<List<Vector2>>();
            foreach (var pair in new List<KeyValuePair<long, Face>>(faces)) // looking for ground adds faces
            {
                var f = pair.Value; if (f.pts == null || f.pts.Count < 3) continue; int id = unchecked((int)(pair.Key ^ (pair.Key >> 31))); var r = new System.Random(id ^ seed * 7919); var g = GrainOf((int)(pair.Key & 0xFFF));
                bool roof = f.n.y < -.72f; var u = Vector3.Cross(Vector3.up, f.n); u = u.magnitude < .2f ? Vector3.right - f.n * f.n.x : u; u = u.normalized; var v = Vector3.Cross(f.n, u).normalized; if (v.y < 0) { v = -v; u = -u; }
                Hull(f, u, v, hull); float area = Area(hull); if (area < .35f) continue;
                Vector3 ground; float over = Ground(f.c + f.n * .9f, out ground) ? f.c.y - ground.y : 9; int q = Mathf.Clamp((int)((f.c.x - org.x) / S) / C, 0, cx - 1) + cx * Mathf.Clamp((int)((f.c.z - org.z) / S) / C, 0, cz - 1);
                float mo; var tint = (Color)Look(f.c, out mo); float open = Open(f.c + f.n * .1f, f.n);
                cut.Clear(); if (g.lumps || roof) Crumble(hull, cut, r, roof ? 1.9f : g.layer * g.length); else Layers(f, u, v, hull, cut, r, g, dip);
                foreach (var p in cut)
                {
                    float a = Area(p); if (a < .07f) continue; Vector2 m = Vector2.zero; foreach (var x in p) m += x; m /= p.Count; float inner = Inner(p, m); if (inner < .035f) continue;
                    var at = f.c + u * m.x + v * m.y; float high = over + at.y - f.c.y, lift = Mathf.Lerp(Out, g.lift, Smooth(2.3f, 3.6f, high)); if (lift > g.lift) lift = g.lift; bool vein; int layer = LayerAt(at, dip, g, out vein); if (g.lumps || roof) vein = false;
                    // most of it is one crumpled face, some layers and some blocks stand out of it
                    float stands = vein ? .5f : Mathf.Max(0, .55f * Hash(layer, 17, seed % 97) + .75f * ((float)r.NextDouble() - .45f)), h = Mathf.Min(lift * .62f, inner * .8f), step = roof ? 0 : lift * .55f * stands / .8f;
                    if (Sample(at + f.n * (lift + .45f)) < .05f || Sample(at - f.n * .5f) > 0 || !free(at, Mathf.Sqrt(a) * .5f)) continue;
                    if (o[q] == null) o[q] = new ChunkMesh { id = q }; var c = vein ? Color.Lerp(f.col, dye[2], .9f) * 1.15f : f.col; if (vein && mo > .45f) c = Color.Lerp(c, dye[4], .6f); float s = 1 + .09f * ((float)r.NextDouble() * 2 - 1) + .10f * stands;
                    Slab(o[q], f, u, v, p, m, inner, h, step, g.shelf, r, Paint(c, tint, s), tint.a, open);
                }
                if (over < 4.5f && !roof && f.n.y < .5f) Fallen(o, q, f, u, v, hull, r, tint, free);
            }
            // between the facets the rock is folded: every fold gets a ridge or a dent of its own
            foreach (var t in folds)
            {
                var m = (t.a + t.b + t.d) / 3; float a = Vector3.Cross(t.b - t.a, t.d - t.a).magnitude * .5f; if (a < .06f) continue; var r = new System.Random(unchecked(Mathf.RoundToInt(m.x * 50) * 73856093 ^ Mathf.RoundToInt(m.y * 50) * 19349663 ^ Mathf.RoundToInt(m.z * 50) * 83492791));
                float h = Mathf.Min(.26f, Mathf.Sqrt(a) * .34f) * (.35f + .65f * (float)r.NextDouble()); if (Sample(m + t.n * .6f) < .05f || !free(m, .3f)) continue; if (o[t.q] == null) o[t.q] = new ChunkMesh { id = t.q };
                float x = .2f + .3f * (float)r.NextDouble(), y = .2f + .3f * (float)r.NextDouble(); var top = t.a * x + t.b * y + t.d * (1 - x - y) + t.n * h; var c = Base(m, t.n, (float)r.NextDouble() - .5f); float open = Open(m, t.n);
                One(o[t.q], t.n, top, t.a, t.b, Paint(c, t.look, .94f + .14f * (float)r.NextDouble()), open, .3f, .12f, .12f, .2f); One(o[t.q], t.n, top, t.b, t.d, Paint(c, t.look, .94f + .14f * (float)r.NextDouble()), open, .3f, .12f, .12f, .2f); One(o[t.q], t.n, top, t.d, t.a, Paint(c, t.look, .94f + .14f * (float)r.NextDouble()), open, .3f, .12f, .12f, .2f);
            }
            return o;
        }
        static Color32 Paint(Color c, Color tint, float s) { s *= 510; return new Color32(By(c.r * tint.r * s), By(c.g * tint.g * s), By(c.b * tint.b * s), By(tint.a * 255)); }
        /// How much air is in front: the same measure the rock uses for its soft shadows
        float Open(Vector3 w, Vector3 n) { return Mathf.Clamp01(Sample(w + n * .9f) / .75f) * .42f + Mathf.Clamp01(Sample(w + n * 2.2f) / 1.8f) * .33f + Mathf.Clamp01(Sample(w + n * 4.5f) / 3.2f) * .25f; }

        // ---------- how a facet breaks ----------

        /// Heights of the layers are the same in the whole cave, so a layer or a vein can be followed around a room
        static float Lie(Vector3 p, Vector3 dip) { return p.y + Vector3.Dot(p, dip) + .35f * Noise(p.x * .05f, 61, p.z * .05f); }
        float Bed(int k, Grain g) { return (k + .34f * Hash(k, 23, seed % 83)) * g.layer; }
        bool Veined(int k, Grain g) { return Hash(k, 41, seed % 79) * .5f + .5f < g.vein; }
        float Thin(int k) { return .17f + .07f * Hash(k, 43, seed % 79); }
        int LayerAt(Vector3 p, Vector3 dip, Grain g, out bool vein)
        {
            float y = Lie(p, dip); int k = Mathf.FloorToInt(y / g.layer); while (Bed(k, g) > y) k--; while (Bed(k + 1, g) <= y) k++; vein = Veined(k, g) && y < Bed(k, g) + Thin(k) * 1.6f; return k;
        }
        void Layers(Face f, Vector3 u, Vector3 v, List<Vector2> hull, List<List<Vector2>> to, System.Random r, Grain g, Vector3 dip)
        {
            float lo = 1e9f, hi = -1e9f; foreach (var p in hull) { float y = Lie(f.c + u * p.x + v * p.y, dip); lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
            float mid = Lie(f.c, dip), up = Mathf.Max(.25f, (Lie(f.c + v, dip) - mid)), along = (Lie(f.c + u, dip) - mid) / up; var rest = new List<Vector2>(hull);
            for (int k = Mathf.FloorToInt(lo / g.layer) - 1; k < Mathf.CeilToInt(hi / g.layer) + 1 && rest.Count > 2; k++)
            {
                for (int e = 0; e < 2; e++)
                {
                    if (e == 0 && !Veined(k, g)) continue; float y = e == 0 ? Bed(k, g) + Thin(k) : Bed(k + 1, g); if (y <= lo) continue; List<Vector2> low, high; // below the line: v < (y - mid) / up - along * x
                    var n = new Vector2(along, 1).normalized; Split(rest, n, (y - mid) / up / Mathf.Sqrt(1 + along * along), out low, out high); if (low.Count > 2) Blocks(low, to, r, g, n, e == 0 || y - Bed(k, g) < .3f); rest = high; if (rest.Count < 3) break;
                }
            }
            if (rest.Count > 2) Blocks(rest, to, r, g, new Vector2(along, 1).normalized, false);
        }
        /// A layer breaks into blocks of uneven length with slanted joints
        static void Blocks(List<Vector2> p, List<List<Vector2>> to, System.Random r, Grain g, Vector2 up, bool vein)
        {
            var side = new Vector2(up.y, -up.x); float lo = 1e9f, hi = -1e9f; foreach (var x in p) { float s = Vector2.Dot(x, side); lo = Mathf.Min(lo, s); hi = Mathf.Max(hi, s); }
            var rest = p; float at = lo + g.length * (.35f + (float)r.NextDouble()); while (at < hi - .25f && rest.Count > 2) { float t = ((float)r.NextDouble() * 2 - 1) * g.slant * 2.2f; var n = (side + up * t).normalized; List<Vector2> a, b; var c = side * at; Vector2 mid = Vector2.zero; foreach (var x in rest) mid += x; mid /= rest.Count; c += up * Vector2.Dot(mid, up); Split(rest, n, Vector2.Dot(c, n), out a, out b); if (a.Count > 2) to.Add(a); rest = b; at += g.length * (vein ? 1.5f : 1) * (.45f + 1.15f * (float)r.NextDouble()); }
            if (rest.Count > 2) to.Add(rest);
        }
        /// Rock without layers breaks along crooked lines, the longest side first
        static void Crumble(List<Vector2> hull, List<List<Vector2>> to, System.Random r, float size)
        {
            var open = new Stack<List<Vector2>>(); open.Push(new List<Vector2>(hull));
            while (open.Count > 0)
            {
                var p = open.Pop(); float a = Area(p); if (a < size * (.6f + .9f * (float)r.NextDouble())) { to.Add(p); continue; }
                Vector2 m = Vector2.zero, far = Vector2.right; foreach (var x in p) m += x; m /= p.Count; float d = 0; for (int i = 0; i < p.Count; i++) for (int j = 0; j < i; j++) if ((p[i] - p[j]).sqrMagnitude > d) { d = (p[i] - p[j]).sqrMagnitude; far = p[i] - p[j]; }
                float t = Mathf.Atan2(far.y, far.x) + ((float)r.NextDouble() - .5f) * .9f; var n = new Vector2(Mathf.Cos(t), Mathf.Sin(t)); List<Vector2> l, h; Split(p, n, Vector2.Dot(m, n) + ((float)r.NextDouble() - .5f) * Mathf.Sqrt(d) * .22f, out l, out h); if (l.Count < 3 || h.Count < 3) { to.Add(p); continue; } open.Push(l); open.Push(h);
            }
        }

        // ---------- a piece of rock ----------

        /// A broken piece: a crooked front with its peak off the middle. Corners that two pieces share stand out by the same
        /// amount, so a layer runs on as one crumpled face, and only some pieces stand out as a step.
        void Slab(ChunkMesh c, Face f, Vector3 u, Vector3 v, List<Vector2> p, Vector2 m, float inner, float h, float step, float shelf, System.Random r, Color col, float wet, float open)
        {
            int n = p.Count; var low = new Vector3[n]; var top = new Vector3[n]; float y0 = 1e9f, y1 = -1e9f; foreach (var x in p) { y0 = Mathf.Min(y0, x.y); y1 = Mathf.Max(y1, x.y); }
            for (int i = 0; i < n; i++)
            {
                var a = p[i]; Vector3 x = f.c + u * a.x + v * a.y; for (int s = 0; s < 6 && Sample(x - f.n * .12f) > .08f; s++) { a = Vector2.Lerp(a, m, .2f); x = f.c + u * a.x + v * a.y; }
                float e = .5f + .5f * Hash(Mathf.RoundToInt(x.x * 5), Mathf.RoundToInt(x.y * 5), Mathf.RoundToInt(x.z * 5) + 9), up = (a.y - y0) / Mathf.Max(.1f, y1 - y0); low[i] = x - f.n * Root; top[i] = x + f.n * (h * e * .55f + step * Mathf.Lerp(1 - shelf, 1, up));
            }
            var k = m + ((p[r.Next(n)] - m) * .42f) * (float)r.NextDouble(); var mid = f.c + u * k.x + v * k.y + f.n * (h * (.55f + .45f * (float)r.NextDouble()) + step * (1 - shelf * .5f));
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n; var tone = col * (1 + .13f * ((float)r.NextDouble() * 2 - 1)); tone.a = wet; var dark = col * .80f; dark.a = wet; One(c, f.n, mid, top[i], top[j], tone, open, inner, 0, 0, .28f, 1, .92f, .92f);
                var side = top[i] + top[j] - (f.c + u * m.x + v * m.y) * 2; side -= f.n * Vector3.Dot(side, f.n); One(c, side, low[i], low[j], top[j], dark, open, .3f, .3f, .3f, 0, .30f, .30f, .85f); One(c, side, low[i], top[j], top[i], dark, open, .3f, .3f, .3f, 0, .30f, .85f, .85f);
            }
        }
        /// One flat triangle that looks along n. ea..ed: distance from a worn edge, sa..sd: how light it is
        static void One(ChunkMesh c, Vector3 n, Vector3 a, Vector3 b, Vector3 d, Color32 col, float ao, float ea, float eb, float ed, float e, float sa = 1, float sb = 1, float sd = 1)
        {
            var x = Vector3.Cross(b - a, d - a); float l = x.magnitude; if (l < 1e-5f) return; bool turn = Vector3.Dot(x, n) < 0; x *= (turn ? -1 : 1) / l; int o = c.v.Count;
            c.v.Add(a); c.v.Add(b); c.v.Add(d); for (int i = 0; i < 3; i++) { c.n.Add(x); c.look.Add(col); } c.uv.Add(new Vector4(ao * sa, 0, ea, e)); c.uv.Add(new Vector4(ao * sb, 0, eb, e)); c.uv.Add(new Vector4(ao * sd, 0, ed, e)); c.t.Add(o); c.t.Add(turn ? o + 2 : o + 1); c.t.Add(turn ? o + 1 : o + 2);
        }

        /// Stones at the foot of a wall. They lie in heaps, with bare ground in between, and never on the way
        void Fallen(ChunkMesh[] o, int q, Face f, Vector3 u, Vector3 v, List<Vector2> hull, System.Random r, Color tint, Func<Vector3, float, bool> free)
        {
            float lo = 1e9f, a = 1e9f, b = -1e9f; foreach (var x in hull) { lo = Mathf.Min(lo, x.y); a = Mathf.Min(a, x.x); b = Mathf.Max(b, x.x); } var d = f.n; d.y = 0; d = d.normalized; if (Flooded && f.c.y + lo < waterline) return;
            for (float s = a; s < b; s += .30f + .35f * (float)r.NextDouble())
            {
                var p = f.c + u * s + v * lo; float heap = Noise(p.x * .22f, 77, p.z * .22f) + .15f; if (heap < 0) continue; float z = Mathf.Lerp(.05f, .34f, (float)(r.NextDouble() * r.NextDouble())) * (.7f + heap), out_ = (float)(r.NextDouble() * r.NextDouble()) * 1.1f + z * .3f; Vector3 g, n;
                if (!Ground(p + d * (out_ + .1f) + Vector3.up * 1.1f, out g) || Mathf.Abs(g.y - p.y) > .7f || PathDist(g) < .9f || !free(g + Vector3.up * .3f, z)) continue; n = Normal(g + Vector3.up * .1f); if (n.y < .75f) continue;
                if (o[q] == null) o[q] = new ChunkMesh { id = q }; Stone(o[q], g, n, z, r, Paint(f.col, tint, .82f + .35f * (float)r.NextDouble()), tint.a, .75f * Open(g, n) + .2f);
            }
        }
        static void Stone(ChunkMesh c, Vector3 g, Vector3 n, float s, System.Random r, Color32 col, float wet, float open)
        {
            int k = r.Next(4, 7); float turn = (float)r.NextDouble() * 6.283f, h = s * (.55f + .7f * (float)r.NextDouble()), lx = ((float)r.NextDouble() - .5f) * .7f, lz = ((float)r.NextDouble() - .5f) * .7f; var low = new Vector3[k]; var top = new Vector3[k]; var dark = (Color)col * .85f; dark.a = wet;
            for (int i = 0; i < k; i++) { float an = turn + (i + .6f * (float)r.NextDouble()) * 6.283f / k; var d = new Vector3(Mathf.Cos(an), 0, Mathf.Sin(an)); low[i] = g + d * s - n * s * .25f; top[i] = g + d * (s * (.55f + .25f * (float)r.NextDouble())) + Vector3.up * (h * (1 + d.x * lx + d.z * lz)); }
            Vector3 mid = Vector3.zero; foreach (var x in top) mid += x; mid /= k;
            for (int i = 0; i < k; i++) { int j = (i + 1) % k; var side = top[i] + top[j] - mid * 2; One(c, Vector3.up, mid, top[i], top[j], col, open, s * .5f, 0, 0, 1); One(c, side, low[i], low[j], top[j], dark, open, .3f, .3f, .3f, 0, .45f, .45f, .9f); One(c, side, low[i], top[j], top[i], dark, open, .3f, .3f, .3f, 0, .45f, .9f, .9f); }
        }

        // ---------- flat shapes ----------

        static void Hull(Face f, Vector3 u, Vector3 v, List<Vector2> o)
        {
            var p = new List<Vector2>(f.pts.Count); foreach (var x in f.pts) p.Add(new Vector2(Vector3.Dot(x - f.c, u), Vector3.Dot(x - f.c, v))); p.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y)); o.Clear();
            for (int pass = 0; pass < 2; pass++) { int from = o.Count; foreach (var x in p) { while (o.Count >= from + 2 && Turned(o[o.Count - 2], o[o.Count - 1], x) <= 1e-4f) o.RemoveAt(o.Count - 1); o.Add(x); } o.RemoveAt(o.Count - 1); p.Reverse(); }
        }
        static float Turned(Vector2 a, Vector2 b, Vector2 c) { return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x); }
        static float Area(List<Vector2> p) { float a = 0; for (int i = 0; i < p.Count; i++) { var x = p[i]; var y = p[(i + 1) % p.Count]; a += x.x * y.y - x.y * y.x; } return Mathf.Abs(a) * .5f; }
        /// Distance from the middle to the nearest side
        static float Inner(List<Vector2> p, Vector2 m) { float o = 1e9f; for (int i = 0; i < p.Count; i++) { var a = p[i]; var b = p[(i + 1) % p.Count]; float l = (b - a).magnitude; if (l > .02f) o = Mathf.Min(o, Mathf.Abs(Turned(a, b, m)) / l); } return o; }
        static void Split(List<Vector2> p, Vector2 n, float at, out List<Vector2> low, out List<Vector2> high)
        {
            low = new List<Vector2>(); high = new List<Vector2>(); for (int i = 0; i < p.Count; i++) { var a = p[i]; var b = p[(i + 1) % p.Count]; float x = Vector2.Dot(a, n) - at, y = Vector2.Dot(b, n) - at; (x <= 0 ? low : high).Add(a); if (x <= 0 != y <= 0) { var c = Vector2.Lerp(a, b, x / (x - y)); low.Add(c); high.Add(c); } }
        }
    }
}
