using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The body in a bed of the crew quarters: on its back, the head on the pillow. Every machine does this by itself
    // from INight.BedOf. The owner looks up from the pillow.
    public sealed partial class PlayerMiner
    {
        // Along the bed from the middle of the mattress, and above it.
        private const float FeetOut = .98f, BackUp = .13f, EyesIn = -.5f, EyesUp = .36f, Gaze = -24f;
        private bool bedded;

        private bool Lie()
        {
            var night = GameServices.Night;
            var world = GameServices.World;
            int room = night != null && world != null && health.IsAlive ? night.BedOf(OwnerClientId) : -1;
            if (room < 0)
            {
                if (bedded)
                {
                    bedded = false;
                    Back();
                    if (IsOwner) view.Eyes.nearClipPlane = near;
                }
                return false;
            }
            if (!bedded)
            {
                bedded = true;
                after = -1f;
                Still();
                foreach (var arm in miner.pose.ua) arm.localScale = Vector3.one;
                var pose = miner.pose;
                pose.rise = pose.fall = pose.tuck = pose.crouch = pose.land = 0f;
                if (IsOwner) view.Eyes.nearClipPlane = .03f;
            }
            miner.Play("Idle");
            world.GetBed(room, out var bed, out float yaw);
            var ahead = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            miner.transform.SetPositionAndRotation(bed + ahead * FeetOut + Vector3.up * BackUp, Quaternion.LookRotation(Vector3.up, -ahead));
            return true;
        }

        // The own eyes, after everything else has moved the camera.
        private void Rest()
        {
            GameServices.World.GetBed(GameServices.Night.BedOf(OwnerClientId), out var bed, out float yaw);
            var turn = Quaternion.Euler(0f, yaw, 0f);
            float breath = Mathf.Sin(Time.time * 1.3f);
            view.Eyes.transform.SetPositionAndRotation(bed + turn * new Vector3(0f, 0f, EyesIn) + Vector3.up * (EyesUp + .006f * breath),
                turn * Quaternion.Euler(Gaze + .4f * breath, 0f, 0f));
        }
    }
}
