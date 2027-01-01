using UnityEngine;

namespace MineYourBusiness.Economy
{
    [CreateAssetMenu(menuName = "Mine Your Business/Quota settings")]
    public sealed class QuotaSettings : ScriptableObject
    {
        // Dollars asked for by the first quotas. After the last one each quota is growth times the one before.
        // Three trips bring in at most three times OreCatalog.PoolFor, so no quota may ask for more than that.
        public int[] targets = { 1000, 2000, 3000, 4000, 4500 };
        [Min(1f)] public float growth = 1f;
        [Min(0)] public int winAfter = 5;              // the crew wins in the night after this many paid quotas and plays on, 0 = never
        [Min(1)] public int stack = 500;               // dollars in one full stack that falls out of the pipe
        [Min(.1f)] public float secondsPerStack = .6f;
        [Min(1f)] public float reach = 6f;             // metres from the intake a player who pays may stand

        // round 0 is the first quota of a game. Rounded to $100.
        public int TargetOf(int round)
        {
            if (targets.Length == 0) return 1000;
            if (round < targets.Length) return targets[Mathf.Max(0, round)];
            float target = targets[targets.Length - 1] * Mathf.Pow(growth, round - targets.Length + 1);
            return (int)Mathf.Min(100000000f, Mathf.Round(target / 100f) * 100f);
        }
    }
}
