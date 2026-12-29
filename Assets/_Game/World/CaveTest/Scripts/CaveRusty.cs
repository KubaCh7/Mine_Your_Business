// RUSTY VEIN: an old copper mine that leads the crew somewhere.
//
// The train stop is at the shallow end. From there one wide haulage drift with a track runs downhill through junctions
// to the Heart, the big hall at the bottom. Everything else hangs on that drift: worked-out stopes, faces where somebody
// stopped digging, a chasm with walkways, and loops that make it easy to lose the way. The farther from the train, the
// deeper the place, so the ore, which gets better with the distance, gets better with the depth too.
//
// Every mine is drawn from one of four plans and then bent, mirrored and thinned out, so two trips never look the same.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// What the miners used a place for. The furnishing follows from it, nothing is put anywhere by chance.
    public enum RoomUse { None, Junction, Drift, Stope, Face, Shaft, Hall,
        Grove, Garden, Pool, Nest, Roots,
        Quay, Isle, Pump, Sump }

    /// A shaft with a rope in the floor of a room, and the pocket of rich ore at its bottom. The rope is the only way in and out.
    public class Shaft
    {
        public Room host, room;
        public Vector3 mouth, anchor, top, floor;   // middle of the hole, hook of the rope, where a player steps on, the bottom
        public float radius;
    }

    public partial class Cave
    {
        const float HaulWidth = 5, HaulHeight = 4, DriftWidth = 4, DriftHeight = 3.5f, CrawlWidth = 3, CrawlHeight = 2.9f;
        const float HaulSlope = .075f, DriftSlope = .24f;
        const float CurveRadius = 7;                // of the track
        const int GridX = 8, GridZ = 6;

        public readonly List<Shaft> shafts = new List<Shaft>();
        /// The middle of the haulage track on the floor, about a metre apart, from the train stop to the Heart
        public readonly List<Vector3> track = new List<Vector3>();
        /// The junctions the track runs through, from the train stop to the Heart
        public readonly List<Room> haul = new List<Room>();
        /// Which of the plans this mine was drawn from
        public int plan;

        struct Cell { public int x, z; public Cell(int x, int z) { this.x = x; this.z = z; } }

        // ---------- the plans ----------

        /// The cells of the haulage drift, from the train to the Heart, and the lower corner of the Heart (2 x 2 cells).
        List<Cell> HaulPlan(out Cell hall)
        {
            var path = new List<Cell>();
            Action<int, int> go = (x, z) =>
            {
                if (path.Count == 0) { path.Add(new Cell(x, z)); return; }
                var at = path[path.Count - 1];
                while (at.x != x || at.z != z) { if (at.x != x) at.x += Math.Sign(x - at.x); else at.z += Math.Sign(z - at.z); path.Add(at); }
            };
            plan = Ri(0, 4);
            if (plan == 0)
            {
                // Spine: straight into the mountain with one step aside
                int z = Ri(1, 4), step = Ri(2, 5), to = z + (Chance(.5f) ? 1 : -1); go(0, z); go(step, z); go(step, to); go(5, to); hall = new Cell(6, Mathf.Clamp(to - Ri(0, 2), 0, GridZ - 2));
            }
            else if (plan == 1)
            {
                // Hook: along the edge, then across the far end
                int turn = Ri(4, 6), up = Ri(2, 4); go(0, 0); go(turn, 0); go(turn, up); hall = new Cell(turn - Ri(0, 2), up + 1);
            }
            else if (plan == 2)
            {
                // Staircase: a corner every other junction, down across the whole mountain
                int a = Ri(1, 3), b = a + Ri(2, 4), m = Ri(1, 3); go(0, 0); go(a, 0); go(a, m); go(b, m); go(b, 3); hall = new Cell(Mathf.Min(b + 1, GridX - 2), Ri(3, 5));
            }
            else
            {
                // Spiral: round the mountain and back into its middle
                int far = Ri(6, 8), up = Ri(3, 5); go(0, 0); go(far, 0); go(far, up); go(far - 1, up); hall = new Cell(far - 3, up - Ri(0, 2));
            }
            return path;
        }

        // ---------- layout ----------

        bool Mine()
        {
            shafts.Clear(); track.Clear(); haul.Clear(); beds.Clear();
            ways = new Bag<Way>(rnd, Way.Bridge, Way.Bridge, Way.Bridge, Way.Ramp);
            float sx = Rf(27, 30), sz = Rf(27, 29.5f), turn = Rf(0, 6.283f), ct = Mathf.Cos(turn), st = Mathf.Sin(turn), warp = Rf(0, 900), bend = Rf(2, 5);
            bool mirror = Chance(.5f);
            Func<float, float, Vector3> P = (x, z) =>
            {
                float u = (x - (GridX - 1) * .5f) * sx, v = (z - (GridZ - 1) * .5f) * sz * (mirror ? -1 : 1);
                u += bend * Noise(x * .55f, warp, z * .55f); v += bend * Noise(x * .55f, warp + 31, z * .55f);
                return new Vector3(u * ct - v * st, 0, u * st + v * ct);
            };

            // what stands on each cell: 0 free, 1 chasm, 2 Heart, 3 solid rock, 4 haulage drift
            var use = new int[GridX, GridZ]; Cell hall; var path = HaulPlan(out hall);
            if (hall.x < 0 || hall.z < 0 || hall.x > GridX - 2 || hall.z > GridZ - 2) return false;
            foreach (var c in path) { if (c.x < 0 || c.z < 0 || c.x >= GridX || c.z >= GridZ) return false; use[c.x, c.z] = 4; }
            for (int x = 0; x < 2; x++) for (int z = 0; z < 2; z++) { if (use[hall.x + x, hall.z + z] != 0) return false; use[hall.x + x, hall.z + z] = 2; }

            // the chasm: somewhere past the first junctions, next to the way
            bool wide = Chance(.6f); int cw = wide ? 3 : 2, cd = wide ? 2 : 3, gx = -1, gz = -1, seen = 0;
            for (int x = 1; x <= GridX - cw; x++) for (int z = 0; z <= GridZ - cd; z++)
                {
                    bool free = true, beside = false;
                    for (int i = 0; i < cw; i++) for (int k = 0; k < cd; k++) if (use[x + i, z + k] != 0) free = false;
                    foreach (var c in path) if (c.x >= x - 1 && c.x <= x + cw && c.z >= z - 1 && c.z <= z + cd) beside = true;
                    if (free && beside && rnd.Next(++seen) == 0) { gx = x; gz = z; }
                }
            if (gx < 0) return false;
            for (int i = 0; i < cw; i++) for (int k = 0; k < cd; k++) use[gx + i, gz + k] = 1;
            float a = sx * cw * .5f - (wide ? 12.5f : 9), b = sz * cd * .5f - (wide ? 9 : 12.5f), lie = mirror ? turn : turn;
            if (!Chasm(P(gx + (cw - 1) * .5f, gz + (cd - 1) * .5f), a, b, lie, Ri(4, 7), Chance(.6f) ? Bottom.Abyss : Bottom.Basin)) return false;

            landmark = Hall(RoomKind.Landmark, P(hall.x + .5f, hall.z + .5f), sx * .5f + Rf(2, 5), sz * .5f + Rf(0, 3), Rf(17, 21), Shape.Box, turn);
            landmark.use = RoomUse.Hall;
            for (int i = Ri(4, 8); i > 0; i--) { int x = Ri(0, GridX), z = Ri(0, GridZ); if (use[x, z] == 0) use[x, z] = 3; }

            var cell = new Room[GridX, GridZ];
            foreach (var c in path)
            {
                float r = Rf(7.6f, 8.6f); var room = cell[c.x, c.z] = Hall(RoomKind.Medium, P(c.x, c.z), r, r * Rf(.9f, 1), Rf(5.6f, 7), Shape.Box, turn);
                room.use = RoomUse.Junction; haul.Add(room);
            }
            for (int x = 0; x < GridX; x++) for (int z = 0; z < GridZ; z++) if (use[x, z] == 0)
                    {
                        float r = Rf(5.6f, 8.6f); var room = cell[x, z] = Hall(RoomKind.Medium, P(x + Rf(-.09f, .09f), z + Rf(-.09f, .09f)), r, r * Rf(.6f, .9f), Rf(4.6f, 6.4f), Shape.Box, turn + (Chance(.5f) ? 1.5708f : 0));
                        room.use = RoomUse.Drift;
                    }

            // the train stop in front of the first junction, in one line with the drift
            var first = haul[0]; var back = To(P(1, path[0].z), P(0, path[0].z));
            station = Hall(RoomKind.Station, first.pos + back * (E(first, back) + 10 + Rf(9, 14)), 10, 8.5f, 8, Shape.Dome, 0);
            Bore(first, station, 7.5f, 7, false).haul = true;
            for (int i = 1; i < haul.Count; i++) { if (!Straight(haul[i - 1], haul[i])) return false; Bore(haul[i - 1], haul[i], HaulWidth, HaulHeight, false).haul = true; }
            var end = haul[haul.Count - 1]; if (!Straight(end, landmark) || Gap(end, landmark) > 30 || Gap(end, landmark) < 2.5f) return false;
            Bore(end, landmark, HaulWidth, HaulHeight + .4f, false).haul = true;

            // side drifts along the lines of the grid
            var l = new List<Edge_>();
            Action<Room, Room> pair = (p, q) =>
            {
                if (p == null || q == null || !Straight(p, q)) return; foreach (var e in l) if (e.a == p && e.b == q || e.a == q && e.b == p) return;
                l.Add(new Edge_ { a = p, b = q, cost = Rf(0, 1) + (p.open || q.open || p == landmark || q == landmark ? .3f : 0) });
            };
            for (int x = 0; x < GridX; x++) for (int z = 0; z < GridZ; z++)
                {
                    var from = cell[x, z]; if (from == null) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int dx = k == 0 ? 1 : k == 1 ? -1 : 0, dz = k == 2 ? 1 : k == 3 ? -1 : 0, u = x + dx, v = z + dz;
                        if (Inside(u, v) && use[u, v] == 3) { u += dx; v += dz; }
                        if (!Inside(u, v)) continue;
                        if (use[u, v] == 2) pair(from, landmark);
                        else if (use[u, v] == 1)
                        {
                            Room best = null; float bd = 34; foreach (var r in zones[0].rooms) if (zones[0].Q(r.pos.x, r.pos.z) > .85f && D2(r.pos, from.pos) < bd) { bd = D2(r.pos, from.pos); best = r; }
                            pair(from, best);
                        }
                        else pair(from, cell[u, v]);
                    }
                }
            l.Sort((p, q) => p.cost.CompareTo(q.cost));
            if (!Web(l, Ri(6, 10), () => DriftWidth, () => DriftHeight)) return false;
            foreach (var t in tunnels) if (t.way == Way.Gorge && t.loop && Chance(.4f)) { t.width = CrawlWidth; t.height = CrawlHeight; }

            foreach (var r in rooms)
            {
                if (r.open || r.use != RoomUse.Drift) continue;
                int n = Deg(r);
                if (n >= 3 && Chance(.4f)) { r.kind = RoomKind.Small; r.rx = Rf(4.4f, 5.2f); r.rz = r.rx * Rf(.9f, 1); r.h = Rf(4.2f, 5); }
                else if (n == 1) { r.use = RoomUse.Face; }
                else if (Chance(.4f)) { r.use = RoomUse.Stope; r.rx = Rf(9, 10.5f); r.rz = Rf(6, 8); r.h = Rf(7, 10); }
            }
            ShaftRooms(Ri(1, 3));
            if (!Ends(() => DriftWidth, DriftHeight, new[] { Bar.Climb, Bar.None })) return false;
            Sink();
            return true;
        }
        static bool Inside(int x, int z) { return x >= 0 && z >= 0 && x < GridX && z < GridZ; }

        /// Rooms with a shaft in the floor: quiet ones, not on the haulage drift and away from the train
        void ShaftRooms(int want)
        {
            var l = rooms.FindAll(r => !r.open && (r.use == RoomUse.Drift || r.use == RoomUse.Face || r.use == RoomUse.Stope) && Deg(r) <= 2 && D2(r.pos, station.pos) > 60); Mix(l);
            foreach (var r in l)
            {
                if (shafts.Count >= want) break;
                float x = r.rx, z = r.rz, h = r.h; r.rx = r.rz = 9.8f; r.h = Rf(8, 10); bool fits = true;
                foreach (var o in rooms) if (o != r && !o.open && D2(o.pos, r.pos) < o.R + r.R + 6) fits = false; foreach (var o in zones) if (D2(o.pos, r.pos) < o.Ext(To(o.pos, r.pos)) * 1.12f + r.R + 5) fits = false; foreach (var s in shafts) if (D2(s.host.pos, r.pos) < 60) fits = false;
                if (!fits) { r.rx = x; r.rz = z; r.h = h; continue; }
                r.use = RoomUse.Shaft; r.kind = RoomKind.Medium; shafts.Add(new Shaft { host = r, radius = Rf(2.3f, 2.7f) });
            }
        }

        /// How deep every place wants to lie: the haulage drift sinks slowly, the side drifts leave it downwards. Level() then makes every slope walkable.
        void Sink()
        {
            var from = new Dictionary<Room, float> { { station, 0 } }; var q = new List<Room> { station };
            while (q.Count > 0)
            {
                q.Sort((x, y) => from[y].CompareTo(from[x])); var r = q[0]; q.RemoveAt(0);
                foreach (var t in tunnels)
                {
                    var o = t.a == r ? t.b : t.b == r ? t.a : null; if (o == null || from.ContainsKey(o)) continue;
                    float g = Mathf.Max(3, Gap(r, o)); from[o] = from[r] - (t.haul ? g * HaulSlope * .95f : t.way == Way.Gorge ? g * Rf(.06f, .2f) : Rf(-1, 3)); q.Add(o);
                }
            }
            foreach (var r in rooms) if (from.ContainsKey(r)) r.pos.y = from[r];
        }

        // ---------- the track ----------

        /// Joins the middle lines of the haulage drift and rounds every corner, so a cart gets through
        void LayTrack()
        {
            track.Clear(); if (haul.Count == 0) return;
            var line = new List<Vector3>(); var d = To(station.pos, haul[0].pos); line.Add(station.pos + d * 5.5f); foreach (var r in haul) line.Add(r.pos);
            var last = haul[haul.Count - 1]; var into = To(last.pos, landmark.pos); line.Add(landmark.pos - into * (landmark.Ext(-into) - 7));
            var round = new List<Vector3> { line[0] };
            for (int i = 1; i < line.Count - 1; i++)
            {
                Vector3 u = To(line[i - 1], line[i]), v = To(line[i], line[i + 1]); float dot = Mathf.Clamp(Vector3.Dot(u, v), -1, 1), half = Mathf.Acos(dot) * .5f, tan = Mathf.Tan(half), r = half < .5f ? CurveRadius * 1.7f : CurveRadius, cut = r * tan;
                if (half < .02f) { round.Add(line[i]); continue; }
                var p = line[i] - u * cut; var side = (v - u * dot).normalized; var c = p + side * r; int n = Mathf.Max(3, Mathf.CeilToInt(2 * half * r));
                for (int k = 0; k <= n; k++) { float an = 2 * half * k / n; round.Add(c - side * (r * Mathf.Cos(an)) + u * (r * Mathf.Sin(an))); }
            }
            round.Add(line[line.Count - 1]);
            float run = 0, next = 0; for (int i = 1; i < round.Count; i++) { float s = D2(round[i - 1], round[i]); while (next <= run + s) { var p = Vector3.Lerp(round[i - 1], round[i], (next - run) / Mathf.Max(.001f, s)); p.y = HaulFloor(p); track.Add(p); next += 1; } run += s; }
        }
        /// A stretch of worn floor: under the track a bed of gravel, in the other drifts a path trodden by the miners
        struct Worn { public Vector3 a, b; public float half, rough; }
        readonly List<Worn> worn = new List<Worn>(); readonly Dictionary<long, List<int>> beds = new Dictionary<long, List<int>>();
        static long BedCell(float x, float z) { return ((long)Mathf.FloorToInt(x / 4) << 32) ^ (uint)Mathf.FloorToInt(z / 4); }
        void Wear(Vector3 a, Vector3 b, float half, float rough)
        {
            int n = worn.Count; worn.Add(new Worn { a = a, b = b, half = half, rough = rough });
            for (float x = Mathf.Min(a.x, b.x) - 4; x < Mathf.Max(a.x, b.x) + 8; x += 4) for (float z = Mathf.Min(a.z, b.z) - 4; z < Mathf.Max(a.z, b.z) + 8; z += 4)
                { long k = BedCell(x, z); List<int> l; if (!beds.TryGetValue(k, out l)) beds[k] = l = new List<int>(); l.Add(n); }
        }
        void WearFloors()
        {
            worn.Clear(); beds.Clear(); for (int i = 1; i < track.Count; i++) Wear(track[i - 1], track[i], 1.5f, 0);
            // level ground all round a rope shaft, so its collar stands firmly
            foreach (var s in shafts) for (int i = 0; i < 12; i++) { Func<int, Vector3> at = k => new Vector3(s.mouth.x, s.host.pos.y, s.mouth.z) + new Vector3(Mathf.Cos(k * .5236f), 0, Mathf.Sin(k * .5236f)) * (s.radius + 1.1f); Wear(at(i), at(i + 1), 1.1f, 0); }
            foreach (var t in tunnels) if (!t.haul && t.way == Way.Gorge && t.bar == Bar.None) for (int i = Mathf.Max(1, t.from); i <= Mathf.Min(t.pts.Count - 1, t.to + 1); i++) Wear(t.pts[i - 1], t.pts[i], t.width * .5f - .8f, .05f);
        }
        /// Is this point of the floor worn flat, instead of being cut rock? y = its height then
        bool OnBed(Vector3 p, out float y)
        {
            y = 0; List<int> l; if (beds.Count == 0 || !beds.TryGetValue(BedCell(p.x, p.z), out l)) return false; float best = 1e9f, t;
            foreach (int i in l) { var w = worn[i]; float d = SegD(p, w.a, w.b, out t); if (d >= w.half || d >= best) continue; float h = Mathf.Lerp(w.a.y, w.b.y, t); if (Mathf.Abs(h - p.y) > .8f) continue; best = d; y = h + w.rough * Noise(p.x * .9f, 5, p.z * .9f); }
            return best < 1e8f;
        }
        /// Height of the haulage drift at this place
        float HaulFloor(Vector3 p)
        {
            float best = 1e9f, y = p.y, t; foreach (var e in tunnels) if (e.haul) for (int i = 1; i < e.pts.Count; i++) { float d = SegD(p, e.pts[i - 1], e.pts[i], out t); if (d < best) { best = d; y = Mathf.Lerp(e.pts[i - 1].y, e.pts[i].y, t); } }
            return y;
        }

        // ---------- shafts ----------

        /// Places the hole beside the ways through the room and the pocket under it. False when a shaft finds no place.
        bool PlaceShafts()
        {
            foreach (var s in shafts)
            {
                var r = s.host; bool ok = false; float t;
                for (int i = 0; i < 80 && !ok; i++)
                {
                    var p = r.At(Rf(0, 6.283f), Rf(.45f, .62f)); ok = true;
                    foreach (var e in tunnels) if (e.a == r || e.b == r) for (int k = 1; k < e.pts.Count; k++) if (SegD(p, e.pts[k - 1], e.pts[k], out t) < s.radius + 2.1f) { ok = false; break; }
                    if (r.Q(p.x, p.z) > .68f) ok = false; if (ok) s.mouth = p;
                }
                if (!ok) return false;
                r.bumps.Clear(); s.mouth.y = r.pos.y; float deep = Rf(10.5f, 13), R = Rf(5.8f, 7.2f);
                s.room = new Room { id = 800 + shafts.IndexOf(s), kind = RoomKind.Small, pos = s.mouth + Vector3.down * deep, rx = R, rz = R * Rf(.85f, 1), h = Rf(4.6f, 5.4f), pocket = true, host = r, name = "Rope shaft" };
                foreach (var o in rooms) if (o != r && !o.open && D2(o.pos, s.mouth) < o.R + R + 3 && s.room.pos.y + s.room.h + 3 > o.pos.y) return false;
            }
            return true;
        }
        /// Cuts the pockets and the holes. Runs after the paths, which would fill everything under them with rock.
        void CarveShafts()
        {
            foreach (var s in shafts)
            {
                Dome(s.room); int x0, x1, y0, y1, z0, z1; float m = s.radius + 2, low = s.room.pos.y + 2, high = s.host.pos.y + 1.5f;
                Range(new Vector3(s.mouth.x - m, low, s.mouth.z - m), new Vector3(s.mouth.x + m, high, s.mouth.z + m), out x0, out x1, out y0, out y1, out z0, out z1);
                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++)
                        {
                            float wx = org.x + x * S, wy = org.y + y * S, wz = org.z + z * S, deep = Mathf.Clamp01((s.host.pos.y - wy) / 3), v = s.radius + deep * .35f * Noise(wx * .5f, wy * .35f, wz * .5f) - D2(new Vector3(wx, 0, wz), s.mouth);
                            int i = x + nx * (y + ny * z); if (v > f[i]) f[i] = v;
                        }
            }
        }
        /// Finds the exact floor and roof once the rock is done
        bool RigShafts()
        {
            foreach (var s in shafts)
            {
                Vector3 g; if (!Ground(s.room.pos + Vector3.up * 1.5f, out g) || Mathf.Abs(g.y - s.room.pos.y) > 1.2f) { fault = "shaft without a floor"; return false; } s.floor = g;
                if (!Ceiling(s.mouth + Vector3.up, out g) || g.y - s.mouth.y < 4) { fault = "shaft without a roof " + s.host.use + " " + (Sample(s.mouth + Vector3.up) > 0) + " " + (g.y - s.mouth.y).ToString("0.0"); return false; } s.anchor = new Vector3(s.mouth.x, Mathf.Min(g.y, s.mouth.y + 5), s.mouth.z);
                var d = To(s.mouth, s.host.pos); bool ok = false; for (float k = s.radius + .3f; k < s.radius + 2 && !ok; k += .2f) if (Ground(s.mouth + d * k + Vector3.up * 1.4f, out g) && Mathf.Abs(g.y - s.host.pos.y) < .7f) { s.top = g + d * .35f; ok = true; }
                if (!ok) { fault = "shaft without an edge"; return false; }
                for (float y = s.floor.y + 1; y < s.anchor.y - .3f; y += .5f) if (Sample(new Vector3(s.mouth.x, y, s.mouth.z)) < .6f) { fault = "shaft is blocked"; return false; }
            }
            return true;
        }
    }
}
