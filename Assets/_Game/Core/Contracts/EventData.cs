using UnityEngine;

namespace MineYourBusiness.Core
{
    public enum NoiseKind { Footstep, Mining, Voice, CrystalDrag, ItemDrop }
    public enum DeathCause { Monster, LeftBehind, Other }
    public enum DayPhase { Lobby, Expedition, Settlement, GameOver }

    public struct NoiseInfo
    {
        public Vector3 Position;
        public float Radius;          // metry; potwór słyszy, gdy jest bliżej niż Radius
        public NoiseKind Kind;
        public ulong SourceClientId;
    }

    public struct PlayerDiedInfo
    {
        public ulong ClientId;
        public Vector3 Position;
        public DeathCause Cause;
    }

    public struct OreDeliveredInfo
    {
        public int OreTypeId;
        public int Value;             // kasa dodana do normy
        public ulong ClientId;        // kto ostatni niósł
    }

    public struct DayInfo
    {
        public int DayNumber;         // 1, 2, 3, 4... od początku gry
        public int DayInQuota;        // 1..3
        public bool IsQuotaDay;       // true w 3. dniu normy
    }

    public struct QuotaResultInfo
    {
        public int Earned;
        public int Target;
    }
}
