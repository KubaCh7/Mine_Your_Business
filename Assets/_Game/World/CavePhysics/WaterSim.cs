using UnityEngine;

namespace CaveTest
{
    // How the surface of the water moves. The same formula as in Water.shader, so a floating head or boat follows the wave that is drawn.
    public static class WaterSim
    {
        public static float Wave(float x, float z, float t)
        {
            return .022f * Mathf.Sin(x * .9f + t * 1.3f) + .018f * Mathf.Sin(z * 1.1f - t * 1.1f) + .014f * Mathf.Sin(x * .5f + z * .8f - t * .9f);
        }
    }

    // A swimming body, feet at y. Pure math. Depth is measured from the surface to the feet.
    public struct Swim
    {
        // Climb: metres per second upwards that carry a swimmer onto a ledge .6 m above the water
        public const float Climb = 9.4f, In = 1.2f, Out = 1.0f, Float = 1.38f, Slow = 2.4f, Fast = 3.5f;
        public Vector3 Speed;

        // look: where the eyes point; keys x = right, y = ahead
        public Vector3 Move(float depth, Vector3 look, Vector3 right, Vector2 keys, bool up, bool down, bool fast, float load, Vector3 current, float dt)
        {
            float pace = (fast ? Fast : Slow) * load; bool top = depth < Float + .25f;
            var ahead = look; if (top && look.y > -.45f) { ahead.y = 0; ahead = ahead.sqrMagnitude > 1e-5f ? ahead.normalized : Vector3.forward; }
            var want = Vector3.ClampMagnitude(ahead * keys.y + right * keys.x, 1) * pace;
            if (up) want.y = Mathf.Max(want.y, 2.2f); if (down) want.y = -2.2f;
            // the water carries: near the surface like a cork, deeper more slowly
            if (!down && want.y > -.4f) { float lift = (depth - Float) * (top ? 4.5f : 1.6f); want.y += Mathf.Clamp(lift, -2, top ? 1.8f : 1.3f * load); }
            // nobody flies out of the water by swimming up
            if (depth < Float - .05f && want.y > 0) want.y = Mathf.Min(want.y, 0);
            var rel = Speed - current; float drag = Speed.y < -4 ? 3.2f : 4.2f; rel = Vector3.Lerp(rel, want, 1 - Mathf.Exp(-drag * dt)); Speed = rel + current; return Speed * dt;
        }
    }

    public struct Breath
    {
        public const float Lasts = 24, Every = .7f; public const int Hurts = 9; public float Used, next;
        public float Left { get { return Mathf.Clamp01(1 - Used); } }
        // Returns the health to take in this frame
        public int Tick(bool under, float dt)
        {
            if (!under) { Used = Mathf.MoveTowards(Used, 0, dt * .45f); next = 0; return 0; }
            Used = Mathf.Min(1, Used + dt / (Lasts * (1 + MineYourBusiness.Core.CrewUpgrades.Of(MineYourBusiness.Core.Upgrade.Lungs)))); if (Used < 1) return 0; next -= dt; if (next > 0) return 0; next = Every; return Hurts;
        }
    }
}
