using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// What stands and hangs inside the three cars of the train: geometry only, no engine calls, so it can be looked at outside Unity too.
    /// Metres from the middle of each car, as in Train.cs: x = the way the train drives, y above the rail, z = the left side.
    /// The middle of every car stays empty (1.5 m to each side of the centre line) and so do the doorways: carts, big crystals and Train.Pull need the room.
    public class TrainInsidePlan
    {
        public const float Deck = 1.07f, Wall = 2.13f, Aisle = 1.5f;
        /// A model from the lobby or the caves (Props.mesh)
        public struct Piece { public string mesh; public Vector3 p, turn; public float size; }
        public struct Solid { public Vector3 p, s; }
        /// Something that swings: p = the point it hangs from
        public struct Hung { public Vector3 p; public bool lantern; }
        /// How big the lantern is and how far its foot hangs below the hook. Its lowest point stays above the head of a miner (1.8 m)
        public const float LanternSize = .85f, LanternDrop = .54f;
        /// The middle of a display and the way it faces: 1 = to the front of the train, -1 = to the back
        public struct Sign { public Vector3 p; public int face; }
        public struct Bulb { public Vector3 p; public Color c; public float power, range; public bool fire; }
        public class Car
        {
            public readonly Slab own = new Slab(); public readonly List<Piece> pieces = new List<Piece>(); public readonly List<Solid> solid = new List<Solid>();
            public readonly List<Hung> hung = new List<Hung>(); public readonly List<Sign> signs = new List<Sign>(); public readonly List<Bulb> bulbs = new List<Bulb>(); public readonly List<Vector3> packs = new List<Vector3>();
        }
        public readonly Car[] cars = { new Car(), new Car(), new Car() }; public readonly Slab strap = new Slab();
        public const float SignWide = 1.36f, SignHigh = .34f;

        readonly Func<string, float, Vector2> uv; readonly Func<char, int, int, bool> font; Car car; Slab own;

        /// uv = Props.Uv (place of a colour in the palette), font = Canvas.Lit (the pixel font of the screens)
        public TrainInsidePlan(Func<string, float, Vector2> uv, Func<char, int, int, bool> font)
        {
            this.uv = uv; this.font = font;
            On(0); Crew(); On(1); Tools(); On(2); Ore(); Strap();
        }
        void On(int i) { car = cars[i]; own = car.own; }

        // ---------- helpers ----------
        static Vector3 V(float x, float y, float z) { return new Vector3(x, y, z); }
        /// The prop material keeps the colour in uv.x and the shade of corners in uv.y, which is where Slab writes glow and smooth
        Mt M(string colour, float shade = .9f) { var u = uv(colour, shade); return new Mt { glow = u.x, smooth = u.y }; }
        /// Box given by its middle; y counts from the floor of the car
        void Box(float x, float y, float z, float sx, float sy, float sz, Mt m, float cut = 0) { own.Box(V(x, Deck + y, z), V(sx, sy, sz), m, cut); }
        void Pipe(Vector3 a, Vector3 b, float r, Mt m, int sides = 6) { a.y += Deck; b.y += Deck; own.Pipe(a, b, r, r, sides, m); }
        void Block(float x, float y, float z, float sx, float sy, float sz) { car.solid.Add(new Solid { p = V(x, Deck + y, z), s = V(sx, sy, sz) }); }
        void Put(string mesh, float x, float y, float z, float yaw, float size = 1, float pitch = 0, float roll = 0) { car.pieces.Add(new Piece { mesh = mesh, p = V(x, Deck + y, z), turn = V(pitch, yaw, roll), size = size }); }
        /// Pixel letters painted on a side wall (k = 1 left, -1 right) and read from the middle of the car
        void Paint(string s, float x, float y, int k, float dot, Mt m, float z = 2.139f)
        {
            float w = (s.Length * 6 - 1) * dot, X = k > 0 ? 1 : -1;
            for (int i = 0; i < s.Length; i++) for (int row = 0; row < 7; row++) for (int c = 0; c < 5; c++)
                    {
                        if (!font(s[i], c, row)) continue; int e = c; while (e + 1 < 5 && font(s[i], e + 1, row)) e++;
                        float a = x + X * (-w / 2 + (i * 6 + c) * dot), b = x + X * (-w / 2 + (i * 6 + e + 1) * dot), t = Deck + y - row * dot, l = t - dot;
                        own.Poly(V(0, 0, -k), m, V(a, l, k * z), V(b, l, k * z), V(b, t, k * z), V(a, t, k * z)); c = e;
                    }
        }
        /// Metal plate with a text, screwed to the wall
        void Plate(string s, float x, float y, int k, float dot, string back, string ink)
        {
            float w = (s.Length * 6 + 3) * dot, h = 11 * dot; Box(x, y, k * 2.137f, w, h, .02f, M(back), .004f); Paint(s, x, y + 3.5f * dot, k, dot, M(ink), 2.1255f);
            foreach (float d in new[] { -1f, 1f }) Box(x + d * (w / 2 - .02f), y + h / 2 - .02f, k * 2.125f, .015f, .015f, .008f, M("steel"));
        }

        // ---------- parts that repeat ----------
        /// Bench along a side wall from a to b: iron feet, wooden slats, worn cushions, a low back under the window
        void Bench(float a, float b, int k, string cloth, string seam)
        {
            float m = (a + b) / 2, L = b - a, front = 1.60f, mid = (front + Wall) / 2, deep = Wall - front; int n = Mathf.Max(1, Mathf.RoundToInt(L / .62f)); float w = L / n;
            Box(m, .37f, k * mid, L, .05f, deep, M("wood"), .01f); Box(m, .33f, k * (front + .03f), L, .09f, .04f, M("iron"), .008f);
            for (int i = 0; i < n; i++)
            {
                float x = a + w * (i + .5f); Box(x, .435f, k * (mid - .005f), w - .02f, .10f, deep - .03f, M(cloth, i % 2 == 0 ? .92f : .84f), .03f);
                Box(x, .57f, k * 2.085f, w - .03f, .15f, .07f, M(cloth, i % 2 == 0 ? .84f : .76f), .025f); if (i > 0) Box(a + w * i, .432f, k * (mid - .005f), .02f, .08f, deep - .06f, M(seam, .6f));
            }
            for (float x = a + .18f; x < b; x += Mathf.Max(.6f, L - .36f)) { Box(x, .17f, k * 1.70f, .05f, .34f, .05f, M("iron")); Box(x, .17f, k * 2.05f, .05f, .34f, .05f, M("iron")); Box(x, .02f, k * 1.87f, .09f, .03f, .46f, M("iron"), .008f); }
            Block(m, .27f, k * mid, L, .54f, deep);
        }
        /// Screen at the end of a bench, next to a door: a low panel and a yellow pole from floor to ceiling
        void Side(float x, int k)
        {
            Box(x, .52f, k * 1.87f, .035f, .90f, .50f, M("teal", .8f), .01f); Box(x, .985f, k * 1.87f, .05f, .04f, .54f, M("yellow", .85f), .012f);
            Pipe(V(x, 0, k * 1.60f), V(x, 2.80f, k * 1.60f), .021f, M("yellow")); Box(x, .02f, k * 1.60f, .11f, .04f, .11f, M("iron"), .012f); Block(x, .5f, k * 1.86f, .06f, 1, .54f);
        }
        /// Luggage rack above the windows. Whoever jumps on the bench would stand with the head in it, so it is solid up to the ceiling (nothing can land up there and get lost either)
        void Rack(float a, float b, int k)
        {
            float m = (a + b) / 2, L = b - a; Block(m, 2.36f, k * 1.92f, L, .92f, .44f); for (int i = 0; i < 4; i++) Pipe(V(a, 1.955f, k * (1.74f + i * .115f)), V(b, 1.955f, k * (1.74f + i * .115f)), .013f, M("steel"), 5);
            Pipe(V(a, 2.07f, k * 1.72f), V(b, 2.07f, k * 1.72f), .018f, M("yellow"), 6);
            for (int i = 0, n = Mathf.Max(1, Mathf.RoundToInt(L / 1.1f)); i <= n; i++) { float x = a + .03f + (L - .06f) * i / n; Box(x, 1.93f, k * 1.93f, .03f, .03f, .42f, M("iron")); Box(x, 2.01f, k * 1.72f, .025f, .13f, .025f, M("iron")); Box(x, 1.99f, k * 2.12f, .06f, .17f, .025f, M("iron"), .006f); }
        }
        /// Rail under the ceiling along the aisle, with straps to hold on to
        void Rail(float a, float b, int k, float step)
        {
            const float Y = 2.31f, Z = .92f; Block((a + b) / 2, Y, k * Z, b - a, .05f, .05f); Pipe(V(a, Y, k * Z), V(b, Y, k * Z), .020f, M("yellow")); int n = Mathf.Max(1, Mathf.RoundToInt((b - a) / 1.8f));
            for (int i = 0; i <= n; i++) { float x = a + .04f + (b - a - .08f) * i / n; Pipe(V(x, Y, k * Z), V(x, 2.84f, k * Z), .013f, M("iron"), 5); Box(x, 2.82f, k * Z, .09f, .03f, .09f, M("iron"), .008f); }
            for (float x = a + step / 2; x < b; x += step) car.hung.Add(new Hung { p = V(x, Deck + Y - .02f, k * Z) });
        }
        /// Rubber runner down the middle, and grates in the doorways
        void Floor(float a, float b, float[] doors, float wide)
        {
            Box((a + b) / 2, .006f, 0, b - a, .012f, 1.5f, M("rubber", .95f)); for (float z = -.6f; z < .65f; z += .2f) Box((a + b) / 2, .014f, z, b - a, .008f, .05f, M("dark", .9f)); foreach (float z in new[] { -.77f, .77f }) Box((a + b) / 2, .008f, z, b - a, .016f, .045f, M("yellow", .75f));
            foreach (float d in doors) for (int k = -1; k <= 1; k += 2)
                {
                    // hazard stripes along the edge, a scraper for muddy boots before them
                    int n = Mathf.RoundToInt(wide / .2f); for (int i = 0; i < n; i++) { float x = d - wide / 2 + (i + .5f) * wide / n, s = wide / n / 2; var u = V(0, 1, 0); float y = Deck + .013f; own.Poly(u, M(i % 2 == 0 ? "yellow" : "black", .8f), V(x - s, y, k * 1.86f), V(x + s, y, k * 1.86f), V(x + s + .08f, y, k * 2.0f), V(x - s + .08f, y, k * 2.0f)); }
                    for (int i = 0; i < 6; i++) Box(d, .010f, k * (.95f + i * .15f), wide - .24f, .020f, .035f, M("steel", .7f)); Box(d, .004f, k * 1.32f, wide - .2f, .008f, .86f, M("black", .6f));
                }
        }
        /// Conduits under the slope of the ceiling with a junction box now and then
        void Cables(float a, float b, int k, params float[] boxes)
        {
            Pipe(V(a, 2.36f, k * 2.045f), V(b, 2.36f, k * 2.045f), .022f, M("copper", .8f)); Pipe(V(a, 2.30f, k * 2.075f), V(b, 2.30f, k * 2.075f), .016f, M("black"), 5);
            for (float x = a + .3f; x < b; x += 1.05f) Box(x, 2.33f, k * 2.075f, .05f, .16f, .07f, M("iron"), .008f); foreach (float x in boxes) { Box(x, 2.32f, k * 2.05f, .24f, .20f, .13f, M("grey"), .02f); Box(x + .07f, 2.35f, k * 1.98f, .03f, .03f, .02f, M("n_mint")); }
        }
        /// Hook with a helmet on it
        void Helmet(float x, float y, float z, float yaw) { Put("L_N9.P_helmet", x, y, z, yaw, 1, -62); }
        /// Emergency brake: red handle in a yellow frame. Only for show
        void Brake(float x, float y, int k) { Box(x, y, k * 2.12f, .20f, .30f, .05f, M("yellow"), .015f); Box(x, y, k * 2.09f, .14f, .24f, .03f, M("dred", .7f), .01f); Box(x, y + .02f, k * 2.06f, .10f, .035f, .04f, M("red"), .01f); Box(x, y - .04f, k * 2.065f, .03f, .12f, .03f, M("red"), .008f); }
        void Extinguisher(float x, float y, int k)
        {
            own.At(V(x, Deck + y, k * 2.03f)); own.Tube(Vector3.zero, .075f, .075f, 0, .36f, 8, M("red")); own.Tube(Vector3.zero, .075f, .03f, .36f, .42f, 8, M("red", .8f)); own.Tube(Vector3.zero, .03f, .03f, .42f, .47f, 6, M("black")); own.Ring(Vector3.zero, 0, .075f, 8, M("dred", .6f), -1); own.At();
            Box(x + .03f, y + .48f, k * 2.03f, .14f, .025f, .03f, M("black")); Box(x, y + .20f, k * 2.03f, .17f, .035f, .17f, M("iron")); Box(x, y + .22f, k * 2.115f, .10f, .30f, .03f, M("iron")); Box(x, y + .22f, k * 1.952f, .07f, .08f, .008f, M("cream")); Block(x, y + .24f, k * 2.03f, .18f, .50f, .18f);
        }
        void Display(float x, int face)
        {
            const float Y = 2.55f; Block(x - face * .02f, Y, 0, .17f, SignHigh + .12f, SignWide + .14f); Box(x - face * .02f, Y, 0, .16f, SignHigh + .12f, SignWide + .14f, M("dark"), .02f); Box(x + face * .061f, Y, 0, .006f, SignHigh + .03f, SignWide + .03f, M("black", .5f));
            foreach (float z in new[] { -.5f, .5f }) Box(x - face * .02f, Y + .27f, z, .05f, .10f, .05f, M("iron")); car.signs.Add(new Sign { p = V(x + face * .066f, Deck + Y, 0), face = face });
        }

        // ---------- first car: the crew ----------
        void Crew()
        {
            Floor(-8.35f, 1.42f, new[] { -6f, -1.6f }, 1.7f); foreach (int k in new[] { -1, 1 }) { Cables(-8.35f, 1.42f, k, k > 0 ? -4.9f : -2.7f); Rail(-7.9f, .9f, k, .8f); }
            // between the doors: a bench on each side, face to face
            foreach (int k in new[] { -1, 1 }) { Bench(-5.02f, -2.58f, k, k > 0 ? "red" : "teal", k > 0 ? "dred" : "dteal"); Side(-5.04f, k); Side(-2.56f, k); Rack(-4.95f, -2.65f, k); }
            Put("L_N9.P_g_bag", -4.55f, 1.97f, 1.92f, 8); Put("L_N9.P_g_box1", -3.95f, 1.97f, 1.92f, 84); Put("L_N9.P_g_tool", -3.35f, 1.97f, 1.92f, 5); Put("L_N9.P_g_box2", -2.90f, 1.97f, 1.92f, 70);
            Put("L_N9.P_g_box3", -4.60f, 1.97f, -1.92f, 95); Put("L_N9.P_bigbox0", -3.90f, 1.97f, -1.91f, 3, .74f); Put("L_N9.P_g_rope", -3.30f, 1.97f, -1.92f, 40);
            // at the back: a short bench and, across from it, the place for wet boots and helmets
            Bench(-8.30f, -7.02f, 1, "teal", "dteal"); Side(-7.0f, 1); Rack(-8.32f, -7.05f, 1); Put("L_N9.P_g_bag", -7.75f, 1.97f, 1.92f, -10, .95f); Boots();
            // at the front: two more seats on the left, the lever and the plan of the line on the right
            Side(-.62f, 1); Bench(-.60f, 1.36f, 1, "red", "dred"); Rack(-.6f, 1.36f, 1); Put("L_N9.P_g_box3", .1f, 1.97f, 1.92f, 88); Put("L_N9.P_g_jerry", .75f, 1.97f, 1.92f, 12); Line(1.16f, -1);
            foreach (int k in new[] { -1, 1 }) foreach (float d in new[] { -6f, -1.6f }) Plate(d * k < 0 ? "MIND THE DOORS" : "4 IN. 4 OUT. USUALLY.", d, 2.10f, k, .010f, d * k < 0 ? "yellow" : "cream", d * k < 0 ? "black" : "dred"); Put("L_N9.P_pic_miner", -8.38f, 1.50f, 1.52f, -90, .9f); Brake(-7.0f + .02f, 1.42f, -1); Extinguisher(-.45f, .30f, -1); Hooks();
            Display(1.36f, -1); Display(-8.33f, 1); Cab(); car.bulbs.Add(new Bulb { p = V(2.4f, Deck + 2.3f, 0), c = new Color(1, .72f, .45f), power = 2.2f, range = 4 });
        }
        /// The ore backpacks beside the front door, in front of the window: two rows of two, one hook for each miner
        public static readonly Vector3 PackSpot = V(HooksAt, Deck + 1.40f, -1.95f); const float HooksAt = .10f;
        void Hooks()
        {
            Plate("BACKPACKS. ONE EACH.", HooksAt, 2.13f, -1, .010f, "cream", "dred");
            for (int i = 0; i < 4; i++)
            {
                float x = HooksAt + (i % 2 == 0 ? -.28f : .28f), y = i < 2 ? 1.97f : 1.37f; if (i % 2 == 0) Box(HooksAt, y, -2.115f, 1.16f, .09f, .035f, M("plank3"), .01f);
                Box(x, y, -2.065f, .02f, .02f, .09f, M("iron")); Box(x, y + .015f, -2.022f, .02f, .045f, .014f, M("iron")); car.packs.Add(V(x, Deck + y - .035f - BackpackModel.Tall, -2.06f + BackpackModel.Deep / 2));
            }
        }
        void Boots()
        {
            Box(-7.68f, .30f, -1.93f, 1.20f, .035f, .38f, M("plank1"), .008f); foreach (float x in new[] { -8.24f, -7.12f }) Box(x, .15f, -1.93f, .04f, .30f, .36f, M("plank2"), .006f); Block(-7.68f, 1, -1.92f, 1.25f, 2, .42f); // up to the helmets, or a player jumps onto the shelf and stands in them
            Put("L_N9.P_boots", -8.0f, .32f, -1.95f, 176); Put("L_N9.P_boots", -7.35f, .32f, -1.94f, 190, .92f); Put("L_N9.P_boots", -7.68f, .0f, -1.92f, 170, .8f);
            // hooks with helmets and jackets
            Box(-7.68f, 1.72f, -2.115f, 1.25f, .11f, .035f, M("plank3"), .01f); for (int i = 0; i < 4; i++) { float x = -8.15f + i * .31f; Box(x, 1.70f, -2.07f, .025f, .025f, .08f, M("iron")); Box(x, 1.715f, -2.035f, .025f, .05f, .02f, M("iron")); }
            Helmet(-8.15f, 1.60f, -2.06f, 180); Put("L_N9.P_cloth0", -7.84f, 1.68f, -2.05f, 180); Put("L_N9.P_cloth2", -7.53f, 1.68f, -2.05f, 180); Helmet(-7.22f, 1.60f, -2.06f, 172);
        }
        /// Plan of the line: the lobby and the three caves as lamps on one track, the closed stops dark
        void Line(float x, int k)
        {
            Box(x, 1.45f, k * 2.12f, .46f, .74f, .04f, M("dwood"), .012f); Box(x, 1.45f, k * 2.097f, .40f, .68f, .012f, M("cream", .8f)); Box(x + .10f, 1.45f, k * 2.088f, .022f, .54f, .008f, M("dred"));
            string[] c = { "n_white", "n_orange", "n_mint", "n_cool", "grey", "grey" }; for (int i = 0; i < c.Length; i++) { float y = 1.72f - i * .108f; Box(x + .10f, y, k * 2.083f, .055f, .055f, .014f, M(c[i]), .01f); Box(x - .06f, y, k * 2.089f, i < 4 ? .17f - i % 2 * .04f : .10f, .022f, .004f, M(i < 4 ? "dark" : "lgrey")); }
        }
        /// The driver's desk (top at 1.04 above the floor): a mug, the radio and the duck
        void Cab()
        {
            Put("L_N9.P_duck", 3.40f, 1.045f, -.30f, 100, .8f); Put("L_N9.mug_y", 3.12f, 1.045f, 1.32f, 40, 1.1f); Put("L_N9.P_radio", 3.38f, 1.045f, -1.22f, 262, .62f); Box(3.05f, 1.10f, .78f, .035f, .12f, .035f, M("iron")); Box(3.05f, 1.17f, .78f, .06f, .05f, .06f, M("red"), .015f);
            for (int i = 0; i < 5; i++) Box(3.32f, 1.05f, (i - 2) * .06f + .60f, .03f, .025f, .03f, M(i == 1 ? "n_red" : i == 3 ? "n_mint" : "lgrey"), .006f);
            // timetable on the door wall and a flask on the floor
            Box(1.565f, 1.55f, -1.32f, .02f, .34f, .26f, M("board"), .006f); Box(1.58f, 1.54f, -1.32f, .008f, .26f, .19f, M("cream")); for (int i = 0; i < 5; i++) Box(1.586f, 1.63f - i * .045f, -1.32f, .004f, .012f, .14f, M("dark")); Put("L_N9.P_g_can2", 1.75f, 0, 1.9f, 30, 1.6f); Block(1.75f, .13f, 1.9f, .2f, .26f, .2f);
            // the box of the lever by the door and the lever itself, over the whole way it moves
            Block(1.26f, .77f, -1.33f, .42f, .46f, .32f);
            // nobody stands on the desk: the head would be in the slope of the windscreen
            Block(3.36f, 2.3f, 0, .7f, 1, 3.2f);
        }

        // ---------- second car: tools ----------
        void Tools()
        {
            Floor(-5.4f, 5.4f, new[] { 0f }, 3.2f); foreach (int k in new[] { -1, 1 }) { Cables(-5.4f, 5.4f, k, k > 0 ? 2.1f : -2.4f); Rail(-5.0f, -1.9f, k, .95f); Rail(1.9f, 5.0f, k, .95f); }
            // front left: a rack of shelves, strapped down. Front right: a bench
            Shelves(2.0f, 5.35f, 1); Side(1.72f, -1); Bench(1.74f, 4.2f, -1, "teal", "dteal"); Rack(1.8f, 5.3f, -1); Put("L_N9.P_g_box1", 2.3f, 1.97f, -1.92f, 80); Put("L_N9.P_g_bag", 3.0f, 1.97f, -1.92f, 172); Put("L_N9.P_g_box3", 4.6f, 1.97f, -1.92f, 91);
            Put("barrel", 4.72f, 0, -1.72f, 30, .82f); Block(4.72f, .37f, -1.76f, .78f, .74f, .72f);
            // back left: the stove with its wood, the warmest place on the line. Back right: crates under a net
            Stove(-3.0f); Crates(); Extinguisher(-1.95f, .30f, 1); Plate("NO SMOKING NEAR THE CRATES", -4.5f + .75f, 2.12f, -1, .010f, "yellow", "black"); Plate("STOVE IS HOT. YES, STILL.", -3.8f, 2.12f, 1, .010f, "cream", "dred");
            Display(-5.40f, 1); Display(5.40f, -1);
        }
        void Shelves(float a, float b, int k)
        {
            float m = (a + b) / 2, L = b - a, z = 1.86f; foreach (float x in new[] { a, m, b }) { Box(x, .92f, k * 1.62f, .05f, 1.84f, .05f, M("iron"), .008f); Box(x, .92f, k * 2.09f, .05f, 1.84f, .05f, M("iron"), .008f); }
            foreach (float y in new[] { .10f, .68f, 1.26f, 1.84f }) { Box(m, y, k * z, L + .06f, .035f, .53f, M("plank1", y > 1.8f ? .95f : .8f), .008f); if (y < 1.8f) Box(m, y + .13f, k * 1.60f, L, .025f, .02f, M("yellow", .8f)); }
            Put("toolbox", a + .75f, .12f, k * 1.80f, k > 0 ? 180 : 0, .62f); Put("jerry", a + 1.45f, .12f, k * z, 90, .9f); Put("L_N9.P_g_jerry", b - .35f, .12f, k * z, 15, 1.1f); Put("L_N9.P_bigbox0", b - 1.0f, .12f, k * z, 4, .85f);
            Put("L_N9.P_g_box1", a + .35f, .70f, k * z, 82); Put("L_N9.P_g_box1", a + .74f, .70f, k * z, 97); Put("L_N9.P_g_rope", a + 1.25f, .70f, k * z, 200); Put("L_N9.P_g_batt", b - .3f, .70f, k * z, 90); Put("L_N9.P_g_batt", b - .62f, .70f, k * z, 84); Put("L_N9.P_g_lamp", b - 1.05f, .70f, k * z, 0);
            for (int i = 0; i < 5; i++) Put("L_N9.P_g_can" + (i % 3 + 1), a + .22f + i * .19f, 1.28f, k * (z + (i % 2) * .08f), i * 50, 1.2f); Put("L_N9.P_books", b - .95f, 1.28f, k * z, 0, .9f); Put("L_N9.P_radio", m + .25f, 1.28f, k * z, k > 0 ? 0 : 180, .75f);
            Put("L_N9.P_g_bag", a + .5f, 1.86f, k * z, 6); Put("L_N9.P_g_cone", m + .15f, 1.86f, k * z, 0, .8f); Put("L_N9.P_g_box3", b - .5f, 1.86f, k * z, 90); Block(m, .93f, k * z, L + .06f, 1.86f, .55f);
        }
        /// Belt over a crate, from the wall down to the floor
        void Belt(float x, float high, float front, int k) { Box(x, high / 2, k * front, .055f, high, .012f, M("rope", .75f)); Box(x, high + .006f, k * (front + Wall) / 2, .055f, .012f, Wall - front, M("rope", .85f)); Box(x, high * .55f, k * (front - .008f), .075f, .06f, .02f, M("steel"), .006f); Box(x, .015f, k * (front - .02f), .09f, .03f, .08f, M("iron"), .008f); }
        void Stove(float x)
        {
            // the pipe goes out through the slope of the roof, so the whole stove is a bit smaller than the one in the lobby
            Box(x, .015f, 1.75f, 1.15f, .03f, .80f, M("steel", .8f), .006f); Put("stove", x + .1f, .03f, 1.68f, 0, .82f); Block(x + .1f, .5f, 1.72f, .95f, 1, .80f); Block(x + .79f, .15f, 1.60f, .44f, .28f, .36f); Block(x + .05f, 1.9f, 1.78f, .26f, 1.8f, .32f);
            Box(x - 1.35f, .22f, 1.86f, 1.2f, .035f, .5f, M("plank2")); foreach (float d in new[] { -1.93f, -.77f }) Box(x + d, .30f, 1.86f, .04f, .60f, .52f, M("plank1"), .008f); Box(x - 1.35f, .02f, 1.86f, 1.2f, .035f, .5f, M("plank2"));
            for (int r = 0; r < 4; r++) for (int i = 0; i < 6 - r; i++) { float px = x - 1.80f + i * .175f + r * .088f, py = .075f + r * .145f + (r > 0 ? .02f : 0); Pipe(V(px, py + .02f, 1.62f), V(px, py + .02f, 2.10f), .078f, M((i + r) % 2 == 0 ? "dwood" : "plank2"), 7); own.Poly(V(0, 0, -1), M("lwood"), Disc(px, py + .02f, 1.62f, .078f)); }
            Block(x - 1.35f, .32f, 1.86f, 1.2f, .64f, .54f); car.bulbs.Add(new Bulb { p = V(x + .1f, Deck + .55f, 1.15f), c = new Color(1, .48f, .16f), power = 3.2f, range = 5, fire = true });
        }
        static Vector3[] Disc(float x, float y, float z, float r) { var p = new Vector3[7]; for (int i = 0; i < 7; i++) p[i] = V(x + Mathf.Cos(i * Mathf.PI * 2 / 7) * r, Deck + y + Mathf.Sin(i * Mathf.PI * 2 / 7) * r, z); return p; }
        void Crates()
        {
            Put("crate", -4.60f, 0, -1.72f, 180, .95f); Put("crate", -3.18f, 0, -1.74f, 4, .9f); Put("L_N9.P_bigbox0", -3.35f, .62f, -1.76f, 12, .9f); Put("L_N9.P_g_box2", -2.85f, .62f, -1.72f, 60); Put("L_N9.P_g_rope", -4.6f, .66f, -1.72f, 120, 1.1f); Put("L_N9.P_helmet", -4.62f, .66f + .15f, -1.72f, 200);
            foreach (float x in new[] { -5.0f, -4.2f }) Belt(x, .65f, 1.31f, -1); Belt(-2.72f, .62f, 1.35f, -1); Put("L_N9.P_pic_miner", -2.1f, 1.45f, -2.12f, 180, .85f); Block(-4.60f, .33f, -1.73f, 1.32f, .66f, .78f); Block(-3.18f, .33f, -1.74f, 1.26f, .66f, .76f); Block(-3.18f, .82f, -1.76f, .85f, .34f, .56f); Block(-4.62f, .82f, -1.72f, .56f, .34f, .56f);
        }

        // ---------- last car: ore ----------
        void Ore()
        {
            Floor(-5.4f, 5.4f, new[] { 0f }, 3.2f); foreach (int k in new[] { -1, 1 }) Cables(-5.4f, 5.4f, k, k > 0 ? -2.2f : 2.4f);
            // the floor is for the load: painted bays, low boards along the walls, rings to tie things to
            foreach (int e in new[] { -1, 1 })
            {
                float m = e * 3.55f; foreach (int k in new[] { -1, 1 })
                {
                    foreach (float y in new[] { .14f, .36f, .58f }) Box(m, y, k * 2.08f, 3.7f, .19f, .06f, M(y > .5f ? "plank3" : y > .3f ? "plank1" : "plank2", .85f), .012f); for (int i = -1; i <= 1; i++) Box(m + i * 1.5f, .36f, k * 2.035f, .08f, .70f, .035f, M("iron"), .008f);
                    for (int i = -1; i <= 1; i += 2) { Box(m + i * .75f, .36f, k * 2.03f, .10f, .10f, .03f, M("steel"), .01f); Ring(m + i * .75f, .30f, k * 2.0f); }
                    Box(m, .008f, k * 1.96f, 3.7f, .016f, .05f, M("yellow", .7f)); Block(m, .35f, k * 2.08f, 3.7f, .70f, .10f);
                }
                Box(e * 5.36f, .008f, 0, .05f, .016f, 3.9f, M("yellow", .7f)); Box(e * 1.72f, .008f, 0, .05f, .016f, 3.9f, M("yellow", .7f));
            }
            Plate("ORE ONLY", 2.35f, .92f, 1, .020f, "yellow", "black"); Plate("ORE ONLY", -2.35f, .92f, -1, .020f, "yellow", "black"); Plate("DO NOT FEED THE CARGO", -2.4f, 2.12f, 1, .010f, "cream", "dred"); Plate("DAYS WITHOUT AN ACCIDENT:", 3.40f, 2.12f, -1, .010f, "cream", "dark"); Plate("0", 2.45f, 2.12f, -1, .016f, "cream", "red");
            // things for the load in the far corners
            Put("L_N9.P_barrel", -4.95f, 0, 1.55f, 70, .85f); Block(-4.95f, .38f, 1.55f, .70f, .76f, .76f); Put("L_N9.P_g_bag", -4.98f, .77f, 1.55f, 30, .9f); Block(-4.98f, .92f, 1.55f, .5f, .36f, .5f); Put("L_N9.P_pic_duck", 2.35f, 1.42f, -2.12f, 180, .9f); Put("sacks", -4.35f, 0, -1.72f, 180, .72f); Block(-4.35f, .28f, -1.72f, 1.7f, .56f, .44f); Put("ropecoil", 4.75f, .02f, 1.62f, 100, .8f); Block(4.70f, .13f, 1.42f, .66f, .26f, .92f);
            // chains with hooks and two storm lanterns that swing with the car
            foreach (int e in new[] { -1, 1 }) { Pipe(V(e * 2.2f, 2.50f, 0), V(e * 5.0f, 2.50f, 0), .035f, M("iron")); Block(e * 3.6f, 2.5f, 0, 2.8f, .07f, .07f); Block(e * 3.6f, 2.21f, 0, .24f, .54f, .24f); foreach (float x in new[] { 2.3f, 4.9f }) Box(e * x, 2.70f, 0, .06f, .40f, .10f, M("iron"), .01f); foreach (int k in new[] { -1, 1 }) Put("hook", e * (2.9f + k * .3f), 2.88f, k * 1.55f, 90 * k, .75f); foreach (int k in new[] { -1, 1 }) Block(e * (2.9f + k * .3f), 2.56f, k * 1.54f, .12f, .64f, .38f); car.hung.Add(new Hung { p = V(e * 3.6f, Deck + 2.48f, 0), lantern = true }); car.bulbs.Add(new Bulb { p = V(e * 3.6f, Deck + 2.12f, 0), c = new Color(1, .66f, .30f), power = 3, range = 6.5f, fire = true }); }
            Display(5.40f, -1);
        }
        void Ring(float x, float y, float z) { own.Hoop(V(x, Deck + y, z), .045f, .062f, .014f, 8, M("steel")); }

        /// Strap of a hand rail, hanging from its own zero point: a leather band and a wooden grip
        void Strap()
        {
            var s = strap; s.Box(V(0, -.005f, 0), V(.045f, .06f, .06f), M("iron"), .008f); s.Box(V(0, -.14f, 0), V(.030f, .24f, .010f), M("brown")); s.Hoop(V(0, -.335f, 0), .062f, .092f, .026f, 8, M("cream"));
        }
    }
}
