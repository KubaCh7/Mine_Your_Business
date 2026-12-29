// The furnishing of Fungal Hollow. Everything grows from somewhere: giants in the high groves, shelves on the walls, roots
// where many burrows meet, ferns and moss round the pools, puffballs and eggs in the blind ends. People left almost nothing.
//
// Two things lead the crew. Root arches stand only at the mouths of the Throat, so whoever follows them gets to the Mother
// cap and back. And the light is alive: hanging bulbs mark the way, and they get rarer the deeper it goes.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    public partial class CavePlan
    {
        /// Tops of the springy caps, and which things are puffballs and spore chimneys (indexes in "things")
        public readonly List<int> bounces = new List<int>();
        /// Springy caps under a ledge: which thing, and the edge it has to throw a player onto
        public readonly List<KeyValuePair<int, Vector3>> springs = new List<KeyValuePair<int, Vector3>>();
        public readonly List<int> puffs = new List<int>(), chimneys = new List<int>();
        static readonly string[] Giants = { "fh_mush_giant_c", "fh_mush_giant_b", "fh_mush_giant_a" };

        public void Fungal()
        {
            Reserve(); foreach (var p in c.pools) Keep("pool", new Vector3(p.x, p.y, p.z), p.w * .78f, -2, 1.2f); Chimneys(); Trials_();
            foreach (var r in c.rooms) if (r == c.landmark) MotherCap(r); Mouths();
            foreach (var r in c.rooms) if (r.use == RoomUse.Grove) Grove(r);
            foreach (var r in c.rooms)
            {
                if (r == c.station || r == c.landmark) continue;
                if (r.open) { Shelf(r); continue; }
                switch (r.use) { case RoomUse.Grove: break; case RoomUse.Pool: Pool(r); break; case RoomUse.Nest: Nest(r); break; case RoomUse.Roots: Knot(r); break; case RoomUse.Shaft: Sinkhole(r); break; case RoomUse.Garden: Garden(r); break; default: Den(r); break; }
            }
            foreach (var z in c.zones) Rift(z); Camp(); foreach (var t in c.tunnels) Burrow(t); foreach (var r in c.rooms) if (r != c.station) Green(r); foreach (var s in c.shafts) Bottom_(s);
        }

        // ---------- growing things ----------

        /// A mushroom taller than a man: only its foot needs ground, only its cap needs air. foot and cap are radii, neck is the height the cap starts at (0-1).
        bool Tree(string model, Vector3 at, float yaw, float scale, float foot, float neck, float way, float rough = .5f)
        {
            Vector3 g, f; if (!c.Ground(at + Vector3.up * 1.6f, out g) || Mathf.Abs(g.y - at.y) > 1.6f || c.PathDist(g) < foot + way) return false; var m = size(model); float low = g.y, high = g.y, top = m.max.y * scale;
            for (int i = 0; i < 8; i++) { var q = g + Dir(i * .785f) * foot + Vector3.up * 1.2f; if (!c.Ground(q, out f)) return false; low = Mathf.Min(low, f.y); high = Mathf.Max(high, f.y); } if (high - low > rough) return false; g.y = low + .04f;
            var cap = Around(model, m, g, yaw, Vector3.one * scale); cap.y0 = g.y + top * neck; cap.y1 = g.y + top; float R = Mathf.Max(cap.a, cap.b);
            for (int i = 0; i < 12; i++) for (int k = 1; k <= 2; k++) { var q = new Vector3(cap.x, 0, cap.z) + Dir(i * .5236f) * (R * k * .5f); q.y = Mathf.Lerp(cap.y0, cap.y1, k == 2 ? .35f : .9f); if (c.Sample(q) < .15f) return false; } if (!c.Ceiling(g + Vector3.up * .5f, out f) || f.y < cap.y1 + .25f) return false;
            var trunk = new Lot { what = model, x = g.x, z = g.z, a = foot, b = foot, c = 1, y0 = low, y1 = cap.y0 - .01f }; if (!Clear(cap, .1f) || !Clear(trunk)) return false; lots.Add(trunk); lots.Add(cap); Add(model, g, Quaternion.Euler(0, yaw, 0), Vector3.one * scale); return true;
        }
        /// Something that hangs from the roof, always above the heads
        bool Droop(string model, Vector3 over, float clear, bool lit, float power = .9f)
        {
            Vector3 g, r; if (!c.Ground(over + Vector3.up * 1.5f, out g) || !c.Ceiling(g + Vector3.up * 1.5f, out r) || c.Normal(r + Vector3.down * .2f).y > -.55f) return false; var m = size(model); float y = r.y + .1f; if (y + m.min.y < g.y + clear) return false;
            var p = new Vector3(g.x, y, g.z); var lot = Around(model, m, p, 0, Vector3.one); lot.y1 = y - .15f; if (c.Sample(p + Vector3.up * (m.min.y * .8f)) < .3f || !Clear(lot)) return false; lots.Add(lot); Add(model, p, Quaternion.Euler(0, Rf(0, 360), 0), Vector3.one).solid = false; if (lit) Light(p + Vector3.up * (m.min.y * .9f), "glow", power, things.Count - 1); return true;
        }
        /// Something that grows out of a wall. The rock has to be right behind all of it: it is pushed back until nothing hangs in the air, or it does not grow there.
        bool Cling(string model, Vector3 from, Vector3 dir, float max, out Placed got)
        {
            if (!Fix(model, from, dir, max, out got)) return false; var m = size(model); bool shelf = model.StartsWith("fh_shelf"); float gap = 0;
            for (int i = 0; i < 3; i++) for (int k = 0; k < (shelf ? 1 : 3); k++)
                {
                    float x = Mathf.Lerp(m.min.x, m.max.x, .2f + .3f * i), y = shelf ? model.EndsWith("_a") ? -.1f : Mathf.Lerp(-.1f, m.max.y * .8f, i * .5f) : m.max.y * (.15f + .37f * k), d = 0; for (; d < 1; d += .05f) if (c.Sample(got.p + got.q * new Vector3(x, y, d)) <= 0) break; gap = Mathf.Max(gap, d);
                }
            // brackets need a real wall that goes on above them, not a hump on the floor
            if (shelf && c.Sample(got.p + got.q * new Vector3(0, m.max.y + 2.8f, 1)) > 0) gap = 9;
            if (gap > (shelf ? .5f : .7f)) { things.RemoveAt(things.Count - 1); lots.RemoveAt(lots.Count - 1); got = null; return false; }
            var back = got.q * Vector3.forward * (gap * .8f); got.p += back; var lot = lots[lots.Count - 1]; lot.x += back.x; lot.z += back.z; lots.RemoveAt(lots.Count - 1); if (!Clear(lot, 0)) { things.RemoveAt(things.Count - 1); got = null; return false; } lots.Add(lot); return true; // the wall blocks keep clear of the place it takes
        }
        /// Soft green that is walked through. It leaves room for everything solid.
        bool Soft(string model, Vector3 at, float scale)
        {
            Vector3 g, f; if (!c.Ground(at + Vector3.up * 1.4f, out g) || Mathf.Abs(g.y - at.y) > 1.6f) return false; var m = size(model); float R = Mathf.Max(m.Size.x, m.Size.z) * .5f * scale, low = g.y, high = g.y; for (int i = 0; i < 6; i++) { if (!c.Ground(g + Dir(i * 1.047f) * R * .7f + Vector3.up, out f)) return false; low = Mathf.Min(low, f.y); high = Mathf.Max(high, f.y); }
            if (high - low > .22f + R * .25f || !Vacant(g, R * .62f)) return false; g.y = Mathf.Lerp(low, high, .4f); var lot = Around(model, m, g, 0, Vector3.one * scale); lot.a = lot.b = R * .6f; if (!Clear(lot, 0)) return false; lots.Add(lot); var t = Add(model, g, Quaternion.Euler(0, Rf(0, 360), 0), Vector3.one * scale); t.solid = false; t.fine = true; return true;
        }
        /// A few of a kind in a ring round a point, like mushrooms grow
        void Ring(string prefix, string[] kind, Vector3 mid, float r0, float r1, int n) { float a = Rf(0, 6.283f); for (int i = 0; i < n; i++) Soft(prefix + Any(kind), mid + Dir(a + i * 6.283f / n + Rf(-.3f, .3f)) * Rf(r0, r1), Rf(.85f, 1.2f)); }
        static readonly string[] AC = { "a", "b", "c" }, AD = { "a", "b", "c", "d" };

        void Talls(Room r, int n, float q0 = .45f, float q1 = .85f)
        {
            for (int i = 0; i < n * 8 && n > 0; i++) { Vector3 p; if (!Spot(r, q0, q1, out p) || !Tree("fh_mush_tall_" + Any(AC), p, Rf(0, 360), Rf(.8f, 1.15f), 1.15f, .5f, r.R > 11 ? -.7f : -.2f)) continue; n--; Ring("fh_mush_tiny_", AD, things[things.Count - 1].p, 1.6f, 2.3f, Ri(1, 4)); }
        }
        void Mids(Room r, int n, float q0 = .4f, float q1 = .92f) { for (int i = 0; i < n * 7 && n > 0; i++) { Vector3 p; if (Spot(r, q0, q1, out p) && Stand("fh_mush_mid_" + Any(AD), p, Rf(0, 360), Rf(.8f, 1.2f), .25f, .4f)) { n--; if (P(.5f)) Ring("fh_mush_tiny_", AD, p, 1.1f, 1.7f, 2); } } }
        /// Brackets on a wall, one above the other like steps. The lowest can be climbed.
        void Brackets(Room r, int groups)
        {
            foreach (var d in Quiet(r))
            {
                if (groups <= 0) return; Placed got, low = null; Vector3 s = Side(d) * Any(-1, 1); float turn = 1; for (int k = 0, n = Ri(3, 6); k < n; k++) { turn = -turn; if (Cling("fh_shelf_" + Any(AC), r.pos + s * (k == 0 ? 0 : turn * Rf(.7f, 1.7f)) + Vector3.up * (1.0f + k * Rf(.95f, 1.15f)), d, r.R * 1.7f, out got)) { if (low == null) low = got; } else if (k == 0) break; }
                // a glow in front of them, or in the dark they seem to hang in the air
                if (low != null) { groups--; Light(low.p - low.q * Vector3.forward * 1.9f + Vector3.up * 1.7f, "glow", .75f); }
            }
        }
        void Hangers(Room r, string prefix, string[] kind, int n, float clear, bool lit, float q1 = .8f, float power = .9f) { for (int i = 0; i < n * 7 && n > 0; i++) if (Droop(prefix + Any(kind), r.At(Rf(0, 6.283f), Rf(.05f, q1)), clear, lit, power)) n--; }
        void WallRoots(Room r, int n) { foreach (var d in Quiet(r)) { if (n <= 0) return; Placed got; if (Cling("fh_roots_wall_" + Any("a", "b"), r.pos + Vector3.up * .25f, d, r.R * 1.7f, out got)) n--; } }
        /// Fewer lights in the depth, but never none
        int Lit(Room r, int n) { return Mathf.Max(1, Mathf.RoundToInt(n * (1.15f - .6f * r.depth))); }
        /// A cap that throws a player up
        bool Bounce(Vector3 p)
        {
            if (!Stand("fh_bounce_stem", p, Rf(0, 360), 1, .9f, .3f)) return false; var t = things[things.Count - 1]; var top = t.p + Vector3.up * (size("fh_bounce_stem").max.y - .06f); var m = size("fh_bounce_cap"); var lot = Around("fh_bounce_cap", m, top, 0, Vector3.one); lot.y0 += .15f; Vector3 f;
            bool ok = Clear(lot) && c.Ceiling(top + Vector3.up, out f) && f.y - top.y > 5; for (int i = 0; i < 8; i++) if (c.Sample(top + Dir(i * .785f) * 1.5f + Vector3.up * .3f) < .1f) ok = false; if (!ok) { things.RemoveAt(things.Count - 1); lots.RemoveAt(lots.Count - 1); return false; }
            lots.Add(lot); Add("fh_bounce_cap", top, Quaternion.identity, Vector3.one); bounces.Add(things.Count - 1); return true;
        }

        // ---------- the places ----------

        /// The forest: giants first, everything smaller in their shade
        void Grove(Room r)
        {
            int n = r.R > 15 ? Ri(4, 7) : Ri(3, 5); string kin = Any(Giants); for (int i = 0; i < 90 && n > 0; i++)
            {
                Vector3 p; if (!Spot(r, .12f, .8f, out p)) continue; string g = i < 24 ? kin : Any(Giants); float s = i < 45 ? Rf(.8f, 1.05f) : Rf(.62f, .8f); if (!Tree(g, p, Rf(0, 360), s, 1.5f * s, .52f, -1.2f, .8f)) continue;
                n--; var at = things[things.Count - 1].p; Ring("fh_mush_tiny_", AD, at, 2.1f, 3, Ri(3, 6)); if (P(.6f)) Ring("fh_moss_", AC, at, 2.4f, 3.2f, 2); if (g != "fh_mush_giant_a") Light(at + Vector3.up * (size(g).max.y * s * .5f), "glow", 1.5f, things.Count - 1);
            }
            for (int i = 0, b = Ri(1, 3); i < 24 && b > 0; i++) { Vector3 p; if (Spot(r, .3f, .85f, out p) && Bounce(p)) b--; }
            Talls(r, Ri(2, 5)); Mids(r, Ri(4, 8)); Brackets(r, 2); Hangers(r, "fh_bulbs_", new[] { "b", "c" }, Lit(r, 4), 3, true); Hangers(r, "fh_vine_", AC, Ri(2, 5), 2.6f, false);
        }
        void Garden(Room r)
        {
            Talls(r, r.R > 9 ? Ri(1, 4) : Ri(0, 2)); Mids(r, Ri(2, 6)); if (P(.6f)) Brackets(r, 1); Hangers(r, "fh_bulbs_", new[] { "a", "b" }, Lit(r, 2), 2.5f, true); Hangers(r, "fh_vine_", AC, Ri(1, 4), 2.4f, false);
        }
        /// Glowing water with a green shore and light above it
        void Pool(Room r)
        {
            foreach (var p in c.pools)
            {
                if (r.Q(p.x, p.z) > 1) continue; var mid = new Vector3(p.x, r.pos.y, p.z); Light(mid + Vector3.up * .5f, "glow", 1.3f); for (int i = 0; i < 6; i++) if (Droop("fh_bulbs_" + Any("b", "c"), mid + Dir(Rf(0, 6.283f)) * Rf(0, p.w * .5f), 2.2f, true)) break;
                float a = Rf(0, 6.283f); int n = Mathf.RoundToInt(p.w * 2.6f); for (int i = 0; i < n; i++) { var q = mid + Dir(a + i * 6.283f / n) * (p.w * Rf(1.02f, 1.3f)); if (P(.55f)) Soft("fh_fern_" + Any(AC), q, Rf(.6f, .95f)); else Soft("fh_moss_" + Any(AC), q, Rf(.8f, 1.1f)); }
            }
            Mids(r, Ri(2, 4)); Talls(r, Ri(0, 2)); Hangers(r, "fh_vine_", AC, Ri(2, 5), 2.4f, false);
        }
        /// A blind end where something breeds. The best ore lies here, between the puffballs.
        void Nest(Room r)
        {
            bool eggs = false; for (int i = 0; i < 14 && !eggs; i++) { Vector3 p; if (Spot(r, .3f, .75f, out p) && Stand("fh_eggs", p, Rf(0, 360), 1, .2f, .3f)) { eggs = true; Light(p + Vector3.up * 1.1f, "warm", .8f, things.Count - 1); } }
            for (int i = 0, n = Ri(2, 5); i < 30 && n > 0; i++) { Vector3 p; if (Spot(r, .3f, .88f, out p) && Stand("fh_puff", p, Rf(0, 360), Rf(.75f, 1.1f), .3f, .35f)) { puffs.Add(things.Count - 1); n--; } }
            Hangers(r, "fh_roots_hang_", AC, Ri(2, 5), 2.3f, false); Hangers(r, "fh_bulbs_", new[] { "a" }, 1, 2.3f, true, .6f, .7f); Mids(r, Ri(1, 3));
        }
        /// Many burrows meet here and roots hold the roof
        void Knot(Room r)
        {
            WallRoots(r, Ri(2, 5)); Hangers(r, "fh_roots_hang_", AC, Ri(3, 7), 2.4f, false); for (int i = 0, n = Ri(1, 3); i < 16 && n > 0; i++) { Vector3 p; if (Spot(r, .4f, .8f, out p) && Stand("fh_root_floor_" + Any("a", "b"), p, Rf(0, 360), Rf(.75f, 1), .1f, .45f)) n--; }
            Hangers(r, "fh_bulbs_", new[] { "a", "b" }, Lit(r, 2), 2.4f, true, .7f, 1.1f); Mids(r, Ri(1, 3));
        }
        void Sinkhole(Room r)
        {
            Shaft s = null; foreach (var x in c.shafts) if (x.host == r) s = x; if (s == null) return; Light(s.floor + Vector3.up * 2.2f, "crysa", 1.4f); Light(s.mouth + Vector3.up * 2.4f, "glow", 1.2f);
            WallRoots(r, 2); for (int i = 0; i < 9; i++) Soft("fh_fern_" + Any(AC), s.mouth + Dir(i * .698f) * (s.radius + Rf(1.2f, 1.9f)), Rf(.5f, .75f)); Hangers(r, "fh_roots_hang_", AC, Ri(2, 5), 2.6f, false); Mids(r, Ri(2, 5)); Hangers(r, "fh_bulbs_", new[] { "b" }, 1, 2.6f, true);
        }
        void Bottom_(Shaft s) { Pocket(s); for (int i = 0; i < 10; i++) { Vector3 p; if (Spot(s.room, .4f, .95f, out p)) Soft("fh_mush_tiny_" + Any(AD), p, Rf(.9f, 1.3f)); } }
        /// Side rooms behind an obstacle, and the way out
        void Den(Room r) { Mids(r, Ri(2, 5)); Hangers(r, "fh_bulbs_", new[] { "a", "b" }, 1, 2.3f, true); Hangers(r, "fh_vine_", AC, Ri(1, 3), 2.3f, false); if (r.pocket) Crystals(r, 1, .8f); }
        /// An island in the rift: one mushroom on it, so it is seen from afar
        void Shelf(Room r)
        {
            bool tall = false; for (int i = 0; i < 16 && !tall; i++) { Vector3 p; if (Spot(r, .3f, .75f, out p)) tall = P(.35f) && Tree("fh_mush_giant_a", p, Rf(0, 360), Rf(.55f, .75f), 1.1f, .52f, .2f) || Tree("fh_mush_tall_" + Any(AC), p, Rf(0, 360), Rf(.9f, 1.2f), 1.15f, .5f, .2f); if (tall) Light(things[things.Count - 1].p + Vector3.up * 2.2f, "glow", 1.4f, things.Count - 1); }
            Mids(r, Ri(1, 4), .3f, .8f); if (P(.3f)) for (int i = 0; i < 6; i++) { Vector3 p; if (Spot(r, .3f, .7f, out p) && Bounce(p)) break; }
        }
        /// The rift is lit from below: a forest on its floor, seen from every arch
        void Rift(Zone z)
        {
            bool deep = z.bottom == Bottom.Abyss; int lights = Ri(5, 8); for (int i = 0; i < 40 && lights > 0; i++) { var p = z.At(Rf(0, 6.283f), Rf(.1f, .8f)); p.y = c.BedAt(z, p.x, p.z) + (deep ? 9 : 4); bool near = c.Sample(p) < 1; foreach (var b in bulbs) if ((b.p - p).sqrMagnitude < 144) near = true; if (near) continue; lights--; Light(p, "glow", deep ? 1.3f : 1.9f); }
            for (int i = 0, n = Ri(5, 9); i < 120 && n > 0; i++)
            {
                var p = z.At(Rf(0, 6.283f), Rf(.1f, .92f)); p.y = c.BedAt(z, p.x, p.z); if (p.y < Cave.River(z) + .3f) continue; bool path = false; foreach (var d in c.descents) foreach (var q in d) if (Dist2(q, p) < 5) path = true; if (path) continue;
                if (!deep && Tree(Any(Giants), p, Rf(0, 360), Rf(.55f, .95f), 1.3f, .52f, .3f, 1)) n--; else if (!deep && Tree("fh_mush_tall_" + Any(AC), p, Rf(0, 360), Rf(.9f, 1.3f), 1.15f, .5f, .3f, .6f)) n--;
            }
            // brackets on the walls, high and low, to give the darkness a size
            float mid = (z.floor + z.top) * .5f; for (int i = 0, n = 10; i < 50 && n > 0; i++) { var d = Dir(Rf(0, 6.283f)); var p = z.At(Rf(0, 6.283f), .7f); p.y = Rf(z.floor + 4, mid + 5); Placed got; if (c.Sample(p) > 0 && Cling("fh_shelf_" + Any(AC), p, Flat(p - z.pos), 18, out got)) n--; }
        }
        /// The end of the way: the Mother cap in the middle of the biggest hall, her children all round
        void MotherCap(Room r)
        {
            Vector3 g; if (!c.Ground(r.pos + Vector3.up * 2.5f, out g)) g = r.pos; float low = g.y; Vector3 f; for (int i = 0; i < 10; i++) if (c.Ground(g + Dir(i * .628f) * 3.2f + Vector3.up * 2, out f)) low = Mathf.Min(low, f.y); g.y = low + .1f;
            // as big as the hall allows: the cap must not touch rock anywhere
            var m = size("fh_mother"); float s = 1.15f; for (; s > .55f; s -= .05f) { bool ok = true; for (int i = 0; i < 16 && ok; i++) for (int k = 0; k < 4; k++) { var q = g + Dir(i * .3927f) * (m.max.x * s * (k == 0 ? 1.05f : k == 1 ? .95f : k == 2 ? .7f : .3f)); q.y = g.y + m.max.y * s * (k == 0 ? .68f : k == 1 ? .82f : k == 2 ? .95f : 1.02f); if (c.Sample(q) < .1f) { ok = false; break; } } if (ok) break; }
            float yaw = Rf(0, 360); var cap = Around("fh_mother", m, g, yaw, Vector3.one * s); cap.y0 = g.y + m.max.y * s * .55f; lots.Add(cap); lots.Add(new Lot { what = "fh_mother", x = g.x, z = g.z, a = 3.4f * s, b = 3.4f * s, c = 1, y0 = g.y - 1, y1 = cap.y0 }); Add("fh_mother", g, Quaternion.Euler(0, yaw, 0), Vector3.one * s);
            for (int i = 0; i < 4; i++) Light(g + Dir(i * 1.571f + .6f) * (6.5f * s) + Vector3.up * (10 * s), "glow", 1.9f, things.Count - 1); Light(g + Vector3.up * 4.5f, "glow", 1.5f);
            Talls(r, Ri(5, 9), .5f, .92f); Mids(r, Ri(8, 14), .35f, .95f); Brackets(r, 3); for (int i = 0; i < 20; i++) { Vector3 p; if (Spot(r, .45f, .85f, out p) && Bounce(p)) break; } Crystals(r, Ri(3, 6), 1.2f); Hangers(r, "fh_vine_", new[] { "b", "c" }, 6, 4, false, .9f);
        }
        /// Somebody has been here before. One place in the whole warren, never close to the train.
        void Camp()
        {
            var l = c.rooms.FindAll(r => !r.open && !r.pocket && r.depth > .35f && (r.use == RoomUse.Pool || r.use == RoomUse.Garden || r.use == RoomUse.Roots)); for (int k = 0; k < 12 && l.Count > 0; k++) { var r = l[Ri(0, l.Count)]; foreach (var d in Quiet(r)) if (Against("fh_camp", r.pos + Vector3.up * 1.3f, d, r.R * 1.7f, .25f)) { var t = things[things.Count - 1]; Light(t.p + t.q * size("fh_camp").lamp + Vector3.up * .15f, "lantern", 1, things.Count - 1); return; } }
        }

        // ---------- the obstacles ----------

        /// A cap under every ledge that is jumped, puffballs asleep along the burrows where nobody may run
        void Trials_()
        {
            foreach (var t in c.tunnels)
            {
                Vector3 g; if (t.bar == Bar.Spring)
                {
                    var d = Flat(t.p1 - t.p0); var m = size("fh_bounce_stem"); for (float back = 1.5f; back < 3.2f; back += .4f) { if (!c.Ground(t.p0 - d * back + Vector3.up * 1.4f, out g) || Mathf.Abs(g.y - t.p0.y) > .9f) continue; float yaw = Rf(0, 360); Add("fh_bounce_stem", g, Quaternion.Euler(0, yaw, 0), Vector3.one); var top = g + Vector3.up * (m.max.y - .06f); Add("fh_bounce_cap", top, Quaternion.identity, Vector3.one); foreach (var lot in new[] { Around("fh_bounce_cap", size("fh_bounce_cap"), top, 0, Vector3.one), Around("fh_bounce_stem", m, g, yaw, Vector3.one) }) { var own = lot; own.kept = true; lots.Add(own); } springs.Add(new KeyValuePair<int, Vector3>(things.Count - 1, t.p1)); break; }
                    Light(t.p1 + Vector3.up * 1.6f, "glow", 1.1f); var s = Side(d); for (int e = -1; e <= 1; e += 2) Soft("fh_mush_tiny_" + Any(AD), t.p1 + d * .5f + s * (e * 1.3f), 1.1f);
                }
                else if (t.bar == Bar.Puff)
                {
                    float gone = 2, e = Any(-1, 1); for (int i = Mathf.Max(1, t.from + 2); i < Mathf.Min(t.to - 1, t.pts.Count - 1); i++)
                    {
                        gone += Vector3.Distance(t.pts[i], t.pts[i - 1]); if (gone < 2.4f) continue; var s = Side(Flat(t.pts[i + 1] - t.pts[i - 1])) * e; Vector3 at, look; if (!Wall(t.pts[i] + Vector3.up * .8f, s, 6, out at, out look)) continue; var p = at + look * 1; p.y = t.pts[i].y; if (!Stand("fh_puff", p, Rf(0, 360), Rf(.65f, .9f), -99, .45f)) continue; puffs.Add(things.Count - 1); gone = 0; e = -e; if (P(.4f)) Light(things[things.Count - 1].p + Vector3.up * 1.2f, "green", .4f);
                    }
                }
            }
        }

        // ---------- the burrows ----------

        /// Where the spores come out there stands a chimney, so nobody is surprised twice
        void Chimneys() { foreach (var h in c.hazards) { if (Stand("fh_spores", h.pos, Rf(0, 360), Rf(.8f, 1), -99, .7f)) { chimneys.Add(things.Count - 1); if (P(.6f)) Light(things[things.Count - 1].p + Vector3.up * 1.6f, "glow", .7f, things.Count - 1); } else Keep("vent", h.pos, .8f); } }
        /// Root arches at both ends of every burrow of the Throat
        void Mouths()
        {
            var m = size("fh_root_arch"); foreach (var t in c.tunnels)
            {
                if (!c.gullet.Contains(t)) continue; for (int end = 0; end < 2; end++) for (int step = 1; step < 5; step++)
                    {
                        int i = end == 0 ? t.from + step : t.to - step; if (i < 1 || i > t.pts.Count - 2 || i <= t.from || i >= t.to) break; var d = Flat(t.pts[i + 1] - t.pts[i - 1]); var s = Side(d); Vector3 g, a, b, r; if (!c.Ground(t.pts[i] + Vector3.up * 1.4f, out g)) continue; var e = g + Vector3.up * 1.6f; if (!c.March(e, s, 6, out a) || !c.March(e, -s, 6, out b) || !c.Ceiling(e, out r)) continue;
                        float w = Dist2(a, b), k = (w + .7f) / m.Size.x; if (k < .72f || k > 1.3f) continue; var p = (a + b) * .5f; p.y = g.y; float high = Mathf.Min(k, (r.y - g.y + .5f) / m.max.y); if (high < .72f) continue; float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; bool ok = true; var legs = new Lot[2]; for (int q = 0; q < 2; q++) { var x = p + s * ((q * 2 - 1) * (w * .5f - .25f)); legs[q] = new Lot { what = "fh_root_arch", x = x.x, z = x.z, a = .55f, b = .55f, c = 1, y0 = g.y - .5f, y1 = g.y + 3 }; if (!Clear(legs[q])) ok = false; } if (!ok) continue;
                        lots.Add(legs[0]); lots.Add(legs[1]); Add("fh_root_arch", p, Quaternion.Euler(0, yaw, 0), new Vector3(k, high, Mathf.Min(1, k))); break;
                    }
            }
        }
        /// Bulbs light the Throat all the way, the side burrows only here and there. Tiny mushrooms grow along the foot of the walls, more of them in the depth.
        void Burrow(Tunnel t)
        {
            if (t.way != Way.Gorge || t.a == c.station || t.b == c.station) { if (t.way == Way.Gorge && c.station != null) for (int i = t.from + 1; i < t.to; i += 3) if (Droop("fh_bulbs_b", t.pts[i], 2.6f, true, 1.1f)) break; return; }
            bool main = c.gullet.Contains(t); float depth = (t.a.depth + t.b.depth) * .5f, every = (main ? 11 : 18) + depth * (main ? 5 : 12), dark = every * Rf(.45f, .9f), green = Rf(0, 3);
            for (int i = Mathf.Max(1, t.from + 1); i < t.to; i++)
            {
                float l = Vector3.Distance(t.pts[i], t.pts[i - 1]); dark += l; green += l; var d = Flat(t.pts[i + 1] - t.pts[i - 1]); var s = Side(d); Vector3 at, look;
                if (dark > every && !t.tight) { for (int k = 0; k < 4; k++) if (Droop("fh_bulbs_" + (k < 2 ? "b" : "a"), t.pts[i] + s * (Rf(-.3f, .3f) * t.width), 2.25f, true, main ? 1 : .8f)) { dark = 0; break; } }
                if (green < Mathf.Lerp(2.6f, 1.5f, depth) || t.bar != Bar.None && Dist2(t.pts[i], t.mid) < 9) continue; green = 0; float e = Any(-1, 1); if (!Wall(t.pts[i] + Vector3.up * .8f, s * e, 6, out at, out look)) continue; var p = at + look * Rf(.35f, .6f); p.y = t.pts[i].y;
                if (P(.68f)) Soft("fh_mush_tiny_" + Any(AD), p, Rf(.8f, 1.15f)); else Soft("fh_moss_" + Any(AC), p, Rf(.6f, .85f)); if (P(.16f)) Droop("fh_vine_a", t.pts[i] + s * (Rf(-.32f, .32f) * t.width), 2.2f, false);
                if (P(.10f) && !t.tight) { Placed got; Cling("fh_shelf_" + Any(AC), t.pts[i] + Vector3.up * Rf(2.6f, 3), s * -e, 6, out got); }
            }
        }
        /// Moss along the walls, ferns where the floor is open, a few stones
        void Green(Room r)
        {
            int n = Mathf.RoundToInt(r.R * (.7f + r.moss)); for (int i = 0; i < n; i++) { Vector3 p; if (Spot(r, .72f, .97f, out p)) Soft((P(.6f) ? "fh_moss_" : "fh_fern_") + Any(AC), p, Rf(.7f, 1.1f)); }
            for (int i = 0; i < n; i++) { Vector3 p; if (Spot(r, .3f, .95f, out p)) Soft("fh_mush_tiny_" + Any(AD), p, Rf(.8f, 1.2f)); } Boulders(r, Ri(1, r.R > 12 ? 5 : 3), .6f, 1.1f);
        }
    }
}
