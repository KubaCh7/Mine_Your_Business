using Unity.Netcode;
using UnityEngine;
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
        private InputAction move, sprint, jump, mine, interact;
        private PlayerInteractor interactor;
        private PlayerCarry carry;
        private Pickaxe pickaxe;
        private Vector3 planarVelocity;
        private float verticalSpeed, grace, pendingJump;

        private void Awake()
        {
            body = GetComponent<CharacterController>();
            view = GetComponent<PlayerLook>();
            pickaxe = GetComponent<Pickaxe>();
            interactor = GetComponent<PlayerInteractor>();
            carry = GetComponent<PlayerCarry>();
            body.enabled = false;
        }

        public override void OnNetworkSpawn() => SetLocal(IsOwner);
        public override void OnGainedOwnership() => SetLocal(true);
        public override void OnLostOwnership() => SetLocal(false);
        public override void OnNetworkDespawn() => SetLocal(false);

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
            if (!IsSpawned || !IsOwner || actions == null || !body.enabled) return;
            bool accept = view.ReadLook(settings);
            Vector2 input = accept ? move.ReadValue<Vector2>() : Vector2.zero;
            if (accept && jump.WasPressedThisFrame()) pendingJump = settings.jumpBuffer + Time.deltaTime;
            if (!accept || carry.Dragging) pendingJump = 0;
            float dt = Mathf.Min(Time.deltaTime, .1f);
            // Bound displacement on slow frames, especially on stairs.
            Vector3 start = transform.position;
            int steps = Mathf.CeilToInt(dt * 90f);
            for (int i = 0; i < steps; i++)
                Simulate(input, accept && sprint.IsPressed(), dt / steps);
            // Controller.velocity describes only the last substep.
            if (dt > 0f) view.UpdateCamera(settings, (transform.position - start) / dt, body.isGrounded);
            bool use = interact.WasPressedThisFrame();
            interactor.TickOwner(accept, use);
            if (pickaxe) pickaxe.TickOwner(accept, !use && mine.WasPressedThisFrame(), mine.IsPressed());
        }

        private void Simulate(Vector2 input, bool running, float dt)
        {
            bool grounded = body.isGrounded && verticalSpeed <= 0f;
            float speed = running ? settings.sprintSpeed : settings.walkSpeed;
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
