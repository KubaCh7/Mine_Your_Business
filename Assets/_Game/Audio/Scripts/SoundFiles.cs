using System.Collections.Generic;

namespace MineYourBusiness.Audio
{
    // The sounds that are real recordings: name and number of takes. The files are Resources/GameSounds/<name>_<take>,
    // counted from 1. A sound that is not here is computed by SoundTones. Authors and licences: CREDITS.md.
    internal static class SoundFiles
    {
        internal const string Folder = "GameSounds/";

        internal static readonly Dictionary<string, int> Takes = new Dictionary<string, int>
        {
            ["menu_music"] = 1,
            ["train_inside"] = 1,
            ["lobby"] = 1,
            ["lift_motor"] = 1,
            ["lift_start"] = 1,
            ["lift_stop"] = 1,
            ["screen_on"] = 1,
            ["screen_off"] = 1,
            ["lamp"] = 1,
            ["fire"] = 1,
            ["pickup"] = 1,
            ["cash"] = 3,
            ["sale"] = 1,
            ["clerk"] = 1,
            ["horn"] = 1,
            ["horn_freight"] = 1,
            ["train_roll"] = 1,
            ["train_idle"] = 1,
            ["freight"] = 1,
            ["rail_joint"] = 1,
            ["train_brake"] = 1,
            ["door_open"] = 1,
            ["door_close"] = 1,
            ["door_beep"] = 1,
            ["cave_rusty"] = 1,
            ["cave_fungal"] = 1,
            ["cave_flooded"] = 1,
            ["stream"] = 1,
            ["underwater"] = 1,
            ["drip"] = 1,
            ["pebbles"] = 1,
            ["beams"] = 1,
            ["spores"] = 1,
            ["bubbles"] = 1,
            ["hit_ore"] = 1,
            ["hit_wall"] = 1,
            ["hit_blocked"] = 1,
            ["ore_loose"] = 1,
            ["swing"] = 1,
            ["hurt"] = 4,
            ["death"] = 1,
            ["gulp"] = 1,
            ["bandage"] = 1,
            ["splash"] = 1,
            ["wade"] = 1,
            ["rope"] = 1,
            ["cart_roll"] = 1,
            ["railcart_roll"] = 3,
            ["cart_bang"] = 1,
            ["ore_paid"] = 1,
            ["pipe"] = 1,
            ["quota_paid"] = 1,
            ["game_over"] = 1,
        };

        internal static string Path(string name, int take) => Folder + name + "_" + (take + 1);
    }
}
