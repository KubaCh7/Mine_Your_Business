using UnityEngine;

namespace MineYourBusiness.Core
{
    // The world as Core sees it. Implemented by World, present in scene Main from scene start.
    public interface IWorldService
    {
        bool Ready { get; }   // lobby is built on this machine
        void GetLobbySpawn(int slot, out Vector3 position, out float yaw);   // slot 0-3, valid before the world is built
    }
}
