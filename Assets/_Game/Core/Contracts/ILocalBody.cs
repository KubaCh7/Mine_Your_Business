using UnityEngine;

namespace MineYourBusiness.Core
{
    // The local player's body as the world sees it. Implemented by Player, registered only on the owner.
    public interface ILocalBody
    {
        Transform Root { get; }
        Camera Eyes { get; }
        CharacterController Controller { get; }
        Vector3 Velocity { get; }
        bool InputLocked { get; set; }   // world blocks movement, look and actions (screens, loading)
        bool UseTaken { get; set; }      // world has its own action on E this frame, Player skips its E
        bool ClickTaken { get; set; }    // the same for the left mouse button: the hand holds a thing of the world
        bool HandsFull { get; }          // the player carries goods or ore, so the world offers nothing to pick up
        void Teleport(Vector3 position, float yaw);   // immediate, owner side
        void LookAt(float yaw, float pitch);
        // The world hurt this player (a fall into the abyss, the train). The owner asks the host, who takes the health
        // away. With canKill false the player always keeps a little health.
        void Hurt(int amount, bool canKill);
    }
}
