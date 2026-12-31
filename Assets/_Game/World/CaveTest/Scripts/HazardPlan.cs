using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// What can happen in a cave. The number travels over the network, so new kinds go to the end.
    public enum HazardKind : byte { None, Bats, Tremor, Blackout, CeilingFall, BridgeTear, RunawayCart, GasBlast, Spores, SuperBounce, Surge }

    /// What a place in the cave is good for. Ceiling: a passage that can be buried. Bridge: a walkway that can tear.
    /// Track: a stretch of rail with a straight view along it. Vent: a wall or floor where gas comes out.
    public enum SiteKind : byte { Ceiling, Bridge, Track, Vent }

    /// A place prepared for an event. The generator fills Cave.hazards; the same cave type and seed must give the same
    /// list in the same order, because the host names a place by its index. Nothing closer than 25 m to the station.
    public class HazardSite
    {
        public SiteKind kind;
        public int tunnel = -1;       // index in Cave.tunnels, -1 for a place in a room
        public int room = -1;         // id of the room, -1 for a place in a passage
        public Vector3 pos;           // on the floor; for a bridge the middle of the deck
        public Vector3 dir;           // along the passage, flat, length 1
        public float width = 4;       // metres between the walls
        public float roof = 4;        // metres from the floor to the ceiling
        public float walk;            // metres of walking from the station
    }

    /// One event as the host announced it. Every machine plays it from this alone.
    public struct HazardOrder
    {
        public ushort id;             // counts up from 1 within one cave
        public HazardKind kind;
        public short site;            // index in Cave.hazards, or the point of the track the cart starts at, -1 for none
        public sbyte way;             // cart: 1 or -1 along the track. Blackout: 1 = the light does not come back
        public int seed;              // for everything random that has to look the same everywhere
        public double start;          // server time
    }

    /// When things happen in a shift. All times are shares of the shift, so a short test shift has the same shape.
    /// Calm: nothing but mining. Then the monster arrives and single events begin, they get denser, and the last part is chaos.
    public static class HazardClock
    {
        public const float Arrival = .30f, Storm = .60f, Chaos = .75f, Last = .97f;
        const float Shift = 600;      // the gaps below are seconds of a shift this long; a longer one stretches them and has as many events

        /// How long the gaps are in this cave. Rusty Vein is the easy one, so less happens there; the longer list of its deadly
        /// events is balanced by this and by the weights in HazardPicker. Goes with the danger the ticket terminal shows.
        static float Gap(CaveType type) { return type == CaveType.RustyVein ? 1.5f : type == CaveType.FungalHollow ? .85f : .8f; }

        /// Seconds into the shift at which an event starts. The first one is the arrival of the monster.
        public static List<float> Beats(int seed, float shift, CaveType type)
        {
            var rnd = new System.Random(unchecked(seed * 486187739 + 71)); var list = new List<float>(); float t = Arrival * Shift;
            while (t < Last * Shift)
            {
                list.Add(t * shift / Shift); float s = t / Shift, a = s < Storm ? 34 : s < Chaos ? 19 : 9, b = s < Storm ? 48 : s < Chaos ? 27 : 14;
                t += (a + (float)rnd.NextDouble() * (b - a)) * Gap(type);
            }
            return list;
        }

        /// 0 calm, 1 first events, 2 denser, 3 chaos
        public static int Phase(float share) { return share < Arrival ? 0 : share < Storm ? 1 : share < Chaos ? 2 : 3; }
    }

    /// Chooses what happens next. Host only. Knows nothing of Unity objects, so it is tested without the game.
    public class HazardPicker
    {
        /// Metres a second that count for the way home, a bit under walking speed, and seconds kept in reserve
        public const float Pace = 3.6f, Reserve = 25;
        /// An event is placed where somebody can see it, but not on top of anybody
        public const float Near = 9, Far = 48;

        readonly Cave cave; readonly CaveType type; readonly System.Random rnd; readonly HashSet<int> used = new HashSet<int>(); readonly int[] count = new int[16]; HazardKind last; int turn; ushort next = 1; bool dark;
        public HazardPicker(Cave cave, int seed) { this.cave = cave; type = cave.spec.type; rnd = new System.Random(unchecked(seed * 16777619 + 5)); }

        static int Limit(HazardKind k)
        {
            switch (k) { case HazardKind.Bats: return 5; case HazardKind.Blackout: return 3; case HazardKind.CeilingFall: return 4; case HazardKind.BridgeTear: return 2; case HazardKind.RunawayCart: return 6; case HazardKind.GasBlast: return 6; case HazardKind.Spores: return 8; case HazardKind.SuperBounce: return 1; case HazardKind.Surge: return 3; default: return 99; }
        }

        /// Weights of the kinds in a phase; what a cave does not have stays out
        void Weights(int phase, List<HazardKind> into)
        {
            void Add(HazardKind k, int w1, int w2, int w3) { int w = phase <= 1 ? w1 : phase == 2 ? w2 : w3; if (k == last || count[(int)k] >= Limit(k)) return; for (int i = 0; i < w; i++) into.Add(k); }
            Add(HazardKind.Tremor, type == CaveType.FloodedShaft ? 2 : 3, type == CaveType.FloodedShaft ? 1 : 2, type == CaveType.FloodedShaft ? 1 : 2); if (!dark) Add(HazardKind.Blackout, 2, 2, 3); Add(HazardKind.Bats, 0, 1, 1);
            if (type == CaveType.RustyVein) { Add(HazardKind.CeilingFall, 2, 2, 2); Add(HazardKind.RunawayCart, 2, 1, 2); Add(HazardKind.GasBlast, 1, 1, 1); Add(HazardKind.BridgeTear, 0, 1, 2); }
            else if (type == CaveType.FungalHollow) { Add(HazardKind.Spores, 4, 6, 9); Add(HazardKind.SuperBounce, 1, 2, 4); }
            else { Add(HazardKind.Surge, 3, 3, 3); Add(HazardKind.CeilingFall, 3, 4, 4); Add(HazardKind.GasBlast, 2, 3, 4); Add(HazardKind.BridgeTear, 0, 3, 3); }
        }

        /// The event that announces the monster
        public HazardOrder Arrival(double start) { return Make(HazardKind.Bats, -1, 0, start); }

        /// The next event. crew: where the living players are. track: points of the rail. left: seconds until the doors close.
        public HazardOrder Next(float share, float left, IList<Vector3> crew, IList<Vector3> track, double start)
        {
            int phase = HazardClock.Phase(share); var bag = new List<HazardKind>(); Weights(phase, bag);
            var target = crew.Count > 0 ? crew[turn++ % crew.Count] : cave.station.pos;
            while (bag.Count > 0)
            {
                var k = bag[rnd.Next(bag.Count)]; int site = -1; sbyte way = 0; bool ok = true;
                if (k == HazardKind.CeilingFall) ok = (site = Site(SiteKind.Ceiling, target, crew, left)) >= 0;
                else if (k == HazardKind.BridgeTear) ok = (site = Site(SiteKind.Bridge, target, crew, left)) >= 0;
                else if (k == HazardKind.GasBlast) ok = (site = Site(SiteKind.Vent, target, crew, left)) >= 0;
                else if (k == HazardKind.Spores) ok = (site = Site(SiteKind.Vent, target, crew, left)) >= 0;
                else if (k == HazardKind.RunawayCart) ok = Rail(target, track, out site, out way);
                else if (k == HazardKind.Blackout) way = (sbyte)(phase == 3 ? 1 : 0);
                if (ok) return Make(k, site, way, start); bag.RemoveAll(x => x == k);
            }
            // nothing fits here (the crew sits in the train, all places are used up): not one tremor after the other
            return Make(last == HazardKind.Tremor ? HazardKind.Bats : HazardKind.Tremor, -1, 0, start);
        }

        /// An event asked for by hand (tests, solo keys): the best place for it near a point
        public HazardOrder Force(HazardKind k, Vector3 at, IList<Vector3> track, double start)
        {
            int site = -1; sbyte way = 0; var crew = new[] { at };
            if (k == HazardKind.CeilingFall) site = Site(SiteKind.Ceiling, at, crew, 9999); else if (k == HazardKind.BridgeTear) site = Site(SiteKind.Bridge, at, crew, 9999); else if (k == HazardKind.GasBlast || k == HazardKind.Spores) site = Site(SiteKind.Vent, at, crew, 9999);
            else if (k == HazardKind.RunawayCart) Rail(at, track, out site, out way); else if (k == HazardKind.Blackout) way = 1;
            return Make(k, site, way, start);
        }

        HazardOrder Make(HazardKind k, int site, sbyte way, double start)
        {
            last = k; count[(int)k]++; if (site >= 0 && k != HazardKind.RunawayCart) used.Add(site); if (k == HazardKind.Blackout && way == 1) dark = true;
            return new HazardOrder { id = next++, kind = k, site = (short)site, way = way, seed = rnd.Next(1, int.MaxValue), start = start };
        }

        /// The best unused place of a kind: near the player whose turn it is, never on top of anybody, and never one that cuts the crew off
        int Site(SiteKind kind, Vector3 target, IList<Vector3> crew, float left)
        {
            int best = -1; float score = float.MaxValue;
            for (int i = 0; i < cave.hazards.Count; i++)
            {
                var s = cave.hazards[i]; if (s.kind != kind || used.Contains(i)) continue; float near = float.MaxValue; foreach (var p in crew) near = Mathf.Min(near, Vector3.Distance(p, s.pos)); if (near < Near) continue;
                float d = Vector3.Distance(target, s.pos), v = (d > Far ? 1000 + d : d) + (float)rnd.NextDouble() * 12; if (v >= score) continue;
                if (kind != SiteKind.Vent && !cave.MayClose(s.tunnel, crew, left)) continue; best = i; score = v;
            }
            return best;
        }

        /// First point of the rail the cart may reach: the platform stays a safe place
        public const int Platform = 14;
        /// Point of the rail where the crew's own cart stands, -1 = none. The runaway cart is not sent into it before it has passed the target.
        public int parked = -1;
        /// The cart starts out of sight, about 38 m of rail away from the target, and runs towards it. Only when somebody is near the rail.
        bool Rail(Vector3 target, IList<Vector3> track, out int from, out sbyte way)
        {
            from = -1; way = 1; if (track == null || track.Count < 24) return false; int at = 0; for (int i = 1; i < track.Count; i++) if ((track[i] - target).sqrMagnitude < (track[at] - target).sqrMagnitude) at = i;
            if (at < Platform || Vector3.Distance(track[at], target) > Far) return false; int back = Step(track, at, -1, 38), ahead = Step(track, at, 1, 38);
            // down towards the station when there is enough rail above, the cart then ends where the crew has to pass
            back = Mathf.Max(back, Platform); bool upper = !(parked >= at && parked <= ahead + 2) && ahead - at >= 6, lower = !(parked <= at && parked >= back - 2) && at - back >= 6; if (!upper && !lower) return false;
            way = (sbyte)(upper && (!lower || ahead - at >= at - back) ? -1 : 1); from = way < 0 ? ahead : back; return true;
        }
        static int Step(IList<Vector3> track, int i, int way, float metres) { while (i + way >= 1 && i + way <= track.Count - 2 && metres > 0) { metres -= Vector3.Distance(track[i], track[i + way]); i += way; } return i; }
    }

    public partial class Cave
    {
        /// Places prepared for events. Filled by the generator; FindHazards fills it for a cave that has none.
        public List<HazardSite> hazards = new List<HazardSite>();
        public const float HazardFree = 25;

        static bool Foot(Tunnel t) { return !t.blocked && !t.shut && (t.bar == Bar.None || t.bar == Bar.Steam || t.bar == Bar.Puff); }

        /// Metres of walking from the station to every room without ropes, ladders and closed ways, -1 where nobody gets on foot
        public float[] WalkHome(Tunnel without = null)
        {
            var d = new float[rooms.Count]; for (int i = 0; i < d.Length; i++) d[i] = -1; d[station.id] = 0; bool more = true;
            while (more) { more = false; foreach (var t in tunnels) { if (t == without || !Foot(t)) continue; float l = Mathf.Max(1, t.Length), a = d[t.a.id], b = d[t.b.id]; if (a >= 0 && (b < 0 || a + l < b - .01f)) { d[t.b.id] = a + l; more = true; } else if (b >= 0 && (a < 0 || b + l < a - .01f)) { d[t.a.id] = b + l; more = true; } } }
            return d;
        }

        /// Can that passage be closed now: every place that is reached on foot stays reachable, and everybody can still walk home before the train leaves
        public bool MayClose(int tunnel, IList<Vector3> crew, float left)
        {
            if (tunnel < 0 || tunnel >= tunnels.Count) return false; var t = tunnels[tunnel]; if (t.blocked) return false; float[] now = WalkHome(), then = WalkHome(t);
            for (int i = 0; i < now.Length; i++) if (now[i] >= 0 && then[i] < 0) return false;
            foreach (var p in crew) { float w = HomeFrom(p, then, t); if (w < 0 || w / HazardPicker.Pace + HazardPicker.Reserve > left) return false; }
            return true;
        }

        /// Metres home from a point; in a passage the longer of its two ends counts. closed: that passage will be shut
        public float HomeFrom(Vector3 p, float[] walk, Tunnel closed)
        {
            Room r = null; float best = float.MaxValue; foreach (var x in rooms) { float d = Vector3.Distance(x.pos, p) - x.R; if (d < best) { best = d; r = x; } }
            Tunnel t = null; if (best > 0) foreach (var x in tunnels) foreach (var q in x.pts) { float d = Vector3.Distance(q, p); if (d < best) { best = d; t = x; } }
            if (t == null) return r == null || walk[r.id] < 0 ? -1 : walk[r.id] + Vector3.Distance(r.pos, p);
            float a = walk[t.a.id], b = walk[t.b.id]; if (t != closed) { if (a < 0) return b < 0 ? -1 : b + t.Length; if (b < 0) return a + t.Length; } else if (a < 0 || b < 0) return -1;
            return Mathf.Max(a, b) + t.Length;
        }

        /// Places for a cave whose generator prepared none, worked out from its passages alone. The list does not depend on anything but the cave.
        public void FindHazards()
        {
            if (hazards.Count > 0) return; var walk = WalkHome(); var r = new System.Random(unchecked(seed * 7349 + (int)spec.type * 31 + 3)); var list = new List<HazardSite>();
            for (int n = 0; n < tunnels.Count; n++)
            {
                var t = tunnels[n]; if (!Foot(t) || t.pts.Count < 7 || t.a == station || t.b == station) continue; float a = walk[t.a.id], b = walk[t.b.id]; if (a < 0 || b < 0) continue; float far = Mathf.Min(a, b);
                if (t.way == Way.Bridge) { var c = t.Deck(.5f); if (Apart(c)) list.Add(new HazardSite { kind = SiteKind.Bridge, tunnel = n, pos = c, dir = Flatly(t.p1 - t.p0), width = t.width, roof = 9, walk = far + t.Length * .5f }); continue; }
                if (t.way != Way.Gorge) continue; int made = 0;
                for (int tries = 0; tries < 8 && made < (t.Length > 40 ? 2 : 1); tries++)
                {
                    int i = r.Next(3, t.pts.Count - 3); Vector3 g, c, p = t.pts[i]; if (RoomAt(p) != null || !Apart(p) || !Ground(p + Vector3.up * 1.5f, out g)) continue; bool crowd = false; foreach (var s in list) if ((s.pos - g).sqrMagnitude < 196) crowd = true; if (crowd) continue;
                    float roof = Ceiling(g + Vector3.up * 1.5f, out c) ? c.y - g.y : 8; bool fall = made == 0 && t.width < 7 && t.Length > 14 && roof > 2.2f;
                    list.Add(new HazardSite { kind = fall ? SiteKind.Ceiling : SiteKind.Vent, tunnel = n, pos = g, dir = Flatly(t.pts[i + 1] - t.pts[i - 1]), width = t.width, roof = Mathf.Min(roof, 9), walk = far + t.Length * .5f }); made++;
                }
            }
            // every second buried passage becomes a gas vent when there are few vents, so both kinds occur
            int vents = list.FindAll(s => s.kind == SiteKind.Vent).Count; for (int i = list.Count - 1; i >= 0 && vents < 3; i--) if (list[i].kind == SiteKind.Ceiling && list.FindAll(s => s.kind == SiteKind.Ceiling).Count > 3) { list[i].kind = SiteKind.Vent; vents++; }
            hazards = list;
        }
        bool Apart(Vector3 p) { return Vector3.Distance(p, station.pos) >= HazardFree; }
        static Vector3 Flatly(Vector3 d) { d.y = 0; return d.sqrMagnitude < 1e-6f ? Vector3.forward : d.normalized; }
    }
}
