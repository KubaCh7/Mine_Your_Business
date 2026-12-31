using UnityEngine;

namespace CaveTest
{
    /// Pelnoekranowe menu komputera: lista kopaln, zdjecia z ich wnetrza, opis i mnoznik. Rysowane w pikselach 640 x 360.
    public class Board
    {
        const int W = 640, H = 360, PX = 228, PY = 30, PW = 396, PH = 222; readonly Canvas c = new Canvas("Tablica", W, H, FilterMode.Point); readonly Texture2D[] shot = new Texture2D[9]; readonly Texture2D lines; Rect at; float next; int last = -1;
        static Color32 C(int h, float k = 1, float a = 1) { return new Color32((byte)((h >> 16 & 255) * k), (byte)((h >> 8 & 255) * k), (byte)((h & 255) * k), (byte)(a * 255)); }
        static readonly int[] Accent = { 0xFFA23A, 0x86DE7C, 0x64B4FF };
        /// Opisy kopaln. Mnoznik siedzi w CaveSpec.pay
        static readonly string[][] Text = {
            new[] { "A MAZE OF OLD, NARROW MINE TUNNELS.", "RAILS, ROTTEN TIMBER, STEEL CATWALKS.", "CAVE-IN", "THE WAY BACK CAN CLOSE", "POWER CUT", "EVERY LAMP GOES OUT", "RUNAWAY CART", "GET OFF THE RAILS", "10-12 MIN" },
            new[] { "MUSHROOMS THE SIZE OF HOUSES, GLOWING.", "SOFT CAPS THROW YOU HIGH. MIND THE GAPS.", "SPORE CLOUD", "DO NOT BREATHE IN", "LIGHTS DIE", "THE GLOW FADES AT ONCE", "SUPER BOUNCE", "CAPS KICK TWICE AS HARD", "12-14 MIN" },
            new[] { "A DROWNED SHAFT. THE WATER NEVER STOPS.", "HUGE HALLS, BLACK LAKES, COLD LIGHT.", "FLOOD SURGE", "THE LOW PATHS GO UNDER", "SHORT CIRCUIT", "SPARKS, THEN DARKNESS", "WALL COLLAPSE", "THE WAY BACK IS GONE", "12-15 MIN" } };
        static readonly string[] Closed = { "FROZEN DEEP", "THE BONEYARD", "ECHO CANYON", "MAGMA WORKS", "CRYSTAL CATHEDRAL", "SHAFT 04", "THE HEART" }; static readonly string[] ClosedPay = { "X2.6", "X3", "X3.5", "X4", "X4.8", "X5.6", "X7" };

        public Board()
        {
            for (int i = 0; i < 9; i++) shot[i] = Props.Photo("shot" + i / 3 + i % 3); lines = new Texture2D(1, 4, TextureFormat.RGBA32, false) { name = "linie", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat }; lines.SetPixels32(new[] { new Color32(0, 0, 0, 74), new Color32(0, 0, 0, 74), new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0) }); lines.Apply(false);
        }
        public void Free() { Object.Destroy(c.tex); Object.Destroy(lines); foreach (var s in shot) Object.Destroy(s); }
        /// Co jest pod mysza (piksele ekranu): 0-2 = kopalnia, 3 = przycisk, -1 = nic
        public int Hit(Vector2 m)
        {
            if (at.width < 1) return -1; float k = Screen.height / 900f, x = (m.x / k - at.x) / at.width * W, y = ((Screen.height - m.y) / k - at.y) / at.height * H; if (x > 16 && x < 212) for (int i = 0; i < 3; i++) if (y > 30 + i * 58 && y < 84 + i * 58) return i; return x > PX && x < PX + PW && y > 334 && y < 356 ? 3 : -1;
        }
        public void Draw(float sw, float sh, float open, int pick, float since, float t, Game g)
        {
            // ekran wlacza sie jak stary kineskop: kreska, a potem caly obraz
            float w = Mathf.Min(sw, sh * 16 / 9), h = w * 9 / 16; at = new Rect((sw - w) / 2, (sh - h) / 2, w, h); float ox = Mathf.Clamp01(open * 2.4f), oy = Mathf.Clamp01((open - .38f) / .62f); oy = oy * oy * (3 - 2 * oy); GUI.color = new Color(.012f, .016f, .014f, Mathf.Clamp01(open * 3)); GUI.DrawTexture(new Rect(0, 0, sw, sh), Texture2D.whiteTexture);
            var r = new Rect(at.x + at.width * (1 - ox) / 2, at.y + at.height * (1 - Mathf.Max(oy, .006f)) / 2, at.width * ox, at.height * Mathf.Max(oy, .006f)); if (oy < .02f) { GUI.color = new Color(.85f, 1, .92f); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; return; }
            float u = r.width / W, v = r.height / H; Photo(new Rect(r.x + PX * u, r.y + PY * v, PW * u, PH * v), pick, since, t);
            if (t > next || pick != last) { next = t + .05f; last = pick; Paint(pick, since, t, g); c.Send(); } GUI.color = Color.white; GUI.DrawTexture(r, c.tex); GUI.DrawTextureWithTexCoords(r, lines, new Rect(0, 0, 1, 180)); float band = Mathf.Repeat(t * .13f, 1.3f) - .15f; GUI.color = new Color(1, 1, 1, .022f); GUI.DrawTexture(new Rect(r.x, r.y + r.height * Mathf.Clamp01(band), r.width, r.height * .11f * Mathf.Clamp01((1 - band) * 9)), Texture2D.whiteTexture); GUI.color = Color.white;
        }
        /// Trzy zdjecia na zmiane, powoli przesuwane; przy zmianie obraz na chwile sie rwie
        void Photo(Rect r, int pick, float since, float t)
        {
            const float Each = 4.5f; int n = (int)(since / Each) % 3; float q = Mathf.Repeat(since, Each), z = .90f - .035f * Mathf.Sin(q * .5f), px = (1 - z) * (n == 1 ? 1 - q / Each : q / Each), py = (1 - z) * .5f; var s = shot[pick * 3 + n]; if (!s) return;
            float bad = Mathf.Clamp01(1 - q / .34f); const int S = 18; if (bad <= 0) { GUI.color = Color.white; GUI.DrawTextureWithTexCoords(r, s, new Rect(px, py, z, z)); return; }
            GUI.color = new Color(.02f, .03f, .025f); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; for (int i = 0; i < S; i++) { float e = (Mathf.PerlinNoise(i * .9f, Mathf.Floor(t * 24) * .7f) - .5f) * bad * .5f; if (Mathf.PerlinNoise(i * 1.7f + 9, Mathf.Floor(t * 24)) < bad * .45f) continue; float x0 = Mathf.Max(0, e), x1 = Mathf.Min(1, 1 + e); GUI.DrawTextureWithTexCoords(new Rect(r.x + r.width * x0, r.y + r.height * i / S, r.width * (x1 - x0), r.height / S + 1), s, new Rect(px + z * (x0 - e), py + z * (1 - (i + 1f) / S), z * (x1 - x0), z / S)); }
        }
        void Paint(int p, float since, float t, Game g)
        {
            Color32 A = C(Accent[p]), D = C(Accent[p], .58f), K = C(Accent[p], .16f), bg = C(0x070B09), W1 = C(0xF2EAD6), G = C(0x55645C); bool blink = Mathf.Repeat(t, 1) < .6f; c.Clear(bg); for (int y = 8; y < H; y += 16) for (int x = 8; x < W; x += 16) c.Dot(x, y, C(0x1A2721));
            c.Box(0, 0, W, 21, K); c.Box(0, 21, W, 1, D); c.Text(16, 7, "DEBT HOLE TRANSIT", A); c.Mid(7, "SELECT DESTINATION", W1); int have = g.train.Cash, due = g.train.Fare((CaveType)p); string cash = g.Net ? "CASH HERE $" + have : "$" + g.cash; c.Text(W - 16 - Canvas.Wide(cash), 7, cash, A);
            for (int i = 0; i < 3; i++)
            {
                var sp = CaveSpec.Get((CaveType)i); int y = 30 + i * 58; bool s = i == p, shut = !g.train.CanOrder((CaveType)i); Color32 a = C(Accent[i], s ? 1 : .62f), d = C(Accent[i], s ? .62f : .36f); if (shut) { a = s ? W1 : G; d = G; } if (s) c.Box(16, y, 196, 54, shut ? C(0x1A2721) : C(Accent[i], .20f)); c.Frame(16, y, 196, 54, d); if (s) { c.Box(16, y, 4, 54, a); Corner(16, y, 196, 54, a); }
                c.Text(28, y + 9, (i + 1).ToString(), a, 3); c.Text(52, y + 9, sp.title, s ? W1 : a); if (g.Net) { string fare = Train.Price(g.train.Fare((CaveType)i)); c.Text(204 - Canvas.Wide(fare), y + 24, fare, shut ? d : a); }
                // network mode: a cave that sells no tickets yet
                if (shut) { c.Text(204 - Canvas.Wide("SEALED"), y + 9, "SEALED", C(0xFF6A40)); c.Text(52, y + 24, "LINE CLOSED", d); c.Text(52, y + 38, Train.Opens(g.train.OpensOn((CaveType)i)), s ? W1 : d); continue; }
                string x = Pay(sp.pay); c.Text(204 - Canvas.Wide(x), y + 9, x, a); c.Text(52, y + 24, "TRIP " + Text[i][8], d); c.Text(52, y + 38, "DANGER", d); for (int k = 0; k < 5; k++) if (k < sp.danger) c.Box(94 + k * 11, y + 38, 8, 7, a); else c.Frame(94 + k * 11, y + 38, 8, 7, d);
            }
            c.Text(16, 210, "NO TICKET YET", G); c.Box(100, 213, 112, 1, C(0x26322C)); for (int i = 0; i < 7; i++) { int y = 223 + i * 13; c.Text(16, y, (i + 4).ToString("00"), G); c.Text(36, y, Closed[i], G); c.Text(212 - Canvas.Wide(ClosedPay[i]), y, ClosedPay[i], G); }
            // okno na zdjecie jest przezroczyste, na nim znaczniki kamery
            c.Box(PX, PY, PW, PH, new Color32(0, 0, 0, 0)); c.Frame(PX - 1, PY - 1, PW + 2, PH + 2, D); Corner(PX - 3, PY - 3, PW + 6, PH + 6, A); if (blink) c.Disc(PX + 12, PY + 11.5f, 3, 3, C(0xFF4030)); c.Text(PX + 20, PY + 8, "CAM " + (p + 1) + "-" + ((int)(since / 4.5f) % 3 + 1), W1); string tc = ((int)(t / 60) % 60).ToString("00") + ":" + ((int)t % 60).ToString("00") + ":" + ((int)(t * 25) % 25).ToString("00"); c.Text(PX + PW - 8 - Canvas.Wide(tc), PY + 8, tc, W1); for (int k = 0; k < 3; k++) c.Box(PX + PW - 26 + k * 7, PY + PH - 10, 5, 3, k == (int)(since / 4.5f) % 3 ? A : C(0xF2EAD6, 1, .35f));
            // opis pojawia sie litera po literze
            var sel = CaveSpec.Get((CaveType)p); int left = (int)(since * 110); c.Text(PX, 258, sel.title, W1, 2); Type(PX, 277, Text[p][0], C(Accent[p], .85f), ref left); Type(PX, 287, Text[p][1], C(Accent[p], .85f), ref left); for (int k = 0; k < 3; k++) { int y = 301 + k * 10; if (left <= 0) break; for (int j = 0; j < 6; j++) c.Box(PX + 3 - j / 2, y + j, 1 + j / 2 * 2, 1, C(0xFF6A40)); Type(PX + 12, y, Text[p][2 + k * 2], W1, ref left); Type(PX + 98, y, Text[p][3 + k * 2], D, ref left); }
            c.Box(520, 258, 104, 71, K); c.Frame(520, 258, 104, 71, D); Center(572, 264, "ORE GRADE", A, 1); float pop = Mathf.Clamp01(1 - since / .5f); string m = Pay(sel.pay); Center(572, 278, m, pop > 0 && Mathf.Repeat(since * 12, 1) < .5f ? A : W1, m.Length > 4 ? 3 : 4); Center(572, 315, "MAX $" + Mathf.RoundToInt(MineYourBusiness.Core.OreCatalog.Main.PoolFor(sel.pay)), D, 1);
            if (!g.train.CanOrder((CaveType)p)) { c.Frame(PX, 335, PW, 20, G); Center(PX + PW / 2, 342, "LINE SEALED  -  " + Train.Opens(g.train.OpensOn((CaveType)p)), C(0xFF6A40), 1); }
            else if (due > have) { c.Frame(PX, 335, PW, 20, G); Center(PX + PW / 2, 342, "TICKET $" + due + "  -  ONLY $" + have + " HERE  -  DROP CASH AT THIS DESK", C(0xFF6A40), 1); }
            else { c.Box(PX, 335, PW, 20, blink ? A : C(Accent[p], .72f)); string go = "E  -  " + (due > 0 ? "PAY $" + due + " AND " : "") + "CALL THE TRAIN  -  " + (int)g.train.WaitTime + " S"; Center(PX + PW / 2, 342, go, bg, 1); }
            c.Text(16, 342, "W/S CHOOSE    ESC BACK", G);
        }
        static string Pay(float p) { return "X" + p.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }
        void Center(int x, int y, string s, Color32 k, int z) { c.Text(x - Canvas.Wide(s, z) / 2, y, s, k, z); }
        void Type(int x, int y, string s, Color32 k, ref int left) { if (left <= 0) return; int n = Mathf.Min(left, s.Length); c.Text(x, y, s.Substring(0, n), k); if (n < s.Length) c.Box(x + n * 6, y, 5, 7, k); left -= s.Length; }
        void Corner(int x, int y, int w, int h, Color32 k) { foreach (int a in new[] { 0, 1 }) foreach (int b in new[] { 0, 1 }) { c.Box(a == 0 ? x : x + w - 9, b == 0 ? y : y + h - 2, 9, 2, k); c.Box(a == 0 ? x : x + w - 2, b == 0 ? y : y + h - 9, 2, 9, k); } }
    }
}
