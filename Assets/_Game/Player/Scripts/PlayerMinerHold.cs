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
        private Vector2 tilt;

        // How far the worse of the two hands is from what it holds, in metres. For the automated test.
        internal float GripMiss { get; private set; }

        private HoldKind Holds => movement ? movement.Holding.Kind : HoldKind.None;
        // The feet do not walk now.
        private bool Carried => Holds is HoldKind.Rope or HoldKind.Descent or HoldKind.CartRide or HoldKind.Swim;

        private void Hang(MinerPose pose, float k)
        {
            if (Holds == HoldKind.Swim) pose.fall = Mathf.Lerp(pose.fall, .8f, k);
            if (Holds != HoldKind.Fly) return;
            // Balancing: arms and legs flail, and close to the ground the legs reach for it.
            bool near = Physics.Raycast(transform.position + Vector3.up * .2f, Vector3.down, 1.9f, MinerBody.Solid, QueryTriggerInteraction.Ignore);
            pose.fall = Mathf.Lerp(pose.fall, near && velocity.y < 0f ? .15f : .95f, k);
            pose.rise = Mathf.Lerp(pose.rise, 0f, k);
            pose.tuck = Mathf.Lerp(pose.tuck, 0f, k);
        }

        // ---------- limp ----------

        private MinerLimp limp;
        private int backAt = -9;
        internal bool IsLimp => limp != null;
        internal bool HangsUp => limp != null && limp.Rag.Upright > .5f;

        // What makes the body hang loose although nobody has thrown it.
        private MinerLimp.Way Wanted
        {
            get
            {
                if (!health.IsAlive || health.Grabbed) return MinerLimp.Way.None;
                // The owner's own view of the monster's knock-down stays what it is.
                if (health.Down) return IsOwner ? MinerLimp.Way.None : MinerLimp.Way.Lie;
                var hold = movement.Holding;
                if (hold.Kind == HoldKind.Rope) return MinerLimp.Way.Hang;
                return hold.Kind == HoldKind.Swim && hold.Fast ? MinerLimp.Way.Drift : MinerLimp.Way.None;
            }
        }

        // True while physics has the body.
        private bool Limp(float dt)
        {
            var way = Wanted;
            if (limp == null)
            {
                // Unity takes the parts of the last ragdoll away at the end of a frame.
                if (way == MinerLimp.Way.None || Time.frameCount <= backAt + 1) return false;
                var start = way == MinerLimp.Way.Lie ? -health.FallFacing * 3.5f + Vector3.up * 1.6f : movement.CarriedSpeed;
                limp = new MinerLimp(miner, transform, movement, way, Vector3.ClampMagnitude(start, 9f));
                return true;
            }
            limp.Turn(way);
            if (way != MinerLimp.Way.None) { limp.Idle = 0f; return true; }
            // The host's word that it was thrown off comes a moment later than the end of the hold.
            limp.Idle += dt;
            bool falls = health.IsAlive && !health.Grabbed && movement.Holding.Kind == HoldKind.None &&
                !Physics.Raycast(transform.position + Vector3.up * .2f, Vector3.down, .7f, MinerBody.Solid, QueryTriggerInteraction.Ignore);
            if (falls && limp.Idle < .4f) return true;
            EndLimp();
            return false;
        }

        private void EndLimp()
        {
            if (limp == null) return;
            limp.End();
            limp = null;
            Back();
        }

        // ---------- climbing ----------

        private readonly MinerClimb climb = new();
        // Its own hands are drawn closer to the eyes' place than the rest of the time, or they would not reach the rope.
        private const float ClimbShift = .14f;
        // And the whole body hangs that much higher there: the eyes are so close to the rope that they would look over the fists.
        private const float ClimbLift = .24f;
        internal bool Climbs => climb.On;

        private void Climb(float dt) => climb.Tick(movement.Holding, Holds == HoldKind.Descent && !health.OnBack && !health.Grabbed,
            transform.position.y, velocity.y, carry.Occupied, dt);

        // After the pose of the arms is known. Each hand takes the point the thing offers it.
        private void HoldOn(Miner target, float dt, bool own)
        {
            var hold = movement.Holding;
            bool swims = hold.Kind == HoldKind.Swim;
            if (own || target == miner)
            {
                bool hands = hold.Kind is HoldKind.CartPush or HoldKind.CartRide;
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
            climb.Apply(target.pose, body, own, own ? ClimbLift * climb.Weight : 0f);
            GripMiss = climb.Miss;
            var tip = movement.Holding.Lean;
            tilt = Vector2.Lerp(tilt, tip, 1f - Mathf.Exp(-14f * dt));
            if (tilt.sqrMagnitude > .0004f && !health.OnBack)
            {
                // The whole body tips around its hips.
                var pivot = transform.position + Vector3.up * .85f;
                var turn = Quaternion.AngleAxis(tilt.magnitude * Mathf.Rad2Deg, new Vector3(tilt.y, 0f, -tilt.x));
                body.SetPositionAndRotation(pivot + turn * (body.position - pivot), turn * body.rotation);
                if (own)
                {
                    var eyes = view.Eyes.transform;
                    var part = Quaternion.AngleAxis(tilt.magnitude * .6f * Mathf.Rad2Deg, new Vector3(tilt.y, 0f, -tilt.x));
                    eyes.SetPositionAndRotation(pivot + part * (eyes.position - pivot), part * eyes.rotation);
                }
            }
            if (grip <= 0f) return;
            for (int side = 0; side < 2; side++)
            {
                if (side == 0 && carry.Occupied) continue;   // an ore stays in the right hand
                if (!CaveRig.Grip(transform, hold, side, out var palm, out var axis)) continue;
                if (own) target.pose.ua[side].localScale = Vector3.one;
                float outward = side == 0 ? 1f : -1f;
                var pole = transform.right * (.7f * outward) - transform.up * .8f - transform.forward * .2f;
                var got = MinerReach.Reach(target.pose, side, palm, axis, true, pole, grip);
                if (grip >= 1f) GripMiss = Mathf.Max(GripMiss, Vector3.Distance(got, palm));
            }
        }
    }
}
