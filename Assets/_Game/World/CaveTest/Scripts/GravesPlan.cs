using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// The miners' graveyard: where the crews before you ended up, numbers 4801 to 4812. Worked out after the whole cave is planned and with
    /// its own luck, so nothing else of the cave moves. Ore and deposits keep away from it, feet do not: it has no colliders and no walkway runs through it.
    public partial class CavePlan
    {
        public struct Grave { public Vector3 p; public float yaw, lean; public int number; }
        public const int Crew = 12;
        public readonly List<Grave> graves = new List<Grave>(); public Vector3 candle;

        void Graves()
        {
            var luck = new System.Random(unchecked(c.seed * 7919 + (int)c.spec.type * 31 + 48)); float R(float a, float b) { return a + (float)luck.NextDouble() * (b - a); }
            var far = Feet(); var order = new List<Room>(); foreach (var r in c.rooms) if (r != c.station && far[r.id] > 18) order.Add(r); order.Sort((a, b) => { int k = Mathf.Abs(far[a.id] - 50).CompareTo(Mathf.Abs(far[b.id] - 50)); return k != 0 ? k : a.id.CompareTo(b.id); });
            var row = new List<Grave>(); var best = new List<Grave>();
            foreach (var r in order)
            {
                for (int k = 0; k < 24 && best.Count < Crew; k++)
                {
                    float a = R(0, 6.283f), q = Mathf.Sqrt(R(.02f, .5f)); var mid = r.At(a, q); var face = Flat(r.pos - mid); if (face == Vector3.zero) face = Dir(a); var side = Side(face); row.Clear();
                    for (int i = 0; i < Crew && row.Count + Crew - i > best.Count; i++)
                    {
                        float across = (i % 4 - 1.5f) * 1.45f + R(-.16f, .16f), deep = (i / 4 - 1) * 1.8f + R(-.16f, .16f); Vector3 g; if (!Lies(mid + side * across - face * deep, r, out g)) continue;
                        row.Add(new Grave { p = g, yaw = Facing(face) + R(-13, 13), lean = R(-9, 9), number = 4801 + i });
                    }
                    if (row.Count > best.Count) { best.Clear(); best.AddRange(row); candle = Vector3.zero; foreach (var t in best) candle += t.p; candle /= best.Count; }
                }
                if (best.Count >= 10) break;
            }
            if (best.Count < 5) return; graves.AddRange(best);
            // the lantern stands in front of the grave nearest to the middle
            var near = best[0]; foreach (var t in best) if ((t.p - candle).sqrMagnitude < (near.p - candle).sqrMagnitude) near = t; var q2 = Quaternion.Euler(0, near.yaw, 0); candle = near.p + q2 * new Vector3(.66f, 0, -.35f); Vector3 floor; if (c.Ground(candle + Vector3.up * 1.2f, out floor)) candle = floor;
            foreach (var t in graves) Keep("grave", t.p, .55f); bulbs.Add(new Bulb { p = candle + Vector3.up * .55f, kind = "lantern", power = .8f, of = -1 });
        }
        bool Lies(Vector3 p, Room r, out Vector3 g)
        {
            p.y = r.pos.y + 2.4f; if (!c.Ground(p, out g) || Mathf.Abs(g.y - r.pos.y) > 1.6f || g.y < c.waterline + .25f || !Vacant(g, .9f) || c.PathDist(g) < 1.15f) return false;
            if (c.Normal(g + Vector3.up * .15f).y < .9f || c.Sample(g + Vector3.up * 1.7f) <= .1f) return false;
            for (int i = 0; i < 4; i++) { Vector3 e; if (!c.Ground(g + Dir(i * 1.571f) * .5f + Vector3.up * 1.2f, out e) || Mathf.Abs(e.y - g.y) > .3f) return false; } return true;
        }
        /// Metres on foot from the train stop to every room, -1 where one needs a rope, a dive or a gate (the same rule as World.Reach)
        float[] Feet()
        {
            var d = new float[c.rooms.Count]; for (int i = 0; i < d.Length; i++) d[i] = -1; d[c.station.id] = 0; bool more = true;
            while (more)
            {
                more = false;
                foreach (var t in c.tunnels)
                {
                    if (t.blocked || t.shut || t.bar != Bar.None && t.bar != Bar.Steam && t.bar != Bar.Puff) continue; float a = d[t.a.id], b = d[t.b.id], l = Mathf.Max(1, t.Length);
                    if (a >= 0 && (b < 0 || a + l < b - .01f)) { d[t.b.id] = a + l; more = true; } else if (b >= 0 && (a < 0 || b + l < a - .01f)) { d[t.a.id] = b + l; more = true; }
                }
            }
            return d;
        }
    }
}
