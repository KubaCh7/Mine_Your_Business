using System.Collections.Generic;
using CaveTest;
using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Players do not walk through each other.
    // Only the owner of a body holds that body back, nothing ever moves another player: nobody is pushed off an edge.
    // There is no collider on the copies of the others, so monsters, tools and thrown things see what they saw before.
    // Whoever keeps walking against somebody squeezes past after a moment, so nobody can block a tunnel, a door or a
    // starting place. Bodies that already overlap may always walk apart.
    public sealed partial class PlayerMovement
    {
        private const float Probe = .45f;   // metres to the side in which there has to be a floor to slide there
        private static readonly List<PlayerMovement> Everybody = new();
        private float pressed;              // seconds of walking against somebody

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget() => Everybody.Clear();

        // On its feet, or pushing a cart. Whoever lies, hangs, swims, sits in a cart or is held by a monster is no obstacle:
        // the others have to get to them, and ropes and ladders stay free.
        private bool InTheWay => IsSpawned && health && health.IsAlive && !Down &&
                                 Holding.Kind is HoldKind.None or HoldKind.CartPush;

        private float Tall => height - drop;

        // Where the other one is now, seen from this body. On a moving floor its copy still stands where the floor was a
        // frame ago, so there the place on the floor counts.
        private Vector3 Towards(PlayerMovement other)
        {
            var at = other.transform.position;
            if (rider && other.rider && other.rider.Platform != Platforms.None && other.rider.Platform == rider.Platform)
            {
                var floor = Platforms.Get(rider.Platform);
                if (floor) at = floor.TransformPoint(other.rider.Place);
            }
            return at - transform.position;
        }

        private static bool FloorBelow(Vector3 feet) =>
            Physics.Raycast(feet + Vector3.up * .3f, Vector3.down, 1.8f, MinerBody.Solid, QueryTriggerInteraction.Ignore);

        // Takes the part out of a movement that would go into another player. wanted: where the keys point.
        private Vector3 KeepApart(Vector3 velocity, Vector3 wanted, bool grounded, float dt)
        {
            bool squeezing = pressed >= settings.squeezeAfter, held = false, against = false;
            var free = velocity;
            // More than once: held back by one it may slide into the next one.
            for (int pass = 0; pass < 3; pass++)
            {
                bool changed = false;
                foreach (var other in Everybody)
                {
                    if (!other || other == this || !other.InTheWay) continue;
                    var way = Towards(other);
                    if (way.y > Tall || way.y < -other.Tall) continue;
                    way.y = 0f;
                    float distance = way.magnitude;
                    // In the very same place every way leads out.
                    if (distance < .01f) continue;
                    way /= distance;
                    float into = Vector3.Dot(velocity, way);
                    float allowed = Mathf.Max(0f, distance - settings.playerSpacing) / dt;
                    if (squeezing) allowed = Mathf.Max(allowed, settings.squeezeSpeed);
                    if (Vector3.Dot(wanted, way) > .1f && distance < settings.playerSpacing + .05f) against = true;
                    if (into <= allowed + .001f) continue;
                    velocity -= way * (into - allowed);
                    held = changed = true;
                }
                if (!changed) break;
            }
            // Over a gap nobody is held back, a jump must not end in it because of someone on the other side.
            if (held && !grounded && !FloorBelow(transform.position)) return free;
            pressed = Mathf.Clamp(pressed + (against ? dt : -2f * dt), 0f, settings.squeezeAfter);
            // Sliding round somebody on a narrow ledge must not lead off it.
            if (held && grounded && velocity.sqrMagnitude > .0025f && !FloorBelow(transform.position + velocity.normalized * Probe))
                velocity = squeezing ? Vector3.ClampMagnitude(wanted, settings.squeezeSpeed) : Vector3.zero;
            return velocity;
        }
    }
}
