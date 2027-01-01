using UnityEngine;

namespace MineYourBusiness.Core
{
    // When the monsters of a shift come and where Vesper starts. The game uses one asset, Core/Data/CaveMonsterSettings.asset, which
    // Mine Your Business > Build Main scene creates and wires to the DayManager prefab.
    [CreateAssetMenu(menuName = "Mine Your Business/Cave monster settings", fileName = "CaveMonsterSettings")]
    public sealed class CaveMonsterSettings : ScriptableObject
    {
        [Header("When it comes")]
        [Range(0f, .9f)] public float arriveAt = .3f;    // share of the shift without a monster (.3 of 15 minutes = 4.5 minutes)
        [Range(0f, .3f)] public float colonyStep = .07f; // share of the shift from one place of a colony to the next (.07 of 15 minutes = 63 seconds)
        [Range(0f, .9f)] public float lastAt = .66f;     // share of the shift until the last one comes, the others are spread in between (.66 of 15 minutes = 9.9 minutes)
        [Range(0f, .1f)] public float spread = .04f;     // and each but the first comes up to this much sooner or later (.04 of 15 minutes = 36 seconds)

        [Header("How far from the train")]
        [Min(0f)] public float nearestWalk = 60f;        // metres of walking from the train stop, at least
        [Min(0f)] public float farthestWalk = 1000f;     // and at most
        [Min(0f)] public float straightDistance = 30f;   // metres in a straight line from the train and from every player, at least

        [Header("Room for its body")]
        [Min(.1f)] public float bodyRadius = .78f;       // free space around it
        [Min(.2f)] public float bodyHeight = 2.3f;       // and above the floor
        [Min(0f)] public float floorClearance = .46f;    // metres its middle hangs above the floor it stands on
        [Min(0f)] public float clearAhead = 2f;          // metres of free way and of floor in front of it
    }
}
