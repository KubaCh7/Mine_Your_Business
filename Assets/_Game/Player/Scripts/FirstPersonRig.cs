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

        public void SetView(Transform cameraTransform, CharacterController controller)
        {
            eyes = cameraTransform;
            motor = controller;
            pickaxe = controller.GetComponent<Pickaxe>();
            carry = controller.GetComponent<PlayerCarry>();
            phase = airborne = lift = 0;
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
            float breath = .003f * Mathf.Sin(Time.time * 2.3f) * (1f - amount);
            Vector3 direction = speed > .001f ? localSpeed / speed : Vector3.zero;
            Pose(left, -1, direction, stride, run, breath);
            Pose(right, 1, direction, stride, run, breath);
            var leftElbow = new Vector3(-.59f, -.395f, .12f);
            var rightElbow = new Vector3(.59f, -.395f, .12f);
            bool carrying = carry && carry.Holding;
            if (tool && tool.gameObject.activeSelf == carrying) tool.gameObject.SetActive(!carrying);
            if (carrying && carry.Heavy)
            {
                pickup = 1f;
                var target = eyes.InverseTransformPoint(carry.Held.transform.position);
                float depth = Mathf.Max(.65f, target.z);
                var center = new Vector3(Mathf.Clamp(target.x / depth, -.38f, .38f),
                    Mathf.Clamp(target.y / depth, -.52f, .12f), 1f) * .6f;
                Cradle(left.hand, -1, center + Vector3.left * .08f);
                Cradle(right.hand, 1, center + Vector3.right * .08f);
            }
            else if (carrying)
            {
                pickup = Mathf.MoveTowards(pickup, 1f, dt * 5.5f);
                float rise = Mathf.SmoothStep(0f, 1f, pickup);
                var center = new Vector3(sway.x + .012f * stride * Mathf.Sin(phase),
                    -.235f + breath + sway.y + .012f * stride * Mathf.Sin(phase * 2f)
                    - .016f * lift - .24f * (1f - rise), .605f);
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
                    pickup = Mathf.MoveTowards(pickup, 0f, dt * 6f);
                    var lower = Vector3.down * (.32f * Mathf.SmoothStep(0f, 1f, pickup));
                    right.hand.localPosition += lower;
                    left.hand.localPosition += lower * .65f;
                }
            }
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

        private void Pose(Side side, float sign, Vector3 dir, float stride, float run, float breath)
        {
            float swing = sign * Mathf.Sin(phase) * stride;
            float bend = Mathf.Max(0, sign * Mathf.Cos(phase)) * stride;
            float reach = swing * (22f + 9f * run);
            float knee = bend * (23f + 14f * run) + airborne * (23f + 8f * sign);
            float thigh = -dir.z * reach - knee * .55f;
            // Limit inward travel so the boots never cross while strafing.
            float spread = sign * Mathf.Max(-1.5f, sign * dir.x * reach * .42f);
            side.hip.localRotation = Quaternion.Euler(thigh, 0, spread);
            side.knee.localRotation = Quaternion.Euler(knee, 0, 0);
            side.ankle.localRotation = Quaternion.Euler(-thigh - knee, 0, -spread);

            float pump = -swing * (.025f + .038f * run);
            side.hand.localPosition = new Vector3(
                sign * (.386f + .012f * run) + sway.x - localSpeed.x * .002f,
                -.242f + breath + sway.y + pump * .54f - lift * .029f + .014f * airborne,
                .51f + pump);
            side.hand.localRotation = Quaternion.Euler(-5f - 6f * lift, -sign * 22f, -sign * (17f + run * 7f));
        }
    }
}
