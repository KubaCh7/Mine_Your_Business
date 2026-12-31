using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The hint under the crosshair ("E  PICK UP ORE"): an orange key and a line of text. Without the opening of a panel,
    // because it comes and goes all the time.
    internal sealed class PromptPlate
    {
        private const float Tall = 40, Size = 13;

        // Call it from OnGUI on Repaint. top is the distance from the top of the window in pixels.
        // done: how much of a held key is through, a line that fills up along the bottom. Below zero there is no line.
        internal void Draw(string key, string text, float top, float done = -1f)
        {
            float k = Stone.Unit, room = Screen.width / k - 24, all = Sketch.Wide(key, Size) + 14 + Sketch.Wide(text, Size);
            float size = all > room ? Mathf.Max(6f, Size * room / all) : Size;
            float cap = Sketch.Wide(key, size), wide = Mathf.Ceil(cap + 14 + Sketch.Wide(text, size));
            Stone.Begin((Screen.width - wide * k) / 2f, Mathf.Min(top, Screen.height - (Tall + 10) * k), k);
            Sketch.Text(new Rect(0, 0, cap, 28), key, size, Sketch.Amber);
            Sketch.Text(new Rect(cap + 14, 0, wide, 28), text, size, Sketch.White);
            if (done >= 0f) Sketch.Meter("line_amber", wide / 2f - 110, 34, 220, 11, done);
            Stone.End();
        }

        // The strength of a throw while it is wound up, at the place of the hint.
        internal void Meter(float level, float top)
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
