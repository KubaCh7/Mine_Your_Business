using System;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The page of the crew terminal: host a game, join one by address, quit. It is laid out like the lift computer.
    // The page only draws and says what the player chose. ConnectMenu owns the connection and fills in the state.
    public sealed class ConnectPage : TermPage
    {
        public enum Link { Offline, Calling, Closing }

        public const int HostRow = 0, JoinRow = 1, CodeRow = 2, QuitRow = 3;

        // Set by the owner before every paint.
        public Link State;
        public string Error = "";
        // 0-1 while calling: how much of the waiting time is gone.
        public float Progress;
        public string Crew = "CREW 0/4";

        public readonly TermField Address = new TermField { Text = "127.0.0.1", Max = 15 };
        public Action Host, Join, Cancel, Quit;

        // The red line as it was last drawn, or null when there was none. Tests read it.
        public string ErrorShown { get; private set; }

        private static readonly string[][] Notices =
        {
            new[] { "HELMETS ARE NOT OPTIONAL.", "NEITHER IS THE QUOTA." },
            new[] { "THE TRAIN LEAVES ON TIME.", "WITH YOU OR WITHOUT YOU." },
            new[] { "KEEP YOUR VOICE DOWN.", "SOMETHING DOWN THERE LISTENS." },
            new[] { "BIG CRYSTALS NEED TWO MINERS.", "OR ONE VERY SLOW ONE." },
            new[] { "LOST AND FOUND IS EMPTY.", "SO IS THE FIRST AID KIT." },
            new[] { "MANAGEMENT VALUES YOUR WORK.", "IT SAYS SO ON THE POSTER." }
        };

        public ConnectPage() : base("Crew terminal", TermTheme.Ice)
        {
            Rows = 4;
            Exit = Back;
        }

        // While a call is running the page stays on JOIN GAME, like the lift keeps its floor while it moves.
        protected override bool CanSelect(int row)
        {
            return State == Link.Offline;
        }

        // Esc: stop a call, otherwise go to the QUIT row. Quitting itself always takes the button.
        private void Back()
        {
            if (State == Link.Calling) Cancel?.Invoke();
            else Select(QuitRow);
        }

        protected override void Draw()
        {
            bool calling = State == Link.Calling, busy = State != Link.Offline;
            Background();
            Header("DEBT HOLE CREW TERMINAL", calling ? "CONNECTING" : busy ? "CLOSING THE LINE" : "OFFLINE", Crew,
                busy ? TermTone.Warn : TermTone.Normal);
            ListRow(HostRow, "HOST GAME", "YOU RUN THE SHAFT");
            ListRow(JoinRow, "JOIN GAME", "BY ADDRESS", calling ? "CALLING" : null, calling ? TermTone.Warn : TermTone.Normal);
            ListRow(CodeRow, "JOIN BY CODE", "LONG DISTANCE", "SEALED", TermTone.Bad);
            ListRow(QuitRow, "QUIT", "END OF SHIFT");
            Board(calling);
            Notice();
            ErrorShown = ErrorLine();
            string hints = "W/S ROW    E GO    MOUSE CLICK";
            if (Row == HostRow)
            {
                Title("HOST GAME", "YOUR SHAFT, YOUR RULES");
                HostArt(Picture());
                Lines("OPEN THE LOBBY AND WAIT FOR THE CREW.", "", "CREW ........ 1 TO 4 MINERS", "BLAME ....... ALL YOURS");
                Message(ErrorShown);
                Button(busy ? "PLEASE WAIT" : "OPEN THE SHAFT", Host, busy ? TermButton.Off : TermButton.Ready);
            }
            else if (Row == JoinRow)
            {
                Title("JOIN GAME", "DIRECT LINE TO A HOST");
                JoinArt(Picture(calling ? TermTone.Warn : TermTone.Normal), calling);
                Field(Address, "HOST ADDRESS", !busy);
                C.Text(PaneX, 243, "SAME COMPUTER? KEEP 127.0.0.1", T.Ink);
                C.Text(PaneX, 254, "ANOTHER ONE? ASK THE HOST FOR THE NUMBER.", T.Mid);
                Message(ErrorShown);
                if (calling) Button("CALLING", Cancel, TermButton.Busy, Progress, Address.Text + "   ESC OR CLICK TO CANCEL");
                else if (busy) Button("PLEASE WAIT", null, TermButton.Off);
                else Button("CALL THE HOST", Join, Address.Text.Length > 0 ? TermButton.Ready : TermButton.Off);
                hints = calling ? "CALLING THE HOST" : "W/S ROW    0-9 AND . TYPE    BACKSPACE    CTRL+V PASTE    E CALL";
            }
            else if (Row == CodeRow)
            {
                Title("JOIN BY CODE", "LONG-DISTANCE LINE   SEALED", TermTone.Bad);
                SealedArt(Picture(TermTone.Bad));
                Lines("NO CABLE TO THE SURFACE YET.", "", "REASON ...... BUDGET", "DUE ......... SOON. PROBABLY.");
                Message(ErrorShown);
                Button("NO ACCESS", null, TermButton.Sealed);
            }
            else
            {
                Title("QUIT", "END OF SHIFT");
                QuitArt(Picture());
                Lines("CLIMB OUT. SEE THE SUN. REGRET IT.", "", "PAY ......... PENDING", "QUOTA ....... STILL HERE TOMORROW");
                Message(ErrorShown);
                Button("CLOCK OUT", Quit);
            }
            Footer(hints, calling ? "ESC CANCEL" : "ESC QUIT");
        }

        // The message of the connection in capitals, with a dry remark when there is room for one.
        private string ErrorLine()
        {
            if (string.IsNullOrEmpty(Error) || State != Link.Offline) return null;
            string line = "! " + Error.ToUpperInvariant();
            string low = Error.ToLowerInvariant();
            string remark = low.Contains("full") ? "FOUR MINERS IS THE LIMIT."
                : low.Contains("shift") ? "WAIT FOR THE TRAIN."
                : low.Contains("disconnected") ? "THE LINE WENT DEAD."
                : low.Contains("not connect") ? "NOBODY PICKED UP."
                : low.Contains("invalid") ? "LIKE 192.168.0.10"
                : low.Contains("start") ? "PORT IN USE?"
                : null;
            return remark != null && line.Length + 3 + remark.Length <= 45 ? line + "   " + remark : line;
        }

        // ---------- the switchboard between the list and the pane ----------

        private void Board(bool calling)
        {
            const int x0 = 214, wide = 84, y0 = 44, tall = 276;
            int bus = x0 + wide - 22, floor = y0 + tall - 34;
            Color32 live = calling ? T.Warn : T.Ink;
            C.Box(x0, y0, wide, tall, Hex(0x0B0E12));
            for (int y = y0 + 10; y < floor - 6; y += 14) C.Box(x0, y, wide, 1, Hex(0x12171C));
            for (int side = 0; side < 2; side++)
            {
                int x = side == 0 ? x0 - 4 : x0 + wide;
                C.Box(x, y0, 4, tall, T.Deep);
                for (int y = y0 + 7; y < y0 + tall; y += 18) C.Box(x + 1, y, 2, 2, T.Mid);
            }
            C.Box(x0 - 6, y0 + tall, wide + 12, 2, T.Ink);
            // The trunk, and the block it ends in: this shaft.
            int first = RowTop(HostRow) + 13;
            C.Box(bus, first, 1, floor - first, T.Dark);
            C.Box(x0 + 12, floor, wide - 24, 22, T.Deep);
            C.Frame(x0 + 12, floor, wide - 24, 22, calling && Blink ? T.Warn : T.Mid);
            C.Center(x0 + wide / 2, floor + 8, "DEBT HOLE", live);
            // How much is going on on the line: nearly nothing, until a call goes out.
            C.Text(x0 + 10, 224, "SIGNAL", T.Mid);
            for (int b = 0; b < 8; b++)
            {
                float level = calling ? .5f + .5f * Mathf.Sin(Now * 9f + b * 1.7f) : .14f + .1f * Mathf.Sin(Now * 1.3f + b * 2.1f);
                int high = 2 + (int)(level * 22f);
                C.Box(x0 + 10 + b * 6, 260 - high, 4, high, calling ? T.Warn : T.Mid);
            }
            C.Box(x0 + 10, 261, 46, 1, T.Dark);
            for (int i = 0; i < Rows; i++)
            {
                int y = RowTop(i) + 13, sx = x0 + 15;
                bool on = i == Row;
                C.Box(x0 - 13, y, 8, 1, on ? T.Pale : T.Mid);
                if (i == QuitRow)
                {
                    // Not a line but the power switch. It is thrown when QUIT is chosen.
                    C.Frame(sx - 7, y - 5, 16, 11, on ? T.Ink : T.Mid);
                    C.Box(on ? sx + 1 : sx - 5, y - 3, 6, 7, on ? (Blink ? T.Bad : Shade(T.Bad, .5f)) : T.Ink);
                    C.Text(sx + 13, y - 3, "POWER", on ? T.Ink : T.Mid);
                    continue;
                }
                if (i == CodeRow)
                {
                    C.Box(sx + 7, y, 14, 1, T.Dark);
                    C.Box(sx - 6, y - 8, 13, 17, Hex(0x4A3426));
                    C.Line(sx - 6, y - 8, sx + 6, y + 8, T.Bad);
                    C.Line(sx + 6, y - 8, sx - 6, y + 8, T.Bad);
                    continue;
                }
                C.Box(sx + 7, y, bus - sx - 7, 1, on ? live : T.Dark);
                if (on) C.Box(bus, y, 1, floor - y, live);
                C.Disc(sx + .5f, y + .5f, 6.5f, 6.5f, on ? live : T.Mid);
                C.Disc(sx + .5f, y + .5f, 4f, 4f, T.Back);
                if (!on) continue;
                C.Disc(sx + .5f, y + .5f, 2f, 2f, T.Pale);
                // Signals run along the wire and down the trunk.
                int across = bus - sx - 7, down = floor - y;
                for (int n = 0; n < 3; n++)
                {
                    float u = Mathf.Repeat(Now * (calling ? 1.5f : .45f) + n / 3f, 1f) * (across + down);
                    int px = u < across ? sx + 7 + (int)u : bus, py = u < across ? y : y + (int)(u - across);
                    C.Box(px - 1, py - 1, 3, 3, T.Pale);
                }
            }
        }

        // ---------- under the list: a notice that types itself, and the safety sign ----------

        private void Notice()
        {
            const int x = ListX, y = 206;
            C.Text(x, y, "NOTICE BOARD", T.Mid);
            C.Box(x, y + 10, ListW, 1, T.Dark);
            float turn = Now / 9f;
            string[] note = Notices[(int)turn % Notices.Length];
            int left = (int)((turn - Mathf.Floor(turn)) * 9f * 30f);
            for (int i = 0; i < note.Length && left > 0; i++)
            {
                int n = Mathf.Min(left, note[i].Length);
                C.Text(x, y + 18 + i * 12, note[i].Substring(0, n), i == 0 ? T.Ink : T.Mid);
                if (n < note[i].Length) C.Box(x + n * 6, y + 18 + i * 12, 5, 7, T.Ink);
                left -= note[i].Length;
            }
            C.Frame(x, 292, ListW, 22, T.Dark);
            C.Text(x + 8, 300, "DAYS WITHOUT INCIDENT", T.Mid);
            C.Box(x + ListW - 25, 295, 19, 16, Shade(T.Warn, .23f));
            C.Center(x + ListW - 15, 300, "0", T.Warn);
        }

        // ---------- pictures ----------

        private static Color32 Hex(int rgb, float k = 1f)
        {
            return TermTheme.Hex(rgb, k);
        }

        // The small miner of the lift page. x is the middle, y the floor, k the size.
        private void Miner(int x, int y, int k)
        {
            C.Box(x - 3 * k, y - 9 * k, 6 * k, 9 * k, T.Ink);
            C.Box(x - 3 * k, y - 14 * k, 6 * k, 5 * k, Hex(0xD9A070));
            C.Box(x - 4 * k, y - 16 * k, 8 * k, 3 * k, T.Warn);
            if (k < 2) return;
            C.Box(x - 2 * k, y - 12 * k, k, k, T.Back);
            C.Box(x + k, y - 12 * k, k, k, T.Back);
            C.Box(x - 1, y - 16 * k - 2, 2, 2, T.Pale);
        }

        // A free place: the outline of a miner who is not there yet.
        private void Outline(int x, int y, int k, Color32 c)
        {
            C.Frame(x - 3 * k, y - 9 * k, 6 * k, 9 * k, c);
            C.Frame(x - 3 * k, y - 14 * k, 6 * k, 5 * k + 1, c);
            C.Frame(x - 4 * k, y - 16 * k, 8 * k, 3 * k, c);
        }

        // Rings of a signal around a point, one more every moment. side: -1 left, 1 right, 0 both.
        private void Rings(int x, int y, Color32 c, int side)
        {
            int count = (int)(Now * 2.5f) % 4;
            for (int n = 0; n < count; n++)
            {
                float radius = 8 + n * 7;
                for (int a = -40; a <= 40; a += 4)
                {
                    float rad = a * Mathf.Deg2Rad;
                    int dx = Mathf.RoundToInt(Mathf.Cos(rad) * radius), dy = Mathf.RoundToInt(Mathf.Sin(rad) * radius);
                    if (side >= 0) C.Dot(x + dx, y - dy, c);
                    if (side <= 0) C.Dot(x - dx, y - dy, c);
                }
            }
        }

        // Stones in rows, the way the lift page draws rock.
        private void Rock(int x0, int y0, int w, int h)
        {
            C.Box(x0, y0, w, h, Hex(0x1C1712));
            for (int y = y0; y < y0 + h; y += 6)
                for (int x = x0 + (y - y0) / 6 % 2 * 7 - 4; x < x0 + w; x += 14)
                {
                    int from = Mathf.Max(x0, x), to = Mathf.Min(x0 + w, x + 9);
                    if (to > from) C.Box(from, y, to - from, Mathf.Min(4, y0 + h - y), (x * 7 + y * 13) % 11 < 2 ? T.Rust : Hex(0x2A231C));
                }
        }

        // A hanging lamp and, when it is on, its light down to the floor (every second pixel, so the wall shows through).
        private void Lamp(int x, int top, int y, int floor, bool on)
        {
            C.Box(x, top, 1, y - top, Hex(0x3A3029));
            if (on)
                for (int j = y + 4; j < floor; j++)
                {
                    int half = 5 + (j - y) * 2 / 5;
                    for (int i = x - half; i <= x + half; i++)
                        if ((i + j) % 2 == 0) C.Dot(i, j, Hex(0xFFA83C, .34f));
                }
            C.Box(x - 6, y, 13, 4, on ? T.Mid : T.Dark);
            C.Box(x - 3, y + 4, 7, 2, on ? T.Warn : Hex(0x3A2608));
        }

        // The lobby with its four places. One is yours, three are waiting.
        private void HostArt(RectInt r)
        {
            C.Clip(r.x, r.y, r.width, r.height);
            int ground = r.y + 100;
            for (int i = 0; i < 9; i++)
            {
                int x = r.x + 6 + i * 31;
                C.Box(x, ground - 52, 27, 52, Hex(0x14110E));
                C.Box(x + 3, ground - 47, 21, 2, Hex(0x221C16));
                C.Box(x + 12, ground - 30, 3, 6, Hex(0x221C16));
            }
            C.Box(r.x, ground, r.width, r.yMax - ground, Hex(0x241D17));
            C.Box(r.x, ground, r.width, 1, Hex(0x3A3029));
            for (int i = 0; i < 4; i++)
            {
                int x = r.x + 104 + i * 44;
                // The lamps over the free places come on one after another, as if somebody was expected.
                bool lit = i == 0 || (int)(Now * .6f) % 4 == i;
                Lamp(x, r.y, r.y + 26, ground, lit);
                C.Box(x - 13, ground + 5, 26, 2, i == 0 ? T.Warn : Hex(0x4A3A2C));
                if (i == 0) Miner(x, ground, 2);
                else Outline(x, ground, 2, lit ? T.Mid : T.Dark);
            }
            // The mast that tells the crew where you are.
            int mast = r.x + 40, tip = ground - 74;
            C.Box(mast, tip, 2, 74, T.Mid);
            C.Line(mast - 12, ground, mast, ground - 34, T.Dark);
            C.Line(mast + 13, ground, mast + 1, ground - 34, T.Dark);
            C.Box(mast - 5, tip + 14, 12, 1, T.Mid);
            C.Disc(mast + 1, tip - 1, 2.5f, 2.5f, Blink ? T.Bad : Hex(0x501A10));
            Rings(mast + 1, tip - 1, T.Ink, 0);
            C.Text(r.xMax - 10 - TermCanvas.Wide("OPEN", 2), r.y + 9, "OPEN", (int)(Now * 3f) % 7 == 0 ? T.Rust : T.Warn, 2);
            C.Clip();
        }

        // A direct line: two miners, two cans and a string across the gap.
        private void JoinArt(RectInt r, bool calling)
        {
            C.Clip(r.x, r.y, r.width, r.height);
            int near = r.y + 96, far = r.y + 70;
            // The roof of the cave.
            for (int i = 0; i < 9; i++)
            {
                int x = r.x + 10 + i * 33 + i * i % 5 * 3, wide = 12 + i * 7 % 10, deep = 8 + i * 11 % 17;
                for (int j = 0; j < deep; j++)
                {
                    int half = wide * (deep - j) / (2 * deep);
                    C.Box(x - half, r.y + j, half * 2 + 1, 1, j % 3 == 2 ? Hex(0x2A231C) : Hex(0x1C1712));
                }
            }
            Rock(r.x, near, 112, r.yMax - near);
            C.Box(r.x, near, 112, 1, Hex(0x3A3029));
            Rock(r.xMax - 92, far, 92, r.yMax - far);
            C.Box(r.xMax - 92, far, 92, 1, Hex(0x3A3029));
            int ax = r.x + 54, bx = r.xMax - 44;
            Miner(ax, near, 2);
            Miner(bx, far, 1);
            // The cans: yours at your ear, the host's far away.
            Color32 tin = Hex(0x5C6B78);
            int canY = near - 25, hostY = far - 13;
            C.Box(ax + 9, canY - 5, 15, 11, tin);
            C.Box(ax + 8, canY - 6, 2, 13, T.Ink);
            C.Box(ax + 14, canY - 5, 1, 11, Hex(0x3C4852));
            C.Box(ax + 19, canY - 5, 1, 11, Hex(0x3C4852));
            C.Box(bx - 12, hostY - 3, 8, 6, tin);
            C.Box(bx - 5, hostY - 4, 1, 8, T.Ink);
            float fromX = ax + 24, toX = bx - 13;
            float lastX = fromX, lastY = canY;
            for (int i = 1; i <= 48; i++)
            {
                float u = i / 48f, x = Mathf.Lerp(fromX, toX, u), y = Mathf.Lerp(canY, hostY, u) + 80f * u * (1f - u);
                C.Line(lastX, lastY, x, y, Hex(0x8A7860));
                lastX = x;
                lastY = y;
            }
            int signals = calling ? 4 : 2;
            for (int n = 0; n < signals; n++)
            {
                float u = Mathf.Repeat(Now * (calling ? .9f : .22f) + n / (float)signals, 1f);
                int x = Mathf.RoundToInt(Mathf.Lerp(fromX, toX, u)), y = Mathf.RoundToInt(Mathf.Lerp(canY, hostY, u) + 80f * u * (1f - u));
                C.Box(x - 1, y - 1, 3, 3, calling ? T.Warn : T.Pale);
            }
            if (calling) Rings(ax - 12, canY, T.Warn, -1);
            C.Center(ax, near + 6, "YOU", T.Mid);
            C.Center(bx, far + 6, "HOST", calling && !Blink ? T.Warn : T.Mid);
            C.Clip();
        }

        // Boarded up, like the sealed floors of the lift. The cable to the surface is still on its drum.
        private void SealedArt(RectInt r)
        {
            C.Clip(r.x, r.y, r.width, r.height);
            int m = r.x + r.width / 2, floor = r.y + 106;
            C.Box(r.x, floor, r.width, r.yMax - floor, Hex(0x14110E));
            C.Box(m - 48, r.y + 14, 96, 100, Hex(0x2A2019));
            for (int i = 0; i < 2; i++)
            {
                C.Box(m - 42 + i * 43, r.y + 20, 41, 94, Hex(0x4A3426));
                C.Frame(m - 42 + i * 43, r.y + 20, 41, 94, Hex(0x2A1C12));
            }
            for (int i = 0; i < 3; i++)
            {
                C.Line(m - 50, r.y + 38 + i * 26, m + 50, r.y + 28 + i * 26, Hex(0x6A5A48));
                C.Line(m - 50, r.y + 39 + i * 26, m + 50, r.y + 29 + i * 26, Hex(0x8A7860));
            }
            C.Disc(m, r.y + 7, 4f, 3f, Mathf.Repeat(Now, 1.4f) < .7f ? T.Bad : Hex(0x501A10));
            // The drum, never unrolled.
            int dx = r.xMax - 62, dy = floor - 27;
            C.Box(dx - 18, dy - 17, 37, 35, Hex(0x3A4652));
            for (int j = dy - 14; j < dy + 18; j += 4) C.Box(dx - 18, j, 37, 1, Hex(0x586878));
            C.Box(dx - 24, dy - 26, 6, 53, Hex(0x4A3426));
            C.Box(dx + 19, dy - 26, 6, 53, Hex(0x4A3426));
            C.Frame(dx - 24, dy - 26, 6, 53, Hex(0x2A1C12));
            C.Frame(dx + 19, dy - 26, 6, 53, Hex(0x2A1C12));
            C.Box(dx - 44, floor - 2, 22, 2, Hex(0x586878));
            C.Box(dx - 46, floor - 4, 3, 2, Hex(0x586878));
            // The notice somebody left.
            int sx = r.x + 16, sy = r.y + 36;
            C.Box(sx, sy, 68, 36, Hex(0x14110E));
            C.Frame(sx, sy, 68, 36, T.Mid);
            C.Center(sx + 34, sy + 7, "LINE 2", T.Mid);
            C.Center(sx + 34, sy + 20, "NO CABLE", Blink ? T.Bad : Shade(T.Bad, .5f));
            C.Clip();
        }

        // The way up: a ladder, daylight, and a miner who has had enough.
        private void QuitArt(RectInt r)
        {
            C.Clip(r.x, r.y, r.width, r.height);
            int m = r.x + r.width / 2, half = 36;
            C.Box(m - half, r.y, half * 2, r.height, Hex(0x040506));
            Rock(r.x, r.y, m - half - r.x, r.height);
            Rock(m + half, r.y, r.xMax - m - half, r.height);
            C.Box(m - half, r.y, half * 2, 5, T.Pale);
            for (int i = 0; i < 7; i++) C.Box(m - half + i * 4, r.y + 5 + i * 8, half * 2 - i * 8, 8, Hex(0xF6F8FA, .30f - i * .04f));
            C.Box(m - 10, r.y + 5, 2, r.height, Hex(0x6A5A48));
            C.Box(m + 8, r.y + 5, 2, r.height, Hex(0x6A5A48));
            for (int y = r.y + 9; y < r.yMax; y += 8) C.Box(m - 8, y, 16, 1, Hex(0x8A7860));
            int climb = (int)Mathf.Lerp(r.yMax + 34, r.y - 2, Mathf.Repeat(Now * .11f, 1f));
            Miner(m, climb - climb % 4, 2);
            int sx = r.xMax - 78, sy = r.y + 38;
            C.Box(sx, sy, 58, 26, Hex(0x14110E));
            C.Frame(sx, sy, 58, 26, T.Warn);
            C.Text(sx + 8, sy + 10, "EXIT", T.Warn);
            int ay = sy + 8 + (Blink ? 0 : 2);
            for (int a = 0; a < 5; a++)
            {
                C.Box(sx + 44 - a * 2 - 1, ay + a, 3, 2, T.Warn);
                C.Box(sx + 44 + a * 2 - 1, ay + a, 3, 2, T.Warn);
            }
            C.Clip();
        }
    }
}
