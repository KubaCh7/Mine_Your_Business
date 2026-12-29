using UnityEngine;

namespace MineYourBusiness.Economy
{
    [CreateAssetMenu(menuName = "Mine Your Business/Roulette settings")]
    public sealed class RouletteSettings : ScriptableObject
    {
        // What the house can lose in one day. The crew never leaves a day more than this ahead, whatever it plays:
        // a bet the house could not pay is refused. What the crew loses goes into the bank and can be won back.
        // Mining pays at most $2000 a day, so this has to stay well below it.
        [Min(0)] public int bank = 500;
        public int[] chips = { 10, 50, 100 };
        [Min(2)] public float spinSeconds = 8f;
    }
}
