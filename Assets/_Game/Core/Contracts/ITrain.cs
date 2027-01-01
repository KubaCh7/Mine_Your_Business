namespace MineYourBusiness.Core
{
    // One run of the train goes through these in order. Away: there is no train at the platform.
    // Coming: ordered, on its way to the lobby. Boarding: doors open in the lobby, counting down.
    // Closing, Leaving: the doors close and it drives into the tunnel. Loading: every machine builds the place it is
    // heading for. Arriving: it rolls in there. Waiting: it stands with open doors.
    public enum TrainStage : byte { Away, Coming, Boarding, Closing, Leaving, Loading, Arriving, Waiting }

    // The train as every machine sees it. Implemented by DayManager (Core): only the host changes it.
    // The world on each machine plays its own train from this: the place on the rail follows from Stage and the time
    // since StageStart, so all machines agree.
    public interface ITrain
    {
        TrainStage Stage { get; }
        bool ToCave { get; }          // direction of the run: true = lobby to cave, false = cave to lobby
        double StageStart { get; }    // server time at which Stage began
        double Now { get; }           // server time on this machine
        int CaveType { get; }         // the world's own number of the cave that was ordered
        int Seed { get; }
        float WaitSeconds { get; }    // from the order until the train stands at the platform
        float BoardSeconds { get; }   // how long the doors stay open in the lobby after that
        bool CanOrder(int caveType);  // is that cave open for trips today
        int OpensOn(int caveType);    // the day of the game from which on that cave is open, 0 = never
        int FareTo(int caveType);     // dollars in cash for one ride there, paid with the order. 0 = free
        int CashAtHand { get; }       // what this machine's player can pay with: cash in the hands or lying around the feet
        void Order(int caveType);     // from any machine; the host decides
        void WorldReady(int checksum);    // this machine has built the place the train is heading for (negative = it failed)

        // The lever in the train: the crew goes home before the shift is over.
        float LeverSeconds { get; }   // from the pull until the doors close, 0 = the lever does not send the train
        float LeverLeft { get; }      // seconds until the doors close because of the lever, -1 = nobody pulled it
        int Outside { get; }          // living players who are not in the train
        void PullLever();             // from any machine; the host decides. A second pull takes the first one back

        // When the shift is over the whole mine comes down. Only the crew in the train gets out.
        float CaveInWarning { get; }  // seconds before that from which on the mine shakes and stones fall, 0 = no cave-in
        float CaveInAge { get; }      // seconds since the mine came down, negative = still to go, -infinity = not near it

        // The fast freight train that rushes through the lobby when somebody stands on the rails. It never stops.
        double FreightStart { get; }  // server time at which its last pass began
        int FreightWay { get; }       // 1 = the way the passenger train drives, -1 = the other way, 0 = no pass yet
        void CallFreight(int way);    // from any machine; the host decides
    }
}
