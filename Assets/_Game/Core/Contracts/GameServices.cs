using UnityEngine;

namespace MineYourBusiness.Core
{
    // Właściciel wpisuje się tu przy starcie. Wartość może być null, zawsze sprawdź.
    public static class GameServices
    {
        public static IDayState Day { get; set; }
        public static IQuotaState Quota { get; set; }
        public static IConnectionService Connection { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Day = null;
            Quota = null;
            Connection = null;
        }
    }
}
