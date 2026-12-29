using CaveTest;
using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // A limp body that still belongs to a player who is somewhere: it hangs by its hands on a rope, drifts in a strong
    // current, or lies under the monster. Physics has the body as in a fall (MinerTumble), only the place is given.
    // Every machine plays its own copy, so nothing more has to be sent.
    internal sealed class MinerLimp
    {
        internal enum Way { None, Hang, Drift, Lie }

        private const float Late = .18f;     // how far a wrist may be off its forearm, in metres
        private const float Grab = 5.5f;     // how fast a hand goes to a new place on the rope, metres per second

        private readonly Miner miner;
        private readonly Transform body;
        private readonly PlayerMovement movement;
        private readonly Vector3[] palms = new Vector3[2], ropes = new Vector3[2], wrists = new Vector3[2];
        private readonly Vector3[] rest = new Vector3[2];   // where a wrist sits on its forearm
        private readonly bool[] held = new bool[2];
        private float age;

        internal Ragdoll Rag { get; }
        internal Way Mode { get; private set; }
        internal float Miss { get; private set; }      // how far the worse hand is from the rope, in metres
        internal float Idle;                           // how long nothing has held it any more

        internal MinerLimp(Miner miner, Transform body, PlayerMovement movement, Way mode, Vector3 velocity)
        {
            this.miner = miner;
            this.body = body;
            this.movement = movement;
            Mode = mode;
            foreach (var arm in miner.pose.ua) arm.localScale = Vector3.one;
            var pose = miner.pose;
            pose.rise = pose.tuck = pose.fall = pose.land = pose.crouch = 0f;
            pose.walk.Stop();
            miner.transform.SetParent(null, true);
            Rag = new Ragdoll(miner, velocity, Vector3.zero);
            // It moves inside the capsule of its own player.
            foreach (var shape in body.GetComponentsInChildren<Collider>())
                if (shape.enabled) Rag.Ignore(shape);
            if (mode == Way.Hang) Rag.Hang();
            for (int i = 0; i < 2; i++)
            {
                wrists[i] = miner.pose.ha[i].position;
                rest[i] = miner.pose.ha[i].localPosition;
            }
        }

        internal void Turn(Way mode)
        {
            if (mode == Mode) return;
            Mode = mode;
            if (mode == Way.Hang) Rag.Hang();
            else LetGo();
        }

        // Physics steps.
        internal void Step()
        {
            float dt = Time.fixedDeltaTime;
            if (Mode == Way.Hang)
            {
                for (int i = 0; i < 2; i++)
                {
                    held[i] = CaveRig.Grip(body, movement.Holding, i, out palms[i], out ropes[i]);
                    if (!held[i]) { Rag.Loose(i); continue; }
                    var target = palms[i] - Hand(i) * MinerReach.Palm;
                    // The rope carries the hand along at any speed; only the reaching itself takes time.
                    if (age < .05f) wrists[i] = miner.pose.ha[i].position;
                    wrists[i] += Vector3.ClampMagnitude(movement.CarriedSpeed * dt, 1f);
                    wrists[i] = Vector3.MoveTowards(wrists[i], target, Grab * dt);
                    Rag.Pin(i, wrists[i]);
                }
                Rag.Face(body.rotation, .10f);
            }
            else if (Mode != Way.None)
            {
                bool drift = Mode == Way.Drift;
                if (drift) Rag.Float(.96f);
                var off = body.position + Vector3.up * (drift ? .95f : .22f) - Rag.Hips.position;
                if (!drift && Mathf.Abs(off.y) < .8f) off.y = 0f;
                if (off.magnitude > 3f) Rag.Shift(off);
                else if (off.magnitude > .12f)
                {
                    var speed = Rag.Hips.linearVelocity;
                    if (off.y == 0f) speed.y = 0f;
                    Rag.Throw(Vector3.ClampMagnitude((Vector3.ClampMagnitude(off * 5f, 9f) - speed) * .2f, 1.4f), Vector3.zero);
                }
            }
            age += dt;
        }

        // After physics has drawn the body: the fists close around the rope.
        internal void Fists()
        {
            Wrists();
            Miss = 0f;
            if (Mode != Way.Hang) return;
            for (int i = 0; i < 2; i++)
            {
                if (!held[i] || !CaveRig.Grip(body, movement.Holding, i, out palms[i], out ropes[i])) continue;
                var hand = Hand(i);
                var wrist = miner.pose.ha[i];
                wrist.rotation = hand * miner.pose.arm[i, 2];
                // Physics draws the body a step late, and at full swing that is a hand's breadth. The fist stays on the rope.
                if (age > .4f) wrist.position += Vector3.ClampMagnitude(palms[i] - wrist.position - hand * MinerReach.Palm, Late);
                if (age > .4f) Miss = Mathf.Max(Miss, Vector3.Distance(wrist.position + hand * MinerReach.Palm, palms[i]));
            }
        }

        private Quaternion Hand(int side) =>
            MinerReach.Fist(miner.pose.ha[side].position - miner.pose.la[side].position, held[side] ? ropes[side] : Vector3.up);

        private void Wrists()
        {
            for (int i = 0; i < 2; i++) miner.pose.ha[i].localPosition = rest[i];
        }

        // Somebody else goes on with this body.
        internal void LetGo()
        {
            Wrists();
            Rag.Loose();
        }

        internal void End()
        {
            LetGo();
            Rag.End();
        }
    }
}
