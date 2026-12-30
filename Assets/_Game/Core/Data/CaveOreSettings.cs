using UnityEngine;

namespace MineYourBusiness.Core
{
    // How the ores of a cave are spread. How much a cave holds and what the ores are worth is in OreCatalog.
    // The game uses one asset, Core/Data/CaveOreSettings.asset, which Mine Your Business > Build Main scene creates
    // and wires to the DayManager prefab.
    [CreateAssetMenu(menuName = "Mine Your Business/Cave ore settings", fileName = "CaveOreSettings")]
    public sealed class CaveOreSettings : ScriptableObject
    {
        [Range(.001f, .1f)] public float tolerance = .02f;  // how far the sum of a cave may be off its pool
        [Min(0f)] public float nearestWalk = 10f;           // metres of walking from the train stop to the first rock
        [Min(1f)] public float spacing = 3.4f;              // metres between two rocks
        [Range(0f, 1f)] public float mixing = .45f;         // 0 = strictly the deeper the better, 1 = depth hardly counts
        [Min(1)] public int spawnsPerFrame = 2;             // building a rock costs time on every machine

        // The big crystal for two people. What it is worth comes out of the cave's pool.
        [Range(0f, 1f)] public float crystalChance = .5f;   // how many caves have one
        [Min(0f)] public float crystalNearest = 25f;        // metres of walking from the train stop
        [Min(0f)] public float crystalFarthest = 60f;
    }
}
