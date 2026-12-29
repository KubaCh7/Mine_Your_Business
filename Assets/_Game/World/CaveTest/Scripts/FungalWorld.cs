// What only Fungal Hollow has in the running game: caps that throw you up, caps that sink, sleeping puffballs and
// shallow glowing pools. FungalPlan.cs decided where they stand, this file only wakes them up.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    public partial class World
    {
        /// Holes under the sinking caps: middle, edge height (y) and radius (w). Whoever falls in is pulled out by the crew.
        readonly List<Vector4> wells = new List<Vector4>();
        bool Fallen(Vector3 p) { foreach (var q in wells) if (p.y < q.y - 9 && Flat2(p, new Vector3(q.x, 0, q.z)) < q.w) return true; return false; }

        /// Every place glows in its own colour
        void Tint(Vector3 p) { glowTint = Color.clear; if (!Fung) return; var r = cave.RoomAt(p); Hue(r != null ? r : cave.landmark); }

        /// Called at the end of Build(): made holds one object for every thing of the plan
        void Warren(GameObject[] made)
        {
            if (!Fung) return;
            foreach (var b in plan.bounces) { Cap(made[b], 14.5f); }
            foreach (var s in plan.springs) { var top = made[s.Key].transform.position; float H = s.Value.y - top.y; Cap(made[s.Key], Mathf.Sqrt(36 * (H + 1.9f))); springs.Add(new[] { top, s.Value }); }
            foreach (var i in plan.puffs) if (made[i])
                {
                    var p = made[i].AddComponent<Puffball>(); p.w = this; puffs.Add(p); var t = made[i].transform; var open = CaveModels.Put("fh_puff_open", t.position, t.rotation, t.localScale, deco, false); if (open) { open.SetActive(false); var s = made[i].AddComponent<PuffSkin>(); s.puff = p; s.open = open; s.shut = made[i].GetComponentsInChildren<Renderer>(); }
                }
            foreach (var i in plan.chimneys) spores.Add(made[i].transform.position);
            foreach (var t in cave.tunnels)
            {
                if (t.bar == Bar.Caps) SinkWay(t); else if (t.bar == Bar.Puff) foreach (var i in new[] { t.from, t.to }) Add(t.pts[Mathf.Clamp(i, 0, t.pts.Count - 1)], "hazard", null, () => "Shh. They are asleep. Walk, do not run", () => { }, 3).hidden = true;
            }
            foreach (var q in cave.pools) CaveRig.Water(new Bounds(new Vector3(q.x, q.y - 1, q.z), new Vector3(q.w * 2.3f, 3, q.w * 2.3f)), q.y);
            foreach (var r in cave.rooms) if (r.name == null && r != cave.station && !r.open) r.name = r.use == RoomUse.Grove ? Pick("Big cap grove|Umbrella hall|The tall ones|Spotted forest|Under the hats") : r.use == RoomUse.Garden ? Pick("Moss garden|Soft floor|Green room|Toadstool patch|Salad bar") : r.use == RoomUse.Pool ? Pick("Glow pond|Wet socks|Soup bowl|The puddle") : r.use == RoomUse.Nest ? Pick("Puffball nest|Do not run|The nursery|Quiet please") : r.use == RoomUse.Roots ? Pick("Root knot|Hairy ceiling|Tangled corner|Old roots") : r.use == RoomUse.Shaft ? Pick("The sinkhole|Down the drain|Mind the hole") : Pick("Burrow end|Worm room|Snug corner|Damp den");
        }

        void Cap(GameObject g, float v)
        {
            if (!g) return; float top = CaveModels.Get("fh_bounce_cap").bounds.max.y; bouncers.Add(g.transform.position + Vector3.up * (top - .8f)); jumps.Add(v); var s = g.AddComponent<Springy>(); s.w = this;
        }

        /// Caps over a hole. They carry you for a moment, then they sink.
        void SinkWay(Tunnel t)
        {
            Vector3 a = t.p0, b = t.p1, d = Flat(b - a), sd = Vector3.Cross(Vector3.up, d), g; int n = Mathf.Max(3, Mathf.RoundToInt(Flat2(a, b) / 4.7f)); var m = CaveModels.Get("fh_mush_giant_a"); const float R = 1.62f; float s = R * 2 / Mathf.Max(m.bounds.size.x, m.bounds.size.z);
            for (int i = 1; i <= n; i++)
            {
                var p = Vector3.Lerp(a, b, i / (n + 1f)) + sd * (i % 2 == 0 ? .5f : -.5f) + Vector3.down * .15f; if (!cave.March(p, Vector3.down, 40, out g)) g = p + Vector3.down * 17; var root = new GameObject("Sinking cap"); root.transform.SetParent(transform, false); root.transform.position = p;
                var q = Quaternion.Euler(0, Rf(0, 360), 0); CaveModels.Put("fh_mush_giant_a", q * new Vector3(-m.bounds.center.x * s, -m.bounds.max.y * s, -m.bounds.center.z * s), q, Vector3.one * s, root.transform); Stem(root.transform, -m.bounds.size.y * s + .3f, -(p.y - g.y) - 9);
                var c = root.AddComponent<SinkCap>(); c.w = this; c.R = R; caps.Add(c); if (i % 2 == 1) Shine(p + Vector3.up * 1.4f, "glow", .7f, null);
            }
            var mid = (a + b) * .5f; Shine(mid + Vector3.down * 9, "deep", .8f, null).haze = 7; wells.Add(new Vector4(mid.x, Mathf.Min(a.y, b.y), mid.z, Flat2(a, b) * .5f + 2)); brinks.Add(a); brinks.Add(b); Add(a, "swing", null, () => "The caps sink. Keep jumping!", () => { }, 2).hidden = true;
        }

        /// A long stem below a model, down into the dark
        void Stem(Transform parent, float top, float low)
        {
            const int N = 8; var v = new List<Vector3>(); var no = new List<Vector3>(); var u = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i < N; i++)
            {
                Vector3 a = Dir(i * 6.283f / N), b = Dir((i + 1) * 6.283f / N), n = (a + b).normalized; int k = v.Count; v.Add(a * .3f + Vector3.up * top); v.Add(b * .3f + Vector3.up * top); v.Add(b * .55f + Vector3.up * low); v.Add(a * .55f + Vector3.up * low);
                for (int j = 0; j < 4; j++) { no.Add(n); u.Add(CaveModels.Uv(i % 3 == 0 ? "st1" : i % 3 == 1 ? "st2" : "st3", j < 2 ? .9f : .4f)); } t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            var o = new GameObject("Stem"); o.transform.SetParent(parent, false); var m = Props.Build("stem", v, no, u, t.ToArray()); merged.Add(m); o.AddComponent<MeshFilter>().sharedMesh = m; var r = o.AddComponent<MeshRenderer>(); r.sharedMaterial = CaveModels.mat; r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    /// The cap squashes and wobbles when it throws somebody
    public class Springy : MonoBehaviour
    {
        public World w; int seen; float t = 9; Vector3 size; void Start() { size = transform.localScale; }
        void Update()
        {
            if (w.bounces != seen) { seen = w.bounces; if ((w.game.player.transform.position - transform.position).sqrMagnitude < 9) t = 0; }
            if (t > 1.6f) return; t += Time.deltaTime; float k = t > 1.6f ? 0 : Mathf.Exp(-3.4f * t) * Mathf.Cos(t * 17); transform.localScale = new Vector3(size.x * (1 + .10f * k), size.y * (1 - .42f * k), size.z * (1 + .10f * k));
        }
    }

    /// A puffball that burst lies open until it has grown again
    public class PuffSkin : MonoBehaviour
    {
        public Puffball puff; public GameObject open; public Renderer[] shut; bool on;
        void LateUpdate() { bool now = puff.state == 2; if (now == on) return; on = now; open.SetActive(on); foreach (var r in shut) r.enabled = !on; }
    }
}
