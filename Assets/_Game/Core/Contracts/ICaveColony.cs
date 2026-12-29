namespace MineYourBusiness.Core
{
    // A monster that is not one body with one lair: it finds its own places all over the cave (the spider pits).
    // Sits on the root of a monster prefab. CaveMonster spawns such a prefab once the ores of the shift stand,
    // because the colony likes to dig near them.
    public interface ICaveColony
    {
        // Host only, before the spawn: the cave to live in. False when there is no cave, then nothing is spawned.
        // every: seconds from one place opening to the next, 0 opens all of them at once.
        bool ServerEnter(IWorldService world, float every);
        // How many places it has opened so far.
        int Count { get; }
    }
}
