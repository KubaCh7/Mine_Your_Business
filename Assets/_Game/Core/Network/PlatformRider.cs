using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Keeps a player in place on a moving floor (the train, the lift platform) on the machines that only watch.
    // NetworkTransform sends a world position a few times a second and the watching side shows it a moment late,
    // so a body on a 12 m/s train would be drawn about a metre behind its place and a lift rider would sink into
    // the platform. The owner therefore also says which floor it rides and where it stands on it (Platforms).
    // Every other machine puts the body on its own copy of that floor, after NetworkTransform has moved it for
    // the frame, and slides it over a short moment when the player steps on or off.
    // Sits on the player prefab (Mine Your Business > Build Main scene adds it). The host also reads Platform to
    // know who is aboard the train.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-60)]   // LateUpdate before the player's own scripts measure how far the body moved
    public sealed class PlatformRider : NetworkBehaviour
    {
        private const float SlideSeconds = .25f;   // stepping on or off, as seen by the others
        private const float Follow = 18f;          // how fast the shown place follows a rider who walks on the floor

        private struct Seat : INetworkSerializeByMemcpy
        {
            public int Platform;
            public Vector3 Position;    // in the floor's own space
            public float Yaw;           // relative to the floor
        }

        private readonly NetworkVariable<Seat> seat = new(default, NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        private Vector3 shown, last;
        private float shownYaw, glue;
        private int floorId;

        // The floor this player rides, as its owner reported it. Platforms.None when it walks free.
        public int Platform => IsSpawned ? seat.Value.Platform : Platforms.None;
        // Where the player stands on that floor, in the floor's own space.
        public Vector3 Place => seat.Value.Position;
        // Metres between the place NetworkTransform gave the body this frame and its place on the floor, before the
        // correction. Zero for the owner and for a player who walks free. For tests and tuning.
        public float Drift { get; private set; }

        public override void OnNetworkSpawn()
        {
            glue = 0f;
            floorId = Platforms.None;
            Drift = 0f;
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            if (IsOwner) Report();
            else Hold();
        }

        // Owner: the world says which floor carries the local player, this says where the player stands on it.
        private void Report()
        {
            var next = new Seat { Platform = Platforms.Riding };
            var floor = Platforms.Get(next.Platform);
            if (!floor) next.Platform = Platforms.None;
            else
            {
                next.Position = floor.InverseTransformPoint(transform.position);
                next.Yaw = Mathf.DeltaAngle(floor.eulerAngles.y, transform.eulerAngles.y);
            }
            var now = seat.Value;
            if (now.Platform != next.Platform || (now.Position - next.Position).sqrMagnitude > 1e-6f ||
                Mathf.Abs(Mathf.DeltaAngle(now.Yaw, next.Yaw)) > .2f) seat.Value = next;
        }

        // Everybody else: NetworkTransform has already placed the body for this frame.
        private void Hold()
        {
            var s = seat.Value;
            var floor = Platforms.Get(s.Platform);
            float dt = Time.deltaTime;
            if (!floor)
            {
                // Walking free, or this machine has no such floor right now: slide from the last place on the
                // floor to where NetworkTransform shows the body.
                Drift = 0f;
                floorId = Platforms.None;
                if (glue <= 0f) return;
                glue = Mathf.MoveTowards(glue, 0f, dt / SlideSeconds);
                transform.position = Vector3.Lerp(transform.position, last, glue);
                return;
            }
            if (floorId != s.Platform)
            {
                floorId = s.Platform;
                shown = s.Position;
                shownYaw = s.Yaw;
            }
            else
            {
                float k = 1f - Mathf.Exp(-Follow * dt);
                shown = Vector3.Lerp(shown, s.Position, k);
                shownYaw = Mathf.LerpAngle(shownYaw, s.Yaw, k);
            }
            glue = Mathf.MoveTowards(glue, 1f, dt / SlideSeconds);
            last = floor.TransformPoint(shown);
            Drift = (transform.position - last).magnitude;
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, last, glue),
                Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, floor.eulerAngles.y + shownYaw, 0f), glue));
        }
    }
}
