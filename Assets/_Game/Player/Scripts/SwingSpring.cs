using UnityEngine;

namespace MineYourBusiness.Player
{
    // Damped spring for first-person motion. The hands chase the pose of the swing instead of
    // snapping to it, so every change of direction has weight and a small overshoot.
    internal struct SwingSpring
    {
        public Vector3 Value, Velocity;

        public void Reset(Vector3 value)
        {
            Value = value;
            Velocity = Vector3.zero;
        }

        // frequency in Hz. damping 1 = no overshoot, lower = more bounce.
        public Vector3 Step(Vector3 target, float frequency, float damping, float dt)
        {
            // Small steps keep a stiff spring stable and give the same motion at every frame rate.
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 480f), 1, 48);
            float h = dt / steps, w = frequency * 2f * Mathf.PI;
            for (int i = 0; i < steps; i++)
            {
                Velocity += ((target - Value) * (w * w) - Velocity * (2f * damping * w)) * h;
                Value += Velocity * h;
            }
            return Value;
        }
    }
}
