using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Health and stamina. Stone: two stones in the bottom left corner with a name, its number and a meter.
    // Thin: a bar with a cross and the number there, and a long stroke above the slots. A wounded miner has a red cross.
    internal sealed class StatPage : TermPage
    {
        internal const float Wide = 270;
        private const float Tall = 58, ThinWide = 330, ThinTall = 36, Long = 344;

        // Stone: the last word is the number and stands on the right.
        internal string Text = "";
        // 0-1.
        internal float Level = 1f;
        internal TermTone BarTone;
        internal bool Hurt;
        private readonly bool health;

        internal StatPage(string name, bool health) : base(name, TermTheme.Ice, 8, 8) => this.health = health;

        // Puts the panel where it belongs in the look of the moment.
        internal void Settle(TermScreen screen)
        {
            if (!Hud.Thin) screen.Move(TextAnchor.LowerLeft, 11, health ? 36 : 10);
            else if (health) screen.Move(TextAnchor.LowerLeft, 13, 13);
            else screen.Move(TextAnchor.LowerCenter, 0, 54);
        }

        public override Vector2 Slab => !Hud.Thin ? new(Wide, Tall) : health ? new(ThinWide, ThinTall) : new(Long, 34);
        protected override void Draw() { }

        public override void Carve()
        {
            if (Hud.Thin)
            {
                Strokes();
                return;
            }
            Stone.Slab(new Rect(0, 0, Wide, Tall));
            int cut = Text.LastIndexOf(' ');
            var line = new Rect(24, 6, Wide - 48, 28);
            Stone.Text(line, cut < 0 ? Text : Text[..cut], 19, Stone.Cream);
            if (cut >= 0) Stone.Text(line, Text[(cut + 1)..], 19, Stone.Cream, anchor: TextAnchor.MiddleRight);
            if (Level >= 0f) Stone.Meter(new Rect(24, 38, Wide - 48, 7), Level, BarTone == TermTone.Bad ? Stone.Red : Stone.Amber);
        }

        private void Strokes()
        {
            if (health)
            {
                Sketch.Picture(Hurt ? "cross_red" : "cross", new Rect(0, 1, 34, 34));
                Sketch.Meter("health", 38, 18, 196, 16, Level);
                Sketch.Text(new Rect(244, 0, 90, ThinTall), Text, 15, Level < .3f ? Sketch.Red : Sketch.White);
                return;
            }
            Sketch.Text(new Rect(0, 0, Long, 13), Text, 10, BarTone == TermTone.Bad ? Sketch.Red : Sketch.White, TextAnchor.MiddleCenter);
            Sketch.Meter(BarTone == TermTone.Bad ? "line_red" : "line", 0, 26, Long, 14, Level);
        }
    }
}
