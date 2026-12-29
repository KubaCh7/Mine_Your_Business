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
        /// Along the wall it fades out, across it nearly nothing changes, so layers that lie on each other move together
        static float Weight(Dent d, Vector3 p)
        {
            var q = p - d.at; float along = Vector3.Dot(q, d.n); if (along > .75f || along < -.6f) return 0; q -= d.n * along * .8f; float s = q.magnitude / d.r; return s >= 1 ? 0 : Mathf.Min(1, 1.7f * (1 - s)) * (.86f + .14f * Rough(p, 0));
        }
        /// -1 to 1, changes slowly, so narrow triangles beside each other do not turn into a comb
        static float Rough(Vector3 p, int k) { return Mathf.Sin(p.x * 7.1f + k * 2 + p.y * 3.3f) * Mathf.Sin(p.y * 8.3f - p.z * 2.9f + k) * .6f + .4f * Mathf.Sin(p.z * 9.7f + p.x * 4.1f + k * 5); }
    }

    /// The mesh of one piece of rock, which can be dented again and again
    public class DentMesh
    {
        /// Longest side of a triangle in a dent
        const float Fine = .27f; const int Passes = 6;
        public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public readonly List<Vector4> uv = new List<Vector4>(); public readonly List<Color32> look = new List<Color32>(); public readonly List<int> t = new List<int>();
        readonly List<Vector3> from = new List<Vector3>(), n0 = new List<Vector3>(); readonly List<Vector4> uv0 = new List<Vector4>(); readonly List<Color32> look0 = new List<Color32>(); readonly List<bool> own = new List<bool>(); // as it was before any dent
        readonly List<Dent> dents = new List<Dent>();

        public void Start() { from.AddRange(v); n0.AddRange(n); uv0.AddRange(uv); look0.AddRange(look); for (int i = t.Count / 3; i > 0; i--) own.Add(false); }

        /// False when the dent does not touch this mesh
        public bool Add(Dent d)
        {
            float r = d.r; bool any = false; dents.Add(d); int last = t.Count / 3; var open = new List<int>();
            for (int k = 0; k < last; k++) if (Near(k, d.at, r)) { any = true; if (!own[k]) Own(k); open.Add(k); } if (!any) { dents.RemoveAt(dents.Count - 1); return false; }
            for (int pass = 0; pass < Passes; pass++)
            {
                var next = new List<int>(); bool cut = false; foreach (int k in open) cut |= Split(k, d.at, r, next); open = next; if (!cut) break;
            }
            foreach (int k in open) Shape(k); return true;
        }
        bool Near(int k, Vector3 c, float r)
        {
            Vector3 a = from[t[k * 3]], b = from[t[k * 3 + 1]], e = from[t[k * 3 + 2]]; if (Mathf.Min(a.x, Mathf.Min(b.x, e.x)) > c.x + r || Mathf.Max(a.x, Mathf.Max(b.x, e.x)) < c.x - r || Mathf.Min(a.y, Mathf.Min(b.y, e.y)) > c.y + r || Mathf.Max(a.y, Mathf.Max(b.y, e.y)) < c.y - r || Mathf.Min(a.z, Mathf.Min(b.z, e.z)) > c.z + r || Mathf.Max(a.z, Mathf.Max(b.z, e.z)) < c.z - r) return false;
            return (Nearest(c, a, b, e) - c).sqrMagnitude < r * r;
        }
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
        void Shape(int k)
        {
            float most = 0; for (int i = 0; i < 3; i++) { int x = t[k * 3 + i]; float deep; v[x] = Dents.Push(dents, from[x], out deep); most = Mathf.Max(most, deep); uv[x] = new Vector4(deep, 0, 0, 0); }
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
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector3 a = v[t[i]], e = v[t[i + 1]] - a, f = v[t[i + 2]] - a, p = Vector3.Cross(d, f); float k = Vector3.Dot(e, p); if (k < 1e-9f && k > -1e-9f) continue; k = 1 / k; var s = o - a; float x = Vector3.Dot(s, p) * k; if (x < 0 || x > 1) continue; var q = Vector3.Cross(s, e); float y = Vector3.Dot(d, q) * k; if (y < 0 || x + y > 1) continue; float h = Vector3.Dot(f, q) * k; if (h > 0 && h < max) max = h;
            }
            return max;
        }
    }
}
