using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MineYourBusiness.Player
{
    // Created only for the local camera. The network transform never receives visual offsets.
    internal sealed class CameraMotion
    {
        private readonly Transform eyes;
        private readonly Vector3 origin;
        private readonly MotionBlur blur;
        private float hitAge = HitDuration;
        private const float HitDuration = .17f;
        private float phase, stride, roll, rise, fallSpeed, impact, timeSinceImpact;

        public CameraMotion(Camera camera)
        {
            eyes = camera.transform;
            origin = eyes.localPosition;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;

            // Isolate the override from other cameras using an unused volume layer.
            const int layer = 31;
            data.volumeLayerMask = data.volumeLayerMask.value | (1 << layer);
            var effects = new GameObject("Local camera effects") { layer = layer };
            effects.transform.SetParent(eyes, false);
            var volume = effects.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100;
            blur = volume.profile.Add<MotionBlur>(true);
            blur.mode.value = MotionBlurMode.CameraOnly;
            blur.quality.value = MotionBlurQuality.Medium;
            blur.clamp.value = .032f;
        }

        public void OnPickaxeImpact() => hitAge = 0f;

        public void Reset()
        {
            eyes.localPosition = origin;
            eyes.localRotation = Quaternion.identity;
            phase = stride = roll = rise = fallSpeed = impact = timeSinceImpact = 0f;
            blur.intensity.value = 0f;
            hitAge = HitDuration;
        }

        public void Apply(PlayerSettings settings, Vector3 velocity, bool grounded, float pitch, Vector2 turn, float crouch)
        {
            float dt = Mathf.Clamp(Time.deltaTime, .0001f, .1f);
            float strength = settings.cameraMotion;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            float blend = 1f - Mathf.Exp(-15f * dt);
            float turnRate = turn.magnitude / dt;
            blur.intensity.value = settings.turnBlur * Mathf.InverseLerp(45f, 205f, turnRate);

            float pace = Mathf.Clamp01(speed / settings.sprintSpeed);
            stride = Mathf.Lerp(stride, grounded ? pace : 0f, blend);
            if (grounded) phase = Mathf.Repeat(phase + dt * Mathf.Min(speed * 2.45f, 14f), 2f * Mathf.PI);
            float lean = -.28f * Mathf.Clamp(velocity.x / settings.sprintSpeed, -1f, 1f)
                         - .32f * Mathf.Clamp(turn.x / dt / 240f, -1f, 1f);
            roll = Mathf.Lerp(roll, lean, blend);

            // Ignore small steps. Compress once on impact, then spring back just past neutral.
            if (!grounded) fallSpeed = Mathf.Max(fallSpeed, -velocity.y);
            else
            {
                if (fallSpeed > 3f)
                {
                    impact = Mathf.InverseLerp(3f, 10f, fallSpeed);
                    timeSinceImpact = 0f;
                }
                fallSpeed = 0f;
            }
            timeSinceImpact = Mathf.Min(.32f, timeSinceImpact + dt);
            float bounce = -.086f * impact * Mathf.Sin(19.635f * timeSinceImpact)
                           * Mathf.Exp(-10f * timeSinceImpact);
            rise = Mathf.Lerp(rise, grounded ? 0f : Mathf.Clamp(-velocity.y * .003f, -.018f, .023f), blend);
            float x = .009f * stride * Mathf.Sin(phase);
            float y = .012f * stride * Mathf.Sin(2f * phase) + rise + bounce;
            // A short, damped tool impulse. Never feed kick back into the player's aim.
            float envelope = 1f - hitAge / HitDuration;
            float kick = envelope * envelope * Mathf.Cos(85f * hitAge);
            float lateral = envelope * envelope * Mathf.Sin(109f * hitAge);
            hitAge = Mathf.Min(hitAge + dt, HitDuration);
            eyes.localPosition = origin - Vector3.up * crouch +
                new Vector3(x + .006f * lateral, y - .012f * kick, -.009f * kick) * strength;
            eyes.localRotation = Quaternion.Euler(pitch + .38f * kick * strength, 0, (roll + .23f * lateral) * strength);
        }
    }
}
