using Unity.Netcode;
using UnityEngine;
using MineYourBusiness.Core;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Player
{
    [RequireComponent(typeof(CharacterController), typeof(PlayerLook))]
    public sealed class PlayerMovement : NetworkBehaviour
    {
        [SerializeField] private PlayerSettings settings;
        [SerializeField] private InputActionAsset controls;
        private CharacterController body;
        private PlayerLook view;
        private InputActionMap actions;
        private InputAction move, sprint, crouch, jump, mine, interact;
        private readonly NetworkVariable<bool> low = new(false, NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);
        private readonly Collider[] overhead = new Collider[12];
        private float height, drop, recoverAt, peak, ungrounded;
        private bool exhausted, onFloor;
        public float Stamina { get; private set; } = 1;
        public bool Crouching => low.Value;
        internal Vector3 ServerVelocity { get; private set; }
        private PlayerHealth health;
        private readonly AudioSource[] steps = new AudioSource[5];
        private readonly SoundVariation[] sounds = new SoundVariation[4];
        private GUIStyle counter;
        private PlayerInteractor interactor;
        private PlayerCarry carry;
        private Pickaxe pickaxe;
        private Vector3 planarVelocity;
        private float verticalSpeed, grace, pendingJump;

        private void Awake()
        {
            body = GetComponent<CharacterController>();
            health = GetComponent<PlayerHealth>();
            height = body.height;
            view = GetComponent<PlayerLook>();
            pickaxe = GetComponent<Pickaxe>();
            interactor = GetComponent<PlayerInteractor>();
            carry = GetComponent<PlayerCarry>();
            body.enabled = false;
        }

        private Vector3 lastStepPosition;
        private float walked, stepSpeed;

        public override void OnNetworkSpawn()
        {
            lastStepPosition = transform.position;
            walked = stepSpeed = ungrounded = 0;
            peak = transform.position.y;
            onFloor = false;
            Stamina = 1;
            exhausted = false;
            SetLocal(IsOwner);
        }

        // Measure the replicated displacement on the host. Clients never supply a noise radius.
        private void LateUpdate()
        {
            if (!IsSpawned || Time.deltaTime <= 0) return;
            if (!IsOwner)
            {
                drop = Mathf.MoveTowards(drop, low.Value ? settings.crouchDepth : 0, Time.deltaTime * 4f);
                view.SetRemoteCrouch(drop);
            }
            if (!IsServer || (health && !health.IsAlive)) return;
            var point = transform.position;
            var delta = point - lastStepPosition;
            lastStepPosition = point;
            if (delta.sqrMagnitude > 1.5f * 1.5f)
            {
                walked = stepSpeed = ungrounded = 0;
                ServerVelocity = Vector3.zero;
                peak = point.y;
                onFloor = false;
                return;
            }
            delta.y = 0;
            ServerVelocity = Vector3.Lerp(ServerVelocity, delta / Time.deltaTime, 1 - Mathf.Exp(-11 * Time.deltaTime));
            float distance = delta.magnitude;
            stepSpeed = Mathf.Lerp(stepSpeed, distance / Time.deltaTime, 1 - Mathf.Exp(-10 * Time.deltaTime));
            if (!Physics.Raycast(point + Vector3.up * .15f, Vector3.down,
                out var hit, .29f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                hit.normal.y < .5f)
            {
                peak = Mathf.Max(peak, point.y);
                ungrounded += Time.deltaTime;
                onFloor = false;
                return;
            }
            bool landed = !onFloor && ungrounded > .12f && peak - point.y > .31f;
            float fall = peak - point.y;
            peak = point.y;
            onFloor = true;
            ungrounded = 0;
            var surface = hit.collider.TryGetComponent<Footing>(out var ground)
                ? ground.surface : Footing.MaterialKind.Stone;
            if (landed)
            {
                walked = 0;
                EmitStep(hit.point, surface, settings.landingNoiseRadius * Mathf.Clamp(Mathf.Sqrt(fall), .75f, 1.5f),
                    1f, .77f);
                return;
            }
            if (distance < .0001f) return;
            walked += distance;
            bool quiet = low.Value && stepSpeed <= settings.crouchSpeed * 1.28f;
            float stride = settings.stepDistance * (quiet ? .68f : .89f);
            if (walked < stride) return;
            walked %= stride;
            float run = Mathf.InverseLerp(settings.walkSpeed, settings.sprintSpeed, stepSpeed);
            float radius = quiet ? settings.crouchNoiseRadius :
                Mathf.Lerp(settings.walkNoiseRadius, settings.sprintNoiseRadius, run);
            EmitStep(hit.point, surface, radius, quiet ? .14f : Mathf.Lerp(.55f, .83f, run),
                quiet ? .91f : 1 + .06f * run);
        }

        private void EmitStep(Vector3 point, Footing.MaterialKind surface, float radius, float gain, float pitch)
        {
            GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.Footstep, Position = point,
                Radius = radius * Footing.Loudness(surface),
                SourceClientId = OwnerClientId });
            StepRpc(point, surface, gain, pitch);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void StepRpc(Vector3 point, Footing.MaterialKind surface, float gain, float pitch)
        {
            LocalSounds.Play(SoundId.Footstep, point);
            var clip = surface switch
            {
                Footing.MaterialKind.Metal => settings.metal,
                Footing.MaterialKind.Wood => settings.wood,
                Footing.MaterialKind.Dust => settings.dust,
                _ => settings.stone
            };
            if (!clip) return;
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
                sounds[(int)surface].Play(steps[i], clip, pitch, gain, .082f);
                break;
            }
        }
        public override void OnGainedOwnership() => SetLocal(true);
        public override void OnLostOwnership() => SetLocal(false);
        public override void OnNetworkDespawn() => SetLocal(false);

        internal void ResetMotion(Vector3 position)
        {
            planarVelocity = ServerVelocity = Vector3.zero;
            walked = stepSpeed = ungrounded = verticalSpeed = pendingJump = grace = 0;
            lastStepPosition = position;
            peak = position.y;
            if (!IsOwner) return;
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
                actions.Enable();
            }
            else
            {
                actions.Disable();
                actions.Dispose();
                actions = null;
            }
            view.SetControls(actions);
        }

        private void Update()
        {
            if (!IsSpawned || !IsOwner || actions == null || !body.enabled || (health && !health.IsAlive)) return;
            bool accept = view.ReadLook(settings);
            Vector2 input = accept ? move.ReadValue<Vector2>() : Vector2.zero;
            if (accept && jump.WasPressedThisFrame()) pendingJump = settings.jumpBuffer + Time.deltaTime;
            float dt = Mathf.Min(Time.deltaTime, .1f);
            SetStance(accept && crouch.IsPressed(), dt);
            if (!accept || carry.Dragging || low.Value) pendingJump = 0;
            bool running = accept && sprint.IsPressed() && !low.Value && !exhausted && input.sqrMagnitude > .01f;
            // Bound displacement on slow frames, especially on stairs.
            Vector3 start = transform.position;
            int steps = Mathf.CeilToInt(dt * 90f);
            for (int i = 0; i < steps; i++)
                Simulate(input, running, dt / steps);
            Vector3 moved = transform.position - start;
            if (running && body.isGrounded && new Vector2(moved.x, moved.z).magnitude > dt * .35f)
            {
                Stamina = Mathf.Max(0, Stamina - dt / settings.sprintSeconds);
                recoverAt = Time.time + settings.recoveryDelay;
                if (Stamina <= 0) exhausted = true;
            }
            else if (Time.time >= recoverAt)
            {
                Stamina = Mathf.Min(1, Stamina + dt / settings.recoverySeconds);
                if (Stamina >= .25f) exhausted = false;
            }
            // Controller.velocity describes only the last substep.
            if (dt > 0f) view.UpdateCamera(settings, moved / dt, body.isGrounded, drop);
            bool use = interact.WasPressedThisFrame();
            bool throwable = carry.Lure;
            interactor.TickOwner(accept, use, mine.WasPressedThisFrame());
            if (throwable) return;
            if (pickaxe) pickaxe.TickOwner(accept, !use && mine.WasPressedThisFrame(), mine.IsPressed());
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

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner || Event.current.type != EventType.Repaint) return;
            counter ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 13 };
            var old = GUI.color;
            float y = Screen.height - 65;
            GUI.color = new Color(.035f, .06f, .09f, .85f);
            GUI.DrawTexture(new Rect(22, y, 192, 44), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(32, y + 3, 180, 22),
                (low.Value ? "SKRADANIE" : exhausted ? "ODPOCZYNEK" : "KONDYCJA") + "   " +
                Mathf.RoundToInt(Stamina * 100) + "%", counter);
            GUI.color = new Color(.21f, .25f, .28f);
            GUI.DrawTexture(new Rect(33, y + 29, 170, 6), Texture2D.whiteTexture);
            GUI.color = exhausted ? new Color(1,.35f,.2f) : new Color(.26f,.89f,.75f);
            GUI.DrawTexture(new Rect(33, y + 29, 170 * Stamina, 6), Texture2D.whiteTexture);
            GUI.color = old;
        }

        private void Simulate(Vector2 input, bool running, float dt)
        {
            bool grounded = body.isGrounded && verticalSpeed <= 0f;
            float speed = low.Value ? settings.crouchSpeed : running ? settings.sprintSpeed : settings.walkSpeed;
            if (carry.Dragging) speed *= carry.Heavy.DragSpeed;
            else if (carry.Holding) speed *= settings.oreSpeedMultiplier;
            input = Vector2.ClampMagnitude(input, 1f);
            Vector3 desired = (transform.right * input.x + transform.forward * input.y) * speed;
            float rate = grounded ? (input.sqrMagnitude > 0 ? settings.acceleration : settings.braking)
                                  : settings.airControl;
            planarVelocity = Vector3.MoveTowards(planarVelocity, desired, rate * dt);
            if (grounded) grace = settings.coyoteTime;
            if (pendingJump > 0 && (grounded || grace > 0))
            {
                float height = settings.jumpHeight * (carry.Holding ? settings.oreJumpHeightMultiplier : 1f);
                verticalSpeed = Mathf.Sqrt(2f * settings.gravity * height);
                grace = pendingJump = 0;
                grounded = false;
            }
            else if (grounded) verticalSpeed = 0;

            float displacement = verticalSpeed * dt - .5f * settings.gravity * dt * dt;
            verticalSpeed = Mathf.Max(verticalSpeed - settings.gravity * dt, -settings.terminalSpeed);
            // Follow downward slopes without applying the snap speed to a fall.
            if (grounded) displacement = -Mathf.Max(.015f, planarVelocity.magnitude * dt);
            CollisionFlags flags = body.Move(planarVelocity * dt + Vector3.up * displacement);
            if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0f) verticalSpeed = 0;
            grace = Mathf.Max(0, grace - dt);
            pendingJump = Mathf.Max(0, pendingJump - dt);
        }
    }
}
