using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The thin drawn look of everything that lies over the game while one plays: health, stamina, slots, clock, hints.
    // The player chooses it in the settings (Hud.Thin); without that the same things are made of stone.
    // Letters, strokes and small pictures are all on one sheet, Core/UI/Resources/Stone/hud.bytes, with their dark edge,
    // so nothing needs a panel behind it. The menus stay stone (Stone.cs). Use it like Stone: between Stone.Begin() and
    // Stone.End(), on Repaint. Sizes of letters are the height of a capital letter; every letter is equally wide.
    public static class Sketch
    {
        private const float SheetW = 1024, SheetH = 2288;
        // One letter on the sheet, where its top left corner lies in that, and the height of a capital.
        private const float CellW = 64, CellH = 88, InX = 16, InY = 18, Cap = 44, Step = 41.5f, WhiteRow = 528, AmberRow = 1056;

        public static readonly Color White = Color.white, Soft = new(.80f, .84f, .89f), Red = new(1f, .42f, .40f);
        // Letters in this colour come ready made from the sheet.
        public static readonly Color Amber = Stone.Amber;

        private static readonly Dictionary<string, Rect> parts = new()
        {
            ["health"] = new(4, 1594, 576, 48),
            ["health_off"] = new(4, 1650, 576, 48),
            ["line"] = new(4, 1706, 1000, 40),
            ["line_off"] = new(4, 1754, 1000, 40),
            ["line_amber"] = new(4, 1802, 1000, 40),
            ["line_red"] = new(4, 1850, 1000, 40),
            ["slot0"] = new(4, 1898, 200, 44),
            ["slot0_on"] = new(212, 1898, 200, 44),
            ["slot1"] = new(420, 1898, 200, 44),
            ["slot1_on"] = new(628, 1898, 200, 44),
            ["slot2"] = new(4, 1950, 200, 44),
            ["slot2_on"] = new(212, 1950, 200, 44),
            ["slot3"] = new(420, 1950, 200, 44),
            ["slot3_on"] = new(628, 1950, 200, 44),
            ["cross"] = new(836, 1950, 104, 104),
            ["cross_red"] = new(4, 2062, 104, 104),
            ["pickaxe"] = new(116, 2062, 104, 104),
            ["beer"] = new(228, 2062, 104, 104),
            ["glass"] = new(340, 2062, 104, 104),
            ["shot"] = new(452, 2062, 104, 104),
            ["bottle"] = new(564, 2062, 104, 104),
            ["mystery"] = new(676, 2062, 104, 104),
            ["bandage"] = new(788, 2062, 104, 104),
            ["rattle"] = new(900, 2062, 104, 104),
            ["ore"] = new(4, 2174, 104, 104),
            ["cash"] = new(116, 2174, 104, 104),
            ["backpack"] = new(228, 2174, 104, 104),
            ["thing"] = new(340, 2174, 104, 104),
            ["mic"] = new(452, 2174, 104, 104),
            ["mic_off"] = new(564, 2174, 104, 104),
            ["mark"] = new(676, 2174, 104, 104)
        };

        private static void Put(Rect at, Rect from, Color c)
        {
            c.a *= Stone.Fade;
            GUI.color = c;
            GUI.DrawTextureWithTexCoords(at, Stone.Get("hud"), new Rect(from.x / SheetW, 1f - from.yMax / SheetH, from.width / SheetW, from.height / SheetH));
            GUI.color = Color.white;
        }

        // A picture in the middle of a place, as large as fits.
        public static void Picture(string name, Rect at, float alpha = 1f)
        {
            var from = parts[name];
            float k = Mathf.Min(at.width / from.width, at.height / from.height), w = from.width * k, h = from.height * k;
            Put(new Rect(at.center.x - w / 2f, at.center.y - h / 2f, w, h), from, new Color(1f, 1f, 1f, alpha));
        }

        // A stroke stretched over a place, and the part of it that is full (0 to 1) from the left.
        public static void Stroke(string name, Rect at, float k = 1f)
        {
            k = Mathf.Clamp01(k);
            if (k <= 0f) return;
            var from = parts[name];
            from.width *= k;
            at.width *= k;
            Put(at, from, Color.white);
        }

        // name: line, line_amber, line_red or health. middle: the height on which it lies.
        public static void Meter(string name, float x, float middle, float wide, float tall, float k)
        {
            var at = new Rect(x, middle - tall / 2f, wide, tall);
            Stroke(name == "health" ? "health_off" : "line_off", at);
            Stroke(name, at, k);
        }

        public static float Wide(string say, float size) => string.IsNullOrEmpty(say) ? 0f : (say.Length * Step - (Step - 32f)) * size / Cap;

        // The largest size up to this one in which the text is not wider than that.
        public static float Fit(string say, float size, float wide)
        {
            float now = Wide(say, size);
            return now > wide ? Mathf.Max(6f, size * wide / now) : size;
        }

        public static void Text(Rect at, string say, float size, Color c, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            if (string.IsNullOrEmpty(say) || Event.current.type != EventType.Repaint) return;
            int side = (int)anchor % 3, line = (int)anchor / 3;
            float x = side == 0 ? at.x : side == 1 ? at.center.x - Wide(say, size) / 2f : at.xMax - Wide(say, size);
            float y = line == 0 ? at.y : line == 1 ? at.center.y - size / 2f : at.yMax - size;
            float k = size / Cap;
            bool amber = c.r == Amber.r && c.g == Amber.g && c.b == Amber.b;
            var clear = new Color(1f, 1f, 1f, c.a);
            // All dark edges first, so that the edge of a letter never bites into the one before it.
            Row(x, y, k, say, 0f, clear);
            Row(x, y, k, say, amber ? AmberRow : WhiteRow, amber ? clear : c);
        }

        private static void Row(float x, float y, float k, string say, float row, Color c)
        {
            for (int i = 0; i < say.Length; i++, x += Step * k)
            {
                char letter = Plain(say[i]);
                if (letter == ' ') continue;
                int n = letter - 32;
                Put(new Rect(x - InX * k, y - InY * k, CellW * k, CellH * k), new Rect(n % 16 * CellW, n / 16 * CellH + row, CellW, CellH), c);
            }
        }

        // The sheet has the letters of plain English only. Names of keys on other keyboards can hold more.
        private static char Plain(char c)
        {
            if (c > ' ' && c < 127) return c;
            if (c <= ' ' || c == 160) return ' ';
            int at = "\u0104\u0106\u0118\u0141\u0143\u00d3\u015a\u0179\u017b\u00c4\u00d6\u00dc\u00c9\u2013\u2014\u2019\u00d7".IndexOf(char.ToUpperInvariant(c));
            return at < 0 ? '?' : "ACELNOSZZAOUE--'x"[at];
        }

        // Text of several rows, broken at spaces. <b> and </b> switch to the second colour and back. Gives back its height.
        public static float Block(Rect at, string say, float size, Color c, Color strong)
        {
            if (string.IsNullOrEmpty(say)) return 0f;
            float step = Step * size / Cap, row = size * 1.75f, x = 0f, y = 0f;
            bool bold = false;
            int i = 0;
            while (i < say.Length)
            {
                if (say[i] == '\n') { x = 0f; y += row; i++; continue; }
                if (say[i] == ' ') { x += step; i++; continue; }
                // One word, with the marks inside it left out of its width.
                int end = i, letters = 0;
                while (end < say.Length && say[end] != ' ' && say[end] != '\n')
                {
                    int mark = Mark(say, end);
                    if (mark > 0) end += mark;
                    else { end++; letters++; }
                }
                if (x > 0f && x + letters * step > at.width) { x = 0f; y += row; }
                while (i < end)
                {
                    int mark = Mark(say, i);
                    if (mark > 0) { bold = mark == 3; i += mark; continue; }
                    int from = i;
                    while (i < end && Mark(say, i) == 0) i++;
                    string part = Part(say, from, i - from);
                    Text(new Rect(at.x + x, at.y + y, 0f, size), part, size, bold ? strong : c, TextAnchor.UpperLeft);
                    x += part.Length * step;
                }
            }
            return y + size;
        }

        private static int Mark(string say, int i) =>
            say[i] != '<' ? 0 : string.CompareOrdinal(say, i, "<b>", 0, 3) == 0 ? 3 : string.CompareOrdinal(say, i, "</b>", 0, 4) == 0 ? 4 : 0;

        // The same words come every frame: keeping them saves the garbage collector the work.
        private static readonly Dictionary<(string, int, int), string> words = new();

        private static string Part(string say, int from, int count)
        {
            if (words.TryGetValue((say, from, count), out var part)) return part;
            if (words.Count > 600) words.Clear();
            return words[(say, from, count)] = say.Substring(from, count);
        }

        // The picture of a thing in the hand by its short name.
        public static string Icon(string item) => item switch
        {
            "PICKAXE" => "pickaxe", "BEER" => "beer", "GLASS" => "glass", "VODKA" => "shot", "WHISKY" => "bottle", "???" => "mystery",
            "BANDAGE" => "bandage", "RATTLE" => "rattle", "ORE" => "ore", "CASH" => "cash", "BACKPACK" => "backpack", _ => "thing"
        };
    }
}
