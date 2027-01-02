namespace MineYourBusiness.Core
{
    // One night in the crew quarters. None: nobody sleeps yet. Falling: everybody lies down and the eyes close.
    // Loss: the quota was due and is not paid, so the crew does not wake up (the cutscene plays here). Rising: morning.
    // Win: the last quota is paid. The same length as Loss, with the other cutscene, and then the same game goes on.
    // Paid: one of the quotas before that is paid. A short cutscene with the boss, and then the same game goes on.
    // Short: no night yet. The crew settled with the boss and it was not enough: he looks at it, and Loss follows at once.
    public enum NightPart : byte { None, Falling, Loss, Rising, Win, Paid, Short }

    // The night as every machine sees it. Implemented by DayManager, changed only by the host.
    // One trip a day: after the trip the train takes no order until the crew has slept. The night begins when every
    // player lies in a bed, or a while after half of the crew does, so nobody can hold the others up.
    // While a quota is due no bed takes anybody: the crew has to settle with the boss first (IQuotaState).
    public interface INight
    {
        NightPart Part { get; }
        float PartAge { get; }        // seconds since this part began, in server time
        bool Tired { get; }           // the trip of this day is over: beds are open, the train is not
        int InBed { get; }            // players who lie down
        float Countdown { get; }      // seconds until the others are put to bed too, negative while nobody waits
        int BedOf(ulong clientId);    // quarter 0-3 in whose bed that player lies, or -1

        // From any machine, for its own player; the host decides.
        void LieDown(int room);
        void GetUp();

        float FallSeconds { get; }
        int PaidFilm { get; }         // Paid: which quota was paid, 1 to 4, otherwise 0
        float LossAge { get; }        // seconds since the cutscene (Loss, Win, Paid or Short) began, 0 outside it
        float LossSeconds { get; }    // the host goes on after that, whatever a machine still shows
    }
}
