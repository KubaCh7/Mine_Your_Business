namespace MineYourBusiness.Core
{
    // Implementuje DayManager (Core).
    public interface IDayState
    {
        DayPhase Phase { get; }
        int DayNumber { get; }
        int DayInQuota { get; }
        // Names the game the crew plays, the same on every machine and again when its save goes on. A crew that lost plays
        // another one. Empty until the game has begun.
        string GameId { get; }
        float SecondsLeft { get; }    // do odjazdu pociągu
    }
}
