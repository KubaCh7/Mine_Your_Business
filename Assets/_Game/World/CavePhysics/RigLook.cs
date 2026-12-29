using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    // How the parts look: rails that follow a curve are made here, the rest are the models of the caves.
    static class RigLook
    {
        public const float RailTop = .16f; const float Gauge = .9f;

        public static void Rails(TrackPath t, Transform root)
        {
            const float Part = 12; for (float from = 0; from < t.Length; from += Part)
            {
                var b = new Boards(); float to = Mathf.Min(t.Length, from + Part); for (float s = from + .3f; s < to; s += .62f) { var d = t.Along(s); b.Box(t.At(s) + Vector3.up * .03f, Quaternion.LookRotation(d), new Vector3(Gauge * .5f + .22f, .045f, .09f), "dwood"); }
                for (int e = -1; e <= 1; e += 2) { var last = Side(t, from, e); for (float s = from; s < to - .01f;) { s = Mathf.Min(to, s + .75f); var p = Side(t, s, e); b.Box((last + p) * .5f, Quaternion.LookRotation(p - last), new Vector3(.028f, .042f, (p - last).magnitude * .5f + .008f), "steel"); last = p; } } b.Flush("Rails", root, 0);
            }
            if (t.Closed) return; for (int e = 0; e < 2; e++) { var b = new Boards(); float s = e == 0 ? 0 : t.Length; var d = t.Along(s) * (e == 0 ? 1 : -1); var x = Vector3.Cross(Vector3.up, d); var p = t.At(s); for (int k = -1; k <= 1; k += 2) { b.Beam(p + x * k * .42f, p + x * k * .42f + Vector3.up * .95f, .16f, "dwood"); b.Beam(p + x * k * .42f + Vector3.up * .8f, p + x * k * .42f - d * .7f, .12f, "dwood"); } b.Box(p + Vector3.up * .68f + d * .06f, Quaternion.LookRotation(d), new Vector3(.62f, .13f, .1f), "wood"); b.Hazard(p + Vector3.up * .68f + d * .19f - x * .55f, p + Vector3.up * .68f + d * .19f + x * .55f, .09f); var o = b.Flush("Buffer", root, 0); var c = new GameObject("Stop").AddComponent<BoxCollider>(); c.transform.SetParent(o.transform, false); c.transform.SetPositionAndRotation(p + Vector3.up * .5f, Quaternion.LookRotation(d)); c.size = new Vector3(1.2f, 1, .3f); }
        }
        static Vector3 Side(TrackPath t, float s, int e) { return t.At(s) + Vector3.Cross(Vector3.up, t.Along(s)).normalized * (Gauge * .5f * e) + Vector3.up * (RailTop - .045f); }

        public static Transform Knot(Transform root) { var g = CaveModels.Put("cv_rope_knot", Vector3.zero, Quaternion.identity, Vector3.one, root, false); g.layer = 0; return g.transform; }
        // The iron ring a rope hangs from
        public static void Ring(Transform root, Vector3 at) { CaveModels.Put("cv_rope_ring", at + Vector3.up * .3f, Quaternion.identity, Vector3.one, root, false).layer = 0; }
        public static void Posts(Transform root, IReadOnlyList<Vector3> p, float h)
        {
            var b = new Boards(); foreach (var q in p) { b.Log(q - Vector3.up * .25f, q + Vector3.up * h, .13f, "dwood"); b.Lash(q + Vector3.up * .98f, Vector3.up, .075f, 3); b.Lash(q + Vector3.up * .52f, Vector3.up, .075f, 3); } var o = b.Flush("Posts", root, 0); foreach (var q in p) { var c = new GameObject("Post").AddComponent<CapsuleCollider>(); c.transform.SetParent(o.transform, false); c.transform.position = q + Vector3.up * h * .5f; c.height = h; c.radius = .08f; }
        }
    }
}
