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
        // The farthest rock, in the worst and in the best cave (OreCatalog.QualityOf). Metres of walking, one way.
        [Min(50f)] public float farthestInWorst = 420f;
        [Min(50f)] public float farthestInBest = 420f;
        [Min(1f)] public float spacing = 2.6f;              // metres between two rocks
        [Min(1f)] public float averageValue = 17f;          // $ an ore is worth on average: the pool divided by it is how many there are
        [Min(1f)] public float cheapest = 6f;               // $ of the cheapest ores
        [Min(1f)] public float dearest = 250f;              // $ no single ore is worth more, except the big crystal
        [Range(0f, 2f)] public float spread = .7f;          // how much the cheap ones differ from each other
        [Range(1f, 12f)] public float rare = 12f;           // higher = fewer dear ones, and they are worth more
        // An ore worth more than dearNear $ lies at least nearestDear metres from the train, cheaper ones less far.
        [Min(1f)] public float dearNear = 100f;
        [Min(0f)] public float nearestDear = 90f;
        [Range(0f, 1f)] public float mixing = .9f;          // 0 = strictly the deeper the better, 1 = depth hardly counts
        [Min(1)] public int spawnsPerFrame = 2;             // at most, while the train rolls in: building a rock costs time on every machine

        // The big crystal for two people. What it is worth comes out of the cave's pool.
        [Range(0f, 1f)] public float crystalChance = .5f;   // how many caves have one
        [Min(0f)] public float crystalNearest = 100f;       // metres of walking from the train stop
        [Min(0f)] public float crystalFarthest = 220f;

        // How far from the train an ore of this value has to be at least.
        public float NearestFor(float value) => nearestDear * Mathf.InverseLerp(averageValue, dearNear, value);
    }
}
