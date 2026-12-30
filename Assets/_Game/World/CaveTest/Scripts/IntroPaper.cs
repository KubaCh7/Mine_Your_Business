using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Tresc listu o czynszu i umowy o prace. Uklad kartki w punktach (W x H), rysuje go Intro. Same liczby i napisy, bez obiektow Unity.
    public static class IntroPaper
    {
        public enum Kind { Text, Title, Box, Stamp }
        /// align: -1 do lewej, 0 na srodku, 1 do prawej. from = sekunda, od ktorej rzecz jest widoczna
        public struct Item { public Kind kind; public float x, y, w, h, from; public int size, align; public string text; public Color c; }
        public const float W = 600, H = 780;
        public static readonly Color Sheet = new Color(.93f, .89f, .79f), Ink = new Color(.15f, .14f, .17f), Faded = new Color(.15f, .14f, .17f, .62f), Red = new Color(.74f, .13f, .10f), Blue = new Color(.12f, .17f, .42f);
        /// Sekundy w ujeciu Contract: podpis od-do i przybicie pieczatki
        public const float Sign0 = 3.4f, Sign1 = 5.0f, Hit = 5.7f;

        static void Text(List<Item> l, float x, float y, float w, int size, string s, Color c, int align = -1, Kind kind = Kind.Text) { l.Add(new Item { kind = kind, x = x, y = y, w = w, h = size * 1.6f, size = size, align = align, text = s, c = c }); }
        static void Rule(List<Item> l, float y, Color c, float h = 2) { l.Add(new Item { kind = Kind.Box, x = 52, y = y, w = W - 104, h = h, c = c }); }
        static void Row(List<Item> l, ref float y, string a, string b, Color c, int size = 21) { Text(l, 60, y, 380, size, a, c); Text(l, W - 220, y, 160, size, b, c, 1); y += size * 1.62f; }

        public static List<Item> Letter()
        {
            var l = new List<Item>(); Text(l, 0, 34, W, 30, "DEBT HOLE HOUSING", Ink, 0, Kind.Title); Text(l, 0, 78, W, 17, "Level 7, room 12. A Debt Hole Holdings company.", Faded, 0); Rule(l, 112, Ink);
            Text(l, 52, 134, 500, 23, "Dear Janusz,", Ink); Text(l, 52, 174, 500, 21, "Your rent is three weeks late.", Ink); Text(l, 52, 204, 500, 21, "We checked your account. We laughed.", Ink); float y = 254; Rule(l, 246, Faded, 1);
            Row(l, ref y, "Rent", "$340.00", Ink); Row(l, ref y, "Window (view included)", "$85.00", Ink); Row(l, ref y, "Air, breathed", "$61.20", Ink); Row(l, ref y, "This letter", "$4.50", Ink); Rule(l, y + 2, Faded, 1); y += 10; Row(l, ref y, "You owe", "$490.70", Ink, 24); Row(l, ref y, "You have", "$0.01", Red, 24);
            Text(l, 52, 494, 500, 21, "Your power goes off tonight at eight.", Ink); Text(l, 52, 524, 500, 21, "It is now eight.", Ink); Rule(l, 572, Ink);
            Text(l, 52, 588, 500, 21, "P.S. No money? Our mine is hiring!", Blue); Text(l, 52, 618, 500, 21, "Employer's office, the very bottom.", Blue); Text(l, 52, 648, 500, 21, "No experience needed.", Blue); Text(l, 52, 700, 300, 17, "With love, the Management", Faded);
            l.Add(new Item { kind = Kind.Stamp, x = 420, y = 690, size = 30, text = "FINAL NOTICE", c = Red }); return l;
        }
        public static List<Item> Contract()
        {
            var l = new List<Item>(); Text(l, 0, 40, W, 30, "EMPLOYMENT CONTRACT", Ink, 0, Kind.Title); Text(l, 0, 84, W, 17, "Debt Hole Holdings. Please do not read.", Faded, 0); Rule(l, 118, Ink); float y = 142;
            Row(l, ref y, "Employee", "Janusz", Ink, 23); Row(l, ref y, "Position", "Miner no. 4813", Ink, 23); Row(l, ref y, "Pay", "$0.01 a day", Ink, 23); Row(l, ref y, "Pay after rent", "$0.00", Red, 23); Row(l, ref y, "Helmet", "used, 4 owners", Ink, 23); Row(l, ref y, "Days off", "during cave-ins", Ink, 23); Rule(l, y + 12, Faded, 1);
            Text(l, 52, y + 30, 500, 21, "1. The Employee mines. The Employer owns.", Ink); Text(l, 52, y + 62, 500, 21, "2. Miss the train and you walk.", Ink); Text(l, 52, y + 94, 500, 21, "3. Monsters are not a reason to be late.", Ink); Text(l, 52, y + 126, 500, 21, "4. The Employee has read the back page.", Ink); Text(l, 52, y + 158, 500, 17, "There is no back page.", Faded);
            l.Add(new Item { kind = Kind.Box, x = 60, y = 690, w = 250, h = 2, c = Ink }); Text(l, 60, 696, 250, 17, "Signature", Faded); l.Add(new Item { kind = Kind.Stamp, x = 440, y = 668, size = 44, text = "HIRED", c = Red, from = Hit }); return l;
        }
        /// Podpis: punkt piora dla k od 0 do 1
        public static Vector2 Pen(float k)
        {
            float a = k * 26, big = k < .16f ? 2.3f : 1 - k * .45f; return new Vector2(72 + k * 205 + Mathf.Sin(a) * 9 * big, 664 - Mathf.Sin(a * 1.02f + 1.1f) * 17 * big - Mathf.Sin(k * 9) * 5);
        }
    }
}
