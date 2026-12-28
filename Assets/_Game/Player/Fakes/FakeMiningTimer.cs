using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player.Fakes
{
    // Test_Antek starts one expedition per session. Server time also covers late joins.
    // The stopwatch is a small panel of the terminal kit at the top of the window.
    internal sealed class FakeMiningTimer
    {
        private TimerPage page;
        private TermScreen screen;
        private int lastSecond = -1;

        // Once per frame while the local player is in the arena.
        internal void Tick(double serverTime, int duration)
        {
            if (screen == null)
            {
                page = new TimerPage();
                screen = new TermScreen(page, TextAnchor.UpperCenter, 8);
            }
            duration = Mathf.Max(1, duration);
            int seconds = Mathf.CeilToInt((float)System.Math.Clamp(duration - serverTime, 0, duration));
            if (seconds != lastSecond)
            {
                lastSecond = seconds;
                page.Label = $"{seconds / 60:00}:{seconds % 60:00}";
                page.Left = seconds / (float)duration;
            }
            screen.Open = true;
            screen.Tick();
        }

        // Once per frame while nobody plays here.
        internal void Hide()
        {
            if (screen == null) return;
            screen.Open = false;
            screen.Tick();
        }

        internal void Draw() => screen?.Draw();

        internal void Dispose() => screen?.Free();
    }
}
