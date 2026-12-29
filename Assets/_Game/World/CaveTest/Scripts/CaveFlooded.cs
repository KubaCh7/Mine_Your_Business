// FLOODED SHAFT: a drowned waterworks. One sheet of water runs through the whole cave.
//
// The crew comes in high and dry, walks down through a gallery and looks from a quay over the first lake. From there two
// nets lie on top of each other. On land: quays at the walls, islands, causeways, stone arches and dry tunnels past the
// pump rooms. In the water: a waterway with a current that carries a swimmer from the first lake through every hall to
// the great lake, fast on the way in, slow on the way out. The farther in, the lower the islands lie, so when the water
// rises they go under first, and the way home becomes a swim. The quays and the tunnels between the halls stay dry.
//
// The halls are strung together after one of four plans and furnished in one of four manners each.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// A line the water flows along, downstream. cut: it is a channel carved through the rock, otherwise it crosses a lake
    public class Canal { public readonly List<Vector3> pts = new List<Vector3>(); public float half = 2.6f, speed; public bool cut; public Vector3 lo, hi; }

    public partial class Cave
    {
        /// How much the water may rise during a shift, and how high above it the quays and the tunnels lie at the start
        public const float Rise_ = 2.3f; const float QuayLow = 3, QuayHigh = 3.7f;
        const float Lane = 13;                      // metres between the middle of a quay and the mouth of the channel beside it

        public readonly List<Canal> canals = new List<Canal>();
        /// Slopes out of the water: from the ground of an island down to the bed
        public readonly List<List<Vector3>> beaches = new List<List<Vector3>>();
        /// Stone columns in the lakes: x, z, radius in w, height of nothing in y
        public readonly List<Vector4> columns = new List<Vector4>();

        enum Manner { Causeway, Shore, Archipelago, Bridges }
        class Pool { public Zone z; public float rank; public Manner manner; public bool last; public readonly List<Vector3> ins = new List<Vector3>(), outs = new List<Vector3>(); public readonly List<Canal> lines = new List<Canal>(); }
        /// The passage between two halls: a dry tunnel from quay to quay and a channel beside it
        class Reach { public Pool a, b; public Room qa, qb; public Vector3 ma, mb, n; public float side; public bool shared; public Tunnel walk; }
        readonly List<Pool> basins = new List<Pool>(); readonly List<Reach> reaches = new List<Reach>(); Room entry, gallery;

        // ---------- layout ----------

        bool Flood()
        {
            canals.Clear(); beaches.Clear(); columns.Clear(); basins.Clear(); reaches.Clear(); ways = new Bag<Way>(rnd, Way.Ramp, Way.Ramp, Way.Arch); entry = gallery = null;
            if (!Basins()) return false;
            foreach (var r in reaches) if (!Quays(r)) return false;
            if (!Entry()) return false;
            foreach (var p in basins) { if (!Lines(p)) return false; Isles(p); if (!Causeways(p)) return false; }
            foreach (var r in reaches) PumpRoom(r);
            if (!Nooks() || !Fits()) return false;
            Bypasses(Ri(1, 4)); FloodLevel();
            foreach (var p in basins) if (p.z.floor > waterline - 5) return false;
            Paths(); Humps(); Channels(); Columns();
            landmark.name = spec.hall; vault.name = spec.vaultName;
            Depths(); Lairs(); return true;
        }

        Pool Basin(Vector3 p, float a, float ratio, float turn)
        {
            var z = new Zone { id = zones.Count, pos = p, a = a, b = a * ratio, turn = turn, sky = Rf(11, 15) + a * .12f, bottom = Bottom.Basin, exit = true };
            foreach (var o in basins) if (Spread(o.z, z) < 8) return null;
            zones.Add(z); var h = new Pool { z = z }; basins.Add(h); return h;
        }
        /// Metres of rock between two halls
        static float Spread(Zone a, Zone b) { var u = To(a.pos, b.pos); return D2(a.pos, b.pos) - (a.Ext(u) + b.Ext(-u)) * 1.12f; }
        /// The next hall in a direction
        Pool Next(Pool from, float heading, float a, float ratio, float gap)
        {
            float turn = heading + (Chance(.5f) ? 0 : 1.5708f) + Rf(-.35f, .35f); var d = Turned(heading); var shape = new Zone { a = a, b = a * ratio, turn = turn };
            return Basin(from.z.pos + d * ((from.z.Ext(d) + shape.Ext(-d)) * 1.12f + gap), a, ratio, turn);
        }
        void Join(Pool a, Pool b) { reaches.Add(new Reach { a = a, b = b, side = Chance(.5f) ? 1 : -1, shared = Chance(.6f) }); }

        bool Basins()
        {
            // the plan is drawn once and kept for a while, or the easy ones would win every time
            if (planned % 40 == 0) plan = Ri(0, 4); planned++; float h = Rf(0, 6.283f), s = Chance(.5f) ? 1 : -1; Pool great; var first = Basin(Vector3.zero, Rf(22, 26), Rf(.76f, .92f), Rf(0, 3.14f));
            if (plan == 0)
            {
                // Chain: one hall after the other, in an S or a hook
                float t1 = h + s * Rf(.5f, 1.1f), t2 = t1 + (Chance(.5f) ? s : -s) * Rf(.5f, 1.1f);
                var m1 = Next(first, h, Rf(25, 30), Rf(.62f, .85f), Rf(12, 19)); if (m1 == null) return false; var m2 = Next(m1, t1, Rf(24, 30), Rf(.62f, .85f), Rf(12, 19)); if (m2 == null) return false;
                great = Next(m2, t2, Rf(41, 47), Rf(.68f, .8f), Rf(13, 20)); if (great == null) return false; Join(first, m1); Join(m1, m2); Join(m2, great); great.last = true;
            }
            else if (plan == 1 || plan == 3)
            {
                // Ring: two arms that meet again in the great lake. Delta: the same behind a second hall
                var root = first; bool delta = plan == 3; if (delta) { root = Next(first, h, Rf(22, 26), Rf(.65f, .85f), Rf(11, 16)); if (root == null) return false; Join(first, root); }
                float k = delta ? 21 : 25; var l = Next(root, h + Rf(.75f, 1.05f), Rf(k, k + 4), Rf(.65f, .85f), Rf(12, 18)); var r = l == null ? null : Next(root, h - Rf(.75f, 1.05f), Rf(k, k + 4), Rf(.65f, .85f), Rf(12, 18)); if (r == null) return false;
                float a = delta ? Rf(35, 40) : Rf(40, 46), ratio = Rf(.68f, .82f); great = null;
                for (int i = 0; i < 80 && great == null; i++)
                {
                    var z = new Zone { a = a, b = a * ratio, turn = h + 1.5708f + Rf(-.3f, .3f), pos = root.z.pos + Turned(h + Rf(-.25f, .25f)) * Rf(70, 135) }; float u = Spread(l.z, z), v = Spread(r.z, z);
                    if (u > 9 && u < 24 && v > 9 && v < 24 && Spread(root.z, z) > 10) great = Basin(z.pos, a, ratio, z.turn);
                }
                if (great == null) return false; Join(root, l); Join(root, r); Join(l, great); Join(r, great); great.last = true;
            }
            else
            {
                // Lagoon: the great lake comes early, smaller and deeper halls hang on it
                great = Next(first, h, Rf(41, 47), Rf(.70f, .82f), Rf(13, 19)); if (great == null) return false; Join(first, great); float a = h + Rf(.7f, 1.2f), b = h - Rf(.7f, 1.2f);
                var l = Next(great, a, Rf(23, 28), Rf(.65f, .85f), Rf(12, 18)); var r = l == null ? null : Next(great, b, Rf(23, 28), Rf(.65f, .85f), Rf(12, 18)); if (r == null) return false; Join(great, l); Join(great, r); l.last = r.last = true;
                if (Spread(l.z, r.z) < 26 && Chance(.6f)) { Join(l, r); l.last = false; }
            }
            greatPool = great; for (int i = 0; i < basins.Count; i++) basins[i].rank = i / (basins.Count - 1f); if (plan == 2) great.rank = .6f;
            var bag = new Bag<Manner>(rnd, Manner.Causeway, Manner.Shore, Manner.Archipelago, Manner.Bridges); foreach (var p in basins) p.manner = bag.Next(); return true;
        }
        Pool greatPool; int planned;

        /// An island or a shelf in a hall. Null when something is in the way
        Room Isle(Pool p, Vector3 at, float r, RoomUse use, float gap = 4.5f)
        {
            foreach (var o in p.z.rooms) if (D2(o.pos, at) < (o.R + r) * 1.12f + gap) return null; foreach (var l in p.lines) if (Off(l, at) < r * 1.2f + l.half + .6f) return null;
            var m = Add(use == RoomUse.Hall ? RoomKind.Landmark : RoomKind.Medium, p.z, at, r, true); m.use = use; return m;
        }
        /// Metres from a point to the middle of a channel
        static float Off(Canal c, Vector3 p) { float m = 1e9f, t; for (int i = 1; i < c.pts.Count; i++) m = Mathf.Min(m, SegD(p, c.pts[i - 1], c.pts[i], out t)); return m; }
        static float Off(List<Vector3> l, Vector3 a, Vector3 b) { float m = 1e9f; for (int i = 0; i <= 12; i++) { var p = Vector3.Lerp(a, b, i / 12f); float t; for (int k = 1; k < l.Count; k++) m = Mathf.Min(m, SegD(p, l[k - 1], l[k], out t)); } return m; }

        /// Two quays that look at each other through the rock, and the mouths of the channel next to them
        bool Quays(Reach r)
        {
            var u = To(r.a.z.pos, r.b.z.pos); r.n = new Vector3(-u.z, 0, u.x) * r.side; float ra = Rf(5, 6), rb = Rf(5, 6);
            var qa = Rim(r.a.z, u, r.n * (Lane * .5f)); var qb = Rim(r.b.z, -u, r.n * (Lane * .5f)); r.ma = Rim(r.a.z, u, -r.n * (Lane * .5f)); r.mb = Rim(r.b.z, -u, -r.n * (Lane * .5f));
            foreach (var o in reaches) if (o != r) { if (o.a == r.a && o.qa != null && D2(o.ma, r.ma) < 13 || o.b == r.a && o.qb != null && D2(o.mb, r.ma) < 13 || o.a == r.b && o.qa != null && D2(o.ma, r.mb) < 13 || o.b == r.b && o.qb != null && D2(o.mb, r.mb) < 13) return false; }
            foreach (var o in r.a.z.rooms) if (D2(o.pos, r.ma) < o.R * 1.2f + 4) return false; foreach (var o in r.b.z.rooms) if (D2(o.pos, r.mb) < o.R * 1.2f + 4) return false;
            foreach (var o in reaches) if (o.qa != null && o != r) if (o.a == r.a && D2(o.ma, qa) < ra * 1.2f + 4 || o.b == r.a && D2(o.mb, qa) < ra * 1.2f + 4 || o.a == r.b && D2(o.ma, qb) < rb * 1.2f + 4 || o.b == r.b && D2(o.mb, qb) < rb * 1.2f + 4) return false;
            r.qa = Isle(r.a, qa, ra, RoomUse.Quay, 3); r.qb = Isle(r.b, qb, rb, RoomUse.Quay, 3); if (r.qa == null || r.qb == null) return false; float g = Gap(r.qa, r.qb); if (g < 9 || g > 48) return false;
            r.a.outs.Add(r.ma - u * 1.5f); r.b.ins.Add(r.mb + u * 1.5f); r.walk = Bore(r.qa, r.qb, Rf(4.4f, 5), Rf(4.6f, 5.4f), false); return true;
        }
        /// The point at the wall of a hall in a direction, moved aside
        static Vector3 Rim(Zone z, Vector3 u, Vector3 aside) { var p = z.pos + aside; float lo = 0, hi = 99; for (int i = 0; i < 24; i++) { float m = (lo + hi) * .5f; var q = p + u * m; if (z.Q(q.x, q.z) < .93f) lo = m; else hi = m; } return p + u * lo; }

        /// The way in: train stop, gallery, and the first quay high over the water
        bool Entry()
        {
            var p = basins[0]; var away = Vector3.zero; foreach (var o in basins) if (o != p) away += To(o.z.pos, p.z.pos); float h = Mathf.Atan2(away.z, away.x);
            for (int i = 0; i < 40; i++)
            {
                var d = Turned(h + Rf(-1.1f, 1.1f)); var at = Rim(p.z, d, Vector3.zero); float r = Rf(6, 7); bool ok = true; foreach (var m in p.ins) if (D2(m, at) < r + 9) ok = false; foreach (var m in p.outs) if (D2(m, at) < r + 9) ok = false; if (!ok) continue;
                float R = Rf(7, 8.6f), a = Mathf.Atan2(d.z, d.x) + Rf(-.45f, .45f); var u = Turned(a); var g = at + u * (r + Rf(17, 23) + R); if (!Clear_(g, R, 6)) continue;
                float b = a + Rf(.35f, .95f) * (Chance(.5f) ? 1 : -1); var v = Turned(b); var s = g + v * (R + Rf(17, 24) + 10); if (!Clear_(s, 10, 9)) continue;
                entry = Isle(p, at, r, RoomUse.Quay, 3); if (entry == null) continue;
                gallery = Hall(RoomKind.Medium, g, R, R * Rf(.8f, .95f), Rf(6, 7.5f), Shape.Box, a); gallery.use = RoomUse.Pump; station = Hall(RoomKind.Station, s, 10, 8.5f, 8, Shape.Dome, 0);
                Bore(gallery, station, 6, 5.6f, false); Bore(gallery, entry, 5.4f, 5, false); p.ins.Insert(0, at - d * (r * 1.2f + 5)); return true;
            }
            return false;
        }

        // ---------- in the halls ----------

        /// The current across a hall, from every mouth where water comes in to every one where it leaves
        bool Lines(Pool p)
        {
            var z = p.z; Vector3 g; bool great = p == greatPool;
            if (great)
            {
                // the island of the landmark comes first, the current goes round it
                for (int i = 0; i < 200 && landmark == null; i++) { var at = z.At(Rf(0, 6.283f), Rf(0, .5f)); bool ok = true; foreach (var m in p.ins) if (D2(m, at) < 21) ok = false; foreach (var m in p.outs) if (D2(m, at) < 21) ok = false; if (ok) landmark = Isle(p, at, Rf(9, 11), RoomUse.Hall, 8); }
                if (landmark == null) return false;
            }
            if (p.last)
            {
                // the end of the waterway: a slow turn, round the landmark or round the middle of the hall
                float r = great ? landmark.R * 1.2f + 5 : Mathf.Min(z.b * .3f, 7); g = great ? landmark.pos : z.pos; var ring = new Canal { half = great ? 3.2f : 3, speed = .9f }; for (int i = 0; i <= 28; i++) ring.pts.Add(g + Turned(i * 6.2832f / 28) * r);
                foreach (var v in ring.pts) { if (z.Q(v.x, v.z) > .86f) return false; foreach (var o in z.rooms) if (o != landmark && D2(o.pos, v) < o.R * 1.2f + ring.half) return false; }
                foreach (var m in p.ins) { var to = To(g, m); var end = g + new Vector3(to.x * .55f + to.z * .83f, 0, to.z * .55f - to.x * .83f).normalized * r; if (!Line(p, m, end, .9f)) return false; }
                p.lines.Add(ring); canals.Add(ring); return true;
            }
            foreach (var a in p.ins) foreach (var b in p.outs) if (!Line(p, a, b, Rf(.7f, 1.1f))) return false;
            return true;
        }
        /// A bent line between two points of a hall that keeps off everything standing there
        bool Line(Pool p, Vector3 a, Vector3 b, float speed)
        {
            for (int k = 0; k < 40; k++)
            {
                var mid = (a + b) * .5f; var u = To(a, b); var c = Vector3.Lerp(mid, p.z.pos, Rf(0, .7f)) + new Vector3(-u.z, 0, u.x) * Rf(-1, 1) * Mathf.Min(D2(a, b) * .7f, p.z.b * .8f); var l = new Canal { half = 2.6f, speed = speed }; int n = Mathf.Max(4, Mathf.CeilToInt((D2(a, c) + D2(c, b)) * .8f)); bool ok = true;
                for (int i = 0; i <= n && ok; i++) { float t = i / (float)n; var q = a * ((1 - t) * (1 - t)) + c * (2 * t * (1 - t)) + b * (t * t); l.pts.Add(q); if (p.z.Q(q.x, q.z) > .95f) ok = false; foreach (var o in p.z.rooms) if (D2(o.pos, q) < o.R * 1.2f + l.half + .4f) ok = false; }
                if (!ok) continue; p.lines.Add(l); canals.Add(l); return true;
            }
            return false;
        }
        /// The islands. Where they lie and how big they are makes the manner of the hall
        void Isles(Pool p)
        {
            var z = p.z; float area = z.a * z.b * 3.14f; int want = Mathf.Max(2, Mathf.RoundToInt(area / (p.manner == Manner.Archipelago ? 430 : p.manner == Manner.Shore ? 620 : 560)));
            // a hall with one quay needs somewhere to go to
            for (int i = 0; i < 500 && want > 0; i++)
            {
                Vector3 at; float r;
                if (p.manner == Manner.Shore) { bool rim = Chance(.8f); at = z.At(Rf(0, 6.283f), rim ? Rf(.84f, .95f) : Rf(0, .5f)); r = rim ? Rf(5, 7) : Rf(6, 8); }
                else if (p.manner == Manner.Causeway) { at = z.At(Rf(0, 6.283f), Mathf.Sqrt(Rf(0, .75f))); r = Rf(5, 8); }
                else if (p.manner == Manner.Archipelago) { at = z.At(Rf(0, 6.283f), Mathf.Sqrt(Rf(0, .85f))); r = Rf(4.2f, 5.8f); }
                else { at = z.At(Rf(0, 6.283f), Rf(.3f, .94f)); r = Rf(4.8f, 7); }
                if (Isle(p, at, r, RoomUse.Isle, p.manner == Manner.Archipelago ? 4 : 5.5f) != null) want--;
            }
        }
        bool OverWater(Pool p, Vector3 a, Vector3 b) { foreach (var l in p.lines) for (int i = 1; i < l.pts.Count; i++) if (Crosses(a, b, l.pts[i - 1], l.pts[i])) return true; return false; }
        /// What a crossing would cost, 999 = not possible
        float Toil(Pool p, Room a, Room b)
        {
            float g = Gap(a, b), c = g, t; if (g > 29) return 999; foreach (var o in p.z.rooms) if (o != a && o != b && SegD(o.pos, a.pos, b.pos, out t) < o.R * 1.15f + 3.2f) return 999;
            foreach (var e in tunnels) if (e.a.zone == p.z && e.b.zone == p.z) { if (e.a == a && e.b == b || e.a == b && e.b == a) return 999; if (e.a != a && e.b != a && e.a != b && e.b != b) { if (Crosses(a.pos, b.pos, e.a.pos, e.b.pos)) return 999; } else { var s = e.a == a || e.b == a ? a : b; if (Vector3.Dot(To(s.pos, s == a ? b.pos : a.pos), To(s.pos, e.a == s ? e.b.pos : e.a.pos)) > .86f) return 999; } }
            for (float k = .1f; k < 1; k += .1f) { var q = Vector3.Lerp(a.pos, b.pos, k); if (p.z.Q(q.x, q.z) > .97f) return 999; }
            if (OverWater(p, a.pos, b.pos)) { if (g < 9) return 999; c += 8; } return c;
        }
        void Cross(Pool p, Room a, Room b, bool loop)
        {
            float g = Gap(a, b); Way w = p.manner == Manner.Bridges ? (Chance(.6f) ? Way.Bridge : Way.Arch) : p.manner == Manner.Archipelago ? (Chance(.5f) ? Way.Arch : Way.Ramp) : Way.Ramp;
            if (OverWater(p, a.pos, b.pos) || a == landmark || b == landmark) w = g > 11 && Chance(p.manner == Manner.Bridges ? .35f : .7f) ? Way.Arch : Way.Bridge; if (g < 6.5f || w == Way.Bridge && g > 24) w = w == Way.Bridge && g > 24 ? Way.Arch : g < 6.5f ? Way.Ramp : w;
            var t = Link(a, b, w, loop); if (w == Way.Arch) t.width = Rf(3.4f, 4.4f); if (w == Way.Ramp) t.width = Rf(3.8f, 5);
        }
        /// Joins the islands of a hall with the shortest net, then adds a way round
        bool Causeways(Pool p)
        {
            var z = p.z; var inn = new List<Room> { z.rooms[0] }; var outs = new List<Room>(z.rooms); outs.RemoveAt(0);
            while (outs.Count > 0)
            {
                Room ba = null, bb = null; float bc = 900; foreach (var u in inn) foreach (var v in outs) { float c = Toil(p, u, v); if (c < bc) { bc = c; ba = u; bb = v; } }
                if (ba == null)
                {
                    // an island nobody gets to is not built, a quay has to be reached
                    var o = outs.Find(x => x.use == RoomUse.Isle); if (o == null) return false; outs.Remove(o); z.rooms.Remove(o); rooms.Remove(o); for (int i = 0; i < rooms.Count; i++) rooms[i].id = i; continue;
                }
                Cross(p, ba, bb, false); inn.Add(bb); outs.Remove(bb);
            }
            int more = p == greatPool ? Ri(2, 4) : Ri(1, 3);
            for (int i = 0; i < 60 && more > 0; i++) { Room a = z.rooms[Ri(0, z.rooms.Count)], b = z.rooms[Ri(0, z.rooms.Count)]; if (a == b || Dist(a)[b.id] < 3 || Toil(p, a, b) > 34) continue; Cross(p, a, b, true); more--; }
            return z.rooms.Count >= 3;
        }

        // ---------- in the rock ----------

        /// Is the straight way from a to b clear of the channels in the rock?
        bool Dry(Vector3 a, Vector3 b, float side)
        {
            foreach (var r in reaches) { if (r.qa == null) continue; var q = new List<Vector3> { r.ma, r.shared ? Vector3.Lerp(r.ma, r.mb, .5f) + r.n * (Lane - 5.5f) : Vector3.Lerp(r.ma, r.mb, .5f) - r.n * 3, r.mb }; if (Off(q, a, b) < side + 5) return false; }
            return true;
        }
        /// The pump room between two halls: a second dry way, so no fallen rock ever cuts the crew off
        void PumpRoom(Reach r)
        {
            for (int i = 0; i < 40; i++)
            {
                float R = Rf(5.6f, 7.4f); var p = (r.qa.pos + r.qb.pos) * .5f + r.n * Rf(15, 24) + To(r.qa.pos, r.qb.pos) * Rf(-4, 4); if (!Clear_(p, R, 4)) continue; var u = To(r.qa.pos, r.qb.pos); var o = Hall(RoomKind.Small, p, R, R * Rf(.75f, 1), Rf(4.8f, 6), Shape.Box, Mathf.Atan2(u.z, u.x)); o.use = RoomUse.Pump;
                if (Straight(r.qa, o) && Straight(r.qb, o) && !Narrowly(r.qa, o) && !Narrowly(r.qb, o) && Dry(r.qa.pos, o.pos, 2.2f) && Dry(o.pos, r.qb.pos, 2.2f) && Gap(r.qa, o) > 4 && Gap(r.qb, o) > 4) { Bore(r.qa, o, Rf(4, 4.6f), Rf(3.8f, 4.4f), true); Bore(o, r.qb, Rf(4, 4.6f), Rf(3.8f, 4.4f), false); return; }
                rooms.Remove(o);
            }
        }
        /// A room behind the wall of another place, away from the water in the rock
        Room Nook(RoomKind k, Room host, float r, float lo, float hi)
        {
            for (int i = 0; i < 8; i++) { var s = Side(k, host, r, lo, hi); if (s == null) return null; if (Dry(host.pos, s.pos, 2.4f) && Dry(s.pos, s.pos, r) && !Narrowly(host, s)) return s; rooms.Remove(s); }
            return null;
        }
        bool Nooks()
        {
            Predicate<Room> wall = r => r != station && r != gallery && r != landmark && (!r.open || r.zone.Q(r.pos.x, r.pos.z) > .82f); var h = rooms.FindAll(wall); var d = Dist(station); h.Sort((x, y) => d[y.id].CompareTo(d[x.id]));
            foreach (var r in h) { if (d[r.id] < 5) break; exit = Nook(RoomKind.Exit, r, 6.6f, 7, 12); if (exit != null) { Bore(r, exit, 4.6f, 4.6f, false); h.Remove(r); break; } } if (exit == null) return false;
            for (int i = 0; i < h.Count && vault == null; i++) { vault = Nook(RoomKind.Vault, h[i], 6.2f, 10, 15); if (vault == null) continue; var t = Bore(h[i], vault, 4, 4.2f, false); t.bar = Bar.Gate; h.RemoveAt(i); var o = rooms.FindAll(x => x != vault && x != exit && x != station && x != t.a && d.Length > x.id && Mathf.Abs(d[x.id] - d[t.a.id]) <= 3); t.lever = o.Count == 0 ? t.a : o[Ri(0, o.Count)]; } if (vault == null) return false;
            // sumps: a drowned tunnel to a dry room nobody has been in for years
            Mix(h); int sumps = Ri(1, 3); foreach (var r in h.ToArray()) { if (sumps <= 0) break; if (r.use != RoomUse.Isle) continue; var s = Nook(RoomKind.Small, r, Rf(5, 6.6f), 26, 31); if (s == null) continue; s.use = RoomUse.Sump; s.pocket = true; s.shape = Shape.Dome; Bore(r, s, 4.2f, 3, false).bar = Bar.Sump; h.Remove(r); sumps--; }
            // cisterns and old faces at the end of a short tunnel
            int nooks = Ri(4, 7); foreach (var r in h) { if (nooks <= 0) break; var s = Nook(RoomKind.Small, r, Rf(4.8f, 7), 6, 12); if (s == null) continue; bool built = Chance(.4f); s.use = built ? RoomUse.Pump : RoomUse.Face; s.shape = built ? Shape.Box : Shape.Dome; s.h = Rf(4.6f, 6.4f); Bore(r, s, Rf(4, 5), Rf(3.8f, 4.8f), false); nooks--; }
            return true;
        }
        /// Tunnels between places that are close, but far to walk
        void Bypasses(int want)
        {
            foreach (var e in Pairs(26)) { if (want <= 0) return; if (e.a == station || e.b == station || e.a.pocket || e.b.pocket || e.a.kind == RoomKind.Vault || e.b.kind == RoomKind.Vault || e.a == landmark || e.b == landmark || Dist(e.a)[e.b.id] < 4 || Narrowly(e.a, e.b) || Tangled(e.a, e.b) || !Dry(e.a.pos, e.b.pos, 2.4f)) continue; bool near = false; foreach (var o in rooms) { float t; if (o != e.a && o != e.b && !o.open && SegD(o.pos, e.a.pos, e.b.pos, out t) < o.R + 4) near = true; } if (near) continue; Bore(e.a, e.b, Rf(4, 4.8f), Rf(3.8f, 4.6f), true); want--; }
        }
        bool Fits() { float x0 = 1e9f, x1 = -1e9f, y0 = 1e9f, y1 = -1e9f; foreach (var o in rooms) { x0 = Mathf.Min(x0, o.pos.x - o.R); x1 = Mathf.Max(x1, o.pos.x + o.R); y0 = Mathf.Min(y0, o.pos.z - o.R); y1 = Mathf.Max(y1, o.pos.z + o.R); } foreach (var o in zones) { x0 = Mathf.Min(x0, o.pos.x - o.a); x1 = Mathf.Max(x1, o.pos.x + o.a); y0 = Mathf.Min(y0, o.pos.z - o.a); y1 = Mathf.Max(y1, o.pos.z + o.a); } return x1 - x0 < spec.w && y1 - y0 < spec.w && (x1 - x0) * (y1 - y0) < spec.w * spec.d; }

        // ---------- heights ----------

        /// The train stop is 0. The gallery leads down, the first quay hangs high over the water, the islands sink with every hall
        void FloodLevel()
        {
            float s = Rf(.17f, .21f); station.pos.y = 0; gallery.pos.y = -Gap(station, gallery) * s; entry.pos.y = gallery.pos.y - Gap(gallery, entry) * s; waterline = entry.pos.y - Rf(4, 4.8f);
            foreach (var p in basins) foreach (var r in p.z.rooms) if (r != entry) r.pos.y = waterline + (r.use == RoomUse.Quay ? Rf(QuayLow, QuayHigh) : r == landmark ? Rf(1.8f, 2.5f) : Mathf.Lerp(2.1f, 1.05f, p.rank) + Rf(-.1f, .6f));
            var done = new HashSet<Room>(); foreach (var p in basins) foreach (var r in p.z.rooms) done.Add(r); done.Add(station); done.Add(gallery);
            for (int k = 0; k < 9; k++) foreach (var t in tunnels) { Room a = t.a, b = t.b; if (done.Contains(b)) { var x = a; a = b; b = x; } if (!done.Contains(a) || done.Contains(b)) continue; b.pos.y = b.use == RoomUse.Sump ? waterline + Rf(1.7f, 2.1f) : Mathf.Max(waterline + QuayLow, a.pos.y + Rf(-.6f, 1.4f)); done.Add(b); }
            // where a way is too steep the lower end comes up, never the upper one down
            for (int i = 0; i < 200; i++) foreach (var t in tunnels) { float d = t.b.pos.y - t.a.pos.y, m = t.bar == Bar.Sump ? 9 : Lim(t); if (Mathf.Abs(d) <= m) continue; if (d > 0) t.a.pos.y = t.b.pos.y - m; else t.b.pos.y = t.a.pos.y - m; }
            floorMin = 1e9f; floorMax = -1e9f; foreach (var r in rooms) { floorMin = Mathf.Min(floorMin, r.pos.y); floorMax = Mathf.Max(floorMax, r.pos.y); }
            foreach (var p in basins) { float hi = -1e9f; foreach (var r in p.z.rooms) if (r != entry) hi = Mathf.Max(hi, r.pos.y); p.z.floor = waterline - Mathf.Lerp(6.4f, 9.4f, p.rank) - Rf(0, 1); p.z.top = hi + p.z.sky; p.z.pos.y = waterline + 1; }
        }
        /// Arches over the current rise in the middle; far in, some causeways dip under the water and have to be waded
        void Humps()
        {
            // a sump sinks gently at both ends, so the last step out of the water is a low one
            foreach (var t in tunnels) if (t.bar == Bar.Sump) for (int i = t.from; i <= t.to; i++) { float k = (i - t.from) / Mathf.Max(1f, t.to - t.from), e = Smooth(0, .42f, Mathf.Min(k, 1 - k)); var p = t.pts[i]; p.y = Mathf.Lerp(k < .5f ? t.a.pos.y : t.b.pos.y, waterline - 3.6f, e); t.pts[i] = p; }
            foreach (var p in basins) foreach (var t in tunnels)
                {
                    if (t.a.zone != p.z || t.b.zone != p.z) continue; float up = 0, mid = (t.a.pos.y + t.b.pos.y) * .5f - waterline;
                    if (t.way == Way.Arch) up = Mathf.Clamp(3.1f - mid, .5f, Gap(t.a, t.b) * .13f); else if (t.way == Way.Ramp && p.rank > .4f && mid < 2 && Gap(t.a, t.b) > 9 && Chance(.35f)) up = -mid - Rf(.25f, .45f); if (up == 0) continue;
                    for (int i = t.from; i <= t.to; i++) { float k = Mathf.Sin(Mathf.Clamp01((i - t.from + .5f) / (t.to - t.from + 1f)) * Mathf.PI); t.pts[i] += Vector3.up * (up * k * k); }
                }
        }

        // ---------- water ----------

        /// The channels through the rock follow the tunnel beside them: on a ledge of it, or behind a wall of rock
        void Channels()
        {
            foreach (var r in reaches)
            {
                var c = new Canal { cut = true, half = r.shared ? Rf(2.5f, 2.9f) : Rf(2.8f, 3.4f), speed = Rf(1.5f, 1.9f) }; var u = To(r.qa.pos, r.qb.pos); float mid = r.shared ? r.walk.width * .5f + c.half + .1f : Lane + Rf(1, 4); var raw = new List<Vector3> { r.ma - u * 4, r.ma - u * 2 }; int a = r.walk.from, b = r.walk.to;
                for (int i = a; i <= b; i++) { float k = (i - a) / Mathf.Max(1f, b - a), e = Smooth(0, .34f, Mathf.Min(k, 1 - k)); raw.Add(r.walk.pts[i] - r.n * Mathf.Lerp(Lane, mid, e)); }
                raw.Add(r.mb + u * 2); raw.Add(r.mb + u * 4); for (int k = 0; k < 3; k++) for (int i = 1; i < raw.Count - 1; i++) raw[i] = (raw[i - 1] + raw[i] * 2 + raw[i + 1]) * .25f;
                float run = 0, next = 0; for (int i = 1; i < raw.Count; i++) { float s = D2(raw[i - 1], raw[i]); while (next <= run + s) { c.pts.Add(Vector3.Lerp(raw[i - 1], raw[i], (next - run) / Mathf.Max(.001f, s))); next += 1; } run += s; } canals.Add(c);
            }
            foreach (var c in canals) { c.lo = Vector3.one * 1e9f; c.hi = -c.lo; for (int i = 0; i < c.pts.Count; i++) { var p = c.pts[i]; p.y = waterline; c.pts[i] = p; c.lo = Vector3.Min(c.lo, p); c.hi = Vector3.Max(c.hi, p); } }
        }
        /// Metres a second the water moves at this place. Depends on nothing but the cave.
        public Vector3 Current(Vector3 p)
        {
            var sum = Vector3.zero; float most = 0;
            foreach (var c in canals)
            {
                if (p.x < c.lo.x - c.half || p.x > c.hi.x + c.half || p.z < c.lo.z - c.half || p.z > c.hi.z + c.half) continue; float best = c.half, t; int at = -1; for (int i = 1; i < c.pts.Count; i++) { float d = SegD(p, c.pts[i - 1], c.pts[i], out t); if (d < best) { best = d; at = i; } }
                if (at < 0) continue; float v = c.speed * (1 - Smooth(.35f, 1, best / c.half)); sum += To(c.pts[at - 1], c.pts[at]) * v; most = Mathf.Max(most, c.speed);
            }
            return sum.magnitude > most ? sum.normalized * most : sum;
        }
        void Columns()
        {
            foreach (var p in basins)
            {
                int want = Mathf.RoundToInt(p.z.a * p.z.b / 420f * Rf(.6f, 1.5f)); for (int i = 0; i < 120 && want > 0; i++)
                {
                    var q = p.z.At(Rf(0, 6.283f), Rf(.12f, .82f)); float r = Rf(1.5f, 3), t; bool ok = true; foreach (var o in p.z.rooms) if (D2(o.pos, q) < o.R * 1.15f + r * 1.5f + 1) ok = false; foreach (var l in p.lines) if (Off(l, q) < r * 1.5f + l.half) ok = false; foreach (var c in columns) if (D2(c, q) < 13) ok = false;
                    foreach (var e in tunnels) if (ok && e.a.zone == p.z || ok && e.b.zone == p.z) for (int k = 1; k < e.pts.Count; k++) if (SegD(q, e.pts[k - 1], e.pts[k], out t) < e.width * .5f + r * 1.4f + 1.2f) ok = false; if (!ok) continue; columns.Add(new Vector4(q.x, p.z.id, q.z, r)); want--;
                }
            }
        }
        /// Slopes into the water, stepping stones and holes in the roof. Runs before the rock is made
        void FloodExtras()
        {
            foreach (var r in rooms) if (r.open) { r.neck = Rf(0, .1f); r.flare = Rf(.25f, .7f); r.step = r.use == RoomUse.Isle && Chance(.6f) ? Rf(.5f, 1.3f) : 0; }
            foreach (var p in basins)
            {
                var l = new List<Room>(p.z.rooms); Mix(l); foreach (var r in l) { Beach(p, r); if (r == landmark || r.R > 7) Beach(p, r); }
                int left = Ri(1, 4); foreach (var a in p.z.rooms) foreach (var b in p.z.rooms)
                    {
                        if (left <= 0 || a.id >= b.id || a == entry || b == entry) continue; float g = Gap(a, b); if (g < 6 || g > 16 || Toil(p, a, b) > 90 || OverWater(p, a.pos, b.pos) || Mathf.Max(a.pos.y, b.pos.y) > waterline + 2.2f) continue; var u = To(a.pos, b.pos); var sd = new Vector3(-u.z, 0, u.x); bool ok = true; float t; foreach (var c in columns) if (SegD(c, a.pos, b.pos, out t) < c.w * 1.5f + 2) ok = false; foreach (var c in beaches) if (Off(c, a.pos, b.pos) < 3.5f) ok = false; if (!ok) continue; left--;
                        int n = Mathf.Max(2, Mathf.RoundToInt(g / 3.1f)); for (int i = 1; i <= n; i++) { float k = (i - .5f) / n; var q = a.pos + u * (E(a, u) + g * k) + sd * Rf(-.7f, .7f); stones.Add(new Vector4(q.x, waterline + Rf(.45f, .8f), q.z, Rf(1.1f, 1.7f))); }
                    }
                int holes = p == greatPool ? Ri(2, 4) : Ri(1, 3); for (int i = 0; i < holes; i++) { var q = p.z.At(Rf(0, 6.283f), Rf(0, .55f)); skies.Add(new Vector4(q.x, p.z.top, q.z, Rf(1.8f, p == greatPool ? 4.4f : 3.2f))); }
            }
        }
        bool Beach(Pool p, Room r)
        {
            const float slope = .44f; float deep = r.pos.y - waterline + 2.2f, len = deep / slope;
            for (int i = 0; i < 60; i++)
            {
                var d = Turned(Rf(0, 6.283f)); float bend = Rf(-22, 22); var at = r.pos + d * E(r, d) * .8f; var l = new List<Vector3> { r.pos, at }; bool ok = true;
                for (float s = 1; s <= len && ok; s += 1)
                {
                    d = Quaternion.Euler(0, bend * .16f, 0) * d; at += d; at.y = r.pos.y - s * slope; l.Add(at); float t; if (p.z.Q(at.x, at.z) > .9f) ok = false; foreach (var o in p.z.rooms) if (o != r && D2(o.pos, at) < o.R * 1.2f + 2.4f) ok = false; foreach (var c in p.lines) if (Off(c, at) < c.half + 1.8f) ok = false; foreach (var c in columns) if (D2(c, at) < c.w * 1.5f + 2) ok = false; foreach (var c in beaches) foreach (var q in c) if (D2(q, at) < 4 && s > 2) ok = false;
                    if (s > 3) foreach (var e in tunnels) if (ok && (e.a.zone == p.z || e.b.zone == p.z)) for (int k = 1; k < e.pts.Count; k++) if (SegD(at, e.pts[k - 1], e.pts[k], out t) < e.width * .5f + 2) ok = false;
                }
                if (ok) { beaches.Add(l); return true; }
            }
            return false;
        }

        // ---------- carving ----------

        /// Columns, slopes and channels, after everything else has been filled and cleared
        void CarveWater()
        {
            foreach (var c in columns) Column(zones[Mathf.RoundToInt(c.y)], c);
            // clearing a slope eats into the ground above it, so the ground is laid again afterwards
            foreach (var b in beaches) { Clear(b, 1.6f, 3.2f, .3f); Ridge(b, 1.7f, null); }
            foreach (var t in tunnels) if (t.bar == Bar.Sump) Dive(t);
            foreach (var c in canals) Channel(c); foreach (var t in tunnels) if (t.bar == Bar.Gate) Portal(t);
        }
        /// The bed of a sump, smooth from the island down and up again: whatever was laid across it goes, then the ground comes back
        void Dive(Tunnel t) { Clear(t.pts, t.width * .5f, 3.4f, .02f); Ridge(t.pts, t.width * .5f + .5f, null); for (int i = Mathf.Max(1, t.from - 1); i <= Mathf.Min(t.pts.Count - 1, t.to + 2); i++) Wear(t.pts[i - 1], t.pts[i], t.width * .5f + .2f, .04f); }
        /// Where the gate stands and the way through it. In front of it the rock is cut square, so the whole frame shows, right behind it the rock closes in
        public Vector3 gateAt, gateInto;
        void Portal(Tunnel t)
        {
            int k = t.from + 1; for (int i = t.from + 1; i < t.to; i++) if (D2(t.pts[i], t.mid) < D2(t.pts[k], t.mid)) k = i; var at = gateAt = t.pts[k]; var d = To(t.pts[k - 1], t.pts[k + 1]); if (t.b.kind != RoomKind.Vault) d = -d; gateInto = d; var s = new Vector3(-d.z, 0, d.x); int x0, x1, y0, y1, z0, z1; Range(at - new Vector3(6, 3, 6), at + new Vector3(6, 9, 6), out x0, out x1, out y0, out y1, out z0, out z1);
            for (int z = z0; z <= z1; z++) for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                    {
                        var q = new Vector3(org.x + x * S, org.y + y * S, org.z + z * S) - at; float u = Vector3.Dot(q, d), w = Mathf.Abs(Vector3.Dot(q, s)); int i = x + nx * (y + ny * z);
                        if (u > -.1f && u < 2 && w < 5) f[i] = Mathf.Min(f[i], Mathf.Min(Mathf.Min(1.85f - w, 3.6f - q.y), q.y)); else if (u > -4.4f && u <= -.1f) f[i] = Mathf.Max(f[i], Mathf.Min(Mathf.Min(2.7f - w, 5.8f + Mathf.Min(0, u + 2.4f) * .8f - q.y), Mathf.Min(q.y, u + 4.4f)));
                    }
        }
        void Column(Zone zone, Vector4 q)
        {
            int x0, x1, y0, y1, z0, z1; float m = q.w * 3.2f + 1, low = zone.floor - 2, high = zone.top + 5; Range(new Vector3(q.x - m, low, q.z - m), new Vector3(q.x + m, high, q.z + m), out x0, out x1, out y0, out y1, out z0, out z1);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    float wx = org.x + x * S, wz = org.z + z * S, d = D2(new Vector3(wx, 0, wz), new Vector3(q.x, 0, q.z)); for (int y = y0; y <= y1; y++)
                    {
                        // washed thin at the water, wide where it meets the roof and the bed
                        float wy = org.y + y * S, up = Mathf.Clamp01((wy - waterline) / Mathf.Max(1, zone.top - waterline)), down = Mathf.Clamp01((waterline - wy) / 8), r = q.w * (1 + 1.3f * up * up * up + .5f * down + .13f * Shelf(new Vector3(wx, wy, wz)) + .22f * Noise(wx * .3f, wy * .2f, wz * .3f)), s = d - r; int i = x + nx * (y + ny * z); if (s < f[i]) f[i] = s;
                    }
                }
        }
        void Channel(Canal c)
        {
            int x0, x1, y0, y1, z0, z1; float m = c.half + 2, bed = c.cut ? 2.7f : 2.4f; Range(c.lo - new Vector3(m, bed + 1.5f, m), c.hi + new Vector3(m, 6, m), out x0, out x1, out y0, out y1, out z0, out z1); float hw0 = c.cut ? c.half : c.half - .8f, t;
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    float wx = org.x + x * S, wz = org.z + z * S, d = 1e9f; var p = new Vector3(wx, 0, wz); for (int i = 1; i < c.pts.Count; i++) d = Mathf.Min(d, SegD(p, c.pts[i - 1], c.pts[i], out t)); if (d > m) continue;
                    // under an arch the water gets its opening, the stone people walk on stays
                    float roof = c.cut ? 4.6f : 9, w = hw0 + .3f * Noise(wx * .2f, 13, wz * .2f); foreach (var e in tunnels) if (e.way == Way.Arch) for (int i = 1; i < e.pts.Count; i++) { float k = SegD(p, e.pts[i - 1], e.pts[i], out t); if (k < e.width * .5f + 1.6f) roof = Mathf.Min(roof, Mathf.Lerp(e.pts[i - 1].y, e.pts[i].y, t) - waterline - 1.5f); } if (roof > 8) roof = 1.5f; bool arch = !c.cut || roof < 4.6f;
                    for (int y = y0; y <= y1; y++) { float hh = org.y + y * S - waterline, v = Mathf.Min(Mathf.Min(w - d, hh + bed + .3f * Noise(wx * .3f, 17, wz * .3f)), arch ? roof - hh : roof * (1.05f - .3f * d * d / (w * w)) - hh); int i = x + nx * (y + ny * z); if (v > f[i]) f[i] = v; }
                }
        }
        void Lairs() { var d = Dist(station); var far = rooms.FindAll(r => !r.pocket && r != station && r != exit && r != vault && (r.use == RoomUse.Pump || r.use == RoomUse.Face || r.use == RoomUse.Quay)); far.Sort((x, y) => d[y.id].CompareTo(d[x.id])); for (int i = 0; i < far.Count && i < 3; i++) lairs.Add(far[i]); }
    }
}
