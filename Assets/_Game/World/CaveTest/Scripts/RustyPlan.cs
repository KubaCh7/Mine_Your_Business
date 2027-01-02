// The furnishing of Rusty Vein. Every rule starts from what the miners used a place for (Room.use), not from a list of
// things drawn by chance: timber where a drift needs holding up, a track where the cart runs, tools where somebody dug.
// The farther from the train, the fewer lamps still burn, and the more crystal shines in the walls.
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    public partial class CavePlan
    {
        public const float Gauge = .9f;
        /// Where the timber frames stand (for the events that make them creak)
        public readonly List<int> frames = new List<int>();

        public void Rusty()
        {
            foreach (var t in c.tunnels) if (t.way == Way.Bridge) Span(t);
            Reserve();
            // a lantern at the end of every bridge: from the other side of the dark it says where the way goes on
            foreach (var t in c.tunnels) if (t.way == Way.Bridge) for (int e = 0; e < 2; e++) { var p = e == 0 ? t.p0 : t.p1; var d = Flat(e == 0 ? t.p0 - t.p1 : t.p1 - t.p0); if (e == 1 && P(.4f)) continue; for (int k = -1; k <= 1; k += 2) if (Stand("rv_lamp_floor", p + d * 1.5f + Side(d) * (k * 1.6f), Rf(0, 360), 1, -9, .4f)) { var l = things[things.Count - 1]; Light(l.p + size("rv_lamp_floor").lamp + Vector3.up * .25f, "lantern", 1.5f, things.Count - 1); break; } }
            Track(); Timber(); foreach (var s in c.shafts) Hoist(s);
            foreach (var r in c.rooms)
            {
                if (r == c.station || r.pocket) continue; if (r == c.vault) { Grotto(r); continue; }
                if (r.open) { Ledge(r); continue; }
                switch (r.use) { case RoomUse.Junction: Junction(r); break; case RoomUse.Stope: Stope(r); break; case RoomUse.Face: Face(r); break; case RoomUse.Hall: Heart(r); break; case RoomUse.Shaft: ShaftRoom(r); break; default: Crosscut(r); break; }
            }
            Stories(); foreach (var r in c.rooms) if (r != c.station) Rubble(r); foreach (var s in c.shafts) Pocket(s); foreach (var t in c.tunnels) Crumbs(t);
        }

        /// Places other parts of the world use: the platform, the holes, the ends of bridges and everything a player has to work with
        void Reserve()
        {
            for (float s = -c.railA; s <= c.railB; s += 2) Keep("platform", c.railP + c.railF * s + c.railD * 1.5f, 3.4f, -1, 5);
            foreach (var s in c.shafts) Keep("landing", s.floor, 1.6f, -.5f, 3); foreach (var s in c.shafts) Keep("shaft", s.top + (s.top - s.mouth).normalized * 1.7f, .7f, -.5f, 2.4f);
            foreach (var t in c.tunnels) { if (t.bar != Bar.None && t.way != Way.Bridge) { Keep("obstacle", t.p0, 1.6f); Keep("obstacle", t.p1, 1.6f); Keep("obstacle", t.mid, 2); } else if (t.way == Way.Bridge) { Keep("bridge", t.p0, 1, -.5f, 2); Keep("bridge", t.p1, 1, -.5f, 2); } }
            foreach (var s in c.secrets) { Keep("weak wall", s.wall - s.dir * 1.2f, 1.3f); }
        }

        // ---------- the haulage drift ----------

        void Track()
        {
            var l = c.track; if (l.Count < 2) return; var sleeper = new[] { "rv_sleeper_a", "rv_sleeper_b", "rv_sleeper_c" }; float top = size("rv_sleeper_a").max.y - .02f;
            for (int i = 0; i < l.Count; i++)
            {
                Vector3 a = l[Mathf.Max(0, i - 1)], b = l[Mathf.Min(l.Count - 1, i + 1)]; var d = (b - a).normalized; float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, tilt = -Mathf.Atan2(d.y, Mathf.Sqrt(d.x * d.x + d.z * d.z)) * Mathf.Rad2Deg;
                Add(sleeper[Ri(0, 3)], l[i], Quaternion.Euler(tilt, yaw + Rf(-3, 3) + (P(.5f) ? 180 : 0), 0), Vector3.one).solid = false; if (i == l.Count - 1) break;
                // two rails from this point to the next, each as long as its side of the bend
                Vector3 n = Side(Flat(d)), e = l[i + 1], c2 = l[Mathf.Min(l.Count - 1, i + 2)]; var n2 = Side(Flat(c2 - l[i])); if (i + 2 >= l.Count) n2 = Side(Flat(e - l[i]));
                for (int k = -1; k <= 1; k += 2) { var p = l[i] + n * (k * Gauge * .5f) + Vector3.up * top; var q = e + n2 * (k * Gauge * .5f) + Vector3.up * top; var v = q - p; float long_ = v.magnitude; Add("rv_rail", (p + q) * .5f, Quaternion.Euler(-Mathf.Atan2(v.y, Mathf.Sqrt(v.x * v.x + v.z * v.z)) * Mathf.Rad2Deg, Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg, 0), new Vector3(1, 1, long_ + .02f)).solid = false; }
            }
            var first = Flat(l[1] - l[0]); var last = Flat(l[l.Count - 1] - l[l.Count - 2]); End(l[0], first); End(l[l.Count - 1], -last);
            // the sign beside the track, where the train waits. An ore bin stood here once: the sign keeps the room the bin took, so the seeds still give the same caves and ore
            for (int i = 3; i < 14; i++) { var d = Flat(l[i + 1] - l[i]); bool ok = false; for (int k = -1; k <= 1 && !ok; k += 2) { Lot lot; Vector3 g; if (Cave.Old) ok = Stand("rv_bin", l[i] + Side(d) * (k * 2.3f), Facing(Side(d) * -k), 1, -9, .6f); else if (ok = Fits("ore sign", size("rv_bin"), l[i] + Side(d) * (k * 2.3f), Facing(Side(d) * -k), 1, -9, .6f, out lot, out g)) { lots.Add(lot); Point(g, -d, Side(d) * -k); } } if (ok) break; }
        }
        /// Buffer stop: the front of the model looks along the track
        void End(Vector3 p, Vector3 along) { var q = p - along * .3f; float yaw = Facing(along); lots.Add(Around("rv_track_end", size("rv_track_end"), q, yaw, Vector3.one)); Add("rv_track_end", q, Quaternion.Euler(0, yaw, 0), Vector3.one); }

        // ---------- bridges ----------

        /// Half of the hole in a torn bridge. Whoever stands at its edge still reaches the rope in the middle.
        public const float Hole = 2.1f;
        /// Spans of planks between the two edges, on timber legs where rock is near below, with ropes to hold on to
        void Span(Tunnel t)
        {
            Vector3 a = t.p0, b = t.p1; float l = Dist2(a, b); int n = Mathf.Max(2, Mathf.RoundToInt(l / 2)); float cut = t.bar == Bar.Gap ? Hole / l : 0; string[] deck = { "rv_bridge_a", "rv_bridge_b", "rv_bridge_c" }; int first = things.Count;
            // a torn bridge is built from both edges up to the hole
            if (cut > 0) { Row(t, 0, .5f - cut, l, deck, true); Row(t, 1, .5f + cut, l, deck, true); } else Row(t, 0, 1, l, deck, false);
            for (int e = 0; e < 2; e++) { var p = t.Deck(e); var away = Flat(e == 0 ? a - b : b - a); Add("rv_bridge_end", p + away * .02f, Quaternion.Euler(0, Mathf.Atan2(-away.x, -away.z) * Mathf.Rad2Deg, 0), Vector3.one); }
            for (float x = 3; x < l - 2; x += 5)
            {
                float k = x / l; if (cut > 0 && Mathf.Abs(k - .5f) < cut + .6f / l) continue; var p = t.Deck(k) + Vector3.down * .2f; Vector3 g; if (!c.March(p + Vector3.down * .3f, Vector3.down, 16, out g)) continue; var d = Flat(b - a);
                Add("rv_bridge_leg", p, Quaternion.Euler(0, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 0), new Vector3(1, p.y - g.y + .35f, 1));
            }
            for (int i = first; i < things.Count; i++) things[i].span = t;
        }
        void Row(Tunnel t, float from, float to, float l, string[] deck, bool torn)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(to - from) * l / 2)); for (int i = 0; i < n; i++)
            {
                Vector3 p = t.Deck(Mathf.Lerp(from, to, i / (float)n)), q = t.Deck(Mathf.Lerp(from, to, (i + 1f) / n)), v = q - p; float yaw = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg, tilt = -Mathf.Atan2(v.y, Mathf.Sqrt(v.x * v.x + v.z * v.z)) * Mathf.Rad2Deg; var turn = Quaternion.Euler(tilt, yaw, 0); var s = new Vector3(1, 1, v.magnitude / 2);
                bool last = torn && i == n - 1; Add(last ? "rv_bridge_torn" : deck[Ri(0, 3)], (p + q) * .5f, turn, s); if (!last) Add("rv_bridge_rope", (p + q) * .5f, turn, s).solid = false;
            }
        }

        // ---------- timber ----------

        /// Frames hold up every drift the miners cut: close together on the haulage drift, farther apart in the side drifts, and more of them broken the deeper it gets
        void Timber()
        {
            foreach (var t in c.tunnels)
            {
                if (t.way != Way.Gorge || t.tight || t.bar != Bar.None && t.bar != Bar.Steam || t.a == c.station && !t.haul || t.b == c.station && !t.haul) continue;
                bool wide = t.a == c.station || t.b == c.station; if (wide) continue; string kind = t.haul ? "rv_frame_l" : t.width >= 3.9f ? "rv_frame_m" : "rv_frame_s"; float step = t.haul ? 4.6f : 6, inner = t.haul ? 2.1f : t.width >= 3.9f ? 1.6f : 1.2f, tall = t.haul ? 3.2f : t.width >= 3.9f ? 2.8f : 2.4f;
                float depth = (t.a.depth + t.b.depth) * .5f, run = step * .6f, dark = Rf(4, 9), every = t.haul ? 14 : 20; string style = P(.5f) ? "_a" : "_b"; Vector3 wire = Vector3.zero; bool wired = false; int lampSide = P(.5f) ? 1 : -1;
                for (int i = Mathf.Max(1, t.from + 1); i < t.to; i++)
                {
                    float l = Vector3.Distance(t.pts[i], t.pts[i - 1]); run += l; dark += l; if (run < step) continue;
                    var d = Flat(t.pts[i + 1] - t.pts[i - 1]); var s = Side(d); var p = t.pts[i]; if (!Holds(ref p, s, inner, tall)) continue;
                    bool near = false; foreach (var h in c.hides) if (Dist2(h[0], p) < inner + 2.2f) near = true; if (near) continue;
                    float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg + (P(.5f) ? 180 : 0); var turn = Quaternion.Euler(0, yaw, 0);
                    var post = new Lot[2]; bool ok = true; for (int k = 0; k < 2; k++) { var q = p + s * ((inner + .15f) * (k * 2 - 1)); post[k] = new Lot { what = "timber", x = q.x, z = q.z, a = .2f, b = .3f, c = 1, y0 = p.y - .4f, y1 = p.y + tall }; if (!Clear(post[k])) ok = false; } if (!ok) continue;
                    run = 0; lots.Add(post[0]); lots.Add(post[1]); bool broken = P(.03f + .12f * depth); string model = kind + (broken ? "_broken" : style); Add(model, p, turn, Vector3.one); frames.Add(things.Count - 1);
                    // the lamp hangs on the frame, and the cable runs along from frame to frame
                    var hook = p + s * (inner * .8f * lampSide) + Vector3.up * (tall - .12f); if (wired && Dist2(wire, hook) < step * 1.9f) cables.Add(new[] { wire, hook }); wire = hook; wired = true;
                    if (dark > every && !broken) { dark = 0; var lamp = p + turn * size(model).lamp; Add("rv_lamp_hang", lamp, Quaternion.Euler(0, Rf(0, 360), 0), Vector3.one).solid = false; Light(lamp + size("rv_lamp_hang").lamp + Vector3.down * .1f, "lamp", t.haul ? 1 : .85f, things.Count - 1, P(.08f + .55f * depth)); }
                }
            }
        }
        /// Does a frame touch both walls here? Moves it to the middle of the drift.
        bool Holds(ref Vector3 p, Vector3 s, float inner, float tall)
        {
            Vector3 g, a, b, r; if (!c.Ground(p + Vector3.up * 1.4f, out g)) return false; var e = g + Vector3.up * 1.4f; if (!c.March(e, s, 6, out a) || !c.March(e, -s, 6, out b)) return false; float l = Dist2(a, e), k = Dist2(b, e); if (l + k > inner * 2 + 1.9f || l + k < inner * 2 + .1f) return false;
            p = g + s * Mathf.Clamp((l - k) * .5f, -.4f, .4f); if (!c.Ceiling(g + Vector3.up * 1.4f, out r) || r.y - g.y > tall + 1.5f || r.y - g.y < tall - .1f) return false;
            Vector3 f; for (int i = -1; i <= 1; i += 2) if (!c.Ground(p + s * (i * inner) + Vector3.up * 1.2f, out f) || Mathf.Abs(f.y - g.y) > .38f) return false; return true;
        }

        // ---------- the rope shaft ----------

        void Hoist(Shaft s)
        {
            var d = Flat(s.top - s.mouth); float yaw = Facing(d); var p = s.mouth; p.y = s.host.pos.y; Vector3 g; float low = p.y; for (int i = 0; i < 8; i++) if (c.Ground(p + Dir(i * .785f) * (s.radius + .7f) + Vector3.up * 1.4f, out g)) low = i == 0 ? g.y : Mathf.Min(low, g.y); p.y = low + .02f;
            float k = Mathf.Max(1, (s.radius + .3f) * 2 / 3.3f); lots.Add(Around("rv_collar", size("rv_collar"), p, yaw, new Vector3(k, 1, k))); Add("rv_collar", p, Quaternion.Euler(0, yaw, 0), new Vector3(k, 1, k)); Add("rv_winch", p, Quaternion.Euler(0, yaw, 0), new Vector3(k, 1, k));
            Light(p + Vector3.up * 3, "lantern", 1.3f); Light(s.floor + Vector3.up * 2.2f, "crysa", 1.4f);
        }
        void ShaftRoom(Room r)
        {
            WallLamps(r, 2, .2f); Boulders(r, 3, .5f, .9f); Shaft s = null; foreach (var x in c.shafts) if (x.host == r) s = x; if (s != null) Against("rv_face_b", r.pos + Vector3.up * 1.3f, Flat(r.pos - s.mouth), 14, .1f, .1f);
        }
        /// The pocket at the bottom: nobody has been here for years, crystal all over
        void Pocket(Shaft s)
        {
            var r = s.room; int n = Ri(4, 7); for (int i = 0, left = n; i < n * 6 && left > 0; i++) { Vector3 p; if (Spot(r, .55f, .95f, out p) && Rock("cv_crystal_" + Any("a", "a", "b", "b", "c"), p, Rf(0, 360), Rf(.8f, 1.1f), -99)) { left--; if (left % 2 == 0) Light(p + Vector3.up * 1.2f, "crysa", 1.1f); } }
            for (int i = 0; i < 8; i++) { Vector3 p; if (Spot(r, .6f, .98f, out p)) Rock("cv_boulder_" + Any("a", "b", "c"), p, Rf(0, 360), Rf(.7f, 1), -99); }
        }

        /// Up the ladder: a cavity full of crystal that the miners never told anybody about
        void Grotto(Room r) { Crystals(r, Ri(6, 9), 1.1f); Boulders(r, Ri(2, 4), .5f, .9f); }

        // ---------- the rooms ----------

        bool Spot(Room r, float q0, float q1, out Vector3 p) { for (int i = 0; i < 12; i++) if (c.Ground(r.At(Rf(0, 6.283f), Rf(q0, q1)) + Vector3.up * 2.4f, out p) && Mathf.Abs(p.y - r.pos.y) < 2.4f) return true; p = r.pos; return false; }
        /// Directions to the walls that no passage leaves through, the one farthest from all passages first
        List<Vector3> Quiet(Room r)
        {
            var ways = new List<Vector3>(); foreach (var t in c.tunnels) if (t.a == r || t.b == r) { int k = t.a == r ? Mathf.Min(t.from + 1, t.pts.Count - 1) : Mathf.Max(0, t.to - 1); ways.Add(Flat(t.pts[k] - r.pos)); }
            var l = new List<Vector3>(); for (int i = 0; i < 16; i++) l.Add(Dir(i * .3927f + r.yaw)); System.Func<Vector3, float> worst = d => { float m = -1; foreach (var w in ways) m = Mathf.Max(m, Vector3.Dot(w, d)); return m; };
            var key = new List<KeyValuePair<float, Vector3>>(); foreach (var d in l) { float m = worst(d); if (m < .82f) key.Add(new KeyValuePair<float, Vector3>(m + Rf(0, .15f), d)); } key.Sort((a, b) => a.Key.CompareTo(b.Key)); l.Clear(); foreach (var k in key) l.Add(k.Value); return l;
        }
        void WallLamps(Room r, int n, float dead)
        {
            foreach (var d in Quiet(r)) { if (n <= 0) return; Placed got; if (!Fix("rv_lamp_wall", r.pos + Vector3.up * 2.3f, d, r.R * 1.6f, out got)) continue; n--; var look = got.q * Vector3.back; Light(got.p + got.q * size("rv_lamp_wall").lamp + look * .25f, "lamp", 1, things.Count - 1, P(dead)); }
        }
        void Boulders(Room r, int n, float small, float big)
        {
            for (int i = 0; i < n * 5 && n > 0; i++) { Vector3 p; if (Spot(r, .72f, .97f, out p) && Rock("cv_boulder_" + Any("a", "b", "c", "d", "e"), p, Rf(0, 360), Rf(small, big))) n--; }
        }
        void Crystals(Room r, int n, float glow)
        {
            for (int i = 0; i < n * 6 && n > 0; i++) { Vector3 p; if (!Spot(r, .78f, .98f, out p) || !Rock("cv_crystal_" + (r.R > 12 ? Any("b", "c", "d") : Any("a", "b")), p, Rf(0, 360), Rf(.75f, 1.05f))) continue; n--; Light(p + Vector3.up * 1.3f, "crysa", glow); }
        }

        /// Junction on the haulage drift: lit, and a sign tells where the side drifts go
        void Junction(Room r)
        {
            bool first = c.haul.Count > 0 && r == c.haul[0]; Hang("rv_lamp_hang", r.pos + Side(Flat(c.station.pos - r.pos)) * 2.8f, "lamp", 1.15f, !first && P(.45f * r.depth)); WallLamps(r, first ? 2 : 1, .5f * r.depth); var q = Quiet(r); int left = 1;
            foreach (var d in q) { if (left == 0) break; if (Against("rv_sign_" + Any("a", "b", "c", "d", "e", "f"), r.pos + Vector3.up * 1.3f, d, r.R * 1.6f, .35f)) left--; }
            if (first) foreach (var d in q) if (Against("rv_face_b", r.pos + Vector3.up * 1.3f, d, r.R * 1.6f, .15f)) break; if (P(.4f)) foreach (var d in q) if (Against("rv_crib", r.pos + Vector3.up * 1.3f, d, r.R * 1.6f, .5f)) break;
        }
        /// Crossing of two side drifts: bare rock and one lamp at most
        void Crosscut(Room r) { if (P(.75f)) WallLamps(r, 1, .15f + .5f * r.depth); Boulders(r, Ri(1, 4), .5f, .9f); if (r.depth > .55f && P(.35f)) Crystals(r, 1, .7f); }

        /// Worked-out chamber: cribs of timber carry the roof, the ore went down a chute
        void Stope(Room r)
        {
            WallLamps(r, 2, .5f * r.depth); int cribs = Ri(1, 4); for (int i = 0; i < 20 && cribs > 0; i++) { Vector3 p; if (Spot(r, .3f, .65f, out p) && Crib(p, r.yaw * -Mathf.Rad2Deg + Rf(-5, 5))) cribs--; }
            if (P(.6f)) foreach (var d in Quiet(r)) if (Against("rv_chute", r.pos + Vector3.up * 1.3f, d, r.R * 1.6f, .05f, .3f, .45f)) break; Boulders(r, Ri(3, 6), .6f, 1.1f); if (r.depth > .45f) Crystals(r, Ri(1, 3), .8f);
        }
        /// Cribs piled up to the roof
        bool Crib(Vector3 p, float yaw)
        {
            Vector3 g, r; if (!c.Ground(p + Vector3.up * 1.5f, out g) || !c.Ceiling(g + Vector3.up, out r)) return false; float h = r.y - g.y; if (h < 2.5f || h > 9) return false; if (!Stand("rv_crib", p, yaw, 1, .4f)) return false; var foot = things[things.Count - 1]; float tall = size("rv_crib").max.y - .03f; int n = Mathf.CeilToInt((h + .1f) / tall); var l = lots[lots.Count - 1]; l.y1 = r.y; lots.RemoveAt(lots.Count - 1); bool free = Clear(l); lots.Add(l); if (!free) { lots.RemoveAt(lots.Count - 1); things.RemoveAt(things.Count - 1); return false; }
            for (int i = 1; i < n; i++) Add("rv_crib", foot.p + Vector3.up * (tall * i), Quaternion.Euler(0, yaw + i % 2 * 90 + Rf(-2, 2), 0), Vector3.one); return true;
        }
        /// A dead end: somebody dug here last. Tools at the wall opposite the way in, a lamp, broken rock
        void Face(Room r)
        {
            var q = Quiet(r); string f = Any("rv_face_a", "rv_face_c", "rv_face_d"); foreach (var d in q) if (Against(f, r.pos + Vector3.up * 1.3f, d, r.R * 1.7f, .02f, .2f, .5f)) { var t = things[things.Count - 1]; var p = t.p + t.q * new Vector3(size(f).max.x + .55f, 0, -.35f); if (Stand("rv_lamp_floor", p, Rf(0, 360), 1, 0)) Light(things[things.Count - 1].p + size("rv_lamp_floor").lamp + Vector3.up * .25f, "lantern", 1.25f, things.Count - 1, P(.25f)); break; }
            Boulders(r, Ri(2, 5), .6f, 1); if (P(.3f + .5f * r.depth)) Crystals(r, 1, .9f);
        }
        /// The Heart: the headframe stands in the biggest hall of the mine, and the walls glow with crystal
        void Heart(Room r)
        {
            for (int i = 0; i < 160; i++) { var p = r.At(Rf(0, 6.283f), Rf(.05f, .62f)); if (Stand("rv_headframe", p, r.yaw * -Mathf.Rad2Deg + 15 * Ri(0, 24), Mathf.Min(1, r.h * .85f / 12.3f) * (1 - .1f * (i / 40)), .5f, 1.3f)) { var t = things[things.Count - 1]; Light(t.p + Vector3.up * 7, "lamp", 1.8f, things.Count - 1); Light(t.p + Vector3.up * 3, "warm", 1.4f, things.Count - 1); break; } }
            WallLamps(r, 4, .4f); Crystals(r, Ri(6, 10), 1.5f); for (int i = 0, n = Ri(2, 4); i < 25 && n > 0; i++) { Vector3 p; if (Spot(r, .35f, .7f, out p) && Rock("cv_slab_" + Any("a", "b", "c"), p, Rf(0, 360), 1, .5f)) n--; } Boulders(r, Ri(8, 13), .8f, 1.5f); foreach (var d in Quiet(r)) if (Against("rv_cart_wreck", r.pos + Vector3.up * 1.3f, d, r.R * 1.6f, .3f, .4f, .5f)) break;
        }
        /// An island in the chasm: bare, one lamp shows that there is something to stand on
        void Ledge(Room r)
        {
            for (int i = 0; i < 12; i++) { Vector3 p; if (Spot(r, .35f, .7f, out p) && Stand("rv_lamp_floor", p, Rf(0, 360), 1, .3f)) { Light(p + Vector3.up * .8f, "lantern", 1.4f, things.Count - 1, P(.2f)); break; } } Boulders(r, Ri(1, 4), .5f, 1);
        }
        /// Two or three small stories per mine, each at most once, so that finding one means something
        void Stories()
        {
            var rooms = c.rooms.FindAll(r => !r.open && (r.use == RoomUse.Face || r.use == RoomUse.Drift) && r.depth > .3f && !r.pocket && r != c.exit && r != c.vault); if (rooms.Count == 0) return;
            foreach (var what in new[] { "rv_skeleton", "rv_canary" }) { if (!P(.7f)) continue; for (int i = 0; i < 8; i++) { var r = rooms[Ri(0, rooms.Count)]; if (what == "rv_canary") { if (Hang(what, r.pos + Dir(Rf(0, 6.283f)) * Mathf.Min(r.rx, r.rz) * .6f, "candle", 0, true)) break; continue; } bool ok = false; foreach (var d in Quiet(r)) if (Against(what, r.pos + Vector3.up * 1.3f, d, r.R * 1.6f, .05f)) { ok = true; break; } if (ok) break; } }
        }

        // ---------- broken rock ----------

        void Rubble(Room r)
        {
            if (r.open) return; int n = Mathf.RoundToInt(r.R * (r.use == RoomUse.Junction ? .5f : .9f)); for (int i = 0; i < n; i++)
            {
                Vector3 at, look, g; float a = (i + Rf(0, 1)) * 6.283f / n; if (!Wall(r.pos + Vector3.up * 1.2f, Dir(a), r.R * 1.7f, out at, out look)) continue; string m = "cv_rubble_" + Any("a", "a", "b", "b", "c"); var p = at + look * (size(m).max.z + .02f); p.y = r.pos.y; if (!c.Ground(p + Vector3.up * 1.2f, out g)) continue; Rock(m, g, Facing(look), 1, .05f);
            }
            for (int i = 0, k = Mathf.RoundToInt(r.rx * r.rz * .05f); i < k; i++) { Vector3 p; if (Spot(r, .3f, .95f, out p) && Vacant(p, .5f)) { var t = Add("cv_pebbles_" + Any("a", "b", "c"), p, Quaternion.Euler(0, Rf(0, 360), 0), Vector3.one); t.solid = false; t.fine = true; } }
        }
        void Crumbs(Tunnel t)
        {
            if (t.way != Way.Gorge || t.a == c.station || t.b == c.station) return;
            for (int i = t.from + 1; i < t.to; i += 2) { if (!P(.45f)) continue; var d = Flat(t.pts[i + 1] - t.pts[i - 1]); var s = Side(d) * (P(.5f) ? 1 : -1); Vector3 at, look; if (!Wall(t.pts[i] + Vector3.up * .7f, s, 5, out at, out look)) continue; string m = "cv_rubble_a"; float gap = t.haul ? -.25f : -.5f; var p = at + look * size(m).max.z * .4f; p.y = t.pts[i].y; Rock(m, p, Facing(look), t.haul ? .8f : .6f, gap - .4f); }
        }
    }
}
