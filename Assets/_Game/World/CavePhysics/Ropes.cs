using System;
using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    // One simulated rope and its mesh: round, with two twisted strands in the colours of the cave models.
    public sealed class RopeLine
    {
        const int Sides = 8; const float Seen = 45;
        public readonly RopeSim Sim; readonly float radius; readonly Mesh mesh; readonly MeshRenderer look; readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); readonly int rings; float clock; bool drawn;

        public RopeLine(RopeSim sim, float radius, Transform parent)
        {
            Sim = sim; this.radius = radius; rings = Mathf.Clamp(Mathf.CeilToInt(sim.Length / (radius * 2.2f)), 8, 230);
            var o = new GameObject("Rope"); o.transform.SetParent(parent, false); o.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Vector2 hi = CaveModels.Uv("ro1", .97f), lo = CaveModels.Uv("ro2", .8f); var u = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= rings; i++) for (int k = 0; k < Sides; k++) { v.Add(Vector3.zero); n.Add(Vector3.up); u.Add(k % 4 < 2 ? hi : lo); if (i == 0) continue; int w = i * Sides + k, z = i * Sides + (k + 1) % Sides; t.Add(w - Sides); t.Add(z - Sides); t.Add(w); t.Add(w); t.Add(z - Sides); t.Add(z); }
            Shape(); mesh = new Mesh { name = "rope" }; mesh.MarkDynamic(); mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, u); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
            o.AddComponent<MeshFilter>().sharedMesh = mesh; look = o.AddComponent<MeshRenderer>(); look.sharedMaterial = CaveModels.mat;
        }

        // hold: the hands of a player who hangs on it
        public void Tick(float dt, Vector3 eye, Vector3? hold, float grab)
        {
            bool near = hold.HasValue || (Sim.P[0] - eye).sqrMagnitude < Seen * Seen || (Sim.P[Sim.Count - 1] - eye).sqrMagnitude < Seen * Seen; if (!near) return;
            if (Sim.Asleep && !hold.HasValue) { if (!drawn) { Draw(); drawn = true; } return; }
            clock = Mathf.Min(clock + dt, RopeSim.Step * 4); while (clock >= RopeSim.Step) { clock -= RopeSim.Step; if (hold.HasValue) Sim.Hold(hold.Value, grab); Sim.Tick(); }
            if (hold.HasValue) Sim.Hold(hold.Value, grab); Draw(); drawn = Sim.Asleep;
        }

        void Draw() { Shape(); mesh.SetVertices(v); mesh.SetNormals(n); mesh.RecalculateBounds(); }

        void Shape()
        {
            var p = Sim.P; int last = p.Length - 1; Vector3 s = Vector3.zero;
            for (int i = 0; i <= rings; i++)
            {
                float x = last * (i / (float)rings); int a = Mathf.Min((int)x, last - 1); float f = x - a; Vector3 q0 = a > 0 ? p[a - 1] : 2 * p[0] - p[1], q1 = p[a], q2 = p[a + 1], q3 = a + 2 <= last ? p[a + 2] : 2 * p[last] - p[last - 1];
                var c = .5f * (2 * q1 + (q2 - q0) * f + (2 * q0 - 5 * q1 + 4 * q2 - q3) * (f * f) + (3 * q1 - q0 - 3 * q2 + q3) * (f * f * f)); var d = .5f * (q2 - q0 + 2 * (2 * q0 - 5 * q1 + 4 * q2 - q3) * f + 3 * (3 * q1 - q0 - 3 * q2 + q3) * (f * f)); d = d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.down;
                if (i == 0) s = Vector3.Cross(Mathf.Abs(d.y) > .9f ? Vector3.right : Vector3.up, d); s = s - d * Vector3.Dot(s, d); s = s.sqrMagnitude > 1e-8f ? s.normalized : Vector3.Cross(d, Mathf.Abs(d.x) > .9f ? Vector3.up : Vector3.right).normalized; var o = Vector3.Cross(d, s);
                for (int k = 0; k < Sides; k++) { float g = k * 6.28319f / Sides + i * .62f; var q = s * Mathf.Cos(g) + o * Mathf.Sin(g); int w = i * Sides + k; v[w] = c + q * (radius * (k % 2 == 0 ? 1.08f : .9f)); n[w] = q; }
            }
        }

        // The point of the rope at that height
        public bool Fist(float y, out Vector3 at, out Vector3 along)
        {
            var p = Sim.P; for (int i = 1; i < p.Length; i++) if (p[i].y <= y && p[i - 1].y >= y || i == p.Length - 1) { float t = Mathf.Clamp01(Mathf.InverseLerp(p[i - 1].y, p[i].y, y)); at = Vector3.Lerp(p[i - 1], p[i], t); along = (p[i - 1] - p[i]).normalized; return true; }
            at = along = Vector3.up; return false;
        }
        public void Free() { if (mesh) UnityEngine.Object.Destroy(mesh); }
    }

    // A rope to swing on. Whoever holds it sees it at once; for the others it follows the hands of the body they see.
    public sealed class HangRope : MonoBehaviour
    {
        internal const float Hands = 1.95f; const float Reach = 3;
        CaveRig rig; internal int Id; internal Vector3 Top; internal float Length; public RopeLine Line { get; private set; } float grab; Transform knot;

        internal void Setup(CaveRig r, int id, Vector3 top, float length)
        {
            rig = r; Id = id; Top = top; Length = Mathf.Max(2.5f, length); Line = new RopeLine(new RopeSim(top, top, Length, false), .03f, transform); knot = RigLook.Knot(transform); RigLook.Ring(transform, top); PutKnot();
        }
        void PutKnot() { var p = Line.Sim.P; int e = p.Length - 1; knot.position = p[e]; knot.up = (p[e - 1] - p[e]).normalized; }
        void OnDestroy() { if (Line != null) Line.Free(); }

        internal string Offer(ILocalBody body, Vector3 p, out Action act, out float d)
        {
            act = null; d = 99; var hands = p + Vector3.up * Hands; if (hands.y > Top.y - 1.5f || (hands - Top).magnitude > Length + .5f) return null;
            Vector3 at, along; Line.Fist(hands.y, out at, out along); d = new Vector2(at.x - p.x, at.z - p.z).magnitude; if (d > Reach || rig.Taken(HoldKind.Rope, Id)) return null;
            act = () => { body.Driver = new SwingDriver(this, rig, body); }; return "[E] Grab the rope";
        }

        internal void Tick(float dt)
        {
            Vector3? hold = null; var eye = Vector3.zero;
            foreach (var m in rig.crew)
            {
                if (!m.Body) continue; if (m.Own) eye = m.Body.position; var h = m.Holds; bool mine = h.Kind == HoldKind.Rope && h.Id == Id && m.Player.IsAlive;
                if (mine) { hold = RigDriver.Front(m.Body, .22f); RigDriver.Tail(Line.Sim, m.Body); }
                else if (new Vector2(m.Body.position.x - Top.x, m.Body.position.z - Top.z).sqrMagnitude < (Length + 1) * (Length + 1) && m.Body.position.y < Top.y) Line.Sim.Clear(m.Body.position, 1.85f, .38f);
            }
            grab = hold.HasValue ? Mathf.MoveTowards(grab, 1, dt * 5) : 0; Line.Tick(dt, eye, hold, grab); PutKnot();
        }
    }

    sealed class SwingDriver : RigDriver
    {
        readonly HangRope rope; readonly CaveRig rig; readonly ILocalBody body; Pendulum p; float air, held, pull; const float Walk = 4.6f, Crash = 6.4f;
        public SwingDriver(HangRope r, CaveRig g, ILocalBody b) { rope = r; rig = g; body = b; p.Speed = b.Velocity; p.Length = Mathf.Clamp(((b.Root.position + Vector3.up * HangRope.Hands) - r.Top).magnitude, 1.5f, r.Length + .5f); }
        // the hands stay this far above the end of the rope
        float Longest { get { return rope.Length - 1; } }
        public override Hold Hold { get { return new Hold(HoldKind.Rope, rope.Id); } }
        public override string Text { get { return "[E] Let go   [W] [S] Swing   [SPACE] Jump off"; } }

        public override bool Drive(in BodyInput input, float dt, out Vector3 leave)
        {
            leave = Vector3.zero; if (!rope) return false; Vector3 ahead, right; Flat(input.Look, out ahead, out right); var wish = ahead * input.Move.y + right * input.Move.x; var cc = body.Controller; int n = Steps(dt); float s = dt / n; held += dt;
            for (int i = 0; i < n; i++)
            {
                var hands = body.Root.position + Vector3.up * HangRope.Hands; bool ground = cc.isGrounded && p.Speed.y < .5f;
                if (ground)
                {
                    // on its feet with the rope in hand: a run-up, or the end of a swing
                    if (air > .4f) { leave = new Vector3(p.Speed.x, 0, p.Speed.z); return false; }
                    air = pull = 0; p.Length = Mathf.Clamp((hands - rope.Top).magnitude, 1.5f, rope.Length + .5f); var flat = Vector3.MoveTowards(new Vector3(p.Speed.x, 0, p.Speed.z), wish * Walk, 26 * s); p.Speed = flat; var to = hands + flat * s; var d = to - rope.Top;
                    if (d.magnitude > rope.Length + .3f && d.magnitude > (hands - rope.Top).magnitude) { p.Speed = Vector3.zero; flat = Vector3.zero; } cc.Move(flat * s + Vector3.down * Mathf.Max(.02f, flat.magnitude * s)); continue;
                }
                // the arms pull the body up a little, so the feet clear the far edge
                if (pull < .55f || p.Length > Longest) { float x = .5f * s; pull += x; p.Length = Mathf.Max(1.5f, p.Length - x); }
                air += s; var want = p.Move(hands, rope.Top, wish, s); var was = body.Root.position; cc.Move(want); float blow = p.Stopped(want, body.Root.position - was, s);
                if (blow > Crash) { rig.Trip(body, p.Speed * .5f - want.normalized * blow * .35f + Vector3.up); return false; }
            }
            if (input.JumpNow && held > .15f || drop) { leave = drop ? p.Speed : p.Speed * 1.05f + Vector3.up * (air > 0 ? 3.8f : 6); var d = (rope.Top - body.Root.position - Vector3.up * HangRope.Hands).normalized; FlightDriver.After(body, ref leave, new Vector2(d.x, d.z) * .7f); return false; } return true;
        }
    }

    // The rope down a shaft.
    public sealed class DownRope : MonoBehaviour
    {
        CaveRig rig; internal int Id; internal Vector3 Anchor, Rim, Bottom, In; internal float Depth; public RopeLine Line { get; private set; } float grab; const float Reach = 2.1f, Catch = 1.9f;

        internal void Setup(CaveRig r, int id, Vector3 anchor, Vector3 rim, Vector3 floor)
        {
            rig = r; Id = id; Anchor = anchor; Rim = rim; Bottom = floor; Depth = Mathf.Max(1, rim.y - floor.y); In = rim - anchor; In.y = 0; In = In.sqrMagnitude > 1e-4f ? In.normalized : Vector3.forward;
            var sim = new RopeSim(anchor, anchor, anchor.y - floor.y + .9f, false) { Floor = floor.y + .04f }; Line = new RopeLine(sim, .032f, transform); RigLook.Ring(transform, anchor);
        }
        void OnDestroy() { if (Line != null) Line.Free(); }
        // The rope, that many metres below the rim
        internal Vector3 Place(float at) { return new Vector3(Anchor.x, Rim.y - at, Anchor.z); }

        internal string Offer(ILocalBody body, Vector3 p, out Action act, out float d)
        {
            act = null; d = 99; float top = new Vector2(p.x - Rim.x, p.z - Rim.z).magnitude, low = new Vector2(p.x - Anchor.x, p.z - Anchor.z).magnitude;
            // jumped at it: the hands close on it at any height
            if (low < Catch && p.y > Bottom.y + .4f && p.y < Anchor.y - 1.7f && CaveRig.InAir(body)) { d = low; act = () => { body.Driver = new DescentDriver(this, rig, body, Mathf.Max(0, Rim.y - p.y), true); }; return "[E] Grab the rope"; }
            if (Mathf.Abs(p.y - Rim.y) < 1.4f && top < Reach) { d = top; act = () => { body.Driver = new DescentDriver(this, rig, body, 0); }; return "[E] Go down the rope"; }
            if (Mathf.Abs(p.y - Bottom.y) < 1.6f && low < Reach) { d = low; act = () => { body.Driver = new DescentDriver(this, rig, body, Mathf.Max(0, Rim.y - p.y)); }; return "[E] Climb the rope"; }
            return null;
        }

        internal void Tick(float dt)
        {
            Vector3? hold = null; float lowest = float.MaxValue; var eye = Vector3.zero;
            foreach (var m in rig.crew)
            {
                if (!m.Body) continue; if (m.Own) eye = m.Body.position; var h = m.Holds; var p = m.Body.position;
                // with several people on it the rope is tight down to the lowest one
                if (h.Kind == HoldKind.Descent && h.Id == Id && m.Player.IsAlive) { if (p.y < lowest) { lowest = p.y; hold = p + m.Body.forward * RigDriver.Climb + Vector3.up * .12f; if (hold.Value.y > Anchor.y - .1f) hold = new Vector3(hold.Value.x, Anchor.y - .1f, hold.Value.z); } }
                else if (new Vector2(p.x - Anchor.x, p.z - Anchor.z).sqrMagnitude < 4) Line.Sim.Clear(p, 1.85f, .36f);
            }
            grab = hold.HasValue ? Mathf.MoveTowards(grab, 1, dt * 4) : 0; Line.Tick(dt, eye, hold, grab);
        }
    }

    sealed class DescentDriver : RigDriver
    {
        readonly DownRope rope; readonly CaveRig rig; readonly ILocalBody body; Descent d; Vector3 sway, swing, side; float into, outward; const float Blend = .45f; readonly bool fromTop; bool hush;
        public DescentDriver(DownRope r, CaveRig g, ILocalBody b, float at, bool caught = false)
        {
            rope = r; rig = g; body = b; d.At = at; fromTop = at <= 0 && !caught; side = r.In;
            // whoever walks or jumps to the rope with W held does not climb straight back out: W counts once it was let go
            hush = fromTop || caught; if (!caught) return;
            // out of a jump: the body keeps its speed and swings on the rope, the hands brake the fall.
            var v = b.Velocity; var off = b.Root.position - r.Place(at); off.y = 0; side = -b.Root.forward; side.y = 0; side = side.sqrMagnitude > 1e-4f ? side.normalized : r.In;
            into = 1; sway = off - side * Climb; swing = Vector3.ClampMagnitude(new Vector3(v.x, 0, v.z) * .5f, 2.5f); d.Speed = Mathf.Clamp(-v.y * .7f, 0, Descent.Slide); caughtAt = sway.magnitude; above = Mathf.Max(0, b.Root.position.y - r.Rim.y);
        }
        float caughtAt, above;   // how far from its place on the rope the body still is, sideways and above the rim
        public override Hold Hold { get { return new Hold(HoldKind.Descent, rope.Id); } }
        public override string Text { get { return "[E] Let go   [W] Up   [S] Down   [SHIFT] Slide"; } }

        public override bool Drive(in BodyInput input, float dt, out Vector3 leave)
        {
            leave = Vector3.zero; if (!rope) return false; var cc = body.Controller; into = Mathf.MoveTowards(into, 1, dt / Blend); float climb = input.Move.y; if (hush && climb > .1f) climb = 0; else hush = false;
            bool out_ = outward > 0 || !(fromTop && into < 1) && d.At <= .02f && climb > .1f && rope.Rim.y - body.Root.position.y < .5f;
            if (out_)
            {
                // over the edge and onto the floor above
                outward += dt; var off = rope.Rim + Vector3.up * .08f - body.Root.position; var step = Vector3.ClampMagnitude(off, 3.6f * dt); if (off.y > .02f) step = Vector3.up * Mathf.Min(off.y, 3 * dt) + new Vector3(step.x, 0, step.z) * .25f; cc.Move(step);
                var left = rope.Rim - body.Root.position; left.y = 0; return left.magnitude > .15f && outward < 1.6f && !drop;
            }
            if (into >= 1) d.Tick(climb, input.Run, body.HandsFull ? .62f : 1, rope.Depth, dt);
            Vector3 ahead, right; Flat(input.Look, out ahead, out right); float k = Mathf.Lerp(9, 3.2f, Mathf.Clamp01(d.At / 8)); swing += (right * (input.Move.x * 2.2f) - sway * k - swing * 1.1f) * dt; caughtAt = Mathf.MoveTowards(caughtAt, 0, 3.5f * dt); above = Mathf.MoveTowards(above, 0, 3.5f * dt); sway = Vector3.ClampMagnitude(sway + swing * dt, Mathf.Max(.9f, caughtAt));
            // the body turns around the rope with the look, so the rope is always in front of it
            side = Vector3.RotateTowards(side, -ahead, 14 * dt, 0); var want = rope.Place(d.At) + Vector3.up * above + side * Climb + sway * Mathf.Max(Mathf.Clamp01(d.At / 2.5f), Mathf.Clamp01(caughtAt)); var move = want - body.Root.position; move = Vector3.ClampMagnitude(move, (into < 1 ? 4.5f : Descent.Slide + 2) * dt); int n = Steps(dt);
            for (int i = 0; i < n; i++) if ((cc.Move(move / n) & CollisionFlags.Sides) != 0) swing *= -.35f;
            float under = body.Root.position.y - rope.Bottom.y; bool ground = into >= 1 && d.Speed > .05f && (cc.isGrounded && under < 1.2f || d.At >= rope.Depth - .03f);
            if (ground) { if (d.Speed > Descent.Hurts) { body.Hurt(Mathf.RoundToInt((d.Speed - Descent.Hurts) * 6), false); rig.Trip(body, ahead * 2.5f + Vector3.down * 2); } return false; }
            // something stands in the way below: the body does not slip through it on the rope
            float lag = body.Root.position.y - want.y; if (into >= 1 && lag > .6f) { d.At = Mathf.Max(0, rope.Rim.y - body.Root.position.y); d.Speed = 0; }
            if (input.JumpNow && into >= 1 || drop) { leave = drop ? Vector3.down * Mathf.Max(0, d.Speed) : ahead * 3.2f + Vector3.up * 3.5f; FlightDriver.After(body, ref leave, Vector2.zero); return false; } return true;
        }
    }

    // Two ropes on posts. Soft: it bends away from a body and pushes it back. Running into it ends on the other side.
    public sealed class RopeRail : MonoBehaviour
    {
        struct Span { public Vector3 a, b; public RopeLine hi, lo; }
        CaveRig rig; readonly List<Span> spans = new List<Span>(); const float High = .98f, Low = .52f, Soft = .5f;

        internal void Setup(CaveRig r, IReadOnlyList<Vector3> p, bool posts)
        {
            rig = r; if (posts) RigLook.Posts(transform, p, High + .16f);
            for (int i = 1; i < p.Count; i++) { float l = (p[i] - p[i - 1]).magnitude; if (l < .3f) continue; spans.Add(new Span { a = p[i - 1], b = p[i], hi = One(p[i - 1], p[i], High, l), lo = One(p[i - 1], p[i], Low, l) }); }
        }
        RopeLine One(Vector3 a, Vector3 b, float h, float l) { return new RopeLine(new RopeSim(a + Vector3.up * h, b + Vector3.up * h, l * 1.035f + .03f, true, .25f), .021f, transform); }
        void OnDestroy() { foreach (var s in spans) { s.hi.Free(); s.lo.Free(); } }

        internal bool Meets(ILocalBody body, float dt, out Vector3 throwIt)
        {
            throwIt = Vector3.zero; var p = body.Root.position; foreach (var s in spans)
            {
                var d = s.b - s.a; float l = d.magnitude, t = Vector3.Dot(p - s.a, d) / (l * l); if (t < 0 || t > 1) continue; var q = s.a + d * t; if (p.y > q.y + High - .1f || p.y < q.y - 1.6f) continue; var off = p - q; off.y = 0; float m = off.magnitude; if (m > Soft || m < 1e-3f) continue; off /= m;
                var v = body.Velocity; v.y = 0; float into = -Vector3.Dot(v, off); if (into > 5.6f) { s.hi.Sim.Push(q + Vector3.up * High, 1.2f, v); throwIt = v * .8f + Vector3.up * 3.2f; return true; }
                if (body.Controller.enabled) body.Controller.Move(off * ((Soft - m) * Mathf.Min(1, dt * 13)));
            }
            return false;
        }
        internal void Tick(float dt)
        {
            var eye = Vector3.zero; foreach (var m in rig.crew) if (m.Own && m.Body) eye = m.Body.position;
            foreach (var s in spans)
            {
                var mid = (s.a + s.b) * .5f; float r = (s.b - s.a).magnitude * .5f + 1; foreach (var m in rig.crew) if (m.Body && (m.Body.position - mid).sqrMagnitude < r * r) { s.hi.Sim.Clear(m.Body.position, 1.85f, .36f); s.lo.Sim.Clear(m.Body.position, 1.85f, .36f); }
                s.hi.Tick(dt, eye, null, 0); s.lo.Tick(dt, eye, null, 0);
            }
        }
    }
}
