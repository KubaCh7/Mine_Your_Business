// The furnishing of Flooded Shaft. What stands here kept the water out once: pumps and valves in the pump rooms, piers and
// boats where people went on the water, buoys that mark the mouths of the channel, a diving bell where a sump begins.
// Everything else the water made: dripstone under the roof and the stone that grew below it, kelp and shells on the bed.
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    public partial class CavePlan
    {
        /// Water that runs out of a drain: the mouth, the surface below it, the way it looks
        public readonly List<Vector3[]> falls = new List<Vector3[]>();
        /// Does this model ride on the water? It goes up with the level then
        public static bool Floats(string model) { return model == "fs_boat" || model == "fs_raft" || model == "fs_buoy"; }

        public void Flooded()
        {
            foreach (var t in c.tunnels) if (t.way == Way.Bridge) Span(t);
            Reserve(); foreach (var b in c.beaches) for (int i = 0; i < b.Count; i++) if (b[i].y > c.waterline - 1.2f) Keep("slope", b[i], .8f, -.5f, 2.2f);
            foreach (var s in c.stones) Keep("stepping stone", new Vector3(s.x, s.y, s.z), s.w, -1, 2.5f);
            Lock(); foreach (var t in c.tunnels) if (t.bar == Bar.Gate) Gate(t); Buoys(); Bells(); foreach (var z in c.zones) Cascades(z);
            foreach (var z in c.zones) Pier(z);
            foreach (var r in c.rooms)
            {
                if (r == c.station || r == c.exit || r == c.vault) continue;
                switch (r.use) { case RoomUse.Quay: Quay(r); break; case RoomUse.Pump: Pumps(r); break; case RoomUse.Sump: Hoard(r); break; case RoomUse.Face: Cistern(r); break; case RoomUse.Isle: Skerry(r); break; }
            }
            foreach (var t in c.tunnels) Passage(t);
            Shores(); foreach (var z in c.zones) { Drains(z); Dripstone(z); Bed(z); }
            foreach (var r in c.rooms) if (r != c.station && !r.open) Rubble(r);
        }

        /// Like Fix, but on this uneven rock it also comes out of the wall until its whole front can be seen, or is not put there
        bool Mount(string model, Vector3 from, Vector3 dir, float max, out Placed got)
        {
            if (!Fix(model, from, dir, max, out got)) return false; var m = size(model); var look = got.q * Vector3.back; var home = got.p; bool ok;
            for (float o = 0; o < .3f; o += .06f)
            {
                got.p = home + look * o; bool free = true; for (int u = -1; u <= 1 && free; u++) for (int v = 0; v <= 2 && free; v++) for (int d = 0; d < 2 && free; d++) if (c.Sample(got.p + got.q * new Vector3(u * m.max.x * .8f, Mathf.Lerp(m.min.y, m.max.y, .1f + v * .4f), m.min.z * (d == 0 ? .95f : .35f))) < 0) free = false;
                if (!free) continue; if (c.Sample(got.p + look * -.12f) > .1f) break; var l = lots[lots.Count - 1]; l.x += look.x * o; l.z += look.z * o; lots.RemoveAt(lots.Count - 1); ok = Clear(l); lots.Add(l); if (ok) return true; break;
            }
            Undo(); return false;
        }
        /// Takes the last thing away again
        void Undo() { things.RemoveAt(things.Count - 1); lots.RemoveAt(lots.Count - 1); }
        /// Is the last thing free of rock at this height (0 = its foot, 1 = its top), all round?
        bool Bare(float at, float wide = .7f) { var t = things[things.Count - 1]; var l = lots[lots.Count - 1]; var m = size(t.model); for (int u = -1; u <= 1; u++) for (int v = -1; v <= 1; v++) { if (u != 0 && v != 0) continue; var q = Corner(l, u * wide, v * wide); q.y = t.p.y + Mathf.Lerp(m.min.y, m.max.y, at) * t.s.y; if (c.Sample(q) < 0) return false; } return true; }

        // ---------- people were here ----------

        /// A lamp of the waterworks on a wall. Deeper in, fewer of them still burn
        bool WallLamp(Vector3 from, Vector3 dir, float max, bool red, float dead)
        {
            Placed got; string m = red ? "fs_lamp_red" : "fs_lamp_wall"; if (!Mount(m, from, dir, max, out got)) return false; var look = got.q * Vector3.back; Light(got.p + got.q * size(m).lamp + look * .25f, red ? "red" : "cold", red ? .8f : 1.1f, things.Count - 1, P(dead)); return true;
        }
        /// The landmark: the old lock gate on the island of the great lake. The ways over the island lead through it or past it
        void Lock()
        {
            var r = c.landmark; Vector3 g; if (!c.Ground(r.pos + Vector3.up * 2, out g)) return; var ways = new List<Vector3>(); foreach (var t in c.tunnels) if (t.a == r || t.b == r) ways.Add(Flat((t.a == r ? t.b : t.a).pos - r.pos));
            // the turn that leaves the ways most room, on ground that is even enough
            float yaw = -1, low = 0, high = 0, best = .82f, a0 = Rf(0, 360); for (int i = 0; i < 36; i++)
            {
                var y = Quaternion.Euler(0, a0 + i * 5, 0); float m = 0, l = 1e9f, h = -1e9f; foreach (var w in ways) m = Mathf.Max(m, Mathf.Abs(Vector3.Dot(w, y * Vector3.right))); if (m >= best) continue; bool firm = true;
                for (int e = -1; e <= 1; e += 2) for (int u = 0; u < 3; u++) for (int v = -1; v <= 1; v++) { Vector3 f; if (!c.Ground(g + y * new Vector3(e * (2.2f + u * 1.5f), 1.6f, v * 1.3f), out f)) { firm = false; continue; } l = Mathf.Min(l, f.y); h = Mathf.Max(h, f.y); }
                if (firm && h - l < 1.1f) { best = m; yaw = a0 + i * 5; low = l; high = h; }
            }
            if (yaw < 0) { for (int i = 0; i < 30; i++) if (Stand("fs_bell", r.At(Rf(0, 6.283f), Rf(0, .6f)), Rf(0, 360), 1, .4f, .8f)) { Light(things[things.Count - 1].p + size("fs_bell").lamp, "lantern", 1.5f, things.Count - 1); break; } return; }
            var q = Quaternion.Euler(0, yaw, 0); var p = new Vector3(g.x, Mathf.Lerp(low, high, .25f), g.z); var s = Vector3.one; for (int e = -1; e <= 1; e += 2) { var k = p + q * new Vector3(e * 3.6f, 0, 0); lots.Add(new Lot { what = "fs_lock", x = k.x, z = k.z, a = 1.95f, b = 1.5f, c = Mathf.Cos(yaw * Mathf.Deg2Rad), s = Mathf.Sin(yaw * Mathf.Deg2Rad), y0 = low, y1 = p.y + 7.9f }); }
            Keep("passage of the lock", p, 1.1f, -.5f, 3.5f); Add("fs_lock", p, q, s); int of = things.Count - 1; for (int e = -1; e <= 1; e += 2) Light(p + q * new Vector3(e * 2.6f, 5.3f, -1.3f), "cold", 1.7f, of); Light(p + Vector3.up * 7, "cold", 1.4f, of);
        }
        /// The gate in front of the safe room. frame: its number in things. valve: the one that opens it, hand: where a player stands to turn it
        public class FloodGate { public Tunnel t; public int frame, valve; public Vector3 hand; }
        public readonly List<FloodGate> gates = new List<FloodGate>();
        /// Without a place for the valve the way stays open.
        void Gate(Tunnel t)
        {
            // the cave has cut a place for the frame: open in front, closed all round behind it
            Vector3 at, d = c.gateInto; if (!c.Ground(c.gateAt + Vector3.up * 1.5f, out at)) return; var side = Side(d); for (int e = -1; e <= 1; e += 2) for (float y = .6f; y < 3.8f; y += .6f) if (c.Sample(at + side * (e * 2.1f) + d * .75f + Vector3.up * y) > .05f) return;
            // the valve first: a gate nobody can open is worse than none
            int had = things.Count; var rooms = c.rooms.FindAll(r => r != c.station && r != c.vault && r != c.exit && !r.pocket); rooms.Sort((x, y) => (x == t.lever ? -1 : Dist2(x.pos, t.a.pos)).CompareTo(y == t.lever ? -1 : Dist2(y.pos, t.a.pos)));
            // on level ground if there is any, so that neither its foot nor the rock round it sticks out
            for (int pass = 0; pass < 2 && things.Count == had; pass++) foreach (var r in rooms)
            {
                foreach (var w in Quiet(r)) if (Against("fs_valve", r.pos + Vector3.up * 1.3f, w, r.R * 2, .15f, .2f)) { if (pass == 1 || Even(things[had], 1.2f)) break; Undo(); }
                for (int i = 0; i < 40 && things.Count == had; i++) if (Stand("fs_valve", r.At(Rf(0, 6.283f), Rf(.3f, .85f)), Rf(0, 360), 1, .4f, .4f) && pass == 0 && !Even(things[had], 0)) Undo(); if (things.Count == had) continue; if (Vacant(things[had].p + things[had].q * Vector3.back * 1.15f, .6f)) { t.lever = r; break; } things.RemoveAt(had); lots.RemoveAt(lots.Count - 1);
            }
            if (things.Count == had) return;
            var v = things[had]; var gate = new FloodGate { t = t, valve = had, hand = v.p + v.q * Vector3.back * 1.15f }; Keep("valve of the gate", gate.hand, .6f, -.5f, 2.2f); Light(v.p + v.q * size("fs_valve").lamp + Vector3.up * .3f, "lantern", 1, had);
            float yaw = Facing(-d); var turn = Quaternion.Euler(0, yaw, 0); var full = Vector3.one; var lot = Around("fs_gate", size("fs_gate"), at, yaw, full); lots.RemoveAll(o => (o.what == "obstacle" || o.what == "slope") && Dist2(new Vector3(o.x, 0, o.z), at) < 5 && Meet(o, lot)); lots.Add(lot); var front = at - d * 1.8f; lots.Add(new Lot { what = "front of the gate", kept = true, x = front.x, z = front.z, a = 2.1f, b = 1.2f, c = lot.c, s = lot.s, y0 = at.y + 2.6f, y1 = at.y + 5.6f }); gate.frame = things.Count; Add("fs_gate", at, turn, full); gates.Add(gate);
        }
        /// Is the ground level round a thing, a big step away on all sides? behind: how much of that is wall
        bool Even(Placed t, float behind)
        {
            for (int i = 0; i < 16; i++) for (float far = .8f; far < 1.8f; far += .45f) { var p = Dir(i * .3927f) * far; if (behind > 0 && Vector3.Dot(p, t.q * Vector3.forward) > .1f) continue; Vector3 g; if (!c.Ground(t.p + p + Vector3.up * 1.2f, out g) || Mathf.Abs(g.y - t.p.y) > .24f) return false; } return true;
        }
        /// Glowing shells beside the slopes that lead out of the water: they show the shore in the dark, and the way out to whoever swims
        void Shores()
        {
            var lit = new List<Vector3>(); foreach (var b in c.beaches)
            {
                for (int k = 1; k < b.Count; k++)
                {
                    if (b[k - 1].y < c.waterline || b[k].y > c.waterline) continue; var at = Vector3.Lerp(b[k - 1], b[k], Mathf.InverseLerp(b[k - 1].y, b[k].y, c.waterline)); if (lit.Exists(o => Dist2(o, at) < 6)) break; var s = b[k] - b[k - 1]; s.y = 0; s = Side(s.normalized); float side = P(.5f) ? 1 : -1;
                    var along = Side(s); for (int i = 0; i < 40; i++) { var p = at + s * ((i % 2 == 0 ? side : -side) * Rf(1.2f, 2.6f)) + along * Rf(-1.6f, 1.6f); if (!Stand(i < 26 ? "fs_shell_b" : "fs_shell_a", p, Rf(0, 360), .75f, 0, .7f)) continue; if (Mathf.Abs(things[things.Count - 1].p.y - c.waterline) > 1.1f || !Bare(.75f)) { Undo(); continue; } lit.Add(at); Light(things[things.Count - 1].p + Vector3.up * .5f, "deep", .35f, things.Count - 1); break; }
                    break;
                }
            }
        }
        /// Water that breaks out of the wall of a hall: top edge, the way it looks, the surface below it, width in w
        public class Cascade { public Vector3 top, look, hit; public float width; }
        public readonly List<Cascade> cascades = new List<Cascade>();
        void Cascades(Zone z)
        {
            int n = Ri(1, 3); for (int i = 0; i < 80 && n > 0; i++)
            {
                var d = Dir(Rf(0, 6.283f)); float w = Rf(1.8f, 4.6f), t; var from = z.pos + d * (z.Ext(d) * .6f); from.y = c.waterline + Rf(8.5f, 13); Vector3 a, l; if (c.Sample(from) < 1 || !Wall(from, d, 24, out a, out l)) continue; var hit = a + l * 1.9f; hit.y = c.waterline; if (c.Sample(hit) < .3f || c.Sample(hit + Vector3.down * 1.5f) < .1f) continue;
                bool ok = true; for (float y = .6f; y < a.y - hit.y; y += .8f) if (c.Sample(hit + Vector3.up * y) < .3f) ok = false; foreach (var r in z.rooms) if (Dist2(r.pos, hit) < r.R + w * .5f + 1.5f) ok = false; foreach (var e in c.tunnels) for (int k = 1; k < e.pts.Count && ok; k++) if (Cave.Near(hit, e.pts[k - 1], e.pts[k], out t) < w * .5f + e.width * .5f + 1.5f) ok = false; foreach (var o in cascades) if (Dist2(o.hit, hit) < 16) ok = false; if (!ok) continue;
                float yaw = Mathf.Atan2(l.x, l.z); var lot = new Lot { what = "waterfall", kept = true, x = (a + l * 1.5f).x, z = (a + l * 1.5f).z, a = w * .65f + .4f, b = 2.2f, c = Mathf.Cos(yaw), s = Mathf.Sin(yaw), y0 = hit.y - 3, y1 = a.y + 1.5f }; if (!Clear(lot)) continue;
                lots.Add(lot); cascades.Add(new Cascade { top = a, look = l, hit = hit, width = w }); n--;
            }
        }
        /// Two buoys with a red light in front of every channel, where the current takes hold
        void Buoys()
        {
            foreach (var k in c.canals)
            {
                if (!k.cut) continue; for (int end = 0; end < 2; end++)
                {
                    int i = end == 0 ? 2 : k.pts.Count - 3; var d = Flat(k.pts[i + 1] - k.pts[i - 1]); var s = Side(d); for (int e = -1; e <= 1; e += 2) for (float o = k.half - .1f; o > 1.4f; o -= .3f) if (Afloat("fs_buoy", k.pts[i] + s * (o * e) + d * (end == 0 ? -2 : 2), Rf(0, 360), 1.5f)) { var b = things[things.Count - 1]; Light(b.p + size("fs_buoy").lamp, "red", end == 0 ? .8f : .4f, things.Count - 1); break; }
                }
            }
        }
        /// Something on the water: free water all round and under it
        bool Afloat(string model, Vector3 at, float yaw, float deep)
        {
            at.y = c.waterline; var m = size(model); var lot = Around(model, m, at, yaw, Vector3.one); lot.a += .15f; lot.b += .15f; lot.y1 += 2.3f;
            for (int u = -1; u <= 1; u++) for (int v = -1; v <= 1; v++) { var k = Corner(lot, u, v); k.y = c.waterline - deep; if (c.Sample(k) <= 0) return false; for (float up = 0; up < Cave.Rise_ + m.max.y + .3f; up += .4f) { k.y = c.waterline + up; if (c.Sample(k) <= .1f) return false; } }
            if (!Clear(lot)) return false; lots.Add(lot); Add(model, at, Quaternion.Euler(0, yaw, 0), Vector3.one); return true;
        }
        /// A diving bell stands where a sump starts: this way down leads somewhere
        void Bells()
        {
            foreach (var t in c.tunnels)
            {
                if (t.bar != Bar.Sump) continue; var r = t.a.use == RoomUse.Sump ? t.b : t.a; var d = Flat((t.a == r ? t.b : t.a).pos - r.pos); for (int i = 0; i < 60; i++) { var p = r.pos + Quaternion.Euler(0, Rf(-110, 110), 0) * d * (r.R * Rf(.35f, .9f)); if (!Stand("fs_bell", p, Facing(d) + Rf(-30, 30), 1, -.4f, 1)) continue; var b = things[things.Count - 1]; Light(b.p + b.q * size("fs_bell").lamp, "lantern", 1.2f, things.Count - 1); break; }
                foreach (var k in new[] { t.from + 1, t.from + 2 }) { var e = t.pts[Mathf.Min(k, t.pts.Count - 1)]; if (WallLamp(new Vector3(e.x, r.pos.y + 1.9f, e.z), Side(d), 6, true, 0) || WallLamp(new Vector3(e.x, r.pos.y + 1.9f, e.z), -Side(d), 6, true, 0)) break; }
            }
        }
        /// One pier in every hall, with a ladder down to the water and a boat or a raft tied up beside it
        void Pier(Zone z)
        {
            var l = z.rooms.FindAll(r => r != c.landmark && r.pos.y - c.waterline > Cave.Rise_); for (int i = 0; i < 160 && l.Count > 0; i++)
            {
                var r = l[Ri(0, l.Count)]; var d = Dir(Rf(0, 6.283f)); Vector3 g, f, edge = r.pos; bool shore = false; if (!c.Ground(r.pos + Vector3.up * 2, out g)) continue; float top = g.y;
                for (float s = r.R * .5f; s < r.R * 1.6f; s += .25f) { if (!c.Ground(r.pos + d * s + Vector3.up * 2, out f)) break; if (f.y < top - .45f) { shore = f.y < c.waterline + .3f || c.Ground(r.pos + d * (s + 1.2f) + Vector3.up * 2, out f) && f.y < c.waterline; break; } edge = f; top = Mathf.Lerp(top, f.y, .5f); }
                float deck = edge.y + .06f, over = deck - c.waterline; if (!shore || over < Cave.Rise_ + .15f || over > 4.4f || c.PathDist(edge) < .6f) continue; int n = Ri(2, 5); var from = edge - d * .7f; bool ok = true; float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; var side = Side(d);
                for (float s = 1.2f; s <= n * 2 + 1 && ok; s += .6f) for (int e = -1; e <= 1; e++) { var p = from + d * s + side * (e * 1.1f); p.y = deck + .2f; if (c.Sample(p) < .1f || c.Sample(p + Vector3.up * 1.9f) < .1f) ok = false; p.y = c.waterline - .6f; if (s > 2.6f && c.Sample(p) <= 0) ok = false; if (s > 1.8f && c.PathDist(p) < 1) ok = false; }
                var lot = new Lot { what = "pier", x = (from + d * n).x, z = (from + d * n).z, a = 1, b = n + .15f, c = Mathf.Cos(yaw * Mathf.Deg2Rad), s = Mathf.Sin(yaw * Mathf.Deg2Rad), y0 = deck - 3, y1 = deck + 2 }; if (!ok || !Clear(lot)) continue; var tip = from + d * (n * 2); tip.y = c.waterline; bool stream = false; foreach (var k in c.canals) foreach (var q in k.pts) if (Dist2(q, tip) < k.half + .4f || Dist2(q, from + d * n) < k.half + .4f) stream = true; if (stream) continue;
                lots.Add(lot); var turn = Quaternion.Euler(0, yaw, 0); from.y = deck; for (int k = 0; k < n; k++)
                {
                    Add("fs_pier_" + Any("a", "b"), from + d * (k * 2 + 1), turn, Vector3.one); var foot = from + d * (k * 2 + 1.8f); float long_ = 3; if (c.Ground(new Vector3(foot.x, deck - .4f, foot.z), out f)) long_ = Mathf.Clamp(deck - f.y + .3f, 1, 9); if (k < n - 1) Add("fs_pier_leg", foot, turn, new Vector3(1, long_ / 3, 1));
                }
                tip.y = deck; Add("fs_pier_end", tip, turn * Quaternion.Euler(0, 180, 0), Vector3.one); if (Rf(0, 1) < .85f) Light(tip + Vector3.up * 1.4f, "lantern", 1);
                string craft = P(.7f) ? "fs_boat" : "fs_raft"; for (int e = -1; e <= 1; e += 2) if (Afloat(craft, from + d * (n * 2 - 2) + side * (e * (craft == "fs_boat" ? 2.25f : 2.6f)), yaw + Rf(-6, 6) + (P(.5f) ? 180 : 0), .7f)) break; return;
            }
        }
        /// The quay at the mouth of a tunnel: light, a life ring, and the pipe that used to keep the hall dry
        void Quay(Room r)
        {
            float dead = r.depth * .6f; int lamps = 1; foreach (var d in Quiet(r)) { if (lamps > 0 && WallLamp(r.pos + Vector3.up * 2.4f, d, r.R * 2, false, dead)) { lamps--; continue; } Placed got; if (lamps == 0 && Mount("fs_ring", r.pos + Vector3.up * 1.7f, d, r.R * 2, out got)) break; }
            if (lamps > 0) for (int i = 0; i < 12; i++) { Vector3 p; if (Spot(r, .4f, .8f, out p) && Stand("rv_lamp_floor", p, Rf(0, 360), 1, .3f)) { Light(p + Vector3.up * .8f, "lantern", 1.3f, things.Count - 1, P(dead)); break; } }
            if (P(.35f)) foreach (var d in Quiet(r)) if (Against("fs_valve", r.pos + Vector3.up * 1.3f, d, r.R * 2, .3f)) break; Boulders(r, Ri(0, 3), .5f, .9f);
        }
        /// A pump room: the pump, and a pipe with a valve along the wall
        void Pumps(Room r)
        {
            float dead = r.depth * .55f; if (!Hang("fs_lamp_hang", r.pos, "cold", 1.2f, P(dead))) foreach (var d in Quiet(r)) if (WallLamp(r.pos + Vector3.up * 2.3f, d, r.R * 1.7f, false, dead)) break;
            bool pump = false; foreach (var d in Quiet(r)) { if (!pump) { if (Against("fs_pump", r.pos + Vector3.up * 1.3f, d, r.R * 1.7f, .12f, .2f)) { pump = true; Light(things[things.Count - 1].p + Vector3.up * 1.7f, "red", .5f, things.Count - 1); } } else if (Pipes(r, d)) break; }
            if (P(.4f)) foreach (var d in Quiet(r)) { Placed got; if (Mount("fs_drain", r.pos + Vector3.up * 1.9f, d, r.R * 1.7f, out got)) break; }
        }
        /// A valve against the wall and pipes on both sides of it, as far as the wall is straight
        bool Pipes(Room r, Vector3 d)
        {
            const float axis = .42f; Vector3 at, look; if (!Wall(r.pos + Vector3.up * 1.3f, d, r.R * 1.7f, out at, out look)) return false; if (!Against("fs_valve", r.pos + Vector3.up * 1.3f, d, r.R * 1.7f, .1f, .2f)) return false;
            var v = things[things.Count - 1]; var s = v.q * Vector3.right; var m = size("fs_valve"); for (int e = -1; e <= 1; e += 2) for (int k = 0; k < 3; k++)
                {
                    var p = v.p + s * (e * (m.max.x + 1.02f + k * 2)) + Vector3.up * axis + look * -.1f; float yaw = Mathf.Atan2(s.x, s.z) * Mathf.Rad2Deg; var lot = Around("fs_pipe", size("fs_pipe"), p, yaw, Vector3.one); lot.b -= .05f; bool ok = Clear(lot, 0); Vector3 g; for (int u = -1; u <= 1; u++) { var q = p + s * u; if (c.Sample(q) < .12f || c.Sample(q + look * .3f) < .1f || c.PathDist(q) < .2f || !c.Ground(q + Vector3.up * .5f, out g) || Mathf.Abs(g.y - v.p.y) > .35f) ok = false; }
                    if (!ok) break; lots.Add(lot); Add(k == 1 && P(.4f) ? "fs_pipe_leak" : "fs_pipe", p, Quaternion.Euler(0, yaw, 0), Vector3.one);
                }
            return true;
        }
        /// Tunnels: a lamp now and then
        void Passage(Tunnel t)
        {
            if (t.way != Way.Gorge || t.bar != Bar.None || t.a == c.station || t.b == c.station) return; float depth = (t.a.depth + t.b.depth) * .5f, run = 6; int e = P(.5f) ? 1 : -1;
            for (int i = t.from + 1; i < t.to; i++) { run += Vector3.Distance(t.pts[i], t.pts[i - 1]); if (run < 11) continue; var d = Flat(t.pts[i + 1] - t.pts[i - 1]); if (WallLamp(t.pts[i] + Vector3.up * 2.3f, Side(d) * e, 4, false, .08f + .55f * depth) || WallLamp(t.pts[i] + Vector3.up * 2.3f, Side(d) * -e, 4, false, .08f + .55f * depth)) { run = 0; e = -e; } }
            for (int i = t.from + 2; i < t.to; i += 3) if (P(.3f)) Drip(t.pts[i] + Side(Flat(t.pts[i + 1] - t.pts[i - 1])) * Rf(-1.2f, 1.2f), 2.6f, false);
        }

        // ---------- what the water made ----------

        /// Dripstone under the roof, and what grew on the floor below it
        bool Drip(Vector3 over, float head, bool grow, float scale = 1)
        {
            Vector3 g, r; over.y += 1.5f; if (c.Sample(over) <= 0 || !c.Ceiling(over, out r)) return false; bool land = c.Ground(over, out g) && g.y > c.waterline + .3f; float floor = land ? g.y : c.waterline, h = r.y - floor; var n = c.Normal(r); if (n.y > -.8f) return false;
            string m = h > 9 ? Any("fs_drip_b", "fs_drip_c", "fs_drip_c") : h > 5 ? Any("fs_drip_a", "fs_drip_b") : "fs_drip_a"; float k = h > 11 ? scale * Rf(1.2f, 2.1f) : Rf(.7f, 1); if (-size(m).min.y * k > h - head) return false; float yaw = Rf(0, 360); var p = r + Vector3.up * (m == "fs_drip_a" ? .1f : .2f) * k; var lot = Around(m, size(m), p, yaw, Vector3.one * k); if (!Clear(lot)) return false;
            for (int u = -1; u <= 1; u += 2) for (int v = -1; v <= 1; v += 2) { var q = Corner(lot, u * .7f, v * .7f); q.y = r.y + .35f * k; if (c.Sample(q) > .25f) return false; } lots.Add(lot); Add(m, p, Quaternion.Euler(0, yaw, 0), Vector3.one * k); if (!Bare(.55f, .5f)) { Undo(); return false; }
            if (land && grow) Rock(h > 5 ? Any("fs_mite_b", "fs_mite_c") : "fs_mite_a", g, Rf(0, 360), Rf(.75f, 1.1f), .3f); return true;
        }
        void Dripstone(Zone z)
        {
            int n = Mathf.RoundToInt(z.a * z.b / 34); for (int i = 0; i < n * 5 && n > 0; i++) { var p = z.At(Rf(0, 6.283f), Mathf.Sqrt(Rf(0, 1)) * .95f); p.y = c.waterline + 3.4f; if (Drip(p, c.PathDist(p) < 2.5f ? 7 : 5, true, 1.1f)) n--; }
        }
        /// Kelp and shells: in the shallows thick, on the deep bed here and there, never in the current
        void Bed(Zone z)
        {
            int kelp = Mathf.RoundToInt(z.a * z.b / 16), shells = Mathf.RoundToInt(z.a * z.b / 60), lit = 0; Vector3 g;
            for (int i = 0; i < kelp * 4 && kelp > 0; i++)
            {
                var p = z.At(Rf(0, 6.283f), Mathf.Sqrt(Rf(.05f, 1.15f))); p.y = c.waterline - .4f; if (c.Sample(p) <= 0 || !c.Ground(p, out g) || c.Normal(g + Vector3.up * .2f).y < .72f) continue; float deep = c.waterline - g.y; if (deep < .7f || c.Current(p).sqrMagnitude > .1f) continue;
                string m = deep > 3.4f ? Any("fs_kelp_b", "fs_kelp_c") : deep > 1.8f ? Any("fs_kelp_a", "fs_kelp_b") : "fs_kelp_a"; int bunch = Ri(1, 4); for (int k = 0; k < bunch; k++) { Vector3 f, q = p + Dir(Rf(0, 6.283f)) * (k * Rf(.7f, 1.1f)); if (c.Sample(q) <= 0 || !c.Ground(q, out f) || c.Normal(f + Vector3.up * .2f).y < .7f || !Vacant(f, .3f)) continue; var t = Add(m, f, Quaternion.Euler(0, Rf(0, 360), 0), Vector3.one * Rf(.8f, 1.2f)); t.solid = false; t.fine = m == "fs_kelp_a"; } kelp--;
                if (deep > 2 && ++lit % 5 == 0) Light(g + Vector3.up * 1.5f, "deep", .9f);
            }
            for (int i = 0; i < shells * 6 && shells > 0; i++) { var p = z.At(Rf(0, 6.283f), Mathf.Sqrt(Rf(.05f, 1.1f))); p.y = c.waterline + 1.3f; if (c.Sample(p) <= 0 || !c.Ground(p, out g)) continue; float deep = c.waterline - g.y; if (deep < -.6f || deep > 7 || c.Normal(g + Vector3.up * .2f).y < .8f) continue; bool pearl = deep > 3 && P(.5f); string m = pearl ? "fs_shell_b" : "fs_shell_a"; if (!Stand(m, g, Rf(0, 360), 1, .2f, .3f)) continue; if (!Bare(.75f)) { Undo(); continue; } shells--; if (pearl) Light(g + Vector3.up * .5f, "deep", .8f, things.Count - 1); }
        }
        /// Water still runs out of old drains high in the walls
        void Drains(Zone z)
        {
            int n = Ri(1, 4); for (int i = 0; i < 40 && n > 0; i++) { var d = Dir(Rf(0, 6.283f)); var from = z.pos + d * (z.Ext(d) * .72f); from.y = c.waterline + Rf(3.8f, 6.5f); if (c.Sample(from) < .3f) continue; Placed got; if (!Mount("fs_drain", from, d, 16, out got)) continue; var mouth = got.p + got.q * new Vector3(0, -.1f, -.6f); Vector3 g; if (c.Ground(mouth + got.q * Vector3.back * .4f, out g) && g.y > c.waterline + .2f) { Undo(); continue; } falls.Add(new[] { mouth, new Vector3(mouth.x, c.waterline, mouth.z), got.q * Vector3.back }); n--; }
        }
        /// A bare island: stone that dripped from the roof, boulders, and far in some crystal
        void Skerry(Room r)
        {
            if (P(.35f)) for (int i = 0; i < 10; i++) { Vector3 p; if (Spot(r, .3f, .8f, out p) && Stand("rv_lamp_floor", p, Rf(0, 360), 1, .3f)) { Light(p + Vector3.up * .8f, "lantern", 1.3f, things.Count - 1, P(.5f * r.depth)); break; } }
            Boulders(r, Ri(1, 5), .5f, 1.1f); for (int i = 0, n = Ri(0, 3); i < 12 && n > 0; i++) { Vector3 p; if (Spot(r, .4f, .95f, out p) && Rock("fs_mite_" + Any("a", "b"), p, Rf(0, 360), Rf(.7f, 1), .3f)) n--; } if (r.depth > .45f && P(.6f)) Crystals(r, Ri(1, 3), 1);
        }
        /// A natural grotto at the end of a tunnel: columns from the floor to the roof, and crystal
        void Cistern(Room r)
        {
            int n = Ri(1, 4); for (int i = 0; i < 24 && n > 0; i++) { Vector3 p, g, h; if (!Spot(r, .3f, .8f, out p) || !c.Ground(p + Vector3.up, out g) || !c.Ceiling(g + Vector3.up, out h)) continue; string m = Any("fs_column_a", "fs_column_b"); float k = (h.y - g.y + .35f) / 4.25f; if (k < .75f || k > 1.7f || !Rock(m, p, Rf(0, 360), 1, .5f)) continue; var t = things[things.Count - 1]; k = (h.y - t.p.y + .25f) / 4.25f; t.s = new Vector3(1, k, 1); var l = lots[lots.Count - 1]; l.y1 = h.y; lots[lots.Count - 1] = l; n--; }
            Crystals(r, Ri(1, 4), 1.1f); Boulders(r, Ri(1, 4), .5f, .9f); foreach (var d in Quiet(r)) if (WallLamp(r.pos + Vector3.up * 2.2f, d, r.R * 1.7f, false, .3f + .5f * r.depth)) break; for (int i = 0; i < 6; i++) Drip(r.At(Rf(0, 6.283f), Rf(.2f, .8f)), 2.4f, true);
        }
        /// Behind a sump: nobody took anything from here
        void Hoard(Room r) { Crystals(r, Ri(4, 7), 1.3f); Boulders(r, Ri(1, 4), .5f, .9f); for (int i = 0; i < 10; i++) Drip(r.At(Rf(0, 6.283f), Rf(.1f, .85f)), 2.4f, true); }
    }
}
