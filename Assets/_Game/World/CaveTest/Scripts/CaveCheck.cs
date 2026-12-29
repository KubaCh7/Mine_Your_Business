// The inspection every mine has to pass before anybody sees it. A cave that fails is thrown away and drawn again.
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    public partial class Cave
    {
        /// Everything a mine promises: shafts that can be used, a track a cart can roll on, passages as wide as they should be, a sensible way down. "fault" says what was wrong.
        bool Sound()
        {
            if (Flooded) return FloodSound();
            if (Fungal) return SoundHollow();
            if (!Rusty) return true;
            return RigShafts() && TrackFits() && PassagesFit() && LeadsDown();
        }

        /// The cart needs flat ground, room at its sides and over it, and no steep part
        bool TrackFits()
        {
            if (track.Count < 60) { fault = "short track"; return false; }
            for (int i = 0; i < track.Count; i++)
            {
                Vector3 g, d = To(track[Mathf.Max(0, i - 1)], track[Mathf.Min(track.Count - 1, i + 1)]), s = new Vector3(-d.z, 0, d.x);
                for (int k = -1; k <= 1; k++)
                {
                    var p = track[i] + s * (k * .75f); if (!Ground(p + Vector3.up * 1.2f, out g)) { fault = "no floor under the track at " + i; return false; } if (Mathf.Abs(g.y - track[i].y) > .45f) { var at = RoomAt(g); fault = "bumpy track in " + (at == null ? "a drift" : at.kind.ToString()) + (g.y > track[i].y ? " up" : " down"); return false; }
                    if (Sample(track[i] + s * (k * 1.5f) + Vector3.up * 1.2f) <= 0 || Sample(p + Vector3.up * 2.5f) <= 0) { fault = "tight track at " + i; return false; }
                }
                if (i > 0 && Mathf.Abs(track[i].y - track[i - 1].y) > .13f) { fault = "steep track at " + i; return false; }
            }
            return true;
        }

        /// A walker of the size of the monster gets through every main passage, a player through every other one
        bool PassagesFit()
        {
            foreach (var t in tunnels)
            {
                if (t.way != Way.Gorge || t.bar != Bar.None || t.tight) continue; float side = t.width >= DriftWidth ? 1.1f : .7f, high = t.width >= DriftWidth ? 2.6f : 2.1f;
                for (int i = t.from; i <= t.to; i++)
                {
                    Vector3 g, d = To(t.pts[Mathf.Max(0, i - 1)], t.pts[Mathf.Min(t.pts.Count - 1, i + 1)]), s = new Vector3(-d.z, 0, d.x);
                    if (!Ground(t.pts[i] + Vector3.up * 1.3f, out g) || Mathf.Abs(g.y - t.pts[i].y) > .8f) { fault = "hole in passage " + (t.haul ? "haul " : "") + (i <= t.from + 1 || i >= t.to - 1 ? "end " : "middle ") + (t.a.open || t.b.open ? "at the chasm" : ""); return false; }
                    for (int k = -1; k <= 1; k++) if (Sample(g + s * (k * side) + Vector3.up * .9f) <= 0 || Sample(g + s * (k * side * .6f) + Vector3.up * high) <= 0) { fault = "narrow passage " + t.a.id + "-" + t.b.id; return false; }
                }
            }
            return true;
        }

        /// The Heart lies clearly below the train, and there is more than one way out of it
        bool LeadsDown()
        {
            if (landmark.pos.y > -4) { fault = "the Heart is not deep"; return false; }
            if (Deg(landmark) < 2) { fault = "the Heart is a dead end"; return false; }
            return true;
        }
    }
}
