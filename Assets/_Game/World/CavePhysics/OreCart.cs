using System;
using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace CaveTest
{
    // The ore cart. The host moves it along the rails from what the players at its handles hold; the others follow what
    // it reports. While it rolls, what lies in it is pinned to every machine's own cart (as CargoKeeper does with the
    // train), and once it stands those things are loose again and can be picked up.
    public sealed class OreCart : MonoBehaviour
    {
        public const float Wide = 1.12f, Long = 1.64f, Rim = 1.14f, Deck = .52f; const float Stand = 1.44f, Axle = .36f, Wheel = .17f, Hit = 3, TipTime = 1.7f, Out = .6f;
        const float Walk = 2.7f, Run = 4.1f, Seat = Deck + .06f, Kick = 1.1f;   // Kick: how fast a rider gets it going alone, with one foot

        internal struct Pin { public ulong id; public Vector3 at; public Quaternion turn; }
        sealed class Load { public NetworkObject thing; public Rigidbody body; public ICargo cargo; public ILoose loose; public Vector3 at; public Quaternion turn; public bool Carried { get { return cargo != null && cargo.IsCarried || loose != null && loose.IsCarried; } } }

        internal int Id; internal CartSim Sim { get; private set; } CaveRig rig; Transform tub; Transform[] axles; Collider[] walls; readonly List<Load> load = new List<Load>(); readonly List<ulong> gone = new List<ulong>();
        float lookAt, sendAt, stood, goalS, goalV, heardAt = -9, tipAt = -9; int tipSide, blows; bool tipped, rolling; Vector3 ahead = Vector3.forward;
        internal bool Moving { get { return Mathf.Abs(Sim.V) > .02f; } }
        internal int Cargo { get; private set; }
        internal bool Tipping { get { return Time.time - tipAt < TipTime; } }
        internal event Action<float> Crashed;

        internal void Setup(CaveRig r, int id, TrackPath track, float distance)
        {
            rig = r; Id = id; Sim = new CartSim(track, distance); goalS = Sim.S; var rb = gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None;
            tub = new GameObject("Tub").transform; tub.SetParent(transform, false);
            // the handle of the model is at +z: turned round, so it points back to the station. Collision stands still while the tub tips.
            var back = Quaternion.Euler(0, 180, 0); var body = CaveModels.Put("rv_cart_body", Vector3.zero, back, Vector3.one, tub, false); body.layer = 0; var solid = new GameObject("Walls"); solid.transform.SetParent(transform, false); solid.transform.localRotation = back; CaveModels.Collide(solid, CaveModels.Get("rv_cart_body")); walls = solid.GetComponentsInChildren<Collider>();
            axles = new Transform[2]; for (int i = 0; i < 2; i++) { var a = new GameObject("Axle").transform; a.SetParent(transform, false); a.localPosition = new Vector3(0, Wheel, i == 0 ? Axle : -Axle); axles[i] = a; CaveModels.Put("rv_cart_wheels", Vector3.zero, Quaternion.identity, Vector3.one, a, false).layer = 0; }
            Place();
        }

        // Both axles stand on the rails, so it follows curves and slopes
        void Place()
        {
            var t = Sim.Track; ahead = t.Along(Sim.S, Axle); transform.SetPositionAndRotation(t.At(Sim.S) + Vector3.up * RigLook.RailTop, Quaternion.LookRotation(ahead, Vector3.up));
        }
        void OnDestroy() { Unpin(); }

        // ---------- places ----------
        internal Vector3 SeatAt { get { return transform.TransformPoint(new Vector3(0, Seat, -.1f)); } }
        internal float SideOf(Vector3 p) { return Mathf.Clamp(transform.InverseTransformPoint(p).x, -.42f, .42f); }
        internal Vector3 StandAt(bool far, float side, float y) { var p = transform.TransformPoint(new Vector3(side, 0, far ? Stand : -Stand)); p.y = Mathf.Lerp(p.y - RigLook.RailTop, y, Mathf.Abs(p.y - y) < .7f ? 1 : 0); return p; }
        internal void Bar(bool far, Transform body, float e, out Vector3 palm, out Vector3 axis)
        {
            float z = far ? 1 : -1; palm = transform.TransformPoint(new Vector3(SideOf(body.position) * .4f - z * e * .21f, far ? Rim + .03f : 1.2f, far ? Long * .5f : -.98f)); axis = transform.right * -z;
        }
        internal bool Inside(Vector3 p) { var q = transform.InverseTransformPoint(p); return Mathf.Abs(q.x) < Wide * .5f && Mathf.Abs(q.z) < Long * .5f && q.y > Deck - .15f && q.y < Rim + .5f; }

        // ---------- every frame ----------
        internal void Tick(float dt)
        {
            bool host = RigNet.Host;
            if (host) Drive(dt);
            else
            {
                float age = Mathf.Min(Time.time - heardAt, .4f), to = goalS + goalV * age, gap = to - Sim.S; var t = Sim.Track; if (t.Closed) gap = Mathf.Repeat(gap + t.Length * .5f, t.Length) - t.Length * .5f;
                if (Mathf.Abs(gap) > 4) Sim.S = to; else Sim.S += goalV * dt + gap * (1 - Mathf.Exp(-9 * dt)); Sim.V = Mathf.Lerp(Sim.V, goalV, 1 - Mathf.Exp(-14 * dt)); if (goalV == 0 && Mathf.Abs(gap) < .004f) { Sim.S = to; Sim.V = 0; }
                Sim.S = t.Closed ? t.Wrap(Sim.S) : Mathf.Clamp(Sim.S, Sim.First, Mathf.Max(Sim.First, Sim.Last));
            }
            var was = transform.position; Place(); foreach (var a in axles) a.Rotate(Vector3.Dot(transform.position - was, ahead) / Wheel * Mathf.Rad2Deg, 0, 0, Space.Self);
            float tip = Time.time - tipAt; tub.localRotation = Quaternion.identity; tub.localPosition = Vector3.zero;
            if (tip < TipTime) { float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(tip / .5f)) * Mathf.SmoothStep(1, 0, Mathf.Clamp01((tip - .95f) / .7f)); var pivot = new Vector3(tipSide * Wide * .42f, Deck - .06f, 0); var q = Quaternion.Euler(0, 0, -tipSide * 64 * k); tub.localRotation = q; tub.localPosition = pivot - q * pivot; }
            if (host && !tipped && tip > .42f && tip < TipTime) Empty();
        }

        void Drive(float dt)
        {
            int hands = 0, push = 0, riders = 0; float want = 0; foreach (var m in rig.crew)
            {
                var h = m.Holds; if (h.Id != Id || !m.Body || !m.Player.IsAlive) continue; if (h.Kind == HoldKind.CartRide) { riders++; if (h.Push != 0 && (Sim.V * h.Push < 0 || Mathf.Abs(Sim.V) < Kick)) { hands++; push++; want += h.Push * Kick; } } if (h.Kind != HoldKind.CartPush) continue; hands++; if (h.Push != 0) { push++; want += h.Push * (h.Fast ? Run : Walk); }
            }
            if (Tipping) { hands = 1; push = 0; }
            bool was = Moving; float kg = 0; foreach (var l in load) if (l.cargo != null) kg += l.cargo.WeightKg; else kg += 3; Sim.Load = kg + riders * 80;
            int n = Mathf.Clamp(Mathf.CeilToInt(dt * 60), 1, 8); for (int i = 0; i < n; i++) Sim.Tick(hands, push, want, dt / n);
            if (Sim.Blows != blows) { blows = Sim.Blows; Blow(Sim.Blow); Send(true); }
            if (Moving) { stood = 0; if (!rolling || Time.time > lookAt) { Look(); Grab(); } rolling = true; }
            else { stood += dt; if (rolling && stood > .25f) { rolling = false; Unpin(); rig.net.Pins(this, null); } else if (!rolling && Time.time > lookAt) Look(); }
            if (was && !Moving) Send(true); else if (Time.time > sendAt) Send(false);
        }
        void Send(bool sure) { sendAt = Time.time + (Moving ? .07f : 1); rig.net.Cart(this, sure || !Moving); }
        void Blow(float v) { if (Mathf.Abs(v) > 1.2f) GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.ItemDrop, Position = transform.position, Radius = Mathf.Lerp(8, 22, Mathf.Abs(v) / 5.5f), SourceClientId = 0 }); Crash(v); }
        void Crash(float v) { var c = Crashed; if (c != null) c(v); }

        // Host: something heavy hit it (another cart). It rolls off along its rails and throws out whoever sits in it; hit from the
        // side it tips over with what is in it.
        public void Struck(Vector3 velocity)
        {
            if (!RigNet.Host || Sim == null) return; velocity.y = 0; float v = Mathf.Clamp(Vector3.Dot(velocity, ahead) * .85f, -6, 6), across = Vector3.Dot(velocity, transform.right);
            Sim.Braked = false; Sim.Blow = Mathf.Abs(v) > 1 ? v : 1; Sim.Blows++; if (Mathf.Abs(v) > .3f) Sim.V = v; else if (!Moving && Mathf.Abs(across) > 1.5f) AskTip(across > 0 ? 1 : -1);
        }

        // What the host says
        internal void Heard(float s, float v, int bumps, float blow, int cargo)
        {
            bool first = heardAt < 0; goalS = s; goalV = v; heardAt = Time.time; Cargo = cargo; if (first) { Sim.S = s; blows = bumps; } if (bumps != blows) { blows = bumps; Crash(blow); }
        }
        internal int Bumps { get { return Sim.Blows; } }

        // ---------- the load ----------
        void Look()
        {
            lookAt = Time.time + .3f; var nm = NetworkManager.Singleton; if (!nm || !nm.IsListening || nm.SpawnManager == null) return;
            // taken out and dropped beside it while it rolls: no longer its load, and the others have to hear that too
            int out_ = load.RemoveAll(l => !l.thing || !l.thing.IsSpawned || l.Carried || (!rolling || !l.body.isKinematic) && !Inside(l.thing.transform.position)); if (out_ > 0 && rolling) rig.net.Pins(this, List());
            foreach (var o in nm.SpawnManager.SpawnedObjectsList)
            {
                if (!o || o.IsPlayerObject || !Inside(o.transform.position)) continue; bool have = false; foreach (var l in load) if (l.thing == o) { have = true; break; } if (have) continue;
                var c = o.GetComponent<ICargo>(); var e = o.GetComponent<ILoose>(); var b = o.GetComponent<Rigidbody>(); if (c == null && e == null || !b) continue;
                // somebody else holds it still: a thing of the lobby, which has the same coordinates as the cave
                if (b.isKinematic) continue; var x = new Load { thing = o, cargo = c, loose = e, body = b }; if (!x.Carried) load.Add(x);
            }
            Cargo = load.Count;
        }
        void Grab()
        {
            bool news = false; foreach (var l in load) if (!l.body.isKinematic) { l.body.linearVelocity = l.body.angularVelocity = Vector3.zero; l.body.isKinematic = true; l.at = transform.InverseTransformPoint(l.thing.transform.position); l.turn = Quaternion.Inverse(transform.rotation) * l.thing.transform.rotation; news = true; }
            if (news) rig.net.Pins(this, List());
        }
        internal List<Pin> List() { var r = new List<Pin>(); foreach (var l in load) if (l.thing && l.body.isKinematic) r.Add(new Pin { id = l.thing.NetworkObjectId, at = l.at, turn = l.turn }); return r; }
        internal bool Rolling { get { return rolling; } }
        void Unpin() { if (!RigNet.Host) { pins.Clear(); return; } foreach (var l in load) if (l.thing && l.thing.IsSpawned && !l.Carried && l.body && l.body.isKinematic) { l.body.isKinematic = false; l.body.linearVelocity = l.body.angularVelocity = Vector3.zero; l.body.WakeUp(); } }

        List<Pin> pins = new List<Pin>();
        internal void Pinned(List<Pin> p) { pins = p; }
        internal void PinLoad()
        {
            if (RigNet.Host) { if (rolling) foreach (var l in load) if (l.thing && l.thing.IsSpawned && !l.Carried && l.body.isKinematic) l.thing.transform.SetPositionAndRotation(transform.TransformPoint(l.at), transform.rotation * l.turn); return; }
            if (pins.Count == 0) return; var nm = NetworkManager.Singleton; if (!nm || nm.SpawnManager == null) return;
            foreach (var p in pins) { NetworkObject o; if (!nm.SpawnManager.SpawnedObjects.TryGetValue(p.id, out o) || !o) continue; var c = o.GetComponent<ICargo>(); var e = o.GetComponent<ILoose>(); if (c != null && c.IsCarried || e != null && e.IsCarried) continue; o.transform.SetPositionAndRotation(transform.TransformPoint(p.at), transform.rotation * p.turn); }
        }

        // Host: somebody asked to tip it
        internal void AskTip(int side)
        {
            if (Tipping || Moving) return; Look(); if (load.Count == 0) return; side = side < 0 ? -1 : 1; if (Blocked(side)) { side = -side; if (Blocked(side)) return; } Tip(side); rig.net.Tip(this, side);
        }
        bool Blocked(int side) { return Physics.Raycast(transform.TransformPoint(new Vector3(side * Wide * .55f, Rim, 0)), transform.right * side, Out + .75f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore); }
        internal void Tip(int side) { tipSide = side; tipAt = Time.time; tipped = false; }
        // Set down beside the rails, a hand above the floor: a load of gems must not break when it is tipped out.
        void Empty()
        {
            tipped = true; Look(); int i = 0; foreach (var l in load)
            {
                if (l.Carried || !l.thing.IsSpawned) continue; int row = i / 4, col = i % 4; var at = transform.TransformPoint(new Vector3(tipSide * (Wide * .5f + .32f + .3f * (row % 2)), .7f, (col - 1.5f) * .38f)); RaycastHit h; float r = Size(l.thing); if (Physics.Raycast(at, Vector3.down, out h, 2.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) at.y = h.point.y + r + .06f; at.y += (row / 2) * .3f; i++;
                if (l.cargo != null) l.cargo.ServerTeleport(at); else { l.body.position = at; l.thing.transform.position = at; l.body.WakeUp(); }
            }
            load.Clear(); Cargo = 0; Send(true);
        }
        static float Size(NetworkObject o) { float r = .1f; foreach (var c in o.GetComponentsInChildren<Collider>()) if (c.enabled && !c.isTrigger) r = Mathf.Max(r, o.transform.position.y - c.bounds.min.y); return Mathf.Min(r, .6f); }

        // ---------- the local player ----------
        internal string Offer(ILocalBody body, Vector3 p, out Action act, out float d)
        {
            act = null; d = 99; var q = transform.InverseTransformPoint(p); if (Mathf.Abs(q.y) > 1.3f || Tipping) return null; float ends = Mathf.Abs(q.z) - Long * .5f, sides = Mathf.Abs(q.x) - Wide * .5f;
            if (ends > 0 && ends < 1.3f && sides < .45f) { d = ends; bool far = q.z > 0; act = () => { body.Driver = new PushDriver(this, rig, body, far); }; return "[E] Hold the cart"; }
            if (sides > 0 && sides < 1.1f && ends < .25f && Mathf.Abs(Sim.V) < 2.2f)
            {
                d = sides + .3f; int side = q.x > 0 ? 1 : -1; if (Cargo > 0 && !Moving) { act = () => { rig.net.AskTip(this, side); }; return "[E] Tip out the ore"; }
                if (!body.HandsFull && !rig.Taken(HoldKind.CartRide, Id)) { act = () => { body.Driver = new RideDriver(this, rig, body); }; return "[E] Climb in"; }
            }
            return null;
        }
        // The rolling cart reaches the player: slowly it shoves, fast it bowls over.
        internal bool Meets(ILocalBody body, float dt, out Vector3 push)
        {
            push = Vector3.zero; if (!Moving || body.Driver is PushDriver || body.Driver is RideDriver) return false; var q = transform.InverseTransformPoint(body.Root.position); float s = Mathf.Sign(Sim.V), front = q.z * s;
            if (q.y < -1.2f || q.y > Rim - .15f || Mathf.Abs(q.x) > Wide * .5f + .3f || front < 0 || front > Long * .5f + .42f) return false; float v = Mathf.Abs(Sim.V);
            if (v > Hit) { push = ahead * (Sim.V * 1.15f) + transform.right * (Mathf.Sign(q.x) * 1.6f) + Vector3.up * 3; return true; }
            if (body.Controller.enabled) body.Controller.Move(ahead * (s * Mathf.Min(v * dt * 1.1f + .01f, .25f)) + transform.right * (Mathf.Sign(q.x) * dt * .8f)); return false;
        }
        internal void Ghost(CharacterController cc, bool on) { foreach (var w in walls) if (w && cc) Physics.IgnoreCollision(w, cc, on); }
        internal Vector3 Ahead { get { return ahead; } }
        // Beside the cart, where there is room to stand
        internal Vector3 Beside(CharacterController cc)
        {
            for (int i = 0; i < 4; i++) { var p = transform.TransformPoint(i < 2 ? new Vector3((i == 0 ? 1 : -1) * (Wide * .5f + .55f), .15f, 0) : new Vector3(0, .15f, (i == 2 ? 1 : -1) * (Long * .5f + .6f))); if (!Physics.CheckCapsule(p + Vector3.up * .45f, p + Vector3.up * 1.4f, .32f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return p; }
            return transform.TransformPoint(new Vector3(0, Rim + .1f, 0));
        }
    }

    sealed class PushDriver : RigDriver
    {
        readonly OreCart cart; readonly CaveRig rig; readonly ILocalBody body; readonly bool far; readonly float side; float lost, fall; int push; bool fast;
        public PushDriver(OreCart c, CaveRig r, ILocalBody b, bool far) { cart = c; rig = r; body = b; this.far = far; side = c.SideOf(b.Root.position); }
        public override Hold Hold { get { return new Hold(HoldKind.CartPush, cart.Id, push, fast, far); } }
        public override string Text { get { return "[E] Let go   [W] Push   [S] Pull"; } }
        public override bool Drive(in BodyInput input, float dt, out Vector3 leave)
        {
            leave = Vector3.zero; if (!cart || drop) return false; Vector3 ahead, right; Flat(input.Look, out ahead, out right); var wish = ahead * input.Move.y + right * input.Move.x; float k = Vector3.Dot(wish, cart.Ahead); push = k > .35f ? 1 : k < -.35f ? -1 : 0; fast = input.Run;
            var cc = body.Controller; var to = cart.StandAt(far, side, body.Root.position.y) - body.Root.position; to.y = 0; fall = cc.isGrounded ? 1 : Mathf.Min(fall + 22 * dt, 20); var step = Vector3.ClampMagnitude(to, 7 * dt); int n = Steps(dt); for (int i = 0; i < n; i++) cc.Move(step / n + Vector3.down * (Mathf.Max(fall * dt, step.magnitude * .3f) / n));
            // a rock between the player and the handle, or a cart that got away
            to = cart.StandAt(far, side, body.Root.position.y) - body.Root.position; to.y = 0; lost = to.magnitude > .8f ? lost + dt : 0; if (lost > .35f) return false;
            if (input.JumpNow) { leave = cart.Ahead * cart.Sim.V + Vector3.up * 6; return false; } return true;
        }
    }

    sealed class RideDriver : RigDriver
    {
        readonly OreCart cart; readonly CaveRig rig; readonly ILocalBody body; float into, blow; int push; bool open = true;
        public RideDriver(OreCart c, CaveRig r, ILocalBody b) { cart = c; rig = r; body = b; c.Ghost(b.Controller, true); c.Crashed += Crashed; }
        void Crashed(float v) { blow = v; }
        void Close() { if (!open) return; open = false; if (!cart) return; cart.Crashed -= Crashed; cart.Ghost(body.Controller, false); }
        public override Hold Hold { get { return new Hold(HoldKind.CartRide, cart.Id, push); } }
        public override bool Crouched { get { return true; } }
        public override string Text { get { return "[E] Climb out   [W] [S] Kick off, brake"; } }
        public override bool Drive(in BodyInput input, float dt, out Vector3 leave)
        {
            leave = Vector3.zero; if (!cart) return false; into = Mathf.MoveTowards(into, 1, dt / .3f); Vector3 ahead, right; Flat(input.Look, out ahead, out right); float k = Vector3.Dot(ahead * input.Move.y, cart.Ahead); push = k > .35f ? 1 : k < -.35f ? -1 : 0; body.Root.position = into < 1 ? Vector3.Lerp(body.Root.position, cart.SeatAt, into) : cart.SeatAt; Physics.SyncTransforms();
            if (Mathf.Abs(blow) > 2.6f) { var v = cart.Ahead * (blow * 1.25f) + Vector3.up * 3.4f; body.Root.position += Vector3.up * .5f; Close(); rig.Trip(body, v); return false; } blow = 0;
            if (cart.Tipping) { Close(); rig.Trip(body, cart.transform.right * 2 + Vector3.up * 2); return false; }
            if (input.JumpNow || drop && into >= 1) { var speed = cart.Ahead * cart.Sim.V; if (input.JumpNow) { body.Root.position += Vector3.up * .55f; leave = speed + Vector3.up * 6; } else { body.Root.position = cart.Beside(body.Controller); leave = speed * .6f; } Physics.SyncTransforms(); Close(); return false; }
            return true;
        }
        internal void Left() { Close(); }
    }
}
