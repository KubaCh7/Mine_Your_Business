using UnityEngine;

namespace MineYourBusiness.Core
{
    // When the monster of a shift comes and where it starts. The game uses one asset, Core/Data/CaveMonsterSettings.asset, which
    // Mine Your Business > Build Main scene creates and wires to the DayManager prefab.
    [CreateAssetMenu(menuName = "Mine Your Business/Cave monster settings", fileName = "CaveMonsterSettings")]
    public sealed class CaveMonsterSettings : ScriptableObject
    {
        [Header("When it comes")]
        [Range(0f, .9f)] public float arriveAt = .3f;    // share of the shift without a monster (.3 of 10 minutes = 3 minutes)
        [Range(0f, .3f)] public float colonyStep = .07f; // share of the shift from one place of a colony to the next (.07 of 10 minutes = 42 seconds)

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
