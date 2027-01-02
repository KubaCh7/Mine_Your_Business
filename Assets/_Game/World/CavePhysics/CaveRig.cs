using System;
using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    // Things of a cave that move with the players: ropes, descents, rails and the ore cart, railings, water.
    // The generator calls the methods below while it builds, on every machine in the same order: the order gives each
    // thing its number on the network. Everything goes away with the cave (Open names the object it hangs under).
    [DefaultExecutionOrder(-5)]   // after the floors that carry players, before the body moves (PlayerMovement, 0)
    public sealed class CaveRig : MonoBehaviour
    {
        static CaveRig on;
        internal static CaveRig On { get { return on; } }

        internal readonly List<HangRope> ropes = new List<HangRope>();
        internal readonly List<DownRope> downs = new List<DownRope>();
        internal readonly List<OreCart> carts = new List<OreCart>();
        internal readonly List<RopeRail> rails = new List<RopeRail>();
        internal readonly List<RailWreck> wrecks = new List<RailWreck>(); readonly Dictionary<int, Rest> rests = new Dictionary<int, Rest>();
        struct Rest { public Vector3 at; public Quaternion turn; public bool off; }
        internal readonly List<WaterBody> waters = new List<WaterBody>();
        internal readonly RigNet net = new RigNet();
        internal readonly Splashes splashes = new Splashes();
        internal int Stamp { get; private set; }

        // ---------- for the generator ----------

        // First call of a cave. seed: tells the machines of a game apart that still show another cave.
        public static CaveRig Open(Transform root, int seed)
        {
            var o = new GameObject("Cave rig"); if (root) o.transform.SetParent(root, false); on = o.AddComponent<CaveRig>(); on.Stamp = seed; return on;
        }
        static CaveRig Ready(Transform parent) { return on ? on : Open(parent, 0); }

        // Rails over the floor points, about one metre apart. draw: false when the caller puts its own rails there.
        public static TrackPath Track(IReadOnlyList<Vector3> points, bool closed = false, Transform parent = null, bool draw = true)
        {
            var r = Ready(parent); var t = new TrackPath(points, closed); if (draw) RigLook.Rails(t, parent ? parent : r.transform); return t;
        }
        // One cart on those rails, that many metres from their start.
        public static OreCart Cart(TrackPath track, float distance)
        {
            var r = Ready(null); var o = new GameObject("Ore cart"); o.transform.SetParent(r.transform, false); var c = o.AddComponent<OreCart>(); c.Setup(r, r.carts.Count, track, distance); r.carts.Add(c); return c;
        }
        // What is left of a runaway cart, on those rails. key: the same number on every machine, no two alike in one cave.
        public static RailWreck Wreck(TrackPath track, int key, Vector3 at, Quaternion turn)
        {
            var r = Ready(null); var o = new GameObject("Wrecked cart"); o.transform.SetParent(r.transform, false); var w = o.AddComponent<RailWreck>(); w.Setup(r, track, key, at, turn); r.wrecks.Add(w);
            Rest x; if (RigNet.Host) r.net.Wreck(w, at, turn); else if (r.rests.TryGetValue(key, out x)) r.Heard(key, x.off, x.at, x.turn); return w;
        }
        // The host says where a wreck lies. This machine may not have it yet: its own cart is still rolling.
        internal void Heard(int key, bool off, Vector3 at, Quaternion turn)
        {
            rests[key] = new Rest { at = at, turn = turn, off = off }; foreach (var w in wrecks) if (w && w.Key == key) { if (off) w.Shove(at, turn); else w.Lay(at, turn); }
        }
        public static RailWreck LastWreck { get { return on && on.wrecks.Count > 0 ? on.wrecks[on.wrecks.Count - 1] : null; } }
        // A way down a shaft. anchor: where the rope is tied, above the shaft. rim: where one stands before going down.
        // floor: the bottom, under the anchor.
        public static DownRope Descent(Vector3 anchor, Vector3 rim, Vector3 floor, Transform parent = null)
        {
            var r = Ready(parent); var o = new GameObject("Descent"); o.transform.SetParent(parent ? parent : r.transform, false); var d = o.AddComponent<DownRope>(); d.Setup(r, r.downs.Count, anchor, rim, floor); r.downs.Add(d); return d;
        }
        // A rope to swing on. Its lower end must hang free.
        public static HangRope HangingRope(Vector3 top, float length, Transform parent = null)
        {
            var r = Ready(parent); var o = new GameObject("Hanging rope"); o.transform.SetParent(parent ? parent : r.transform, false); var h = o.AddComponent<HangRope>(); h.Setup(r, r.ropes.Count, top, length); r.ropes.Add(h); return h;
        }
        // Posts on those floor points with two ropes between them. It gives way, pushes back, and trips whoever runs into it.
        public static RopeRail Railing(IReadOnlyList<Vector3> points, Transform parent = null, bool posts = true)
        {
            var r = Ready(parent); var o = new GameObject("Rope railing"); o.transform.SetParent(parent ? parent : r.transform, false); var a = o.AddComponent<RopeRail>(); a.Setup(r, points, posts); r.rails.Add(a); return a;
        }
        // Water in a box of the cave: rock hides what sticks out. surfaceY: its level, current: metres per second.
        public static WaterBody Water(Bounds bounds, float surfaceY, Vector3 current = default(Vector3), Transform parent = null, bool draw = true)
        {
            var r = Ready(parent); var o = new GameObject("Water"); o.transform.SetParent(parent ? parent : r.transform, false); var w = o.AddComponent<WaterBody>(); w.Setup(bounds, surfaceY, current, null, draw); r.waters.Add(w); return w;
        }
        // The same for water that flows differently in every place. flow must not depend on the time.
        public static WaterBody Water(Bounds bounds, float surfaceY, Func<Vector3, Vector3> flow, Transform parent = null, bool draw = true)
        {
            var r = Ready(parent); var o = new GameObject("Water"); o.transform.SetParent(parent ? parent : r.transform, false); var w = o.AddComponent<WaterBody>(); w.Setup(bounds, surfaceY, Vector3.zero, flow, draw); r.waters.Add(w); return w;
        }

        // ---------- for the world ----------

        // The surface above or below a point. common: the one level the whole cave shares, -999 for none.
        public static float WaterAt(Vector3 p, float common)
        {
            var w = BodyAt(p); return w ? w.Surface(p) : common > -900 ? common + WaterSim.Wave(p.x, p.z, Time.time) : common;
        }
        internal static WaterBody BodyAt(Vector3 p)
        {
            if (!on) return null; WaterBody best = null; foreach (var w in on.waters) if (w && w.Holds(p) && (!best || w.Level > best.Level)) best = w; return best;
        }

        // The cart somebody looks into takes what the hand lets go. at, speed: where and how fast it starts there.
        public static bool IntoCart(Vector3 eyes, Vector3 look, Vector3 hand, float radius, out Vector3 at, out Vector3 speed)
        {
            at = speed = Vector3.zero; if (on) foreach (var c in on.carts) if (c && c.Takes(eyes, look, hand, radius, out at, out speed)) return true; return false;
        }

        // What E does here. The first answer wins.
        public static string Hint(Vector3 p, out Action act)
        {
            act = null; var body = GameServices.LocalBody; if (!on || body == null || body.Down) return null;
            if (body.Driver is RigDriver now) return now.Hint(out act);
            if (body.Driver is Swimmer || body.HeavyLoad) return null;
            string best = null; float near = float.MaxValue; Action go = null;
            foreach (var w in on.wrecks) if (w) Pick(w.Offer(p, out var a, out float d), a, d, ref best, ref go, ref near);
            foreach (var c in on.carts) Pick(c.Offer(body, p, out var a, out float d), a, d, ref best, ref go, ref near);
            foreach (var r in on.ropes) Pick(r.Offer(body, p, out var a, out float d), a, d, ref best, ref go, ref near);
            foreach (var r in on.downs) Pick(r.Offer(body, p, out var a, out float d), a, d, ref best, ref go, ref near);
            act = go; return best;
        }
        static void Pick(string text, Action a, float d, ref string best, ref Action go, ref float near) { if (text == null || d >= near) return; best = text; go = a; near = d; }

        // ---------- everybody in the cave ----------

        internal sealed class Miner
        {
            public Transform Body; public IHolder Holder; public IPlayer Player; public bool Own, Down, Fell; public Vector3 At, Speed; public float Wet, RippleAt;
            public Hold Holds { get { return Holder != null ? Holder.Holding : default(Hold); } }
        }
        internal readonly List<Miner> crew = new List<Miner>(); readonly Swimmer swimmer = new Swimmer(); IBodyDriver last; Breath breath; float tripped;

        void Awake() { gameObject.AddComponent<RigLate>().rig = this; Shader.SetGlobalFloat("_CaveWaveT", Time.time); }
        void OnDestroy()
        {
            net.Close(); splashes.Clear(); var b = GameServices.LocalBody; if (b != null && b.Root) { b.Driver = null; b.Air = 1; } if (on == this) on = null;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .1f); Shader.SetGlobalFloat("_CaveWaveT", Time.time); if (dt <= 0) return;
            net.Tick(this); Count(dt); foreach (var c in carts) c.Tick(dt); foreach (var w in wrecks) if (w) w.Tick(); Wade(dt); Own(dt);
        }

        // Ropes follow the bodies, so they move after them.
        internal void Late(float dt)
        {
            foreach (var m in crew) if (m.Body && !m.Own) Seat(m);
            foreach (var c in carts) c.PinLoad();
            foreach (var r in ropes) r.Tick(dt); foreach (var r in downs) r.Tick(dt); foreach (var r in rails) r.Tick(dt); splashes.Send();
        }

        void Count(float dt)
        {
            var all = PlayerRegistry.All; crew.RemoveAll(m => !m.Body); var own = GameServices.LocalBody;
            foreach (var p in all)
            {
                if (!p.Body) continue; Miner m = null; foreach (var x in crew) if (x.Body == p.Body) { m = x; break; }
                if (m == null) { m = new Miner { Body = p.Body, Player = p, Holder = p.Body.GetComponent<IHolder>(), At = p.Body.position }; crew.Add(m); }
                bool down = m.Holder != null && m.Holder.Down; m.Fell = down && !m.Down; m.Down = down;
                m.Own = own != null && own.Root == p.Body; var at = p.Body.position; var step = at - m.At; m.At = at;
                m.Speed = step.sqrMagnitude > 9 ? Vector3.zero : Vector3.Lerp(m.Speed, step / dt, 1 - Mathf.Exp(-14 * dt));
            }
        }

        // The other machines get a body's place a moment late. On the cart that would tear it off, so it is put on this machine's cart.
        void Seat(Miner m)
        {
            var h = m.Holds; if (h.Kind != HoldKind.CartRide && h.Kind != HoldKind.CartPush || h.Id >= carts.Count || !m.Player.IsAlive) return; var c = carts[h.Id];
            m.Body.position = h.Kind == HoldKind.CartRide ? c.SeatAt : c.StandAt(h.Far, c.SideOf(m.Body.position), m.Body.position.y);
        }

        internal bool Taken(HoldKind kind, int id) { foreach (var m in crew) if (!m.Own && m.Holds.Kind == kind && m.Holds.Id == id && m.Player.IsAlive) return true; return false; }

        // Rings on the water and a splash for whoever goes in, on every machine by itself.
        void Wade(float dt)
        {
            foreach (var m in crew)
            {
                if (!m.Body || !m.Player.IsAlive) continue; var w = BodyAt(m.At); float level = w ? w.Surface(m.At) : GameServices.World != null ? GameServices.World.WaterAt(m.At) : -999;
                float wet = level - m.At.y; bool now = wet > .15f && wet < 2.4f; float v = m.Speed.magnitude;
                if (wet > .3f && m.Wet <= .3f && m.Speed.y < -2.5f) splashes.Hit(new Vector3(m.At.x, level, m.At.z), Mathf.Clamp01(-m.Speed.y / 12));
                else if (now && v > .8f && Time.time > m.RippleAt) { m.RippleAt = Time.time + .3f; splashes.Ring(new Vector3(m.At.x, level, m.At.z), Mathf.Clamp(v * .12f, .1f, .5f)); }
                m.Wet = wet;
            }
        }

        // ---------- the local player ----------

        void Own(float dt)
        {
            var body = GameServices.LocalBody; if (body == null || !body.Root) return; var world = GameServices.World; if (world == null) return;
            // teleported, thrown off or dead: the cart must know that nobody sits in it any more
            if (!ReferenceEquals(last, body.Driver)) { var ride = last as RideDriver; if (ride != null) ride.Left(); last = body.Driver; }
            var p = body.Root.position; bool alive = true; foreach (var m in crew) if (m.Own) alive = m.Player.IsAlive;
            float eyes = body.Eyes ? body.Eyes.transform.position.y : p.y + 1.6f; bool under = alive && world.WaterAt(p) > eyes + .04f;
            int hurt = breath.Tick(under, dt); body.Air = alive ? breath.Left : 1; if (!alive) breath = default(Breath); if (hurt > 0) body.Hurt(hurt, true);
            if (!alive || body.Down) return;
            if (body.Driver == null && world.WaterAt(p) - p.y > Swim.In) { swimmer.Begin(body); body.Driver = swimmer; }
            Reach(body, p);
            if (Time.time < tripped) return;
            foreach (var m in crew)
            {
                // somebody swings or slides into this player
                if (m.Own || !m.Body || !m.Player.IsAlive) continue; var k = m.Holds.Kind; if (k != HoldKind.Rope && k != HoldKind.Descent) continue; var d = p - m.At;
                bool hit = new Vector2(d.x, d.z).magnitude < .75f && Mathf.Abs(d.y) < 1.5f && m.Speed.magnitude > (k == HoldKind.Rope ? 4.2f : 5.2f) && Vector3.Dot(m.Speed, d) > 0;
                if (hit) { Trip(body, m.Speed * .85f + Vector3.up * (k == HoldKind.Rope ? 2.2f : 0)); return; }
            }
            foreach (var c in carts) if (c.Meets(body, dt, out var push)) { Trip(body, push); return; }
            if (body.Driver == null) foreach (var r in rails) if (r.Meets(body, dt, out var over)) { Trip(body, over); return; }
        }
        // In the air E may be pressed too early: while it is held, the hands close on the first rope that comes past.
        bool reaching; float busy = -9, nearest;
        void Reach(ILocalBody body, Vector3 p)
        {
            bool free = body.Driver == null || body.Driver is FlightDriver; if (!free) { busy = Time.time; reaching = false; return; }
            // the press that let go of a rope does not take it again
            if (Inp.Use && Time.time > busy + .25f) { reaching = true; nearest = float.MaxValue; }
            if (!Inp.Using || body.InputLocked || body.HeavyLoad) reaching = false; if (!reaching || !InAir(body)) return;
            string text = null; Action go = null; float d = float.MaxValue;
            foreach (var r in ropes) Pick(r.Offer(body, p, out var a, out float far), a, far, ref text, ref go, ref d);
            foreach (var r in downs) Pick(r.Offer(body, p, out var a, out float far), a, far, ref text, ref go, ref d);
            // not at arm's length already, but when it is close or begins to slip away
            if (go == null) { nearest = float.MaxValue; return; } if (d > 1.1f && d <= nearest) { nearest = d; return; } reaching = false; go();
        }
        // Jumping or falling, with nothing to stand on just below
        internal static bool InAir(ILocalBody body) { return !(body.Driver is RigDriver) && !body.Controller.isGrounded && !Physics.Raycast(body.Root.position + Vector3.up * .1f, Vector3.down, .45f, MinerBody.Solid, QueryTriggerInteraction.Ignore); }
        // A springy cap or a geyser throws the local player up. It sways on the way and lands on its feet; the landing hurts nobody.
        public static void Bounce(ILocalBody body, float up)
        {
            if (body == null || !body.Root || body.Down || body.Driver != null && !(body.Driver is FlightDriver)) return; var v = body.Velocity; v.y = up; body.Driver = new FlightDriver(body, v, UnityEngine.Random.insideUnitCircle * .06f, UnityEngine.Random.insideUnitCircle * .25f, true);
        }
        internal void Trip(ILocalBody body, Vector3 speed) { tripped = Time.time + 1.2f; body.Tumble(speed); }

        // ---------- hands, for the third person body ----------

        // The rope of a shaft at that height: where it is and which way it goes up.
        public static bool Line(Hold h, float y, out Vector3 at, out Vector3 along)
        {
            at = along = Vector3.up; return on && h.Kind == HoldKind.Descent && h.Id < on.downs.Count && on.downs[h.Id].Line.Fist(y, out at, out along);
        }

        // Where a hand belongs that holds a thing of this cave. side 0 = right. axis: along the bar or rope in the fist.
        public static bool Grip(Transform body, Hold h, int side, out Vector3 palm, out Vector3 axis)
        {
            palm = axis = Vector3.up; if (!on || !body) return false; float e = side == 0 ? 1 : -1;
            switch (h.Kind)
            {
                case HoldKind.Rope: if (h.Id >= on.ropes.Count) return false; if (!on.ropes[h.Id].Line.Fist(body.position.y + (side == 0 ? RigDriver.Fists : RigDriver.Fists - .18f), out palm, out axis)) return false; axis *= -e; return true;
                case HoldKind.CartPush: if (h.Id >= on.carts.Count) return false; on.carts[h.Id].Bar(h.Far, body, e, out palm, out axis); return true;
                case HoldKind.CartRide: { if (h.Id >= on.carts.Count) return false; var c = on.carts[h.Id].transform; palm = c.TransformPoint(new Vector3(e * OreCart.Wide * .5f, OreCart.Rim, .1f)); axis = c.forward * -e; return true; }
            }
            return false;
        }
    }

    // The second half of a frame: after NetworkTransform has placed the bodies, before their poses are drawn.
    [DefaultExecutionOrder(-58)]
    sealed class RigLate : MonoBehaviour { public CaveRig rig; void LateUpdate() { if (rig) rig.Late(Mathf.Min(Time.deltaTime, .1f)); } }

    // A driver that E can let go of.
    abstract class RigDriver : IBodyDriver
    {
        public abstract bool Drive(in BodyInput input, float dt, out Vector3 leave);
        public abstract Hold Hold { get; }
        public virtual bool Crouched { get { return false; } }
        public virtual bool HandsBusy { get { return true; } }
        // Where a body holds a rope: above its head, because it hangs there limp by its hands.
        internal const float Ahead = .06f, Fists = 1.95f;
        // Whoever climbs has the rope this far in front of the chest.
        internal const float Climb = .33f;
        // The rope is straight down to just under the lower fist. From there the tail hangs in front of the body.
        internal static Vector3 Front(Transform b, float under) { return b.position + b.forward * Ahead + Vector3.up * (Fists - under); }
        internal static void Tail(RopeSim sim, Transform b) { sim.Clear(b.position - b.forward * .1f, 1.5f, .34f); }
        protected bool drop;
        public abstract string Text { get; }
        // The press that caught a rope in the air comes here in the same frame. It does not let go of it.
        readonly int since = Time.frameCount;
        public string Hint(out Action act) { act = () => { if (Time.frameCount > since) drop = true; }; return Text; }
        // In small steps, so a slow frame does not carry the body through a wall
        protected static int Steps(float dt) { return Mathf.Clamp(Mathf.CeilToInt(dt * 90), 1, 12); }
        protected static void Flat(Quaternion look, out Vector3 ahead, out Vector3 right) { right = look * Vector3.right; right.y = 0; right = right.sqrMagnitude > 1e-4f ? right.normalized : Vector3.right; ahead = Vector3.Cross(right, Vector3.up); }
    }
}
