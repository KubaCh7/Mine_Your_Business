using MineYourBusiness.Core;

namespace MineYourBusiness.Player
{
    // The three tool slots at the bottom of the window, a panel of the terminal kit: the key and the tool behind it.
    // Beside them, a little apart, what the left hand holds.
    internal sealed class SlotBar : TermPage
    {
        private const int Cell = 66, Gap = 3, Tall = 21, LeftCell = 84, Apart = 9;
        internal const int Longest = 10;

        internal readonly string[] Names = new string[PlayerCarry.SlotCount];
        internal readonly string[] Keys = { "1", "2", "3" };
        internal string Left, LeftKey = "F";
        internal int Active;

        internal SlotBar() : base("Tool slots", TermTheme.Ice, PlayerCarry.SlotCount * (Cell + Gap) - Gap + Apart + LeftCell, Tall) { }

        protected override void Draw()
        {
            C.Clear(T.Back);
            for (int i = 0; i < Names.Length; i++) Box(i * (Cell + Gap), Cell, Keys[i], Names[i], i == Active);
            Box(Names.Length * (Cell + Gap) - Gap + Apart, LeftCell, LeftKey, Left, Left != null);
        }

        private void Box(int x, int wide, string button, string text, bool on)
        {
            C.Box(x, 0, wide, Tall, on ? T.Dark : T.Back);
            C.Frame(x, 0, wide, Tall, on ? T.Warn : T.Dark);
            C.Box(x + 3, 3, 11, Tall - 6, on ? T.Warn : T.Dark);
            C.Text(x + 6, 7, button, on ? T.Back : T.Ink);
            C.Text(x + 18, 7, text ?? "-", on ? T.Pale : text == null ? T.Mid : T.Ink);
        }
    }
}
