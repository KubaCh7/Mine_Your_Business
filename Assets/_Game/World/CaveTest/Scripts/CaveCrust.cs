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
        /// How far a piece may stick out where a miner walks by
        const float Out = .15f;

        /// Worked out ahead by World.Ahead: where everything stands, and the broken surface. rock = its meshes from World.Bake. ready = worked out, also when this cave has no plan
        public CavePlan things; public ChunkMesh[] crust; public Mesh[] rock; public bool ready;
        /// One mesh for every chunk of rock (null = nothing there). free: may a piece of this size be here, or does something hang on the wall
        public ChunkMesh[] Crust(Func<Vector3, float, bool> free)
        {
            var o = new ChunkMesh[cx * cz]; var hull = new List<Vector2>(); Blocks(o, free);
            foreach (var pair in new List<KeyValuePair<long, Face>>(faces)) // looking for ground adds faces
            {
                var f = pair.Value; if (f.pts == null || f.pts.Count < 3 || f.n.y < -.5f || f.n.y > .5f) continue; var r = new System.Random(unchecked((int)(pair.Key ^ (pair.Key >> 31))) ^ seed * 7919); Vector3 u, v; Axes(f.n, out u, out v); Hull(f, u, v, hull); if (Area(hull) < .35f) continue;
                Vector3 ground; if (!Ground(f.c + f.n * .9f, out ground) || f.c.y - ground.y > 4.5f) continue; int q = Mathf.Clamp((int)((f.c.x - org.x) / S) / C, 0, cx - 1) + cx * Mathf.Clamp((int)((f.c.z - org.z) / S) / C, 0, cz - 1); float mo; var tint = (Color)Look(f.c, out mo); int from = o[q] == null ? 0 : o[q].v.Count; Fallen(o, q, f, u, v, hull, r, tint, free); if (o[q] != null) Moss(o[q], from, mo, .4f);
            }
            return o;
        }
        /// How mossy every corner since this one is. The shader paints ragged spots from it (2 = the number is there)
        static void Moss(ChunkMesh c, int from, float mo, float up) { for (int i = from; i < c.v.Count; i++) { var p = c.v[i]; var x = c.uv[i]; x.y = 2 + mo * 1.3f + up * .24f + .3f * Noise(p.x * .045f, p.y * .06f + 20, p.z * .045f); c.uv[i] = x; } }
        static Color32 Paint(Color c, Color tint, float s) { s *= 510; return new Color32(By(c.r * tint.r * s), By(c.g * tint.g * s), By(c.b * tint.b * s), By(tint.a * 255)); }
        /// How much air is in front: the same measure the rock uses for its soft shadows
        float Open(Vector3 w, Vector3 n) { return Mathf.Clamp01(Sample(w + n * .9f) / .75f) * .42f + Mathf.Clamp01(Sample(w + n * 2.2f) / 1.8f) * .33f + Mathf.Clamp01(Sample(w + n * 4.5f) / 3.2f) * .25f; }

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
            Round(p, o);
        }
        /// The outline round sorted points
        static void Round(List<Vector2> p, List<Vector2> o)
        {
            o.Clear(); for (int pass = 0; pass < 2; pass++) { int from = o.Count; foreach (var x in p) { while (o.Count >= from + 2 && Turned(o[o.Count - 2], o[o.Count - 1], x) <= 1e-4f) o.RemoveAt(o.Count - 1); o.Add(x); } o.RemoveAt(o.Count - 1); p.Reverse(); }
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
