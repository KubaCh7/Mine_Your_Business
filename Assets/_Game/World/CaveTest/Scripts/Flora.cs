using UnityEngine;

namespace CaveTest
{
    /// Modele jaskin robione w kodzie z czesci Boards: rosliny, drabina, rusztowanie, stemple. Zastepuja stare, kanciaste.
    public partial class World
    {
        static bool built; static System.Random mr;
        static float M(float a, float b) { return a + (float)mr.NextDouble() * (b - a); }
        static Vector3 Mx(float a) { return new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); }
        static void Set(string n, Boards b) { Props.mesh[n] = b.Mesh(n); }
        public static void Models()
        {
            if (built && Props.mesh.ContainsKey("cavemodels")) return; built = true; mr = new System.Random(77); Props.mesh["cavemodels"] = Props.mesh["crate"];
            string[] G = { "leaf3", "leaf1", "leaf1", "leaf2" }; System.Func<string> g = () => G[mr.Next(4)];
            // ---------- krzaczki ----------
            for (int k = 0; k < 2; k++)
            {
                var b = new Boards(); int nl = k == 0 ? 15 : 10; float R = k == 0 ? .8f : .55f; for (int i = 0; i < nl; i++) { float a = i * 2.4f + M(-.2f, .2f), q = i / (float)nl; var d = (Mx(a) + Vector3.up * Mathf.Lerp(1.5f, .28f, q)).normalized; var s = d * (R * M(.16f, .26f)); b.Tube(new[] { Vector3.down * .05f, s * .6f + Vector3.up * .02f, s }, .014f, .009f, "leaf3", 5); b.Leaf(s, d, Vector3.up, R * M(.62f, .86f) * Mathf.Lerp(.75f, 1, q), R * M(.30f, .42f), q < .3f ? "leaf2" : g(), .4f); }
                Set("leaf" + k, b);
            }
            { // paproc
                var b = new Boards(); for (int i = 0; i < 9; i++)
                {
                    float a = i * .698f + M(-.2f, .2f), L = M(.85f, 1.2f), up = M(.55f, 1); var d = Mx(a); var s = Vector3.Cross(Vector3.up, d); var p = new Vector3[7]; for (int j = 0; j < 7; j++) { float x = j / 6f; p[j] = d * (x * L) + Vector3.up * (up * x * 1.25f - 1.35f * up * x * x - .04f); } b.Tube(p, .017f, .004f, "leaf3", 5);
                    string m = i % 3 == 0 ? "leaf2" : "leaf1"; for (int j = 1; j <= 10; j++) { float x = .16f + j * .078f; int f = Mathf.Min(5, (int)(x * 6)); var c = Vector3.Lerp(p[f], p[f + 1], x * 6 - f); var tg = (p[f + 1] - p[f]).normalized; float l = .30f * Mathf.Sin(Mathf.Lerp(.7f, 3, x)); for (int e = -1; e <= 1; e += 2) b.Blade(c, (s * e + tg * .55f).normalized, l, l * .42f, .3f, m, 2); }
                }
                Set("leaf2", b);
            }
            { // trawa
                var b = new Boards(); for (int c = 0; c < 6; c++) { var o = Mx(c * 1.9f) * M(.05f, .55f) + Vector3.down * .04f; for (int i = 0; i < 9; i++) { var d = (Mx(M(0, 6.283f)) * M(.15f, .7f) + Vector3.up).normalized; b.Blade(o + Mx(i) * .05f, d, M(.28f, .62f), M(.022f, .04f), M(.2f, .7f), i % 4 == 0 ? "leaf1" : i % 5 == 0 ? "dry2" : "leaf3", 3); } }
                Set("grass", b);
            }
            // ---------- pnacza ----------
            float[] VL = { 2.4f, 1.15f, 4 }; int[] VS = { 4, 3, 5 }; for (int k = 0; k < 3; k++)
            {
                var b = new Boards(); for (int i = 0; i < VS[k]; i++)
                {
                    float L = VL[k] * M(.5f, 1), a0 = M(0, 6.283f); if (i == 0) L = VL[k]; var o = Mx(i * 2.2f) * M(.05f, .36f); int nn = Mathf.CeilToInt(L / .22f) + 1; var p = new Vector3[nn]; for (int j = 0; j < nn; j++) { float x = j * L / (nn - 1); p[j] = o * (1 + x * .12f) + Vector3.down * x + new Vector3(Mathf.Sin(x * 2.3f + a0), 0, Mathf.Cos(x * 1.9f + a0)) * (.07f * Mathf.Min(1, x * 2)); }
                    b.Tube(p, .021f, .007f, i % 2 == 0 ? "leaf3" : "twig", 5); int n = Mathf.RoundToInt(L * (k == 2 ? 4.6f : 6)); for (int j = 0; j < n; j++) { float x = (j + M(.3f, 1)) / n * (nn - 1.01f); int f = (int)x; var c = Vector3.Lerp(p[f], p[f + 1], x - f); float s = Mathf.Lerp(.25f, .15f, j / (float)n) * M(.8f, 1.2f); b.Leaf(c, Mx(j * 2.5f + a0) + Vector3.down * M(.1f, .9f), Vector3.up, s, s * .66f, g(), .3f); }
                }
                Set("vine" + k, b);
            }
            // bluszcz na scianie: sciana to z = 0, liscie w strone -z
            for (int k = 0; k < 2; k++)
            {
                var b = new Boards(); for (int i = 0; i < 5 - k; i++)
                {
                    float an = Mathf.Lerp(.15f, 2.99f, (i + .5f) / (5 - k)) + M(-.2f, .2f), L = M(.9f, 1.5f); var p = new Vector3[8]; for (int j = 0; j < 8; j++) { float x = j / 7f; p[j] = new Vector3(Mathf.Cos(an) * x * L, Mathf.Sin(an) * x * L + .12f * Mathf.Sin(x * 7 + i) - .3f, -.02f - .02f * Mathf.Sin(x * 9)); } b.Tube(p, .02f, .006f, "twig", 5);
                    for (int j = 0; j < 9; j++) { float x = M(.4f, 6.9f); int f = (int)x; var c = Vector3.Lerp(p[f], p[f + 1], x - f); float s = M(.17f, .28f); b.Leaf(c + Vector3.back * .02f, new Vector3(M(-1, 1), M(-1.1f, .5f), -.35f), Vector3.back, s, s * .85f, g(), .25f); }
                }
                Set("ivy" + k, b);
            }
            // ---------- hak, slupek, drabina ----------
            { var b = new Boards(); b.Tube(new[] { Vector3.up * .02f, Vector3.down * .34f }, .035f, .035f, "steel", 8); b.Arc(Vector3.zero, Vector3.right, Vector3.up, .07f, 0, 6.283f, .035f, "iron"); b.Tube(new[] { Vector3.down * .16f, Vector3.down * .26f }, .06f, .06f, "rust", 8); var p = new Vector3[10]; for (int i = 0; i < 10; i++) { float a = 1.57f - i * .5f; p[i] = new Vector3(Mathf.Cos(a) * .2f, -.55f + Mathf.Sin(a) * .2f, 0); } p[0] = Vector3.down * .33f; b.Tube(p, .042f, .014f, "steel", 8); Set("hook", b); }
            { var b = new Boards(); b.Log(Vector3.down * .6f, Vector3.up * 1.05f, .25f, "plank2"); b.Lash(Vector3.up * .82f, Vector3.up, .135f, 4); b.Lash(Vector3.up * .1f, Vector3.up, .14f, 3); Set("post", b); }
            { var b = new Boards(); for (int e = -1; e <= 1; e += 2) { b.Log(new Vector3(.27f * e, 0, 0), new Vector3(.25f * e, 4.1f, -.86f), .085f, "plank3"); } for (int i = 0; i < 11; i++) { float x = .07f + i * .087f; var c = new Vector3(0, 4.1f * x, -.86f * x); b.Log(c + Vector3.left * .31f, c + Vector3.right * .31f, .055f, "plank1"); if (i % 2 == 0) for (int e = -1; e <= 1; e += 2) b.Lash(c + Vector3.right * .265f * e, Vector3.up, .055f, 2); } Set("ladder", b); }
            { // kawalek pomostu
                var b = new Boards(); for (int i = 0; i < 8; i++) b.Plank(new Vector3(-.7f + M(0, .06f), .15f, -.92f + i * .265f), new Vector3(.7f - M(0, .1f), .15f + M(-.01f, .01f), -.92f + i * .265f + M(-.03f, .03f)), .23f, .055f, Vector3.up, i % 3 == 0 ? "plank1" : i % 3 == 1 ? "plank3" : "plank2"); for (int e = -1; e <= 1; e += 2) { b.Log(new Vector3(.5f * e, .06f, -1.04f), new Vector3(.5f * e, .06f, 1.04f), .115f, "plank2"); for (int i = 0; i < 8; i++) b.Bolt(new Vector3(.5f * e, .178f, -.92f + i * .265f), Vector3.up, .016f, "iron"); }
                Set("walk", b);
            }
            Frames("support", false); Frames("support_b", true); Rig();
        }
        /// Drewniana obudowa chodnika: bale, zastrzaly, okucia, deski nad glowa
        static void Frames(string name, bool broken)
        {
            var b = new Boards(); const float W = 1.88f, H = 3.1f; for (int e = -1; e <= 1; e += 2) { bool cut = broken && e > 0; b.Log(new Vector3(W * e * 1.03f, -.1f, 0), new Vector3(W * e, cut ? 1.5f : H - .12f, 0), .32f, e < 0 ? "plank1" : "plank2"); b.Box(new Vector3(W * e * 1.03f, .03f, 0), Quaternion.identity, new Vector3(.24f, .06f, .24f), "dwood"); if (cut) continue; b.Log(new Vector3((W - .02f) * e, H - 1.05f, 0), new Vector3((W - .85f) * e, H - .1f, 0), .17f, "plank3"); for (int f = -1; f <= 1; f += 2) b.Plate(new Vector3((W - .03f) * e, H - .2f, .17f * f), Quaternion.Euler(0, f > 0 ? 0 : 180, 0), .24f, .46f, "rust"); b.Lash(new Vector3(W * e, 1.35f, 0), Vector3.up, .175f, 3); }
            if (!broken) { b.Log(new Vector3(-2.15f, H, 0), new Vector3(2.15f, H + .03f, 0), .34f, "plank2"); for (int i = -2; i <= 2; i++) b.Plank(new Vector3(i * .74f, H + .21f, -.44f), new Vector3(i * .74f + M(-.05f, .05f), H + .22f, .44f), .34f, .06f, Vector3.up, i % 2 == 0 ? "plank1" : "plank3"); for (int e = -1; e <= 1; e += 2) b.Box(new Vector3(1.5f * e, H + .18f, .1f), Quaternion.Euler(0, 0, 9 * e), new Vector3(.2f, .035f, .09f), "lwood"); }
            else { b.Log(new Vector3(-2, H, 0), new Vector3(.25f, H - .1f, 0), .34f, "plank2"); b.Log(new Vector3(.3f, H - .15f, .02f), new Vector3(1.72f, .16f, .32f), .32f, "plank2"); for (int i = 0; i < 5; i++) b.Beam(new Vector3(.2f, H - .1f + M(-.1f, .1f), M(-.1f, .1f)), new Vector3(.5f, H - .22f + M(-.12f, .12f), M(-.12f, .12f)), .05f, "lwood"); b.Plank(new Vector3(-1.1f, H + .2f, -.42f), new Vector3(-1, H + .2f, .46f), .34f, .06f, Vector3.up, "plank3"); for (int i = 0; i < 4; i++) b.Plank(new Vector3(.5f + i * .3f, .05f + i * .02f, -.35f + M(-.1f, .1f)), new Vector3(.8f + i * .22f, .06f + i * .03f, .5f), .2f, .05f, Vector3.up, i % 2 == 0 ? "plank1" : "dwood"); }
            Set(name, b);
        }
        /// Wolno stojace rusztowanie rurowe
        static void Rig()
        {
            var old = Props.mesh["scaffold"].bounds; var b = new Boards(); float X = old.extents.x * .92f, Z = old.extents.z * .84f, H = old.max.y - .1f, F = (H - 1) * .5f; var c = new Vector3(old.center.x, 0, old.center.z); System.Func<int, int, float, Vector3> P = (i, e, y) => c + new Vector3(X * i, y, Z * e);
            for (int i = -1; i <= 1; i += 2) for (int e = -1; e <= 1; e += 2) { b.Pipe(P(i, e, 0), P(i, e, H), .07f, i * e > 0 ? "rust" : "steel"); b.Box(P(i, e, .02f), Quaternion.identity, new Vector3(.12f, .025f, .12f), "iron"); for (int k = 1; k <= 2; k++) { b.Clamp(P(i, e, F * k - .07f), Vector3.up, .07f, Vector3.right * i); b.Clamp(P(i, e, F * k + 1 - .02f), Vector3.up, .07f, Vector3.right * i); } b.Clamp(P(i, e, F * .5f), Vector3.up, .07f, Vector3.right * i); }
            for (int k = 1; k <= 2; k++)
            {
                float y = F * k; for (int e = -1; e <= 1; e += 2) { b.Pipe(P(-1, e, y - .07f) + Vector3.left * .14f, P(1, e, y - .07f) + Vector3.right * .14f, .06f, "rust"); b.Pipe(P(e, -1, y - .07f), P(e, 1, y - .07f), .06f, "steel"); if (k == 2) { b.Hazard(P(-1, e, y + .98f), P(1, e, y + .98f), .05f); b.Pipe(P(-1, e, y + .5f), P(1, e, y + .5f), .035f, "steel"); } b.Pipe(P(-1, e, y - F + .15f), P(1, e, y - .15f), .04f, "steel"); }
                for (int j = 0; j < 5; j++) { if (k == 1 && j == 3) continue; float z = Mathf.Lerp(-Z, Z, (j + .5f) / 5); b.Plank(c + new Vector3(-X - M(.05f, .25f), y + .01f, z), c + new Vector3(X + M(.05f, .25f), y + .01f + M(-.01f, .02f), z), Z * .37f, .05f, Vector3.up, j % 2 == 0 ? "plank1" : "plank2"); }
            }
            b.Sag(P(-1, 1, F * 2 + .5f), P(1, 1, F * 2 + .5f), .35f, .014f, "black"); b.Rope(P(1, -1, F * 2) + Vector3.right * .1f, P(1, -1, F * 2 - 1.6f) + Vector3.right * .12f, .022f, "rope"); Set("scaffold", b);
        }
    }
}
