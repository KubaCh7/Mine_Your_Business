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
        bool ThrowTaken { get; set; }    // the same for the throw key: the map is open and Q changes its floor
        bool HandsFull { get; }          // the player carries goods or ore, so the world offers nothing to pick up
        void Teleport(Vector3 position, float yaw);   // immediate, owner side
        void LookAt(float yaw, float pitch);
        // The world hurt this player (a fall into the abyss, the train). The owner asks the host, who takes the health
        // away. With canKill false the player always keeps a little health.
        void Hurt(int amount, bool canKill);
        bool EscTaken { get; }           // a screen of the player's own (the health chart) is open and closes on Esc
        bool Down { get; }               // thrown off its feet or held: nothing of the world should hit it now
        // Something of the world hit this player and throws it away with that velocity. Everybody sees the body fly.
        // It does not kill: once the eyes have closed, after is called, and the world puts the player somewhere safe.
        void Struck(Vector3 velocity, System.Action after);
        // A danger of the world hits this player: physics takes the body, whether it survives or not. A living player
        // gets up where it lands, a dead one stays lying there. With canKill false some health is always left.
        // False: nothing happens, because the player is dead,
        // or lies there already and this would not kill it.
        bool Hit(Vector3 velocity, int damage, bool canKill);
        // Thrown off its feet by something harmless (the cart, a rope, a hard landing): everybody sees the body tumble,
        // and it gets up again by itself.
        void Tumble(Vector3 velocity);
        // A rope, water or the cart moves this body instead of its feet. Null: it walks.
        IBodyDriver Driver { get; set; }
        bool HeavyLoad { get; }          // both hands are full, so they cannot hold on to anything
        float Air { get; set; }          // 1 = lungs full. Shown in place of the stamina while it is lower
        // A mirror of the world draws now: during the call the player is shown whole, as the others see it.
        void Reflect(System.Action draw);
    }
}
