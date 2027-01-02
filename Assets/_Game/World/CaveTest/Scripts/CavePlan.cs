// Decides where every model of a cave goes, before anything is built. Knows no Unity objects, only the rock and the sizes
// of the models, so the same rules can be tried on hundreds of caves outside the game.
//
// The promise: nothing overlaps, nothing floats, nothing stands in a way, and everything has a reason to be there.
// A thing that does not fit is left out, never squeezed in.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// What the planner has to know about a model. In the game it comes from CaveModels.
    public struct ModelSize { public Vector3 min, max; public Vector3 lamp; public Vector3 Size { get { return max - min; } } }

    public class Placed { public string model; public Vector3 p, s = Vector3.one; public Quaternion q; public bool solid = true, fine; /* the bridge it belongs to */ public Tunnel span; }
    /// A light, and the model it comes out of (-1 = none). dead: the lamp hangs there but does not work
    public class Bulb { public Vector3 p; public string kind; public float power; public int of = -1; public bool dead; }

    public partial class CavePlan
    {
        public readonly List<Placed> things = new List<Placed>(); public readonly List<Bulb> bulbs = new List<Bulb>();
        /// Pairs of points a lamp cable sags between
        public readonly List<Vector3[]> cables = new List<Vector3[]>();
        readonly Cave c; readonly System.Random rnd; readonly Func<string, ModelSize> size;

        public CavePlan(Cave cave, Func<string, ModelSize> size) { c = cave; this.size = size; rnd = new System.Random(unchecked(cave.seed * 92821 + (int)cave.spec.type * 53 + 11)); }

        float Rf(float a, float b) { return a + (float)rnd.NextDouble() * (b - a); }
        int Ri(int a, int b) { return rnd.Next(a, b); }
        bool P(float p) { return rnd.NextDouble() < p; }
        T Any<T>(params T[] a) { return a[rnd.Next(a.Length)]; }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v.normalized; }
        static Vector3 Dir(float a) { return new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); }
        static Vector3 Side(Vector3 d) { return new Vector3(-d.z, 0, d.x); }
        /// Turn that makes the front of a model (-Z) look along d
        static float Facing(Vector3 d) { return Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg; }
        static float Dist2(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return Mathf.Sqrt(x * x + z * z); }

        // ---------- space that is taken ----------

        /// A turned box on the floor plan with a height range
        struct Lot { public float x, z, a, b, c, s, y0, y1; public string what; public bool kept; }
        readonly List<Lot> lots = new List<Lot>();
        static Lot Around(string what, ModelSize m, Vector3 p, float yaw, Vector3 s)
        {
            yaw *= Mathf.Deg2Rad; float c = Mathf.Cos(yaw), k = Mathf.Sin(yaw), cx = (m.min.x + m.max.x) * .5f * s.x, cz = (m.min.z + m.max.z) * .5f * s.z;
            return new Lot { what = what, x = p.x + cx * c + cz * k, z = p.z - cx * k + cz * c, a = m.Size.x * .5f * s.x, b = m.Size.z * .5f * s.z, c = c, s = k, y0 = p.y + m.min.y * s.y, y1 = p.y + m.max.y * s.y };
        }
        static bool Touch(Lot o, Lot m)
        {
            float dx = m.x - o.x, dz = m.z - o.z, u = dx * o.c - dz * o.s, v = dx * o.s + dz * o.c, c = Mathf.Abs(o.c * m.c + o.s * m.s), s = Mathf.Abs(o.s * m.c - o.c * m.s);
            return Mathf.Abs(u) < o.a + m.a * c + m.b * s && Mathf.Abs(v) < o.b + m.a * s + m.b * c;
        }
        static bool Meet(Lot o, Lot m) { return o.y1 > m.y0 && o.y0 < m.y1 && Touch(o, m) && Touch(m, o); }
        bool Clear(Lot m, float gap = .08f) { m.a += gap; m.b += gap; foreach (var o in lots) if (Meet(o, m)) return false; return true; }
        /// Keeps a round place free of everything that comes later
        public void Keep(string what, Vector3 p, float r, float low = -1, float high = 3) { lots.Add(new Lot { what = what, kept = true, x = p.x, z = p.z, a = r, b = r, c = 1, y0 = p.y + low, y1 = p.y + high }); }
        /// Is a round place free
        public bool Vacant(Vector3 p, float r) { return Clear(new Lot { x = p.x, z = p.z, a = r, b = r, c = 1, y0 = p.y + .1f, y1 = p.y + 2 }, 0); }

        /// Does nothing hang on or stand at this piece of wall
        public bool Bare(Vector3 p, float r) { return Clear(new Lot { x = p.x, z = p.z, a = r, b = r, c = 1, y0 = p.y - r, y1 = p.y + r }, .1f); }

        // ---------- putting things down ----------

        /// The plan of a cave, or null for a type that is still furnished the old way
        public static CavePlan Of(Cave cave, Func<string, ModelSize> size)
        {
            var p = new CavePlan(cave, size);
            if (cave.spec.type == CaveType.RustyVein) { p.Rusty(); if (!Cave.Old) { p.OreSign(); p.Graves(); } return p; }
            if (cave.spec.type == CaveType.FloodedShaft) { p.Flooded(); if (!Cave.Old) { p.OreSign(); p.Graves(); } return p; }
            if (cave.spec.type == CaveType.FungalHollow) { p.Fungal(); if (!Cave.Old) { p.OreSign(); p.Graves(); } return p; }
            return null;
        }

        Placed Add(string model, Vector3 p, Quaternion q, Vector3 s) { var t = new Placed { model = model, p = p, q = q, s = s }; things.Add(t); return t; }
        Vector3 Corner(Lot l, float u, float v) { u *= l.a; v *= l.b; return new Vector3(l.x + u * l.c + v * l.s, 0, l.z - u * l.s + v * l.c); }

        /// Stands a thing on the floor. way = metres it keeps from every path. rough = how uneven the ground under it may be.
        public bool Stand(string model, Vector3 at, float yaw, float scale = 1, float way = .25f, float rough = .3f)
        {
            Lot lot; Vector3 g; if (!Fits(model, size(model), at, yaw, scale, way, rough, out lot, out g)) return false; lots.Add(lot); Add(model, g, Quaternion.Euler(0, yaw, 0), Vector3.one * scale); return true;
        }
        /// Is there room on the floor for a thing of this size. g = where it stands.
        bool Fits(string what, ModelSize m, Vector3 at, float yaw, float scale, float way, float rough, out Lot lot, out Vector3 g)
        {
            lot = new Lot(); if (!c.Ground(at + Vector3.up * 1.6f, out g) || Mathf.Abs(g.y - at.y) > 1.6f) return false; lot = Around(what, m, g, yaw, Vector3.one * scale);
            float low = g.y, high = g.y; Vector3 f;
            for (int u = -1; u <= 1; u++) for (int v = -1; v <= 1; v++)
                {
                    var k = Corner(lot, u, v); k.y = g.y; if (c.PathDist(k) < way) return false; if (u == 0 && v == 0) continue;
                    var q = Corner(lot, u * .85f, v * .85f); q.y = g.y + 1.1f; if (!c.Ground(q, out f)) return false; low = Mathf.Min(low, f.y); high = Mathf.Max(high, f.y);
                    q.y = g.y + Mathf.Max(.35f, m.max.y * scale * .7f); if (c.Sample(q) < .02f) return false;
                }
            if (high - low > rough) return false; g.y = low + .02f; lot.y0 = low; lot.y1 = g.y + m.max.y * scale; if (!c.Ceiling(g + Vector3.up * .5f, out f) || f.y < lot.y1 + .1f) return false;
            return Clear(lot);
        }

        /// Loose rock may lean on a wall: only its foot has to touch the ground
        public bool Rock(string model, Vector3 at, float yaw, float scale, float way = .15f)
        {
            Vector3 g, f; if (!c.Ground(at + Vector3.up * 1.6f, out g) || Mathf.Abs(g.y - at.y) > 1.6f) return false; var m = size(model); var lot = Around(model, m, g, yaw, Vector3.one * scale); float low = g.y;
            for (int u = -1; u <= 1; u++) for (int v = -1; v <= 1; v++) { var k = Corner(lot, u, v); k.y = g.y; if (c.PathDist(k) < way) return false; k = Corner(lot, u * .6f, v * .6f); k.y = g.y + 1; if (c.Sample(k) > 0 && c.Ground(k, out f)) { if (g.y - f.y > .9f) return false; low = Mathf.Min(low, f.y); } }
            if (g.y - low > .45f * scale + .15f) return false; g.y = Mathf.Lerp(g.y, low, .6f);
            // most of it has to stick out of the wall
            int free = 0; for (int u = -1; u <= 1; u++) for (int v = -1; v <= 1; v++) { var k = Corner(lot, u * .5f, v * .5f); k.y = g.y + m.max.y * scale * .5f; if (c.Sample(k) > 0) free++; } if (free < 6) return false;
            lot.y0 = low; lot.y1 = g.y + m.max.y * scale; if (!Clear(lot, .02f)) return false; lots.Add(lot); Add(model, g, Quaternion.Euler(0, yaw, 0), Vector3.one * scale); return true;
        }

        /// The wall in this direction: a point on it and the way it looks
        public bool Wall(Vector3 from, Vector3 dir, float max, out Vector3 at, out Vector3 look)
        {
            look = -dir; if (!c.March(from, dir, max, out at)) return false; var n = c.Normal(at); n.y = 0; if (n.magnitude > .3f && Vector3.Dot(n.normalized, -dir) > .3f) look = n.normalized; return true;
        }
        /// Fixes a thing to a wall
        public bool Fix(string model, Vector3 from, Vector3 dir, float max, out Placed got)
        {
            Vector3 at, look; got = null; if (!Wall(from, dir, max, out at, out look)) return false; float yaw = Facing(look); var m = size(model);
            // the wall has to be behind the whole thing, not only behind its middle
            var s = Side(look); for (int e = -1; e <= 1; e += 2) { Vector3 q; if (!c.March(at + look * .6f + s * (m.Size.x * .5f * e), -look, 1.1f, out q)) return false; }
            var lot = Around(model, m, at, yaw, Vector3.one); if (!Clear(lot)) return false; lots.Add(lot); got = Add(model, at, Quaternion.Euler(0, yaw, 0), Vector3.one); return true;
        }
        /// Something at the foot of a wall with its back to it (models with the wall on +Z)
        public bool Against(string model, Vector3 from, Vector3 dir, float max, float gap, float way = .25f, float rough = .35f)
        {
            Vector3 at, look; if (!Wall(from, dir, max, out at, out look)) return false; var p = at + look * (size(model).max.z + gap); p.y = from.y - 1.3f; return Stand(model, p, Facing(look), 1, way, rough);
        }
        public void Light(Vector3 p, string kind, float power, int of = -1, bool dead = false) { bulbs.Add(new Bulb { p = p, kind = kind, power = power, of = of, dead = dead }); }
        /// A lamp on a cable from the roof, never lower than a head
        public bool Hang(string model, Vector3 over, string kind, float power, bool dead)
        {
            Vector3 g, r; if (!c.Ground(over + Vector3.up * 1.5f, out g) || !c.Ceiling(g + Vector3.up * 1.5f, out r)) return false; float tall = -size(model).min.y, y = Mathf.Min(r.y + .05f, g.y + 3.4f + tall); if (y - tall < g.y + 2.5f) return false;
            var p = new Vector3(g.x, y, g.z); var lot = Around(model, size(model), p, 0, Vector3.one); if (!Clear(lot)) return false; lots.Add(lot); if (r.y - y > .15f) cables.Add(new[] { r + Vector3.up * .1f, p }); Add(model, p, Quaternion.Euler(0, Rf(0, 360), 0), Vector3.one); Light(p + size(model).lamp + Vector3.down * .15f, kind, power, things.Count - 1, dead); return true;
        }

        // ---------- the inspection ----------

        /// Things that stand in each other or in a way, for the tests. Empty = clean.
        public List<string> Faults()
        {
            var l = new List<string>(); for (int i = 0; i < lots.Count; i++) for (int k = 0; k < i; k++) if (!(lots[i].kept && lots[k].kept) && Meet(lots[i], lots[k])) l.Add(lots[i].what + " in " + lots[k].what);
            return l;
        }
        public int Lots { get { return lots.Count; } }
    }
}
