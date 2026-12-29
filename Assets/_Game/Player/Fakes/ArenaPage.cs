using System;
using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player.Fakes
{
    // The start page of the test arena (Test_Antek), in the look of the crew terminal: host or join on this
    // computer, and the keys of the arena. FakeNetworkManager owns it.
    internal sealed class ArenaPage : TermPage
    {
        internal const int HostRow = 0, SpiderRow = 1, GnomeRow = 2, HuntRow = 3, JoinRow = 4;

        // Set by the owner before every paint.
        internal bool Waiting;
        internal string Error;
        internal Action Host, Spiders, Gnomes, Hunt, Join, Cancel;

        private static readonly string[] KeyList =
        {
            "WASD ........ WALK, SHIFT TO RUN",
            "SPACE ....... JUMP, CTRL TO CROUCH",
            "LMB ......... MINE OR HOLD",
            "E ........... PICK UP / DROP ORE",
            "X ........... HOLD TO PULL OUT A FANG",
            "M ........... MONSTER MICROPHONE, N TO SWITCH",
            "J ........... NOISE ON THE PLATFORMS (HOST)",
            "K ........... A VOICE AT THE PLAYER (HOST)"
        };

        internal ArenaPage() : base("Test arena", TermTheme.Ice)
        {
            Rows = 5;
            Exit = () =>
            {
                if (Waiting) Cancel?.Invoke();
            };
        }

        protected override bool CanSelect(int row)
        {
            return !Waiting;
        }

        protected override void Draw()
        {
            Background();
            Header("TEST ARENA", Waiting ? "CONNECTING" : "OFFLINE", "ACOUSTICS", Waiting ? TermTone.Warn : TermTone.Normal);
            ListRow(HostRow, "HOST", "ALONE OR WITH FRIENDS", "H");
            ListRow(SpiderRow, "SPIDER PITS", "PITS IN PLACE OF THE MONSTER", "P");
            ListRow(GnomeRow, "MUSHROOM GNOMES", "DO NOT STEP ON THEM", "G");
            ListRow(HuntRow, "SKINWALKER", "TRIAL OF A PROTOTYPE", "F6");
            ListRow(JoinRow, "JOIN", "FROM A SECOND WINDOW", "C");

            int keys = RowTop(Rows) + 1;
            C.Text(ListX, keys, "KEYS IN THE ARENA", T.Mid);
            C.Box(ListX, keys + 10, 284, 1, T.Dark);
            for (int i = 0; i < KeyList.Length; i++)
            {
                int cut = KeyList[i].IndexOf(' ');
                C.Text(ListX, keys + 16 + i * 11, KeyList[i], T.Mid);
                C.Text(ListX, keys + 16 + i * 11, KeyList[i].Substring(0, cut), T.Ink);
            }

            bool host = Row != JoinRow, pits = Row == SpiderRow, gnomes = Row == GnomeRow, hunt = Row == HuntRow;
            Title(pits ? "SPIDERS" : gnomes ? "GNOMES" : hunt ? "SKINWALKER" : host ? "HOST" : "JOIN", host ? "PLAY ALONE OR START A SESSION" : "JOIN FROM A SECOND WINDOW");
            Art(Picture(Waiting ? TermTone.Warn : TermTone.Normal), host ? 1 : 2);
            if (pits) Lines("THREE OR FOUR PITS. LOOK DOWN.", "", "PORT ........ 7777", "REACH ....... THIS COMPUTER ONLY");
            else if (gnomes) Lines("HARM ONE AND THE WHOLE RING HUNTS YOU.", "", "PORT ........ 7777", "REACH ....... THIS COMPUTER ONLY");
            else if (hunt) Lines("IT HIDES, WATCHES AND CALLS.", "", "PORT ........ 7777", "REACH ....... THIS COMPUTER ONLY");
            else if (host) Lines("YOU, A MONSTER AND A LOT OF NOISE.", "", "PORT ........ 7777", "REACH ....... THIS COMPUTER ONLY");
            else Lines("THE HOST MUST BE RUNNING FIRST.", "", "ADDRESS ..... 127.0.0.1", "PORT ........ 7777");
            Message(string.IsNullOrEmpty(Error) || Waiting ? null : "! " + Error.ToUpperInvariant());
            if (Waiting) Button("CONNECTING", Cancel, TermButton.Busy, Mathf.Repeat(Now * .5f, 1f), "ESC OR CLICK TO CANCEL");
            else Button(host ? "START THE ARENA" : "JOIN THE ARENA", pits ? Spiders : gnomes ? Gnomes : hunt ? Hunt : host ? Host : Join);
            Footer("W/S ROW    E GO    H HOST    P PITS    G GNOMES    F6 HUNT    C JOIN", Waiting ? "ESC CANCEL" : null);
        }

        // The arena in one picture: miners make noise, something in the dark listens.
        private void Art(RectInt r, int miners)
        {
            C.Clip(r.x, r.y, r.width, r.height);
            int ground = r.y + 100;
            C.Box(r.x, ground, r.width, r.yMax - ground, TermTheme.Hex(0x241D17));
            C.Box(r.x, ground, r.width, 1, TermTheme.Hex(0x3A3029));
            for (int i = 0; i < 8; i++) C.Box(r.x + 10 + i * 36, ground + 6, 20, 1, TermTheme.Hex(0x3A3029));
            // How far the last ring has come decides whether the thing has heard it.
            int rings = (int)(Now * 2.5f) % 4;
            bool heard = rings == 3;
            for (int m = 0; m < miners; m++)
            {
                int x = r.x + 46 + m * 40;
                C.Box(x - 6, ground - 18, 12, 18, T.Ink);
                C.Box(x - 6, ground - 28, 12, 10, TermTheme.Hex(0xD9A070));
                C.Box(x - 8, ground - 32, 16, 6, T.Warn);
                C.Box(x - 4, ground - 24, 2, 2, T.Back);
                C.Box(x + 2, ground - 24, 2, 2, T.Back);
            }
            int mouth = r.x + 46 + (miners - 1) * 40 + 12;
            for (int n = 0; n < rings; n++)
            {
                float radius = 10 + n * 9;
                for (int a = -38; a <= 38; a += 4)
                {
                    float rad = a * Mathf.Deg2Rad;
                    C.Dot(mouth + Mathf.RoundToInt(Mathf.Cos(rad) * radius), ground - 22 - Mathf.RoundToInt(Mathf.Sin(rad) * radius), T.Ink);
                }
            }
            // The listener: a shape in the dark with two eyes.
            int mx = r.xMax - 62;
            Color32 hide = TermTheme.Hex(0x14110E);
            C.Disc(mx, ground - 8, 50, 44, hide);
            C.Disc(mx - 30, ground - 4, 26, 20, hide);
            C.Disc(mx + 34, ground - 2, 22, 18, hide);
            for (int i = 0; i < 5; i++) C.Line(mx - 30 + i * 14, ground - 46 + Mathf.Abs(i - 2) * 6, mx - 34 + i * 16, ground - 60 + Mathf.Abs(i - 2) * 8, hide);
            int open = heard ? 5 : Mathf.Repeat(Now, 3.1f) < .15f ? 1 : 3;
            C.Box(mx - 18, ground - 34 - open / 2, 7, open, T.Bad);
            C.Box(mx + 6, ground - 34 - open / 2, 7, open, T.Bad);
            if (heard) C.Text(mx - 5, ground - 76, "!", T.Bad, 2);
            C.Box(r.x, ground, r.width, 1, TermTheme.Hex(0x3A3029));
            C.Clip();
        }
    }

    // The small microphone panel of the test arena, in the bottom right corner. One or two lines and a level meter.
    internal sealed class MicPage : TermPage
    {
        internal string Line = "", Second;
        // Below 0: no meter.
        internal float Level = -1f;

        internal MicPage(int w, int h) : base("Microphone panel", TermTheme.Ice, w, h) { }

        protected override void Draw()
        {
            Background();
            C.Frame(0, 0, W, H, T.Mid);
            C.Text(6, 5, Line, T.Ink);
            if (Second != null) C.Text(6, 16, Second, T.Mid);
            if (Level >= 0f) BarAt(6, H - 12, W - 12, 7, Level, Level > .8f ? TermTone.Bad : Level > .5f ? TermTone.Warn : TermTone.Normal);
        }
    }

    // The mining stopwatch of the test arena, top centre: the amber part of the ring is the time that is left.
    internal sealed class TimerPage : TermPage
    {
        internal string Label = "00:00";
        internal float Left = 1f;

        internal TimerPage() : base("Mining timer", TermTheme.Ice, 54, 17) { }

        protected override void Draw()
        {
            C.Clear(T.Back);
            C.Frame(0, 0, W, H, T.Mid);
            const float cx = 9.5f, cy = 9.5f;
            C.Box(8, 1, 3, 2, T.Warn);
            for (int a = 0; a < 360; a += 6)
            {
                float rad = a * Mathf.Deg2Rad;
                C.Dot((int)(cx + Mathf.Sin(rad) * 5.6f), (int)(cy - Mathf.Cos(rad) * 5.6f), a / 360f >= 1f - Left ? T.Warn : T.Dark);
            }
            float hand = (1f - Left) * 2f * Mathf.PI;
            C.Line(cx - .5f, cy - .5f, cx - .5f + Mathf.Sin(hand) * 4f, cy - .5f - Mathf.Cos(hand) * 4f, T.Pale);
            C.Text(20, 5, Label, T.Pale);
        }
    }
}
