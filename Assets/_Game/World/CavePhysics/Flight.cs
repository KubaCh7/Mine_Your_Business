using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    // In the air after letting go of a rope: the player balances with the movement keys. Legs down it
    // lands on its feet, askew it goes over and tumbles. A springy cap throws it up the same way, but there it cannot go over.
    sealed class FlightDriver : IBodyDriver
    {
        readonly ILocalBody body; readonly float from; Vector3 speed; float t; Balance b; bool soft; const float Along = 5;
        // Heights of the springy caps in the caves are worked out for a gravity of 18: v * v / 36 metres up.
        float Pull { get { return soft ? 18 : 22; } }
        public FlightDriver(ILocalBody l, Vector3 v, Vector2 lean, Vector2 spin, bool cap) { body = l; speed = v; from = l.Root.position.y; soft = cap; b.Lean = lean; b.Spin = spin; }
        // Let go of a rope. Close above the ground the feet just stand there.
        public static void After(ILocalBody l, ref Vector3 leave, Vector2 lean)
        {
            if (Physics.Raycast(l.Root.position + Vector3.up * .1f, Vector3.down, .7f, MinerBody.Solid, QueryTriggerInteraction.Ignore)) return;
            // the feet fly on, so the head stays behind a little
            var spin = new Vector2(-leave.x, -leave.z) * .07f + Random.insideUnitCircle * .35f; l.Driver = new FlightDriver(l, leave, lean, spin, false); leave = Vector3.zero;
        }
        public Hold Hold { get { return Hold.Flying(b.Lean, soft); } }
        public bool Crouched { get { return false; } }
        public bool HandsBusy { get { return true; } }
        public bool Drive(in BodyInput input, float dt, out Vector3 leave)
        {
            leave = speed; if (!body.Root) return false; t += dt; var a = input.Look * Vector3.forward; a.y = 0; a = a.sqrMagnitude > 1e-4f ? a.normalized : body.Root.forward; var r = new Vector3(a.z, 0, -a.x); var keys = a * input.Move.y + r * input.Move.x;
            var flat = Vector3.MoveTowards(new Vector3(speed.x, 0, speed.z), keys * Along, (keys.sqrMagnitude > .01f ? 7 : soft ? 3 : 0) * dt); int n = Mathf.Clamp(Mathf.CeilToInt(dt * 90), 1, 12); float h = dt / n;
            for (int i = 0; i < n; i++)
            {
                b.Tick(new Vector2(keys.x, keys.z) * (soft ? .5f : 1), soft ? Balance.Cap : Balance.Rope, h); float y = speed.y * h - .5f * Pull * h * h; speed = new Vector3(flat.x, Mathf.Max(speed.y - Pull * h, -45), flat.z); var was = body.Root.position; var f = body.Controller.Move(flat * h + Vector3.up * y);
                if ((f & CollisionFlags.Above) != 0 && speed.y > 0) speed.y = 0; if ((f & CollisionFlags.Sides) != 0) { var got = (body.Root.position - was) / h; flat = new Vector3(got.x, 0, got.z); }
                if ((f & CollisionFlags.Below) == 0 || speed.y >= 0 || t < .1f) continue;
                leave = flat; if (!soft && !b.Upright) { leave = Vector3.zero; body.Tumble(flat * .8f + new Vector3(b.Lean.x, 0, b.Lean.y) * 2 + Vector3.down); } return false;
            }
            // past the place a cap threw it up from, down into a hole: from here on the ground is hard
            if (soft && body.Root.position.y < from - 4) soft = false;
            leave = speed; return !(GameServices.World != null && GameServices.World.WaterAt(body.Root.position) - body.Root.position.y > Swim.In);
        }
    }
}
