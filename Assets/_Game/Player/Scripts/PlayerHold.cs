using CaveTest;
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
        public bool HeavyLoad => carry && (carry.Heavy || carry.BothHands || carry.Cart);
        public float Air { get; set; } = 1f;

        // Neither a fall nor steps count now. Pushing the cart is walking.
        private bool OffFeet => Flying || Holding.Kind is HoldKind.Rope or HoldKind.Descent or HoldKind.CartRide or HoldKind.Swim || Holding.Soft;

        // How fast the world carries this body, on every machine.
        internal Vector3 CarriedSpeed => IsOwner ? Velocity : seenSpeed;
        private Vector3 seenSpeed, seenAt;

        private void SeeSpeed()
        {
            var step = transform.position - seenAt;
            seenAt = transform.position;
            seenSpeed = step.sqrMagnitude > 9f ? Vector3.zero : Vector3.Lerp(seenSpeed, step / Time.deltaTime, 1f - Mathf.Exp(-12f * Time.deltaTime));
        }

        // Host: when this body last balanced in the air.
        private float leaned = -9f;

        private static bool InWater(Vector3 point) =>
            GameServices.World != null && point.y + .5f < GameServices.World.WaterAt(point);

        private float top, limpAt;

        // Owner: after a few metres of free fall the body goes limp, long before it hits the ground.
        private void GoLimp(bool driven)
        {
            var at = transform.position;
            if (driven || body.isGrounded || verticalSpeed > 0f || rider && rider.Platform != Platforms.None || InWater(at)) top = at.y;
            top = Mathf.Max(top, at.y);
            if (top - at.y < settings.limpFall || Time.time < limpAt || !health.IsAlive || Down ||
                Physics.Raycast(at + Vector3.up * .1f, Vector3.down, 1f, MinerBody.Solid, QueryTriggerInteraction.Ignore)) return;
            limpAt = Time.time + 1f;
            health.TumbleRpc(Velocity);
        }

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

        // The team menu: through the air and through walls, up with jump and down with crouch.
        private bool Flying => TeamPerks.Has(OwnerClientId, TeamPerk.Fly);

        private bool Fly(Vector2 input, bool accept, float dt)
        {
            if (!Flying || carry.Dragging || carry.Cart) return false;
            LetGo();
            planarVelocity = Vector3.zero;
            verticalSpeed = grace = pendingJump = 0f;
            float rise = accept ? (jump.IsPressed() ? 1f : 0f) - (crouch.IsPressed() ? 1f : 0f) : 0f;
            var way = view.Eyes.transform.rotation * new Vector3(input.x, 0f, input.y) + Vector3.up * rise;
            float speed = accept && sprint.IsPressed() ? TeamPerks.FlySprint : TeamPerks.FlySpeed;
            speed = Mathf.Min(speed * TeamPerks.Speed(OwnerClientId), TeamPerks.FlyMost);
            // The controller would bring the body back to the place it knows.
            body.enabled = false;
            transform.position += Vector3.ClampMagnitude(way, 1f) * (speed * dt);
            body.enabled = true;
            return true;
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
