using CaveTest;
using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // How the wardrobe miner looks while something of the cave carries it: hands on the rope, the cart or its rim, and
    // a body that lies in the water.
    public sealed partial class PlayerMiner
    {
        private float grip, afloat;

        private HoldKind Holds => movement ? movement.Holding.Kind : HoldKind.None;
        // The feet do not walk now.
        private bool Carried => Holds is HoldKind.Rope or HoldKind.Descent or HoldKind.CartRide or HoldKind.Swim;

        private void Hang(MinerPose pose, float k)
        {
            if (Holds is HoldKind.Rope or HoldKind.Descent) pose.tuck = Mathf.Lerp(pose.tuck, .75f, k);
            else if (Holds == HoldKind.Swim) pose.fall = Mathf.Lerp(pose.fall, .8f, k);
        }

        // After the pose of the arms is known. Each hand takes the point the thing offers it.
        private void HoldOn(Miner target, float dt, bool own)
        {
            var hold = movement.Holding;
            bool swims = hold.Kind == HoldKind.Swim;
            if (own || target == miner)
            {
                bool hands = hold.Kind is HoldKind.Rope or HoldKind.Descent or HoldKind.CartPush or HoldKind.CartRide;
                grip = Mathf.MoveTowards(grip, hands ? 1f : 0f, dt * 6f);
                float pace = new Vector2(velocity.x, velocity.z).magnitude;
                afloat = Mathf.MoveTowards(afloat, swims ? Mathf.Clamp01(.25f + pace * .4f) : 0f, dt * 2.2f);
            }
            var body = target.transform;
            if (!own && afloat > 0f && !health.OnBack)
            {
                // The body leans forward around the chest, so the head stays above the water.
                var pivot = transform.position + Vector3.up * 1.35f;
                var lean = Quaternion.AngleAxis(58f * Mathf.SmoothStep(0f, 1f, afloat), transform.right);
                var foot = transform.position + Vector3.up * sole;
                body.SetPositionAndRotation(pivot + lean * (foot - pivot), lean * transform.rotation);
            }
            if (grip <= 0f) return;
            for (int side = 0; side < 2; side++)
            {
                if (side == 0 && carry.Occupied) continue;   // an ore stays in the right hand
                if (!CaveRig.Grip(transform, hold, side, out var palm, out var axis)) continue;
                if (own) target.pose.ua[side].localScale = Vector3.one;
                float outward = side == 0 ? 1f : -1f;
                var pole = transform.right * (.7f * outward) - transform.up * .8f - transform.forward * .2f;
                bool across = hold.Kind == HoldKind.CartPush;
                MinerReach.Reach(target.pose, side, palm, across && side == 1 ? -axis : axis, true, pole, grip);
            }
        }
    }
}
