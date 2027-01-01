using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// Things that tell the story of the debt: the billboard and the bar of the boss in the lobby, posters in the train, the graveyard of the crews before.
    /// Made in code. All pictures are parts of one image (posters.bytes), so every place is two meshes. Nothing here can be used or moved.
    public class StoryProps
    {
        static Texture2D print; static Material paper;
        static Material Paper { get { if (!paper) { if (!print) print = Props.Print("posters"); paper = Props.New("Poster", print); } return paper; } }

        // Where each picture is: left, top, right, bottom in points of 2048 x 1536
        static readonly Rect Bill = Cut(0, 0, 1024, 640), Debt = Cut(1040, 0, 1520, 640), Hire = Cut(1536, 0, 2016, 640), Tab = Cut(0, 970, 1024, 1226), Boss = Cut(1040, 880, 1552, 1520);
        static Rect Cut(float x0, float y0, float x1, float y1) { return Rect.MinMaxRect(x0 / 2048, 1 - y1 / 1536, x1 / 2048, 1 - y0 / 1536); }
        static Rect Number(int i) { float x = i % 6 * 168, y = 1250 + i / 6 * 88; return Cut(x, y, x + 160, y + 80); }

        readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(), pv = new List<Vector3>(), pn = new List<Vector3>(); readonly List<Vector2> uv = new List<Vector2>(), pu = new List<Vector2>(); readonly List<Color> pc = new List<Color>(); readonly List<int> t = new List<int>(), pt = new List<int>();
        static Mt M(string colour, float shade = .9f) { var u = Props.Uv(colour, shade); return new Mt { glow = u.x, smooth = u.y }; }

        void Add(Slab s, Vector3 p, Quaternion q) { int k = v.Count; for (int i = 0; i < s.v.Count; i++) { v.Add(p + q * s.v[i]); n.Add(q * s.n[i]); uv.Add(s.uv[i]); } foreach (int i in s.t) t.Add(k + i); }
        void Box(Vector3 p, Quaternion q, Vector3 at, Vector3 size, Mt m, float cut = 0) { var s = new Slab(); s.Box(at, size, m, cut); Add(s, p, q); }
        /// A flat picture that looks along the local -Z
        void Print(Rect r, Vector3 p, Quaternion q, float w, float h, float glow)
        {
            int k = pv.Count; for (int i = 0; i < 4; i++) { float x = i < 2 ? -1 : 1, y = i == 0 || i == 3 ? -1 : 1; pv.Add(p + q * new Vector3(x * w / 2, y * h / 2, 0)); pn.Add(q * Vector3.back); pu.Add(new Vector2(x < 0 ? r.xMin : r.xMax, y < 0 ? r.yMin : r.yMax)); pc.Add(new Color(glow, 0, 0, 1)); }
            foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) pt.Add(k + i);
        }
        /// A picture on a board with a frame; p = the middle of its front
        void Board(Rect r, Vector3 p, float yaw, float w, float h, float glow, string frame, float deep) { var q = Quaternion.Euler(0, yaw, 0); Box(p, q, new Vector3(0, 0, deep / 2), new Vector3(w + .10f, h + .10f, deep), M(frame), .01f); Print(r, p + q * new Vector3(0, 0, -.012f), q, w, h, glow); }

        /// shadow: only for what stands on the ground. Layers 28 and 29 do not muffle voices
        GameObject Hang(string name, Transform parent, bool shadow, int layer)
        {
            var g = new GameObject(name) { layer = layer }; g.transform.SetParent(parent, false); var owned = g.AddComponent<Owned>();
            owned.a = g.AddComponent<MeshFilter>().sharedMesh = Props.Build(name, v, n, uv, t.ToArray()); var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = Props.mat; if (!shadow) r.shadowCastingMode = ShadowCastingMode.Off;
            if (pv.Count == 0) return g;
            var o = new GameObject("Pictures") { layer = layer }; o.transform.SetParent(g.transform, false); var m = Props.Build(name + " pictures", pv, pn, pu, pt.ToArray()); m.SetColors(pc); owned.b = o.AddComponent<MeshFilter>().sharedMesh = m; r = o.AddComponent<MeshRenderer>(); r.sharedMaterial = Paper; r.shadowCastingMode = ShadowCastingMode.Off; return g;
        }
        /// Meshes made in code stay in memory when their place is gone, and a new cave is built every day
        class Owned : MonoBehaviour { public Mesh a, b; void OnDestroy() { Destroy(a); Destroy(b); } }

        // ---------- lobby ----------
        public static void Lobby(Lobby l)
        {
            // the billboard on the square, printed on both sides: one for the way to the train, one for the way back
            var s = new StoryProps(); var at = new Vector3(-19.15f, 0, 8.60f); float yaw = 287.6f; var q = Quaternion.Euler(0, yaw, 0);
            foreach (float k in new[] { -.95f, .95f }) { s.Box(at, q, new Vector3(k, 1.4f, .08f), new Vector3(.13f, 2.9f, .13f), M("brown")); s.Box(at, q, new Vector3(k, .12f, .08f), new Vector3(.5f, .24f, .5f), M("conc2"), .03f); }
            foreach (float k in new[] { -1.1f, 1.1f }) { s.Box(at, q, new Vector3(k, 4.03f, -.35f), new Vector3(.05f, .05f, .75f), M("iron")); s.Box(at, q * Quaternion.Euler(-20, 0, 0), Quaternion.Euler(20, 0, 0) * new Vector3(k, 3.99f, -.72f), new Vector3(.42f, .12f, .2f), M("n_flood"), .02f); }
            s.Board(Bill, at + Vector3.up * 3, yaw, 2.7f, 1.69f, .10f, "yellow", .16f); s.Print(Bill, at + Vector3.up * 3 + q * new Vector3(0, 0, .172f), q * Quaternion.Euler(0, 180, 0), 2.7f, 1.69f, .16f); var g = s.Hang("Billboard", l.transform, true, 29);
            foreach (float k in new[] { -.95f, .95f }) { var c = new GameObject("Kolizja") { layer = 29 }; c.transform.SetParent(g.transform, false); c.transform.localPosition = at + q * new Vector3(k, 1.4f, .08f); c.transform.localRotation = q; c.AddComponent<BoxCollider>().size = new Vector3(.3f, 2.8f, .3f); }
            Shine(l, at + Vector3.up * 4.1f + q * new Vector3(0, 0, -1.1f), new Color(1, .84f, .62f), 3.5f, 8);

            // the back wall of the bar, above the bottles and beside the neon of the bar
            s = new StoryProps(); var d = new Vector3(8.5f, 0, -7.5f).normalized; var side = new Vector3(-d.z, 0, d.x); var wall = new Vector3(14.5f, 0, -15.5f) + d * 10.7f; yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            s.Board(Tab, wall + side * 2.5f + Vector3.up * 2.62f - d * .04f, yaw, 1.8f, .45f, 1.1f, "black", .10f);
            s.Board(Boss, wall + side * 4.05f + Vector3.up * 2.58f, yaw, .80f, 1.0f, 0, "gold", .05f); s.Board(Debt, wall - side * 3.15f + Vector3.up * 2.58f, yaw, .75f, 1.0f, 0, "gold", .05f); s.Hang("Bar pictures", l.transform, false, 29);
            Shine(l, wall + side * 2.5f - d * .6f + Vector3.up * 2.6f, new Color(1, .54f, .39f), 2, 5);
        }
        static void Shine(Lobby l, Vector3 p, Color c, float power, float range)
        {
            var w = new GameObject("Swiatlo").AddComponent<Light>(); w.transform.SetParent(l.transform, false); w.transform.position = p; w.type = LightType.Point; w.color = c; w.intensity = power; w.range = range; w.shadows = LightShadows.None; w.enabled = false;
            l.look.lamps.Add(new Lamp { l = w, i = power, p = p, glow = .5f });
        }

        // ---------- train ----------
        /// Between the benches and the luggage racks of the first car
        public static void Train(Transform car)
        {
            var s = new StoryProps(); s.Board(Debt, new Vector3(-4.02f, 2.36f, -2.138f), 180, .68f, .90f, 0, "yellow", .03f); s.Board(Hire, new Vector3(-2.95f, 2.36f, -2.138f), 180, .68f, .90f, 0, "yellow", .03f); s.Board(Hire, new Vector3(-3.5f, 2.36f, 2.138f), 0, .68f, .90f, 0, "yellow", .03f); s.Hang("Posters", car, false, 29);
        }

        // ---------- caves ----------
        /// A heap of earth, a cross with a number and the helmet of whoever lies there (CavePlan.Graves found the place)
        public static void Graveyard(CavePlan plan, Transform parent)
        {
            if (plan.graves.Count == 0) return; var s = new StoryProps();
            foreach (var g in plan.graves)
            {
                int i = g.number - 4801; var q = Quaternion.Euler(0, g.yaw, 0); var heap = new Slab(); heap.Tube(Vector3.zero, .55f, .20f, 0, .24f, 7, M("soil", 1)); heap.Ring(new Vector3(0, .24f, 0), 0, .20f, 7, M("soil", 1)); s.Add(heap, g.p + q * new Vector3(0, -.06f, -.40f), Quaternion.Euler(0, g.yaw * 3, 0));
                var c = g.p; var r = q * Quaternion.Euler(0, 0, g.lean); s.Box(c, r, new Vector3(0, .38f, 0), new Vector3(.11f, 1.08f, .09f), M("plank2"), .01f); s.Box(c, r, new Vector3(0, .62f, -.01f), new Vector3(.62f, .15f, .07f), M("plank1"), .01f);
                s.Print(Number(i), c + r * new Vector3(0, .62f, -.055f), r, .28f, .14f, 0); var hat = new Slab(); var m = M(i % 3 == 0 ? "orange" : "yellow");
                foreach (var k in new[] { new Vector4(.245f, .235f, -.03f, .025f), new Vector4(.20f, .185f, .02f, .07f), new Vector4(.185f, .12f, .09f, .06f), new Vector4(.12f, .03f, .15f, .03f) }) hat.Tube(Vector3.zero, k.x, k.y, k.z, k.z + k.w, 10, m);
                hat.Ring(new Vector3(0, -.005f, 0), 0, .235f, 10, m); hat.Ring(new Vector3(0, .18f, 0), 0, .03f, 10, m); hat.Box(new Vector3(0, .10f, 0), new Vector3(.05f, .17f, .37f), m); hat.Box(new Vector3(0, .09f, -.20f), new Vector3(.11f, .10f, .05f), M("dark")); hat.Box(new Vector3(0, .09f, -.23f), new Vector3(.08f, .07f, .02f), M("lgrey")); s.Add(hat, c + r * new Vector3(0, .90f, 0), r);
            }
            var b = plan.candle; var no = Quaternion.identity; s.Box(b, no, new Vector3(0, .10f, 0), new Vector3(.16f, .2f, .16f), M("dark"), .01f); s.Box(b, no, new Vector3(0, .28f, 0), new Vector3(.11f, .18f, .11f), M("flame2")); s.Box(b, no, new Vector3(0, .40f, 0), new Vector3(.17f, .05f, .17f), M("dark"), .01f); s.Hang("Graveyard", parent, true, 29);
        }
    }
}
