using UnityEngine;

namespace MineYourBusiness.Core
{
    // Implementuje Player. Rejestruje się w PlayerRegistry na hoście i u klientów.
    public interface IPlayer
    {
        ulong ClientId { get; }
        bool IsAlive { get; }
        Transform Body { get; }
        void ServerTakeDamage(int amount, DeathCause cause);
        void ServerKill(DeathCause cause);         // od razu, bez liczenia HP
        void ServerRevive(Vector3 position);
        void ServerTeleport(Vector3 position, Quaternion rotation);
    }
}
