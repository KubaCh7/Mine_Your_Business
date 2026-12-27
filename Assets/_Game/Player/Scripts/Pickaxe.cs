using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    public sealed class Pickaxe : NetworkBehaviour
    {
        [SerializeField] private MiningSettings settings;
        [SerializeField] private Transform eyes, shoulder;
        [SerializeField] private ParticleSystem chips;
        [SerializeField] private Transform worldTool, leftSleeve, leftGlove;
        // Parts of one swing: wind up, a short hang at the top, a fast blow, a stop in the rock, return.
        private const float Top = .37f, Blow = .42f, Contact = .51f, Free = .575f;
        private SwingSpring pivotSpring, angleSpring;
        private float jolt;
        private bool solid;
        private int lastPose = -10;
        public enum ContactKind : byte { Miss, Blocked, Ore, Break }
        public static event System.Action<ContactKind, Vector3> SurfaceHit;
        private ContactKind contact;
        private bool held, repeating;
        private float gripAmount;
        private float phase = 1f;
        private bool struck, aiming;
        private double lastStart;
        private bool pending;
        private PlayerCarry carry;
        private MinerStride stride;

        private PlayerHealth health;
        private DrinkGlass mug;
        private float swingDuration, serverDuration;
        private float SwingDuration => settings.swingSeconds / ((1f + .35f * health.BeerStrength) * health.Dexterity);

        private void Awake()
        {
            carry = GetComponent<PlayerCarry>();
            health = GetComponent<PlayerHealth>();
            swingDuration = serverDuration = settings.swingSeconds;
        }

        public void Stow()
        {
            phase = 1f;
            struck = true;
            pending = aiming = held = repeating = false;
            gripAmount = 0f;
            contact = ContactKind.Miss;
        }

        public override void OnNetworkSpawn()
        {
            lastStart = double.NegativeInfinity;
            if (!IsOwner) stride = new MinerStride(shoulder.parent, transform.position);
            phase = 1f;
            struck = true;
            pending = aiming = held = repeating = false;
            gripAmount = 0f;
        }

        public override void OnNetworkDespawn()
        {
            mug?.Dispose();
            mug = null;
            aiming = pending = held = repeating = false;
            gripAmount = 0f;
            phase = 1f;
        }

        // Called after movement and mouse look so a hit uses this frame's aim.
        public void TickOwner(bool active, bool pressed, bool down)
        {
            if (!IsSpawned || !IsOwner || carry.Occupied) return;
            aiming = active && Trace(eyes.position, eyes.forward, out var aim)
                     && aim.collider.GetComponentInParent<OreDeposit>();
            if (!active) struck = true;
            // Require a fresh press after focus or cursor capture, even if LMB is still down.
            held = active && down && (held || pressed);
            if (active && (pressed || held) && phase >= 1f)
            {
                swingDuration = SwingDuration;
                repeating = gripAmount > .99f;
                phase = 0f;
                contact = ContactKind.Miss;
                struck = solid = false;
                StartSwingRpc();
            }
            phase = Mathf.Min(1f, phase + Time.deltaTime / swingDuration);
            UpdateGrip(phase < .79f || held);
            if (!struck && phase >= Contact)
            {
                struck = true;
                // Stop the head at once. The host's answer reaches a remote player only later.
                solid = Trace(eyes.position, eyes.forward, out _);
                StrikeRpc(eyes.forward);
            }
        }

        private void UpdateGrip(bool engaged)
        {
            float duration = swingDuration * (engaged ? .16f : .21f);
            gripAmount = Mathf.MoveTowards(gripAmount, engaged ? 1f : 0f, Time.deltaTime / duration);
        }

        private bool Trace(Vector3 origin, Vector3 direction, out RaycastHit hit)
        {
            return Physics.Raycast(origin, direction, out hit, settings.reach,
                       Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void StartSwingRpc()
        {
            if (carry.Occupied || !health.IsAlive || health.Busy || health.Drinking) return;
            double now = Time.timeAsDouble;
            if (now - lastStart < serverDuration * .9f) return;
            serverDuration = SwingDuration;
            lastStart = now;
            pending = true;
            ShowSwingRpc(serverDuration);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void ShowSwingRpc(float duration)
        {
            if (IsOwner) return;
            swingDuration = duration;
            phase = 0f;
            contact = ContactKind.Miss;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void StrikeRpc(Vector3 direction)
        {
            if (!pending || carry.Occupied || !health.IsAlive || health.Busy || health.Drinking) return;
            pending = false;
            double elapsed = Time.timeAsDouble - lastStart;
            if (elapsed < serverDuration * .18f || elapsed > serverDuration ||
                !Mathf.Approximately(direction.sqrMagnitude, 1f) ||
                Vector3.Dot(transform.forward, direction) < 0f) return;
            // Remote eyes are inactive. Derive the ray origin from the server's copy of the player.
            if (!Trace(eyes.position, direction, out var hit)) return;
            var deposit = hit.collider.GetComponentInParent<OreDeposit>();
            var kind = ContactKind.Blocked;
            if (deposit)
            {
                if (deposit.Depleted) return;
                kind = deposit.ServerHit(hit.point) ? ContactKind.Break : ContactKind.Ore;
            }
            GameEvents.RaiseNoiseMade(new NoiseInfo
            {
                Kind = NoiseKind.Mining, Position = hit.point, Radius = settings.noiseRadius * health.NoiseMultiplier,
                SourceClientId = OwnerClientId
            });
            ImpactRpc(hit.point, hit.normal, kind);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void ImpactRpc(Vector3 point, Vector3 normal, ContactKind kind)
        {
            contact = kind;
            if (IsOwner) jolt = kind == ContactKind.Break ? 1.5f : 1f;
            SurfaceHit?.Invoke(kind, point);
            if (kind == ContactKind.Blocked) return;
            if (IsOwner) GetComponent<PlayerLook>().OnPickaxeImpact();
            chips.transform.SetPositionAndRotation(point + normal * .025f, Quaternion.LookRotation(normal));
            chips.Emit(kind == ContactKind.Break ? 28 : 16);
            LocalSounds.Play(SoundId.PickaxeHit, point);
        }

        private static float Ease(float a, float b, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        private float Deflection => contact == ContactKind.Blocked
            ? Ease(Contact, .59f, phase) * (1f - Ease(.59f, .8f, phase)) : 0f;

        private bool hiddenHead;
        private void LateUpdate()
        {
            if (!IsSpawned || IsOwner) return;
            stride ??= new MinerStride(shoulder.parent, transform.position);
            float swing = stride.Step(transform, Time.deltaTime);
            bool bitten = health.Grabbed && health.Ending == PlayerHealth.Finish.Drag && health.GripAge >= health.BiteAt + .07f;
            if (bitten != hiddenHead)
            {
                hiddenHead = bitten;
                foreach (Transform piece in shoulder.parent)
                    if (piece.name is "Head" or "Helmet" or "Brim" or "Goggles" or "Stripe")
                        piece.gameObject.SetActive(!bitten);
            }
            var miner = shoulder.parent;
            if (health.OnBack)
            {
                float lean = health.FloorPose;
                float tilt = -87 * lean;
                if (health.Grabbed)
                    tilt -= health.Ending == PlayerHealth.Finish.Toss ? 83 * PlayerHealth.Ease(1.99f, 2.52f, health.GripAge) :
                        17 * PlayerHealth.Ease(.46f, .68f, health.GripAge);
                miner.localRotation = Quaternion.Euler(tilt, 0, 3 * lean * Mathf.Sin(Time.time * 6));
                var headPivot = Vector3.up * .36f - miner.localRotation * Vector3.up * 1.52f;
                miner.localPosition = Vector3.Lerp(miner.localPosition, headPivot, lean);
                miner.localScale = Vector3.one;
            }
            else miner.localRotation = Quaternion.identity;
            bool drinking = health.Drinking;
            bool showTool = !carry.Occupied && !drinking && !health.Busy;
            if (worldTool.gameObject.activeSelf != showTool)
                worldTool.gameObject.SetActive(showTool);
            if (drinking || carry.HasDrink)
            {
                var kind = drinking ? health.SipKind : carry.Lure.ItemKind;
                int mix = drinking ? health.SipMix : carry.Lure.Mix;
                if (mug == null || mug.Kind != kind || mug.Mix != mix)
                {
                    mug?.Dispose();
                    mug = new DrinkGlass(shoulder.parent, shoulder.GetComponentInChildren<Renderer>(true), kind, mix);
                }
                mug.Pose(drinking ? Mathf.Lerp(.2f, 1f, health.SipProgress) : .2f, shoulder: shoulder);
                mug.InHand(carry.Lure, drinking);
                float gesture = carry.HasDrink ? carry.Lure.SnapGesture : 0;
                float flick = carry.HasDrink ? carry.Lure.Flick : 0;
                SetLeftArm(Vector3.Lerp(new Vector3(-.34f, .74f, .12f),
                    new Vector3(-.2f - .13f * flick, 1.4f + .17f * flick, .51f), gesture));
                return;
            }
            mug?.Hide();
            if (carry.Lure)
            {
                shoulder.localRotation = Quaternion.Euler(-62 + swing * 2, 0, -7);
                mug.InHand(carry.Lure, drinking);
                float gesture = carry.HasDrink ? carry.Lure.SnapGesture : 0;
                float flick = carry.HasDrink ? carry.Lure.Flick : 0;
                SetLeftArm(Vector3.Lerp(new Vector3(-.34f, .74f, .12f),
                    new Vector3(-.2f - .13f * flick, 1.4f + .17f * flick, .51f), gesture));
                carry.Lure.Visual.SetPositionAndRotation(shoulder.parent.TransformPoint(.25f, 1.12f, .56f), transform.rotation);
                return;
            }
            if (carry.Holding)
            {
                if (carry.Heavy)
                {
                    var reach = shoulder.parent.InverseTransformPoint(carry.Held.transform.position);
                    shoulder.localRotation = Quaternion.FromToRotation(Vector3.down,
                        reach - new Vector3(.10f, 1.31f, 0));
                    var joint = new Vector3(-.335f, 1.31f, 0);
                    SetLeftArm(joint + Vector3.ClampMagnitude(reach - Vector3.right * .25f - joint, .74f));
                    return;
                }
                shoulder.localRotation = Quaternion.Euler(-68 + swing * 2, 0, -9);
                var gripPoint = new Vector3(0, 1.08f + .012f * swing, .52f);
                SetLeftArm(gripPoint + new Vector3(-.235f, .01f, 0));
                var ore = carry.Held.Visual;
                ore.SetPositionAndRotation(shoulder.parent.TransformPoint(gripPoint), transform.rotation);
                ore.localScale = Vector3.one;
                return;
            }
            phase = Mathf.Min(1f, phase + Time.deltaTime / swingDuration);
            // Keep the off hand on the handle between consecutive network swings.
            UpdateGrip(phase < 1f);
            float grip = Ease(0, 1, gripAmount);
            float raise = Ease(.04f, Top, phase);
            float strike = Mathf.InverseLerp(Blow - .02f, Contact, phase);
            strike *= strike;
            float recover = Ease(Free, .92f, phase);
            // The body rocks back past the rest pose once before it settles.
            recover += .09f * Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.78f, 1f, phase));
            shoulder.localRotation = Quaternion.Euler(-49f - 98f * raise + 87f * strike + 11f * recover - 22f * Deflection,
                                                      7f * raise * (1f - strike), -17f * grip);
            shoulder.localRotation *= Quaternion.Euler(-10 * swing * (1 - grip), 0, 0);
            worldTool.localRotation = Quaternion.Euler(68f + 15f * (strike - recover), -10f, 7f * grip);

            var model = shoulder.parent;
            var target = model.InverseTransformPoint(worldTool.TransformPoint(Vector3.up * .19f));
            var palm = Vector3.Lerp(new Vector3(-.335f, .71f + .035f * Mathf.Abs(swing), .19f * swing), target, grip);
            SetLeftArm(palm);
        }

        private void SetLeftArm(Vector3 palm)
        {
            var joint = new Vector3(-.335f, 1.31f, 0);
            leftGlove.localPosition = palm;
            leftSleeve.localPosition = (joint + palm) * .5f;
            leftSleeve.localRotation = Quaternion.FromToRotation(Vector3.down, palm - joint);
            leftSleeve.localScale = new Vector3(.14f, (joint - palm).magnitude * .9f, .24f);
        }

        // Camera pitch and roll in degrees. Back to zero at the moment of the blow, so it never moves the aim.
        internal Vector2 CameraSwing
        {
            get
            {
                if (phase >= Contact || carry.Occupied) return Vector2.zero;
                float lean = Ease(.05f, Top, phase) * (1f - Ease(Blow - .02f, Contact - .015f, phase));
                return new Vector2(-1.15f, .75f) * lean;
            }
        }

        // Move the arms through a shared arc. The tool stays rigid between the palms.
        public void Pose(Transform hand, Transform support, Transform tool,
                         ref Vector3 rightElbow, ref Vector3 leftElbow)
        {
            float grasp = Ease(0, 1, gripAmount);
            float dt = Mathf.Min(Time.deltaTime, .05f);
            bool hit = contact == ContactKind.Ore || contact == ContactKind.Break;
            bool miss = contact == ContactKind.Miss && !solid;
            // Held down, the next wind-up already starts during the return, so the blows flow together.
            const float Lead = .3f;
            float early = held ? Lead * Mathf.Pow(Mathf.InverseLerp(.76f, 1f, phase), 2f) : 0f;
            float lift = Mathf.InverseLerp(0f, Top, phase);
            float load = repeating ? Mathf.Lerp(Lead, 1f, lift * (2f - lift)) : Ease(.05f, Top, phase);
            // A small move the other way first makes the wind-up readable.
            float dip = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(0f, .13f, phase)) * (repeating ? 0f : 1f);
            float drive = Mathf.InverseLerp(Blow, Contact, phase);
            float drop = drive * drive;
            // The head sticks in the rock for a moment. A blow into the air swings through instead.
            float settle = miss ? Ease(.63f, .97f, phase) : Ease(Free, .95f, phase);
            float follow = miss ? Ease(Contact, .60f, phase) * (1f - settle) : 0f;
            float deflect = Deflection;
            float pry = hit ? Mathf.Sin(Mathf.PI * Mathf.InverseLerp(Free, .84f, phase)) : 0f;
            float raised = load * (1f - drop);
            float extended = drop * (1f - settle);
            float arc = 4f * drop * (1f - drop);
            float returnArc = Mathf.Sin(Mathf.PI * settle);

            // Elbows lift outward on the backswing, then drive down and forward.
            rightElbow += new Vector3(.05f, .20f, -.085f) * raised
                        + new Vector3(-.11f, .085f, -.025f) * extended
                        + new Vector3(.06f, -.018f, .085f) * arc
                        + new Vector3(.055f, -.04f, -.05f) * returnArc;
            leftElbow += new Vector3(-.115f, .18f, -.08f) * raised
                       + new Vector3(.055f, -.055f, .145f) * extended
                       + new Vector3(.035f, -.035f, .055f) * arc;

            var palmOffset = new Vector3(0, -.012f, .056f);
            var rest = hand.localPosition + new Vector3(-.014f, -.014f, .061f);
            var ready = new Vector3(-5f, -36f, 7f) + .55f * new Vector3(
                Mathf.DeltaAngle(-5f, hand.localEulerAngles.x), Mathf.DeltaAngle(-22f, hand.localEulerAngles.y),
                Mathf.DeltaAngle(-17f, hand.localEulerAngles.z));
            var contactAngle = new Vector3(16f, -3f, 32f);
            var carryAngle = Vector3.Lerp(ready, new Vector3(-9f, -12f, 33f), grasp);
            var topAngle = new Vector3(-50f, -7f, 44f);
            var angle = Vector3.Lerp(carryAngle, topAngle, load);
            angle += new Vector3(9f, 2f, -3f) * dip;
            angle = Vector3.Lerp(angle, contactAngle, drop);
            angle += new Vector3(27f, 5f, -6f) * follow + new Vector3(-24f, 13f, -10f) * deflect;
            angle = Vector3.Lerp(angle, Vector3.Lerp(carryAngle, topAngle, early), settle) + new Vector3(-15f, 5f, 4f) * pry;

            var idlePivot = rest + Quaternion.Euler(ready) * Quaternion.Euler(0, 0, -90) * palmOffset;
            var basePivot = Vector3.Lerp(idlePivot, new Vector3(.065f, -.145f, .60f), grasp);
            var impact = Vector3.forward * .97f - Quaternion.Euler(contactAngle) * new Vector3(0, .265f, .315f);
            var topPivot = new Vector3(.090f, .140f, .560f);
            var pivot = Vector3.Lerp(basePivot, topPivot, load);
            pivot += new Vector3(-.008f, -.030f, .028f) * dip;
            pivot = Vector3.Lerp(pivot, impact, drop) + new Vector3(.024f, -.008f, .078f) * arc;
            pivot += new Vector3(-.03f, -.17f, .02f) * follow + new Vector3(.075f, .095f, -.085f) * deflect;
            pivot = Vector3.Lerp(pivot, Vector3.Lerp(basePivot, topPivot, early), settle) + new Vector3(.018f, .045f, -.075f) * pry;

            // Soft on the way up, stiff in the blow, loose and springy on the way back.
            bool blow = phase >= Blow && phase < (miss ? .60f : Free);
            float frequency = blow ? 17f : phase >= 1f ? 6f : phase < Blow ? 6.5f : 4.4f;
            float damping = blow ? .9f : phase >= 1f ? .7f : phase < Blow ? .82f : .52f;
            if (Time.frameCount - lastPose > 2)
            {
                pivotSpring.Reset(pivot);
                angleSpring.Reset(angle);
                jolt = 0f;
            }
            lastPose = Time.frameCount;
            if (jolt > 0f)
            {
                // The rock kicks back through the handle.
                float side = Random.value < .5f ? -1f : 1f;
                pivotSpring.Velocity += new Vector3(.35f * side, .9f, -2.1f) * jolt;
                angleSpring.Velocity += new Vector3(-620f, 170f * side, 260f * side) * jolt;
                jolt = 0f;
            }
            pivot = pivotSpring.Step(pivot, frequency, damping, dt);
            var rotation = Quaternion.Euler(angleSpring.Step(angle, frequency, damping, dt));

            var shaft = rotation * Vector3.up;
            var lower = pivot - shaft * (.118f * grasp);
            // The guide hand slides towards the lower grip on the downswing.
            float slide = Ease(Blow, Contact, phase) * (1f - Ease(.61f, .91f, phase));
            var upper = pivot + shaft * (.139f + .012f * raised - .058f * slide);
            var restingHand = rotation * Quaternion.Euler(0, 0, -90);
            hand.localRotation = Quaternion.Slerp(restingHand, GripRotation(lower, rightElbow, -shaft), grasp);
            hand.localPosition = lower - hand.localRotation * palmOffset;
            var inverse = Quaternion.Inverse(hand.localRotation);
            tool.localRotation = inverse * rotation;
            tool.localPosition = inverse * (pivot - hand.localPosition);

            var guideRotation = GripRotation(upper, leftElbow, shaft);
            support.localRotation = Quaternion.Slerp(support.localRotation, guideRotation, grasp);
            support.localPosition = Vector3.Lerp(support.localPosition, upper - guideRotation * palmOffset, grasp);
        }

        // Align the fingers across the handle and the wrist with the approaching forearm.
        private static Quaternion GripRotation(Vector3 palm, Vector3 elbow, Vector3 across)
        {
            Vector3 forearm = Vector3.ProjectOnPlane(palm - elbow, across);
            return Quaternion.LookRotation(forearm, Vector3.Cross(forearm, across));
        }

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner || !aiming || Event.current.type != EventType.Repaint) return;
            var previous = GUI.color;
            float x = Screen.width * .5f, y = Screen.height * .5f;
            GUI.color = new Color(.07f, .09f, .1f, .75f);
            GUI.DrawTexture(new Rect(x - 3, y - 3, 6, 6), Texture2D.whiteTexture);
            GUI.color = new Color(1f, .85f, .38f);
            GUI.DrawTexture(new Rect(x - 2, y - 2, 4, 4), Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
