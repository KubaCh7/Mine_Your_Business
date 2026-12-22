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
        private bool controlling;

        public void SetControls(InputActionMap controls)
        {
            bool local = controls != null;
            view.SetActive(local);
            thirdPersonModel.SetActive(!local);
            if (local)
            {
                look = controls.FindAction("Look", true);
                release = controls.FindAction("ReleaseCursor", true);
                capture = controls.FindAction("CaptureCursor", true);
                pitch = 0f;
                view.transform.localRotation = Quaternion.identity;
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
            if (release.WasPressedThisFrame()) SetCapture(false);
            if (!controlling)
            {
                if (capture.WasPressedThisFrame()) SetCapture(true);
                return false;
            }

            // Mouse delta already represents the displacement for this frame.
            Vector2 delta = look.ReadValue<Vector2>() * settings.degreesPerPixel;
            transform.Rotate(0, delta.x, 0);
            pitch = Mathf.Clamp(pitch - delta.y, -settings.pitchLimit, settings.pitchLimit);
            view.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            return true;
        }
    }
}
