using System;
using UnityEngine;

namespace MineYourBusiness.Core
{
    public static class GameEvents
    {
        public static event Action RunStarted;
        public static event Action<DayInfo> DayStarted;
        public static event Action<DayInfo> DayEnded;
        public static event Action<NoiseInfo> NoiseMade;
        public static event Action<PlayerDiedInfo> PlayerDied;
        public static event Action<OreDeliveredInfo> OreDelivered;
        public static event Action<QuotaResultInfo> QuotaMet;
        public static event Action<QuotaResultInfo> RunFailed;

        public static void RaiseRunStarted() => RunStarted?.Invoke();
        public static void RaiseDayStarted(DayInfo info) => DayStarted?.Invoke(info);
        public static void RaiseDayEnded(DayInfo info) => DayEnded?.Invoke(info);
        public static void RaiseNoiseMade(NoiseInfo info) => NoiseMade?.Invoke(info);
        public static void RaisePlayerDied(PlayerDiedInfo info) => PlayerDied?.Invoke(info);
        public static void RaiseOreDelivered(OreDeliveredInfo info) => OreDelivered?.Invoke(info);
        public static void RaiseQuotaMet(QuotaResultInfo info) => QuotaMet?.Invoke(info);
        public static void RaiseRunFailed(QuotaResultInfo info) => RunFailed?.Invoke(info);

        // Czyści zdarzenia przy każdym Play, także gdy Unity nie przeładowuje domeny.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            RunStarted = null;
            DayStarted = null;
            DayEnded = null;
            NoiseMade = null;
            PlayerDied = null;
            OreDelivered = null;
            QuotaMet = null;
            RunFailed = null;
        }
    }
}
