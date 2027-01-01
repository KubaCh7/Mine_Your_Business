using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// The sign beside the way to the platform: ore goes to the train. One in every cave. The place is found after the whole cave is planned,
    /// without the luck of the plan, so nothing else of a cave moves because of it.
    public partial class CavePlan
    {
        public struct Sign { public Vector3 p; public float yaw; /* the train is to the right of whoever reads the front */ public bool right; }
        /// Room the sign takes, its front along -Z
        public static readonly ModelSize SignSize = new ModelSize { min = new Vector3(-1.08f, 0, -.45f), max = new Vector3(1.08f, 2.1f, .45f) };
        public readonly List<Sign> signs = new List<Sign>();

        /// way: along the walkway, to the train. side: from the sign to the walkway.
        void Point(Vector3 at, Vector3 way, Vector3 side)
        {
            // turned a little towards whoever comes back from the deep
            float yaw = Facing(Flat(side - way * .35f)); if (Airy(at, yaw)) signs.Add(new Sign { p = at, yaw = yaw, right = Vector3.Dot(Quaternion.Euler(0, yaw, 0) * Vector3.right, way) > 0 });
        }
        /// Is there air around the whole board, which reaches higher than the bin did
        bool Airy(Vector3 g, float yaw)
        {
            var q = Quaternion.Euler(0, yaw, 0); for (int u = -1; u <= 1; u++) foreach (float y in new[] { 1, 1.6f, 2.15f }) if (c.Sample(g + q * new Vector3(u * 1.03f, y, -.06f)) < .05f) return false; return true;
        }
        void OreSign()
        {
            if (signs.Count > 0) return;
            // beside the walkway on flat ground if it can be, else at its edge, else on a slope: a post stands anywhere
            for (int pass = 0; pass < 3; pass++) foreach (var t in c.tunnels)
                {
                    float way = pass == 0 ? .05f : pass == 1 ? -1.3f : -1.6f, rough = pass < 2 ? .5f : 1.1f; if (t.a != c.station && t.b != c.station) continue; var l = new List<Vector3>(t.pts); if (t.b == c.station) l.Reverse();
                    for (int i = 1; i < l.Count - 1; i++)
                    {
                        float far = Dist2(l[i], c.station.pos); if (far < 7 || far > (pass < 2 ? 20 : 30)) continue; var d = Flat(l[i - 1] - l[i + 1]);
                        for (int k = -1; k <= 1; k += 2) for (float off = t.width * .5f + 1.2f; off > t.width * .5f + way; off -= .2f)
                            {
                                var s = Side(d) * k; var p = l[i] + s * off; Lot lot; Vector3 g; if (!Fits("ore sign", SignSize, p, Facing(Flat(-s - d * .35f)), 1, way, rough, out lot, out g) || g.y < c.waterline + .3f) continue;
                                Point(g, d, -s); if (signs.Count == 0) continue; lots.Add(lot); return;
                            }
                    }
                }
        }
    }
}
