using MineYourBusiness.Core;

namespace MineYourBusiness.Player
{
    // The three tool slots at the bottom of the window, a panel of the terminal kit: the key and the tool behind it.
    internal sealed class SlotBar : TermPage
    {
        private const int Cell = 66, Gap = 3, Tall = 21;

        internal readonly string[] Names = new string[PlayerCarry.SlotCount];
        internal readonly string[] Keys = { "1", "2", "3" };
        internal int Active;

        internal SlotBar() : base("Tool slots", TermTheme.Ice, PlayerCarry.SlotCount * (Cell + Gap) - Gap, Tall) { }

        protected override void Draw()
        {
            C.Clear(T.Back);
            for (int i = 0; i < Names.Length; i++)
            {
                int x = i * (Cell + Gap);
                bool on = i == Active;
                C.Box(x, 0, Cell, Tall, on ? T.Dark : T.Back);
                C.Frame(x, 0, Cell, Tall, on ? T.Warn : T.Dark);
                C.Box(x + 3, 3, 11, Tall - 6, on ? T.Warn : T.Dark);
                C.Text(x + 6, 7, Keys[i], on ? T.Back : T.Ink);
                C.Text(x + 18, 7, Names[i] ?? "-", on ? T.Pale : Names[i] == null ? T.Mid : T.Ink);
            }
        }
    }
}
