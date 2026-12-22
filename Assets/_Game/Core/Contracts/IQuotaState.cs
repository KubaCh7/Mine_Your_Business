namespace MineYourBusiness.Core
{
    // Implementuje QuotaManager (Economy).
    public interface IQuotaState
    {
        int Earned { get; }
        int Target { get; }
    }
}
