using System.Threading.Tasks;

namespace MineYourBusiness.Core
{
    // Implementuje ConnectionManager (Core).
    public interface IConnectionService
    {
        string JoinCode { get; }
        Task<bool> HostAsync();
        Task<bool> JoinAsync(string joinCode);
        void Leave();
    }
}
