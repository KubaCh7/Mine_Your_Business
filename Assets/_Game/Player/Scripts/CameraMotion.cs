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
        private readonly Camera view;
        private readonly Pickaxe pickaxe;
        private readonly ColorAdjustments monochrome;
        private float normalFov;
        private readonly MotionBlur blur;
        private readonly DepthOfField focus;
        private float hitAge = HitDuration, hitStrength = 1f, hitSide = 1f;
        private const float HitDuration = .34f;
        private float phase, stride, roll, rise, fallSpeed, impact, timeSinceImpact;

        public CameraMotion(Camera camera)
        {
            view = camera;
            pickaxe = camera.GetComponentInParent<Pickaxe>(true);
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
            monochrome = volume.profile.Add<ColorAdjustments>();
            monochrome.saturation.Override(-100f);
            monochrome.active = false;
            blur = volume.profile.Add<MotionBlur>(true);
            blur.mode.value = MotionBlurMode.CameraOnly;
            blur.quality.value = MotionBlurQuality.Medium;
            blur.clamp.value = .032f;
            focus = volume.profile.Add<DepthOfField>(true);
            focus.mode.value = DepthOfFieldMode.Gaussian;
            focus.gaussianStart.value = .65f;
            focus.gaussianEnd.value = 3.5f;
            focus.active = false;
        }

        public void OnPickaxeImpact(float strength)
        {
            hitAge = 0f;
            hitStrength = strength;
            hitSide = Random.value < .5f ? -.4f : .4f;
        }

        public void SetWhisky(bool active, float zoom)
        {
            if (!active && !monochrome.active) return;
            if (!monochrome.active) normalFov = view.fieldOfView;
            if (CaveTest.Options.Live) normalFov = CaveTest.Options.Fov;
            monochrome.active = active;
            view.fieldOfView = active ? normalFov * (1f - zoom) : normalFov;
        }

        public void Reset()
        {
            SetWhisky(false, 0f);
            eyes.localPosition = origin;
            eyes.localRotation = Quaternion.identity;
            phase = stride = roll = rise = fallSpeed = impact = timeSinceImpact = 0f;
            blur.intensity.value = 0f;
            focus.active = false;
            hitAge = HitDuration;
        }

        public void Apply(PlayerSettings settings, Vector3 velocity, bool grounded, float pitch, Vector2 turn, float crouch,
            float beer, float shot, float shotRoll)
        {
            float dt = Mathf.Clamp(Time.deltaTime, .0001f, .1f);
            float strength = CaveTest.Options.Live && !CaveTest.Options.Shake ? 0f : settings.cameraMotion;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            float blend = 1f - Mathf.Exp(-15f * dt);
            float turnRate = turn.magnitude / dt;
            float turning = Mathf.InverseLerp(45f, 205f, turnRate);
            float wave = Mathf.Sin(Time.time * 2.4f);
            float blurStrength = Mathf.Max(beer, shot);
            float haze = blurStrength * (.22f + .18f * wave + .35f * turning);
            blur.intensity.value = Mathf.Clamp01(settings.turnBlur * (turning + 4f * haze));

            // Short pulses go fully clear between waves, even while standing still.
            float defocus = blurStrength * Mathf.SmoothStep(0, 1, (wave + .15f) / 1.15f);
            // Keep the horizon readable during a spin while the usual blur pulses in and out.
            float spin = Mathf.Sin(shotRoll * Mathf.Deg2Rad * .5f);
            defocus = Mathf.Max(defocus, .72f * spin);
            focus.active = defocus > .02f && settings.turnBlur > 0;
            focus.gaussianMaxRadius.value = Mathf.Min(.9f, .56f * defocus);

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
            envelope *= envelope;
            float kick = envelope * envelope * Mathf.Cos(46f * hitAge) * hitStrength;
            float lateral = envelope * envelope * Mathf.Sin(58f * hitAge) * hitStrength * hitSide;
            hitAge = Mathf.Min(hitAge + dt, HitDuration);
            eyes.localPosition = origin - Vector3.up * crouch +
                new Vector3(x + .009f * lateral, y - .034f * kick, -.037f * kick) * strength;
            var swing = pickaxe ? pickaxe.CameraSwing : Vector2.zero;
            float push = pickaxe ? pickaxe.CameraPush : 0f;
            float wobble = beer * (1.8f * Mathf.Sin(Time.time * 1.65f) + .65f * wave);
            eyes.localRotation = Quaternion.Euler(pitch + (3.3f * kick + swing.x + 1.1f * push + .8f * beer * wave) * strength,
                0, shotRoll + (roll + 1.35f * lateral + swing.y + wobble) * strength);
        }
    }
}
