using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Ekran komputera na windzie, 640 x 360 pikseli: po lewej przekroj szybu z pietrami, po prawej opis wybranego pietra i przycisk jazdy.
    /// Kazda rzecz do klikania zglasza swoj prostokat (Zone), wiec mysz i obrazek zawsze sie zgadzaja.
    public class LiftPage
    {
        public const int W = 640, H = 360; const int SX = 214, SW = 84, SY = 44, SH = 276, RX = 340, RW = 284;
        public readonly Canvas c; public Vector2 mouse = -Vector2.one; public int row; public Action<bool> go; public Action exit;
        /// Gdzie jest winda: 0 = lobby, 1 = pokoj pracodawcy. sent = kliknieto jazde, ile sekund temu
        public float at, sent = -1; struct Spot { public RectInt r; public Action act; } readonly List<Spot> spots = new List<Spot>(); float since = 9;

        public struct Stop { public string name, sub; public float k; public bool open; public string[] text; }
        public static readonly Stop[] Stops =
        {
            new Stop { name = "MAIN SQUARE", sub = "LEVEL 0", k = 0, open = true, text = new[] { "BAR, BEDS AND BAD DECISIONS.", "", "AIR ......... MOSTLY AIR", "DRESS CODE .. HELMET" } },
            new Stop { name = "OLD GALLERY", sub = "LEVEL -1", k = .16f, text = new[] { "DOOR WELDED SHUT.", "", "REASON ...... CLASSIFIED", "SMELL ....... ALSO CLASSIFIED" } },
            new Stop { name = "PUMP ROOM", sub = "LEVEL -2", k = .32f, text = new[] { "DOOR WELDED SHUT.", "", "REASON ...... WATER", "MORE INFO ... MORE WATER" } },
            new Stop { name = "NIGHT SHIFT", sub = "LEVEL -3", k = .48f, text = new[] { "DOOR WELDED SHUT.", "", "REASON ...... THEY KNOCK", "ADVICE ...... DO NOT KNOCK BACK" } },
            new Stop { name = "MANAGEMENT", sub = "LEVEL -9", k = 1, open = true, text = new[] { "YOUR EMPLOYER WORKS HERE.", "YOU ONLY VISIT.", "", "DRESS CODE .. CLEAN, IF POSSIBLE", "TALKING ..... WHEN ASKED" } },
        };
        static Color32 C(int h, float k = 1) { return new Color32((byte)((h >> 16 & 255) * k), (byte)((h >> 8 & 255) * k), (byte)((h & 255) * k), 255); }
        public static readonly Color32 Back = C(0x07090B); static readonly Color32 Ice = C(0xC4D6E6), Mid = C(0x6C8090), Dark = C(0x222B33), Deep = C(0x11161B), Pale = C(0xF6F8FA), Amber = C(0xFFA83C), Red = C(0xFF5030), Rust = C(0x7A4A2C);

        public LiftPage(Canvas canvas) { c = canvas; }
        /// Zaznacza od razu drugie pietro, zeby wystarczylo nacisnac E
        public void Reset(float where) { at = where; sent = -1; row = where < .5f ? Stops.Length - 1 : 0; since = 0; }
        public int Here { get { return at < .5f ? 0 : Stops.Length - 1; } }
        public bool Ready { get { return Stops[row].open && row != Here && sent < 0; } }
        public void Row(int d) { Pick(Mathf.Clamp(row + d, 0, Stops.Length - 1)); }
        void Pick(int i) { if (i == row || sent >= 0) return; row = i; since = 0; }
        public void Press() { if (!Ready) return; sent = 0; if (go != null) go(row > 0); }
        public void Click() { for (int i = spots.Count - 1; i >= 0; i--) if (Over(spots[i].r)) { spots[i].act(); return; } }
        bool Over(RectInt r) { return mouse.x >= r.x && mouse.x < r.xMax && mouse.y >= r.y && mouse.y < r.yMax; }
        bool Zone(int x, int y, int w, int h, Action a) { var r = new RectInt(x, y, w, h); spots.Add(new Spot { r = r, act = a }); return Over(r); }

        public void Paint(float t, float dt)
        {
            spots.Clear(); since += dt; if (sent >= 0) sent += dt; bool blink = Mathf.Repeat(t, 1) < .6f; c.Clear(Back); for (int y = 8; y < H; y += 16) for (int x = 8; x < W; x += 16) c.Dot(x, y, C(0x1A2229));
            c.Box(0, 0, W, 21, Deep); c.Box(0, 21, W, 1, Mid); c.Text(16, 7, "DEBT HOLE LIFT", Ice); c.Mid(7, sent >= 0 ? "MOVING" : "STANDING BY", sent >= 0 ? Amber : Pale); const string load = "LOAD: 1 MINER"; c.Text(W - 16 - Canvas.Wide(load), 7, load, Ice);
            Shaft(t, blink); Floor(t, blink); c.Box(16, 334, W - 32, 1, Dark); c.Text(16, 342, "W/S FLOOR    E GO    MOUSE CLICK", Mid); bool q = Zone(W - 90, 336, 90, 24, () => { if (exit != null) exit(); }); c.Text(W - 16 - Canvas.Wide("ESC EXIT"), 342, "ESC EXIT", q ? Pale : Mid);
        }
        static int Y(float k) { return SY + 14 + (int)(k * (SH - 44)); }
        void Shaft(float t, bool blink)
        {
            // skala wokol szybu, na dole zamienia sie w gladka czern i biale linie
            int cut = Y(.68f); c.Box(SX, SY, SW, cut - SY, C(0x151311)); c.Box(SX, cut, SW, SY + SH - cut, C(0x030405)); for (int s = 0; s < 2; s++) { int x = s == 0 ? SX - 6 : SX + SW; for (int y = SY; y < cut; y += 4) c.Box(x + (y * 7 / 4 + s * 3) % 3, y, 4, 4, y % 24 < 4 ? Rust : C(0x3A3029)); c.Box(s == 0 ? SX - 2 : SX + SW, cut, 2, SY + SH - cut, Ice); }
            for (int y = SY + 10; y < cut; y += 14) { c.Box(SX, y, SW, 1, C(0x2A211B)); } for (int y = cut + 5; y < SY + SH; y += 9) c.Box(SX + 5, y, SW - 10, 1, C(0x1D2328)); c.Box(SX - 6, SY + SH, SW + 12, 2, Ice);
            for (int i = 0; i < Stops.Length; i++)
            {
                var s = Stops[i]; int y = Y(s.k), k = i; bool on = i == row, h = Zone(16, y - 13, SX + SW - 10, 27, () => Pick(k)); if (on) { c.Box(16, y - 13, SX - 28, 27, Dark); c.Box(16, y - 13, 3, 27, s.open ? Pale : Red); } else if (h) c.Box(16, y - 13, SX - 28, 27, Deep);
                c.Text(26, y - 8, s.name, on ? Pale : s.open ? Ice : Mid); c.Text(26, y + 3, s.sub, Mid); if (!s.open) c.Text(SX - 20 - Canvas.Wide("SEALED"), y - 3, "SEALED", on ? Red : C(0x7A3A2C)); else if (i == Here && sent < 0) c.Text(SX - 20 - Canvas.Wide("HERE"), y - 3, "HERE", blink ? Amber : C(0x8A5A20));
                c.Box(SX - 10, y, 8, 1, on ? Pale : Mid); if (!s.open) { c.Box(SX + SW - 12, y - 9, 11, 17, C(0x4A3426)); c.Line(SX + SW - 12, y - 9, SX + SW - 2, y + 7, Red); c.Line(SX + SW - 2, y - 9, SX + SW - 12, y + 7, Red); }
            }
            // platforma z malym gornikiem i strzalki w kierunku jazdy
            float to = Stops[row].k, go = sent >= 0 ? Mathf.Clamp01(sent / 1.1f) * .10f : 0, w = Mathf.Lerp(at, to, go); int py = Y(w) + 8, px = SX + SW / 2; for (int i = 0; i < 2; i++) c.Box(px - 26 + i * 51, SY, 1, py - SY, Mid); c.Box(px - 28, py, 56, 4, Amber); c.Box(px - 22, py + 4, 44, 2, C(0x8A5A20)); c.Box(px - 3, py - 9, 6, 9, Ice); c.Box(px - 3, py - 14, 6, 5, C(0xD9A070)); c.Box(px - 4, py - 16, 8, 3, Amber);
            if (Ready || sent >= 0) { int d = to > at ? 1 : -1; for (int i = 0; i < 4; i++) { float u = Mathf.Repeat(t * (sent >= 0 ? 2.2f : .8f) + i * .25f, 1); int y = (d > 0 ? py + 16 : py - 26) + d * (int)(u * 60); if (y < SY + 4 || y > SY + SH - 8) continue; var k = C(0xFFA83C, 1 - u); for (int a = 0; a < 5; a++) { c.Box(px - a * 2 - 1, y - d * a, 3, 2, k); c.Box(px + a * 2 - 1, y - d * a, 3, 2, k); } } }
        }
        void Floor(float t, bool blink)
        {
            var s = Stops[row]; int n = Mathf.Min(s.name.Length, (int)(since * 40)); c.Text(RX, 34, s.name.Substring(0, n), s.open ? Pale : Mid, 3); c.Text(RX, 62, s.sub + (s.open ? "" : "   SEALED"), s.open ? Mid : Red); c.Box(RX, 74, RW, 1, Mid);
            c.Frame(RX - 1, 83, RW + 2, 116, Dark); c.Box(RX, 84, RW, 114, C(0x040506)); if (row == 0) Square(t); else if (row == Stops.Length - 1) Boss(t); else Door(t, s.sub); Corner(RX - 3, 81, RW + 6, 120, s.open ? Ice : Red);
            for (int i = 0; i < s.text.Length; i++) if (since > .15f + i * .06f) c.Text(RX, 210 + i * 12, s.text[i], i == 0 ? Ice : Mid);
            // przycisk jazdy
            const int BY = 282, BH = 38; string label = sent >= 0 ? (row > 0 ? "GOING DOWN" : "GOING UP") : !s.open ? "NO ACCESS" : row == Here ? "YOU ARE HERE" : row > 0 ? "SEND LIFT DOWN" : "SEND LIFT UP"; bool ok = Ready, h = Zone(RX, BY, RW, BH, Press) && ok; if (ok) { c.Box(RX, BY, RW, BH, h ? Pale : blink ? Ice : C(0xC4D6E6, .82f)); } else if (sent >= 0) { c.Box(RX, BY, RW, BH, C(0x3A2608)); c.Box(RX, BY, (int)(RW * Mathf.Clamp01(sent / .9f)), BH, Amber); } else c.Frame(RX, BY, RW, BH, Dark);
            var ink = ok || sent >= 0 ? Back : s.open ? Mid : Red; int x = RX + (RW - Canvas.Wide(label, 2)) / 2; c.Text(x, BY + 12, label, ink, 2); if (ok) c.Text(RX + 8, BY + 16, "E", ink);
        }
        // ---------- obrazki pieter ----------
        void Square(float t) { for (int i = 0; i < 9; i++) { int x = RX + 6 + i * 31, h = 34 + i * 29 % 31; c.Box(x, 186 - h, 27, h, C(0x1C1712)); for (int a = 0; a < 2; a++) for (int b = 0; b < h / 14; b++) c.Box(x + 5 + a * 11, 190 - h + b * 13, 5, 6, Mathf.Repeat(Mathf.Sin(i * 7.3f + a * 3.1f + b * 5.7f) * 43.7f + (int)(t * .2f + i) * .31f, 1) > .45f ? Amber : C(0x2C2218)); } c.Box(RX, 186, RW, 12, C(0x241D17)); c.Text(RX + 178, 112, "BAR", (int)(t * 3) % 7 == 0 ? Rust : Red, 2); }
        void Door(float t, string s)
        {
            int m = RX + RW / 2; c.Box(m - 48, 98, 96, 100, C(0x2A2019)); for (int i = 0; i < 2; i++) { c.Box(m - 42 + i * 43, 104, 41, 94, C(0x4A3426)); c.Frame(m - 42 + i * 43, 104, 41, 94, C(0x2A1C12)); } for (int i = 0; i < 3; i++) { c.Line(m - 50, 122 + i * 26, m + 50, 112 + i * 26, C(0x6A5A48)); c.Line(m - 50, 123 + i * 26, m + 50, 113 + i * 26, C(0x8A7860)); } if (Mathf.Repeat(t, 1.4f) < .7f) c.Disc(m, 91, 4, 3, Red); else c.Disc(m, 91, 4, 3, C(0x501A10));
        }
        /// Aureola, fotel i sylwetka za biurkiem; pracownik jest tylko kropka na dole
        void Boss(float t)
        {
            int m = RX + RW / 2; for (int i = 0; i < 8; i++) { int d = 52 + i * 12; c.Box(m - d, 90 + i * 4, 1, 96 - i * 4, C(0xC4D6E6, .5f - i * .05f)); c.Box(m + d, 90 + i * 4, 1, 96 - i * 4, C(0xC4D6E6, .5f - i * .05f)); } float g = .92f + .08f * Mathf.Sin(t * 1.7f); c.Disc(m, 134, 44, 44, C(0xF6F8FA, g)); c.Disc(m, 134, 41, 41, C(0x040506)); c.Box(m - 15, 108, 30, 60, C(0x1A1E22)); c.Frame(m - 15, 108, 30, 60, C(0x9A7430));
            c.Disc(m, 132, 8, 9.5f, C(0x050607)); c.Disc(m, 159, 18, 17, C(0x050607)); int e = (int)(Mathf.Sin(t * .6f) * 1.6f); c.Box(m - 4 + e, 131, 2, 1, Red); c.Box(m + 3 + e, 131, 2, 1, Red); c.Box(m - 70, 164, 140, 22, C(0x0C0E11)); c.Box(m - 70, 164, 140, 1, C(0xE0A848)); c.Box(m - 64, 183, 128, 1, Ice); c.Box(RX, 186, RW, 12, C(0x0A0C0E)); c.Box(m - 1, 190, 3, 4, Amber); c.Box(m - 1, 188, 3, 2, C(0xD9A070));
        }
        void Corner(int x, int y, int w, int h, Color32 k) { for (int a = 0; a < 2; a++) for (int b = 0; b < 2; b++) { c.Box(a == 0 ? x : x + w - 9, b == 0 ? y : y + h - 2, 9, 2, k); c.Box(a == 0 ? x : x + w - 2, b == 0 ? y : y + h - 9, 2, 9, k); } }

        // ---------- maly monitor na windzie ----------
        /// k = glebokosc 0-1, dir = kierunek jazdy (0 = stoi)
        public static void Monitor(Canvas c, float t, float k, int dir, float depth)
        {
            bool blink = Mathf.Repeat(t, 1) < .55f; c.Clear(Back); c.Box(0, 0, c.W, 17, Dark); c.Text(12, 6, "LIFT 09", Ice); string d = Mathf.RoundToInt(depth) + " M"; c.Text(c.W - 12 - Canvas.Wide(d), 6, d, Mid); c.Box(22, 26, 1, 108, Mid); c.Box(38, 26, 1, 108, Mid); foreach (var s in Stops) { int y = 30 + (int)(s.k * 96); c.Box(18, y, 25, 1, s.open ? Ice : C(0x7A3A2C)); } c.Box(24, 26 + (int)(k * 96), 13, 7, Amber);
            if (dir != 0) { for (int i = 0; i < 3; i++) { float u = Mathf.Repeat(t * 1.6f + i / 3f, 1); int y = 60 + dir * (int)((u - .5f) * 70); for (int a = 0; a < 16; a++) { c.Box(114 - a - 2, y - dir * a / 2, 4, 5, C(0xFFA83C, 1 - Mathf.Abs(u - .5f) * 2)); c.Box(114 + a - 2, y - dir * a / 2, 4, 5, C(0xFFA83C, 1 - Mathf.Abs(u - .5f) * 2)); } } c.Text(114 - Canvas.Wide(dir > 0 ? "GOING DOWN" : "GOING UP") / 2, 122, dir > 0 ? "GOING DOWN" : "GOING UP", Pale); return; }
            string at = k < .5f ? "MAIN SQUARE" : "MANAGEMENT"; c.Text(114 - Canvas.Wide("YOU ARE AT") / 2, 38, "YOU ARE AT", Mid); c.Text(114 - Canvas.Wide(at) / 2, 52, at, Pale); if (blink) c.Box(58, 84, 112, 30, Ice); else c.Frame(58, 84, 112, 30, Ice); c.Text(114 - Canvas.Wide("PRESS E", 2) / 2, 92, "PRESS E", blink ? Back : Ice, 2);
        }
    }
}
