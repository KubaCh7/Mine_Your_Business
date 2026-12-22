using UnityEngine;

namespace MineYourBusiness.Core
{
    // Implementuje Player: mała ruda i duży kryształ.
    public interface ICargo
    {
        int OreTypeId { get; }
        bool IsCarried { get; }
        ulong LastCarrierId { get; }
        void ServerTeleport(Vector3 position);
        void ServerConsume();         // Economy woła po oddaniu; obiekt znika
    }
}
