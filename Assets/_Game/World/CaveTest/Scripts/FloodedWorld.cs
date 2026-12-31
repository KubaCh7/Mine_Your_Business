// What moves in Flooded Shaft: the water itself, everything that floats on it, the falls, and the gate of the safe room.
using System;
using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    public partial class World
    {
        const float Sheet = 150;    // metres of water in one piece

        /// One sheet of water through the whole cave, in pieces, with the current of the waterway in it
        void Drown()
        {
            water = waterTarget = cave.waterline; var tide = gameObject.AddComponent<Tide>(); tide.w = this; float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f, low = cave.Lowest - 4;
            foreach (var z in cave.zones) { x0 = Mathf.Min(x0, z.pos.x - z.a * 1.2f); x1 = Mathf.Max(x1, z.pos.x + z.a * 1.2f); z0 = Mathf.Min(z0, z.pos.z - z.a * 1.2f); z1 = Mathf.Max(z1, z.pos.z + z.a * 1.2f); }
            foreach (var t in cave.tunnels) if (t.bar == Bar.Sump) foreach (var p in t.pts) { x0 = Mathf.Min(x0, p.x - 9); x1 = Mathf.Max(x1, p.x + 9); z0 = Mathf.Min(z0, p.z - 9); z1 = Mathf.Max(z1, p.z + 9); }
            int nx = Mathf.CeilToInt((x1 - x0) / Sheet), nz = Mathf.CeilToInt((z1 - z0) / Sheet); var s = new Vector3((x1 - x0) / nx, water + 2 - low, (z1 - z0) / nz);
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++) tide.sheets.Add(CaveRig.Water(new Bounds(new Vector3(x0 + (i + .5f) * s.x, low + s.y * .5f, z0 + (j + .5f) * s.z), s), water, cave.Current));
        }

        /// The ladders of the piers: where a swimmer holds on, where one stands on the deck
        public readonly List<Vector3[]> piers = new List<Vector3[]>();
        /// The ladder at the end of a pier. The model ends above the water, so it is drawn on down into it, and [E] takes the player up onto the deck or down into the water.
        void PierLadder(GameObject g)
        {
            const float Below = 1.7f, Rung = .3f, Reach = 1.6f; Vector3 d = -g.transform.forward, side = g.transform.right, tip = g.transform.position, at = tip + d * .2f, wet = tip + d * .8f, deck = tip - d * .8f, f;
            float bed = cave.Ground(new Vector3(wet.x, tip.y - .4f, wet.z), out f) ? f.y : -999, end = Mathf.Max(cave.waterline - 1.2f, bed); var bd = new Boards();
            for (int e = -1; e <= 1; e += 2) if (end < tip.y - Below) bd.Beam(at + side * .24f * e + Vector3.down * (Below - .02f), new Vector3(at.x, end, at.z) + side * .24f * e, .04f, "yellow");
            for (float y = tip.y - Below - .1f; y > end + .05f; y -= Rung) bd.Beam(new Vector3(at.x, y, at.z) - side * .24f, new Vector3(at.x, y, at.z) + side * .24f, .04f, "yellow");
            if (end < tip.y - Below) bd.Flush("Pier ladder", deco, 29);
            // the water rises during a shift, so the lower end is asked for every time
            Func<Vector3> low = () => new Vector3(wet.x, Mathf.Max(water - Swim.Float, bed), wet.z);
            Func<bool> over = () => game.player.transform.position.y > tip.y - .5f;
            Add(tip, "ladder", null, () =>
            {
                var pl = game.player; if (!pl.Free_ || pl.Fallen) return null; var p = pl.transform.position;
                if (!over()) return Flat2(p, wet) < Reach && p.y > low().y - 1.5f ? "[E] Climb up" : null;
                // on the deck E also picks things up, so the ladder has it only while the player looks at it
                var eye = pl.cam.transform; return Flat2(p, tip) < 1.7f && p.y < tip.y + 1 && Vector3.Dot((tip + d * .2f - eye.position).normalized, eye.forward) > .7f ? "[E] Climb down" : null;
            }, () => { var foot = low(); game.player.Climb(foot, new Vector3(foot.x, tip.y, foot.z), deck, over()); }, 9);
            piers.Add(new[] { wet, deck });
        }
        /// After the models stand: what floats, the wheels, the falls, the gate, the names of the places
        void Waterworks()
        {
            for (int i = 0; i < stood.Length; i++)
            {
                var g = stood[i]; if (!g) continue; string m = plan.things[i].model;
                if (CavePlan.Floats(m)) { var b = g.AddComponent<Bob>(); b.w = this; b.tilt = m == "fs_buoy" ? 5 : 1.6f; var r = g.AddComponent<Rigidbody>(); r.isKinematic = true; var skin = g.GetComponent<MeshRenderer>(); foreach (var l in look.lamps) if (l.r && l.r == skin && l.l) l.l.transform.SetParent(g.transform, true); }
                else if (m == "fs_pump" || m == "fs_valve") Wheel(g);
                else if (m == "fs_pier_end") PierLadder(g);
            }
            foreach (var f in plan.falls) { Ribbon(f[0] + Vector3.up * .1f, Flat(f[2]), .55f, f[0].y - f[1].y + .5f, .5f, 3); }
            foreach (var f in plan.cascades) { Ribbon(f.top, f.look, f.width, f.top.y - f.hit.y + .5f, 1.9f, 6); splash.Add(new Vector4(f.hit.x, f.hit.y, f.hit.z, f.width)); Shine(f.hit + f.look * 2 + Vector3.up * 2.4f, "river", 1.5f, null).haze = 4; }
            foreach (var g in plan.gates) Gate(g);
            foreach (var r in cave.rooms) if (r.name == null && r != cave.station) r.name = r.use == RoomUse.Quay ? Pick("Dry feet|High tide mark|The old quay|Last dry step|Mooring nine|Lifeguard on strike") : r.use == RoomUse.Pump ? Pick("Pump room|Leaky pipes|Pressure problems|The big plug|Overflow office") : r.use == RoomUse.Sump ? Pick("Hold your breath|The air pocket|Diver's luck|Nobody's locker") : r.use == RoomUse.Isle ? Pick("Soggy rock|Wet socks|Skerry|Low tide island|Shipwreck view|Drip stop|Puddle king") : Pick("Dripping grotto|Old cistern|Stone teeth|Echo tank|Damp end");
        }
        GameObject Wheel(GameObject on) { var s = CaveModels.Socket(on, "wheel"); return CaveModels.Put("fs_wheel", s.position, s.rotation, Vector3.one, deco, false); }

        /// Flat strips of water that come out of the rock in a bow and fall. out_: metres from the wall at the foot
        void Ribbon(Vector3 top, Vector3 n, float w, float H, float out_, int C)
        {
            if (!fm) { fm = Props.New("Fall", null); fm.SetColor("_Color", cave.spec.river); fm.SetFloat("_Self", .06f); }
            var side = Vector3.Cross(Vector3.up, n); int R = 5 + Mathf.RoundToInt(H / 3.5f); float wild = Mathf.Min(1, w * .3f); var bend = new float[C + 1]; for (int i = 0; i <= C; i++) bend[i] = Rf(-.28f, .28f) * wild; var v = new List<Vector3>(); var no = new List<Vector3>(); var u = new List<Vector2>(); var ix = new List<int>(); float back = out_ * .4f;
            Func<int, int, Vector3> at = (r, k) => { float f = r / (float)R, y = f < .25f ? f * f * 1.2f : .075f + (f - .25f) * 1.2333f; return top - n * back + n * ((out_ + back) * Mathf.Min(1, .35f + r * .3f) * (r == 0 ? 0 : 1)) + side * ((k / (float)C - .5f) * w * (1 + .25f * f)) + n * (bend[k] * (r == 0 ? 0 : 1 + f)) - Vector3.up * (y * H); };
            for (int r = 0; r < R; r++) for (int k = 0; k < C; k++)
                {
                    int o = v.Count; v.Add(at(r, k)); v.Add(at(r, k + 1)); v.Add(at(r + 1, k)); v.Add(at(r + 1, k + 1)); var q = Vector3.Cross(v[o + 1] - v[o], v[o + 2] - v[o]).normalized; if (Vector3.Dot(q, n) < 0) q = -q;
                    for (int i = 0; i < 4; i++) { no.Add(q); u.Add(new Vector2((k + (i & 1)) / (float)C, top.y - v[o + i].y)); } ix.AddRange(new[] { o, o + 1, o + 2, o + 1, o + 3, o + 2 });
                }
            var g = new GameObject("Waterfall"); g.transform.SetParent(transform, false); g.AddComponent<MeshFilter>().sharedMesh = Props.Build("waterfall", v, no, u, ix.ToArray()); var m = g.AddComponent<MeshRenderer>(); m.sharedMaterial = fm; m.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// The gate of the safe room is down until somebody turns the valve in another place. It opens on every machine.
        void Gate(CavePlan.FloodGate g)
        {
            var frame = stood[g.frame]; var valve = stood[g.valve]; var s = CaveModels.Socket(frame, "leaf"); var leaf = CaveModels.Put("fs_gate_leaf", s.position, s.rotation, frame.transform.localScale, deco); var up = leaf.AddComponent<Slider>(); up.up = 2.75f * frame.transform.localScale.y; var t = g.t; t.shut = true;
            Transform wheel = null; float near = 9; foreach (Transform c in deco) if (c.name == "fs_wheel" && (c.position - valve.transform.position).sqrMagnitude < near) { near = (c.position - valve.transform.position).sqrMagnitude; wheel = c; }
            var lamp = Shine(CaveModels.Socket(frame, "lamp").position + frame.transform.rotation * Vector3.back * .2f, "red", .7f, null); Use u = null; var net = gameObject.AddComponent<GateNet>();
            Add(frame.transform.position, "hazard", null, () => t.shut ? "Locked. Find the gate valve [M]" : null, () => { }, 2.6f);
            net.Setup(cave.Checksum(), g.hand, () => { if (!t.shut) return; t.shut = false; u.gone = true; up.go = true; if (lamp.l) lamp.l.color = new Color(.3f, 1, .4f); if (wheel) wheel.gameObject.AddComponent<Spin>(); game.MapChanged(); if (events) events.Say("GATE OPEN", "", 3); });
            u = Add(g.hand, "valve", t.lever, () => "[E] Open the gate", net.Turn);
        }

        /// Places one has to dive to, and the room behind the gate: ore may lie there, a monster never starts there
        void Sunken(System.Random rnd, List<CaveSpot> list)
        {
            foreach (var t in cave.tunnels) { if (t.bar != Bar.Sump && t.bar != Bar.Gate) continue; bool far = reach[t.a.id] >= 0; var r = far ? t.b : t.a; float d = reach[(far ? t.a : t.b).id]; if (d >= 0 && reach[r.id] < 0) Search(r, d + t.Length * (t.bar == Bar.Sump ? 3 : 1.5f), rnd, list); }
        }
    }

    /// Moves the water of the cave towards the level the events ask for
    public class Tide : MonoBehaviour
    {
        public World w; public readonly List<WaterBody> sheets = new List<WaterBody>();
        void Update() { if (w.water == w.waterTarget) return; w.water = Mathf.MoveTowards(w.water, w.waterTarget, Time.deltaTime * 1.1f); foreach (var s in sheets) if (s) s.SetLevel(w.water); }
    }
    /// Rides on the waves and rises with the water, but stays where it is moored
    public class Bob : MonoBehaviour
    {
        public World w; public float tilt; Vector3 home; Quaternion turn; float o; Rigidbody body;
        void Start() { home = transform.position; turn = transform.rotation; o = home.x * .7f + home.z; body = GetComponent<Rigidbody>(); }
        void FixedUpdate() { float t = Time.time; body.MovePosition(new Vector3(home.x, w.water + WaterSim.Wave(home.x, home.z, t), home.z)); body.MoveRotation(turn * Quaternion.Euler(Mathf.Sin(t * .9f + o) * tilt, 0, Mathf.Sin(t * 1.1f + o) * tilt)); }
    }
    /// A valve wheel that is turned once
    public class Spin : MonoBehaviour { float t; void Update() { t += Time.deltaTime; if (t > 1.6f) { enabled = false; return; } transform.Rotate(0, Time.deltaTime * 420 * (1 - t / 1.6f), 0, Space.Self); } }

    /// The one thing the gate sends: it is open. A player asks the host, the host tells everybody, and whoever builds the cave late asks how it stands.
    public class GateNet : MonoBehaviour
    {
        const string Open = "MYB.FloodGate", Ask = "MYB.FloodGateAsk"; int cave; Vector3 hand; Action open; bool done; NetworkManager net; CustomMessagingManager on; static GateNet live;
        public void Setup(int cave, Vector3 hand, Action open)
        {
            this.cave = cave; this.hand = hand; this.open = open; net = NetworkManager.Singleton; if (!net || !net.IsListening || net.CustomMessagingManager == null) { net = null; return; } on = net.CustomMessagingManager; live = this;
            if (net.IsServer) on.RegisterNamedMessageHandler(Ask, Asked); else { on.RegisterNamedMessageHandler(Open, Heard); Say(false); }
        }
        /// Somebody at this machine turns the valve
        public void Turn() { if (!net || net.IsServer) Opened(); else Say(true); }
        void Say(bool turn) { using (var w = new FastBufferWriter(8, Allocator.Temp)) { w.WriteValueSafe(cave); w.WriteValueSafe(turn); on.SendNamedMessage(Ask, NetworkManager.ServerClientId, w, NetworkDelivery.ReliableSequenced); } }
        void Tell(ulong id) { using (var w = new FastBufferWriter(8, Allocator.Temp)) { w.WriteValueSafe(cave); on.SendNamedMessage(Open, id, w, NetworkDelivery.ReliableSequenced); } }
        void Opened() { if (done) return; done = true; open(); if (net && net.IsServer) foreach (ulong id in net.ConnectedClientsIds) if (id != net.LocalClientId) Tell(id); }
        void Asked(ulong from, FastBufferReader r)
        {
            int c; bool turn; r.ReadValueSafe(out c); r.ReadValueSafe(out turn); if (c != cave) return; if (done) { Tell(from); return; } if (!turn) return;
            // only somebody who stands at the valve
            foreach (var p in PlayerRegistry.All) if (p.ClientId == from && p.IsAlive && p.Body && (p.Body.position - hand).magnitude < 5) { Opened(); return; }
        }
        void Heard(ulong from, FastBufferReader r) { if (from != NetworkManager.ServerClientId) return; int c; r.ReadValueSafe(out c); if (c == cave) Opened(); }
        // the next cave may already listen under the same names
        void OnDestroy() { if (live != this) return; live = null; if (net && net.CustomMessagingManager == on && on != null) on.UnregisterNamedMessageHandler(net.IsServer ? Ask : Open); }
    }
}
