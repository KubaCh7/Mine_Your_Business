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
        private const float Top = .25f, Blow = .29f, Contact = .40f, Free = .49f;
        private SwingSpring pivotSpring, angleSpring;
        private float jolt, ringAge = 1f, ringForce;
        private bool solid;
        private int lastPose = -10;
        public enum ContactKind : byte { Miss, Blocked, Ore, Break, Stone }   // Stone = a piece of bare cave wall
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
        private DrinkGlass mug, leftMug;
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
            leftMug?.Dispose();
            mug = leftMug = null;
            aiming = pending = held = repeating = false;
            gripAmount = 0f;
            phase = 1f;
        }

        // Called after movement and mouse look so a hit uses this frame's aim.
        public void TickOwner(bool active, bool pressed, bool down)
        {
            if (!IsSpawned || !IsOwner) return;
            if (!carry.PickaxeOut)
            {
                aiming = false;
                return;
            }
            aiming = active && Trace(eyes.position, eyes.forward, out var aim)
                     && DepositAt(aim);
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
            UpdateGrip(phase < .86f || held);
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

        private static readonly RaycastHit[] traced = new RaycastHit[32];

        private bool Trace(Vector3 origin, Vector3 direction, out RaycastHit hit)
        {
            // Looking down, the eyes can leave the player's own capsule. Never hit yourself.
            hit = default;
            int count = Physics.RaycastNonAlloc(origin, direction, traced, settings.reach,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!traced[i].collider.transform.IsChildOf(transform) && (!hit.collider || traced[i].distance < hit.distance))
                    hit = traced[i];
            return hit.collider;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void StartSwingRpc()
        {
            if (!carry.PickaxeOut || !health.IsAlive || health.Busy || health.Drinking) return;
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
            if (!pending || !carry.PickaxeOut || !health.IsAlive || health.Busy || health.Drinking) return;
            pending = false;
            double elapsed = Time.timeAsDouble - lastStart;
            if (elapsed < serverDuration * .18f || elapsed > serverDuration ||
                !Mathf.Approximately(direction.sqrMagnitude, 1f) ||
                Vector3.Dot(transform.forward, direction) < 0f) return;
            // Remote eyes are inactive. Derive the ray origin from the server's copy of the player.
            // The gnomes have no colliders: the blow meets them before the wall or the ore behind them.
            bool solid = Trace(eyes.position, direction, out var hit);
            var ring = FindAnyObjectByType<Monsters.BriarRing>();
            if (ring && ring.Strike(OwnerClientId, eyes.position, direction, solid ? hit.distance : settings.reach, out var gnome))
            {
                ImpactRpc(gnome, -direction, ContactKind.Blocked);
                return;
            }
            var statues = FindAnyObjectByType<Monsters.Petrified>();
            if (statues && statues.Strike(OwnerClientId, eyes.position, direction, solid ? hit.distance + .1f : settings.reach, out var stone))
            {
                GameEvents.RaiseNoiseMade(new NoiseInfo
                {
                    Kind = NoiseKind.Mining, Position = stone, Radius = settings.noiseRadius * health.NoiseMultiplier, SourceClientId = OwnerClientId
                });
                ImpactRpc(stone, -direction, ContactKind.Stone);
                return;
            }
            if (!solid) return;
            var deposit = DepositAt(hit);
            var kind = ContactKind.Blocked;
            if (deposit)
            {
                if (deposit.Depleted) return;
                kind = deposit.ServerHit(hit.point, direction, deposit.IsCore(hit.collider)) ? ContactKind.Break : ContactKind.Ore;
            }
            else if (settings.digWalls && !DigOff && GameServices.Digger != null && GameServices.Digger.ServerDig(hit.point, hit.normal, settings.dentRadius, settings.dentDepth))
                kind = ContactKind.Stone;
            GameEvents.RaiseNoiseMade(new NoiseInfo
            {
                Kind = NoiseKind.Mining, Position = hit.point, Radius = settings.noiseRadius * health.NoiseMultiplier,
                SourceClientId = OwnerClientId
            });
            // Rock that stands out of the wall or a dent in it: the splinters fly from what the players see.
            var place = hit.point;
            if (kind != ContactKind.Blocked && hit.normal.y < .75f && !hit.rigidbody && GameServices.World != null)
                place = GameServices.World.WallFace(place, hit.normal);
            ImpactRpc(place, hit.normal, kind);
        }

        private static readonly bool DigOff = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nodig") >= 0;

        // An ore in a cave wall has no stone of its own: a blow at the wall right beside it counts for it.
        private static OreDeposit DepositAt(RaycastHit hit)
        {
            var deposit = hit.collider.GetComponentInParent<OreDeposit>();
            return deposit || hit.rigidbody ? deposit : OreDeposit.Near(hit.point);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void ImpactRpc(Vector3 point, Vector3 normal, ContactKind kind)
        {
            contact = kind;
            if (IsOwner) jolt = kind == ContactKind.Break ? 1.5f : 1f;
            SurfaceHit?.Invoke(kind, point);
            if (kind == ContactKind.Blocked) return;
            if (kind == ContactKind.Stone) OreRubble.Wall(point, normal);
            if (IsOwner) GetComponent<PlayerLook>().OnPickaxeImpact();
            chips.transform.SetPositionAndRotation(point + normal * .025f, Quaternion.LookRotation(normal));
            // Small sparks of steel on stone. The stone itself flies out of OreDeposit and OreRubble.
            for (int i = kind == ContactKind.Break ? 26 : 16; i > 0; i--)
                chips.Emit(new ParticleSystem.EmitParams { startSize = Random.Range(.010f, .022f) }, 1);
            LocalSounds.Play(SoundId.PickaxeHit, point);
        }

        private static float Ease(float a, float b, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        private float Deflection => contact == ContactKind.Blocked
            ? Ease(Contact, .47f, phase) * (1f - Ease(.47f, .72f, phase)) : 0f;

        private bool hiddenHead;
        private void LateUpdate()
        {
            if (IsSpawned && !IsOwner) PoseFigure();
        }

        // The block figure takes the pose the other players see. For the owner only when it stands at a mirror.
        internal void PoseFigure()
        {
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
                leftMug?.Hide();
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
            bool showTool = carry.ToolShown && !drinking && !health.Busy;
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
                if (!LeftHolds(swing)) SetLeftArm(Vector3.Lerp(new Vector3(-.34f, .74f, .12f),
                    new Vector3(-.2f - .13f * flick, 1.4f + .17f * flick, .51f), gesture));
                return;
            }
            mug?.Hide();
            if (carry.Heavy)
            {
                var reach = shoulder.parent.InverseTransformPoint(carry.Held.transform.position);
                shoulder.localRotation = Quaternion.FromToRotation(Vector3.down,
                    reach - new Vector3(.10f, 1.31f, 0));
                var joint = new Vector3(-.335f, 1.31f, 0);
                SetLeftArm(joint + Vector3.ClampMagnitude(reach - Vector3.right * .25f - joint, .74f));
                return;
            }
            if (carry.Cart)
            {
                var bar = shoulder.parent.InverseTransformPoint(carry.Cart.Grip(1f));
                shoulder.localRotation = Quaternion.FromToRotation(Vector3.down, bar - new Vector3(.335f, 1.31f, 0));
                var root = new Vector3(-.335f, 1.31f, 0);
                SetLeftArm(root + Vector3.ClampMagnitude(shoulder.parent.InverseTransformPoint(carry.Cart.Grip(-1f)) - root, .74f));
                return;
            }
            if (carry.BothHands)
            {
                // Low and close in front of the body, a hand on each side.
                var item = carry.Right;
                var half = item.Size * .5f;
                var middle = new Vector3(0f, Mathf.Min(1.05f, 1.30f - half.y) + .012f * swing, .32f + Mathf.Max(half.x, half.z));
                item.Visual.SetPositionAndRotation(shoulder.parent.TransformPoint(middle - item.Middle), shoulder.parent.rotation);
                item.Visual.localScale = Vector3.one;
                var grasp = middle + new Vector3(half.x, half.y * .2f, -half.z * .4f);
                RightPalm = shoulder.parent.TransformPoint(grasp);
                shoulder.localRotation = Quaternion.FromToRotation(Vector3.down, grasp - shoulder.localPosition);
                SetLeftArm(new Vector3(-grasp.x, grasp.y, grasp.z));
                return;
            }
            if (carry.Occupied)
            {
                // One thing in one hand. PlayerMiner moves it into the palm of the miner everybody sees.
                var hand = Hold(0, carry.Right, swing);
                RightPalm = shoulder.parent.TransformPoint(hand);
                shoulder.localRotation = Quaternion.FromToRotation(Vector3.down, hand - shoulder.localPosition);
                if (!LeftHolds(swing)) SetLeftArm(HangingLeft(swing));
                return;
            }
            if (!carry.PickaxeOut)
            {
                // Empty hands: both arms hang and swing with the steps.
                shoulder.localRotation = Quaternion.Euler(18 * swing, 0, -4);
                if (!LeftHolds(swing)) SetLeftArm(HangingLeft(swing));
                return;
            }
            if (!IsOwner)
            {
                phase = Mathf.Min(1f, phase + Time.deltaTime / swingDuration);
                UpdateGrip(phase < 1f);
            }
            float grip = Ease(0, 1, gripAmount);
            float raise = Ease(.04f, Top, phase);
            float strike = Mathf.InverseLerp(Blow - .02f, Contact, phase);
            strike *= strike;
            float recover = Ease(Free, .90f, phase);
            // The body rocks back past the rest pose once before it settles.
            recover += .09f * Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.78f, 1f, phase));
            shoulder.localRotation = Quaternion.Euler(-49f - 98f * raise + 116f * strike - 18f * recover - 22f * Deflection,
                                                      12f * raise * (1f - strike), 9f * raise * (1f - strike) - 5f * grip);
            shoulder.localRotation *= Quaternion.Euler(-10 * swing * (1 - grip), 0, 0);
            worldTool.localRotation = Quaternion.Euler(68f - 22f * raise * (1f - strike) + 46f * (strike - recover), -10f, 7f * grip);

            // Only the right hand works. The left arm hangs and counters the blow.
            var palm = new Vector3(-.335f, .71f + .035f * Mathf.Abs(swing) + .05f * raise * (1f - strike),
                .19f * swing + grip * (.16f * raise * (1f - strike) - .13f * strike * (1f - recover)));
            if (!LeftHolds(swing)) SetLeftArm(palm);
        }

        private static Vector3 HangingLeft(float swing) => new(-.335f, .71f + .035f * Mathf.Abs(swing), .19f * swing);

        // The left hand holds what F has put there, whatever the right one does.
        private bool LeftHolds(float swing)
        {
            var item = carry.Left;
            if (item is not NoiseLure { IsDrink: true } glass)
            {
                leftMug?.Hide();
                if (item == null) return false;
                SetLeftArm(Hold(1, item, swing));
                return true;
            }
            if (leftMug == null || leftMug.Kind != glass.ItemKind || leftMug.Mix != glass.Mix)
            {
                leftMug?.Dispose();
                leftMug = new DrinkGlass(shoulder.parent, shoulder.GetComponentInChildren<Renderer>(true), glass.ItemKind, glass.Mix);
            }
            leftMug.Stand(new Vector3(-.23f, 1.12f + .012f * swing, .46f), Quaternion.Euler(-4f, 172f, 0f), out var palm, out _);
            leftMug.InHand(glass, false);
            SetLeftArm(palm);
            return true;
        }

        // Where the right palm belongs on a carried thing, in the world. The block arm has one length and only points there.
        internal Vector3 RightPalm { get; private set; }

        // Puts a thing in front of one shoulder and returns where the palm goes, in the space of the block figure.
        private Vector3 Hold(int hand, IHandItem item, float swing)
        {
            float sign = hand == 0 ? 1f : -1f;
            var figure = shoulder.parent;
            var turn = item is LooseItem { IsPickaxe: true } ? Quaternion.Euler(16f, -20f * sign, -20f * sign) : Quaternion.Euler(6f, -12f * sign, 0f);
            var size = item.Size;
            Vector3 palm, middle;
            if (item is LooseItem { IsPickaxe: true })
            {
                palm = new Vector3(.33f * sign, 1.04f + .012f * swing, .48f);
                middle = palm + turn * (item.Middle + Vector3.up * .08f);
            }
            else if (HandItems.InFist(item))
            {
                palm = new Vector3(.27f * sign, 1.10f + .012f * swing, .50f);
                middle = palm + turn * Vector3.up * HandItems.FistDrop(size.y);
            }
            else
            {
                // A big thing is held further out and lower, so it is not inside the chest and not in the face.
                float wide = Mathf.Max(size.x, size.z) * .5f;
                middle = new Vector3(sign * (.24f + .35f * Mathf.Max(0f, wide - .12f)), 1.13f + .012f * swing - .30f * Mathf.Max(0f, size.y * .5f - .15f),
                    .50f + .85f * Mathf.Max(0f, wide - .14f));
                var side = HandItems.PalmSide(hand);
                palm = middle + side * HandItems.Surface(item, turn, side);
            }
            item.Visual.SetPositionAndRotation(figure.TransformPoint(middle - turn * item.Middle), figure.rotation * turn);
            item.Visual.localScale = Vector3.one;
            return palm;
        }

        internal void HideGlass()
        {
            mug?.Hide();
            leftMug?.Hide();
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
                if (phase >= Contact || !carry.PickaxeOut) return Vector2.zero;
                float lean = Ease(.05f, Top, phase) * (1f - Ease(Blow - .02f, Contact - .02f, phase));
                return new Vector2(-1.3f, -1f) * lean;
            }
        }

        // One-handed swing. The right arm moves the tool, the left hand only balances the body.
        public void Pose(Transform hand, Transform support, Transform tool,
                         ref Vector3 rightElbow, ref Vector3 leftElbow)
        {
            float grasp = Ease(0, 1, gripAmount);
            float dt = Mathf.Min(Time.deltaTime, .05f);
            bool hit = contact == ContactKind.Ore || contact == ContactKind.Break;
            bool miss = contact == ContactKind.Miss && !solid;
            // With the button held, the next wind-up starts at the end of the return.
            const float early = .45f;
            float load = repeating ? Mathf.Lerp(early, 1f, Ease(-.12f, Top, phase)) : Ease(.02f, Top, phase);
            float next = held ? early * Ease(.70f, 1f, phase) : 0f;
            float dip = repeating ? 0f : Mathf.Sin(Mathf.PI * Mathf.InverseLerp(0f, .10f, phase));
            float drive = Mathf.InverseLerp(Blow, Contact, phase);
            // The arm goes first and the head whips over at the end of the blow.
            float arm = Mathf.Pow(drive, 1.5f), whip = drive * drive * drive;
            // The head sticks in the rock for a moment. A blow into the air swings through instead.
            float settle = miss ? Ease(.58f, .88f, phase) : Ease(Free, .82f, phase);
            float follow = miss ? Ease(Contact, .52f, phase) * (1f - settle) : 0f;
            float deflect = Deflection;
            float pry = hit ? Mathf.Sin(Mathf.PI * Mathf.InverseLerp(Free, .68f, phase)) : 0f;
            float raised = load * (1f - arm);
            float extended = arm * (1f - settle);
            float arc = 4f * arm * (1f - arm);

            // The whole arm works: the elbow stays under the raised fist, then comes up behind the blow.
            rightElbow += new Vector3(-.13f, -.06f, .12f) * Mathf.Max(raised, next)
                        + new Vector3(-.07f, .25f, -.04f) * extended;
            // Between the blows the forearm comes from below and lines up with the fist, so the wrist stays straight.
            rightElbow += new Vector3(-.15f, -.105f, -.06f) * (1f - Mathf.Clamp01(Mathf.Max(raised, next) + extended));
            // The free hand comes forward for balance and is pulled back by the blow.
            support.localPosition += new Vector3(.03f, .035f, .05f) * raised + new Vector3(-.035f, -.05f, -.10f) * extended;
            support.localRotation *= Quaternion.Euler(8f * raised - 14f * extended, 0, 0);

            var palmOffset = new Vector3(0, -.012f, .056f);
            var rest = hand.localPosition + new Vector3(-.056f, .027f, .06f);
            var ready = new Vector3(-14f, -26f, -3f) + .55f * new Vector3(
                Mathf.DeltaAngle(-5f, hand.localEulerAngles.x), Mathf.DeltaAngle(-22f, hand.localEulerAngles.y),
                Mathf.DeltaAngle(-17f, hand.localEulerAngles.z));
            // The head goes back over the right shoulder and comes down across the view.
            var raisedAngle = new Vector3(-64f, -14f, -16f);
            var contactAngle = new Vector3(38f, -12f, 26f);
            var carryAngle = Vector3.Lerp(ready, new Vector3(-14f, -24f, -3f), grasp);
            var angle = Vector3.Lerp(carryAngle, raisedAngle, load);
            angle += new Vector3(8f, 2f, 3f) * dip;
            angle = Vector3.Lerp(angle, contactAngle, whip);
            angle += new Vector3(34f, 8f, 10f) * follow + new Vector3(-30f, 15f, -12f) * deflect;
            angle = Vector3.Lerp(angle, Vector3.Lerp(carryAngle, raisedAngle, next), settle) + new Vector3(-10f, 3f, -3f) * pry;

            var basePivot = Vector3.Lerp(rest, new Vector3(.26f, -.17f, .56f), grasp);
            var raisedPivot = new Vector3(.31f, .02f, .45f);
            var impact = Vector3.forward * .97f - Quaternion.Euler(contactAngle) * new Vector3(0, .265f, .315f);
            var pivot = Vector3.Lerp(basePivot, raisedPivot, load);
            pivot += new Vector3(-.01f, -.03f, .03f) * dip;
            pivot = Vector3.Lerp(pivot, impact, arm) + new Vector3(.02f, .10f, .05f) * arc;
            pivot += new Vector3(-.10f, -.19f, .03f) * follow + new Vector3(.07f, .08f, -.10f) * deflect;
            pivot = Vector3.Lerp(pivot, Vector3.Lerp(basePivot, raisedPivot, next), settle) + new Vector3(.02f, .02f, -.08f) * pry;

            // Loose on the way up, very stiff in the blow, springy on the way back.
            bool blow = phase >= Blow && phase < (miss ? .52f : Free);
            float frequency = blow ? 24f : phase >= 1f ? 6f : phase < Blow ? 9f : 6f;
            float damping = blow ? .9f : phase >= 1f ? .75f : phase < Blow ? .8f : .85f;
            if (Time.frameCount - lastPose > 2)
            {
                pivotSpring.Reset(pivot);
                angleSpring.Reset(angle);
                jolt = 0f;
            }
            lastPose = Time.frameCount;
            if (jolt > 0f)
            {
                ringForce = jolt * (Random.value < .5f ? -1f : 1f);
                ringAge = jolt = 0f;
            }
            pivot = pivotSpring.Step(pivot, frequency, damping, dt);
            angle = angleSpring.Step(angle, frequency, damping, dt);
            if (ringAge < .3f)
            {
                // The head is stuck, so the blow shakes the handle and the hand around it.
                float fade = Mathf.Exp(-15f * ringAge), shake = Mathf.Cos(150f * ringAge) * fade;
                angle += new Vector3(-5.5f * Mathf.Abs(ringForce) * shake, 2.6f * ringForce * shake, 4.5f * ringForce * shake);
                pivot += new Vector3(.006f * ringForce * shake, .012f * shake, -.022f * fade) * Mathf.Abs(ringForce);
                ringAge += dt;
            }
            var rotation = Quaternion.Euler(angle);

            var shaft = rotation * Vector3.up;
            var lower = pivot - shaft * Mathf.Lerp(.075f, .118f, grasp);
            hand.localRotation = GripRotation(lower, rightElbow, -shaft);
            hand.localPosition = lower - hand.localRotation * palmOffset;
            var inverse = Quaternion.Inverse(hand.localRotation);
            tool.localRotation = inverse * rotation;
            tool.localPosition = inverse * (pivot - hand.localPosition);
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
