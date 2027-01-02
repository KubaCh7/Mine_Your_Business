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
        // Host only: a player is about to leave a game that goes on. Its pockets can still be emptied.
        public static event Action<IPlayer> PlayerLeaving;
        public static event Action<OreDeliveredInfo> OreDelivered;
        public static event Action<QuotaResultInfo> QuotaMet;
        public static event Action<QuotaResultInfo> RunFailed;
        // Host only, in the night after the last quota was paid (QuotaSettings.winAfter). The game goes on afterwards.
        public static event Action RunWon;
        // Host only, in the night after the very first quota was paid. The game goes on afterwards.
        public static event Action FirstQuotaPaid;
        // On every machine: something ended well or badly for whoever stands at this place (a spin of the roulette).
        public static event Action<Vector3, bool> LuckTurned;

        public static void RaiseRunStarted() => RunStarted?.Invoke();
        public static void RaiseDayStarted(DayInfo info) => DayStarted?.Invoke(info);
        public static void RaiseDayEnded(DayInfo info) => DayEnded?.Invoke(info);
        public static void RaiseNoiseMade(NoiseInfo info) => NoiseMade?.Invoke(info);
        public static void RaisePlayerDied(PlayerDiedInfo info) => PlayerDied?.Invoke(info);
        public static void RaisePlayerLeaving(IPlayer player) => PlayerLeaving?.Invoke(player);
        public static void RaiseOreDelivered(OreDeliveredInfo info) => OreDelivered?.Invoke(info);
        public static void RaiseQuotaMet(QuotaResultInfo info) => QuotaMet?.Invoke(info);
        public static void RaiseRunFailed(QuotaResultInfo info) => RunFailed?.Invoke(info);
        public static void RaiseRunWon() => RunWon?.Invoke();
        public static void RaiseFirstQuotaPaid() => FirstQuotaPaid?.Invoke();
        public static void RaiseLuckTurned(Vector3 place, bool good) => LuckTurned?.Invoke(place, good);

        // Czyści zdarzenia przy każdym Play, także gdy Unity nie przeładowuje domeny.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            RunStarted = null;
            DayStarted = null;
            DayEnded = null;
            NoiseMade = null;
            PlayerDied = null;
            PlayerLeaving = null;
            OreDelivered = null;
            QuotaMet = null;
            RunFailed = null;
            RunWon = null;
            FirstQuotaPaid = null;
            LuckTurned = null;
        }
    }
}
