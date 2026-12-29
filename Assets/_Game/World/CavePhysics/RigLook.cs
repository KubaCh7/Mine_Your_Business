using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    // Stand-in looks, made of the same parts as the rest of the cave, until the finished models are in.
    static class RigLook
    {
        public const float RailTop = .16f, BarHigh = 1.02f, BarOut = .98f; const float Gauge = .9f;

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

        public static void Tub(Transform root)
        {
            var b = new Boards(); float w = OreCart.Wide * .5f, l = OreCart.Long * .5f, lo = OreCart.Deck, hi = OreCart.Rim, m = (lo + hi) * .5f, h = (hi - lo) * .5f; var q = Quaternion.identity;
            b.Box(new Vector3(0, lo - .05f, 0), q, new Vector3(w - .06f, .05f, l - .05f), "iron"); for (int e = -1; e <= 1; e += 2)
            {
                b.Box(new Vector3(e * (w - .035f), m, 0), q, new Vector3(.03f, h, l), "rust"); b.Box(new Vector3(0, m, e * (l - .035f)), q, new Vector3(w, h, .03f), "rust"); b.Pipe(new Vector3(e * w, hi, -l), new Vector3(e * w, hi, l), .055f, "steel"); b.Pipe(new Vector3(-w, hi, e * l), new Vector3(w, hi, e * l), .055f, "steel");
                for (int k = -1; k <= 1; k++) b.Box(new Vector3(e * (w + .012f), m, k * l * .72f), q, new Vector3(.018f, h, .04f), "iron"); b.Box(new Vector3(e * .3f, lo - .14f, 0), q, new Vector3(.05f, .06f, l + .06f), "dwood");
                for (int k = -1; k <= 1; k += 2) b.Pipe(new Vector3(k * .3f, hi - .1f, e * l), new Vector3(k * .3f, BarHigh, e * BarOut), .035f, "iron"); b.Pipe(new Vector3(-.4f, BarHigh, e * BarOut), new Vector3(.4f, BarHigh, e * BarOut), .045f, "yellow"); b.Box(new Vector3(0, lo - .12f, e * (l + .06f)), q, new Vector3(.17f, .07f, .06f), "dark");
            }
            b.Flush("Cart body", root, 0);
        }
        public static void Wheels(Transform axle, float r)
        {
            var b = new Boards(); b.Pipe(new Vector3(-.5f, 0, 0), new Vector3(.5f, 0, 0), .06f, "iron"); for (int e = -1; e <= 1; e += 2) { b.Tube(new[] { new Vector3(e * .41f, 0, 0), new Vector3(e * .49f, 0, 0) }, r, r, "steel", 16); b.Tube(new[] { new Vector3(e * .385f, 0, 0), new Vector3(e * .41f, 0, 0) }, r + .035f, r + .035f, "iron", 16); for (int k = 0; k < 5; k++) { float a = k * 1.2566f; b.Bolt(new Vector3(e * .49f, Mathf.Sin(a) * r * .6f, Mathf.Cos(a) * r * .6f), Vector3.right * e, .022f); } } b.Flush("Wheels", axle, 0);
        }
        public static Transform Knot(Transform root, float r) { var b = new Boards(); b.Lash(Vector3.up * .02f, Vector3.up, r * .55f, 4); b.Lash(Vector3.zero, Vector3.right, r * .5f, 3); b.Rope(Vector3.down * .02f, Vector3.down * .2f, .026f, "rope"); return b.Flush("Knot", root, 0).transform; }
        // An iron eye in the rock with the rope tied through it
        public static void Ring(Transform root, Vector3 at) { var b = new Boards(); b.Pipe(at + Vector3.up * .35f, at + Vector3.up * .09f, .05f, "iron"); var p = new Vector3[13]; for (int i = 0; i < 13; i++) { float a = i * .5236f; p[i] = at + new Vector3(Mathf.Cos(a) * .085f, Mathf.Sin(a) * .085f + .03f, 0); } b.Tube(p, .018f, .018f, "iron", 7); b.Lash(at + Vector3.down * .09f, Vector3.up, .04f, 4); b.Flush("Rope ring", root, 0); }
        public static void Posts(Transform root, IReadOnlyList<Vector3> p, float h)
        {
            var b = new Boards(); foreach (var q in p) { b.Log(q - Vector3.up * .25f, q + Vector3.up * h, .13f, "dwood"); b.Lash(q + Vector3.up * .98f, Vector3.up, .075f, 3); b.Lash(q + Vector3.up * .52f, Vector3.up, .075f, 3); } var o = b.Flush("Posts", root, 0); foreach (var q in p) { var c = new GameObject("Post").AddComponent<CapsuleCollider>(); c.transform.SetParent(o.transform, false); c.transform.position = q + Vector3.up * h * .5f; c.height = h; c.radius = .08f; }
        }
    }
}
