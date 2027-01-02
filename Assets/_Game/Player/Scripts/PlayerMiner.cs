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
    public sealed partial class PlayerMiner : NetworkBehaviour
    {
        // Command line, for two windows on one computer, which share the saved look: -look 0 to 3.
        private const string LookArgument = "-look";
        private const int LongestCode = 1500;
        private const float BehindEyes = -.24f;      // the body stands a little behind the camera, as in the solo game
        private const float RunFrom = 5.4f;          // m/s, between walkSpeed and sprintSpeed of PlayerSettings
        private const float TopOfJump = .25f;        // seconds, longer than any jump is slow at its top
        private const float CalmArm = .75f;          // how much of the jump the free left arm leaves out
        private const float DeepCrouch = .42f;       // metres the hips go down when the player sneaks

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
        private MinerReflection reflection;
        private StanceFigure stance;     // the small one above the health while the owner crouches
        private Pickaxe pickaxe;
        private FirstPersonRig rig;
        private bool visible = true, headless;
        private MinerSteps steps;
        private MinerTumble tumble;
        private double seen = -1d;       // start of the last fall this machine has dealt with
        private readonly Eyelids lids = new();
        private PlayerLook view;
        private float after = -1f;       // seconds since the owner got up, while the camera glides back
        private Vector3 eyesFrom;
        private Quaternion sightFrom;
        private CaveTest.Player world;   // the world's part of the own player, it leaves the footprints

        private PlayerHealth health;
        private PlayerCarry carry;
        private PlayerMovement movement;
        private PlatformRider rider;

        private Transform floor;
        private Vector3 last, velocity, pace;
        private float airTime, hover, fallSpeed, landedAt = -9f, landing, low;
        private float near = .06f;
        private float rightHold, leftHold, lean, sole;
        private bool airborne;

        // For tests: metres between the right palm and the handle of the pickaxe before the tool is moved into the hand.
        internal float ToolOffset { get; private set; }
        internal string Code => miner ? miner.Code : "";
        internal Miner Body => miner;
        internal bool Shown => miner && visible;
        // The owner holds up its left forearm to look at it. Whoever wants that says so in every frame.
        internal bool HoldForearm { get; set; }
        internal MinerArms Arms => arms;
        internal StanceFigure Stance => stance;
        // Goes up with every change of clothes.
        internal int Outfits { get; private set; }
        // The owner lies, or physics has the body of somebody who is alive.
        internal bool Tumbling => tumble != null && health.IsAlive;
        internal MinerTumble Tumble => tumble;
        // The owner still looks through the eyes of its dying body.
        internal bool Dying => tumble != null ? !dark : health.Thrown.Kind == PlayerHealth.ThrowKind.Death &&
            health.Thrown.Start != seen && health.ThrownAge < 3f;
        private bool dark;

        private void Awake()
        {
            health = GetComponent<PlayerHealth>();
            carry = GetComponent<PlayerCarry>();
            pickaxe = GetComponent<Pickaxe>();
            movement = GetComponent<PlayerMovement>();
            rider = GetComponent<PlatformRider>();
            view = GetComponent<PlayerLook>();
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
            near = view.Eyes.nearClipPlane;
            if (IsOwner)
            {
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
            if (IsOwner) MinerLook.Changed -= Send;
            if (steps) Destroy(steps);
            steps = null;
            if (world) world.Legs = null;
            world = null;
            if (tumble != null) tumble.End();
            tumble = null;
            arms?.Dispose();
            arms = null;
            reflection?.Dispose();
            reflection = null;
            stance?.Dispose();
            stance = null;
            if (miner) Destroy(miner.gameObject);
            miner = null;
            ForgetFace();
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
            Outfits++;
            miner.Apply(code);
            arms?.Wear(code);
            reflection?.Miner.Apply(code);
            stance?.Wear(code);
            face?.Dress();
            mirrored?.Dress();
            TintPieces();
        }

        private void Build()
        {
            if (!model || !shoulder || !rightGlove || !leftGlove || !tool || !headPiece) return;
            // The materials of the cave need the light the world sets. The test scenes without it use the plain ones.
            miner = Miner.Create(IsOwner ? "Body (own)" : "Body", transform, GameServices.World != null);
            if (!miner) return;
            miner.pose.walk = new MinerWalk(miner.pose);
            // The capsule floats above the ground by its skin, the body stands on the ground.
            sole = movement.Controller ? -movement.Controller.skinWidth : 0f;
            miner.transform.localPosition = Vector3.up * sole;
            steps = gameObject.AddComponent<MinerSteps>();
            steps.Owner = this;
            heads = MinerBody.Heads(miner);
            visible = true;
            headless = false;
            foreach (var piece in model.GetComponentsInChildren<MeshRenderer>(true))
                if (!piece.transform.IsChildOf(tool)) piece.forceRenderingOff = true;
            if (IsOwner)
            {
                miner.transform.localPosition = new Vector3(0f, sole, BehindEyes);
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

        // The simple pieces of the figure get the colours of the clothes.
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

        // Before the pose of this frame (Miner, -50) and after the body has been put on its floor (PlatformRider, -60):
        // how it moves and where its feet go.
        internal void Early()
        {
            float dt = Mathf.Min(Time.deltaTime, .06f);
            if (!IsSpawned || !miner || dt <= 0f) return;
            if (IsOwner) lids.Tick(dt);
            if (Fall(dt) || Limp(dt) || Lie()) return;
            if (after >= 0f) Settle(dt);
            if (!(IsOwner ? rig && rig.gameObject.activeInHierarchy : model.gameObject.activeInHierarchy)) return;
            foreach (var arm in miner.pose.ua) arm.localScale = Vector3.one;
            if (!IsOwner && !health.OnBack) miner.transform.SetPositionAndRotation(transform.position + Vector3.up * sole, transform.rotation);
            Measure(dt);
            Jump(dt);
            Walk(dt);
            Climb(dt);
        }

        private void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, .06f);
            if (!IsSpawned || !miner || dt <= 0f) return;
            Face(dt);
            if (tumble != null)
            {
                Show(!tumble.Gone);
                ShowHead(!IsOwner || dark);
                return;
            }
            if (limp != null)
            {
                Show(true);
                ShowHead(!IsOwner);
                limp.Fists();
                GripMiss = limp.Miss;
                if (IsOwner) arms?.Follow(false, transform.rotation, dt);
                return;
            }
            if (bedded)
            {
                Show(true);
                ShowHead(!IsOwner);
                if (IsOwner) Rest();
                return;
            }
            bool on = IsOwner ? rig && rig.gameObject.activeInHierarchy : model.gameObject.activeInHierarchy;
            Show(on);
            if (!on) { Still(); return; }
            if (IsOwner)
            {
                arms?.Follow(HoldForearm && !health.Busy, transform.rotation, dt);
                HoldForearm = false;
                Own(dt);
                if (movement.Sneaking) stance ??= StanceFigure.Create(miner);
                stance?.Tick(movement.Sneaking, dt);
                return;
            }
            ShowHead(headPiece.gameObject.activeSelf);
            Others(dt);
        }

        // A mirror draws the own player. Called after every body of this frame is posed.
        internal void Reflect(Action draw)
        {
            if (!IsSpawned || !IsOwner || !miner || !health.IsAlive) return;
            if (tumble != null || limp != null)
            {
                // Physics has the whole body, arms and all.
                ShowHead(true);
                draw();
                ShowHead(false);
                return;
            }
            if (reflection == null)
            {
                reflection = MinerReflection.Create(miner, transform, GameServices.World != null);
                if (reflection == null) return;
                reflection.Miner.Apply(miner.Code);
                // Before the mirror draws it for the first time: a face given later changes the mesh of eyes already drawn,
                // and Unity leaves them out of that picture with an error.
                mirrored = new MinerFace(reflection.Miner);
            }
            float dt = Mathf.Min(Time.deltaTime, .06f);
            var thing = carry.Occupied && !carry.Heavy ? carry.Right.Visual : null;
            var other = carry.Left?.Visual;
            var before = Taken.Of(thing);
            var otherBefore = Taken.Of(other);
            reflection.Copy();
            reflection.Miner.transform.SetPositionAndRotation(transform.position + Vector3.up * sole, transform.rotation);
            pickaxe.PoseFigure();
            Dress(reflection.Miner, dt);
            if (carry.Pack) carry.Pack.OnBack(reflection.Miner, miner.pose.BackDepth);

            bool shown = visible;
            Show(false);
            reflection.Hide(view.Eyes.transform);
            reflection.Show(true);
            model.gameObject.SetActive(true);
            try { draw(); }
            finally
            {
                model.gameObject.SetActive(false);
                reflection.Show(false);
                reflection.Restore();
                pickaxe.HideGlass();
                Show(shown);
                if (carry.Pack) carry.Pack.OnBack(miner, miner.pose.BackDepth);
                before.Restore();
                otherBefore.Restore();
            }
        }

        // Where a carried thing was in front of the camera, while a mirror shows it in the hands of the reflection.
        private readonly struct Taken
        {
            private readonly Transform thing;
            private readonly Vector3 place, size;
            private readonly Quaternion turn;

            private Taken(Transform thing)
            {
                this.thing = thing;
                thing.GetPositionAndRotation(out place, out turn);
                size = thing.localScale;
                thing.localScale = Vector3.one;
            }

            internal static Taken Of(Transform thing) => thing ? new Taken(thing) : default;

            internal void Restore()
            {
                if (!thing) return;
                thing.SetPositionAndRotation(place, turn);
                thing.localScale = size;
            }
        }

        // ---------- falls ----------

        // Physics has the body: true while it lies. PlayerHealth says when a fall begins and when it is over.
        private bool Fall(float dt)
        {
            var thrown = health.Thrown;
            bool on = thrown.Kind != PlayerHealth.ThrowKind.None;
            if (tumble == null)
            {
                if (!on || thrown.Start == seen) return false;
                // Unity takes the parts of the last ragdoll away at the end of a frame.
                if (limp == null && Time.frameCount <= backAt + 1) return false;
                seen = thrown.Start;
                // Somebody joined later: what is over is over.
                if (health.ThrownAge > 3f && thrown.Kind != PlayerHealth.ThrowKind.Death) return false;
                dark = false;
                after = -1f;
                Show(true);
                limp?.LetGo();
                tumble = new MinerTumble(miner, transform, health, IsOwner, IsOwner ? view.Eyes.transform : null, lids, limp?.Rag);
                limp = null;
                if (IsOwner)
                {
                    movement.Controller.enabled = false;
                    view.Eyes.nearClipPlane = .03f;
                    view.SetTumbling(true);
                }
            }
            else if (!on)
            {
                Drop();
                return false;
            }
            else if (thrown.Start != tumble.Start)
            {
                // It died while it was lying there.
                seen = tumble.Start = thrown.Start;
                tumble.Kind = thrown.Kind;
            }
            if (dark) { tumble.Rest(dt); return true; }
            var state = tumble.Tick(dt);
            if (state == MinerTumble.State.Lying) return true;
            if (state == MinerTumble.State.Standing)
            {
                var spot = tumble.Spot();
                float yaw = tumble.Yaw, pitch = tumble.Pitch;
                eyesFrom = view.Eyes.transform.position - spot;
                sightFrom = view.Eyes.transform.rotation;
                movement.GetUp(spot, yaw, pitch);
                after = 0f;
                return false;
            }
            // The eyes are shut.
            Inp.down = false;
            view.Eyes.nearClipPlane = near;
            if (tumble.Kind == PlayerHealth.ThrowKind.Death) dark = true;
            else if (!movement.StruckOver() || tumble != null) movement.GetUp(tumble.Spot(), tumble.Yaw, 0f);
            lids.Wake();
            return tumble != null;
        }

        // The fall is over on this machine: the player stands again, was put somewhere else, or came back to life.
        internal void Drop()
        {
            EndLimp();
            if (tumble == null) return;
            bool alive = health.IsAlive;
            tumble.End();
            tumble = null;
            dark = false;
            Back();
            if (!IsOwner) return;
            view.Eyes.nearClipPlane = near;
            view.SetTumbling(false);
            movement.Controller.enabled = alive && !health.Grabbed;
            health.ShowRising(false);
            if (alive) health.StandUpRpc();
        }

        // The body is its player's again.
        private void Back()
        {
            backAt = Time.frameCount;
            miner.transform.SetParent(transform, false);
            miner.transform.localPosition = new Vector3(0f, sole, IsOwner ? BehindEyes : 0f);
            miner.transform.localRotation = Quaternion.identity;
            miner.transform.localScale = Vector3.one;
            Still();
        }

        private void FixedUpdate()
        {
            if (tumble != null && !tumble.Gone) tumble.Step();
            else limp?.Step();
        }

        // The camera glides from the head of the lying body to the eyes of the standing player.
        private void Settle(float dt)
        {
            const float blend = .35f;
            after += dt;
            var eyes = view.Eyes.transform;
            if (after >= blend || !health.IsAlive || health.Grabbed) { after = -1f; return; }
            float k = Mathf.SmoothStep(0f, 1f, after / blend);
            eyes.SetPositionAndRotation(Vector3.Lerp(transform.position + eyesFrom, eyes.position, k),
                Quaternion.Slerp(sightFrom, eyes.rotation, k));
        }

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner || Event.current.type != EventType.Repaint) return;
            GUI.depth = -10;
            lids.Draw(Screen.width, Screen.height);
        }

        private void Still()
        {
            floor = null;
            last = transform.position;
            velocity = pace = Vector3.zero;
            airTime = hover = fallSpeed = landing = rightHold = leftHold = 0f;
            airborne = false;
            miner.pose.walk.Stop();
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
            pace = step / dt;
            velocity = Vector3.Lerp(velocity, pace, 1f - Mathf.Exp(-14f * dt));
        }

        // MinerWalk puts the feet on the ground, so they fit every speed and direction. The arms swing in its rhythm.
        // What the player did not walk itself was done by the floor (train, lift), and the feet ride along with it.
        private void Walk(float dt)
        {
            bool lying = health.OnBack || health.Grabbed;
            var walk = miner.pose.walk;
            walk.Tick(lying || Carried ? Vector3.zero : pace, !lying && !airborne && !Carried, dt);
            float speed = lying || Carried ? 0f : walk.On > .5f ? walk.Speed : new Vector2(velocity.x, velocity.z).magnitude;
            if (speed <= .35f) miner.Play("Idle");
            else if (walk.On > .5f) miner.Stride(speed > RunFrom ? "Run" : "Walk");
            else miner.Play(speed > RunFrom ? "Run" : "Walk");
            if (!IsOwner || !world && !TryGetComponent(out world)) return;
            world.Legs = walk;
        }

        // The same poses as MinerBody.Jump in the solo game.
        private void Jump(float dt)
        {
            var pose = miner.pose;
            float vertical = velocity.y;
            // At the top of a jump the body stands still for a moment. It is in the air there too, or the arms drop to
            // the sides and fly up a second time. Whoever stands still for longer stands on the edge of something.
            hover = Mathf.Abs(vertical) > 1.2f ? 0f : hover + dt;
            bool up = !Carried && !health.OnBack && (hover <= 0f || airborne && hover < TopOfJump) &&
                !Physics.Raycast(transform.position + Vector3.up * .2f, Vector3.down, .55f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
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
            Hang(pose, k);
            // With something in the right hand only the left arm is free, and alone it must not fly about in every jump.
            bool alone = carry.Left == null && Holds == HoldKind.None && !kicking && (carry.ToolShown || carry.Occupied || health.Drinking);
            pose.calm = Mathf.MoveTowards(pose.calm, alone ? CalmArm : 0f, dt * 6f);
            pose.phase += dt * (Holds == HoldKind.Swim ? 5f : kicking ? 8f : Mathf.Lerp(7f, 15f, Mathf.Clamp01(-vertical / 16f)));

            bool moving = new Vector2(velocity.x, velocity.z).sqrMagnitude > .2f;
            low = Mathf.MoveTowards(low, movement.Crouching && !kicking ? .95f : 0f, dt * 5f);
            pose.sink = Mathf.Lerp(.24f, Holds == HoldKind.CartRide ? .5f : DeepCrouch, low);
            float since = Time.time - landedAt;
            float squash = air || kicking ? 0f : since < .07f ? landing * since / .07f :
                landing * Mathf.Pow(Mathf.Clamp01(1f - (since - .07f) / Mathf.Lerp(.28f, .6f, landing)), 2f);
            if (moving) squash *= .55f;
            pose.crouch = Mathf.Max(low, Mathf.Clamp01(squash * 1.7f - .7f));
            pose.land = Mathf.Clamp01(squash * 1.8f) * (1f - pose.crouch);
        }

        // The own body: seen from the eyes when looking down. A raised arm is one of MinerArms,
        // so the one of the body is folded away. An empty arm hangs at the side.
        // The spiders have the player: the body falls on its back and is dragged along the ground, by the host's clock.
        private bool Swarmed(Miner target, Vector3 offset)
        {
            if (!health.Grabbed || health.Ending != PlayerHealth.Finish.Pit) return false;
            var motion = health.SwarmMotion;
            motion.Pose(target.transform, transform.rotation, offset);
            motion.Brace(target.pose);
            rightHold = leftHold = lean = 0f;
            return true;
        }

        private void Own(float dt)
        {
            lean = Mathf.MoveTowards(lean, health.OnBack ? 1f : 0f, dt * 3.5f);
            float amount = Mathf.SmoothStep(0f, 1f, lean);
            var stand = Quaternion.Euler(-87f * amount, 0f, 0f);
            // Flat on the back the head lies under the camera and the feet point ahead.
            miner.transform.localPosition = Vector3.Lerp(new Vector3(0f, sole + ClimbLift * climb.Weight, BehindEyes - .2f * miner.pose.crouch + ClimbShift * climb.Weight),
                Vector3.up * .14f - stand * Vector3.up * 1.52f, amount);
            miner.transform.localRotation = stand;
            for (int i = 0; i < 2; i++)
                miner.pose.ua[i].localScale = rig && (i == 0 ? rig.RightDown : rig.LeftDown && !(arms != null && arms.Raising)) ? Vector3.one : Vector3.zero;
            // The arms in front of the camera do the fighting, the body shows the rest.
            if (Swarmed(miner, new Vector3(0f, sole, BehindEyes))) return;
            HoldOn(miner, dt, true);
        }

        // A miner somebody else plays. Pickaxe has just posed the block figure.
        private void Others(float dt) => Dress(miner, dt);

        private void Dress(Miner target, float dt)
        {
            if (Swarmed(target, Vector3.up * sole)) return;
            var body = target.transform;
            // On the back the block figure shows how the miner lies.
            if (health.OnBack) body.SetPositionAndRotation(model.position, model.rotation);
            var pose = target.pose;
            bool digging = tool.gameObject.activeSelf, drink = health.Drinking || carry.HasDrink;
            bool thing = !digging && (drink || carry.Occupied);

            // How far the arm is thrown back or down, read from the block arm: 1.31 m is its shoulder.
            var hang = shoulder.localRotation * Vector3.down;
            float raised = digging ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.62f, .8f, hang.y)) : 0f;
            float struck = digging ? Mathf.InverseLerp(-.66f, -.86f, hang.y) : 0f;
            // The mouth of the miner is lower and further back than the one of the block figure, so the glass comes to it with the figure.
            float sip = drink ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.2f, 1.5f, GloveHeight)) : 0f;
            if (sip > 0f && !health.OnBack) model.localPosition += new Vector3(0f, -.24f, -.13f) * sip;

            var across = body.rotation;
            // Whoever pushes a cart leans into it. The arms would be too short otherwise.
            var swing = Quaternion.Euler(5f * struck - 4f * raised + (carry.Cart ? 12f * leftHold : 0f), 6f * raised - 6f * struck, 0f);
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
                // Between two blows it leans out a little, so the head of the pickaxe is beside the face.
                var palm = handle + (right * .24f - up * .03f + ahead * .05f) * past + right * (.10f * (1f - past) * (1f - struck));
                var got = MinerReach.Reach(pose, 0, palm, -tool.up, true, pole, rightHold);
                ToolOffset = Vector3.Distance(got, handle);
                tool.position = Vector3.Lerp(handle, got, rightHold);
            }
            else if (rightHold > 0f)
            {
                var palm = rightGlove.position;
                // The block arm points at the middle of a dragged crystal. The hand goes to its right side.
                if (carry.Cart) MinerReach.Reach(pose, 0, carry.Cart.Grip(1f), right, true, pole, rightHold);
                else if (carry.Heavy) MinerReach.Reach(pose, 0, palm + right * .2f, right, false, pole, rightHold);
                else if (carry.BothHands) MinerReach.Reach(pose, 0, pickaxe.RightPalm, right, false, pole, rightHold);
                else if (carry.Occupied && !carry.HasDrink && !health.Drinking) Carry(pose, 0, carry.Right, pickaxe.RightPalm, pole, rightHold);
                else
                {
                    // A glass stands in the fist and tips with the sip.
                    var stem = Quaternion.AngleAxis(-58f * sip, right) * up;
                    MinerReach.Reach(pose, 0, palm, -stem, true, pole, rightHold);
                }
            }

            // ---------- left hand ----------
            // It is needed for the big crystal, for a cart, for what F has put there and for the gestures with a glass.
            // Otherwise it swings with the walk.
            var second = carry.Left;
            float wanted = carry.Heavy || carry.BothHands || carry.Cart || second != null ? 1f : thing ? Mathf.InverseLerp(.82f, 1.05f, leftGlove.localPosition.y) : 0f;
            leftHold = Mathf.MoveTowards(leftHold, wanted, dt * 7f);
            if (leftHold > 0f)
            {
                var palm = leftGlove.position;
                pole = -right * .6f - up * .8f - ahead * .5f;
                if (carry.Cart) MinerReach.Reach(pose, 1, carry.Cart.Grip(-1f), right, true, pole, leftHold);
                else if (second is NoiseLure { IsDrink: true }) MinerReach.Reach(pose, 1, palm, -up, true, pole, leftHold);
                else if (second != null) Carry(pose, 1, second, palm, pole, leftHold);
                else MinerReach.Reach(pose, 1, palm, -right, false, pole, leftHold);
            }
            HoldOn(target, dt, false);
        }

        // One hand under and behind a thing, or a fist around the handle of a pickaxe. The arms are short, so the thing
        // then comes to where the palm really got to.
        private void Carry(MinerPose pose, int side, IHandItem item, Vector3 palm, Vector3 pole, float weight)
        {
            bool fist = item is LooseItem { IsPickaxe: true } || HandItems.InFist(item);
            var visual = item.Visual;
            var axis = fist ? -visual.up : model.TransformDirection(HandItems.PalmSide(side));
            var got = MinerReach.Reach(pose, side, palm, axis, fist, pole, weight);
            visual.position += (got - palm) * weight;
        }

        private float GloveHeight => model.InverseTransformPoint(rightGlove.position).y;
    }

    // The first half of PlayerMiner's frame. It has to run before Miner poses the body, PlayerMiner itself after the
    // block figure. PlayerMiner adds it, it is not on the prefab.
    [DefaultExecutionOrder(-55)]
    internal sealed class MinerSteps : MonoBehaviour
    {
        internal PlayerMiner Owner;

        private void LateUpdate()
        {
            if (Owner) Owner.Early();
        }
    }
}
