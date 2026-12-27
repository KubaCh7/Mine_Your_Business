using UnityEngine;

namespace MineYourBusiness.Monsters
{
    // Local contact animation from the host's replicated pose, activity and anger.
    public sealed class MonsterMotion : MonoBehaviour
    {
        [System.Serializable]
        private class Limb
        {
            public Transform upper, lower, claw;
            [System.NonSerialized] public Vector3 planted, from, to, probeTip;
            [System.NonSerialized] public float progress, probing;
            [System.NonSerialized] public bool stepping;
            [System.NonSerialized] public Collider support;
        }

        [System.Serializable]
        private class Ear
        {
            public Transform root, fold, tip, vein, trail, drop;
            [System.NonSerialized] public Vector3 velocity, direction;
        }

        [System.Serializable]
        private class BodyEar
        {
            public Transform root, fold;
            public float angle;
            [System.NonSerialized] public float lift, tipLift;
        }

        [SerializeField] private Transform spine, head, jaw;
        [SerializeField] private BodyEar[] bodyEars;
        private MonsterAI.ProbePose probe;
        private float gaze, gazeSpeed, twist, shift;
        [SerializeField] private Limb[] limbs;
        [SerializeField] private Ear[] ears;
        private MonsterAI brain;
        private MonsterFoley sounds;
        private Vector3 previous, rest;
        private Quaternion previousRotation;
        private float phase, pace, focus, blood, turn, search, brace, lunge, upright, swing;
        private bool placed;
        private readonly RaycastHit[] contacts = new RaycastHit[12];

        private void Awake()
        {
            brain = GetComponent<MonsterAI>();
            sounds = new MonsterFoley(brain.Settings);
            rest = spine.localPosition;
        }

        private void OnEnable() => placed = false;
        private void OnDisable() => sounds?.Clear();
        internal void Roar() => sounds.Roar(jaw.position);

        private void LateUpdate()
        {
            if (!brain.IsSpawned || Time.deltaTime <= 0) return;
            float dt = Mathf.Min(.05f, Time.deltaTime);
            var displacement = transform.position - previous;
            float distance = displacement.magnitude;
            if (distance > 1) placed = false;
            float blend = 1 - Mathf.Exp(-14 * dt);
            float yaw = placed ? Vector3.SignedAngle(previousRotation * Vector3.forward,
                transform.forward, transform.up) : 0;
            turn = Mathf.Lerp(turn, Mathf.Clamp(yaw / (dt * 240), -1, 1), blend);
            previousRotation = transform.rotation;
            previous = transform.position;
            if (!placed) distance = 0;
            pace = Mathf.Lerp(pace, Mathf.Clamp01(distance / dt / 4.7f), blend);
            phase = Mathf.Repeat(phase + distance * 3.34f + Mathf.Abs(yaw) * .019f, 2 * Mathf.PI);
            var state = brain.State;
            bool probing = state == MonsterAI.Activity.Probe;
            probe = probing ? brain.Probe : default;
            sounds.Feel(probe);
            gaze = Mathf.SmoothDamp(gaze, probe.lookYaw, ref gazeSpeed, .13f, 380, dt);
            twist = Mathf.Lerp(twist, gaze * .34f, 1 - Mathf.Exp(-10 * dt));
            shift = Mathf.Lerp(shift, (probe.limb % 2 == 0 ? 1 : -1) * probe.weight, blend);
            bool charging = state == MonsterAI.Activity.Charge;
            bool striking = state == MonsterAI.Activity.Strike;
            focus = Mathf.Lerp(focus, state == MonsterAI.Activity.Listen || state == MonsterAI.Activity.Stalk || probing ? 1 : 0, blend);
            search = Mathf.Lerp(search, probing ? 1 : 0, blend);
            upright = Mathf.Lerp(upright, Mathf.InverseLerp(.16f, .94f, transform.up.y) * (1 - .74f * search), blend);
            brace = Mathf.Lerp(brace, state == MonsterAI.Activity.Brace || striking ? 1 : 0, blend);
            float thrust = striking ? Mathf.InverseLerp(.56f, 1, brain.Age / brain.Settings.strikeWindup) : 0;
            lunge = Mathf.Lerp(lunge, charging ? .8f : thrust, 1 - Mathf.Exp(-32 * dt));
            blood = Mathf.Lerp(blood, brain.Anger, 1 - Mathf.Exp(-6 * dt));
            float breath = sounds.Breathe(jaw.position, blood, dt) * (1 + .38f * blood);
            swing = Mathf.Sin(phase) * Mathf.Sqrt(pace);
            float roll = Mathf.Cos(phase) * Mathf.Sqrt(pace);
            float rise = .94f * upright - .22f * search - .27f * brace - .17f * lunge;
            spine.localPosition = rest + new Vector3(.105f * roll + .075f * shift,
                rise + breath * .033f + .075f * Mathf.Cos(2 * phase) * pace + focus * .09f - .09f * pace,
                .16f * pace - .18f * brace + .44f * lunge);
            spine.localRotation = Quaternion.Euler(-54f * upright + 12 * pace + 13 * search + 17 * lunge,
                twist - 13 * swing - 14 * brace + 22 * lunge, 6 * roll - 7 * turn - 5 * shift);
            head.localRotation = Quaternion.Euler(52 * upright + 3 * breath - 6 * focus - 9 * pace,
                11 * swing + 21 * turn, 12 * focus - 12 * turn + 2 * breath + 8 * shift);
            head.rotation = Quaternion.AngleAxis(Mathf.Clamp(gaze - twist, -78, 78), transform.up) * head.rotation;
            jaw.localRotation = Quaternion.Euler(6 + 3 * breath + 26 * blood + 26 * lunge +
                sounds.Gape * (34 - 19 * lunge), 0, 0);
            for (int i = 0; i < ears.Length; i++) AnimateEar(ears[i], i == 0 ? -1 : 1, dt, breath);
            AnimateBodyEars(dt, breath);
            for (int i = 0; i < limbs.Length; i++) AnimateLimb(limbs[i], i, dt);
            placed = true;
        }

        private void AnimateBodyEars(float dt, float breath)
        {
            var cue = brain.EarCue;
            float age = brain.CueAge;
            float bearing = Mathf.Atan2(cue.x, cue.z) * Mathf.Rad2Deg;
            float strength = Mathf.Abs(cue.w);
            bool near = cue.w < 0;
            float arc = 23 + 78 * strength * strength + (near ? 16 : 0);
            foreach (var ear in bodyEars)
            {
                float angle = Mathf.Abs(Mathf.DeltaAngle(bearing, ear.angle));
                float time = age - .0014f * angle;
                float envelope = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(brain.Settings.earHold,
                    brain.Settings.earHold + brain.Settings.earRelax, time));
                float response = Mathf.InverseLerp(arc + 10, arc - 10, angle);
                // Stay cocked towards the last nearby rustle while feeling around in the dark.
                if (near) envelope = Mathf.Max(envelope, search * .59f);
                float flick = Mathf.Sin(17 * age + ear.angle * .033f);
                float target = time < 0 || strength == 0 ? 0 : response * envelope *
                    (.74f + .26f * strength + (near ? .09f * flick : 0));
                if (strength < .18f) target *= .46f;
                if (!placed) ear.tipLift = ear.lift = 0;
                ear.lift = Mathf.Lerp(ear.lift, target, 1 - Mathf.Exp(-(target > ear.lift ? 16 : 5) * dt));
                ear.tipLift = Mathf.Lerp(ear.tipLift, ear.lift, 1 - Mathf.Exp(-12 * dt));
                // The membrane unfolds after its base and sags against the ribs in silence.
                float tilt = Mathf.Lerp(157, 24, ear.lift) + 3 * breath + 5 * swing;
                ear.root.rotation = transform.rotation * Quaternion.Euler(tilt, ear.angle + twist, 0);
                ear.fold.localRotation = Quaternion.Euler(19 - 28 * ear.tipLift + 72 * (ear.lift - ear.tipLift),
                    0, 4 * breath + 8 * turn);
            }
        }

        private void AnimateEar(Ear ear, float side, float dt, float breath)
        {
            // The base orients towards a pulse. The long loose end lags turns and hangs in world gravity.
            ear.root.localRotation = Quaternion.Euler(-28 + 19 * focus + 4 * breath,
                side * 12, -side * (55 - 26 * focus + 8 * pace) - 7 * turn);
            Vector3 down = Vector3.down + transform.right * (side * .27f + turn * .48f)
                - transform.forward * (.21f + .82f * pace) + transform.up * .12f;
            // Keep the fold outside the wall when inverted or climbing sideways.
            if (Vector3.Dot(down, transform.up) < -.8f)
                down = Vector3.ProjectOnPlane(down, transform.up) - transform.up * .8f;
            if (!placed) { ear.direction = down.normalized; ear.velocity = Vector3.zero; }
            ear.velocity += (down.normalized - ear.direction) * (130 * dt);
            ear.velocity *= Mathf.Exp(-12 * dt);
            ear.direction = (ear.direction + ear.velocity * dt).normalized;
            ear.fold.rotation = Quaternion.FromToRotation(ear.root.up, ear.direction) * ear.root.rotation;
            ear.tip.localRotation = Quaternion.Euler(14 + 10 * breath + 15 * pace, 0, side * 8 + 22 * turn);

            // Reveal the blood from the fold to the tip, then retract in the reverse order.
            float flow = Mathf.InverseLerp(.05f, .24f, blood);
            float drip = Mathf.InverseLerp(.19f, .33f, blood);
            Reveal(ear.vein, flow);
            Reveal(ear.trail, drip);
            Reveal(ear.drop, Mathf.InverseLerp(.23f, .62f, blood) * (1.1f + .2f * breath), true);
            ear.drop.rotation = Quaternion.identity;
        }

        private static void Reveal(Transform part, float amount, bool uniform = false)
        {
            bool visible = amount > .005f;
            if (part.gameObject.activeSelf != visible) part.gameObject.SetActive(visible);
            if (visible) part.localScale = uniform ? Vector3.one * amount : new Vector3(1, amount, 1);
        }

        private bool Probe(Vector3 origin, Vector3 direction, float reach, out Vector3 result, out Collider surface)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, contacts, reach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            result = default;
            surface = null;
            for (int i = 0; i < count; i++)
            {
                var hit = contacts[i];
                if (hit.distance >= nearest || !CrawlRoute.Surface(hit.collider)) continue;
                result = hit.point + hit.normal * .02f;
                surface = hit.collider;
                nearest = hit.distance;
            }
            return nearest < float.MaxValue;
        }

        private Vector3 Anchor(Vector3 target, out Collider surface)
        {
            // Catch a wall before planting through it, and wrap a free foot around a convex lip.
            Vector3 up = transform.up;
            Vector3 reach = target - transform.position;
            if (Probe(transform.position, reach.normalized, reach.magnitude, out var hit, out surface)) return hit;
            if (Probe(target + up * .32f, -up, 1.2f, out hit, out surface)) return hit;
            if (Probe(target - up * .64f, -reach.normalized, reach.magnitude, out hit, out surface)) return hit;
            return transform.position + reach * .48f - up * .4f;
        }

        private void AnimateLimb(Limb limb, int i, float dt)
        {
            int row = i / 2;
            float side = i % 2 == 0 ? -1 : 1;
            float z = .72f - row * .49f;
            Vector3 socket = spine.TransformPoint(side * .30f, .04f, z * .49f);
            bool arm = row < 2;
            float gait = upright * (arm ? 1 : .75f);
            Vector3 neutral = transform.TransformPoint(side * Mathf.Lerp(1.05f, row == 2 ? .54f : .38f, gait),
                0, Mathf.Lerp(z, row == 2 ? .28f : -.39f, gait));
            if (!placed)
            {
                limb.planted = Anchor(neutral, out limb.support);
                limb.probing = 0;
                limb.stepping = false;
            }
            float error = (limb.planted - (neutral - transform.up * .46f)).magnitude;
            float cycle = Mathf.Sin(phase + (row % 2 == 0 ? 0 : .46f)) * side;
            if (!limb.stepping && ((error > .23f && cycle > 0) || error > .54f) &&
                (pace > .025f || Mathf.Abs(turn) > .04f))
            {
                limb.from = limb.planted;
                var heading = search > .5f ? transform.TransformDirection(-turn * .7f, 0, .35f) : transform.forward;
                limb.to = Anchor(neutral + heading * (.52f * pace), out limb.support);
                limb.progress = 0;
                limb.stepping = (limb.to - limb.from).sqrMagnitude > .0025f;
            }
            if (limb.stepping)
            {
                limb.progress = Mathf.Min(1, limb.progress + dt * Mathf.Lerp(4.6f, 12, pace));
                limb.planted = Vector3.Lerp(limb.from, limb.to, Mathf.SmoothStep(0, 1, limb.progress))
                    + transform.up * (.31f * Mathf.Sin(Mathf.PI * limb.progress));
                if (limb.progress >= 1)
                {
                    limb.stepping = false;
                    if (limb.support && (!arm || upright < .4f) && limb.probing < .05f &&
                        (probe.limb != i || probe.weight <= 0))
                        sounds.Step(limb.support, limb.planted, pace);
                }
            }
            Vector3 foot = limb.planted;
            if (arm)
            {
                var hand = transform.TransformPoint(side * (.76f + .22f * row + .32f * brace),
                    .21f + .22f * row + .13f * Mathf.Abs(swing) + .58f * brace,
                    .36f - row * .68f - side * .56f * swing - .46f * brace);
                foot = Vector3.Lerp(foot, hand, upright);
                if (lunge > .01f)
                    foot = Vector3.Lerp(foot, transform.TransformPoint(side * (.26f + row * .28f),
                        .48f - row * .24f, (brain.State == MonsterAI.Activity.Strike ?
                            brain.Settings.tentacleReach : 2.32f) - row * .68f), lunge);
                foot = brain.ClampArm(foot);
            }
            if (probe.limb == i && probe.weight > 0)
            {
                limb.probeTip = probe.tip;
                limb.probing = Mathf.SmoothStep(0, 1, Mathf.Clamp01(probe.weight / .4f));
            }
            else limb.probing = Mathf.MoveTowards(limb.probing, 0, dt * 7);
            foot = Vector3.Lerp(foot, limb.probeTip, limb.probing);
            Vector3 axis = foot - socket;
            Vector3 outward = transform.right * side;
            var pole = arm ? outward - transform.forward * .62f + transform.up * .32f :
                outward * .48f + transform.forward * .88f + transform.up;
            Vector3 bend = Vector3.ProjectOnPlane(pole, axis).normalized;
            float length = arm ? 1.07f : .91f;
            float height = Mathf.Sqrt(Mathf.Max(.035f, length * length - axis.sqrMagnitude * .25f));
            // A long feeler bows on the way out and straightens at full extension.
            height += .34f * limb.probing * Mathf.Sin(probe.weight * Mathf.PI);
            var elbow = (socket + foot) * .5f + bend * height;
            if (limb.probing > .01f) elbow = brain.ClampArm(elbow);
            Segment(limb.upper, socket, elbow);
            Segment(limb.lower, elbow, foot);
            limb.claw.SetPositionAndRotation(foot, Quaternion.FromToRotation(transform.up, (elbow - foot).normalized) * transform.rotation);
        }

        private static void Segment(Transform t, Vector3 start, Vector3 end)
        {
            t.position = start;
            t.rotation = Quaternion.FromToRotation(Vector3.up, end - start);
            t.localScale = new Vector3(1.31f, Vector3.Distance(start, end), 1.31f);
        }
    }
}
