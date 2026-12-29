using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The part of the movement in which something of the world carries the body: a rope, water, the ore cart.
    // The owner's machine moves it, as with walking. The others read what the player holds and draw the hands on it.
    public sealed partial class PlayerMovement : IHolder
    {
        private readonly NetworkVariable<ushort> held = new(0, NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        private IBodyDriver driver;

        public IBodyDriver Driver
        {
            get => driver;
            set { if (IsSpawned && IsOwner) driver = value; }
        }

        public Hold Holding => new(held.Value);
        internal bool HandsHeld => held.Value != 0;
        public bool HeavyLoad => carry && (carry.Heavy || carry.BothHands);
        public float Air { get; set; } = 1f;

        // Neither a fall nor steps count now. Pushing the cart is walking.
        private bool OffFeet => Holding.Kind is HoldKind.Rope or HoldKind.Descent or HoldKind.CartRide or HoldKind.Swim or HoldKind.Fly;

        public void Tumble(Vector3 velocity)
        {
            if (!IsSpawned || !IsOwner || !health.IsAlive || Down) return;
            LetGo();
            health.TumbleRpc(velocity);
        }

        private void LetGo()
        {
            driver = null;
            if (IsSpawned && IsOwner && held.Value != 0) held.Value = 0;
        }

        // Owner, once a frame. True: the body has been moved already.
        private bool Drive(Vector2 input, bool accept, float dt)
        {
            if (driver == null) return false;
            var now = driver;
            var keys = new BodyInput
            {
                Move = Vector2.ClampMagnitude(input, 1f), Look = view.Eyes.transform.rotation,
                Run = accept && sprint.IsPressed(), Low = accept && crouch.IsPressed(),
                Jump = accept && jump.IsPressed(), JumpNow = accept && jump.WasPressedThisFrame()
            };
            bool stays = now.Drive(keys, dt, out var leave);
            planarVelocity = new Vector3(leave.x, 0f, leave.z);
            verticalSpeed = leave.y;
            grace = pendingJump = 0f;
            // The driver itself may have thrown the body off, or handed it to another one.
            if (!stays && ReferenceEquals(driver, now)) driver = null;
            ushort bits = driver != null ? driver.Hold.Bits : (ushort)0;
            if (held.Value != bits) held.Value = bits;
            if (now.HandsBusy) pickaxe.Stow();
            return true;
        }
    }
}
