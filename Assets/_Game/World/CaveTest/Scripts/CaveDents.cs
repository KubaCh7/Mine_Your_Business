// Sixth part of the generator: what pickaxes do to the walls. Every wall gives way a little, so ore looks set into the
// same rock as everything around it, but nobody digs a tunnel. A dent only presses the visible surface back: the
// triangles near it are cut smaller and moved. Collisions, passages and the ways of the monster stay as they were.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// One blow: where, which way the wall looks there, how wide and how deep
    public struct Dent { public Vector3 at, n; public float r, deep; }

    public partial class Cave
    {
        /// Deepest a wall gives way, in metres
        public const float Deepest = .42f;

        /// Is there a wall at this point with enough rock behind it. n points out of the wall
        public bool Diggable(Vector3 p, Vector3 n)
        {
            if (Mathf.Abs(n.y) > .75f || Mathf.Abs(Sample(p)) > .3f || InMouth(p) || InMouth(p - n * 1.2f) || InMouth(p + n * .5f)) return false; var side = Vector3.Cross(Vector3.up, n).normalized; var up = Vector3.Cross(n, side);
            for (int i = 0; i < 5; i++) { var q = p + (i == 0 ? Vector3.zero : i < 3 ? side * (i == 1 ? .4f : -.4f) : up * (i == 3 ? .4f : -.4f)); if (Sample(q - n * (i == 0 ? 1.1f : .85f)) > -.02f) return false; }
            return true;
        }

        /// How far behind the rock its backing lies: deeper than the deepest dent
        const float Back = .5f;
        /// Where the backing of a point of the rock lies. It depends on the point alone, so triangles that share a corner stay together. In thin rock it stops in the middle
        Vector3 Behind(Vector3 p)
        {
            var n = Normal(p); float low = Sample(p); var o = p; for (int i = 1; i <= 5; i++) { var q = p - n * (Back * i / 5); float x = Sample(q); if (x > low - .01f) break; low = x; o = q; } return o;
        }
        /// A second skin of rock behind these triangles, seen from both sides. Dented rock can tear or turn its back to the eye, and without this one would look out of the cave there, into plain black
        public DentMesh Backing(DentMesh rock, List<int> tris)
        {
            var o = new DentMesh(); var at = new Dictionary<int, Vector3>(); var c = new Vector3[3];
            for (int k = 0; k < tris.Count; k += 3)
            {
                for (int i = 0; i < 3; i++) { int x = tris[k + i]; if (!at.TryGetValue(x, out c[i])) at[x] = c[i] = Behind(rock.v[x]); }
                var n = Vector3.Cross(c[1] - c[0], c[2] - c[0]); if (n.sqrMagnitude < 1e-10f) continue; n = n.normalized;
                for (int side = 0; side < 2; side++) for (int i = 0; i < 3; i++) { int j = side == 0 ? i : 2 - i, x = tris[k + j]; var u = rock.uv[x]; o.t.Add(o.v.Count); o.v.Add(c[j]); o.n.Add(side == 0 ? n : -n); o.uv.Add(new Vector4(u.x * .6f, u.y, .3f, 0)); o.look.Add(rock.look[x]); }
            }
            return o;
        }
    }

    /// How far a set of dents presses the surface in
    public static class Dents
    {
        /// Where a point of the untouched surface lies now
        public static Vector3 Push(List<Dent> all, Vector3 p, out float deep)
        {
            var sum = Vector3.zero; foreach (var d in all) { float w = Weight(d, p); if (w > 0) sum -= d.n * (d.deep * w); }
            deep = sum.magnitude; if (deep < .002f) { deep = 0; return p; } float hard = Cave.Deepest * (.84f + .16f * Rough(p, 1)); if (deep > hard) { sum *= hard / deep; deep = hard; } return p + sum;
        }
        /// A dent changes nothing farther away from its middle than this
        public static float Reach(Dent d) { return d.r + .62f; }
        /// Those of all dents that can touch a point within r of c, in the same order, so Push gives exactly the same with fewer
        public static void Around(List<Dent> all, Vector3 c, float r, List<Dent> to) { to.Clear(); foreach (var d in all) { float far = r + Reach(d); if ((d.at - c).sqrMagnitude < far * far) to.Add(d); } }
        /// Along the wall it fades out, across it nearly nothing changes, so layers that lie on each other move together
        static float Weight(Dent d, Vector3 p)
        {
            var q = p - d.at; float along = Vector3.Dot(q, d.n); if (along > .75f || along < -.6f) return 0; q -= d.n * along * .8f; float s = q.magnitude / d.r; return s >= 1 ? 0 : Mathf.Min(1, 1.7f * (1 - s)) * (.92f + .08f * Rough(p, 0));
        }
        /// -1 to 1, changes slowly, so narrow triangles beside each other do not turn into a comb
        static float Rough(Vector3 p, int k) { return Mathf.Sin(p.x * 7.1f + k * 2 + p.y * 3.3f) * Mathf.Sin(p.y * 8.3f - p.z * 2.9f + k) * .6f + .4f * Mathf.Sin(p.z * 9.7f + p.x * 4.1f + k * 5); }
    }

    /// The clean face of a hollow. The rock is made of blocks that lie on each other, and pressed in they would show slits and splinters.
    /// So every hollow gets one simple surface of its own with larger facets, and the old rock is kept just behind it.
    public class Scar
    {
        const float Step = .19f, Far = 1.3f;
        class Knot { public Vector3 at; public float h; public Vector4 uv; public Color32 look; public Vector3 now; public float deep; public bool fresh; }
        public readonly Vector3 c, n; readonly Vector3 a, b; readonly Dictionary<int, Knot> knots = new Dictionary<int, Knot>(); Knot middle; static readonly List<int> close = new List<int>(); static readonly List<Dent> some = new List<Dent>();
        public readonly List<Vector3> v = new List<Vector3>(), no = new List<Vector3>(); public readonly List<Vector4> uv = new List<Vector4>(); public readonly List<Color32> look = new List<Color32>(); public readonly List<int> t = new List<int>();

        public Scar(Dent d) { c = d.at; n = d.n; a = Vector3.Cross(Vector3.up, n); a = a.magnitude < .1f ? Vector3.right : a.normalized; b = Vector3.Cross(n, a); }
        /// Does this blow belong to the same hollow
        public bool Takes(Dent d) { var q = d.at - c; float up = Vector3.Dot(q, n); return Vector3.Dot(d.n, n) > .85f && Mathf.Abs(up) < .45f && (q - n * up).magnitude < Far; }
        static int Key(int i, int j) { return (i + 512) << 10 | (j + 512); }
        static float Loose(int i, int j, int k) { unchecked { int h = i * 374761393 + j * 668265263 + k * 1274126177; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 1023) / 1023f - .5f; } }

        /// One more blow. rock: the pieces round it, as they were before any dent
        public void Add(Dent d, List<Dent> all, List<DentMesh> rock)
        {
            var q = d.at - c; float x0 = Vector3.Dot(q, a), y0 = Vector3.Dot(q, b), r = d.r + Step; List<KeyValuePair<DentMesh, int>> parts = null;
            for (int i = Mathf.FloorToInt((x0 - r) / Step); i <= Mathf.CeilToInt((x0 + r) / Step); i++) for (int j = Mathf.FloorToInt((y0 - r) / Step); j <= Mathf.CeilToInt((y0 + r) / Step); j++)
                {
                    Knot k; if (knots.TryGetValue(Key(i, j), out k)) continue; k = new Knot { h = float.NaN, fresh = true }; knots[Key(i, j)] = k; k.at = c + a * ((i + Loose(i, j, 1) * .42f) * Step) + b * ((j + Loose(i, j, 2) * .42f) * Step);
                    if (parts == null) { parts = new List<KeyValuePair<DentMesh, int>>(); foreach (var m in rock) { close.Clear(); m.Close(d.at, r * 1.5f + .4f, close); foreach (int e in close) parts.Add(new KeyValuePair<DentMesh, int>(m, e)); } }
                    float best = 1.6f; foreach (var e in parts) { float h = e.Key.Hit(e.Value, k.at + n * .8f, -n, best); if (h < best) { best = h; e.Key.Was(e.Value, out k.uv, out k.look); } } if (best < 1.6f) k.h = .8f - best;
                }
            // only what this blow reaches has moved, the rest of a big hollow stays as it is
            float near = Dents.Reach(d); Dents.Around(all, d.at, 2.5f, some);
            foreach (var k in knots.Values) if (!float.IsNaN(k.h) && (k.fresh || (k.at + n * k.h - d.at).sqrMagnitude < near * near)) { k.fresh = false; k.now = Dents.Push(some, k.at + n * k.h, out k.deep); k.now -= n * (.03f * (1 - Mathf.Clamp01(k.deep / .05f))); }
            // one colour for the whole hollow, that of the rock where it began, so its facets never look like a patchwork
            if (middle == null) { float best = 1e9f; foreach (int key in Sorted()) { var k = knots[key]; float away = (k.at - c).sqrMagnitude; if (!float.IsNaN(k.h) && away < best) { best = away; middle = k; } } }
            Face();
        }
        List<int> Sorted() { var keys = new List<int>(knots.Keys); keys.Sort(); return keys; }
        /// Moves a point of the old rock behind this face
        public Vector3 Behind(Vector3 p, float deep)
        {
            var q = p - c; float x = Vector3.Dot(q, a) / Step, y = Vector3.Dot(q, b) / Step, up = Vector3.Dot(q, n); if (up < -1 || up > 1) return p; int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y); x -= i; y -= j; Knot k0, k1, k2, k3;
            if (!knots.TryGetValue(Key(i, j), out k0) || !knots.TryGetValue(Key(i + 1, j), out k1) || !knots.TryGetValue(Key(i, j + 1), out k2) || !knots.TryGetValue(Key(i + 1, j + 1), out k3)) return p; if (float.IsNaN(k0.h + k1.h + k2.h + k3.h) || Mathf.Min(Mathf.Min(k0.deep, k1.deep), Mathf.Min(k2.deep, k3.deep)) < .012f) return p;
            float low = Mathf.Min(Mathf.Min(Up(k0), Up(k1)), Mathf.Min(Up(k2), Up(k3))), mid = Mathf.Lerp(Mathf.Lerp(Up(k0), Up(k1), x), Mathf.Lerp(Up(k2), Up(k3), x), y), most = Mathf.Lerp(mid, low, .6f) - .07f; return up > most ? p - n * (up - most) : p;
        }
        float Up(Knot k) { return Vector3.Dot(k.now - c, n); }
        void Face()
        {
            v.Clear(); no.Clear(); uv.Clear(); look.Clear(); t.Clear();
            foreach (int key in Sorted())
            {
                int i = (key >> 10) - 512, j = (key & 1023) - 512; Knot k0 = knots[key], k1, k2, k3; if (!knots.TryGetValue(Key(i + 1, j), out k1) || !knots.TryGetValue(Key(i, j + 1), out k2) || !knots.TryGetValue(Key(i + 1, j + 1), out k3)) continue;
                if (((i + j) & 1) == 0) { One(k0, k1, k3, i, j, 3); One(k0, k3, k2, i, j, 4); } else { One(k0, k1, k2, i, j, 3); One(k1, k3, k2, i, j, 4); }
            }
        }
        void One(Knot x, Knot y, Knot z, int i, int j, int k)
        {
            float deep = Mathf.Max(x.deep, Mathf.Max(y.deep, z.deep)); if (float.IsNaN(x.h + y.h + z.h) || deep < .012f) return; var f = Vector3.Cross(y.now - x.now, z.now - x.now); if (f.sqrMagnitude < 1e-10f) return; bool turn = Vector3.Dot(f, n) < 0; f = f.normalized * (turn ? -1 : 1);
            // broken stone is a bit lighter than the old face
            var main = x.deep >= y.deep && x.deep >= z.deep ? x : y.deep >= z.deep ? y : z; float w = Mathf.Clamp01(main.deep / .16f), s = 1 + .20f * w + .07f * Loose(i, j, k); var l = new Color32(By(middle.look.r * s), By(middle.look.g * s), By(middle.look.b * s), main.look.a); var e = new Vector4(main.uv.x * (1 - .30f * main.deep / Cave.Deepest), main.uv.y, .3f, 0);
            foreach (var q in turn ? new[] { x, z, y } : new[] { x, y, z }) { t.Add(v.Count); v.Add(q.now); no.Add(f); uv.Add(e); look.Add(l); }
        }
        static byte By(float x) { return (byte)Mathf.Clamp(x, 0, 255); }
    }

    /// The mesh of one piece of rock, which can be dented again and again
    public class DentMesh
    {
        /// Longest side of a triangle in a dent
        const float Fine = .27f; const int Passes = 6;
        public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public readonly List<Vector4> uv = new List<Vector4>(); public readonly List<Color32> look = new List<Color32>(); public readonly List<int> t = new List<int>();
        readonly List<Vector3> from = new List<Vector3>(), n0 = new List<Vector3>(); readonly List<Vector4> uv0 = new List<Vector4>(); readonly List<Color32> look0 = new List<Color32>(); readonly List<bool> own = new List<bool>(); // as it was before any dent
        readonly List<Dent> dents = new List<Dent>(); static readonly List<Dent> some = new List<Dent>(); static readonly List<Scar> by = new List<Scar>(); static readonly List<int> used = new List<int>();

        public void Start() { from.AddRange(v); n0.AddRange(n); uv0.AddRange(uv); look0.AddRange(look); for (int i = t.Count / 3; i > 0; i--) own.Add(false); }

        /// False when the dent does not touch this mesh
        public bool Add(Dent d, List<Scar> scars)
        {
            float r = d.r; bool any = false; dents.Add(d); int last = t.Count / 3; var open = new List<int>();
            for (int k = 0; k < last; k++) if (Near(k, d.at, r)) { any = true; if (!own[k]) Own(k); open.Add(k); } if (!any) { dents.RemoveAt(dents.Count - 1); return false; }
            for (int pass = 0; pass < Passes; pass++)
            {
                var next = new List<int>(); bool cut = false; foreach (int k in open) cut |= Split(k, d.at, r, next); open = next; if (!cut) break;
            }
            // the corners can lie farther out than the dent: only what reaches the farthest of them counts
            float wide = 0; foreach (int k in open) for (int i = 0; i < 3; i++) wide = Mathf.Max(wide, (from[t[k * 3 + i]] - d.at).sqrMagnitude); wide = Mathf.Sqrt(wide);
            Dents.Around(dents, d.at, wide, some); by.Clear(); foreach (var s in scars) if ((s.c - d.at).sqrMagnitude < (wide + 4) * (wide + 4)) by.Add(s);
            foreach (int k in open) Shape(k, some, by); if (v.Count > t.Count * 3 / 2 + 3000) Tidy(); return true;
        }
        /// Every cut leaves corners behind that no triangle uses any more
        void Tidy()
        {
            used.Clear(); for (int i = 0; i < v.Count; i++) used.Add(-1); foreach (int i in t) used[i] = 0; int to = 0;
            for (int i = 0; i < used.Count; i++) { if (used[i] < 0) continue; used[i] = to; v[to] = v[i]; n[to] = n[i]; uv[to] = uv[i]; look[to] = look[i]; from[to] = from[i]; n0[to] = n0[i]; uv0[to] = uv0[i]; look0[to] = look0[i]; to++; }
            for (int i = 0; i < t.Count; i++) t[i] = used[t[i]]; Cut(v, to); Cut(n, to); Cut(uv, to); Cut(look, to); Cut(from, to); Cut(n0, to); Cut(uv0, to); Cut(look0, to);
        }
        static void Cut<T>(List<T> l, int to) { l.RemoveRange(to, l.Count - to); }
        bool Near(int k, Vector3 c, float r)
        {
            Vector3 a = from[t[k * 3]], b = from[t[k * 3 + 1]], e = from[t[k * 3 + 2]]; if (Mathf.Min(a.x, Mathf.Min(b.x, e.x)) > c.x + r || Mathf.Max(a.x, Mathf.Max(b.x, e.x)) < c.x - r || Mathf.Min(a.y, Mathf.Min(b.y, e.y)) > c.y + r || Mathf.Max(a.y, Mathf.Max(b.y, e.y)) < c.y - r || Mathf.Min(a.z, Mathf.Min(b.z, e.z)) > c.z + r || Mathf.Max(a.z, Mathf.Max(b.z, e.z)) < c.z - r) return false;
            return (Nearest(c, a, b, e) - c).sqrMagnitude < r * r;
        }
        /// Triangles near a point, as they were before any dent
        public void Close(Vector3 c, float r, List<int> to) { for (int k = 0; k < t.Count / 3; k++) if (Near(k, c, r)) to.Add(k); }
        /// How far along a ray it meets that triangle, or max. Both sides count
        public float Hit(int i, Vector3 o, Vector3 d, float max) { return Meet(from[t[i * 3]], from[t[i * 3 + 1]], from[t[i * 3 + 2]], o, d, max); }
        public void Was(int k, out Vector4 u, out Color32 l) { u = uv0[t[k * 3]]; l = look0[t[k * 3]]; }
        void Own(int k) { for (int i = 0; i < 3; i++) t[k * 3 + i] = Copy(t[k * 3 + i]); own[k] = true; }
        int Copy(int i) { v.Add(v[i]); n.Add(n[i]); uv.Add(uv[i]); look.Add(look[i]); from.Add(from[i]); n0.Add(n0[i]); uv0.Add(uv0[i]); look0.Add(look0[i]); return v.Count - 1; }
        int Half(int a, int b)
        {
            v.Add(Vector3.zero); n.Add(Vector3.up); uv.Add(Vector4.zero); look.Add(look[a]); from.Add((from[a] + from[b]) * .5f); n0.Add((n0[a] + n0[b]) * .5f); uv0.Add((uv0[a] + uv0[b]) * .5f); look0.Add(Color32.Lerp(look0[a], look0[b], .5f)); return v.Count - 1;
        }
        /// Whether a side is cut in half depends on that side alone, so two triangles that share it always agree and no gap opens
        static bool Long(Vector3 a, Vector3 b, Vector3 c, float r)
        {
            if (a.x > b.x || a.x == b.x && (a.y > b.y || a.y == b.y && a.z > b.z)) { var x = a; a = b; b = x; } var d = b - a; float l = d.sqrMagnitude; if (l < Fine * Fine) return false; return (a + d * Mathf.Clamp01(Vector3.Dot(c - a, d) / l) - c).sqrMagnitude < r * r;
        }
        bool Split(int k, Vector3 c, float r, List<int> to)
        {
            int a = t[k * 3], b = t[k * 3 + 1], d = t[k * 3 + 2]; bool ab = Long(from[a], from[b], c, r), bd = Long(from[b], from[d], c, r), da = Long(from[d], from[a], c, r); int cuts = (ab ? 1 : 0) + (bd ? 1 : 0) + (da ? 1 : 0); if (cuts == 0) { to.Add(k); return false; }
            // turned so that the cut sides come first
            if (cuts == 1) { if (bd) { int x = a; a = b; b = d; d = x; } else if (da) { int x = a; a = d; d = b; b = x; } int m = Half(a, b); Put(k, a, m, d, to); New(m, b, d, to); return true; }
            if (cuts == 2) { if (!ab) { int x = a; a = b; b = d; d = x; } else if (!bd) { int x = a; a = d; d = b; b = x; } int m = Half(a, b), o = Half(b, d); Put(k, m, b, o, to); New(a, m, o, to); New(a, o, d, to); return true; }
            { int m = Half(a, b), o = Half(b, d), q = Half(d, a); Put(k, a, m, q, to); New(m, b, o, to); New(q, o, d, to); New(m, o, q, to); return true; }
        }
        // corners are never shared, so every facet keeps a normal of its own
        void Put(int k, int a, int b, int c, List<int> to) { t[k * 3] = a; t[k * 3 + 1] = b; t[k * 3 + 2] = c; Own(k); to.Add(k); }
        void New(int a, int b, int c, List<int> to) { int k = t.Count / 3; t.Add(a); t.Add(b); t.Add(c); own.Add(true); Own(k); to.Add(k); }
        void Shape(int k, List<Dent> dents, List<Scar> scars)
        {
            float most = 0; for (int i = 0; i < 3; i++) { int x = t[k * 3 + i]; float deep; v[x] = Dents.Push(dents, from[x], out deep); if (deep > 0) foreach (var s in scars) v[x] = s.Behind(v[x], deep); most = Mathf.Max(most, deep); uv[x] = new Vector4(deep, 0, 0, 0); }
            int a = t[k * 3], b = t[k * 3 + 1], c = t[k * 3 + 2]; var flat = Vector3.Cross(v[b] - v[a], v[c] - v[a]); float l = flat.magnitude; bool moved = most > 0 && l > 1e-7f;
            for (int i = 0; i < 3; i++)
            {
                int x = t[k * 3 + i]; float w = Mathf.Clamp01(uv[x].x / .16f); var u = uv0[x]; uv[x] = new Vector4(u.x * (1 - .30f * uv[x].x / Cave.Deepest), u.y, Mathf.Lerp(u.z, .3f, w), Mathf.Lerp(u.w, 0, w)); n[x] = moved ? flat / l : n0[x]; float s = 1 + .22f * w; var q = look0[x]; look[x] = new Color32(By(q.r * s), By(q.g * s), By(q.b * s), q.a);
            }
        }
        static byte By(float x) { return (byte)Mathf.Clamp(x, 0, 255); }
        static Vector3 Nearest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a; float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap); if (d1 <= 0 && d2 <= 0) return a; var bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp); if (d3 >= 0 && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2; if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3)); var cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp); if (d6 >= 0 && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6; if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6)); float va = d3 * d6 - d5 * d4; if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6))); float k = va + vb + vc; if (k < 1e-12f) return a; return a + ab * (vb / k) + ac * (vc / k);
        }

        /// Nearest point of a mesh on the ray, or max when it misses. Both sides count
        public static float Ray(List<Vector3> v, List<int> t, Vector3 o, Vector3 d, float max)
        {
            for (int i = 0; i < t.Count; i += 3) max = Meet(v[t[i]], v[t[i + 1]], v[t[i + 2]], o, d, max);
            return max;
        }
        static float Meet(Vector3 a, Vector3 b, Vector3 c, Vector3 o, Vector3 d, float max)
        {
            Vector3 e = b - a, f = c - a, p = Vector3.Cross(d, f); float k = Vector3.Dot(e, p); if (k < 1e-9f && k > -1e-9f) return max; k = 1 / k; var s = o - a; float x = Vector3.Dot(s, p) * k; if (x < 0 || x > 1) return max; var q = Vector3.Cross(s, e); float y = Vector3.Dot(d, q) * k; if (y < 0 || x + y > 1) return max; float h = Vector3.Dot(f, q) * k; return h > 0 && h < max ? h : max;
        }
    }
}
