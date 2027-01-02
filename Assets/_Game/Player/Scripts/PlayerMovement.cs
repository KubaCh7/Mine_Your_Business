using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using MineYourBusiness.Core;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Player
{
    [RequireComponent(typeof(CharacterController), typeof(PlayerLook))]
    public sealed partial class PlayerMovement : NetworkBehaviour, ILocalBody, ILamp
    {
        [SerializeField] private PlayerSettings settings;
        [SerializeField] private InputActionAsset controls;
        private CharacterController body;
        private PlayerLook view;
        private InputActionMap actions;
        private InputAction move, sprint, crouch, jump, mine, interact, grab, toss, swap;
        private readonly InputAction[] slots = new InputAction[PlayerCarry.SlotCount];
        private readonly NetworkVariable<bool> low = new(false, NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);
        // The helmet lamp. The world of the owner switches it, everybody else sees it.
        private readonly NetworkVariable<bool> lamp = new(true, NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);
        // How far down the owner looks, in degrees. Sent only while an admin watches somebody.
        private readonly NetworkVariable<sbyte> gaze = new(0, NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);
        private float gazeAt;
        internal float Gaze => gaze.Value;
        private void SendGaze()
        {
            var down = (sbyte)Mathf.RoundToInt(Mathf.Clamp(view.Pitch, -89f, 89f));
            if (!TeamPerks.AnyoneWatches || down == gaze.Value || Time.time < gazeAt) return;
            gazeAt = Time.time + .05f;
            gaze.Value = down;
        }
        public bool LampOn
        {
            get => lamp.Value;
            set { if (IsSpawned && IsOwner) lamp.Value = value; }
        }
        private readonly Collider[] overhead = new Collider[12];
        private float height, drop, recoverAt, peak, ungrounded;
        private float carried;   // host: how far the moving floor lifts the height that falls are measured in
        private bool exhausted, onFloor;
        public float Stamina { get; private set; } = 1;
        private float MaxStamina => health.LegWound ? .5f : 1f;
        internal void Scuff() => StepRpc(transform.position, Footing.MaterialKind.Stone, .16f, .72f, Gait.Walk);
        private enum Gait : byte { Walk, Run, Land }
        // For the sounds of the own body: out of breath, and how many times it jumped.
        internal bool Winded => exhausted;
        internal int Jumps { get; private set; }
        public bool Crouching => low.Value;
        internal Vector3 ServerVelocity { get; private set; }
        private PlayerHealth health;
        private readonly AudioSource[] steps = new AudioSource[5];
        private readonly SoundVariation[] sounds = new SoundVariation[4];
        private StatPage staminaPage;
        private TermScreen staminaBox;
        private PlayerInteractor interactor;
        private PlayerCarry carry;
        private PlatformRider rider;
        private bool rode;
        private Pickaxe pickaxe;
        private Vector3 planarVelocity;
        private float verticalSpeed, grace, pendingJump;
        private float legs = 1f;   // weak after getting up, back to 1 in a moment
        private PlayerMiner figure;
        private System.Action afterStruck;

        // ILocalBody: the world (lobby, its screens) reads and drives the local player through these.
        public Transform Root => transform;
        public Camera Eyes => view.Eyes;
        public CharacterController Controller => body;
        public Vector3 Velocity { get; private set; }
        public bool InputLocked { get; set; }
        public bool UseTaken { get; set; }
        public bool ClickTaken { get; set; }
        public bool ThrowTaken { get; set; }
        public bool HandsFull => carry && carry.Occupied;

        // Owner side. Same steps as PlayerHealth.PlaceRpc, plus the view direction.
        public void Teleport(Vector3 position, float yaw)
        {
            LetGo();
            if (figure) figure.Drop();
            var rotation = Quaternion.Euler(0, yaw, 0);
            body.enabled = false;
            ResetMotion(position);
            var net = GetComponent<NetworkTransform>();
            if (IsSpawned && net.CanCommitToTransform) net.Teleport(position, rotation, transform.localScale);
            else transform.SetPositionAndRotation(position, rotation);
            view.SetLook(yaw, 0f);
            Velocity = Vector3.zero;
            body.enabled = health.IsAlive && !health.Grabbed;
        }

        public void LookAt(float yaw, float pitch) => view.SetLook(yaw, pitch);

        public bool EscTaken => health && (health.Examining || health.Wrapping);
        public bool Down => health && (health.Tumbling || health.Down || health.Grabbed);

        public void Reflect(System.Action draw)
        {
            if (figure) figure.Reflect(draw);
        }

        public void Struck(Vector3 velocity, System.Action after)
        {
            if (!IsSpawned || !IsOwner || !health.IsAlive || Down) return;
            afterStruck = after;
            health.KnockoutRpc(velocity);
        }

        public bool Hit(Vector3 velocity, int damage, bool canKill)
        {
            if (!IsSpawned || !IsOwner || !health.IsAlive) return false;
            // Whoever lies already is only hit again by something deadly.
            if (Down && (!canKill || damage < health.Health)) return false;
            LetGo();
            health.HitRpc(velocity, damage, canKill);
            return true;
        }

        // The eyes have closed after a hit: the world takes over. False when nobody waits for that.
        internal bool StruckOver()
        {
            var after = afterStruck;
            afterStruck = null;
            after?.Invoke();
            return after != null;
        }

        // Up again after a fall, slowly at first.
        internal void GetUp(Vector3 position, float yaw, float pitch)
        {
            Teleport(position, yaw);
            view.SetLook(yaw, pitch);
            legs = .3f;
        }

        // Health that a hit from the world leaves when it is not allowed to kill.
        internal const int SpareHealth = 10;

        public void Hurt(int amount, bool canKill)
        {
            if (IsSpawned && IsOwner && amount > 0) HurtRpc(amount, canKill);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void HurtRpc(int amount, bool canKill)
        {
            if (!health.IsAlive) return;
            if (!canKill) amount = Mathf.Min(amount, health.Health - SpareHealth);
            health.ServerTakeDamage(amount, DeathCause.Other);
        }

        private void Awake()
        {
            body = GetComponent<CharacterController>();
            health = GetComponent<PlayerHealth>();
            height = body.height;
            view = GetComponent<PlayerLook>();
            pickaxe = GetComponent<Pickaxe>();
            interactor = GetComponent<PlayerInteractor>();
            carry = GetComponent<PlayerCarry>();
            rider = GetComponent<PlatformRider>();
            figure = GetComponent<PlayerMiner>();
            body.enabled = false;
        }

        private Vector3 lastStepPosition;
        private float walked, stepSpeed;

        public override void OnNetworkSpawn()
        {
            lastStepPosition = transform.position;
            walked = stepSpeed = ungrounded = 0;
            peak = transform.position.y;
            carried = 0;
            rode = false;
            onFloor = false;
            Stamina = 1;
            exhausted = false;
            pressed = 0;
            if (!Everybody.Contains(this)) Everybody.Add(this);
            SetLocal(IsOwner);
        }

        // Measure the replicated displacement on the host. Clients never supply a noise radius.
        private void LateUpdate()
        {
            ShowStamina();
            if (!IsSpawned || Time.deltaTime <= 0) return;
            SeeSpeed();
            if (!IsOwner)
            {
                drop = Mathf.MoveTowards(drop, low.Value ? settings.crouchDepth : 0, Time.deltaTime * 4f);
                view.SetRemoteCrouch(drop);
            }
            if (!IsServer || (health && (!health.IsAlive || health.Grabbed))) return;
            var point = transform.position;
            // On a moving floor (the train, the lift) only the steps taken on that floor count, not its own travel.
            bool riding = rider && rider.Platform != Platforms.None;
            var measured = riding ? rider.Place : point;
            if (riding != rode)
            {
                rode = riding;
                // From one way of measuring to the other, so a fall onto the platform still counts in full.
                peak += carried - (point.y - measured.y);
                lastStepPosition = measured;
            }
            var delta = measured - lastStepPosition;
            lastStepPosition = measured;
            // Falls are measured against the floor too. Who stands on a heap of ore counts as being in the air, and the
            // 52 m of the lift's ride down were then a deadly fall at the first step off the heap.
            float level = measured.y;
            carried = point.y - level;
            // A teleport. A long fall covers more than that in one slow frame.
            float drops = Mathf.Max(1.5f, 2f * settings.terminalSpeed * Time.deltaTime);
            if (new Vector2(delta.x, delta.z).sqrMagnitude > 1.5f * 1.5f || delta.y > 1.5f || delta.y < -drops)
            {
                walked = stepSpeed = ungrounded = 0;
                ServerVelocity = Vector3.zero;
                peak = level;
                onFloor = false;
                return;
            }
            delta.y = 0;
            ServerVelocity = Vector3.Lerp(ServerVelocity, delta / Time.deltaTime, 1 - Mathf.Exp(-11 * Time.deltaTime));
            if (health && (health.Down || health.Tumbling))
            {
                walked = stepSpeed = ungrounded = 0;
                // Thrown on its feet it only lies there. Limp in the air, or thrown over an edge, it still has to come down.
                if (onFloor && !health.Down && !Physics.Raycast(point + Vector3.up * .15f, Vector3.down, 1.2f,
                    CaveTest.MinerBody.Solid, QueryTriggerInteraction.Ignore)) onFloor = false;
                if (onFloor || health.Down) { peak = level; onFloor = true; return; }
                if (InWater(point)) peak = level;
                peak = Mathf.Max(peak, level);
                if (!Physics.Raycast(point + Vector3.up * .15f, Vector3.down, out var bottom, .29f, CaveTest.MinerBody.Solid,
                    QueryTriggerInteraction.Ignore) || bottom.normal.y < .5f) return;
                float fell = peak - level;
                peak = level;
                onFloor = true;
                health.ServerImpact(fell);
                return;
            }
            if (Holding.Kind == HoldKind.Fly) leaned = Time.time;
            if (InWater(point)) peak = level;
            if (OffFeet)
            {
                walked = stepSpeed = ungrounded = 0;
                peak = level;
                onFloor = false;
                return;
            }
            float distance = delta.magnitude;
            stepSpeed = Mathf.Lerp(stepSpeed, distance / Time.deltaTime, 1 - Mathf.Exp(-10 * Time.deltaTime));
            if (!Physics.Raycast(point + Vector3.up * .15f, Vector3.down,
                out var hit, .29f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                hit.normal.y < .5f)
            {
                peak = Mathf.Max(peak, level);
                ungrounded += Time.deltaTime;
                onFloor = false;
                return;
            }
            bool landed = !onFloor && ungrounded > .12f && peak - level > .31f;
            float fall = peak - level;
            peak = level;
            onFloor = true;
            ungrounded = 0;
            var surface = hit.collider.TryGetComponent<Footing>(out var ground)
                ? ground.surface : Footing.MaterialKind.Stone;
            if (landed)
            {
                walked = 0;
                EmitStep(hit.point, surface, settings.landingNoiseRadius * Mathf.Clamp(Mathf.Sqrt(fall), .75f, 1.5f),
                    1f, .77f, Gait.Land);
                // Whoever balanced on the way down stands. If the body was askew, the owner has let it tumble by now.
                if (Time.time - leaned < .8f) health.ServerImpact(fall);
                else health.ServerFall(fall, ServerVelocity);
                return;
            }
            if (distance < .0001f) return;
            walked += distance;
            bool quiet = low.Value && stepSpeed <= settings.crouchSpeed * 1.28f;
            float stride = settings.stepDistance * (quiet ? .68f : .89f);
            if (walked < stride) return;
            walked %= stride;
            float run = Mathf.InverseLerp(settings.walkSpeed * Boots, settings.sprintSpeed * Boots, stepSpeed);
            float radius = quiet ? settings.crouchNoiseRadius :
                Mathf.Lerp(settings.walkNoiseRadius, settings.sprintNoiseRadius, run);
            EmitStep(hit.point, surface, radius, quiet ? .14f : Mathf.Lerp(.55f, .83f, run),
                quiet ? .91f : 1 + .06f * run, !quiet && run > .45f ? Gait.Run : Gait.Walk);
        }

        private void EmitStep(Vector3 point, Footing.MaterialKind surface, float radius, float gain, float pitch, Gait gait)
        {
            float loudness = health.NoiseMultiplier * (1f - CrewUpgrades.Of(Upgrade.Quiet));
            GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.Footstep, Position = point,
                Radius = radius * Footing.Loudness(surface) * loudness,
                SourceClientId = OwnerClientId });
            StepRpc(point, surface, Mathf.Min(1, gain * loudness), pitch, gait);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void StepRpc(Vector3 point, Footing.MaterialKind surface, float gain, float pitch, Gait gait)
        {
            LocalSounds.Play(SoundId.Footstep, point);
            var clip = surface switch
            {
                Footing.MaterialKind.Metal => settings.metal,
                Footing.MaterialKind.Wood => settings.wood,
                Footing.MaterialKind.Dust => settings.dust,
                _ => settings.stone
            };
            // Every machine looks at the floor itself. What the monster hears stays with Footing.
            string name = (gait == Gait.Land ? "land_" : gait == Gait.Run ? "run_" : "step_") +
                Audio.Ground.Name(Audio.Ground.Under(transform.position, transform));
            var recorded = Audio.SoundBank.Get(name);
            if (recorded)
            {
                clip = recorded;
                if (gait == Gait.Land) pitch = 1;
            }
            if (!clip) return;
            Audio.SoundCheck.Write(name, point, gain, IsOwner);
            gain *= CaveTest.Options.Effects;
            for (int i = 0; i < steps.Length; i++)
            {
                if (!steps[i])
                {
                    var source = steps[i] = new GameObject("Boot").AddComponent<AudioSource>();
                    source.transform.SetParent(transform, false);
                    source.dopplerLevel = 0;
                    source.spatialBlend = IsOwner ? .42f : 1;
                    source.rolloffMode = AudioRolloffMode.Linear;
                    source.minDistance = 2;
                    source.maxDistance = 16;
                }
                if (steps[i].isPlaying) continue;
                steps[i].transform.position = point;
                sounds[(int)surface].Play(steps[i], clip, pitch, gain, recorded ? .04f : .082f);
                break;
            }
        }
        public override void OnGainedOwnership() => SetLocal(true);
        public override void OnLostOwnership() => SetLocal(false);
        public override void OnNetworkDespawn()
        {
            Everybody.Remove(this);
            SetLocal(false);
        }

        internal void ResetMotion(Vector3 position)
        {
            vaultImpact = default;
            planarVelocity = ServerVelocity = Vector3.zero;
            walked = stepSpeed = ungrounded = verticalSpeed = pendingJump = grace = 0;
            lastStepPosition = position;
            rode = false;
            peak = top = position.y;
            carried = 0;
            if (!IsOwner) return;
            standBlend = 0;
            low.Value = false;
            drop = 0;
            body.height = height;
            body.center = Vector3.up * (height * .5f);
            Stamina = 1;
            exhausted = false;
            pickaxe.Stow();
        }

        private void SetLocal(bool active)
        {
            if (active == (actions != null)) return;
            // The world lets go of this body before its camera and controls are switched off.
            if (!active && ReferenceEquals(GameServices.LocalBody, this)) GameServices.LocalBody = null;
            InputLocked = UseTaken = ClickTaken = ThrowTaken = false;
            LetGo();
            vaultImpact = default;
            body.enabled = active;
            planarVelocity = Vector3.zero;
            verticalSpeed = grace = pendingJump = 0;
            if (active)
            {
                actions = controls.FindActionMap("Gameplay", true).Clone();
                move = actions.FindAction("Move", true);
                sprint = actions.FindAction("Sprint", true);
                crouch = actions.FindAction("Crouch", true);
                jump = actions.FindAction("Jump", true);
                mine = actions.FindAction("Mine", true);
                interact = actions.FindAction("Interact", true);
                grab = actions.FindAction("Grab", true);
                toss = actions.FindAction("Throw", true);
                swap = actions.FindAction("Swap", true);
                for (int i = 0; i < slots.Length; i++) slots[i] = actions.FindAction("Slot" + (i + 1), true);
                bindsSeen = -1;
                Rebind();
                actions.Enable();
            }
            else
            {
                actions.Disable();
                actions.Dispose();
                actions = null;
                staminaBox?.Free();
                staminaBox = null;
            }
            view.SetControls(actions);
            // Registered last: the world builds itself around a body that is already complete.
            if (active) GameServices.LocalBody = this;
        }

        private VaultImpact vaultImpact;

        internal void ApplyVaultPush(Vector3 push, float seconds, float pitch) =>
            vaultImpact = new VaultImpact(push, seconds, pitch);

        private float standBlend, sweptDistance;
        private void CrawlBack()
        {
            float dt = Mathf.Min(.08f, Time.deltaTime);
            grace = pendingJump = 0;
            planarVelocity = Vector3.zero;
            SetStance(true, dt);
            var dir = health.FallFacing;
            if (standBlend == 0) sweptDistance = 0;
            float age = health.DownAge;
            float impulse = 1 - Mathf.Pow(1 - Mathf.Clamp01(age / .46f), 3);
            // Integrate the knockback curve, so a dropped frame cannot add distance.
            float step = Mathf.Max(0, impulse - sweptDistance);
            sweptDistance = impulse;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir),
                1 - Mathf.Exp(-15 * dt));
            var input = move.ReadValue<Vector2>();
            float pulse = Mathf.Sin(health.DownAge * 7f);
            var motion = -dir * (.43f + .43f * Mathf.Max(0, -input.y)) + transform.right * (.6f * input.x);
            if (body.isGrounded) verticalSpeed = -1;
            verticalSpeed = Mathf.Max(-settings.terminalSpeed, verticalSpeed - settings.gravity * dt);
            var knock = (-dir * .79f + transform.right * .13f) * step;
            body.Move(knock + (motion * health.Mobility * (PlayerHealth.Ease(.48f, .84f, age) * (.88f + .32f * pulse)) + Vector3.up * verticalSpeed) * dt);
            view.Fallen(health.FloorPose, health.DownAge);
            standBlend = health.FloorPose;
            pickaxe.Stow();
            interactor.TickOwner(false, default);
            if (Keyboard.current != null && Keyboard.current[CaveTest.Binds.Of(Key.Space)].wasPressedThisFrame && !InputLocked) health.StruggleRpc();
        }

        // The keys chosen in the settings of the menu. The asset keeps the default ones.
        private int bindsSeen;
        private void Rebind()
        {
            var keys = Keyboard.current;
            if (bindsSeen == CaveTest.Binds.Stamp || keys == null) return;
            bindsSeen = CaveTest.Binds.Stamp;
            const string device = "<Keyboard>/";
            foreach (var action in actions.actions)
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    string path = action.bindings[i].path;
                    if (path == null || !path.StartsWith(device) ||
                        !(keys.TryGetChildControl(path.Substring(device.Length)) is UnityEngine.InputSystem.Controls.KeyControl key)) continue;
                    var chosen = CaveTest.Binds.Of(key.keyCode);
                    if (chosen != key.keyCode) action.ApplyBindingOverride(i, device + keys[chosen].name);
                    else if (action.bindings[i].overridePath != null) action.RemoveBindingOverride(i);
                }
        }

        private void Update()
        {
            if (actions != null) Rebind();
            if (!IsSpawned || !IsOwner || actions == null || !health.IsAlive) return;
            if (health.Down || health.Grabbed)
            {
                LetGo();
                vaultImpact = default;
                health.CloseChart();
            }
            if (health.Grabbed)
            {
                planarVelocity = Vector3.zero;
                grace = pendingJump = verticalSpeed = 0;
                health.MoveInGrip(view);
                return;
            }
            if (figure ? figure.Tumbling : health.Tumbling)
            {
                LetGo();
                vaultImpact = default;
                planarVelocity = Velocity = Vector3.zero;
                grace = pendingJump = verticalSpeed = standBlend = 0;
                if (low.Value) low.Value = false;
                drop = 0;
                body.height = height;
                body.center = Vector3.up * (height * .5f);
                health.CloseChart();
                pickaxe.Stow();
                interactor.TickOwner(false, default);
                return;
            }
            if (Sleeping()) return;
            if (!body.enabled) return;
            SendGaze();
            legs = Mathf.MoveTowards(legs, 1f, Time.deltaTime * .55f);
            Stamina = Mathf.Min(Stamina, MaxStamina);
            if (TeamPerks.Has(OwnerClientId, TeamPerk.Stamina))
            {
                Stamina = MaxStamina;
                exhausted = false;
            }
            if (health.Down) { CrawlBack(); return; }
            float beer = health.BeerStrength;
            float shot = health.ShotStrength;
            float mystery = health.MysteryStrength;
            float pulse = health.WhiskyPulse;
            float speedBonus = .25f * beer + .1f * shot + mystery + settings.whiskySpeedBonus * pulse;
            bool treating = !InputLocked && health.WrapInput(view);
            bool accept = !treating && (InputLocked ? view.Hold() : view.ReadLook(settings, beer));
            Vector2 input = accept ? move.ReadValue<Vector2>() : Vector2.zero;
            if (accept && standBlend <= 0 && jump.WasPressedThisFrame()) pendingJump = settings.jumpBuffer + Time.deltaTime;
            float dt = Mathf.Min(Time.deltaTime, .1f);
            SetStance(Driver != null ? Driver.Crouched : treating ? low.Value : accept && crouch.IsPressed(), dt);
            if (!accept || carry.Dragging || carry.Cart || low.Value) pendingJump = 0;
            Vector3 start = transform.position;
            bool driven = Fly(input, accept, dt) || Drive(input, accept, dt);
            bool running = !driven && accept && sprint.IsPressed() && !low.Value && !exhausted && (!carry.Cart || carry.Cart.Old && !carry.Cart.Tipping) && input.sqrMagnitude > .01f;
            // Bound displacement on slow frames, especially on stairs.
            int steps = Mathf.CeilToInt(dt * 90f);
            for (int i = 0; i < steps && !driven; i++)
                Simulate(input, running, dt / steps, beer, speedBonus, mystery);
            Vector3 moved = transform.position - start;
            Velocity = dt > 0f ? moved / dt : Vector3.zero;
            GoLimp(driven);
            if (running && body.isGrounded && new Vector2(moved.x, moved.z).magnitude > dt * .35f)
            {
                Stamina = Mathf.Max(0, Stamina - dt * (1f + .6f * beer) / (settings.sprintSeconds * (1f + CrewUpgrades.Of(Upgrade.Stamina))));
                recoverAt = Time.time + settings.recoveryDelay;
                if (Stamina <= 0) exhausted = true;
            }
            else if (Time.time >= recoverAt)
            {
                Stamina = Mathf.Min(MaxStamina, Stamina + dt * health.Recovery * (1f + CrewUpgrades.Of(Upgrade.Recovery)) / settings.recoverySeconds);
                if (Stamina >= .25f) exhausted = false;
            }
            // Controller.velocity describes only the last substep.
            // Who watches somebody (SpectatorCamera) keeps the camera there all the time: the world picks its lamps and its water
            // by where the camera is, also before LateUpdate.
            if (dt > 0f && !health.Watching) view.UpdateCamera(settings, OffFeet ? Vector3.zero : moved / dt, body.isGrounded, drop, shot, health.ShotRoll,
                health.WhiskyActive, pulse, vaultImpact.Pitch);
            if (standBlend > 0)
            {
                standBlend = Mathf.MoveTowards(standBlend, 0, dt * 2.6f);
                view.Rising(standBlend);
            }
            if (health.Drinking || treating || Driver is { HandsBusy: true })
            {
                pickaxe.Stow();
                interactor.TickOwner(false, default);
                return;
            }
            bool use = interact.WasPressedThisFrame() && !UseTaken;
            bool usingItem = carry.Occupied;
            bool click = mine.WasPressedThisFrame() && !ClickTaken;
            int slot = 0;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].WasPressedThisFrame() && !ClickTaken) slot = i + 1;
            interactor.TickOwner(accept, new HandInput
            {
                Pack = !ClickTaken && Keyboard.current is { } board && board[CaveTest.Binds.Of(Key.G)].wasPressedThisFrame,
                Pour = mine.IsPressed() && !ClickTaken,
                Use = use, UseTaken = UseTaken, Click = click, Slot = slot,
                // The world's own things (lobby toys) use the mouse while they are in the hand.
                Grab = grab.WasPressedThisFrame() && !ClickTaken, Grip = grab.IsPressed(), Wind = toss.IsPressed(), WindTaken = ClickTaken || ThrowTaken,
                Other = swap.WasPressedThisFrame() && !ClickTaken, OtherHeld = swap.IsPressed() && !ClickTaken
            });
            if (usingItem) return;
            if (pickaxe) pickaxe.TickOwner(accept, !use && click, mine.IsPressed() && !ClickTaken);
        }

        private void SetStance(bool request, float dt)
        {
            if (!request && drop > 0)
            {
                var top = transform.position + Vector3.up * (height - body.radius);
                int count = Physics.OverlapCapsuleNonAlloc(top - Vector3.up * drop, top, body.radius - .01f,
                    overhead, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                    if (!overhead[i].transform.IsChildOf(transform)) { request = true; break; }
            }
            if (low.Value != request) low.Value = request;
            float next = Mathf.MoveTowards(drop, request ? settings.crouchDepth : 0f, dt * 4f);
            if (next == drop) return;
            drop = next;
            body.height = height - drop;
            body.center = Vector3.up * (body.height * .5f);
        }

        // The stamina box: below the health in stone, a long stroke above the tool slots in the thin look
        // (there with a word only when something is the matter). Only the owner has one.
        // It is away while the world has locked the input, so it does not hang over a screen of the world.
        private void ShowStamina()
        {
            bool show = IsSpawned && IsOwner && !InputLocked &&
                !(health && (!health.IsAlive || health.Down || health.Grabbed || health.Tumbling || health.Examining));
            if (staminaBox == null)
            {
                if (!show) return;
                staminaPage = new StatPage("Stamina box", false);
                staminaBox = new TermScreen(staminaPage, TextAnchor.LowerLeft);
            }
            staminaPage.Settle(staminaBox);
            bool gasping = Air < .995f;
            staminaPage.Text = gasping ? "AIR " + Mathf.CeilToInt(Air * 100) + "%" :
                Core.Hud.Thin ? low.Value ? "SNEAKING" : exhausted ? "RESTING" : "" :
                (low.Value ? "SNEAKING" : exhausted ? "RESTING" : "STAMINA") + " " + Mathf.RoundToInt(Stamina * 100) + "%";
            staminaPage.Level = gasping ? Air : Stamina;
            staminaPage.BarTone = (gasping ? Air < .3f : exhausted) ? TermTone.Bad : TermTone.Normal;
            staminaBox.Open = show;
            staminaBox.Tick();
        }

        private void OnGUI()
        {
            staminaBox?.Draw();
        }

        private static float Boots => 1f + CrewUpgrades.Of(Upgrade.Speed);

        // How much a load slows the player down: an ore as before, a mug not at all, a full barrel almost by half,
        // a full backpack only a little. The backpack counts apart from what the hands hold.
        internal float Burden
        {
            get
            {
                float slow = Mathf.Lerp(1f, .55f, Mathf.InverseLerp(6f, 30f, carry.LoadKg - carry.PackKg));
                if (carry.Holding || carry.Left is OreItem) slow = Mathf.Min(slow, settings.oreSpeedMultiplier);
                slow *= Mathf.Lerp(1f, settings.packSpeedMultiplier, Mathf.InverseLerp(20f, 60f, carry.PackKg));
                return Mathf.Lerp(slow, 1f, CrewUpgrades.Of(Upgrade.Strength));
            }
        }

        private void Simulate(Vector2 input, bool running, float dt, float beer, float speedBonus, float mystery)
        {
            bool grounded = body.isGrounded && verticalSpeed <= 0f;
            float speed = low.Value ? settings.crouchSpeed : running ? settings.sprintSpeed : settings.walkSpeed;
            if (!low.Value) speed *= Boots;
            float boost = TeamPerks.Speed(OwnerClientId);
            speed *= boost;
            speed *= (1f + speedBonus) * health.Mobility * legs;
            if (carry.Dragging) speed *= carry.Heavy.DragSpeed;
            else if (carry.Cart) speed *= carry.Cart.PushSpeed;
            else speed *= Burden;
            input = Vector2.ClampMagnitude(input, 1f);
            Vector3 desired = (transform.right * input.x + transform.forward * input.y) * speed;
            float rate = grounded ? (input.sqrMagnitude > 0 ? settings.acceleration : settings.braking)
                                  : settings.airControl;
            rate *= boost;
            if (grounded && beer > 0)
            {
                float extra = Mathf.Max(0, beer - 1f);
                float slide = input.sqrMagnitude > 0 ? .39f + .12f * extra : .73f + .035f * extra;
                rate *= 1f - Mathf.Clamp01(beer) * slide;
            }
            planarVelocity = Vector3.MoveTowards(planarVelocity, desired, rate * dt);
            if (grounded) grace = settings.coyoteTime;
            if (pendingJump > 0 && (grounded || grace > 0))
            {
                float height = settings.jumpHeight * Mathf.Lerp(.72f, 1, health.Mobility) * (1f + .75f * mystery) * (Burden < .95f ? settings.oreJumpHeightMultiplier : 1f);
                verticalSpeed = Mathf.Sqrt(2f * settings.gravity * height);
                grace = pendingJump = 0;
                grounded = false;
                Jumps++;
            }
            else if (grounded) verticalSpeed = 0;

            float displacement = verticalSpeed * dt - .5f * settings.gravity * dt * dt;
            verticalSpeed = Mathf.Max(verticalSpeed - settings.gravity * dt, -settings.terminalSpeed);
            // Follow downward slopes without applying the snap speed to a fall.
            if (grounded) displacement = -Mathf.Max(.015f, planarVelocity.magnitude * dt);
            // The cart stops at a wall, and so does whoever pushes it.
            if (carry.Cart) planarVelocity = carry.Cart.Clear(planarVelocity, dt);
            planarVelocity = KeepApart(planarVelocity, desired, grounded, dt);
            CollisionFlags flags = body.Move(planarVelocity * dt + Vector3.up * displacement + vaultImpact.Advance(dt));
            if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0f) verticalSpeed = 0;
            grace = Mathf.Max(0, grace - dt);
            pendingJump = Mathf.Max(0, pendingJump - dt);
        }
    }
}
