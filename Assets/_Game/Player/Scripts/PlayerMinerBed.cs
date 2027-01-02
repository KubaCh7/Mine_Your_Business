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

        // Money is kept in bed: the stack lies on the belly and the hand that held it stays on its side.
        private void Clutch(int side, OreItem cash)
        {
            if (!cash || cash.Amount <= 0) return;
            IHandItem item = cash;
            var body = miner.transform;
            var pose = miner.pose;
            var outside = side == 0 ? body.right : -body.right;
            // The body lies on its back, so its front is up. Long side of the notes along the body.
            var middle = Vector3.Lerp(pose.hips.position, pose.chest.position, .5f) + Vector3.up * (pose.FrontDepth + item.Size.y * .5f) + outside * (item.Size.z * .5f + .01f);
            var turn = Quaternion.LookRotation(body.right, Vector3.up);
            var out01 = (outside + Vector3.up * .3f).normalized;
            var palm = middle + out01 * HandItems.Surface(item, turn, out01);
            MinerReach.Reach(pose, side, palm, out01, false, outside * .9f - Vector3.up * .4f - body.up * .3f, 1f);
            item.Visual.SetPositionAndRotation(middle - turn * item.Middle, turn);
            item.Visual.localScale = Vector3.one;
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
