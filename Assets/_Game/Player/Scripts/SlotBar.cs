using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The three tool slots at the bottom of the window: a stroke like a shelf with the thing on it and the key below.
    // The slot in use is orange. Beside them, a little apart, what the left hand holds. The name of a thing shows for a
    // moment when it comes into the hand.
    internal sealed class SlotBar : TermPage
    {
        private const float Wide = 344, Tall = 112, Shelf = 84, Icon = 46, NameSeconds = 2.5f;
        private static readonly string[] dull = { "slot0", "slot1", "slot2", "slot3" }, lit = { "slot0_on", "slot1_on", "slot2_on", "slot3_on" };
        private static readonly float[] middles = { 34, 120, 206, 310 };

        internal readonly string[] Names = new string[PlayerCarry.SlotCount];
        internal readonly string[] Keys = { "1", "2", "3" };
        internal string Left, LeftKey = "F";
        internal int Active;

        private string shown, shownLeft, caption;
        private float captionAt = -100f;

        internal SlotBar() : base("Tool slots", TermTheme.Ice, 8, 8) { }

        public override Vector2 Slab => new(Wide, Tall);
        protected override void Draw() { }

        public override void Carve()
        {
            string now = Active >= 0 && Active < Names.Length ? Names[Active] : null;
            if (Left != shownLeft && Left != null) Say(Left);
            else if (now != shown && now != null) Say(now);
            shown = now;
            shownLeft = Left;
            float left = captionAt + NameSeconds - Time.unscaledTime;
            if (left > 0f) Sketch.Text(new Rect(0, 4, Wide, 14), caption, Sketch.Fit(caption, 11, Wide), new Color(1f, 1f, 1f, Mathf.Clamp01(left * 2.5f)), TextAnchor.MiddleCenter);
            for (int i = 0; i < Names.Length; i++) One(i, Keys[i], Names[i], i == Active);
            One(3, LeftKey, Left, Left != null);
        }

        private void Say(string name)
        {
            caption = name;
            captionAt = Time.unscaledTime;
        }

        private static void One(int i, string button, string item, bool on)
        {
            float x = middles[i], wide = on ? 62 : 48;
            if (item != null) Sketch.Picture(Sketch.Icon(item), new Rect(x - Icon / 2f, Shelf - Icon - 4, Icon, Icon));
            Sketch.Stroke((on ? lit : dull)[i], new Rect(x - wide / 2f, Shelf - 7, wide, 14));
            Sketch.Text(new Rect(x - 20, Shelf + 10, 40, 14), button, 14, on ? Sketch.Amber : Sketch.White, TextAnchor.MiddleCenter);
        }
    }
}
