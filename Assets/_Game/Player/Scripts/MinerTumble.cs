using CaveTest;
using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // One fall of a player as this machine plays it: the ragdoll of the solo game (Ragdoll, MinerBody) on a network
    // player. The owner sees it from the eyes of the body, pushes itself with the keys and gets up. The others drop
    // their own copy and keep it near the place the owner reports.
    internal sealed class MinerTumble
    {
        internal enum State { Lying, Standing, Over }

        // The same times as in MinerBody.
        private const float Limp = .8f, Flop = 1.4f, Rise = 2.1f;

        private readonly Miner miner;
        private readonly Transform body;
        private readonly PlayerHealth health;
        private readonly bool own;
        private readonly Transform eyes;
        private readonly Vector3 eyesFrom, began;
        private readonly bool inCave;
        private readonly Ragdoll rag;
        private float age, free = -1f, up = -1f, wait, yaw, pitch;
        private Vector2 look;
        private Quaternion view;

        internal readonly Eyelids Lids;
        internal double Start;
        internal PlayerHealth.ThrowKind Kind;
        // The body has lain long enough, fell out of the world, or its cave is gone.
        internal bool Gone { get; private set; }
        internal float Yaw => yaw;
        internal float Pitch => pitch;
        internal float Age => age;
        internal Vector3 Hips => rag.Hips.position;

        internal MinerTumble(Miner miner, Transform body, PlayerHealth health, bool own, Transform eyes, Eyelids lids, Ragdoll limp)
        {
            this.miner = miner;
            this.body = body;
            this.health = health;
            this.own = own;
            this.eyes = eyes;
            Lids = lids;
            var thrown = health.Thrown;
            Start = thrown.Start;
            Kind = thrown.Kind;
            began = body.position;
            yaw = body.eulerAngles.y;
            inCave = InCave;
            if (own)
            {
                eyesFrom = eyes.position;
                view = eyes.rotation;
                Inp.down = true;
                lids.Clear();
            }
            foreach (var arm in miner.pose.ua) arm.localScale = Vector3.one;
            var pose = miner.pose;
            pose.rise = pose.tuck = pose.fall = pose.land = pose.crouch = 0f;
            pose.walk.Stop();
            // A networked object moves with its owner, the falling body does not.
            miner.transform.SetParent(null, true);
            if (limp != null)
            {
                // It hung or floated already: the same body flies on.
                rag = limp;
                rag.Loose();
                rag.Fling(thrown.Velocity);
                return;
            }
            // The same twist on every machine.
            var random = new System.Random((int)((long)(thrown.Start * 1000d) & 0x7fffffff));
            rag = new Ragdoll(miner, thrown.Velocity, miner.transform.right * (1.2f + (float)random.NextDouble()) +
                                                      miner.transform.up * (-1.5f + 3f * (float)random.NextDouble()));
        }

        private static bool InCave => GameServices.World != null && GameServices.World.CaveReady;
        private static float Ease(float x) => Mathf.SmoothStep(0f, 1f, x);
        private float Power => up < 0f ? 0f : Ease(up / 1.2f);
        private Quaternion Facing => own ? Quaternion.Euler(0f, yaw, 0f) : body.rotation;

        // Once a frame, before the camera's children follow it.
        internal State Tick(float dt)
        {
            age += dt;
            var hips = Hips;
            if (Kind == PlayerHealth.ThrowKind.Death) Vanish();
            if (Kind != PlayerHealth.ThrowKind.Fall)
            {
                if (!own) return State.Lying;
                if (Kind == PlayerHealth.ThrowKind.Knockout) Follow(began.y - 1f);
                Lids.Dying(age);
                if (age <= Eyelids.Dead) See(dt);
                return age > Eyelids.Dead ? State.Over : State.Lying;
            }
            if (!own)
            {
                if (health.Rising) up = Mathf.Max(0f, up) + dt;
                if (up >= 0f) rag.Feet(1f - Mathf.Exp(-dt * 9f * Power), Facing);
                return State.Lying;
            }

            bool near = rag.Ground(.75f, out _);
            var speed = rag.Hips.linearVelocity.magnitude;
            var world = GameServices.World;
            // Water carries the body at once. Whoever falls out of the world starts again where the fall began.
            if (world != null && hips.y + .3f < world.WaterAt(hips) || hips.y < began.y - 90f) return State.Standing;
            if (free < 0f)
            {
                if (age > Limp && near && (speed < 2.5f || age > 2.6f) || age > 7f) free = 0f;
            }
            else
            {
                free += dt;
                Struggle(dt, near);
            }
            if (up < 0f && free > Flop && (near && speed < 2.2f || free > 3.2f))
            {
                up = 0f;
                yaw = Quaternion.LookRotation(Ahead(rag.HeadTurn)).eulerAngles.y;
                pitch = 0f;
                health.ShowRising(true);
            }
            if (up >= 0f)
            {
                up += dt;
                var turn = Inp.LieLook;
                yaw += turn.x;
                pitch = Mathf.Clamp(pitch - turn.y, -88f, 88f);
                rag.Feet(1f - Mathf.Exp(-dt * 9f * Power), Facing);
            }
            Follow(float.NegativeInfinity);
            See(dt);
            return up > Rise && rag.Upright > .9f && rag.Ground(1.1f, out _) || up > 4.2f ? State.Standing : State.Lying;
        }

        // The dead body just lies there.
        internal void Rest(float dt)
        {
            age += dt;
            Vanish();
        }

        private void Vanish()
        {
            if (Gone || Hips.y > began.y - 90f && InCave == inCave) return;
            Gone = true;
            miner.gameObject.SetActive(false);
        }

        internal void Step()
        {
            if (Kind == PlayerHealth.ThrowKind.Fall && up >= 0f) rag.Drive(Power, Ease((up - .8f) / 1.2f), Facing, own ? Want() * (2.2f * Power) : Vector3.zero);
            if (Kind == PlayerHealth.ThrowKind.Death) { Settle(); return; }
            if (own) return;
            // Two machines never play the same fall, so the copy is drawn to the place the owner reports.
            var off = body.position - Hips;
            if (Mathf.Abs(off.y) < 1.4f) off.y = 0f;
            if (off.magnitude < .15f) return;
            var pull = Vector3.ClampMagnitude(off * 5f, 9f) - new Vector3(rag.Hips.linearVelocity.x, off.y == 0f ? 0f : rag.Hips.linearVelocity.y, rag.Hips.linearVelocity.z);
            rag.Throw(Vector3.ClampMagnitude(pull * .2f, 1.2f), Vector3.zero);
        }

        // The host's body decides where the dead one lies. The copies of the others are drawn there and stay.
        private void Settle()
        {
            if (Gone) return;
            if (health.IsServer) { health.ServerRemains(Hips); return; }
            if (health.Remains == Vector3.zero) return;
            var off = health.Remains - Hips;
            float far = off.magnitude;
            if (far < .08f) return;
            if (far > 2.5f) { rag.Shift(off); return; }
            var pull = Vector3.ClampMagnitude(off * 4f, 6f) - rag.Hips.linearVelocity;
            if (Mathf.Abs(off.y) < .15f) pull.y = 0f;
            rag.Throw(Vector3.ClampMagnitude(pull * .2f, 1f), Vector3.zero);
        }

        // The place to stand: the ground under the hips, or the nearest free spot around it.
        internal Vector3 Spot() => MinerBody.Spot(Hips + Facing * new Vector3(0f, 0f, .24f), began);

        // Gives the body back to the animation. It blends out of the way it lies now.
        internal void End()
        {
            if (miner) miner.gameObject.SetActive(true);
            rag.End();
            if (own) Inp.down = false;
        }

        // The networked player goes where its body lies, so the others, the monster and the world know where it is.
        private void Follow(float lowest)
        {
            var at = Hips;
            at.y = Mathf.Max(lowest, rag.Ground(1.6f, out float ground) ? ground : at.y - .9f);
            body.SetPositionAndRotation(at, Facing);
        }

        private Vector3 Want()
        {
            var keys = Vector2.ClampMagnitude(Inp.LieMove, 1f);
            if (up >= 0f) return Facing * new Vector3(keys.x, 0f, keys.y);
            var ahead = Ahead(view);
            return ahead * keys.y + Vector3.Cross(Vector3.up, ahead) * keys.x;
        }

        private void Struggle(float dt, bool near)
        {
            wait -= dt;
            if (!near || wait > 0f) return;
            var want = Want();
            var roll = Vector3.Cross(Vector3.up, want) * 2.5f;
            if (Inp.LieJump)
            {
                rag.Throw(Vector3.up * 3.4f + want * 1.5f, roll);
                wait = .9f;
                if (up >= 0f) up = Mathf.Max(0f, up - .7f);
            }
            else if (up < 0f && want.sqrMagnitude > .04f)
            {
                rag.Throw(want * 1.5f + Vector3.up * .9f, roll);
                wait = .5f;
            }
        }

        // The camera sits in the head and turns with it. With the strength the look comes back under the mouse.
        private void See(float dt)
        {
            if (up < 0f)
            {
                var turn = Inp.LieLook;
                look = new Vector2(Mathf.Clamp(look.x + turn.x, -55f, 55f), Mathf.Clamp(look.y - turn.y, -45f, 45f));
            }
            else look = Vector2.MoveTowards(look, Vector2.zero, dt * 60f);
            var head = rag.HeadTurn;
            view = Quaternion.Slerp(view, head * Quaternion.Euler(look.y, look.x, 0f), 1f - Mathf.Exp(-dt * (age < .4f ? 9f : 15f)));
            eyes.rotation = Quaternion.Slerp(view, Quaternion.Euler(pitch, yaw, 0f), up < 0f ? 0f : Ease((up - .6f) / 1.3f));
            // The eye is ahead of the middle of the head, but never behind a wall or under the ground.
            var middle = miner.pose.head.position + head * new Vector3(0f, .2f, 0f);
            var forward = head * new Vector3(0f, .06f, .13f);
            float far = forward.magnitude;
            if (Physics.SphereCast(middle, .08f, forward / far, out var hit, far, MinerBody.Solid, QueryTriggerInteraction.Ignore)) far = hit.distance;
            var spot = middle + forward.normalized * far;
            if (Physics.Raycast(spot + Vector3.up * .3f, Vector3.down, out hit, .4f, MinerBody.Solid, QueryTriggerInteraction.Ignore))
                spot.y = Mathf.Max(spot.y, hit.point.y + .1f);
            eyes.position = Vector3.Lerp(eyesFrom, spot, Ease(age / .25f));
        }

        private static Vector3 Ahead(Quaternion q)
        {
            var forward = q * Vector3.forward;
            if (Mathf.Abs(forward.y) > .7f) forward = q * Vector3.up * (forward.y < 0f ? 1f : -1f);
            forward.y = 0f;
            return forward.sqrMagnitude > 1e-4f ? forward.normalized : Vector3.forward;
        }
    }
}
