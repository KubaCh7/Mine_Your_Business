namespace MineYourBusiness.Core
{
    // Implementuje DayManager (Core).
    public interface IDayState
    {
        DayPhase Phase { get; }
        int DayNumber { get; }
        int DayInQuota { get; }
        float SecondsLeft { get; }    // do odjazdu pociągu
    }
}
