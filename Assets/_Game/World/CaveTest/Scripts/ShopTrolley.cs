using UnityEngine;

namespace CaveTest
{
    /// The old shopping trolley of the lobby, made in code: a wreck from the supermarkets of the world above. Cart.cs puts it on in place of the mine cart of the shop.
    /// The pivot is on the floor, the handle is at local -Z where the hands of Cart.prefab are (Bar). The ore lies on the wire floor at Bottom, the rim is at Rim.
    public static class ShopTrolley
    {
        public const float Bottom = .47f, Rim = .97f, Front = .62f, Back = -.58f;
        /// It tips over this line when it is poured out
        public static readonly Vector3 Axle = new Vector3(0, .1f, .42f);
        static readonly Vector3 Bar = new Vector3(0, 1.24f, -.78f);
        static Mesh shape;

        public static Mesh Shape { get { if (shape) return shape; Props.Load(); var s = Draw(Props.Uv); return shape = Props.Build("Old shopping trolley", s.v, s.n, s.uv, s.t.ToArray()); } }

        // Half the width of the basket and where its front and back stand, from the floor (h = 0) to the rim (h = 1).
        static float Side(float h, float z) { float back = Mathf.Lerp(.25f, .34f, h), front = Mathf.Lerp(.20f, .27f, h); return Mathf.Lerp(back, front, Mathf.InverseLerp(Back, Front, z)); }
        static float Nose(float h) { return Mathf.Lerp(.47f, Front, h); }
        static float Tail(float h) { return Mathf.Lerp(-.48f, Back, h); }
        static float High(float h) { return Mathf.Lerp(Bottom, Rim, h); }

        /// Something heavy once drove into its right side and a front corner
        static Vector3 Bent(Vector3 p)
        {
            float a = Blow(p, new Vector3(.32f, .86f, .1f), .24f), b = Blow(p, new Vector3(-.27f, .95f, .6f), .2f);
            return p + new Vector3(-.10f * a + .05f * b, -.05f * a - .09f * b, -.07f * b);
        }
        static float Blow(Vector3 p, Vector3 at, float r) { return Mathf.Exp(-(p - at).sqrMagnitude / (r * r)); }

        /// Geometry only, so it can be looked at outside Unity too
        public static Slab Draw(System.Func<string, float, Vector2> uv)
        {
            var s = new Slab(); var luck = new System.Random(24);
            Mt M(string c, float shade = .9f) { var u = uv(c, shade); return new Mt { glow = u.x, smooth = u.y }; }
            // mostly rust, here and there the old chrome
            Mt Metal() { double k = luck.NextDouble(); return k < .62 ? M("rust", .95f) : k < .8 ? M("grime2") : k < .93 ? M("steel", .8f) : M("chrome", .9f); }
            void Box(float x, float y, float z, float w, float h, float d, Mt m, float cut = 0) { s.Box(new Vector3(x, y, z), new Vector3(w, h, d), m, cut); }
            // a wire follows the dents in short pieces
            void Wire(Vector3 a, Vector3 b, float r, Mt m, int parts = 3) { for (int i = 0; i < parts; i++) s.Pipe(Bent(Vector3.Lerp(a, b, i / (float)parts)), Bent(Vector3.Lerp(a, b, (i + 1) / (float)parts)), r, r, 5, m); }
            Vector3 P(float x, float h, float z) { return new Vector3(x, High(h), z); }

            // ---------- the basket ----------
            const float thin = .0065f, thick = .012f;
            foreach (float k in new[] { -1f, 1f })
            {
                for (int i = 0; i <= 12; i++)
                {
                    // two wires of the right side are gone, one sticks out
                    if (k > 0 && (i == 6 || i == 9)) continue; float t = i / 12f; float z0 = Mathf.Lerp(Tail(0), Nose(0), t), z1 = Mathf.Lerp(Tail(1), Nose(1), t);
                    if (k > 0 && i == 7) { s.Pipe(Bent(P(Side(0, z0), 0, z0)), new Vector3(.37f, .68f, z0 + .04f), thin, thin, 5, M("rust")); s.Pipe(new Vector3(.37f, .68f, z0 + .04f), new Vector3(.46f, .74f, z0 + .10f), thin, thin * .6f, 5, M("rust")); continue; }
                    Wire(P(k * Side(0, z0), 0, z0), P(k * Side(1, z1), 1, z1), thin, Metal());
                }
                for (int j = 0; j <= 4; j++) { float h = j / 4f; float r = j == 4 ? thick : j == 0 ? .009f : thin; Wire(P(k * Side(h, Tail(h)), h, Tail(h)), P(k * Side(h, Nose(h)), h, Nose(h)), r, j == 4 ? M("steel", .75f) : Metal(), 8); }
            }
            foreach (bool nose in new[] { true, false })
            {
                System.Func<float, float> Z = h => nose ? Nose(h) : Tail(h);
                for (int i = 0; i <= 8; i++) { if (!nose && i == 3) continue; float t = i / 4f - 1; Wire(P(t * Side(0, Z(0)), 0, Z(0)), P(t * Side(1, Z(1)), 1, Z(1)), thin, Metal()); }
                for (int j = 0; j <= 4; j++) { float h = j / 4f; Wire(P(-Side(h, Z(h)), h, Z(h)), P(Side(h, Z(h)), h, Z(h)), j == 4 ? thick : thin, j == 4 ? M("steel", .75f) : Metal(), 4); }
            }
            for (int i = 0; i <= 12; i++) { float z = Mathf.Lerp(Tail(0), Nose(0), i / 12f); Wire(P(-Side(0, z), 0, z), P(Side(0, z), 0, z), thin, Metal(), 1); }
            for (int i = -2; i <= 2; i++) Wire(P(i * .1f, 0, Tail(0)), P(i * .085f, 0, Nose(0)), .008f, Metal(), 1);
            // an old sheet on the wire floor, so that small ore does not seem to float
            Box(0, Bottom + .008f, -.02f, .40f, .010f, .84f, M("rust", .6f), .003f);

            // ---------- the frame and what it still rolls on ----------
            foreach (float k in new[] { -1f, 1f })
            {
                var a = new Vector3(k * .30f, .17f, -.46f); var b = new Vector3(k * .20f, .17f, .44f); var c = new Vector3(k * .30f, Bottom - .02f, -.50f); var d = new Vector3(k * .31f, 1.0f, -.60f); var e = new Vector3(k * .31f, Bar.y, Bar.z);
                var tube = M("grey", .85f); s.Pipe(a, b, .016f, .016f, 7, k > 0 ? M("rust") : tube); s.Pipe(a, c, .016f, .016f, 7, tube); s.Pipe(c, d, .016f, .016f, 7, M("rust")); s.Pipe(d, e, .016f, .016f, 7, tube); s.Pipe(b, new Vector3(k * .19f, Bottom, .40f), .014f, .014f, 7, M("rust"));
            }
            for (int i = 0; i < 6; i++) { float z = Mathf.Lerp(-.42f, .40f, i / 5f); float w = Mathf.Lerp(.30f, .20f, i / 5f); s.Pipe(new Vector3(-w, .17f, z), new Vector3(w, .17f, z), .008f, .008f, 5, Metal()); }
            Wheel(s, M, new Vector3(-.30f, 0, -.44f), 6, "rubber"); Wheel(s, M, new Vector3(.30f, 0, -.44f), -9, "rubber"); Wheel(s, M, new Vector3(-.20f, 0, .42f), 24, "rubber");
            // the fourth one was lost long ago: a slice of a pit prop does the job
            Wheel(s, M, new Vector3(.20f, 0, .42f), -14, "plank3");

            // ---------- what the supermarket left ----------
            // the handle: red plastic, its end broken off, mended with tape
            s.Pipe(new Vector3(-.345f, Bar.y, Bar.z), new Vector3(.345f, Bar.y, Bar.z), .016f, .016f, 8, M("steel", .8f)); s.Pipe(new Vector3(-.33f, Bar.y, Bar.z), new Vector3(.13f, Bar.y, Bar.z), .026f, .026f, 8, M("red")); s.Pipe(new Vector3(.13f, Bar.y, Bar.z), new Vector3(.155f, Bar.y + .004f, Bar.z), .026f, .017f, 5, M("dred"));
            s.Pipe(new Vector3(.19f, Bar.y, Bar.z), new Vector3(.28f, Bar.y, Bar.z), .023f, .023f, 7, M("rope")); s.Pipe(new Vector3(-.09f, Bar.y, Bar.z), new Vector3(-.05f, Bar.y, Bar.z), .029f, .029f, 8, M("cream"));
            // the lock for a coin nobody has any more, with its chain
            Box(-.24f, Bar.y + .045f, Bar.z + .01f, .07f, .075f, .05f, M("yellow"), .01f); Box(-.24f, Bar.y + .05f, Bar.z - .017f, .035f, .007f, .004f, M("black")); Box(-.24f, Bar.y + .086f, Bar.z + .01f, .03f, .012f, .03f, M("dark"), .004f);
            for (int i = 0; i < 7; i++) { float y = Bar.y - .02f - i * .027f; float x = -.285f - .006f * (i % 2); if (i % 2 == 0) Box(x, y, Bar.z + .02f, .018f, .032f, .006f, M("steel", .8f), .002f); else Box(x, y, Bar.z + .02f, .006f, .032f, .018f, M("steel", .7f), .002f); }
            // the child seat: half of its plastic flap is still there
            s.Poly(Vector3.forward, M("red", .8f), new Vector3(-.25f, .98f, -.545f), new Vector3(.04f, .98f, -.545f), new Vector3(-.02f, .86f, -.535f), new Vector3(-.06f, .76f, -.53f), new Vector3(-.25f, .74f, -.53f));
            s.Poly(Vector3.back, M("red", .7f), new Vector3(-.25f, .98f, -.56f), new Vector3(.04f, .98f, -.56f), new Vector3(-.02f, .86f, -.55f), new Vector3(-.06f, .76f, -.545f), new Vector3(-.25f, .74f, -.545f));
            // the sign on both sides of the shop that never closes, hanging by one corner
            Sign(s, M, new Vector3(-.345f, .775f, .0f), Vector3.left, Vector3.back, 5); Sign(s, M, new Vector3(.02f, .76f, .605f), Vector3.forward, Vector3.left, -11);

            // ---------- and what has grown on it since ----------
            foreach (var g in new[] { new Vector3(-.22f, .182f, .3f), new Vector3(-.1f, .186f, .24f), new Vector3(-.27f, .19f, -.2f), new Vector3(.12f, .182f, -.3f) }) { float r = .035f + .03f * (float)luck.NextDouble(); s.Gem(g, r, r * .55f, .02f, 6, M(luck.Next(2) == 0 ? "green" : "dgreen"), (float)luck.NextDouble() * 6); }
            for (int i = 0; i < 5; i++) { float z = -.42f + .07f * i; float y = .17f - .05f - .05f * (float)luck.NextDouble(); s.Pipe(new Vector3(-.29f + .008f * i, .165f, z), new Vector3(-.285f + .008f * i, y, z + .01f), .007f, .002f, 4, M(i % 2 == 0 ? "green" : "lgreen")); }
            foreach (var q in new[] { new Vector4(.245f, .19f, .2f, .05f), new Vector4(.27f, .19f, .14f, .035f), new Vector4(.25f, .19f, .1f, .04f) }) { s.Pipe(new Vector3(q.x, .18f, q.z), new Vector3(q.x + .008f, .18f + q.w, q.z), .006f, .005f, 5, M("stalk")); s.Gem(new Vector3(q.x + .008f, .18f + q.w, q.z), q.w * .45f, q.w * .4f, .004f, 6, M("glowg")); }
            return s;
        }

        static void Wheel(Slab s, System.Func<string, float, Mt> M, Vector3 p, float turn, string tyre)
        {
            const float r = .066f; s.At(p, turn); bool wood = tyre != "rubber";
            s.Pipe(new Vector3(-.017f, r, -.02f), new Vector3(.017f, r, -.02f), r, r, 12, M(tyre, .9f)); foreach (float k in new[] { -1f, 1f }) { var c = new Vector3(k * .0172f, r, -.02f); for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6, b = (i + 1) * Mathf.PI / 6; System.Func<float, float, Vector3> Q = (x, y) => c + new Vector3(0, Mathf.Sin(x) * y, Mathf.Cos(x) * y); s.Poly(Vector3.right * k, M(wood ? "lwood" : "rubber", .8f), c, Q(a, r), Q(b, r)); } s.Box(c + Vector3.right * k * .004f, new Vector3(.008f, .04f, .04f), M(wood ? "steel" : "lgrey", .8f), .003f); s.Box(new Vector3(k * .028f, r + .035f, -.012f), new Vector3(.006f, .1f, .035f), M("rust", .9f)); }
            s.Box(new Vector3(0, .150f, 0), new Vector3(.064f, .014f, .05f), M("rust", .9f), .003f); s.At();
        }

        // three by five dots for each letter, read from the top
        static readonly string[] Words = { "OPEN", "24/7" };
        static string Dots(char c)
        {
            switch (c) { case 'O': return "111101101101111"; case 'P': return "111101111100100"; case 'E': return "111100111100111"; case 'N': return "110101101101101"; case '2': return "111001111100111"; case '4': return "101101111001001"; case '7': return "111001001010010"; case '/': return "001001010100100"; } return "000000000000000";
        }
        /// A tin plate, out = the side it is read from, right = where its text goes on, lean = degrees it hangs askew
        static void Sign(Slab s, System.Func<string, float, Mt> M, Vector3 p, Vector3 outward, Vector3 right, float lean)
        {
            float a = lean * Mathf.Deg2Rad; Vector3 x = right * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a), y = Vector3.up * Mathf.Cos(a) - right * Mathf.Sin(a); const float w = .15f, h = .105f, d = .018f;
            void Plate(float cx, float cy, float hw, float hh, float z, Mt m) { var c = p + x * cx + y * cy + outward * z; s.Poly(outward, m, c - x * hw - y * hh, c + x * hw - y * hh, c + x * hw + y * hh, c - x * hw + y * hh); }
            Plate(0, 0, w, h, .012f, M("cream", .75f)); Plate(0, 0, w - .008f, h - .008f, .014f, M("dred", .95f)); { var c = p; s.Poly(-outward, M("rust", .6f), c - x * w - y * h, c + x * w - y * h, c + x * w + y * h, c - x * w + y * h); }
            for (int row = 0; row < 2; row++) for (int i = 0; i < 4; i++) { string g = Dots(Words[row][i]); for (int k = 0; k < 15; k++) if (g[k] == '1') Plate((i - 1.5f) * d * 3.9f + (k % 3 - 1) * d, (row == 0 ? .046f : -.046f) + (2 - k / 3) * d * .9f, d * .46f, d * .42f, .016f, M(row == 0 ? "cream" : "yellow", .95f)); }
            // rust has eaten in from a corner
            Plate(w - .016f, -h + .011f, .016f, .011f, .0175f, M("rust", .9f)); Plate(-w + .007f, h - .025f, .007f, .025f, .0175f, M("rust", .8f));
        }
    }
}
