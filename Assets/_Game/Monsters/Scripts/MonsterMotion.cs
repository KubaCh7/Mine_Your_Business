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
            [System.NonSerialized] public Vector3 planted, from, to;
            [System.NonSerialized] public float progress;
            [System.NonSerialized] public bool stepping;
        }

        [System.Serializable]
        private class Ear
        {
            public Transform root, fold, tip, vein, trail, drop;
            [System.NonSerialized] public Vector3 velocity, direction;
        }

        [SerializeField] private Transform spine, head, jaw;
        [SerializeField] private Limb[] limbs;
        [SerializeField] private Ear[] ears;
        private MonsterAI brain;
        private Vector3 previous, rest;
        private Quaternion previousRotation;
        private float phase, pace, focus, blood, turn;
        private bool placed;
        private readonly RaycastHit[] contacts = new RaycastHit[12];

        private void Awake()
        {
            brain = GetComponent<MonsterAI>();
            rest = spine.localPosition;
        }

        private void OnEnable() => placed = false;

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
            phase = Mathf.Repeat(phase + distance * 5.2f + Mathf.Abs(yaw) * .026f, 2 * Mathf.PI);
            focus = Mathf.Lerp(focus, brain.State == MonsterAI.Activity.Listen ? 1 : 0, blend);
            blood = Mathf.Lerp(blood, brain.Anger, 1 - Mathf.Exp(-6 * dt));
            float breath = Mathf.Sin(Time.time * 2.4f) + .28f * blood * Mathf.Sin(Time.time * 5.2f);
            float swing = Mathf.Sin(phase) * pace;
            spine.localPosition = rest + new Vector3(.045f * swing,
                breath * .016f + .036f * Mathf.Cos(2 * phase) * pace + focus * .12f - .07f * pace, 0);
            spine.localRotation = Quaternion.Euler(12 * pace - 11 * focus, -7 * swing, 5 * swing - 7 * turn);
            head.localRotation = Quaternion.Euler(3 * breath - 8 * focus - 9 * pace, 9 * swing + 21 * turn,
                15 * focus - 12 * turn + 2 * breath);
            jaw.localRotation = Quaternion.Euler(6 + 3 * breath + 26 * blood, 0, 0);
            for (int i = 0; i < ears.Length; i++) AnimateEar(ears[i], i == 0 ? -1 : 1, dt, breath);
            for (int i = 0; i < limbs.Length; i++) AnimateLimb(limbs[i], i, dt);
            placed = true;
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
            float flow = Mathf.InverseLerp(.08f, .38f, blood);
            float drip = Mathf.InverseLerp(.32f, .55f, blood);
            Reveal(ear.vein, flow);
            Reveal(ear.trail, drip);
            Reveal(ear.drop, Mathf.InverseLerp(.44f, .81f, blood) * (.8f + .2f * breath), true);
            ear.drop.rotation = Quaternion.identity;
        }

        private static void Reveal(Transform part, float amount, bool uniform = false)
        {
            bool visible = amount > .005f;
            if (part.gameObject.activeSelf != visible) part.gameObject.SetActive(visible);
            if (visible) part.localScale = uniform ? Vector3.one * amount : new Vector3(1, amount, 1);
        }

        private bool Probe(Vector3 origin, Vector3 direction, float reach, out Vector3 result)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, contacts, reach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            result = default;
            for (int i = 0; i < count; i++)
            {
                var hit = contacts[i];
                if (hit.distance >= nearest || hit.collider is CharacterController || hit.rigidbody) continue;
                result = hit.point + hit.normal * .02f;
                nearest = hit.distance;
            }
            return nearest < float.MaxValue;
        }

        private Vector3 Anchor(Vector3 target)
        {
            // Catch a wall before planting through it, and wrap a free foot around a convex lip.
            Vector3 up = transform.up;
            Vector3 reach = target - transform.position;
            if (Probe(transform.position, reach.normalized, reach.magnitude, out var hit)) return hit;
            if (Probe(target + up * .32f, -up, 1.2f, out hit)) return hit;
            if (Probe(target - up * .64f, -reach.normalized, reach.magnitude, out hit)) return hit;
            return transform.position + reach * .48f - up * .4f;
        }

        private void AnimateLimb(Limb limb, int i, float dt)
        {
            int row = i / 2;
            float side = i % 2 == 0 ? -1 : 1;
            float z = .72f - row * .49f;
            Vector3 socket = spine.TransformPoint(side * .235f, .04f, z * .49f);
            Vector3 neutral = transform.TransformPoint(side * (.83f + .14f * (row == 1 || row == 2 ? 1 : 0)), 0, z);
            if (!placed)
            {
                limb.planted = Anchor(neutral);
                limb.stepping = false;
            }
            float error = (limb.planted - (neutral - transform.up * .46f)).magnitude;
            float cycle = Mathf.Sin(phase + row * 2.45f) * side;
            if (!limb.stepping && ((error > .23f && cycle > 0) || error > .54f) &&
                (pace > .025f || Mathf.Abs(turn) > .04f))
            {
                limb.from = limb.planted;
                limb.to = Anchor(neutral + transform.forward * (.34f * pace));
                limb.progress = 0;
                limb.stepping = (limb.to - limb.from).sqrMagnitude > .0025f;
            }
            if (limb.stepping)
            {
                limb.progress = Mathf.Min(1, limb.progress + dt * Mathf.Lerp(6, 12, pace));
                limb.planted = Vector3.Lerp(limb.from, limb.to, Mathf.SmoothStep(0, 1, limb.progress))
                    + transform.up * (.19f * Mathf.Sin(Mathf.PI * limb.progress));
                if (limb.progress >= 1) limb.stepping = false;
            }
            Vector3 foot = limb.planted;
            Vector3 axis = foot - socket;
            Vector3 bend = Vector3.ProjectOnPlane(transform.up + transform.forward * z * .45f, axis).normalized;
            float height = Mathf.Sqrt(Mathf.Max(.035f, .74f * .74f - axis.sqrMagnitude * .25f));
            var elbow = (socket + foot) * .5f + bend * height;
            Segment(limb.upper, socket, elbow);
            Segment(limb.lower, elbow, foot);
            limb.claw.SetPositionAndRotation(foot, Quaternion.FromToRotation(transform.up, (elbow - foot).normalized) * transform.rotation);
        }

        private static void Segment(Transform t, Vector3 start, Vector3 end)
        {
            t.position = start;
            t.rotation = Quaternion.FromToRotation(Vector3.up, end - start);
            t.localScale = new Vector3(1, Vector3.Distance(start, end), 1);
        }
    }
}
