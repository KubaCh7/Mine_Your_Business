namespace MineYourBusiness.Core
{
    // The quota as every machine sees it. Implemented by QuotaManager (Economy), changed only by the host.
    // One day of the quota is one trip. Ore stays in the lobby and is handed in at the ore intake in the boss's room
    // after the last trip. Money above the quota comes out of the pipe over the lift as cash (ICash).
    public interface IQuotaState
    {
        int Target { get; }           // what this quota asks for
        int Earned { get; }           // value of the ore already put into the intake
        int Stash { get; }            // value of the ore that still lies in the lobby or is carried there
        int DaysLeft { get; }         // trips left before the quota is due
        bool Open { get; }            // the intake takes ore: the last trip is over and the quota is not paid yet
        bool Paid { get; }            // paid, the next train starts the next quota
        int Change { get; }           // cash the pipe still has to give out
        void Settle();                // pays the quota, from any machine; ignored while Earned < Target
        void HandOver();              // settles with whatever is in the intake. Less than Target: the crew has lost
    }

    // A stack of money. It is carried and thrown like ore (ICargo with a value of 0), but it never counts as ore.
    public interface ICash
    {
        int Amount { get; }           // 0 = this thing is no money
        void ServerTake();            // the shop takes it, the stack disappears
    }

    // A place that takes money out of a player's hands: the counter and the cashier.
    public interface ICashReceiver
    {
        string CashPrompt { get; }
        void ServerTakeCash(ICash stack);
    }
}
