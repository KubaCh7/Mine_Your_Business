using UnityEngine;

namespace CaveTest
{
    // A body that stands on nothing tips over by itself, the more the further it leans. Pure math.
    public struct Balance
    {
        public const float Stands = .70f, Flat = 1.5f, Arms = 11, Rope = 8, Cap = -20;   // Stands: up to this lean (radians) the legs catch the landing
        public Vector2 Lean, Spin;   // which way the head tips, along x and z of the world
        // keys: where the player leans to, in the same axes. fall: how unstable it is. Below zero the body rights itself: a springy cap only makes it sway
        public void Tick(Vector2 keys, float fall, float dt)
        {
            Spin += (Lean * fall + keys * Arms) * dt; Spin *= Mathf.Exp(-1.1f * dt); Lean += Spin * dt;
            if (Lean.magnitude > Flat) { Lean = Lean.normalized * Flat; Spin = Vector2.zero; }
        }
        public bool Upright { get { return Lean.magnitude < Stands; } }
    }
}
