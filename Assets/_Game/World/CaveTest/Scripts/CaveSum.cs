using UnityEngine;

namespace CaveTest
{
    public partial class Cave
    {
        /// One number for the layout of the cave: rooms, passages, the train rail and the size of the rock mesh, all
        /// rounded to whole centimetres. Machines that built the same cave get the same number; the network game
        /// compares it after loading. Never negative.
        public int Checksum()
        {
            int h = 17;
            Sum(ref h, (int)spec.type); Sum(ref h, seed); Sum(ref h, rooms.Count);
            foreach (var r in rooms) { Sum(ref h, (int)r.kind); Sum(ref h, r.pos); Sum(ref h, Cm(r.rx)); Sum(ref h, Cm(r.rz)); Sum(ref h, Cm(r.h)); Sum(ref h, r.open ? 1 : 0); }
            Sum(ref h, tunnels.Count);
            foreach (var t in tunnels) { Sum(ref h, t.a.id); Sum(ref h, t.b.id); Sum(ref h, (int)t.way); Sum(ref h, (int)t.bar); Sum(ref h, Cm(t.width)); Sum(ref h, t.pts.Count); foreach (var p in t.pts) Sum(ref h, p); }
            Sum(ref h, rail ? 1 : 0); Sum(ref h, railP); Sum(ref h, railF); Sum(ref h, railD); Sum(ref h, Cm(railA)); Sum(ref h, Cm(railB));
            Sum(ref h, triangles); Sum(ref h, chunks != null ? chunks.Length : 0);
            return h & 0x7FFFFFFF;
        }
        static int Cm(float v) { return Mathf.RoundToInt(v * 100); }
        static void Sum(ref int h, int x) { unchecked { h = h * 31 + x; } }
        static void Sum(ref int h, Vector3 p) { Sum(ref h, Cm(p.x)); Sum(ref h, Cm(p.y)); Sum(ref h, Cm(p.z)); }
    }
}
