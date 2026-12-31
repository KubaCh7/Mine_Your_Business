using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The bar in the bottom left corner with the cross and the number (health), and the long stroke above the slots
    // (stamina, air). A wounded miner has a red cross.
    internal sealed class StatPage : TermPage
    {
        internal const float Wide = 330, Tall = 36, Long = 344;

        internal string Text = "";
        // 0-1.
        internal float Level = 1f;
        internal TermTone BarTone;
        internal bool Hurt;
        private readonly bool health;

        internal StatPage(string name, bool health) : base(name, TermTheme.Ice, 8, 8) => this.health = health;

        // Where they stand, in the page pixels of TermScreen.
        internal const int Left = 13, Below = 13, LongBelow = 54;
        public override Vector2 Slab => health ? new(Wide, Tall) : new(Long, 34);
        protected override void Draw() { }

        public override void Carve()
        {
            if (health)
            {
                Sketch.Picture(Hurt ? "cross_red" : "cross", new Rect(0, 1, 34, 34));
                Sketch.Meter("health", 38, 18, 196, 16, Level);
                Sketch.Text(new Rect(244, 0, 90, Tall), Text, 15, Level < .3f ? Sketch.Red : Sketch.White);
                return;
            }
            Sketch.Text(new Rect(0, 0, Long, 13), Text, 10, BarTone == TermTone.Bad ? Sketch.Red : Sketch.White, TextAnchor.MiddleCenter);
            Sketch.Meter(BarTone == TermTone.Bad ? "line_red" : "line", 0, 26, Long, 14, Level);
        }
    }
}
