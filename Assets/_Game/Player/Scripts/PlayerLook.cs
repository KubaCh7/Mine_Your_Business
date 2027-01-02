using MineYourBusiness.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Player
{
    public sealed class PlayerLook : MonoBehaviour
    {
        [SerializeField] private GameObject view;
        [SerializeField] private GameObject thirdPersonModel;
        [SerializeField] private FirstPersonRig firstPerson;

        private InputAction look, release, capture;
        private float pitch;
        private CameraMotion motion;
        private Vector2 turn, remainingTurn;
        private float beer;
        private bool controlling;
        private SpectatorCamera spectator;
        private PlayerHealth health;

        public void SetControls(InputActionMap controls)
        {
            health = GetComponent<PlayerHealth>();
            bool local = controls != null;
            spectator?.Free();
            spectator = null;
            falling = false;
            beer = 0f;
            remainingTurn = Vector2.zero;
            motion?.Reset();
            turn = Vector2.zero;
            view.SetActive(local);
            thirdPersonModel.SetActive(!local);
            if (local)
            {
                look = controls.FindAction("Look", true);
                release = controls.FindAction("ReleaseCursor", true);
                capture = controls.FindAction("CaptureCursor", true);
                pitch = 0f;
                motion ??= new CameraMotion(view.GetComponent<Camera>());
                if (firstPerson) firstPerson.SetView(view.transform, GetComponent<CharacterController>());
                SetCapture(true);
            }
            else
            {
                if (firstPerson) firstPerson.gameObject.SetActive(false);
                if (controlling) SetCapture(false);
            }
        }

        private Quaternion initialLook;
        private Vector3 initialEye;
        internal void SetHeld(bool held, bool alive, bool ground)
        {
            if (held)
            {
                initialLook = view.transform.rotation;
                initialEye = view.transform.localPosition;
                if (firstPerson && !ground) firstPerson.gameObject.SetActive(false);
            }
            else if (alive && spectator == null)
            {
                view.transform.rotation = initialLook;
                view.transform.localPosition = initialEye;
                if (firstPerson) firstPerson.SetView(view.transform, GetComponent<CharacterController>());
            }
        }

        // The body falls and the camera goes with it (MinerTumble). The arms in front of it are away until it stands.
        internal void SetTumbling(bool on)
        {
            remainingTurn = turn = Vector2.zero;
            falling = false;
            if (on)
            {
                if (firstPerson) firstPerson.gameObject.SetActive(false);
                return;
            }
            motion?.Reset();
            if (spectator == null && firstPerson) firstPerson.SetView(view.transform, GetComponent<CharacterController>());
        }

        private Vector3 fallStart;
        private Quaternion fallRotation;
        private bool falling;
        internal void Fallen(float amount, float age)
        {
            if (!falling)
            {
                falling = true;
                fallStart = view.transform.localPosition;
                fallRotation = view.transform.localRotation;
                pitch = 0;
            }
            float slam = Mathf.Max(0, age - .43f);
            float jolt = Mathf.Sin(38 * slam) * Mathf.Exp(-10 * slam);
            float stagger = Mathf.Sin(Mathf.PI * PlayerHealth.Ease(0, .34f, age));
            var floor = new Vector3(.016f * Mathf.Sin(7 * age) + .06f * jolt, .41f + .017f * Mathf.Cos(7 * age) +
                .12f * jolt, 0);
            view.transform.localPosition = Vector3.Lerp(fallStart, floor, amount);
            float recoil = PlayerHealth.Ease(.05f, .43f, age) - PlayerHealth.Ease(.43f, .89f, age);
            var tilt = Quaternion.Euler(-14 - 34 * recoil + 8 * jolt + 1.3f * Mathf.Cos(age * 7),
                -8 * stagger, 14 * stagger - 8 * recoil + 5 * jolt + 1.25f * Mathf.Sin(age * 7));
            view.transform.localRotation = Quaternion.Slerp(fallRotation, tilt, PlayerHealth.Ease(0, .24f, age));
        }

        internal void Rising(float amount)
        {
            falling = false;
            var eyes = view.transform;
            eyes.localPosition = Vector3.Lerp(eyes.localPosition, Vector3.up * .46f, amount);
            eyes.localRotation = Quaternion.Slerp(eyes.localRotation, Quaternion.Euler(-16, 0, -6), amount);
        }

        internal void Execution(PlayerHealth miner)
        {
            float age = miner.GripAge;
            bool toss = miner.Ending == PlayerHealth.Finish.Toss;
            var eyes = view.transform;
            float kick = Mathf.Max(0, age - .46f);
            float shock = Mathf.Sin(kick * 30) * Mathf.Exp(-7 * kick);
            float air = toss ? PlayerHealth.Ease(.94f, 1.61f, age) : 0;
            float end = PlayerHealth.Ease(miner.BiteAt - .42f, miner.BiteAt, age);
            eyes.localPosition = Vector3.up * (.38f + .066f * shock) + Vector3.right * (.06f * shock);
            // Keep the horizon stable through the apex. The player falls face-first into the jaws.
            Vector3 delta = miner.BitePoint - eyes.position;
            float yaw = Vector3.SignedAngle(transform.forward, Vector3.ProjectOnPlane(delta, Vector3.up), Vector3.up);
            float pitch = Mathf.Atan2(-delta.y, Mathf.Max(.02f, Vector3.ProjectOnPlane(delta, Vector3.up).magnitude)) * Mathf.Rad2Deg;
            float catchLeg = PlayerHealth.Ease(.08f, .35f, age) - PlayerHealth.Ease(.5f, .91f, age);
            pitch = Mathf.Lerp(pitch, 5, catchLeg);
            pitch = Mathf.Lerp(pitch, toss ? 76 : -6, end * end);
            float roll = -12 * shock + (toss ? 18 * Mathf.Sin(air * Mathf.PI) - 6 * air :
                -9 * Mathf.Sin(miner.DragPull * 6.28f));
            var gaze = Quaternion.Euler(0, transform.eulerAngles.y + Mathf.Clamp(yaw, -32, 32) * (1 - end), 0) *
                Quaternion.Euler(pitch - 7 * shock, 0, roll);
            eyes.rotation = Quaternion.Slerp(initialLook, gaze, PlayerHealth.Ease(.06f, .36f, age));
        }

        internal void LookIntoPit(Monsters.PitMotion motion) =>
            motion.View(view.transform, initialEye, initialLook);

        internal void LookUp(Vector3 mouth, float progress)
        {
            var direction = (mouth - view.transform.position).normalized;
            var gaze = Quaternion.LookRotation(direction, -transform.forward);
            view.transform.rotation = Quaternion.Slerp(initialLook, gaze, progress);
        }

        // Degrees down, for an admin who looks through these eyes.
        internal float Pitch => pitch;

        internal void SetSpectating(bool active, IPlayer self = null)
        {
            if (active == (spectator != null)) return;
            falling = false;
            beer = 0f;
            remainingTurn = Vector2.zero;
            motion?.Reset();
            turn = Vector2.zero;
            pitch = 0f;
            if (active)
            {
                if (firstPerson) firstPerson.gameObject.SetActive(false);
                spectator = new SpectatorCamera(view.transform, self);
            }
            else
            {
                spectator?.Free();
                spectator = null;
                if (firstPerson) firstPerson.SetView(view.transform, GetComponent<CharacterController>());
            }
        }

        private void LateUpdate() => spectator?.Follow();

        private void OnGUI()
        {
            if (spectator != null && Event.current.type == EventType.Repaint) spectator.Draw();
        }

        internal bool Controlling => controlling;
        internal void SetCapture(bool active)
        {
            remainingTurn = Vector2.zero;
            controlling = active;
            Cursor.lockState = active ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !active;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                if (health) health.CloseChart();
                if (controlling) SetCapture(false);
            }
        }

        // For automated runs without a window: the mouse counts as captured.
        internal static bool Unattended;

        public bool ReadLook(PlayerSettings settings, float beerStrength)
        {
            beer = beerStrength;
            turn = Vector2.zero;
            if (Unattended) controlling = true;
            else if (!Core.Hud.EscMenu && release.WasPressedThisFrame()) SetCapture(false);
            else if (controlling != (Cursor.lockState == CursorLockMode.Locked))
            {
                // The world locked or freed the cursor for one of its screens. Follow it and skip this frame, like a capture click.
                SetCapture(!controlling);
                return false;
            }
            if (!controlling)
            {
                if (capture.WasPressedThisFrame()) SetCapture(true);
                return false;
            }

            // Mouse delta already represents the displacement for this frame.
            Vector2 delta = look.ReadValue<Vector2>() * settings.degreesPerPixel;
            if (CaveTest.Options.Live)
            {
                delta *= CaveTest.Options.Sense;
                if (CaveTest.Options.Invert) delta.y = -delta.y;
            }
            // Defer part of the mouse displacement, conserving the total angle even at low FPS.
            float extra = Mathf.Max(0, beer - 1f);
            float inertia = Mathf.Clamp01(beer) * (.63f + .13f * extra);
            Vector2 delayed = Vector2.ClampMagnitude((remainingTurn + delta * inertia)
                * Mathf.Exp(-(6.9f - 1.4f * extra) * Time.deltaTime), 19f * beer);
            delta += remainingTurn - delayed;
            remainingTurn = delayed;
            transform.Rotate(0, delta.x, 0);
            float previous = pitch;
            pitch = Mathf.Clamp(pitch - delta.y, -settings.pitchLimit, settings.pitchLimit);
            turn = new Vector2(delta.x, pitch - previous);
            return true;
        }

        private Camera eyes;
        public Camera Eyes => eyes ? eyes : eyes = view.GetComponent<Camera>();

        // Lets the world turn the player, for example after a teleport.
        public void SetLook(float yaw, float pitchAngle)
        {
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            pitch = Mathf.Clamp(pitchAngle, -89f, 89f);
            turn = remainingTurn = Vector2.zero;
        }

        // Look input is blocked by the world. Nothing turns and the cursor state is left alone.
        public bool Hold()
        {
            turn = remainingTurn = Vector2.zero;
            return false;
        }

        public void OnPickaxeImpact(float strength) => motion?.OnPickaxeImpact(strength);

        private float woundAt = -1, recoilSide;
        internal void Flinch(PlayerHealth.Zone zone)
        {
            woundAt = Time.time;
            recoilSide = zone == PlayerHealth.Zone.LeftArm || zone == PlayerHealth.Zone.LeftLeg ? 1 :
                zone == PlayerHealth.Zone.RightArm || zone == PlayerHealth.Zone.RightLeg ? -1 : .16f;
        }

        private float remoteDrop;
        public void SetRemoteCrouch(float drop)
        {
            view.transform.localPosition += Vector3.up * (remoteDrop - drop);
            remoteDrop = drop;
            thirdPersonModel.transform.localScale = new Vector3(1, 1 - drop / 1.84f, 1);
        }

        public void UpdateCamera(PlayerSettings settings, Vector3 velocity, bool grounded, float crouch, float shot, float shotRoll,
            bool whisky, float pulse, float vaultPitch = 0)
        {
            motion.SetWhisky(whisky, settings.whiskyZoom * pulse);
            motion.Apply(settings, transform.InverseTransformDirection(velocity), grounded, pitch - vaultPitch * Mathf.Clamp01(settings.cameraMotion), turn, crouch, beer, shot, shotRoll);
            float sinceHit = Time.time - woundAt;
            if (sinceHit < .52f)
            {
                float kick = Mathf.Sin(21 * sinceHit) * Mathf.Exp(-8 * sinceHit);
                view.transform.localRotation *= Quaternion.Euler(-9 * kick, 3 * kick * recoilSide, 11 * kick * recoilSide);
            }
            float pain = health.Dimming;
            if (pain > 0)
                view.transform.localRotation *= Quaternion.Euler(.65f * pain * Mathf.Sin(Time.time * 2.8f),
                    0, 1.15f * pain * Mathf.Sin(Time.time * 1.89f));
        }
    }
}
