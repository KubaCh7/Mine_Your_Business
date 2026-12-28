using MineYourBusiness.Core;

namespace MineYourBusiness.Player
{
    // The small boxes in the bottom left corner of the game (health, stamina), as panels of the terminal kit:
    // one line of text and, for stamina, a meter.
    internal sealed class StatPage : TermPage
    {
        internal const int Wide = 96, Left = 11;

        internal string Text = "";
        // 0-1. Below 0: no meter.
        internal float Level = -1f;
        internal TermTone BarTone;

        internal StatPage(string name, int height) : base(name, TermTheme.Ice, Wide, height) { }

        protected override void Draw()
        {
            C.Clear(T.Back);
            C.Frame(0, 0, W, H, T.Dark);
            C.Text(6, 3, Text, T.Ink);
            if (Level >= 0f) BarAt(5, H - 9, W - 10, 6, Level, BarTone);
        }
    }
}
