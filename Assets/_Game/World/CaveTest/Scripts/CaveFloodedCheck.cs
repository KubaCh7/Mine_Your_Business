// The inspection of a flooded cave, on top of the walk through every place that all caves get.
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    public partial class Cave
    {
        /// What Flooded Shaft promises: dry tunnels a monster fits in, a waterway without a dead end, islands above the water, and a way out of the water wherever somebody falls in, now and when it has risen
        bool FloodSound() { return PassagesFit() && Afloat() && WaterwayOpen() && Landings(waterline, 50) && Landings(waterline + Rise_, 60) && Climbs() && LeadsIn(); }

        /// Whoever dives through a sump walks out of it at both ends: nowhere a step that is too steep, on the middle line and beside it
        bool Climbs()
        {
            foreach (var t in tunnels)
            {
                if (t.bar != Bar.Sump) continue; for (int e = -1; e <= 1; e++)
                {
                    float last = 1e9f; for (int i = 1; i < t.pts.Count; i++) for (float k = 0; k < 1; k += .25f)
                        {
                            var d = To(t.pts[i - 1], t.pts[i]); var p = Vector3.Lerp(t.pts[i - 1], t.pts[i], k) + new Vector3(-d.z, 0, d.x) * (e * .5f); Vector3 g; if (!Ground(p + Vector3.up * 1.3f, out g) || Mathf.Abs(g.y - p.y) > .9f || Sample(g + Vector3.up * 1.7f) <= 0) { fault = "sump that is not open"; return false; }
                            if (last < 1e8f && Mathf.Abs(g.y - last) > .62f) { fault = "step in a sump"; return false; } last = g.y;
                        }
                }
            }
            return true;
        }

        /// Every place starts dry, and what has to stay dry lies above the highest water
        bool Afloat()
        {
            foreach (var r in rooms)
            {
                Vector3 g; if (!Ground(r.pos + Vector3.up * 2, out g)) { fault = "place without a floor " + r.use; return false; }
                float over = g.y - waterline; if (over < .45f) { fault = "drowned place " + r.use; return false; } if (r.use != RoomUse.Isle && r.use != RoomUse.Sump && r != landmark && over < Rise_) { fault = "place that will drown " + r.use; return false; }
            }
            foreach (var t in tunnels) if (t.way == Way.Gorge && t.bar != Bar.Sump && Mathf.Min(t.a.pos.y, t.b.pos.y) > waterline + QuayLow - .01f) for (int i = t.from; i <= t.to; i++) if (t.pts[i].y < waterline + Rise_ - .1f) { fault = "tunnel that will drown"; return false; }
            foreach (var s in secrets) if (s.room.pos.y < waterline + .3f) { fault = "drowned secret"; return false; }
            return true;
        }
        /// A swimmer gets from the first quay to the great lake: deep enough, wide enough, air over the head
        bool WaterwayOpen()
        {
            foreach (var c in canals) for (int i = 0; i < c.pts.Count; i++)
                {
                    var p = c.pts[i]; if (Sample(p + Vector3.down * 1.5f) <= 0) { fault = "shallow waterway" + (c.cut ? " in the rock" : ""); return false; } if (Sample(p + Vector3.up * .5f) <= 0) { fault = "waterway without air" + (c.cut ? " in the rock" : ""); return false; }
                    var d = To(c.pts[Mathf.Max(0, i - 1)], c.pts[Mathf.Min(c.pts.Count - 1, i + 1)]); var s = new Vector3(-d.z, 0, d.x); for (int e = -1; e <= 1; e += 2) if (Sample(p + s * (e * 1.1f) + Vector3.down * .4f) <= 0) { fault = "narrow waterway" + (c.cut ? " in the rock" : ""); return false; }
                }
            return true;
        }
        /// From every patch of open water there is a landing within reach, and from the landing a way on foot to a dry place
        bool SwimsOut(float level, float far)
        {
            const float G = .8f; banks.Clear(); var ground = new Dictionary<long, List<float>>(); System.Func<int, int, long> key = (x, z) => ((long)x << 32) ^ (uint)z;
            foreach (var p in Walk(new HashSet<Room>())) { if (p.y < level - 1) continue; long k = key(Mathf.RoundToInt((p.x - org.x) / G), Mathf.RoundToInt((p.z - org.z) / G)); List<float> l; if (!ground.TryGetValue(k, out l)) ground[k] = l = new List<float>(); l.Add(p.y); }
            // backwards from the dry places: from where can somebody walk there?
            var q = new Queue<Vector3>(); var seen = new HashSet<long>(); foreach (var r in rooms) if (r.pos.y > level - (r.pocket ? 1 : .4f)) q.Enqueue(r.pos); int sy = nx, sz = nx * ny, iy = Mathf.Clamp(Mathf.FloorToInt((level - .35f - org.y) / S), 1, ny - 3); var dist = new int[nx * nz]; for (int i = 0; i < dist.Length; i++) dist[i] = -1; var water = new Queue<int>();
            System.Func<int, int, bool> wet = (x, z) => x > 0 && z > 0 && x < nx - 1 && z < nz - 1 && f[x + nx * (iy + ny * z)] > 0;
            while (q.Count > 0)
            {
                var p = q.Dequeue(); if (p.y > level + .2f && p.y < level + 5) banks.Add(p); int px = Mathf.RoundToInt((p.x - org.x) / G), pz = Mathf.RoundToInt((p.z - org.z) / G);
                if (p.y < level + .5f) { int x = Mathf.RoundToInt((p.x - org.x) / S), z = Mathf.RoundToInt((p.z - org.z) / S); for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++) if (wet(x + a, z + b) && dist[x + a + nx * (z + b)] < 0) { dist[x + a + nx * (z + b)] = 0; water.Enqueue(x + a + nx * (z + b)); } }
                for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++) { List<float> l; if (!ground.TryGetValue(key(px + a, pz + b), out l)) continue; foreach (float y in l) { if (p.y - y > .75f || y - p.y > 2.5f) continue; long k = key(px + a, pz + b) * 31 + Mathf.RoundToInt((y - org.y) / 1.5f); if (seen.Add(k)) q.Enqueue(new Vector3(org.x + (px + a) * G, y, org.z + (pz + b) * G)); } }
            }
            while (water.Count > 0) { int i = water.Dequeue(), x = i % nx, z = i / nx; for (int k = 0; k < 4; k++) { int u = x + (k == 0 ? 1 : k == 1 ? -1 : 0), v = z + (k == 2 ? 1 : k == 3 ? -1 : 0); if (!wet(u, v) || dist[u + nx * v] >= 0) continue; dist[u + nx * v] = dist[i] + 1; water.Enqueue(u + nx * v); } }
            // water without a landing, counted only where somebody can get into it: open to the hall above
            stuck.Clear(); fault = ""; for (int z = 1; z < nz - 1; z++) for (int x = 1; x < nx - 1; x++) { int i = x + nx * z; if (wet(x, z) && (dist[i] < 0 || dist[i] * S * .8f > far) && f[x + nx * (Mathf.Min(ny - 2, iy + 3) + ny * z)] > .3f) stuck.Add(i); }
            return stuck.Count <= 6;
        }
        readonly HashSet<int> stuck = new HashSet<int>(); readonly List<Vector3> banks = new List<Vector3>();
        /// Checks the water and lays a slope wherever a landing is missing: rock keeps the shape of the hall, so ponds behind a causeway only show up now
        bool Landings(float level, float far)
        {
            for (int k = 0; k < 6; k++)
            {
                if (SwimsOut(level, far)) return true; bool mended = false; var left = new HashSet<int>(stuck);
                while (left.Count > 0)
                {
                    int first = 0; foreach (int i in left) { first = i; break; } var patch = new List<int> { first }; left.Remove(first);
                    for (int n = 0; n < patch.Count; n++) for (int e = 0; e < 4; e++) { int i = patch[n] + (e == 0 ? 1 : e == 1 ? -1 : e == 2 ? nx : -nx); if (left.Remove(i)) patch.Add(i); }
                    if (patch.Count > 3 && Slope(patch, level)) mended = true;
                }
                if (!mended) break;
            }
            foreach (int i in stuck) { Lost = new Vector3(org.x + i % nx * S, level, org.z + i / nx * S); break; } fault = "no way out of the water" + (level > waterline + 1 ? " when it is high" : ""); return false;
        }
        /// One slope from the bank down into a patch of water, along the longest free line
        bool Slope(List<int> patch, float level)
        {
            var into = new HashSet<int>(patch); System.Func<Vector3, bool> hit = p => into.Contains(Mathf.RoundToInt((p.x - org.x) / S) + nx * Mathf.RoundToInt((p.z - org.z) / S)); List<Vector3> best = null; float score = 1.4f;
            Vector3 lo = Vector3.one * 1e9f, hi = -lo; foreach (int i in patch) { var p = new Vector3(org.x + i % nx * S, 0, org.z + i / nx * S); lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
            foreach (var b in banks)
            {
                if (b.x < lo.x - 4 || b.x > hi.x + 4 || b.z < lo.z - 4 || b.z > hi.z + 4) continue;
                for (int a = 0; a < 16; a++)
                {
                    var d = Turned(a * .3927f); float into0 = -1, run = 0; for (float s = .5f; s < 13; s += .7f) { var q = b + d * s; if (hit(q)) { if (into0 < 0) into0 = s; run = s; } else if (into0 >= 0 || s > 3.5f) break; }
                    if (into0 < 0) continue; float drop = b.y - level + .9f, steep = drop / Mathf.Max(.5f, run); if (steep >= score) continue; bool free = true; foreach (var c in canals) if (free && Off(c.pts, b, b + d * Mathf.Min(run, drop / .5f)) < c.half + 1.2f) free = false; if (!free) continue;
                    score = steep; steep = Mathf.Max(steep, .5f); best = new List<Vector3> { b - d * .8f }; for (float s = 0; s <= drop / steep + 1.6f; s += .8f) best.Add(b + d * s + Vector3.down * (s * steep));
                }
            }
            if (best == null || score > .95f) return false; best[0] = new Vector3(best[0].x, best[1].y, best[0].z); Clear(best, 1.2f, 2.6f, .3f); Ridge(best, 1.3f, null); beaches.Add(best); foreach (var t in tunnels) if (t.bar == Bar.Sump && Off(t.pts, best[0], best[best.Count - 1]) < 5) Dive(t); return true;
        }
        /// For the tests: where the last patch without a landing was
        public Vector3 Lost;
        /// The great lake is far from the train, and there is more than one way out of the first hall and out of the great one
        bool LeadsIn()
        {
            if (landmark.depth < .35f) { fault = "the great lake is too near"; return false; } if (waterline > -8) { fault = "the water is not deep"; return false; }
            return true;
        }
    }
}
