using UnityEngine;

namespace MineYourBusiness.Core
{
    // The top right corner of the game, below the frame counter. In the cave it is the shift clock with a stroke that runs
    // out; in the lobby it says what the train is doing. The day of the quota is always there.
    public sealed class ShiftPage : TermPage
    {
        private const float Wide = 320, Tall = 50;

        // Set by the owner before every paint.
        public string Clock = "", Days = "", Line = "";
        // 0-1: how much of the shift is left. Below 0: no bar, Line is shown instead.
        public float Level = -1f;
        public TermTone Mood;

        public ShiftPage() : base("Shift box", TermTheme.Ice, 8, 8) { }

        public override Vector2 Slab => new(Wide, Tall);
        protected override void Draw() { }

        internal static Color Tint(TermTone tone) => tone == TermTone.Bad ? Sketch.Red : tone == TermTone.Warn ? Sketch.Amber : Sketch.White;

        public override void Carve()
        {
            float days = Sketch.Wide(Days, 11);
            Sketch.Text(new Rect(0, 0, Wide, 20), Days, 11, Sketch.Soft, TextAnchor.MiddleRight);
            // The last seconds blink.
            Sketch.Text(new Rect(0, 0, Wide - days - 16, 20), Clock, 15, Mood == TermTone.Bad && !Blink ? Sketch.Soft : Tint(Mood), TextAnchor.MiddleRight);
            if (Level >= 0f) Sketch.Meter(Mood == TermTone.Bad ? "line_red" : "line_amber", Wide - 230, 34, 230, 12, Level);
            else Sketch.Text(new Rect(0, 26, Wide, 18), Line, 11, Tint(Mood), TextAnchor.MiddleRight);
        }
    }

    // One line across the top of the game for a moment: the warning before the train leaves, or a problem the host
    // found with this machine's cave.
    public sealed class NoticePage : TermPage
    {
        private const float Wide = 640, Tall = 40;

        public string Text = "";
        public TermTone Mood = TermTone.Warn;

        public NoticePage() : base("Notice", TermTheme.Ice, 8, 8) { }

        public override Vector2 Slab => new(Wide, Tall);
        protected override void Draw() { }

        // Long lines are set in smaller letters.
        public override void Carve() => Sketch.Text(new Rect(0, 0, Wide, Tall), Text, Sketch.Fit(Text, 19, Wide),
            Blink || Mood == TermTone.Bad ? ShiftPage.Tint(Mood) : Sketch.White, TextAnchor.MiddleCenter);
    }
}
