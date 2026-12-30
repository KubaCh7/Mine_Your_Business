using UnityEngine;

namespace CaveTest
{
    /// Napisy i obrazy w pokoju pracodawcy. Panele swieca (sa dodawane do tla), wiec czarny piksel jest przezroczysty.
    public static class BossArt
    {
        static Color32 C(int h, float k = 1) { return new Color32((byte)((h >> 16 & 255) * k), (byte)((h >> 8 & 255) * k), (byte)((h & 255) * k), 255); }
        static readonly Color32 Off = C(0), White = C(0xF2F4F8), Grey = C(0x8C939C), Dim = C(0x3C4147), Gold = C(0xF0B450), GoldD = C(0x7A5420), Red = C(0xFF4A34);
        /// Czy obraz sie rusza (inaczej wystarczy narysowac go raz)
        public static bool Live(string n) { return n == "wall" || n == "tray" || n == "pipe"; }

        public static void Draw(Canvas c, string n, float t)
        {
            c.Clear(Off); bool blink = Mathf.Repeat(t, 1.6f) < 1;
            switch (n)
            {
                case "mark": c.Mid(12, "STAND", White, 2); c.Mid(30, "HERE", White, 2); break;
                case "boots": c.Frame(0, 0, c.W, c.H, Dim); c.Mid(8, "WIPE YOUR", White); c.Mid(18, "BOOTS", White, 2); c.Mid(37, "MANAGEMENT", Grey); break;
                case "tray": Tray(c, t, blink); break;
                case "pipe": Pipe(c, blink); break;
                case "duck": Label(c, "THE DUCK", "PRICELESS"); break;
                case "pick": Label(c, "OLD PICKAXE", "OWNER: RETIRED"); break;
                case "bonus": Label(c, "YOUR BONUS", "COMING SOON"); break;
                case "gem": Label(c, "TUESDAY", "ONE GOOD SHIFT"); break;
                case "bars": Label(c, "LOOSE CHANGE", "DO NOT TOUCH"); break;
                case "rent": Label(c, "YOUR SHARE", "$0.01"); break;
                case "wall": Wall(c, t, blink); break;
            }
        }
        // ---------- norma: szuflada na urobek i rura z gotowka ----------
        static void Tray(Canvas c, float t, bool blink)
        {
            var q = MineYourBusiness.Core.GameServices.Quota; c.Frame(0, 0, c.W, c.H, Dim); c.Text(8, 6, "ORE INTAKE", Grey);
            if (q != null && q.Open)
            {
                string sum = "$" + q.Earned, goal = "OF $" + q.Target; bool full = q.Earned >= q.Target; c.Text(8, 17, sum, full ? Gold : White, 2); c.Text(c.W - 8 - Canvas.Wide(goal), 24, goal, Grey);
                c.Frame(8, 35, c.W - 16, 7, Dim); c.Box(10, 37, (int)((c.W - 20) * Mathf.Clamp01(q.Earned / (float)Mathf.Max(1, q.Target))), 3, full ? Gold : White); string say = full ? "[E] PAY" : "DROP IT IN"; c.Text(c.W - 8 - Canvas.Wide(say), 6, say, blink ? full ? Gold : White : Dim); return;
            }
            if (q != null && q.Paid) { c.Text(8, 20, "PAID", Gold, 2); c.Text(8, 37, "NEXT $" + q.Target, Grey); return; }
            c.Text(8, 20, "CLOSED", Red, 2); string wait = q == null ? "WAIT" : q.DaysLeft == 1 ? "1 DAY" : q.DaysLeft + " DAYS"; c.Text(c.W - 8 - Canvas.Wide(wait), 6, wait, blink ? White : Dim); for (int i = 0; i < 3; i++) c.Box(c.W - 26 + i * 7, 26, 4, 4, (int)(t * 2) % 3 == i ? White : Dim);
        }
        static void Pipe(Canvas c, bool blink)
        {
            var q = MineYourBusiness.Core.GameServices.Quota; int change = q != null ? q.Change : 0; c.Frame(0, 0, c.W, c.H, Dim); c.Mid(6, "YOUR CHANGE", Grey); c.Mid(17, "$" + change, change > 0 ? Gold : Dim, 2); c.Mid(36, change > 0 ? "MIND YOUR HEAD" : "COMES OUT HERE", change > 0 && blink ? White : Grey);
        }
        static void Label(Canvas c, string a, string b) { c.Mid(6, a, White); c.Mid(19, b, Gold); }

        // ---------- wielki ekran ----------
        const float Page = 9;
        static void Wall(Canvas c, float t, bool blink)
        {
            int p = (int)(t / Page) % 3; float u = Mathf.Repeat(t, Page), w = c.W; c.Text(10, 8, "DEBT HOLE HOLDINGS", Grey); for (int i = 0; i < 3; i++) c.Box((int)w - 34 + i * 9, 10, 6, 3, i == p ? White : Dim); c.Box(10, 20, (int)w - 20, 1, Dim);
            if (p == 0)
            {
                // zysk rosnie, place stoja
                c.Text(10, 28, "PROFIT", Gold, 2); c.Text(10, 46, "WAGES", Grey); for (int i = 0; i < 5; i++) c.Box(90, 34 + i * 18, 154, 1, C(0x1C1F23)); float px = 0, py = 0; int n = (int)(Mathf.Clamp01(u / 2.4f) * 85); for (int i = 0; i <= n; i++) { float k = i / 85f, x = 90 + k * 154, y = 104 - 66 * k * k - 6 * Mathf.Sin(i * .5f) * k - 3 * Mathf.Sin(i * 1.7f); if (i > 0) { c.Line(px, py, x, y, Gold); c.Line(px, py + 1, x, y + 1, Gold); } if (i % 5 == 0) c.Box((int)x, (int)y + 3, 2, 106 - (int)y - 3, GoldD); px = x; py = y; }
                c.Box(90, 108, (int)(154 * Mathf.Clamp01(u / 2.4f)), 2, Grey); c.Text(10, 114, "UP 312%", Gold); c.Text(90, 114, "UP 0%", Grey);
            }
            else if (p == 1) { string[] s = { "YOUR TIME", "IS OUR", "MONEY." }; int left = (int)(u * 16); for (int i = 0; i < 3; i++) { int k = Mathf.Clamp(left, 0, s[i].Length); c.Text(20, 32 + i * 28, s[i].Substring(0, k), i == 2 ? Gold : White, 3); left -= s[i].Length; } }
            else
            {
                string[] a = { "MINERS HIRED", "MINERS LEFT", "MINERS WHO LEFT", "HELMETS REUSED" }, b = { "4812", "8", "4804", "4803" }; for (int i = 0; i < 4; i++) { if (u < i * .5f) break; int y = 32 + i * 19; c.Text(14, y, a[i], Grey); c.Text(c.W - 14 - Canvas.Wide(b[i], 2), y - 3, b[i], i == 1 ? Red : White, 2); c.Box(14, y + 13, c.W - 28, 1, C(0x1C1F23)); } if (blink) c.Mid(114, "SAFETY IS A FEELING", Gold);
            }
        }
    }
}
