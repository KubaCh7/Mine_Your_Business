using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The hint under the crosshair ("E  PICK UP ORE") on a stone: a key and a line of text. As wide as its text and
    // without the opening of a panel, because it comes and goes all the time.
    internal sealed class PromptPlate
    {
        private const float Tall = 48;

        // Call it from OnGUI on Repaint. top is the distance from the top of the window in pixels.
        // done: how much of a held key is through, a line that fills up along the bottom. Below zero there is no line.
        internal void Draw(string key, string text, float top, float done = -1f)
        {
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
            const float wide = 250, tall = 36;
            float k = Stone.Unit;
            Stone.Begin((Screen.width - wide * k) / 2f, top, k);
            Stone.Slab(new Rect(0, 0, wide, tall));
            Stone.Meter(new Rect(22, 13, wide - 44, 10), level, level >= 1f ? Stone.Red : Stone.Amber);
            Stone.End();
        }

        // The pictures are shared, so there is nothing of its own to give back.
        internal void Free() { }
    }
}
