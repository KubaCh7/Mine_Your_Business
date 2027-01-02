using UnityEngine;

namespace MineYourBusiness.Core
{
    // Numbers of the working day. The game uses one asset, Core/Data/DaySettings.asset, which
    // Mine Your Business > Build Main scene creates and wires to the DayManager prefab.
    [CreateAssetMenu(menuName = "Mine Your Business/Day settings", fileName = "DaySettings")]
    public sealed class DaySettings : ScriptableObject
    {
        [Header("Shift")]
        [Min(5f)] public float shiftSeconds = 900f;        // from the train's arrival in the cave until its doors close
        [Min(1)] public int daysPerQuota = 3;              // one trip is one day of the quota
        public float[] warningSeconds = { 60f, 10f };      // horn and a line on screen this long before the doors close
        [Min(0f)] public float leverSeconds = 10f;         // from the pull of the lever until the doors close; 0 = the lever only tells the time
        [Min(0f)] public float caveInSeconds = 60f;        // the mine shakes for that long before the shift ends, then it comes down; 0 = it stays up

        [Header("Saved game")]
        [Min(1f)] public float autosaveSeconds = 15f;      // between two saves while the crew is in the lobby

        [Header("Night")]
        [Min(1f)] public float sleepWaitSeconds = 90f;     // with half of the crew in bed, the others are put to bed after that
        [Min(1f)] public float lossSeconds = 39f;          // length of the cutscene when the quota was not paid (CaveTest.LossPlan.Seconds)
        [Min(1f)] public float winSeconds = 44.5f;         // the same for the last paid quota, the party is longer (CaveTest.WinPlan.More)
        [Min(1f)] public float[] paidSeconds = { 42f, 24.2f, 27.4f, 29.4f };   // the same for the quotas paid before that, one by one (CaveTest.PaidPlan.Seconds)
        [Min(1f)] public float shortSeconds = 12.4f;       // the boss looks at too little money, right before lossSeconds (CaveTest.ShortPlan.Seconds)

        [Header("Train")]
        [Min(0f)] public float trainWaitSeconds = 15f;     // from the order until the train stands at the platform
        [Min(1f)] public float boardingSeconds = 10f;      // doors open in the lobby after that; who is late is pulled in
        [Min(1f)] public float loadTimeoutSeconds = 30f;   // how long the train waits for machines still building the cave
        [Min(5f)] public float freightGapSeconds = 6f;     // from the start of one freight pass (about 4 s long) to the next
        public int[] openCaves = { 0 };                    // the world's numbers of the caves that sell tickets (0 = Rusty Vein), in the order they open
        [Min(0)] public int daysPerCave = 1;               // days between the openings of two caves in a new game; 0 = all are open from day 1
        public int[] fares = { 0, 50, 150 };               // dollars in cash for one ride of the whole crew to each of openCaves; none = free
    }
}
