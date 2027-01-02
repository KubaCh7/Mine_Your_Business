using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The little miner above the health: he stands while the player stands and goes down with him, so one can see at a
    // glance that the steps are quiet. Eight pictures side by side, from standing to crouching, in
    // Player/Resources/Stone/miner_stance.bytes (a PNG, read by Stone.Get like the other pictures of the HUD).
    internal static class StanceFigure
    {
        private const int Frames = 8;
        private const float Gap = 5;

        // left and below: the left edge and the top edge of what is under him, in pixels. low: 0 stands, 1 crouches.
        internal static void Draw(float left, float below, float low, float shown)
        {
            if (shown <= 0f || below <= 0f || Event.current.type != EventType.Repaint) return;
            float size = Hud.Thin ? 64 : 76, unit = Stone.Unit;
            int frame = Mathf.RoundToInt(Mathf.Clamp01(low) * (Frames - 1));
            Stone.Begin(left, below - (size + Gap) * unit, unit, Mathf.SmoothStep(0f, 1f, shown));
            // The stone look has a stone behind everything, the thin one only the dark edge of the picture.
            if (!Hud.Thin) Stone.Slab(new Rect(0, 0, size, size));
            float inset = Hud.Thin ? 0 : 6;
            Stone.Part("miner_stance", new Rect(inset, inset, size - 2 * inset, size - 2 * inset),
                new Rect(frame / (float)Frames, 0f, 1f / Frames, 1f));
            Stone.End();
        }
    }
}
