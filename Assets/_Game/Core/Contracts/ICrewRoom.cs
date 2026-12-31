namespace MineYourBusiness.Core
{
    // The waiting room of a hosted game: who is here and whether the host has started. Implemented by DayManager,
    // changed only by the host. A room is open only when HOST GAME asked for one (ConnectionManager.WaitForCrew),
    // so PLAY and the tests that call HostAsync themselves never wait.
    public interface ICrewRoom
    {
        bool Waiting { get; }
        // Seconds since the host started the game with the intro, in server time. Negative: there was no intro.
        float FilmAge { get; }

        // The lobby places 0 to 3. False: nobody is there. Kept up to date only while the room is open.
        bool Seat(int place, out ulong clientId, out string name);
        int Count { get; }

        // From any machine, for its own player.
        void SetName(string name);
        // Host only: closes the room if one is open. Every machine plays the intro from its start.
        void StartGame();
    }
}
