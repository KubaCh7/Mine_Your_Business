// FUNGAL HOLLOW: a warren that something living has eaten into the rock. Nothing here is straight and nobody ever mined it.
//
// One wide burrow, the Throat, winds from the train stop down to the Mother cap, through small knots and huge groves by turns.
// It drops two or three times as deep as the drifts of Rusty Vein. Everything else has grown onto it: gardens, glowing
// pools, nests at the blind ends, a rift crossed by arches of rock and sinkholes with a root to climb down.
// Neighbours lie on different levels, so a way round is often a climb.
//
// The Throat is drawn from one of five growths, then warped, mirrored and turned. The rest grows by chance, inside rules.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    public partial class Cave
    {
        /// The rooms of the Throat, from the train stop to the Mother cap, and its passages. The monster always fits through these.
        public readonly List<Room> throat = new List<Room>();
        public readonly HashSet<Tunnel> gullet = new HashSet<Tunnel>();
        /// Shallow glowing pools: middle, surface height (y) and radius (w)
        public readonly List<Vector4> pools = new List<Vector4>();
        int growing;
        const float PoolDeep = 1.3f, WidestGap = 30;

        // ---------- the whole recipe ----------

        bool Hollows()
        {
            shafts.Clear(); throat.Clear(); gullet.Clear(); pools.Clear(); hazards.Clear(); stones.Clear();
            if (!Grow()) return false;
            landmark.name = spec.hall; vault.name = spec.vaultName;
            Settle(); Loops(ways); Bars(); foreach (var t in tunnels) if (t.bar == Bar.Door || t.bar == Bar.Puff && gullet.Contains(t)) t.bar = Bar.None; // the living door is not shared between players yet
            Narrow(); foreach (var t in gullet) t.tight = false;
            Paths(); Meander(); if (!PlaceShafts()) return false;
            Fittings(); Hollowed(); if (Chance(.5f)) Crevices(); Depths(); Vents(); return true;
        }

        // ---------- the Throat ----------

        /// The line of the Throat in metres, first point at the train. A second line, if there is one, leaves the Throat at "fork" and joins it again at "meet" (0-1 along the first).
        List<Vector3> Growth(out List<Vector3> twin, out float fork, out float meet, out Vector4 rift)
        {
            var l = new List<Vector3>(); twin = null; fork = meet = 0; rift = new Vector4(0, 0, 0, 0); if (growing % 12 == 0) plan = Ri(0, 5); growing++; const int n = 160; // the same growth is tried a few times, so the difficult ones are not rarer
            if (plan == 0)
            {
                // Coil: once round the mountain, down to the Mother cap in the middle
                float r0 = Rf(80, 90), round = Rf(.86f, 1.02f) * 6.283f; for (int i = 0; i <= n; i++) { float k = i / (float)n, a = k * round, r = Mathf.Lerp(r0, 40, Mathf.Pow(k, .85f)); if (k > .93f) r = Mathf.Lerp(r, 0, (k - .93f) / .07f); l.Add(new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r)); }
            }
            else if (plan == 1)
            {
                // Serpent: three long bends across the whole mountain
                float L = Rf(205, 235), A = Rf(36, 46), p = Rf(1.25f, 1.55f) * 6.283f; for (int i = 0; i <= n; i++) { float k = i / (float)n; l.Add(new Vector3(k * L, 0, A * Mathf.Sin(k * p) * Mathf.Min(1, k * 5))); }
            }
            else if (plan == 2)
            {
                // Ring: the way splits, runs round a rift on both sides and meets again before the Mother cap
                float a = Rf(62, 70), b = Rf(50, 58); twin = new List<Vector3>(); l.Add(new Vector3(-a - 30, 0, 0)); for (int i = 0; i <= n; i++) { float an = Mathf.PI * (1 - i / (float)n); l.Add(new Vector3(Mathf.Cos(an) * a, 0, Mathf.Sin(an) * b)); twin.Add(new Vector3(Mathf.Cos(an) * a, 0, -Mathf.Sin(an) * b)); }
                l.Add(new Vector3(a + 46, 0, Rf(-14, 14))); fork = .06f; meet = .84f; rift = new Vector4(0, 0, a - 26, b - 23);
            }
            else if (plan == 3)
            {
                // Crater: down along the walls of one great rift, with ways out onto its shelves
                float a = Rf(66, 74), b = Rf(56, 62), round = Rf(4.2f, 4.8f); for (int i = 0; i <= n; i++) { float k = i / (float)n, an = k * round; l.Add(new Vector3(Mathf.Cos(an) * a, 0, Mathf.Sin(an) * b)); }
                var e = l[l.Count - 1]; l.Add(e + e.normalized * 6 + new Vector3(-Mathf.Sin(round), 0, Mathf.Cos(round)) * 38); rift = new Vector4(0, 0, a - 26, b - 24);
            }
            else
            {
                // Twins: two loops one behind the other, with a grove where they touch
                float L = Rf(200, 225), A = Rf(38, 46); twin = new List<Vector3>(); for (int i = 0; i <= n; i++) { float k = i / (float)n, s = A * Mathf.Sin(k * 6.283f); l.Add(new Vector3(k * L, 0, s)); if (k <= .5f) twin.Add(new Vector3(k * L, 0, -s)); } fork = 0; meet = .5f;
            }
            return l;
        }

        /// Sizes alternate, so every squeeze through a burrow ends in a view
        float NextSize(ref int row, out bool grove) { grove = row < 0 ? Chance(.5f) : row >= 1 ? false : Chance(.62f); row = grove ? Mathf.Max(1, row + 1) : Mathf.Min(0, row) - 1; if (row <= -3) { grove = true; row = 1; } return grove ? Rf(13, 16.5f) : Rf(7.5f, 10.5f); }
        Room Place(Vector3 p, float R, bool grove) { var r = Blob(RoomKind.Medium, p, R, grove ? R * Rf(.95f, 1.15f) + 1 : R * Rf(.72f, .9f) + 1); r.use = grove ? RoomUse.Grove : RoomUse.Garden; return r; }

        /// Strings rooms along a line. from = the room it starts at (null = the line starts with a room), to = the room it has to reach.
        bool String_(List<Vector3> line, Room from, Room to, int row, List<Room> into)
        {
            var last = from; int i = 0; float least = 0;
            while (true)
            {
                bool grove; float R = NextSize(ref row, out grove), L = Rf(8, 14); if (last == null) { R = Rf(9, 10.5f); grove = false; row = -1; }
                if (last != null) { least = last.R + R + L; while (i < line.Count && D2(line[i], last.pos) < least) i++; }
                if (i >= line.Count) break; var p = line[i]; if (to != null && D2(p, to.pos) < to.R + R + 6) break;
                bool free = true; foreach (var o in rooms) if (!o.open && D2(o.pos, p) < o.R + R + 5) free = false; foreach (var z in zones) if (D2(z.pos, p) < z.Ext(To(z.pos, p)) * 1.1f + R + 2) free = false;
                if (!free) { if (R > 9) { R = 8; grove = false; } i += 2; if (i >= line.Count) break; free = true; p = line[i]; foreach (var o in rooms) if (!o.open && D2(o.pos, p) < o.R + R + 4) free = false; foreach (var z in zones) if (D2(z.pos, p) < z.Ext(To(z.pos, p)) * 1.1f + R + 2) free = false; if (!free) return false; if (to != null && D2(p, to.pos) < to.R + R + 6) break; }
                var r = Place(p, R, grove); if (last != null && !Vein(last, r)) return false; into.Add(r); last = r;
            }
            return to == null || last != null && Vein(last, to);
        }
        bool Vein(Room a, Room b) { float g = Gap(a, b); if (g < 3 || g > WidestGap || !Straight(a, b)) return false; gullet.Add(Bore(a, b, Rf(5, 6.4f), Rf(4.8f, 6.2f), false)); return true; }

        bool Grow()
        {
            ways = new Bag<Way>(rnd, Way.Arch, Way.Ramp, Way.Arch); List<Vector3> twin; float fork, meet; Vector4 rift; var line = Growth(out twin, out fork, out meet, out rift);
            float turn = Rf(0, 6.283f), ct = Mathf.Cos(turn), st = Mathf.Sin(turn), warp = Rf(0, 900), bend = Rf(5, 10); int flip = Chance(.5f) ? 1 : -1;
            Func<Vector3, Vector3> M = p => { float x = p.x + bend * Noise(p.x * .022f, warp, p.z * .022f), z = (p.z + bend * Noise(p.x * .022f, warp + 31, p.z * .022f)) * flip; return new Vector3(x * ct - z * st, 0, x * st + z * ct); };
            for (int i = 0; i < line.Count; i++) line[i] = M(line[i]); if (twin != null) for (int i = 0; i < twin.Count; i++) twin[i] = M(twin[i]); line = Even(line); if (twin != null) twin = Even(twin);

            // the rift belongs to the growth, or it opens somewhere beside the Throat
            if (rift.z > 0 && !Chasm(M(Vector3.zero), rift.z, rift.w, turn, Ri(5, 8), plan == 3 || Chance(.5f) ? Bottom.River : Bottom.Basin)) return false;

            landmark = Blob(RoomKind.Landmark, line[line.Count - 1], Rf(19, 22), Rf(25, 30)); landmark.use = RoomUse.Hall;
            line.RemoveRange(Mathf.Max(1, line.Count - 24), Mathf.Min(24, line.Count - 1)); if (!String_(line, null, landmark, 0, throat) || throat.Count < 6) return false; throat.Add(landmark);
            if (twin != null)
            {
                // the second branch leaves an early room and comes back to a later one
                Room a = Nearest_(twin[0], null), b = Nearest_(twin[twin.Count - 1], a); if (a == null || b == null) return false; var other = new List<Room>(); if (!String_(twin, a, b, -1, other) || other.Count < 2) return false;
            }
            // the train stop, in line with the first burrow
            var first = throat[0]; var back = -To(first.pos, throat[1].pos); station = null;
            for (int i = 0; i < 24 && station == null; i++) { var d = Quaternion.Euler(0, (i % 2 == 0 ? 1 : -1) * i * 4, 0) * back; var p = first.pos + d * (E(first, d) + 10 + Rf(8, 13)); if (Clear_(p, 10, 7, first)) { station = Hall(RoomKind.Station, p, 10, 8.5f, 8, Shape.Dome, 0); Bore(first, station, 7.5f, 7, false); } } if (station == null) return false;

            if (zones.Count == 0)
            {
                float a = Rf(27, 33), b = a * Rf(.7f, .82f); Vector3 p; if (!Nook(a, 3, 5, 13, 60, out p) || !Chasm(p, a, b, Rf(0, 3.14f), Ri(4, 7), Chance(.4f) ? Bottom.Basin : Chance(.6f) ? Bottom.River : Bottom.Abyss)) return false;
            }
            // what has grown onto the Throat
            for (int i = 0, n = Ri(9, 13); i < n; i++) { bool big = i < 2 && Chance(.6f); float R = big ? Rf(12, 14.5f) : Rf(6.8f, 10); Vector3 p; if (!Nook(R, 3, 5, 14, 24, out p)) { R = 6.5f; if (!Nook(R, 3, 5, 16, 24, out p)) continue; big = false; } Place(p, R, big); }
            if (rooms.Count < 18 || !Web(Pairs(27), 0, () => Rf(4.2f, 5.6f), () => Rf(4.2f, 5.6f))) return false;
            // blind ends for the nests, away from the train
            var hosts = rooms.FindAll(r => !r.open && r != station && r != landmark && D2(r.pos, station.pos) > 60 && Deg(r) < 4); Mix(hosts); int nests = Ri(2, 5);
            foreach (var r in hosts) { if (nests <= 0) break; var s = Side(RoomKind.Medium, r, Rf(6.8f, 8.4f), 6, 13); if (s == null) continue; s.h = s.rx * .85f; s.use = RoomUse.Nest; Bore(r, s, Rf(4.2f, 4.8f), Rf(4.2f, 5), false); nests--; }
            Sinkholes(Ri(1, 3)); if (!Ends(() => Rf(4.2f, 5.4f), 5, new[] { Bar.Caps, Bar.Spring, Bar.Puff })) return false;
            Deepen(); Shortcuts(Ri(6, 10)); Purposes(); return true;
        }
        /// The same line with points a metre apart
        static List<Vector3> Even(List<Vector3> l) { var o = new List<Vector3> { l[0] }; float run = 0, next = 1; for (int i = 1; i < l.Count; i++) { float s = D2(l[i - 1], l[i]); while (next <= run + s) { o.Add(Vector3.Lerp(l[i - 1], l[i], (next - run) / Mathf.Max(.001f, s))); next += 1; } run += s; } return o; }
        Room Nearest_(Vector3 p, Room but) { Room b = null; float d = 1e9f; foreach (var r in throat) if (r != but && D2(r.pos, p) - r.R < d) { d = D2(r.pos, p) - r.R; b = r; } return b; }
        /// A free place beside something that exists. The more neighbours, the better: the warren stays dense.
        bool Nook(float R, float gap, float lo, float hi, int tries, out Vector3 best)
        {
            best = Vector3.zero; float bd = 1e9f; for (int k = 0; k < tries * 6; k++)
            {
                var from = rooms[Ri(0, rooms.Count)]; if (from == station || from.open && from.zone.Q(from.pos.x, from.pos.z) < .85f) continue; var d = Turned(Rf(0, 6.283f)); if (from.open) d = To(from.zone.pos, from.pos); var p = from.pos + d * (E(from, d) + R + Rf(lo, hi)); if (!Clear_(p, R, gap) || D2(p, station.pos) < R + 34) continue;
                float c = Rf(0, 20); foreach (var o in rooms) if (o != from && D2(o.pos, p) - o.R - R < 24) c -= 9; if (c < bd) { bd = c; best = p; }
            }
            return bd < 1e8f;
        }

        /// Quiet rooms whose floor has fallen in
        void Sinkholes(int want)
        {
            var l = rooms.FindAll(r => !r.open && r.kind == RoomKind.Medium && r.use != RoomUse.Nest && r != throat[0] && Deg(r) <= 2 && D2(r.pos, station.pos) > 70); Mix(l);
            foreach (var r in l)
            {
                if (shafts.Count >= want) break; bool fits = true; foreach (var s in shafts) if (D2(s.host.pos, r.pos) < 60) fits = false; foreach (var o in rooms) if (o != r && !o.open && D2(o.pos, r.pos) < o.R + 14) fits = false; foreach (var z in zones) if (D2(z.pos, r.pos) < z.Ext(To(z.pos, r.pos)) * 1.12f + 14) fits = false; if (!fits) continue;
                r.shape = Shape.Dome; r.lobes.Clear(); r.rx = Rf(10, 10.8f); r.rz = r.rx * Rf(.94f, 1); r.h = Rf(9, 11.5f); r.use = RoomUse.Shaft; shafts.Add(new Shaft { host = r, radius = Rf(2.3f, 2.8f) });
            }
        }

        // ---------- up and down ----------

        /// The Throat sinks steadily, whatever hangs on it lies a storey higher or lower
        void Deepen()
        {
            var from = new Dictionary<Room, float> { { station, 0 } }; var q = new List<Room> { station }; float long_ = 1; foreach (var t in gullet) if (t.a == landmark || throat.Contains(t.b)) long_ += Gap(t.a, t.b); float slope = Mathf.Min(.24f, Rf(20, 30) / long_);
            while (q.Count > 0)
            {
                q.Sort((x, y) => from[y].CompareTo(from[x])); var r = q[0]; q.RemoveAt(0);
                foreach (var t in tunnels) { var o = t.a == r ? t.b : t.b == r ? t.a : null; if (o == null || from.ContainsKey(o)) continue; float g = Mathf.Max(3, Gap(r, o)); from[o] = from[r] - (r == station ? .5f : gullet.Contains(t) ? g * slope + (o.use == RoomUse.Grove || o == landmark ? Rf(.6f, 1.6f) : 0) : t.way == Way.Gorge ? g * Rf(-.06f, .30f) : Rf(-2, 4)); q.Add(o); }
            }
            foreach (var r in rooms) if (from.ContainsKey(r)) r.pos.y = from[r];
        }
        /// Adds passages of one sort while they are still needed. Steeper ones are allowed, Settle evens them out.
        void Second(List<Edge_> l, Func<Edge_, bool> fits, Func<bool> needed)
        {
            foreach (var e in l) { if (!needed()) return; if (!fits(e) || e.a == station || e.b == station || e.a.pocket || e.b.pocket || e.a == exit || e.b == exit || e.a == vault || e.b == vault || Mathf.Abs(e.a.pos.y - e.b.pos.y) > Gap(e.a, e.b) * .6f + 1 || Tangled(e.a, e.b) || Narrowly(e.a, e.b)) continue; Bore(e.a, e.b, Rf(4.6f, 5.6f), Rf(4.6f, 5.6f), false); }
        }
        /// Loops between places whose heights allow a walk
        void Shortcuts(int want)
        {
            var l = Pairs(WidestGap);
            // nobody gets trapped with the monster under the Mother cap, and the rift is a way through, not a dead end
            Second(l, e => e.a == landmark || e.b == landmark, () => Deg(landmark) < 2); foreach (var z in zones) { var y = z; Second(l, e => (e.a.zone == y) != (e.b.zone == y), () => Deg(y.rooms[0]) < 3); }
            for (int pass = 0; pass < 2; pass++) foreach (var e in l)
                {
                    if (want <= 0) return; if (e.a.use == RoomUse.Nest || e.b.use == RoomUse.Nest || e.a == station || e.b == station || e.a == exit || e.b == exit || e.a == vault || e.b == vault || e.a.pocket || e.b.pocket) continue; int da = Deg(e.a), db = Deg(e.b); if (pass == 0 && da > 1 && db > 1 && e.a != landmark && e.b != landmark || da > 3 || db > 3) continue;
                    if (Mathf.Abs(e.a.pos.y - e.b.pos.y) > Gap(e.a, e.b) * .36f || Tangled(e.a, e.b) || Narrowly(e.a, e.b) || pass == 1 && Dist(e.a)[e.b.id] < 3) continue; Bore(e.a, e.b, Rf(4.2f, 5.4f), Rf(4.2f, 5.4f), true); want--;
                }
        }
        /// Makes every slope walkable and hangs the rift between its shelves
        void Settle()
        {
            for (int i = 0; i < 400; i++) foreach (var t in tunnels) { float d = t.b.pos.y - t.a.pos.y, m = Lim(t); if (t.a == station || t.b == station) m = Mathf.Min(m, 1); if (Mathf.Abs(d) <= m) continue; float c = (Mathf.Abs(d) - m) * .5f * Mathf.Sign(d); t.a.pos.y += c; t.b.pos.y -= c; }
            float s = station.pos.y; foreach (var r in rooms) r.pos.y -= s; foreach (var t in tunnels) if (Ledge(t.bar)) t.b.pos.y = t.a.pos.y + Rf(4.4f, 6.2f);
            floorMin = 1e9f; floorMax = -1e9f; foreach (var r in rooms) { floorMin = Mathf.Min(floorMin, r.pos.y); floorMax = Mathf.Max(floorMax, r.pos.y); }
            foreach (var z in zones) { float lo = 1e9f, hi = -1e9f; foreach (var r in z.rooms) { lo = Mathf.Min(lo, r.pos.y); hi = Mathf.Max(hi, r.pos.y); } z.floor = lo - (z.bottom == Bottom.Abyss ? Rf(18, 24) : z.bottom == Bottom.River ? Rf(9, 12) : Rf(7, 10)); z.top = hi + z.sky; z.pos.y = (lo + hi) * .5f; }
        }

        // ---------- what lives where ----------

        /// Blind ends are nests, knots with many ways out are held together by roots, some quiet gardens are flooded
        void Purposes()
        {
            var calm = new List<Room>(); foreach (var r in rooms)
            {
                if (r.open || r.use != RoomUse.Garden) continue; int n = Deg(r); if (n == 1) r.use = RoomUse.Nest; else if (n >= 4 && r.R < 11) r.use = RoomUse.Roots; else if (r != throat[0] && r.R > 7.4f) calm.Add(r);
            }
            Mix(calm); for (int i = 0, k = Ri(2, 5); i < calm.Count && i < k; i++) calm[i].use = RoomUse.Pool;
        }
        /// Bowls for the pools, and no pillar or terrace in a sinkhole
        void Hollowed()
        {
            foreach (var r in rooms)
            {
                if (r.use == RoomUse.Shaft) r.bumps.Clear(); if (r == landmark) r.bumps.RemoveAll(b => D2(b.p, r.pos) < b.a + 6.5f);
                if (r.use != RoomUse.Pool) continue; r.bumps.RemoveAll(b => b.kind == BumpKind.Pillar || b.kind == BumpKind.Mesa); Bump best = null; float t;
                for (int k = 0; k < 60; k++)
                {
                    float a = r.R * Rf(.34f, .52f), b = a * Rf(.7f, .95f); var p = r.At(Rf(0, 6.283f), Rf(.3f, .62f)); if (best != null && best.a >= a) continue; bool ok = true;
                    foreach (var e in tunnels) if (ok && (e.a == r || e.b == r)) for (int j = 1; j < e.pts.Count; j++) if (SegD(p, e.pts[j - 1], e.pts[j], out t) < b + 1.4f) { ok = false; break; } if (ok) best = new Bump { kind = BumpKind.Lake, p = p, a = a, b = b, h = PoolDeep, turn = Rf(0, 3.14f) };
                }
                if (best == null) { r.use = RoomUse.Garden; continue; } r.bumps.RemoveAll(b => D2(b.p, best.p) < b.a + best.a); r.bumps.Add(best); pools.Add(new Vector4(best.p.x, r.pos.y - .35f, best.p.z, best.a * 1.15f));
            }
        }

        /// Floors without a step where something big stands or the floor has to be level. Runs just before the rock is cut.
        void Even() { foreach (var r in rooms) if (r == landmark || r.use == RoomUse.Shaft || r.use == RoomUse.Pool || r.use == RoomUse.Nest) r.step = 0; }

        // ---------- the burrows ----------

        /// Bends every burrow as far as the rock around it allows. A worm never digs straight.
        void Meander()
        {
            foreach (var t in tunnels)
            {
                if (t.way != Way.Gorge || t.bar != Bar.None && t.bar != Bar.Puff || t.a == station || t.b == station || t.to - t.from < 4) continue; var keep = new List<Vector3>(t.pts); int from = t.from, to = t.to;
                Vector3 a = t.a.pos, b = t.b.pos, u = To(a, b), s = new Vector3(-u.z, 0, u.x); float ea = E(t.a, u) * .92f, eb = E(t.b, -u) * .92f, L = D2(a, b), g = L - ea - eb; float side = Chance(.5f) ? 1 : -1;
                for (int tries = 0; tries < 7; tries++)
                {
                    // first two bends the size of the gap, then smaller and smaller ones
                    float size = Mathf.Min(11, g * .5f) * (1 - tries * .13f), one = side * size * Rf(.35f, 1), two = -side * size * Rf(.2f, .75f); side = -side; var raw = new List<Vector3>(); int n = 60; for (int i = 0; i <= n; i++) { float d = ea + g * i / n, k = i / (float)n, ease = Mathf.Sin(k * Mathf.PI); raw.Add(a + u * d + s * (one * ease * ease * (1.25f - .5f * k) + two * Mathf.Sin(k * 6.283f) * .8f)); }
                    float len = 0; for (int i = 1; i <= n; i++) len += D2(raw[i - 1], raw[i]); if (len < 4) break; int m = Mathf.Max(4, Mathf.CeilToInt(len / 2)), j = 1; float run = 0; var pts = new List<Vector3>(); int na = Mathf.Max(1, Mathf.CeilToInt(ea / 2)), nb = Mathf.Max(1, Mathf.CeilToInt(eb / 2));
                    for (int i = 0; i < na; i++) pts.Add(new Vector3(a.x, a.y, a.z) + u * (ea * i / na)); int f0 = pts.Count;
                    for (int i = 0; i <= m; i++) { float at = len * i / m; while (j < n && run + D2(raw[j - 1], raw[j]) < at) { run += D2(raw[j - 1], raw[j]); j++; } var p = Vector3.Lerp(raw[j - 1], raw[j], (at - run) / Mathf.Max(.01f, D2(raw[j - 1], raw[j]))); p.y = Mathf.Lerp(a.y, b.y, i / (float)m); pts.Add(p); } int t0 = pts.Count - 1;
                    for (int i = 1; i <= nb; i++) { var p = b - u * (eb * (1 - i / (float)nb)); p.y = b.y; pts.Add(p); }
                    if (!Roomy(t, pts, f0, t0)) continue; t.pts.Clear(); t.pts.AddRange(pts); t.from = f0 + 1; t.to = t0 - 1; t.mid = t.pts[(t.from + t.to) / 2]; keep = null; break;
                }
                if (keep != null) { t.from = from; t.to = to; }
            }
        }
        /// Is there solid rock between this burrow and everything it does not lead to?
        bool Roomy(Tunnel t, List<Vector3> pts, int from, int to)
        {
            float half = t.width * .5f; for (int i = from; i <= to; i++)
            {
                var p = pts[i]; foreach (var o in rooms) { if (o.open && o.zone != null) continue; float d = D2(o.pos, p) - o.R; if (o == t.a || o == t.b) continue; if (d < half + 3.4f) return false; }
                foreach (var z in zones) { if (t.a.zone == z || t.b.zone == z) { if (i - from > 3 && to - i > 3 && z.Q(p.x, p.z) < 1.1f) return false; continue; } if ((z.Q(p.x, p.z) - 1.16f) * z.b < half + 2) return false; }
                foreach (var e in tunnels) if (e != t && e.way == Way.Gorge) for (int k = 0; k < e.pts.Count; k++) { if ((e.a == t.a || e.a == t.b) && D2(e.pts[k], e.a.pos) < e.a.R + 7 || (e.b == t.a || e.b == t.b) && D2(e.pts[k], e.b.pos) < e.b.R + 7) continue; if (D2(e.pts[k], p) < half + e.width * .5f + 3.4f) return false; }
            }
            return true;
        }

        // ---------- hazards ----------

        /// Places where spores burst out of the ground: the nests, and the burrows between the groves. A cloud fills a burrow for a minute, so only burrows with another way round.
        void Vents()
        {
            var walk = WalkHome(); var l = new List<HazardSite>(); int want = Ri(9, 14); var nests = rooms.FindAll(r => r.use == RoomUse.Nest && walk[r.id] >= 0); Mix(nests);
            foreach (var r in nests) if (l.Count < 5 && Apart(r.pos)) l.Add(new HazardSite { kind = SiteKind.Vent, room = r.id, pos = r.At(Rf(0, 6.283f), .42f), dir = Turned(Rf(0, 6.283f)), width = r.R * 2, roof = Mathf.Min(9, r.h), walk = walk[r.id] });
            var ts = tunnels.FindAll(t => Foot(t) && CanBlock(t) && t.way == Way.Gorge && !t.tight && t.to - t.from > 5 && t.a != station && t.b != station && walk[t.a.id] >= 0 && walk[t.b.id] >= 0); Mix(ts);
            foreach (var t in ts) { if (l.Count >= want) break; int i = Ri(t.from + 2, t.to - 1); var p = t.pts[i]; bool ok = Apart(p); foreach (var s in l) if (D2(s.pos, p) < 16) ok = false; if (ok) { var d = Flatly(t.pts[i + 1] - t.pts[i - 1]); p += new Vector3(-d.z, 0, d.x) * ((t.width * .5f - 1.05f) * (Chance(.5f) ? 1 : -1)); }
                if (ok) l.Add(new HazardSite { kind = SiteKind.Vent, tunnel = tunnels.IndexOf(t), pos = p, dir = Flatly(t.pts[i + 1] - t.pts[i - 1]), width = t.width, roof = t.height, walk = Mathf.Min(walk[t.a.id], walk[t.b.id]) + t.Length * .5f }); }
            hazards = l;
        }

        // ---------- the inspection ----------

        /// The water of a pool as a box that ends just inside the rock of its shore. leaks: a part of it would show in some other place behind the rock
        public Bounds Basin(Vector4 q, out bool leaks)
        {
            var o = new Vector3(q.x, q.y, q.z); var b = new Bounds(o, Vector3.zero); for (int i = 0; i < 72; i++) { var d = Turned(i * .08727f); float r = 0; while (r < q.w * 1.3f && Sample(o + d * r) > 0) r += .05f; b.Encapsulate(o + d * (r + .2f)); }
            int odd = 0; for (float x = b.min.x; x <= b.max.x; x += .2f) for (float z = b.min.z; z <= b.max.z; z += .2f) { var at = new Vector3(x, q.y, z); if (Sample(at) <= 0) continue; float far = (at - o).magnitude; for (float r = 0; r < far; r += .1f) if (Sample(Vector3.Lerp(o, at, r / far)) < -.15f) { odd++; break; } }
            leaks = odd > 4; b.min = new Vector3(b.min.x, q.y - 2.5f, b.min.z); b.max = new Vector3(b.max.x, q.y + .5f, b.max.z); return b;
        }

        /// Two burrows that break into each other, or into a room they do not lead to, make a mess of holes instead of a warren
        bool Merged()
        {
            foreach (var r in rooms) if (!r.open) foreach (var z in zones)
                    {
                        if (D2(r.pos, z.pos) > r.R + z.a * 1.4f) continue; Vector3 g, c = Ground(r.pos + Vector3.up * 2, out g) ? g + Vector3.up * 1.5f : r.pos + Vector3.up * 1.5f;
                        for (int i = 0; i < 24; i++) { var d = Turned(i * .2618f); for (float s = r.Ext(d) * .6f; s < r.Ext(d) + 9; s += .6f) { var p = c + d * s; if (Sample(p) <= 0) break; if (z.Q(p.x, p.z) > 1.02f) continue; bool led = false; float t0; foreach (var t in tunnels) if (t.a == r || t.b == r) for (int k = 1; k < t.pts.Count && !led; k++) if (SegD(p, t.pts[k - 1], t.pts[k], out t0) < t.width * .5f + 1.5f) led = true; if (led) break; fault = "room open to the rift"; return true; } }
                    }
            for (int n = 0; n < tunnels.Count; n++)
            {
                var t = tunnels[n]; if (t.way != Way.Gorge) continue; for (int i = t.from + 1; i < t.to; i++)
                {
                    var p = t.pts[i]; foreach (var r in rooms) if (!r.open && r != t.a && r != t.b && r.Q(p.x, p.z) < 1.1f && p.y > r.pos.y - 4 && p.y < r.pos.y + r.h) { fault = "burrow through a room"; return true; }
                    for (int m = 0; m < n; m++)
                    {
                        var e = tunnels[m]; if (e.way != Way.Gorge) continue; bool a = e.a == t.a || e.a == t.b, b = e.b == t.a || e.b == t.b;
                        for (int k = e.from + 1; k < e.to; k++) { var q = e.pts[k]; if ((q - p).magnitude > (t.width + e.width) * .5f + .5f || a && D2(q, e.a.pos) < e.a.R + 6 || b && D2(q, e.b.pos) < e.b.R + 6) continue; fault = "burrows run into each other"; return true; }
                    }
                }
            }
            return false;
        }

        bool SoundHollow()
        {
            // a bowl that other rock has filled up again stays dry
            for (int i = pools.Count - 1; i >= 0; i--) { Vector3 g; var q = pools[i]; if (Ground(new Vector3(q.x, q.y + 2, q.z), out g) && g.y < q.y - .6f) continue; pools.RemoveAt(i); foreach (var r in rooms) if (r.use == RoomUse.Pool && r.Q(q.x, q.z) < 1) r.use = RoomUse.Garden; }
            foreach (var q in pools) { bool leaks; Basin(q, out leaks); if (leaks) { fault = "a pool shows in another place"; return false; } }
            if (!RigShafts() || !PassagesFit() || Merged()) return false;
            foreach (var h in hazards) { Vector3 g; if (!Ground(h.pos + Vector3.up * 1.6f, out g) || Mathf.Abs(g.y - h.pos.y) > 2) { fault = "vent in the air"; return false; } h.pos = g; }
            if (landmark.pos.y > -16) { fault = "the Mother cap is not deep"; return false; } if (Deg(landmark) < 2) { fault = "the Mother cap is a dead end"; return false; }
            if (hazards.Count < 8) { fault = "few vents"; return false; }
            // groves are for the giants: open floor and a high roof
            foreach (var r in rooms) if (r.use == RoomUse.Grove || r == landmark) { int tall = 0, seen = 0; Vector3 g, c; for (int i = 0; i < 24; i++) { var p = r.At(i * 2.4f, .15f + .6f * (i % 5) / 4f); if (!Ground(p + Vector3.up * 3, out g)) continue; seen++; if (Ceiling(g + Vector3.up, out c) && c.y - g.y > (r == landmark ? 15 : 7.5f)) tall++; } if (seen < 15 || tall < (r == landmark ? 6 : 8)) { fault = "low grove"; return false; } }
            return true;
        }
    }
}
