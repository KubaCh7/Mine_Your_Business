using UnityEngine;

namespace MineYourBusiness.Core
{
    // What a body is held or carried by instead of its own feet.
    public enum HoldKind : byte { None, Rope, Descent, CartPush, CartRide, Swim, Fly }

    // What a player holds, small enough to be sent with every change. The owner writes it, everybody reads it.
    public readonly struct Hold
    {
        public readonly ushort Bits;
        public Hold(ushort bits) => Bits = bits;

        // id: number of the thing in its cave. push: -1, 0 or 1 along the thing. far: the other end of it.
        public Hold(HoldKind kind, int id, int push = 0, bool fast = false, bool far = false) =>
            Bits = (ushort)((int)kind | (id & 255) << 3 | (push + 1 & 3) << 11 | (fast ? 1 << 13 : 0) | (far ? 1 << 14 : 0));

        public HoldKind Kind => (HoldKind)(Bits & 7);
        public int Id => Bits >> 3 & 255;
        public int Push => (Bits >> 11 & 3) - 1;
        public bool Fast => (Bits & 1 << 13) != 0;
        public bool Far => (Bits & 1 << 14) != 0;
    }

    // The keys of one frame, already empty when the player may not move.
    public struct BodyInput
    {
        public Vector2 Move;
        public bool Run, Low, Jump, JumpNow;
        public Quaternion Look;
    }

    // Something of the world that moves the local player instead of its feet: a rope, water, the cart.
    // Only on the owner's machine. It moves the body itself through ILocalBody.Controller.
    public interface IBodyDriver
    {
        // Called once a frame. False: it lets go, and the feet carry on with the speed left in "leave".
        bool Drive(in BodyInput input, float dt, out Vector3 leave);
        Hold Hold { get; }
        bool Crouched { get; }   // the body sits
        bool HandsBusy { get; }  // no pickaxe and no picking up now
    }

    // Implemented by Player next to IPlayer, on every machine.
    public interface IHolder
    {
        Hold Holding { get; }
    }
}
