using UnityEngine;

namespace MineYourBusiness.Core
{
    // The local player, asked by the hooks in the train. Implemented by Player (PlayerCarry).
    public interface IBackpackTaker
    {
        bool CanTakeBackpack { get; }
        void TakeBackpack();          // asks the host for one from the hooks
    }

    // The ore backpacks of the crew. Four hang beside the front door of the train and are handed out in the mine.
    // One that is lost in a cave hangs there again.
    public static class Backpacks
    {
        public const int Hooks = 4;

        public static IBackpackTaker Mine { get; set; }
        // Backpacks that exist as things of the game, counted by every machine on its own.
        public static int Out { get; set; }
        public static int Hanging => Mathf.Clamp(Hooks - Out, 0, Hooks);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Mine = null;
            Out = 0;
        }
    }
}
