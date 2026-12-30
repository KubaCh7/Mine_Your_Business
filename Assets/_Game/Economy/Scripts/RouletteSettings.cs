using UnityEngine;

namespace MineYourBusiness.Economy
{
    [CreateAssetMenu(menuName = "Mine Your Business/Roulette settings")]
    public sealed class RouletteSettings : ScriptableObject
    {
        // The chip button goes through these and then to ALL, which bets everything the crew has at the table.
        // There is no limit on bets or winnings (decided by Kuba on 30.12).
        public int[] chips = { 10, 50, 100 };
        [Min(2)] public float spinSeconds = 8f;
    }
}
