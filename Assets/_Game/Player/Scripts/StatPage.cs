using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The stones in the bottom left corner of the game (health, stamina): a name, its number and a meter.
    internal sealed class StatPage : TermPage
    {
        internal const int Left = 11;
        internal const float Wide = 270;
        private const float Tall = 58;

        // The last word is the number and stands on the right.
        internal string Text = "";
        // 0-1. Below 0: no meter.
        internal float Level = -1f;
        internal TermTone BarTone;

        internal StatPage(string name) : base(name, TermTheme.Ice, 8, 8) { }

        public override Vector2 Slab => new(Wide, Tall);
        protected override void Draw() { }

        public override void Carve()
        {
            Stone.Slab(new Rect(0, 0, Wide, Tall));
            int cut = Text.LastIndexOf(' ');
            var line = new Rect(24, 6, Wide - 48, 28);
            Stone.Text(line, cut < 0 ? Text : Text[..cut], 19, Stone.Cream);
            if (cut >= 0) Stone.Text(line, Text[(cut + 1)..], 19, Stone.Cream, anchor: TextAnchor.MiddleRight);
            if (Level >= 0f) Stone.Meter(new Rect(24, 38, Wide - 48, 7), Level, BarTone == TermTone.Bad ? Stone.Red : Stone.Amber);
        }
    }
}
