using UnityEngine;

namespace CaveTest
{
    /// The ore backpack, made in code: the same model hangs on the hooks in the train, on a miner's back and stands on the floor.
    /// The origin is the middle of its foot. z = away from the back of the miner, y = up. It is open at the top and dark inside: nobody sees the bottom.
    public static class BackpackModel
    {
        public const float Wide = .40f, Tall = .50f, Deep = .27f;
        /// Height of the darkness inside: what goes below it is out of sight
        public const float Dark = Tall - .055f;
        static Mesh shape;

        public static Mesh Shape { get { if (shape) return shape; Props.Load(); var s = Draw(Props.Uv); return shape = Props.Build("Ore backpack", s.v, s.n, s.uv, s.t.ToArray()); } }

        /// Geometry only, so it can be looked at outside Unity too
        public static Slab Draw(System.Func<string, float, Vector2> uv)
        {
            var s = new Slab(); Mt M(string c, float shade = .9f) { var u = uv(c, shade); return new Mt { glow = u.x, smooth = u.y }; }
            void Box(float x, float y, float z, float w, float h, float d, Mt m, float cut = 0) { s.Box(new Vector3(x, y, z), new Vector3(w, h, d), m, cut); }
            float front = Deep / 2, side = Wide / 2, wall = .028f;
            // a leather foot, four walls of canvas and a thick rolled rim around the hole
            Box(0, .055f, 0, Wide + .016f, .11f, Deep + .016f, M("dwood"), .03f);
            foreach (float k in new[] { -1f, 1f }) { Box(0, .28f, k * (front - wall / 2), Wide, .42f, wall, M("plank2", k > 0 ? .95f : .8f), .012f); Box(k * (side - wall / 2), .28f, 0, wall, .42f, Deep - .02f, M("plank2", .86f), .012f); }
            foreach (float k in new[] { -1f, 1f }) { Box(0, Tall - .02f, k * (front - .014f), Wide + .03f, .042f, .042f, M("dwood"), .014f); Box(k * (side - .014f), Tall - .02f, 0, .042f, .042f, Deep + .012f, M("dwood"), .014f); }
            // the darkness: two dull black sheets, the lower one hides what falls through the upper one
            Box(0, Dark, 0, Wide - wall * 2 + .006f, .004f, Deep - wall * 2 + .006f, M("coffee", .22f)); foreach (float k in new[] { -1f, 1f }) { Box(0, Tall - .045f, k * (front - wall - .002f), Wide - wall * 2, .05f, .004f, M("coffee", .35f)); Box(k * (side - wall - .002f), Tall - .045f, 0, .004f, .05f, Deep - wall * 2, M("coffee", .35f)); }
            // pockets: a big one in front, one on each side, with flaps and brass buttons
            Box(0, .175f, front + .028f, .27f, .17f, .062f, M("plank2"), .02f); Box(0, .250f, front + .032f, .285f, .055f, .068f, M("dwood"), .016f); foreach (float x in new[] { -.075f, .075f }) Box(x, .232f, front + .070f, .024f, .024f, .010f, M("gold"), .005f);
            foreach (float k in new[] { -1f, 1f }) { Box(k * (side + .022f), .16f, 0, .05f, .15f, .17f, M("plank2", .82f), .016f); Box(k * (side + .024f), .232f, 0, .056f, .022f, .18f, M("dwood"), .008f); }
            // two belts over the front with buckles, a lashed rope and stitches along the rim
            foreach (float x in new[] { -.12f, .12f }) { Box(x, .355f, front + .004f, .036f, .22f, .012f, M("dwood", .75f), .004f); Box(x, .37f, front + .013f, .052f, .044f, .010f, M("steel"), .004f); Box(x, .37f, front + .018f, .030f, .024f, .006f, M("dwood", .6f)); }
            for (int i = 0; i < 11; i++) Box((i - 5) * .034f, Tall - .052f, front + .001f, .018f, .005f, .005f, M("rope")); s.Pipe(new Vector3(-side - .012f, .305f, front + .012f), new Vector3(side + .012f, .305f, front + .012f), .011f, .011f, 6, M("rope"));
            // shoulder straps at the back, thick and a little away from it, and a loop to hang it up
            foreach (float x in new[] { -.105f, .105f }) { Box(x, .29f, -front - .026f, .052f, .34f, .018f, M("dwood"), .006f); Box(x, .455f, -front - .010f, .052f, .022f, .045f, M("dwood"), .006f); Box(x, .125f, -front - .010f, .052f, .022f, .045f, M("dwood"), .006f); }
            Box(0, .33f, -front - .004f, .15f, .17f, .02f, M("plank3", .8f), .01f); foreach (float x in new[] { -.03f, .03f }) Box(x, Tall + .015f, -front + .006f, .012f, .06f, .010f, M("rope"), .003f); Box(0, Tall + .045f, -front + .006f, .072f, .012f, .010f, M("rope"), .003f);
            return s;
        }
    }
}
