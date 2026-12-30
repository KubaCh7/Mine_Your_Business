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
        private PlayerHealth health;
        private DrinkGlass mug, leftMug;

        private Transform roll;
        private Vector3 leftHip, rightHip;
        private bool rigReady;
        private Material cloth, stripe;
        private void OnDestroy()
        {
            mug?.Dispose();
            leftMug?.Dispose();
            if (cloth) Destroy(cloth);
            if (stripe) Destroy(stripe);
        }

        private void Bandage()
        {
            if (!roll)
            {
                var sample = right.hand.GetComponentInChildren<Renderer>(true);
                cloth = new Material(sample.sharedMaterial) { color = new Color(.96f,.9f,.74f) };
                stripe = new Material(sample.sharedMaterial) { color = new Color(.68f,.045f,.03f) };
                roll = new GameObject("Bandaż").transform;
                roll.SetParent(handSpace, false);
                for (int i = 0; i < 4; i++)
                {
                    var piece = new GameObject("Gaza");
                    piece.layer = sample.gameObject.layer;
                    piece.transform.SetParent(roll,false);
                    piece.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
                    piece.AddComponent<MeshRenderer>().sharedMaterial = i == 1 ? stripe : cloth;
                    piece.transform.localPosition = Vector3.up * (i < 2 ? 0 : (i == 2 ? -.043f : .043f));
                    float size = i == 0 ? .112f : .115f;
                    piece.transform.localScale = new Vector3(size, i == 0 ? .066f : .009f, size);
                }
            }
            roll.gameObject.SetActive(true);
            float angle = health.WrapAmount * 18.85f;
            bool leftSide = health.Dressing == PlayerHealth.Zone.LeftArm || health.Dressing == PlayerHealth.Zone.LeftLeg;
            bool leg = health.Dressing == PlayerHealth.Zone.LeftLeg || health.Dressing == PlayerHealth.Zone.RightLeg;
            float x = health.Dressing == PlayerHealth.Zone.Chest || health.Dressing == PlayerHealth.Zone.Head ? 0 : leftSide ? -.105f : .105f;
            float y = leg ? -.205f : health.Dressing == PlayerHealth.Zone.Head ? .075f : -.125f;
            roll.localPosition = new Vector3(x + .074f * Mathf.Cos(angle), y + .048f * Mathf.Sin(angle), leg ? .49f : .39f);
            roll.localRotation = Quaternion.Euler(15, angle * 57, 78);
            bool switchHands = health.Dressing == PlayerHealth.Zone.RightArm;
            var grip = roll.localPosition + new Vector3(switchHands ? -.105f : .105f,-.044f,-.035f);
            var support = new Vector3(switchHands ? .17f : -.17f, y - .025f, roll.localPosition.z + .045f);
            right.hand.localPosition = switchHands ? support : grip;
            left.hand.localPosition = switchHands ? grip : support;
            right.hand.localRotation = Quaternion.Euler(28,-42,-58);
            left.hand.localRotation = Quaternion.Euler(8,29,79);
        }
        // How far things have come up, 0-1: what the right hand holds, its pickaxe, and what the left hand holds.
        private float pickup, drawn, leftUp, wind;
        private float settle = 1f;      // a pickaxe goes from the stretched arm into its better grip
        private IHandItem lastRight, lastLeft;
        private bool twoHanded;         // the last thing in the hands was a big crystal, held from both sides
        private bool toolWasOut;
        private Vector3 rightCenter, passedFrom;
        private bool passed;
        // Where an empty hand is: below the edge of the picture.
        private static readonly Vector3 Lowered = new(-.04f, -.46f, -.16f);
        // The arm in front of the camera is out of sight, so the own body shows one instead.
        internal bool RightDown { get; private set; }
        internal bool LeftDown { get; private set; }
        private PlayerInteractor interactor;
        private CharacterController motor;
        private Vector3 localSpeed;
        private Quaternion previousView;
        private Vector2 sway;
        private float phase, airborne, lift;
        private float fallSpeed, landingAge, compression, strain;
        private Vector3 leftFrom, rightFrom;
        private Quaternion leftGrip, rightGrip;

        public void SetView(Transform cameraTransform, CharacterController controller)
        {
            if (!rigReady)
            {
                leftHip = left.hip.localPosition;
                rightHip = right.hip.localPosition;
                rigReady = true;
            }
            transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            eyes = cameraTransform;
            motor = controller;
            pickaxe = controller.GetComponent<Pickaxe>();
            carry = controller.GetComponent<PlayerCarry>();
            health = controller.GetComponent<PlayerHealth>();
            interactor = controller.GetComponent<PlayerInteractor>();
            phase = airborne = lift = 0;
            pickup = drawn = leftUp = fallSpeed = compression = strain = 0;
            settle = 1f;
            lastRight = lastLeft = null;
            toolWasOut = passed = false;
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
            if (health.Grabbed && health.Ending != PlayerHealth.Finish.Ceiling)
            {
                if (health.Ending == PlayerHealth.Finish.Pit) FightSwarm(health.SwarmMotion);
                else StruggleInGrip();
                return;
            }
            left.hip.gameObject.SetActive(true);
            right.hip.gameObject.SetActive(true);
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
            // Winding up a throw pulls the hands back. At full strength they tremble a little.
            float pull01 = interactor ? interactor.Wind : 0f;
            wind = Mathf.MoveTowards(wind, pull01, dt * (pull01 > 0f ? 4f : 9f));
            var back = new Vector3(interactor && interactor.WindsLeft ? -.05f : .05f, .035f, -.13f) * Mathf.SmoothStep(0f, 1f, wind);
            if (wind >= 1f) back += new Vector3(.0025f * Mathf.Sin(Time.time * 47f), .002f * Mathf.Sin(Time.time * 61f), 0f);
            // The hands are a small model close to the camera, so the way they move is scaled like they are.
            handSpace.SetPositionAndRotation(eyes.position + eyes.rotation * (back * handSpace.lossyScale.x), eyes.rotation);
            float stride = amount * (1f - airborne);
            float breath = (.004f * Mathf.Sin(Time.time * 2.3f) + .001f * Mathf.Sin(Time.time * 4.6f - .8f))
                * (1f - amount) * (1f - airborne);
            Vector3 direction = speed > .001f ? localSpeed / speed : Vector3.zero;
            Pose(left, -1, direction, stride, run, breath, land);
            Pose(right, 1, direction, stride, run, breath, land);
            var leftElbow = new Vector3(-.59f, -.395f, .12f);
            var rightElbow = new Vector3(.59f, -.395f, .12f);
            var held = carry ? carry.Right : null;
            bool carrying = carry && carry.Occupied;
            bool drinking = health && health.Drinking;
            bool toolOut = !carry || carry.ToolShown;
            strain = Mathf.MoveTowards(strain, carrying && carry.Dragging ? 1 : 0, dt * 5);
            var bob = new Vector3(sway.x + .012f * stride * Mathf.Sin(phase - .3f) - .002f * localSpeed.x,
                breath + sway.y + .014f * stride * Mathf.Sin(phase * 2f - .5f) - .021f * lift - .05f * land, 0f);
            bool holdingDrink = carrying && carry.HasDrink;
            if (!drinking && !holdingDrink) mug?.Hide();
            // The pickaxe that was thrown out of its slot leaves the hand like any other thing.
            if (toolWasOut && !toolOut && !carrying && carry && !carry.HasPickaxe)
            {
                pickup = 1f;
                drawn = 0f;
                twoHanded = false;
            }
            // Another thing comes up from below, also when it replaces one that was in the hand.
            if (carrying && held != lastRight) pickup = 0f;
            // The held pickaxe has just got its slot: the same thing, only a better grip.
            if (toolOut && !carrying && held != null && held == lastRight && !toolWasOut)
            {
                pickup = 0f;
                drawn = 1f;
                settle = 0f;
            }
            if (carrying)
            {
                pickup = Mathf.MoveTowards(pickup, 1f, dt * (carry.Heavy ? 4f : 5.5f));
                drawn = 0f;
                settle = 1f;
            }
            float rise = Mathf.SmoothStep(0f, 1f, pickup);
            if (drinking || holdingDrink)
            {
                var kind = drinking ? health.SipKind : carry.Lure.ItemKind;
                int mix = drinking ? health.SipMix : carry.Lure.Mix;
                if (mug == null || mug.Kind != kind || mug.Mix != mix)
                {
                    mug?.Dispose();
                    mug = new DrinkGlass(handSpace, right.hand.GetComponentInChildren<Renderer>(true), kind, mix);
                }
                if (drinking) pickup = 1;
                mug.Pose(drinking ? Mathf.Lerp(.2f, 1f, health.SipProgress) : .2f * rise, right.hand);
                mug.InHand(carry.Lure, drinking);
                rightElbow += new Vector3(-.09f, .11f, .08f);
            }
            else if (carrying && carry.Lure)
            {
                var grip = new Vector3(.182f + sway.x + .012f * stride * Mathf.Sin(phase),
                    -.185f + breath + sway.y - .26f * (1 - rise) - .042f * land, .55f);
                var jar = carry.Lure.Visual;
                jar.SetPositionAndRotation(handSpace.TransformPoint(grip), eyes.rotation * Quaternion.Euler(-9, 8, 12));
                jar.localScale = Vector3.one * (.91f * handSpace.lossyScale.x);
                right.hand.localPosition = grip + new Vector3(.083f, -.06f, -.038f);
                right.hand.localRotation = Quaternion.Euler(-16f, -23f, -103f);
                rightCenter = grip;
            }
            else if (carrying && carry.Cart)
            {
                PushCart(left.hand, -1, rise, stride, land);
                PushCart(right.hand, 1, rise, stride, land);
                leftElbow += new Vector3(.12f, -.02f, .05f);
                rightElbow += new Vector3(-.12f, -.02f, .05f);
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
                var offset = bob + Vector3.down * (.34f * (1f - rise));
                float scale;
                if (carry.BothHands) HoldBoth(held, offset, ref rightElbow, ref leftElbow, out rightCenter, out scale);
                else Hold(0, held, right.hand, offset, ref rightElbow, out rightCenter, out scale);
                // The host lets go of the thing where the player sees it. It checks these limits as well.
                var grip = rightCenter / scale;
                carry.ViewGrip = new Vector3(Mathf.Clamp(grip.x, -.78f, .78f), Mathf.Clamp(grip.y, -1.05f, .18f), Mathf.Clamp(grip.z, .52f, 1.48f));
            }
            else
            {
                // What was let go or thrown away, then the pickaxe of the slot or nothing.
                bool letGo = pickup > 0f;
                pickup = Mathf.MoveTowards(pickup, 0f, dt * 4.5f);
                if (toolOut && pickup <= .35f) drawn = Mathf.MoveTowards(drawn, 1f, dt * 6f);
                else if (!toolOut) drawn = Mathf.MoveTowards(drawn, 0f, dt * 7f);
                if (pickaxe && tool && drawn > 0f)
                    pickaxe.Pose(right.hand, left.hand, tool, ref rightElbow, ref leftElbow);
                right.hand.localPosition += Lowered * (1f - Mathf.SmoothStep(0f, 1f, drawn));
                if (settle < 1f)
                {
                    settle = Mathf.MoveTowards(settle, 1f, dt * 4.5f);
                    float k = Mathf.SmoothStep(0f, 1f, settle);
                    right.hand.localPosition = Vector3.Lerp(rightFrom, right.hand.localPosition, k);
                    right.hand.localRotation = Quaternion.Slerp(rightGrip, right.hand.localRotation, k);
                }
                if (letGo) LetGo(1f - pickup, carry && !carry.ThrewLeft, right.hand, rightFrom, rightGrip, 1f, ref rightElbow);
            }
            if (carrying || drinking)
            {
                rightFrom = right.hand.localPosition;
                rightGrip = right.hand.localRotation;
                twoHanded = carrying && (carry.Heavy || carry.BothHands || carry.Cart);
            }
            else if (toolOut && drawn >= 1f && settle >= 1f)
            {
                rightFrom = right.hand.localPosition;
                rightGrip = right.hand.localRotation;
            }

            LeftArm(dt, bob, carrying && (carry.Heavy || carry.BothHands || carry.Cart), ref leftElbow);
            if (carrying && carry.Lure && carry.Lure.Recalling && carry.Left == null)
            {
                float gesture = carry.Lure.SnapGesture, flick = carry.Lure.Flick;
                left.hand.localPosition = Vector3.Lerp(left.hand.localPosition,
                    new Vector3(-.18f - .04f * flick, -.06f + .068f * flick, .47f), gesture);
                left.hand.localRotation = Quaternion.Slerp(left.hand.localRotation,
                    Quaternion.Euler(-33 + 49 * flick, 48, 47 - 64 * flick), gesture);
                leftElbow += new Vector3(.16f, .13f, .03f) * gesture;
                LeftDown = gesture <= 0f;
            }
            RightDown = !carrying && !drinking && pickup <= 0f && drawn <= 0f;
            if (health.Wrapping || health.Down) RightDown = LeftDown = false;
            lastRight = held;
            toolWasOut = toolOut;
            if (health.Wrapping) Bandage();
            else if (roll) roll.gameObject.SetActive(false);
            left.hip.localPosition = leftHip;
            right.hip.localPosition = rightHip;
            if (health.Down)
            {
                left.hip.localPosition = Vector3.Lerp(leftHip, new Vector3(-.155f, .17f, .51f), health.FloorPose);
                right.hip.localPosition = Vector3.Lerp(rightHip, new Vector3(.155f, .17f, .51f), health.FloorPose);
                float age = health.DownAge;
                float effort = Mathf.Sin(7 * age);
                left.hand.localPosition = new Vector3(-.26f, -.19f + .052f * effort, .46f + .076f * effort);
                right.hand.localPosition = new Vector3(.26f, -.19f - .052f * effort, .46f - .076f * effort);
                left.hand.localRotation = Quaternion.Euler(-25, 30, 66);
                right.hand.localRotation = Quaternion.Euler(-25, -30, -66);
                left.hip.localRotation = Quaternion.Euler(-113 + 9 * effort, 0, -5);
                right.hip.localRotation = Quaternion.Euler(-113 - 9 * effort, 0, 5);
                left.knee.localRotation = Quaternion.Euler(57 + 15 * effort,0,0);
                right.knee.localRotation = Quaternion.Euler(57 - 15 * effort,0,0);
            }
            bool showTool = !health.Busy && !drinking && !carrying && drawn > 0f && (toolOut || carry.HasPickaxe);
            if (tool && tool.gameObject.activeSelf != showTool) tool.gameObject.SetActive(showTool);
            AlignSleeve(left, leftElbow);
            AlignSleeve(right, rightElbow);
        }

        private void FightSwarm(Monsters.PitMotion motion)
        {
            if (tool) tool.gameObject.SetActive(false);
            if (roll) roll.gameObject.SetActive(false);
            mug?.Hide();
            leftMug?.Hide();
            RightDown = LeftDown = false;
            motion.Pose(transform, motor.transform.rotation, Vector3.zero);
            handSpace.SetPositionAndRotation(eyes.position,eyes.rotation);
            Brace(left,-1,motion);
            Brace(right,1,motion);
        }

        private static void Brace(Side side, float sign, Monsters.PitMotion motion)
        {
            float beat = motion.Beat;
            float effort = PlayerHealth.Ease(.12f,.33f,beat)*(1-motion.Sink);
            float wave = sign*Mathf.Sin(beat*47);
            float kick = (.5f+.5f*sign*Mathf.Sin(beat*54))*motion.Strain;
            side.hip.gameObject.SetActive(true);
            side.hip.SetPositionAndRotation(motion.At(sign*.145f,.78f,0),
                motion.Body*Quaternion.Euler(-29*kick,0,sign*5*kick));
            side.knee.localRotation = Quaternion.Euler(34*kick,0,0);
            side.ankle.localRotation = Quaternion.Euler(-11*kick,0,0);
            side.hand.localPosition = new Vector3(sign*(.295f + .052f*wave*effort),
                -.39f + effort*(.218f+.058f*wave) - .07f*motion.Impact,.48f+.055f*wave*effort);
            side.hand.localRotation = Quaternion.Euler(-24+21*wave*effort,-sign*33,-sign*(64+18*wave));
            AlignSleeve(side,new Vector3(sign*.51f,-.41f,.12f));
        }

        private void StruggleInGrip()
        {
            float age = health.GripAge;
            bool toss = health.Ending == PlayerHealth.Finish.Toss;
            if (age >= health.BiteAt - .11f) { gameObject.SetActive(false); return; }
            RightDown = LeftDown = false;
            handSpace.SetPositionAndRotation(eyes.position, eyes.rotation);
            float yank = PlayerHealth.Ease(.43f, .65f, age);
            float launch = toss ? PlayerHealth.Ease(.97f, 1.34f, age) : PlayerHealth.Ease(1.05f, 1.61f, age);
            float drop = PlayerHealth.Ease(health.BiteAt - .54f, health.BiteAt - .1f, age);
            float recoil = Mathf.Sin(Mathf.PI * PlayerHealth.Ease(.45f, .84f, age));
            left.hip.gameObject.SetActive(launch < .5f);
            right.hip.gameObject.SetActive(launch < .5f);
            right.hip.localRotation = Quaternion.Euler(-109 - 22 * yank, 0, 5);
            right.knee.localRotation = Quaternion.Euler(54 - 30 * yank, 0, 0);
            left.hip.localRotation = Quaternion.Euler(-107 + 9 * Mathf.Sin(age * 11), 0, -6);
            left.knee.localRotation = Quaternion.Euler(52 + 19 * Mathf.Sin(age * 11), 0, 0);
            float width = .27f + .12f * launch + .28f * drop;
            float y = -.18f + .106f * recoil + .09f * launch - .26f * drop;
            left.hand.localPosition = new Vector3(-width, y + .048f * Mathf.Sin(age * 7), .48f - .04f * recoil);
            right.hand.localPosition = new Vector3(width, y - .06f * Mathf.Sin(age * 6), .46f + .05f * recoil);
            left.hand.localRotation = Quaternion.Euler(-33 + 34 * launch, 29, 69 - 32 * launch);
            right.hand.localRotation = Quaternion.Euler(-29 + 26 * launch, -35, -72 + 28 * launch);
            AlignSleeve(left, new Vector3(-.6f, -.39f, .12f));
            AlignSleeve(right, new Vector3(.6f, -.39f, .12f));
        }

        // A fist on the handle of the cart. When the handle is below the picture, the hands stay at its lower edge.
        // The middle of the fist is 3 cm above the origin of the hand.
        private void PushCart(Transform hand, float sign, float rise, float stride, float land)
        {
            var grip = eyes.InverseTransformPoint(carry.Cart.Grip(sign));
            grip *= .56f / Mathf.Max(.4f, grip.z);
            hand.localPosition = new Vector3(Mathf.Clamp(grip.x, -.36f, .36f),
                Mathf.Clamp(grip.y - .03f, -.37f, .1f) + .006f * stride * Mathf.Sin(phase * 2f) - .2f * (1f - rise) - .04f * land, .55f);
            hand.localRotation = Quaternion.Euler(-12f, -sign * 12f, -sign * 20f);
        }

        // One thing in one hand: the arm stretched forward, a little to the side. A slim thing stands in the fist, a wider
        // one has the palm at its side.
        // center is the middle of the thing and scale how big it is drawn, so it covers what the real one would.
        private void Hold(int hand, IHandItem item, Transform pivot, Vector3 offset, ref Vector3 elbow, out Vector3 center, out float scale)
        {
            float sign = hand == 0 ? 1f : -1f;
            elbow = new Vector3(.40f * sign, -.46f, .10f) + offset * .5f;
            if (item is LooseItem { IsPickaxe: true })
            {
                // The handle stands in the fist, square to the forearm that comes from below, so the wrist is straight.
                scale = 1f / LooseItem.ModelScale;
                elbow = new Vector3(.38f * sign, -.50f, .08f) + offset * .5f;
                var turn = Quaternion.Euler(-10f, -28f * sign, -8f * sign);
                var fist = new Vector3(.245f * sign, -.225f, .64f) + offset;
                center = fist + turn * item.Middle * scale;
                Place(item, center, turn, scale);
                var palm = fist - turn * Vector3.up * .06f;
                pivot.localRotation = MinerReach.Fist(palm - elbow, turn * Vector3.down);
                pivot.localPosition = palm - pivot.localRotation * MinerArms.Grip;
                return;
            }
            var size = item.Size;
            float biggest = Mathf.Max(size.x, size.y, size.z, .02f);
            if (HandItems.InFist(item))
            {
                // A mug is small next to the glove, so it is drawn a little bigger.
                scale = Mathf.Clamp(.2f / biggest, .70f, 1.3f);
                var stands = Quaternion.Euler(8f, -20f * sign, -6f * sign);
                var fist = new Vector3(.205f * sign, -.185f, .60f) + offset;
                center = fist + stands * Vector3.up * HandItems.FistDrop(size.y * scale);
                Place(item, center, stands, scale);
                pivot.localRotation = MinerReach.Fist(fist - elbow, stands * Vector3.down);
                pivot.localPosition = fist - pivot.localRotation * MinerArms.Grip;
                return;
            }
            scale = .70f * Mathf.Min(1f, .62f / biggest);
            var half = size * (.5f * scale);
            float wide = Mathf.Max(half.x, half.z);
            var rotation = hand == 0 ? PlayerCarry.GripRotation : Quaternion.Euler(12f, 22f, -4f);
            // Small things come a little closer, big ones make room for the view.
            center = new Vector3(sign * (.215f + .55f * Mathf.Max(0f, wide - .07f)), -.165f - .25f * Mathf.Max(0f, half.y - .1f),
                .60f + .8f * Mathf.Max(0f, wide - .08f)) + offset;
            Place(item, center, rotation, scale);
            var side = HandItems.PalmSide(hand);
            var touch = center + side * (HandItems.Surface(item, rotation, side) * scale);
            pivot.localRotation = MinerReach.Flat(touch - elbow, side);
            pivot.localPosition = touch - pivot.localRotation * MinerArms.Grip;
        }

        // A big thing low in front of the body, a hand on each side. It stays under the middle of the view.
        private void HoldBoth(IHandItem item, Vector3 offset, ref Vector3 rightElbow, ref Vector3 leftElbow, out Vector3 center, out float scale)
        {
            var size = item.Size;
            scale = .70f * Mathf.Min(1f, .62f / Mathf.Max(size.x, size.y, size.z, .02f));
            var half = size * (.5f * scale);
            center = new Vector3(0f, -.20f - half.y, .56f + half.z) + offset;
            var turn = Quaternion.Euler(6f, 0f, 0f);
            Place(item, center, turn, scale);
            for (int hand = 0; hand < 2; hand++)
            {
                var side = hand == 0 ? Vector3.right : Vector3.left;
                var pivot = hand == 0 ? right.hand : left.hand;
                var elbow = side * (half.x + .24f) + new Vector3(0f, -.48f, .10f) + offset * .5f;
                var touch = center + turn * (side * (half.x - .005f) + new Vector3(0f, half.y * .35f, -half.z * .3f));
                pivot.localRotation = MinerReach.Flat(touch - elbow, side);
                pivot.localPosition = touch - pivot.localRotation * MinerArms.Grip;
                if (hand == 0) rightElbow = elbow;
                else leftElbow = elbow;
            }
        }

        private void Place(IHandItem item, Vector3 center, Quaternion turn, float scale)
        {
            item.Visual.SetPositionAndRotation(handSpace.TransformPoint(center - turn * item.Middle * scale), handSpace.rotation * turn);
            item.Visual.localScale = Vector3.one * (scale * handSpace.lossyScale.x);
        }

        // An empty hand after a thing has left it: a toss, or it only opens, and then it sinks out of the picture.
        private void LetGo(float away, bool mine, Transform hand, Vector3 from, Quaternion grip, float sign, ref Vector3 elbow)
        {
            float home = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.35f, 1f, away));
            var gone = Vector3.zero;
            if (mine && carry && Time.time - carry.ThrowTime < .4f)
            {
                float toss = Mathf.Sin(Mathf.PI * Mathf.Clamp01(away * 1.65f));
                // One arm swings across the body. Two arms push straight ahead and never meet.
                gone = new Vector3(twoHanded ? 0f : -.12f * sign, .20f, .28f) * toss;
                elbow += new Vector3(-.17f * sign, .09f, .20f) * toss;
            }
            hand.localPosition = Vector3.Lerp(from + gone, hand.localPosition, home);
            hand.localRotation = Quaternion.Slerp(grip, hand.localRotation, home);
        }

        // The left hand holds what F has put there. It needs no button and leaves the right hand to its work.
        private void LeftArm(float dt, Vector3 bob, bool busy, ref Vector3 elbow)
        {
            var item = carry ? carry.Left : null;
            var glass = item as NoiseLure;
            if (!glass || !glass.IsDrink)
            {
                leftMug?.Hide();
                glass = null;
            }
            if (item != null)
            {
                if (item != lastLeft)
                {
                    leftUp = 0f;
                    passed = item == lastRight;
                    passedFrom = rightCenter;
                }
                leftUp = Mathf.MoveTowards(leftUp, 1f, dt * 4.5f);
                float k = Mathf.SmoothStep(0f, 1f, leftUp);
                var below = Vector3.down * (.34f * (1f - k));
                if (glass)
                {
                    if (leftMug == null || leftMug.Kind != glass.ItemKind || leftMug.Mix != glass.Mix)
                    {
                        leftMug?.Dispose();
                        leftMug = new DrinkGlass(handSpace, right.hand.GetComponentInChildren<Renderer>(true), glass.ItemKind, glass.Mix);
                    }
                    elbow = new Vector3(-.42f, -.44f, .10f);
                    var place = new Vector3(-.19f, -.135f, .55f) + bob + below;
                    leftMug.Stand(place, Quaternion.Euler(-5f, 172f, 0f), out var palm, out var stem);
                    leftMug.InHand(glass, false);
                    left.hand.localRotation = MinerReach.Fist(palm - elbow, -stem);
                    left.hand.localPosition = palm - left.hand.localRotation * MinerArms.Grip;
                }
                else
                {
                    Hold(1, item, left.hand, bob + below, ref elbow, out var center, out float scale);
                    // It is handed over in front of the body.
                    if (passed && leftUp < 1f)
                        Place(item, Vector3.Lerp(passedFrom, center, k) + Vector3.down * (.05f * Mathf.Sin(Mathf.PI * k)),
                            Quaternion.Slerp(PlayerCarry.GripRotation, Quaternion.Euler(12f, 22f, -4f), k), scale);
                }
                leftFrom = left.hand.localPosition;
                leftGrip = left.hand.localRotation;
            }
            else if (!busy)
            {
                left.hand.localPosition += Vector3.Scale(Lowered, new Vector3(-1f, 1f, 1f));
                if (leftUp > 0f)
                {
                    leftUp = Mathf.MoveTowards(leftUp, 0f, dt * 4.5f);
                    LetGo(1f - leftUp, carry && carry.ThrewLeft, left.hand, leftFrom, leftGrip, -1f, ref elbow);
                }
            }
            else
            {
                // It has the other side of a big thing. Afterwards it sinks from there.
                leftUp = 1f;
                leftFrom = left.hand.localPosition;
                leftGrip = left.hand.localRotation;
            }
            LeftDown = item == null && !busy && leftUp <= 0f;
            lastLeft = item;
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
