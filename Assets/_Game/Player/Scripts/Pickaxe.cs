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
        private const float Contact = .51f;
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
                struck = false;
                StartSwingRpc();
            }
            phase = Mathf.Min(1f, phase + Time.deltaTime / swingDuration);
            UpdateGrip(phase < .79f || held);
            if (!struck && phase >= Contact)
            {
                struck = true;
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
            bool solid = Trace(eyes.position, direction, out var hit);
            var ring = FindAnyObjectByType<Monsters.BriarRing>();
            if (ring && ring.Strike(OwnerClientId,eyes.position,direction,solid ? hit.distance : settings.reach,out var point))
            {
                ImpactRpc(point,-direction,ContactKind.Blocked);
                return;
            }
            if (!solid) return;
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
            if (health.Grabbed && health.Ending == PlayerHealth.Finish.Pit)
            {
                // Use host time, not the interpolated network root, for contact with the swarm.
                var pose = health.SwarmMotion;
                pose.Pose(miner, transform.rotation, Vector3.zero);
                miner.localScale = Vector3.one;
                stride.Struggle(pose);
                worldTool.gameObject.SetActive(false);
                mug?.Hide();
                float brace = Ease(.18f,.39f,pose.Beat)*(1-pose.Sink);
                float wave = Mathf.Sin(pose.Beat*47)*pose.Strain;
                shoulder.localRotation = Quaternion.Euler(-14-72*brace+32*wave, 0, -13+52*brace);
                SetLeftArm(new Vector3(-.39f-.28f*brace, .71f+.43f*brace+.24f*wave, .06f+.34f*brace));
                return;
            }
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
            float raise = Ease(.10f, .34f, phase);
            float strike = Mathf.InverseLerp(.34f, Contact, phase);
            strike *= strike;
            float recover = Ease(.59f, 1f, phase);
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

        // Move the arms through a shared arc. The tool stays rigid between the palms.
        public void Pose(Transform hand, Transform support, Transform tool,
                         ref Vector3 rightElbow, ref Vector3 leftElbow)
        {
            float grasp = Ease(0, 1, gripAmount);
            // Lead with the elbows. The head finishes travelling back as the hands start down.
            float load = Ease(repeating ? 0f : .08f, .335f, phase);
            float drive = Mathf.InverseLerp(.305f, Contact, phase);
            float drop = drive * drive * (1.65f - .65f * drive);
            float head = Mathf.InverseLerp(.345f, Contact, phase);
            head = head * head * (1.4f - .4f * head);
            float rebound = Ease(.56f, .71f, phase);
            float settle = Ease(.665f, .985f, phase);
            float deflect = Deflection;
            float through = Mathf.InverseLerp(Contact, .608f, phase);
            float follow = contact != ContactKind.Miss ? 0f :
                through * (2f - through) * (1f - Ease(.608f, .79f, phase));
            float raised = load * (1f - drop);
            float extended = drop * (1f - settle);
            float arc = 4f * drop * (1f - drop);
            float pull = Mathf.Sin(Mathf.PI * load) * (1f - drop);
            // Brief compression against solid ore, then pull the head free in one motion.
            float brace = contact == ContactKind.Ore || contact == ContactKind.Break
                ? Ease(Contact, .54f, phase) * (1f - Ease(.54f, .615f, phase)) : 0f;
            float returnArc = Mathf.Sin(Mathf.PI * settle);

            // Elbows lift outward on the backswing, then drive down and forward.
            rightElbow += new Vector3(.035f, .23f, -.065f) * raised
                        + new Vector3(-.11f, .085f, -.025f) * extended
                        + new Vector3(.06f, -.018f, .085f) * arc
                        + new Vector3(.055f, -.04f, -.05f) * returnArc;
            leftElbow += new Vector3(-.105f, .22f, -.07f) * raised
                       + new Vector3(.055f, -.055f, .145f) * extended
                       + new Vector3(.035f, -.035f, .055f) * arc
                       + new Vector3(.025f, -.02f, .025f) * brace;

            var palmOffset = new Vector3(0, -.012f, .056f);
            var rest = hand.localPosition + new Vector3(-.014f, -.014f, .061f);
            var ready = new Vector3(-5f, -36f, 7f) + .55f * new Vector3(
                Mathf.DeltaAngle(-5f, hand.localEulerAngles.x), Mathf.DeltaAngle(-22f, hand.localEulerAngles.y),
                Mathf.DeltaAngle(-17f, hand.localEulerAngles.z));
            var carry = Vector3.Lerp(ready, new Vector3(-9f, -12f, 33f), grasp);
            var angle = Vector3.Lerp(carry, new Vector3(-42f, -3f, 41f), load);
            var contactAngle = new Vector3(16f, -3f, 32f);
            angle = Vector3.Lerp(angle, contactAngle, head);
            angle += new Vector3(-8f, -2f, -3f) * rebound + Vector3.right * (10f * follow);
            angle += new Vector3(-19f, 11f, -8f) * deflect;
            angle += new Vector3(-3f, 4f, 3f) * pull + new Vector3(1.3f, 0, -.5f) * brace;
            var rotation = Quaternion.Euler(Vector3.Lerp(angle, carry, settle));

            var idlePivot = rest + Quaternion.Euler(ready) * Quaternion.Euler(0, 0, -90) * palmOffset;
            var basePivot = Vector3.Lerp(idlePivot, new Vector3(.065f, -.145f, .60f), grasp);
            var pivot = Vector3.Lerp(basePivot, new Vector3(.038f, .215f, .525f), load);
            var impact = Vector3.forward * .97f - Quaternion.Euler(contactAngle) * new Vector3(0, .265f, .315f);
            pivot = Vector3.Lerp(pivot, impact, drop);
            pivot += new Vector3(.02f, .03f, -.11f) * rebound + Vector3.down * (.13f * follow);
            pivot += new Vector3(.075f, .095f, -.085f) * deflect;
            pivot += new Vector3(.056f, -.026f, -.045f) * pull
                   + new Vector3(.024f, -.008f, .078f) * arc
                   + new Vector3(-.003f, -.011f, .007f) * brace;
            pivot = Vector3.Lerp(pivot, basePivot, settle);
            pivot += new Vector3(.044f, -.046f, -.028f) * returnArc;

            var shaft = rotation * Vector3.up;
            var lower = pivot - shaft * (.118f * grasp);
            // The guide hand slides towards the lower grip on the downswing.
            float slide = Ease(.353f, Contact, phase) * (1f - Ease(.61f, .91f, phase));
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
