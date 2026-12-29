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

        // How far the worse of the two hands is from what it holds, in metres. For the automated test.
        internal float GripMiss { get; private set; }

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
            GripMiss = 0f;
            // The owner looks out over its own hands, so on a rope they come up a little into the picture.
            float raise = own ? .17f : 0f;
            if (grip <= 0f) return;
            if (hold.Kind is HoldKind.Rope or HoldKind.Descent) Closer(target, hold, raise);
            for (int side = 0; side < 2; side++)
            {
                if (side == 0 && carry.Occupied) continue;   // an ore stays in the right hand
                if (!CaveRig.Grip(transform, hold, side, raise, out var palm, out var axis)) continue;
                if (own) target.pose.ua[side].localScale = Vector3.one;
                float outward = side == 0 ? 1f : -1f;
                var pole = transform.right * (.7f * outward) - transform.up * .8f - transform.forward * .2f;
                var got = MinerReach.Reach(target.pose, side, palm, axis, true, pole, grip);
                if (grip >= 1f) GripMiss = Mathf.Max(GripMiss, Vector3.Distance(got, palm));
            }
        }

        // The arms are short: the body leans in until both hands can get to the rope.
        private void Closer(Miner target, Hold hold, float raise)
        {
            float need = 0f;
            var toward = Vector3.zero;
            for (int side = 0; side < 2; side++)
            {
                if (!CaveRig.Grip(transform, hold, side, raise, out var palm, out _)) continue;
                var pose = target.pose;
                float arm = .92f * (Vector3.Distance(pose.ua[side].position, pose.la[side].position) +
                    Vector3.Distance(pose.la[side].position, pose.ha[side].position));
                var gap = palm - pose.ua[side].position;
                float room = Mathf.Sqrt(Mathf.Max(0f, arm * arm - gap.y * gap.y));
                gap.y = 0f;
                if (gap.magnitude - room <= need) continue;
                need = gap.magnitude - room;
                toward = gap.normalized;
            }
            target.transform.position += toward * (Mathf.Min(need, .35f) * grip);
        }
    }
}
