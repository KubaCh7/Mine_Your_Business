// Where ore can sit in the walls: bare stone (never moss or grass) at the height of the hands, with level ground in
// front of it for a miner, and nothing built there. Worked out from the cave alone, so every machine gets the same list.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// A place in a wall: at lies on the rock, n points out of it, stand is where the miner stands
    public class Seam { public Vector3 at, n, stand; public int room; public float walk; }

    public partial class Cave
    {
        /// Metres between two places
        const float SeamGap = 2.7f, StandOff = 1.3f;

        /// Colour of the wall at this point, the same the rock mesh has there. False where moss, grass or patina covers the stone
        public bool Stone(Vector3 p, out Color32 look)
        {
            var no = Normal(p); Corner o; float m0, m1, m2, mo; Nearest(CutAt(p), p, no, out o, out m0, out m1, out m2); var tint = (Color)Look(p, out mo); if (dye == null) Base(p, no, 0); var f = o.f0; if (f == null) { look = Paint(Base(p, no, 0), tint, 1); return !Mossy(p, no, 0); }
            if (!f.dyed) { f.dyed = true; f.col = Base(f.c, f.n, f.shade); } look = Paint(f.col, tint, 1 + .13f * f.shade); return !Mossy(f.c, f.n, f.shade);
        }
        bool Mossy(Vector3 c, Vector3 n, float shade) { float mo; Look(c, out mo); return Mossy(mo, n, shade, Noise(c.x * .045f, c.y * .06f + 20, c.z * .045f)); }
        static bool Mossy(float mo, Vector3 n, float shade, float big) { return mo * 1.3f + shade * .30f + n.y * .24f + big * .3f > .62f; }

        /// Film only: "-oldcave" gives the caves and the ore of version 0.7 (no signs, no graves, the places of the ore as they were), to shoot an old scene again
        public static readonly bool Old = Array.IndexOf(Environment.GetCommandLineArgs(), "-oldcave") >= 0;
        /// Places in the walls of the rooms and passages. walk: metres from the train to each room, -1 = nobody gets there
        public List<Seam> Seams(float[] walk, Func<Vector3, float, bool> bare, Func<Vector3, float, bool> vacant)
        {
            var list = new List<Seam>(); var r = new System.Random(seed * 53 + (int)spec.type * 11 + 29);
            foreach (var a in rooms) if (a != station && walk[a.id] >= 0) Search(a, a.id, walk[a.id], r, bare, vacant, list);
            foreach (var s in shafts) if (walk[s.host.id] >= 0) Search(s.room, s.room.id, walk[s.host.id] + (s.top.y - s.floor.y) * 6, r, bare, vacant, list);
            foreach (var t in tunnels)
            {
                if (t.way != Way.Gorge || t.bar != Bar.None || t.tight || t.width < 3.2f || walk[t.a.id] < 0 || walk[t.b.id] < 0 || t.a == station || t.b == station) continue; float along = 0;
                for (int i = 1; i < t.pts.Count; i++)
                {
                    along += (t.pts[i] - t.pts[i - 1]).magnitude; if (i % 2 == 0 || i < 3 || i > t.pts.Count - 3) continue; var d = To(t.pts[i - 1], t.pts[i]); var side = new Vector3(-d.z, 0, d.x) * (r.NextDouble() < .5 ? 1 : -1); Vector3 g, other; Seam s;
                    if (!Ground(t.pts[i] + Vector3.up * 1.5f, out g) || !SeamAt(g, side, t.width, r, bare, vacant, list, out s)) continue;
                    if (!March(s.stand + Vector3.up * 1.2f, -side, 9, out other) || D2(other, s.at) < 2.7f) continue; // people and the cart still get past it
                    bool rail = false; foreach (var p in track) if (D2(p, s.at) < 1.7f && Mathf.Abs(p.y - s.at.y) < 3) { rail = true; break; } if (rail) continue;
                    s.room = along * 2 < t.Length ? t.a.id : t.b.id; s.walk = walk[t.a.id] <= walk[t.b.id] ? walk[t.a.id] + along : walk[t.b.id] + t.Length - along; list.Add(s);
                }
            }
            list.Sort((x, y) => x.walk != y.walk ? x.walk.CompareTo(y.walk) : x.at.x != y.at.x ? x.at.x.CompareTo(y.at.x) : x.at.z.CompareTo(y.at.z)); return list;
        }
        void Search(Room a, int id, float walk, System.Random r, Func<Vector3, float, bool> bare, Func<Vector3, float, bool> vacant, List<Seam> list)
        {
            int want = Mathf.Clamp((int)(a.R * 1.5f), Old ? 3 : 4, 16), got = 0; // a room with hardly any place is searched longer, so that every room can have its ore
            for (int k = 0; k < (Old ? want * 9 : got < 3 ? want * 60 : want * 12) && got < want; k++)
            {
                float an = (float)r.NextDouble() * 6.283f; Vector3 g; Seam s; var from = a.At(an, .30f + .45f * (float)r.NextDouble()); if (!Ground(from + Vector3.up * 2.4f, out g) || Mathf.Abs(g.y - a.pos.y) > 3.2f) continue;
                float turn = an + ((float)r.NextDouble() - .5f) * 1.6f; if (!SeamAt(g, new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)), a.R + 4, r, bare, vacant, list, out s)) continue; s.room = id; s.walk = walk + D2(s.at, a.pos); list.Add(s); got++;
            }
        }
        bool SeamAt(Vector3 g, Vector3 dir, float far, System.Random r, Func<Vector3, float, bool> bare, Func<Vector3, float, bool> vacant, List<Seam> list, out Seam o)
        {
            o = null; Vector3 at, x, stand; if (!March(g + Vector3.up * (1.05f + .5f * (float)r.NextDouble()), dir, far, out at)) return false; var n = Normal(at, 1); if (Mathf.Abs(n.y) > .5f || Vector3.Dot(n, dir) > -.45f) return false; var flat = new Vector3(n.x, 0, n.z).normalized;
            if (!Ground(at + flat * StandOff + Vector3.up * .5f, out stand)) return false; float high = at.y - stand.y; if (high < .8f || high > 1.7f || Normal(stand + Vector3.up * .1f).y < .8f || Sample(stand + Vector3.up) < .42f || Sample(stand + Vector3.up * 1.75f) < .2f || stand.y < waterline + .15f || at.y < waterline + .5f) return false;
            // the wall has to be about flat, or the stone around the ore would hang over an edge
            var side = Vector3.Cross(Vector3.up, flat); var up = Vector3.Cross(n, side); if (up.y < 0) up = -up; for (int i = 0; i < 4; i++) { var q = at + n * .9f + (i < 2 ? side * (i == 0 ? .6f : -.6f) : up * (i == 2 ? .5f : -.5f)); if (Sample(q) <= 0 || !March(q, -n, 1.35f, out x) || (x - q).magnitude < .45f) return false; }
            foreach (var s in list) if ((s.at - at).sqrMagnitude < SeamGap * SeamGap) return false; Color32 look; if (!Stone(at, out look) || !Diggable(at, n) || !bare(at, .7f) || !vacant(stand, .4f)) return false;
            o = new Seam { at = at, n = n, stand = stand }; return true;
        }
    }
}
