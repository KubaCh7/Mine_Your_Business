using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// Free places on the cave floor for things other systems put into a cave in the network game (ore, deposits).
    /// A spot lies in a room a player reaches on foot from the train stop: flat floor, room to stand, nothing built
    /// there and off the walkways. The list is worked out once per cave from the cave alone, so the same type and
    /// seed give the same spots.
    public partial class World
    {
        List<CaveSpot> spots, roped, walls; float[] reach;
        /// The same kind of places at the bottom of rope shafts. Players get there and back on the rope, a monster does not.
        public List<CaveSpot> RopeSpots { get { if (roped == null) roped = FindRoped(); return roped; } }
        public List<CaveSpot> Spots { get { if (spots == null) spots = FindSpots(); return spots; } }
        /// Places in the bare stone of the walls, for ore. Also at the bottom of rope shafts and behind sumps and gates
        public List<CaveSpot> WallSpots
        {
            get
            {
                if (walls != null) return walls; walls = new List<CaveSpot>(); if (plan == null) return walls; if (reach == null) reach = Reach(); var walk = (float[])reach.Clone();
                if (Wet) foreach (var t in cave.tunnels) { if (t.bar != Bar.Sump && t.bar != Bar.Gate) continue; bool far = reach[t.a.id] >= 0; int r = (far ? t.b : t.a).id; float d = reach[(far ? t.a : t.b).id]; if (d >= 0 && reach[r] < 0) walk[r] = d + t.Length * (t.bar == Bar.Sump ? 3 : 1.5f); }
                foreach (var s in cave.Seams(walk, plan.Bare, plan.Vacant)) walls.Add(new CaveSpot { Position = s.at, Normal = s.n, Room = s.room, Distance = s.walk }); return walls;
            }
        }
        /// Can this room be walked to, without a rope, a dive or a gate. The bottoms of rope shafts have numbers past the last room
        public bool OnFoot(int room) { if (reach == null) reach = Reach(); return room < reach.Length && reach[room] >= 0; }
        /// What the wall looks like at this point, for the stone around an ore. vertex colour of the rock shader
        public bool Stone(Vector3 p, out Material material, out Color32 look) { material = skin; return cave.Stone(p, out look); }
        /// How many rooms can be walked to from the train stop without ropes, ladders, locked ways or swimming, and how far the farthest one is
        public string Walk { get { if (reach == null) reach = Reach(); int n = 0; float far = 0; foreach (float d in reach) if (d >= 0) { n++; far = Mathf.Max(far, d); } return n + "/" + reach.Length + " komor pieszo, najdalej " + far.ToString("0") + " m"; } }

        /// Passages a player simply walks through. A rope, a ladder, a barricade, a gate, a raft or a dive is not one of them (a burst steam pipe can be run past).
        static bool OnFoot(Tunnel t) { return !t.blocked && !t.shut && (t.bar == Bar.None || t.bar == Bar.Steam || t.bar == Bar.Puff); }
        /// Metres of walking from the train stop to the middle of every room, -1 for a room that cannot be reached on foot
        float[] Reach()
        {
            var c = cave; var d = new float[c.rooms.Count]; for (int i = 0; i < d.Length; i++) d[i] = -1; d[c.station.id] = 0; bool more = true;
            while (more) { more = false; foreach (var t in c.tunnels) { if (!OnFoot(t)) continue; float a = d[t.a.id], b = d[t.b.id], l = Mathf.Max(1, t.Length); if (a >= 0 && (b < 0 || a + l < b - .01f)) { d[t.b.id] = a + l; more = true; } else if (b >= 0 && (a < 0 || b + l < a - .01f)) { d[t.a.id] = b + l; more = true; } } }
            return d;
        }
        List<CaveSpot> FindSpots()
        {
            var c = cave; var list = new List<CaveSpot>(); if (reach == null) reach = Reach(); var rnd = new System.Random(c.seed * 31 + (int)c.spec.type * 7 + 5);
            foreach (var r in c.rooms)
            {
                if (r == c.station || reach[r.id] < 0) continue; Search(r, reach[r.id], rnd, list);
            }
            list.Sort((x, y) => x.Distance != y.Distance ? x.Distance.CompareTo(y.Distance) : x.Position.x.CompareTo(y.Position.x)); return list;
        }
        /// Going down a rope and back counts as a long walk, so the richest ore of the cave tends to lie there
        List<CaveSpot> FindRoped()
        {
            var list = new List<CaveSpot>(); if (reach == null) reach = Reach(); var rnd = new System.Random(cave.seed * 37 + 3); foreach (var s in cave.shafts) if (reach[s.host.id] >= 0) Search(s.room, reach[s.host.id] + (s.top.y - s.floor.y) * 6, rnd, list); if (Wet) Sunken(rnd, list); return list;
        }
        void Search(Room r, float far, System.Random rnd, List<CaveSpot> list)
        {
            var c = cave; int want = Mathf.Clamp((int)(r.rx * r.rz * .1f), 2, 12), got = 0;
            for (int k = 0; k < want * 14 && got < want; k++)
            {
                float a = (float)rnd.NextDouble() * 6.283f, q = Mathf.Sqrt((float)rnd.NextDouble()) * .84f; Vector3 g; if (!c.Ground(r.At(a, q) + Vector3.up * 3.2f, out g) || Mathf.Abs(g.y - r.pos.y) > 3.2f || g.y < c.waterline + .2f) continue;
                var n = c.Normal(g + Vector3.up * .15f); if (n.y < .82f || c.Sample(g + Vector3.up * 1.9f) <= .1f || !Firm(g, .7f) || !Free(g, .9f, .3f) || plan != null && !plan.Vacant(g, .8f)) continue;
                bool close = false; foreach (var s in list) if ((s.Position - g).sqrMagnitude < 4.8f) { close = true; break; } if (close) continue;
                list.Add(new CaveSpot { Position = g, Normal = n, Room = r.id, Distance = far + Flat2(g, r.pos) }); got++;
            }
        }
        /// Up to count spots between nearest and farthest metres from the train stop, at least spacing metres apart (also from the spots already in the list). The same cave and the same arguments give the same spots.
        public int Pick(float nearest, float farthest, int count, float spacing, List<CaveSpot> into)
        {
            var band = new List<CaveSpot>(); foreach (var s in Spots) if (s.Distance >= nearest && s.Distance <= farthest) band.Add(s); if (band.Count == 0 || count <= 0 || into == null) return 0;
            var rnd = new System.Random(cave.seed * 131 + Mathf.RoundToInt(nearest * 10) * 7 + Mathf.RoundToInt(farthest * 10) * 3 + count); for (int i = band.Count - 1; i > 0; i--) { int k = rnd.Next(i + 1); var t = band[i]; band[i] = band[k]; band[k] = t; }
            int found = 0; float gap = spacing * spacing; foreach (var s in band) { if (found >= count) break; bool ok = true; foreach (var o in into) if ((o.Position - s.Position).sqrMagnitude < gap) { ok = false; break; } if (!ok) continue; into.Add(s); found++; }
            return found;
        }
    }
}
