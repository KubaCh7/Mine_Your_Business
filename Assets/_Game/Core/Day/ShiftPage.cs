using UnityEngine;

namespace MineYourBusiness.Core
{
    // The top right corner of the game: a stone, or thin letters below the frame counter. In the
    // cave it is the shift clock with a bar that runs out; in the lobby it says what the train is doing. The day of the
    // quota is always there.
    public sealed class ShiftPage : TermPage
    {
        private const float Wide = 300, Tall = 72, ThinWide = 320;

        // Set by the owner before every paint.
        public string Clock = "", Days = "", Line = "";
        // 0-1: how much of the shift is left. Below 0: no bar, Line is shown instead.
        public float Level = -1f;
        public TermTone Mood;

        public ShiftPage() : base("Shift box", TermTheme.Ice, 8, 8) { }

        public override Vector2 Slab => Hud.Thin ? new(ThinWide, 50) : new(Wide, Tall);
        protected override void Draw() { }

        internal static Color Tint(TermTone tone) => tone == TermTone.Bad ? Sketch.Red : tone == TermTone.Warn ? Sketch.Amber : Sketch.White;

        public override void Carve()
        {
            if (Hud.Thin)
            {
                Strokes();
                return;
            }
            Stone.Slab(new Rect(0, 0, Wide, Tall));
            // The last seconds blink.
            Stone.Text(new Rect(24, 9, 190, 28), Clock, 21, Mood == TermTone.Bad && !Blink ? Stone.Soft : Stone.Mood(Mood, Stone.Cream), true);
            Stone.Text(new Rect(24, 9, Wide - 48, 28), Days, 19, Stone.Soft, anchor: TextAnchor.MiddleRight);
            if (Level >= 0f) Stone.Meter(new Rect(24, 46, Wide - 48, 8), Level, Mood == TermTone.Bad ? Stone.Red : Stone.Amber);
            else Stone.Text(new Rect(24, 37, Wide - 48, 24), Line, 19, Stone.Mood(Mood, Stone.Cream));
        }

        private void Strokes()
        {
            float days = Sketch.Wide(Days, 11);
            Sketch.Text(new Rect(0, 0, ThinWide, 20), Days, 11, Sketch.Soft, TextAnchor.MiddleRight);
            // The last seconds blink.
            Sketch.Text(new Rect(0, 0, ThinWide - days - 16, 20), Clock, 15, Mood == TermTone.Bad && !Blink ? Sketch.Soft : Tint(Mood), TextAnchor.MiddleRight);
            if (Level >= 0f) Sketch.Meter(Mood == TermTone.Bad ? "line_red" : "line_amber", ThinWide - 230, 34, 230, 12, Level);
            else Sketch.Text(new Rect(0, 26, ThinWide, 18), Line, 11, Tint(Mood), TextAnchor.MiddleRight);
        }
    }

    // One line across the top of the game for a moment: the warning before the train leaves, or a problem the host
    // found with this machine's cave.
    public sealed class NoticePage : TermPage
    {
        private const float Wide = 640, Tall = 58;

        public string Text = "";
        public TermTone Mood = TermTone.Warn;

        public NoticePage() : base("Notice", TermTheme.Ice, 8, 8) { }

        public override Vector2 Slab => new(Wide, Tall);
        protected override void Draw() { }

        public override void Carve()
        {
            if (Hud.Thin)
            {
                Sketch.Text(new Rect(0, 0, Wide, Tall), Text, Sketch.Fit(Text, 19, Wide), Blink || Mood == TermTone.Bad ? ShiftPage.Tint(Mood) : Sketch.White, TextAnchor.MiddleCenter);
                return;
            }
            Stone.Slab(new Rect(0, 0, Wide, Tall));
            // Long lines are set in smaller letters.
            int size = 26;
            while (size > 13 && Stone.Wide(Text, size, true) > Wide - 60) size--;
            Stone.Text(new Rect(30, 0, Wide - 60, Tall), Text, size, Blink || Mood == TermTone.Bad ? Stone.Mood(Mood, Stone.Cream) : Stone.Cream, true, TextAnchor.MiddleCenter);
        }
    }
}
