using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The three tool slots at the bottom of the window, one stone each: the key and the tool behind it. The slot in use
    // is gold. Beside them, a little apart, what the left hand holds.
    internal sealed class SlotBar : TermPage
    {
        private const float Cell = 172, Gap = 10, Tall = 56, Apart = 28;
        internal const int Longest = 10;

        internal readonly string[] Names = new string[PlayerCarry.SlotCount];
        internal readonly string[] Keys = { "1", "2", "3" };
        internal string Left, LeftKey = "F";
        internal int Active;

        internal SlotBar() : base("Tool slots", TermTheme.Ice, 8, 8) { }

        public override Vector2 Slab => new(PlayerCarry.SlotCount * (Cell + Gap) - Gap + Apart + Cell, Tall);
        protected override void Draw() { }

        public override void Carve()
        {
            for (int i = 0; i < Names.Length; i++) Box(i * (Cell + Gap), Keys[i], Names[i], i == Active);
            Box(Names.Length * (Cell + Gap) - Gap + Apart, LeftKey, Left, Left != null);
        }

        private static void Box(float x, string button, string text, bool on)
        {
            Stone.Slab(new Rect(x, 0, Cell, Tall), on ? "slab_gold" : "slab_dark");
            Stone.Text(new Rect(x + 18, 0, 26, Tall), button, 22, on ? Stone.Ink : Stone.Cream, true, edge: !on);
            // A long name gets smaller letters instead of leaving its stone.
            int size = 20;
            while (text != null && size > 13 && Stone.Wide(text, size) > Cell - 62) size--;
            Stone.Text(new Rect(x + 48, 0, Cell - 62, Tall), text ?? "-", size, on ? Stone.Ink : text == null ? Stone.Soft : Stone.Cream, edge: !on);
        }
    }
}
