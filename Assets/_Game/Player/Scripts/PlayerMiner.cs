using System;
using CaveTest;
using MineYourBusiness.Core;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace MineYourBusiness.Player
{
    // The look of a player: the miner from the wardrobe, in the clothes its owner picked there.
    // The block figure "Miner" of the prefab stays, but nobody sees it. Pickaxe, MinerStride and the drinks still pose
    // it, and the wardrobe miner puts its hands where the block figure has its gloves.
    // Others see the whole miner. The owner sees its body from the eyes, without the head, and MinerArms in front.
    // Sits on the player prefab (Mine Your Business > Build Main scene adds it).
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)]   // LateUpdate after the block figure and FirstPersonRig are posed
    public sealed class PlayerMiner : NetworkBehaviour
    {
        // Command line, for two windows on one computer, which share the saved look: -look 0 to 3.
        private const string LookArgument = "-look";
        private const int LongestCode = 1500;
        private const float BehindEyes = -.24f;      // the body stands a little behind the camera, as in the solo game
        private const float RunFrom = 5.4f;          // m/s, between walkSpeed and sprintSpeed of PlayerSettings
        private const float WalkClip = 2.6f, RunClip = 6f;   // m/s at which the feet of the clips do not slide

        // Which preset a player without a saved look gets, by client id.
        private static readonly int[] FirstLooks = { 1, 0, 2, 3 };

        private readonly NetworkVariable<FixedString4096Bytes> look = new(default, NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        // The block figure.
        private Transform model, shoulder, rightGlove, leftGlove, tool, headPiece;
        private Vector3 toolHome;
        private Material[] tinted;
        // The wardrobe miner.
        private Miner miner;
        private SkinnedMeshRenderer[] heads;
        private MinerArms arms;
        private FirstPersonRig rig;
        private bool visible = true, headless;

        private PlayerHealth health;
        private PlayerCarry carry;
        private PlayerMovement movement;
        private PlatformRider rider;

        private Transform floor;
        private Vector3 last, velocity;
        private float legYaw, airTime, fallSpeed, landedAt = -9f, landing, low;
        private float rightHold, leftHold, lean;
        private bool airborne;

        // For tests: metres between the right palm and the handle of the pickaxe before the tool is moved into the hand.
        internal float ToolOffset { get; private set; }
        internal string Code => miner ? miner.Code : "";
        internal Miner Body => miner;

        private void Awake()
        {
            health = GetComponent<PlayerHealth>();
            carry = GetComponent<PlayerCarry>();
            movement = GetComponent<PlayerMovement>();
            rider = GetComponent<PlatformRider>();
            rig = GetComponentInChildren<FirstPersonRig>(true);
            model = transform.Find("Miner");
            shoulder = Piece(model, "Shoulder_R");
            rightGlove = Piece(shoulder, "Glove");
            leftGlove = Piece(model, "Glove");
            tool = Piece(shoulder, "Pickaxe");
            headPiece = Piece(model, "Head");
            if (tool) toolHome = tool.localPosition;
        }

        private static Transform Piece(Transform parent, string piece)
        {
            var found = parent ? parent.Find(piece) : null;
            if (!found) Debug.LogError("PlayerMiner: the player prefab has no " + piece + ".");
            return found;
        }

        public override void OnNetworkSpawn()
        {
            look.OnValueChanged += Changed;
            if (IsOwner)
            {
                MinerLook.Default = MinerLook.Preset(FirstLooks[OwnerClientId % (ulong)FirstLooks.Length]);
                string[] arguments = Environment.GetCommandLineArgs();
                int at = Array.IndexOf(arguments, LookArgument);
                if (at >= 0 && at + 1 < arguments.Length && int.TryParse(arguments[at + 1], out int preset))
                    MinerLook.Try(MinerLook.Preset(preset));
                MinerLook.Changed += Send;
            }
            Build();
            if (IsOwner) Send();
            else if (look.Value.Length > 0) Wear(look.Value.ToString());
        }

        public override void OnNetworkDespawn()
        {
            look.OnValueChanged -= Changed;
            if (IsOwner)
            {
                MinerLook.Changed -= Send;
                MinerLook.Default = MinerLook.Preset(1);
            }
            arms?.Dispose();
            arms = null;
            if (miner) Destroy(miner.gameObject);
            miner = null;
            if (tinted != null)
                foreach (var material in tinted) Destroy(material);
            tinted = null;
        }

        // Owner: the look is on the disk of its computer, everybody else gets it from here.
        private void Send()
        {
            string code = MinerLook.Saved;
            if (code.Length > LongestCode) code = MinerLook.Default;
            look.Value = new FixedString4096Bytes(code);
            Wear(code);
        }

        private void Changed(FixedString4096Bytes before, FixedString4096Bytes now)
        {
            if (!IsOwner) Wear(now.ToString());
        }

        private void Wear(string code)
        {
            if (!miner) return;
            miner.Apply(code);
            arms?.Wear(code);
            TintPieces();
        }

        private void Build()
        {
            if (!model || !shoulder || !rightGlove || !leftGlove || !tool || !headPiece) return;
            // The materials of the cave need the light the world sets. The test scenes without it use the plain ones.
            miner = Miner.Create(IsOwner ? "Body (own)" : "Body", IsOwner ? transform : model, GameServices.World != null);
            if (!miner) return;
            heads = MinerBody.Heads(miner);
            visible = true;
            headless = false;
            foreach (var piece in model.GetComponentsInChildren<MeshRenderer>(true))
                if (!piece.transform.IsChildOf(tool)) piece.forceRenderingOff = true;
            if (IsOwner)
            {
                miner.transform.localPosition = new Vector3(0f, 0f, BehindEyes);
                foreach (var part in miner.parts)
                {
                    // The lamp is on the helmet: a shadow of the own body would cover the whole beam.
                    part.shadowCastingMode = ShadowCastingMode.Off;
                    part.updateWhenOffscreen = true;
                    part.gameObject.layer = 2;
                }
                ShowHead(false);
                if (rig)
                {
                    var rigTool = rig.transform.Find("Hands/Hand_R/Pickaxe");
                    arms = MinerArms.Create(rig);
                    if (arms != null)
                        foreach (var piece in rig.GetComponentsInChildren<MeshRenderer>(true))
                            if (!rigTool || !piece.transform.IsChildOf(rigTool)) piece.forceRenderingOff = true;
                }
            }
            Still();
        }

        private void ShowHead(bool on)
        {
            if (on == !headless) return;
            headless = !on;
            foreach (var part in heads) part.forceRenderingOff = headless || !visible;
        }

        private void Show(bool on)
        {
            if (on == visible) return;
            visible = on;
            foreach (var part in miner.parts) part.forceRenderingOff = !on;
            if (on && headless)
                foreach (var part in heads) part.forceRenderingOff = true;
        }

        // PlayerHealth throws copies of these pieces when the monster is done with a miner. They get the colours of the clothes.
        private void TintPieces()
        {
            if (tinted == null)
            {
                var pieces = model.GetComponentsInChildren<MeshRenderer>(true);
                tinted = Array.ConvertAll(Array.FindAll(pieces, piece => !piece.transform.IsChildOf(tool)), piece =>
                {
                    var own = new Material(piece.sharedMaterial) { name = piece.name };
                    piece.sharedMaterial = own;
                    return own;
                });
            }
            foreach (var material in tinted)
            {
                string slot = material.name switch
                {
                    "Leg" => "Bottom", "Boot" => "Shoes", "Sleeve" => "Top", "Glove" => "Gloves",
                    "Helmet" or "Brim" => "Hat", _ => null
                };
                if (slot == null) continue;
                string part = miner.Worn(slot);
                if (miner.CanTint(part)) material.color = miner.PartColor(part);
                else if (part.Length == 0) material.color = slot == "Hat" ? miner.HairColor : miner.SkinColor;
            }
        }

        // ---------- every frame ----------

        private void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, .06f);
            if (!IsSpawned || !miner || dt <= 0f) return;
            if (IsOwner)
            {
                bool on = rig && rig.gameObject.activeInHierarchy;
                Show(on);
                if (!on) { Still(); return; }
                arms?.Follow();
            }
            else
            {
                if (!model.gameObject.activeInHierarchy) { Still(); return; }
                ShowHead(headPiece.gameObject.activeSelf);
            }
            Measure(dt);
            Walk(dt);
            Jump(dt);
            if (IsOwner) Own(dt);
            else Others(dt);
        }

        private void Still()
        {
            floor = null;
            last = transform.position;
            velocity = Vector3.zero;
            airTime = fallSpeed = landing = legYaw = rightHold = leftHold = 0f;
            airborne = false;
        }

        // The speed is taken from the drawn position, so it needs nothing from the network. On the train and the lift
        // only the steps on their floor count.
        private void Measure(float dt)
        {
            var now = rider ? Platforms.Get(rider.Platform) : null;
            var at = now ? now.InverseTransformPoint(transform.position) : transform.position;
            if (now != floor || (at - last).sqrMagnitude > 1f)
            {
                floor = now;
                last = at;
            }
            var step = at - last;
            last = at;
            if (now) step = now.TransformVector(step);
            velocity = Vector3.Lerp(velocity, step / dt, 1f - Mathf.Exp(-14f * dt));
        }

        private void Walk(float dt)
        {
            var local = transform.InverseTransformDirection(velocity);
            local.y = 0f;
            float speed = local.magnitude;
            if (health.OnBack || health.Grabbed) speed = 0f;
            float turn = 0f;
            bool back = false;
            if (speed > .4f)
            {
                // The legs turn into the direction of the walk, the chest keeps looking ahead.
                turn = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                back = Mathf.Abs(turn) > 100f;
                if (back) turn -= 180f * Mathf.Sign(turn);
                turn = Mathf.Clamp(turn, -55f, 55f);
                bool run = speed > RunFrom;
                float pace = run ? speed / RunClip : Mathf.Max(.6f, speed / WalkClip);
                miner.Play(run ? "Run" : "Walk", back ? -pace : pace);
            }
            else miner.Play("Idle");
            legYaw = Mathf.Lerp(legYaw, turn, 1f - Mathf.Exp(-10f * dt));
        }

        // The same poses as MinerBody.Jump in the solo game.
        private void Jump(float dt)
        {
            var pose = miner.pose;
            float vertical = velocity.y;
            bool up = Mathf.Abs(vertical) > 1.2f && !health.OnBack && !Physics.Raycast(transform.position + Vector3.up * .2f,
                Vector3.down, .55f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            airTime = up ? airTime + dt : 0f;
            bool air = airTime > .06f;
            if (air)
            {
                if (!airborne) pose.flip = !pose.flip;
                fallSpeed = Mathf.Max(fallSpeed, -vertical);
            }
            else if (airborne)
            {
                landing = Mathf.Clamp01((fallSpeed - 3.5f) / 10f);
                landedAt = Time.time;
                fallSpeed = 0f;
            }
            airborne = air;

            // On the back or in the claws the arms and legs kick.
            bool kicking = health.OnBack || health.Grabbed;
            float rise = air && !kicking ? Mathf.Clamp01((vertical - .8f) / 3.5f) : 0f;
            float fall = kicking ? .7f : air ? Mathf.Clamp01((-vertical - 4.5f) / 5f) : 0f;
            float k = 1f - Mathf.Exp(-dt * (air ? 13f : 18f));
            pose.rise = Mathf.Lerp(pose.rise, rise, k);
            pose.fall = Mathf.Lerp(pose.fall, fall, k);
            pose.tuck = Mathf.Lerp(pose.tuck, air && !kicking ? 1f - rise - fall : 0f, k);
            pose.phase += dt * (kicking ? 8f : Mathf.Lerp(7f, 15f, Mathf.Clamp01(-vertical / 16f)));

            bool moving = new Vector2(velocity.x, velocity.z).sqrMagnitude > .2f;
            // Bent less on the move, so the steps still show.
            low = Mathf.MoveTowards(low, movement.Crouching && !kicking ? moving ? .6f : .95f : 0f, dt * 5f);
            float since = Time.time - landedAt;
            float squash = air || kicking ? 0f : since < .07f ? landing * since / .07f :
                landing * Mathf.Pow(Mathf.Clamp01(1f - (since - .07f) / Mathf.Lerp(.28f, .6f, landing)), 2f);
            if (moving) squash *= .55f;
            pose.crouch = Mathf.Max(low, Mathf.Clamp01(squash * 1.7f - .7f));
            pose.land = Mathf.Clamp01(squash * 1.8f) * (1f - pose.crouch);
        }

        private void TurnLegs(Quaternion stand)
        {
            var body = miner.transform;
            body.localRotation = stand * Quaternion.Euler(0f, legYaw, 0f);
            var spine = miner.pose.spine;
            spine.rotation = Quaternion.AngleAxis(-legYaw, body.up) * spine.rotation;
        }

        // The own body: seen from the eyes when looking down. The arms are MinerArms, so the ones of the body are folded away.
        private void Own(float dt)
        {
            lean = Mathf.MoveTowards(lean, health.OnBack ? 1f : 0f, dt * 3.5f);
            float amount = Mathf.SmoothStep(0f, 1f, lean);
            var stand = Quaternion.Euler(-87f * amount, 0f, 0f);
            // Flat on the back the head lies under the camera and the feet point ahead.
            miner.transform.localPosition = Vector3.Lerp(new Vector3(0f, 0f, BehindEyes - .2f * miner.pose.crouch),
                Vector3.up * .14f - stand * Vector3.up * 1.52f, amount);
            TurnLegs(stand);
            foreach (var arm in miner.pose.ua) arm.localScale = Vector3.zero;
        }

        // A miner somebody else plays. Pickaxe has just posed the block figure.
        private void Others(float dt)
        {
            var body = miner.transform;
            // Crouching squeezes the block figure. The miner bends its knees instead.
            var squeeze = model.localScale;
            body.localScale = new Vector3(1f / squeeze.x, 1f / squeeze.y, 1f / squeeze.z);
            var pose = miner.pose;
            bool digging = tool.gameObject.activeSelf, drink = health.Drinking || carry.HasDrink;
            bool thing = !digging && (drink || carry.Occupied);

            // How far the arm is thrown back or down, read from the block arm: 1.31 m is its shoulder.
            var hang = shoulder.localRotation * Vector3.down;
            float raised = digging ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.62f, .8f, hang.y)) : 0f;
            float struck = digging ? Mathf.InverseLerp(-.66f, -.86f, hang.y) : 0f;
            // The mouth of the miner is lower than the one of the block figure, so the glass comes down with the figure.
            float sip = drink ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.2f, 1.5f, GloveHeight)) : 0f;
            var shift = Vector3.down * (.15f * sip);
            if (sip > 0f && !health.OnBack) model.localPosition += shift;
            else shift = Vector3.zero;
            body.localPosition = new Vector3(-shift.x / squeeze.x, -shift.y / squeeze.y, -shift.z / squeeze.z);

            TurnLegs(Quaternion.identity);
            var across = body.rotation * Quaternion.Euler(0f, -legYaw, 0f);
            var swing = Quaternion.Euler(5f * struck - 4f * raised, 6f * raised - 6f * struck, 0f);
            swing = across * swing * Quaternion.Inverse(across);
            pose.spine.rotation = swing * pose.spine.rotation;
            pose.chest.rotation = swing * pose.chest.rotation;
            if (sip > 0f) pose.head.rotation = Quaternion.AngleAxis(-13f * sip, model.right) * pose.head.rotation;

            // ---------- right hand ----------
            Vector3 right = model.right, up = model.up, ahead = model.forward;
            rightHold = Mathf.MoveTowards(rightHold, digging || thing ? 1f : 0f, dt * 7f);
            var pole = right * .6f - up * .8f - ahead * .5f;
            if (digging)
            {
                tool.localPosition = toolHome;
                var handle = tool.position;
                // The head of the miner is wide: the pickaxe goes past it, not through it.
                float past = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.08f, 1.45f, model.InverseTransformPoint(handle).y));
                var palm = handle + (right * .24f - up * .03f + ahead * .05f) * past;
                var got = MinerReach.Reach(pose, 0, palm, -tool.up, true, pole, rightHold);
                ToolOffset = Vector3.Distance(got, handle);
                tool.position = Vector3.Lerp(handle, got, rightHold);
            }
            else if (rightHold > 0f)
            {
                var palm = rightGlove.position;
                // The block arm points at the middle of a dragged crystal. The hand goes to its right side.
                if (carry.Heavy) MinerReach.Reach(pose, 0, palm + right * .2f, right, false, pole, rightHold);
                else if (carry.Holding) Cradle(pose, 0, palm, pole, rightHold);
                else
                {
                    // A glass or a jar stands in the fist and tips with the sip.
                    var stem = Quaternion.AngleAxis(-58f * sip, right) * up;
                    MinerReach.Reach(pose, 0, palm, -stem, true, pole, rightHold);
                }
            }

            // ---------- left hand ----------
            // It is needed for ore and for the gestures with a jar. Otherwise it swings with the walk.
            float wanted = carry.Holding ? 1f : thing ? Mathf.InverseLerp(.82f, 1.05f, leftGlove.localPosition.y) : 0f;
            leftHold = Mathf.MoveTowards(leftHold, wanted, dt * 7f);
            if (leftHold > 0f)
            {
                var palm = leftGlove.position;
                pole = -right * .6f - up * .8f - ahead * .5f;
                if (carry.Holding && !carry.Heavy) Cradle(pose, 1, palm, pole, leftHold);
                else MinerReach.Reach(pose, 1, palm, -right, false, pole, leftHold);
            }
        }

        // One of two hands around an ore, the palm turned to its middle and a little under it.
        private void Cradle(MinerPose pose, int side, Vector3 palm, Vector3 pole, float weight)
        {
            var inward = carry.Held.Visual.position - palm;
            MinerReach.Reach(pose, side, palm + inward.normalized * .03f, -(inward + model.up * .06f).normalized, false, pole, weight);
        }

        private float GloveHeight => model.InverseTransformPoint(rightGlove.position).y;
    }
}
