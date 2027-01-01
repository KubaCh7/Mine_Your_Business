using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // A monster that is not one body with one lair: it finds its own places all over the cave (the spider pits, the
    // ring of mushroom gnomes).
    // Sits on the root of a monster prefab. CaveMonster spawns such a prefab once the ores of the shift stand,
    // because the colony likes to dig near them.
    public interface ICaveColony
    {
        // Host only, before the spawn: the cave to live in. False when there is no cave, then nothing is spawned.
        // every: seconds from one place opening to the next, 0 opens all of them at once.
        // ahead: places on the floor in front of the admin who called it, the best first. Then the first place of the
        // colony is one of them, the others are its own choice. False when none of them will do.
        bool ServerEnter(IWorldService world, float every, IReadOnlyList<Vector3> ahead = null);
        // Its name for the test option -encounter, a value of CaveMonster.Encounter.
        string Encounter { get; }
        // How many places it has opened so far. Gnomes come only near a player, so they start with none.
        int Count { get; }
    }
}
