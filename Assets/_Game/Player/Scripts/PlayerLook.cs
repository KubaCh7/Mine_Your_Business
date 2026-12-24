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
        private Vector2 turn;
        private bool controlling;

        public void SetControls(InputActionMap controls)
        {
            bool local = controls != null;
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

        private void SetCapture(bool active)
        {
            controlling = active;
            Cursor.lockState = active ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !active;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && controlling) SetCapture(false);
        }

        public bool ReadLook(PlayerSettings settings)
        {
            turn = Vector2.zero;
            if (release.WasPressedThisFrame()) SetCapture(false);
            if (!controlling)
            {
                if (capture.WasPressedThisFrame()) SetCapture(true);
                return false;
            }

            // Mouse delta already represents the displacement for this frame.
            Vector2 delta = look.ReadValue<Vector2>() * settings.degreesPerPixel;
            transform.Rotate(0, delta.x, 0);
            float previous = pitch;
            pitch = Mathf.Clamp(pitch - delta.y, -settings.pitchLimit, settings.pitchLimit);
            turn = new Vector2(delta.x, pitch - previous);
            return true;
        }

        public void OnPickaxeImpact() => motion?.OnPickaxeImpact();

        private float remoteDrop;
        public void SetRemoteCrouch(float drop)
        {
            view.transform.localPosition += Vector3.up * (remoteDrop - drop);
            remoteDrop = drop;
            thirdPersonModel.transform.localScale = new Vector3(1, 1 - drop / 1.84f, 1);
        }

        public void UpdateCamera(PlayerSettings settings, Vector3 velocity, bool grounded, float crouch)
        {
            motion.Apply(settings, transform.InverseTransformDirection(velocity), grounded, pitch, turn, crouch);
        }
    }
}
