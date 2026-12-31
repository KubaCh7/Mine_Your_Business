using UnityEngine;

namespace MineYourBusiness.Core
{
    // What lies over the whole picture of this machine. The world sets it, the drawings of the other systems (the
    // shift panel, prompts, bandages) read it. Nothing here goes over the network.
    public static class Hud
    {
        // The intro or the menu covers the game: the small drawings stay away.
        public static bool Hidden { get; set; }

        // Which drawings lie over the game: the stone ones, or the thin strokes of Sketch. The player picks it in the settings.
        public static bool Thin { get; set; }

        // The scene has a menu that answers Esc. The player's look script then leaves that key alone.
        public static bool EscMenu { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Hidden = EscMenu = Thin = false;
    }
}
