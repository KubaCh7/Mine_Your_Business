using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The hint under the crosshair ("E  PICK UP ORE"), on a stone or in thin letters: a key and a line of
    // text. As wide as its text and without the opening of a panel, because it comes and goes all the time.
    internal sealed class PromptPlate
    {
        private const float Tall = 48;

        // Call it from OnGUI on Repaint. top is the distance from the top of the window in pixels.
        // done: how much of a held key is through, a line that fills up along the bottom. Below zero there is no line.
        internal void Draw(string key, string text, float top, float done = -1f)
        {
            if (Hud.Thin)
            {
                Letters(key, text, top, done);
                return;
            }
            float k = Stone.Unit, cap = Stone.Wide(key, 21, true);
            int size = 20;
            while (size > 13 && cap + Stone.Wide(text, size) + 64 > Screen.width / k - 24) size--;
            float wide = Mathf.Ceil(cap + Stone.Wide(text, size) + 64);
            Stone.Begin((Screen.width - wide * k) / 2f, Mathf.Min(top, Screen.height - (Tall + 10) * k), k);
            Stone.Slab(new Rect(0, 0, wide, Tall));
            Stone.Text(new Rect(24, 0, cap, Tall), key, 21, Stone.Amber, true);
            Stone.Text(new Rect(40 + cap, 0, wide - cap - 64, Tall), text, size, Stone.Cream);
            if (done >= 0f) Stone.Meter(new Rect(24, Tall - 10, wide - 48, 5), done, Stone.Amber);
            Stone.End();
        }

        // The strength of a throw while it is wound up, at the place of the hint.
        internal void Meter(float level, float top)
        {
            if (Hud.Thin)
            {
                Stroke(level, top);
                return;
            }
            const float wide = 250, tall = 36;
            float k = Stone.Unit;
            Stone.Begin((Screen.width - wide * k) / 2f, top, k);
            Stone.Slab(new Rect(0, 0, wide, tall));
            Stone.Meter(new Rect(22, 13, wide - 44, 10), level, level >= 1f ? Stone.Red : Stone.Amber);
            Stone.End();
        }

        private static void Letters(string key, string text, float top, float done)
        {
            const float Size = 13;
            float k = Stone.Unit, room = Screen.width / k - 24, all = Sketch.Wide(key, Size) + 14 + Sketch.Wide(text, Size);
            float size = all > room ? Mathf.Max(6f, Size * room / all) : Size;
            float cap = Sketch.Wide(key, size), wide = Mathf.Ceil(cap + 14 + Sketch.Wide(text, size));
            Stone.Begin((Screen.width - wide * k) / 2f, Mathf.Min(top, Screen.height - 50 * k), k);
            Sketch.Text(new Rect(0, 0, cap, 28), key, size, Sketch.Amber);
            Sketch.Text(new Rect(cap + 14, 0, wide, 28), text, size, Sketch.White);
            if (done >= 0f) Sketch.Meter("line_amber", wide / 2f - 110, 34, 220, 11, done);
            Stone.End();
        }

        private static void Stroke(float level, float top)
        {
            const float wide = 250;
            float k = Stone.Unit;
            Stone.Begin((Screen.width - wide * k) / 2f, top, k);
            Sketch.Meter(level >= 1f ? "line_red" : "line_amber", 0, 18, wide, 13, level);
            Stone.End();
        }

        // The pictures are shared, so there is nothing of its own to give back.
        internal void Free() { }
    }
}
