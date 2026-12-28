namespace MineYourBusiness.Core
{
    // The small box in the top right corner of the game, a panel of the terminal kit. In the cave it is the shift
    // clock with a bar that runs out; in the lobby it says what the train is doing. The day of the quota is always there.
    public sealed class ShiftPage : TermPage
    {
        public const int Wide = 126, Tall = 26;

        // Set by the owner before every paint.
        public string Clock = "", Days = "", Line = "";
        // 0-1: how much of the shift is left. Below 0: no bar, Line is shown instead.
        public float Level = -1f;
        public TermTone Mood;

        public ShiftPage() : base("Shift box", TermTheme.Ice, Wide, Tall) { }

        protected override void Draw()
        {
            C.Clear(T.Back);
            C.Frame(0, 0, W, H, Mood == TermTone.Normal ? T.Dark : Tone(Mood, T.Dark));
            // The last seconds blink.
            C.Text(6, 4, Clock, Mood == TermTone.Bad && !Blink ? T.Mid : Tone(Mood, T.Pale));
            C.Right(W - 6, 4, Days, T.Mid);
            if (Level >= 0f) BarAt(5, 15, W - 10, 6, Level, Mood);
            else C.Text(6, 15, Line, T.Ink);
        }
    }

    // One line across the top of the game for a moment: the warning before the train leaves, or a problem the host
    // found with this machine's cave.
    public sealed class NoticePage : TermPage
    {
        public const int Wide = 260, Tall = 22;

        public string Text = "";
        public TermTone Mood = TermTone.Warn;

        public NoticePage() : base("Notice", TermTheme.Ice, Wide, Tall) { }

        protected override void Draw()
        {
            var ink = Tone(Mood, T.Pale);
            C.Clear(T.Back);
            C.Frame(0, 0, W, H, ink);
            C.Box(0, 0, 3, H, ink);
            C.Box(W - 3, 0, 3, H, ink);
            // Long lines are set in the small size.
            int size = TermCanvas.Wide(Text, 2) <= W - 16 ? 2 : 1;
            C.Center(W / 2, size == 2 ? 4 : 8, Text, Blink || Mood == TermTone.Bad ? ink : T.Pale, size);
        }
    }
}
