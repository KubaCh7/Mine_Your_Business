using UnityEngine;

namespace CaveTest
{
    public partial class World
    {
        /// The sign and a lantern at its foot. The lamp is made here and not by Shine, which would draw from the luck of the cave.
        void PointToTrain()
        {
            foreach (var s in plan.signs)
            {
                OreSigns.Put(s, deco); var q = Quaternion.Euler(0, s.yaw, 0); Vector3 g, at = s.p + q * new Vector3(s.right ? -.5f : .5f, 0, -.3f); if (!cave.Ground(at + Vector3.up * 1.2f, out g) || Mathf.Abs(g.y - s.p.y) > .6f) g = at;
                Props.Put("lantern", g, q, Vector3.one, deco); var p = g + q * new Vector3(0, .6f, -.25f);
                var l = new GameObject("Swiatlo").AddComponent<Light>(); l.transform.SetParent(transform, false); l.transform.position = p; l.type = LightType.Point; l.color = new Color(1, .62f, .30f); l.intensity = 6; l.range = 9; l.shadows = LightShadows.None; l.enabled = false;
                look.lamps.Add(new Lamp { l = l, i = 6, p = p, f = Flick.Fire, phase = s.yaw, glow = 1 });
            }
        }
    }

    /// Painted planks on a post, like the other signs of the caves. Made in code, both sides can be read.
    public static class OreSigns
    {
        static readonly Mesh[] shape = new Mesh[2];
        static Mesh Shape(bool right) { int i = right ? 1 : 0; if (shape[i]) return shape[i]; Props.Load(); var s = Draw(Props.Uv, right); return shape[i] = Props.Build("Ore sign", s.v, s.n, s.uv, s.t.ToArray()); }

        public static GameObject Put(CavePlan.Sign s, Transform parent)
        {
            // layer 29 does not muffle voices. Only the post is solid, and it is thin.
            var g = new GameObject("Ore sign") { layer = 29 }; g.transform.SetParent(parent, false); g.transform.localPosition = s.p; g.transform.localRotation = Quaternion.Euler(0, s.yaw, 0);
            g.AddComponent<MeshFilter>().sharedMesh = Shape(s.right); g.AddComponent<MeshRenderer>().sharedMaterial = Props.mat;
            var b = g.AddComponent<BoxCollider>(); b.center = new Vector3(0, 1.05f, .03f); b.size = new Vector3(.14f, 2.1f, .14f); return g;
        }

        /// Geometry only, so it can be looked at outside Unity too
        public static Slab Draw(System.Func<string, float, Vector2> uv, bool right)
        {
            var s = new Slab(); Mt M(string colour, float shade = .9f) { var u = uv(colour, shade); return new Mt { glow = u.x, smooth = u.y }; } float k = right ? 1 : -1;
            s.Box(new Vector3(0, .95f, .03f), new Vector3(.12f, 2.3f, .12f), M("dwood"), .012f);
            // two planks, and a third one cut to a point that shows the way. The same on the other side of the post.
            foreach (int f in new[] { -1, 1 })
            {
                float z = f < 0 ? -.06f : .12f, face = z + f * .0275f; s.Box(new Vector3(-.03f, 1.90f, z), new Vector3(1.50f, .27f, .05f), M("yellow"), .01f); s.Box(new Vector3(.04f, 1.61f, z), new Vector3(1.62f, .27f, .05f), M("yellow", .8f), .01f); Arrow(s, k, z, M("yellow"));
                foreach (float y in new[] { 1.90f, 1.61f, 1.26f }) foreach (float v in new[] { -.115f, .115f }) s.Box(new Vector3(0, y + v, z + f * .03f), new Vector3(.022f, .022f, .012f), M("steel"));
                Write(s, "ALL ORE", -.03f, 1.90f, face, f, .026f, M("black")); Write(s, "GOES ON", .04f, 1.61f, face, f, .026f, M("black")); Write(s, "THE TRAIN", -k * .09f, 1.26f, face, f, .027f, M("black"));
            }
            return s;
        }
        static void Arrow(Slab s, float k, float mid, Mt m)
        {
            const float y = 1.26f, h = .17f, wide = .25f, neck = .68f, tip = 1.03f, back = -.86f; float z0 = mid - .025f, z1 = mid + .025f; Vector3 P(float x, float v, float z) => new Vector3(x * k, y + v, z);
            foreach (float z in new[] { z0, z1 }) { var o = z == z0 ? Vector3.back : Vector3.forward; s.Poly(o, m, P(back, -h, z), P(neck, -h, z), P(neck, h, z), P(back, h, z)); s.Poly(o, m, P(neck, -wide, z), P(tip, 0, z), P(neck, wide, z)); }
            void Edge(float x0, float v0, float x1, float v1, Vector3 o) { o.x *= k; s.Poly(o, m, P(x0, v0, z0), P(x1, v1, z0), P(x1, v1, z1), P(x0, v0, z1)); }
            Edge(back, -h, back, h, Vector3.left); Edge(back, h, neck, h, Vector3.up); Edge(back, -h, neck, -h, Vector3.down); Edge(neck, h, neck, wide, Vector3.left); Edge(neck, -h, neck, -wide, Vector3.left); Edge(neck, wide, tip, 0, new Vector3(.5f, 1, 0)); Edge(neck, -wide, tip, 0, new Vector3(.5f, -1, 0));
        }
        /// Letters of the small font as flat strips just above the wood. f: -1 the front, 1 the back
        static void Write(Slab s, string text, float x, float y, float z, int f, float dot, Mt m)
        {
            float w = (text.Length * 6 - 1) * dot, top = y + 3.5f * dot; z += f * .002f;
            for (int i = 0; i < text.Length; i++) for (int row = 0; row < 7; row++) for (int c = 0; c < 5; c++)
                    {
                        if (!Canvas.Lit(text[i], c, row)) continue; int e = c; while (e + 1 < 5 && Canvas.Lit(text[i], e + 1, row)) e++;
                        float a = x - f * (-w / 2 + (i * 6 + c) * dot), b = x - f * (-w / 2 + (i * 6 + e + 1) * dot), t = top - row * dot; s.Poly(new Vector3(0, 0, f), m, new Vector3(a, t - dot, z), new Vector3(b, t - dot, z), new Vector3(b, t, z), new Vector3(a, t, z)); c = e;
                    }
        }
    }
}
