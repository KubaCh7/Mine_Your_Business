using UnityEngine;

namespace MineYourBusiness.Player
{
    // Presentation only. All motion is applied to visual pivots, never to the camera or collider.
    public sealed class FirstPersonRig : MonoBehaviour
    {
        [System.Serializable]
        private struct Side
        {
            public Transform hand, sleeve, hip, knee, ankle;
        }

        [SerializeField] private Transform handSpace;
        [SerializeField] private Side left, right;
        [SerializeField] private Transform tool;
        private Transform eyes;
        private Pickaxe pickaxe;
        private PlayerCarry carry;
        private float pickup;
        private CharacterController motor;
        private Vector3 localSpeed;
        private Quaternion previousView;
        private Vector2 sway;
        private float phase, airborne, lift;
        private float fallSpeed, landingAge, compression, strain;
        private Vector3 lastLeft, lastRight;
        private Quaternion leftGrip, rightGrip;

        public void SetView(Transform cameraTransform, CharacterController controller)
        {
            eyes = cameraTransform;
            motor = controller;
            pickaxe = controller.GetComponent<Pickaxe>();
            carry = controller.GetComponent<PlayerCarry>();
            phase = airborne = lift = 0;
            pickup = fallSpeed = compression = strain = 0;
            localSpeed = Vector3.zero;
            sway = Vector2.zero;
            previousView = eyes.rotation;
            gameObject.SetActive(true);
            LateUpdate();
        }

        private void LateUpdate()
        {
            if (!eyes || !motor) return;
            float dt = Mathf.Min(.06f, Time.deltaTime);
            var velocity = transform.InverseTransformDirection(motor.velocity);
            var planar = new Vector3(velocity.x, 0, velocity.z);
            localSpeed = Vector3.Lerp(localSpeed, planar, 1f - Mathf.Exp(-15f * dt));
            float speed = localSpeed.magnitude;
            float amount = Mathf.Clamp01(speed / 5f);
            if (!motor.isGrounded) fallSpeed = Mathf.Max(fallSpeed, -velocity.y);
            else if (fallSpeed > 0)
            {
                if (fallSpeed > 3f)
                {
                    landingAge = 0;
                    compression = Mathf.InverseLerp(3, 10, fallSpeed);
                }
                fallSpeed = 0;
            }
            landingAge = Mathf.Min(.36f, landingAge + dt);
            float land = compression * Mathf.Sin(18f * landingAge) * Mathf.Exp(-8f * landingAge);
            float run = Mathf.InverseLerp(4.2f, 7f, speed);
            airborne = Mathf.MoveTowards(airborne, motor.isGrounded ? 0f : 1f, 9f * dt);
            float vertical = motor.isGrounded ? 0f : Mathf.Clamp(velocity.y / 7f, -1, 1);
            lift = Mathf.Lerp(lift, vertical, 1f - Mathf.Exp(-12f * dt));
            phase = Mathf.Repeat(phase + dt * Mathf.Min(speed * 2.45f, 14f) * (1f - airborne), 2f * Mathf.PI);

            // Accumulate angular displacement and decay smoothly when the mouse stops.
            var delta = Quaternion.Inverse(previousView) * eyes.rotation;
            previousView = eyes.rotation;
            Vector3 angles = delta.eulerAngles;
            sway = Vector2.ClampMagnitude(sway * Mathf.Exp(-12f * dt) +
                new Vector2(-Mathf.DeltaAngle(0f, angles.y), Mathf.DeltaAngle(0f, angles.x)) * .0014f, .022f);
            handSpace.SetPositionAndRotation(eyes.position, eyes.rotation);
            float stride = amount * (1f - airborne);
            float breath = (.004f * Mathf.Sin(Time.time * 2.3f) + .001f * Mathf.Sin(Time.time * 4.6f - .8f))
                * (1f - amount) * (1f - airborne);
            Vector3 direction = speed > .001f ? localSpeed / speed : Vector3.zero;
            Pose(left, -1, direction, stride, run, breath, land);
            Pose(right, 1, direction, stride, run, breath, land);
            var leftElbow = new Vector3(-.59f, -.395f, .12f);
            var rightElbow = new Vector3(.59f, -.395f, .12f);
            bool carrying = carry && carry.Occupied;
            strain = Mathf.MoveTowards(strain, carrying && carry.Dragging ? 1 : 0, dt * 5);
            if (carrying) pickup = Mathf.MoveTowards(pickup, 1f, dt * (carry.Heavy ? 4f : 5.5f));
            float rise = Mathf.SmoothStep(0f, 1f, pickup);
            if (carrying && carry.Lure)
            {
                var grip = new Vector3(.182f + sway.x + .012f * stride * Mathf.Sin(phase),
                    -.185f + breath + sway.y - .26f * (1 - rise) - .042f * land, .55f);
                var jar = carry.Lure.Visual;
                jar.SetPositionAndRotation(handSpace.TransformPoint(grip), eyes.rotation * Quaternion.Euler(-9, 8, 12));
                jar.localScale = Vector3.one * (.91f * handSpace.lossyScale.x);
                right.hand.localPosition = grip + new Vector3(.083f, -.06f, -.038f);
                right.hand.localRotation = Quaternion.Euler(-16f, -23f, -103f);
            }
            else if (carrying && carry.Heavy)
            {
                var target = eyes.InverseTransformPoint(carry.Held.transform.position);
                float depth = Mathf.Max(.65f, target.z);
                var center = new Vector3(Mathf.Clamp(target.x / depth, -.38f, .38f),
                    Mathf.Clamp(target.y / depth, -.52f, .12f), 1f) * .6f;
                float pull = strain * Mathf.Clamp01(speed) * Mathf.Sin(phase * 2f);
                center += new Vector3(.012f * stride * Mathf.Sin(phase), breath - .18f * (1-rise)
                    + .012f * pull - .04f * land, -.025f * pull);
                float width = .08f + .035f * strain;
                Cradle(left.hand, -1, center + Vector3.left * width);
                Cradle(right.hand, 1, center + Vector3.right * width);
                leftElbow += new Vector3(.075f, -.06f, .07f) * strain;
                rightElbow += new Vector3(-.075f, -.06f, .07f) * strain;
            }
            else if (carrying)
            {
                float catchLift = .024f * Mathf.Sin(Mathf.PI * pickup);
                var center = new Vector3(sway.x + .014f * stride * Mathf.Sin(phase - .3f) - .002f * localSpeed.x,
                    -.235f + breath + sway.y + .016f * stride * Mathf.Sin(phase * 2f - .5f)
                    - .021f * lift - .24f * (1f - rise) + catchLift - .058f * land, .605f);
                // Match the host's validated release envelope even during a landing.
                center.x = Mathf.Clamp(center.x, -.055f, .055f);
                center.y = Mathf.Clamp(center.y, -.55f, -.16f);
                // Undo the view model scale so the full-size ore fills the same spot on screen.
                const float oreScale = .70f;
                carry.ViewGrip = center / oreScale;
                var ore = carry.Held.Visual;
                ore.SetPositionAndRotation(handSpace.TransformPoint(center),
                    handSpace.rotation * PlayerCarry.GripRotation);
                ore.localScale = Vector3.one * (oreScale * handSpace.lossyScale.x);
                Cradle(left.hand, -1, center);
                Cradle(right.hand, 1, center);
            }
            else
            {
                if (pickaxe && tool)
                    pickaxe.Pose(right.hand, left.hand, tool, ref rightElbow, ref leftElbow);
                if (pickup > 0f)
                {
                    pickup = Mathf.MoveTowards(pickup, 0f, dt * 4.5f);
                    float release = 1f - pickup;
                    float withdraw = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .55f, release));
                    float returnTool = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.45f, 1, release));
                    var retreat = new Vector3(.095f, -.38f, -.085f) * withdraw;
                    if (carry && Time.time - carry.ThrowTime < .32f)
                    {
                        float toss = Mathf.Sin(Mathf.PI * Mathf.Clamp01(release * 1.65f));
                        retreat = new Vector3(-.12f, .20f, .28f) * toss;
                        rightElbow += new Vector3(-.17f, .09f, .20f) * toss;
                    }
                    right.hand.localPosition = Vector3.Lerp(lastRight + retreat, right.hand.localPosition, returnTool);
                    left.hand.localPosition = Vector3.Lerp(lastLeft + Vector3.Scale(retreat, new Vector3(-1,.72f,1)),
                        left.hand.localPosition, returnTool);
                    right.hand.localRotation = Quaternion.Slerp(rightGrip, right.hand.localRotation, withdraw);
                    left.hand.localRotation = Quaternion.Slerp(leftGrip, left.hand.localRotation, withdraw);
                }
            }
            if (carrying)
            {
                lastRight = right.hand.localPosition;
                lastLeft = left.hand.localPosition;
                rightGrip = right.hand.localRotation;
                leftGrip = left.hand.localRotation;
            }
            bool showTool = !carrying && pickup <= .5f;
            if (tool && tool.gameObject.activeSelf != showTool) tool.gameObject.SetActive(showTool);
            AlignSleeve(left, leftElbow);
            AlignSleeve(right, rightElbow);
        }

        private static void Cradle(Transform hand, float sign, Vector3 center)
        {
            hand.localPosition = center + new Vector3(.187f * sign, -.039f, -.057f);
            hand.localRotation = Quaternion.Euler(-15f, -sign * 23f, -sign * 106f);
        }

        // Separate wrist and elbow directions keep both sleeves connected through the overhead arc.
        private static void AlignSleeve(Side side, Vector3 elbow)
        {
            var wrist = side.hand.localPosition + side.hand.localRotation * new Vector3(0, 0, -.074f);
            Vector3 axis = wrist - elbow;
            side.sleeve.localPosition = wrist;
            side.sleeve.localRotation = Quaternion.LookRotation(axis, Vector3.up);
            side.sleeve.localScale = new Vector3(.92f, .92f, axis.magnitude / .42f);
        }

        private void Pose(Side side, float sign, Vector3 dir, float stride, float run, float breath, float land)
        {
            float swing = sign * Mathf.Sin(phase) * stride;
            float bend = Mathf.Max(0, sign * Mathf.Cos(phase)) * stride;
            float reach = swing * (22f + 9f * run);
            float knee = bend * (23f + 14f * run) + airborne * (23f + 8f * sign + lift * 9f)
                + Mathf.Max(0, land) * 34f;
            float thigh = -dir.z * reach - knee * .55f;
            // Limit inward travel so the boots never cross while strafing.
            float spread = sign * Mathf.Max(-1.5f, sign * dir.x * reach * .42f);
            side.hip.localRotation = Quaternion.Euler(thigh, 0, spread);
            side.knee.localRotation = Quaternion.Euler(knee, 0, 0);
            float toe = 10f * bend - 5f * dir.z * swing + airborne * (9f + 6f * lift);
            side.ankle.localRotation = Quaternion.Euler(toe - thigh - knee, 0, -spread);

            float pump = -swing * (.025f + .038f * run);
            side.hand.localPosition = new Vector3(
                sign * (.386f + .012f * run) + sway.x - localSpeed.x * .002f,
                -.242f + breath + sway.y + pump * .54f - lift * .029f + .014f * airborne
                - .075f * land + .009f * stride * Mathf.Sin(2 * phase - .4f),
                .51f + pump - .035f * land - .02f * run);
            side.hand.localRotation = Quaternion.Euler(-5f - 6f * lift + 6f * swing + 9f * land,
                -sign * 22f - 80f * sway.x, -sign * (17f + run * 7f + 6f * airborne));
        }
    }
}
