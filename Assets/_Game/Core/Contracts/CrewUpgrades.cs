using UnityEngine;

namespace MineYourBusiness.Core
{
    // What the crew can improve in the workshop. New ones go to the end: the number is the place in UpgradeSettings.
    public enum Upgrade : byte { Stamina, Recovery, Speed, Health, Digging, Strength, Quiet, Lungs }

    // The upgrades the crew owns, on every machine. UpgradeDesk (Economy) keeps them up to date, whoever has something
    // to improve reads Of. One set for the whole crew: it is gone when a new game starts.
    public static class CrewUpgrades
    {
        public const int Count = 8;
        private static readonly float[] Bonus = new float[Count];

        // Sum of the levels owned. A share (.35 = 35 % more), only Health is in points. 0 = not bought.
        public static float Of(Upgrade kind) => Bonus[(int)kind];
        public static void Set(Upgrade kind, float bonus) => Bonus[(int)kind] = bonus;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear() => System.Array.Clear(Bonus, 0, Count);
    }
}
