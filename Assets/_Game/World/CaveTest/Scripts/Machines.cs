using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Rzecz, ktorej mozna uzyc klawiszem E. text() == null oznacza, ze akurat nie ma nic do zrobienia.
    public class Use { public Vector3 p; public float r = 2.7f; public System.Func<string> text; public System.Action act; public string icon; public Room room; public bool gone, hidden; /// Przerwa miedzy kolejnymi uzyciami
        public float gap, last; }

    /// Znaki rozpoznawcze hal oraz skrzynki z dynamitem, skarbiec i wyjscie. Za kazdym razem w innych komorach.
    public partial class World
    {
        public readonly List<Use> uses = new List<Use>();
        Use Add(Vector3 p, string icon, Room room, System.Func<string> text, System.Action act, float r = 2.7f) { var u = new Use { p = p, icon = icon, room = room, text = text, act = act, r = r }; uses.Add(u); return u; }

        /// Najblizsza rzecz do uzycia: opis i akcja
        public string Hint(Vector3 p, out System.Action act)
        {
            act = null; string best = null; float bd = 99; if (game.player.Hanging) return "[W] Swing   [SPACE] Let go"; if (game.player.Climbing) return "[W] [S] Climb   [SPACE] Let go"; if (game.player.swing) return null;
            foreach (var u in uses) { if (u.gone || u.gap > 0 && Time.time < u.last + u.gap) continue; float d = (p - u.p).magnitude; if (d > u.r || d > bd) continue; string s = u.text(); if (s == null) continue; bd = d; best = s; act = null; if (s.StartsWith("[E]")) { var v = u; act = () => { v.last = Time.time; v.act(); }; } } if (best != null && act != null) return best; System.Action a2; string s2 = Lift(out a2); if (a2 != null) { act = a2; return s2; } return best;
        }

        /// Czy grunt pod przedmiotem jest rowny? Ustawia wysokosc na najnizszy punkt, zeby nic nie wisialo.
        bool Level_(ref Vector3 p, float r) { Vector3 g; float lo = 1e9f, hi = -1e9f; for (int i = 0; i < 5; i++) { if (!cave.Ground(p + (i == 4 ? Vector3.zero : Dir(i * 1.571f) * r) + Vector3.up * 1.4f, out g)) { if (i == 4) return false; continue; } lo = Mathf.Min(lo, g.y); hi = Mathf.Max(hi, g.y); } if (hi - lo > .8f) return false; p.y = Mathf.Lerp(lo, hi, .3f); return true; }
        /// Stawia maszyne pod losowa sciana komory, przodem do srodka
        GameObject Machine(string n, Room r, float off, out Vector3 at)
        {
            Vector3 c, a, w, g; at = r.pos; if (!cave.Ground(r.pos + Vector3.up * 2, out c)) return null; float t = Rf(0, 6.283f);
            for (int i = 0; i < 18; i++)
            {
                if (!Wall(c + Vector3.up * 1.3f, Dir(t + i * 2.4f), r.R * 1.7f, out a, out w) || !cave.Ground(a + w * (off + .4f), out g) || Mathf.Abs(g.y - r.pos.y) > 2.6f) continue; var p = new Vector3(a.x, g.y, a.z) + w * off; float rad = Radius(n, 1) + .5f, tall = Mathf.Min(2.7f, Props.mesh[n].bounds.size.y); for (int j = 0; j < 16 && (cave.Sample(p + Vector3.up * .5f) < .3f || cave.Sample(p + Vector3.up * tall * .5f) < .3f || cave.Sample(p + Vector3.up * tall * .92f) < .1f); j++) p += w * .16f; if (cave.Sample(p + Vector3.up * .5f) < .25f || !Level_(ref p, rad * .6f)) continue; if (!Free(p + w * .5f, rad, .3f) || cave.Normal(g + Vector3.up * .2f).y < .85f || Clash(n, p, Yaw(-w), 1)) continue;
                var o = Put(n, p + Vector3.down * .04f, Yaw(-w)); Claim(n, p, Yaw(-w), 1); if (Hollow.Contains(n)) Props.Solid(o, false); else Props.Box(o); at = p + w * .9f; Take(p + w * .6f, rad + .5f); return o;
            }
            if (r.open) for (int i = 0; i < 26; i++)
                {
                    float rad = Radius(n, 1) + .4f; if (!cave.Spot(r, .1f, .72f, out g) || !Firm(g, Mathf.Min(1.3f, rad)) || !Free(g, rad, .2f) || cave.Normal(g + Vector3.up * .2f).y < .85f) continue; var to = Dir(Rf(0, 6.283f)); foreach (var e in cave.tunnels) if (e.a == r || e.b == r) { to = Flat(e.pts[e.a == r ? Mathf.Min(3, e.pts.Count - 1) : Mathf.Max(0, e.pts.Count - 4)] - g); break; }
                    var o = Put(n, g + Vector3.down * .05f, Yaw(-to)); if (Hollow.Contains(n)) Props.Solid(o, false); else Props.Box(o); at = g + to * (rad * .8f + .5f); Take(g, rad + .4f); return o;
                }
            return null;
        }
        List<Room> Pool(System.Predicate<Room> ok) { var l = cave.rooms.FindAll(r => r.kind != RoomKind.Station && r.kind != RoomKind.Vault && r.kind != RoomKind.Exit && !r.pocket && ok(r)); for (int i = l.Count - 1; i > 0; i--) { int k = cave.Ri(0, i + 1); var x = l[i]; l[i] = l[k]; l[k] = x; } return l; }

        void WaterLevel() { if (T != CaveType.FloodedShaft) return; water = waterTarget = cave.waterline; WaterMesh(); }
        void Machines()
        {
            var pool = Pool(r => r.kind != RoomKind.Landmark); int k = 0; Vector3 at; GameObject o;
            System.Func<Room> next = () => k < pool.Count ? pool[k++] : pool[cave.Ri(0, pool.Count)];
            if (Wet) foreach (var z in cave.zones) for (int i = 0; i < 5; i++) { var q = z.At(Rf(0, 6.283f), Rf(.2f, .8f)); q.y = water; if (cave.Sample(q) < 2 || cave.Sample(q + Vector3.down * 2) < .5f) continue; var b = Put(P(.65f) ? "buoy" : "boat", q, Rf(0, 360)); b.AddComponent<Floater>().w = this; if (i < 3) Shine(q + Vector3.up * .5f, "river", 1.6f, null).haze = 6; }
            // skrzynki z dynamitem
            for (int i = 0, n = 0, want = cave.Ri(2, 5); i < 12 && n < want; i++) { var r = next(); o = Machine("dynabox", r, .7f, out at); if (!o) continue; n++; Use u = null; var box = o; u = Add(at, "tnt", r, () => "[E] Take 2 dynamite", () => { game.sticks += 2; game.Note("+2 dynamite", 2.5f); u.gone = true; Destroy(box); }); }
        }

        // ---------- znaki rozpoznawcze ----------
        void Landmark()
        {
            Vector3 g; cave.Ground(cave.landmark.pos + Vector3.up * 3, out g); float y = Rf(0, 360); var q = Quaternion.Euler(0, y, 0);
            if (Fung) { var m = Put("motherm", g, y, 1.15f); var c = m.AddComponent<CapsuleCollider>(); c.radius = 2.4f; c.height = 17; c.center = Vector3.up * 8; Take(g, 5); Shine(g + Vector3.up * 13.5f, "glow", 5, m); Shine(g + q * new Vector3(5, 3, 2), "warm", 1.1f, null); Grove(); return; }
            Heart(g); Shine(g + q * new Vector3(5, 3, 4), "warm", 1, null); if (Rust) Rails();
            else
            {
                // tama w scianie przepasci
                var z = cave.zones[0]; for (int i = 0; i < 40; i++) { float an = Rf(0, 6.283f); var from = z.At(an, .6f); from.y = water + 3; Vector3 a, n; if (cave.Sample(from) < .5f || !Wall(from, Flat(z.At(an, 1) - z.At(an, 0)), 40, out a, out n)) continue; bool free = true; float half = Props.mesh["dam"].bounds.size.x * .75f + 2.5f; for (float s = -1; s <= 1; s += .125f) { var e = a + Vector3.Cross(Vector3.up, n) * s * half + n * 1.5f; e.y = water + 2; if (cave.PathDist(e) < 1.5f) free = false; foreach (var r in z.rooms) if (Flat2(r.pos, e) < r.R + 1.5f) free = false; } if (!free) continue; var d = Put("dam", new Vector3(a.x, water - 5, a.z) + n * .5f, Yaw(-n), 1.5f); Take(a, half); Props.Solid(d, false); Shine(a + n * 7 + Vector3.up * 5, "lamp", 2.4f, null).f = Flick.Steady; break; }
            }
        }
        /// Tory: ze stacji na wielka wyspe i dalej do windy. Na mostach leza na palach.
        void Rails()
        {
            var a = cave.Route(cave.station, cave.landmark); a.AddRange(cave.Route(cave.landmark, cave.exit)); var at = cave.station; var raw = new List<Vector3>(); System.Action<Vector3> ground = p => { Vector3 g; if (cave.Ground(p + Vector3.up * 1.6f, out g) && Mathf.Abs(g.y - p.y) < 2.5f) raw.Add(g); };
            foreach (var t in a)
            {
                bool fwd = t.a == at; at = fwd ? t.b : t.a; if (t.way == Way.Bridge) { onTrack.Add(t); Vector3 s = fwd ? t.a.pos : t.b.pos, e = fwd ? t.b.pos : t.a.pos, p0 = fwd ? t.p0 : t.p1, p1 = fwd ? t.p1 : t.p0; for (float k = 0; k < 1; k += .25f) ground(Vector3.Lerp(s, p0, k)); int n = Mathf.Max(3, Mathf.RoundToInt((p1 - p0).magnitude / 1.5f)); for (int i = 0; i <= n; i++) raw.Add(t.Deck(fwd ? i / (float)n : 1 - i / (float)n) + Vector3.up * .04f); for (float k = .25f; k <= 1; k += .25f) ground(Vector3.Lerp(p1, e, k)); }
                else for (int i = 0; i < t.pts.Count; i++) ground(t.pts[fwd ? i : t.pts.Count - 1 - i]);
            }
            var c = cave.landmark.pos; for (int i = 0; i < raw.Count; i++) { var o = raw[i] - c; o.y = 0; if (o.magnitude < 7 && Mathf.Abs(raw[i].y - c.y) < 4) { if (o.sqrMagnitude < .01f) o = Vector3.right; raw[i] = new Vector3(c.x, raw[i].y, c.z) + o.normalized * 7; } }
            float left = 0; for (int i = 1; i < raw.Count; i++) { float L = Vector3.Distance(raw[i], raw[i - 1]); if (L < .01f) continue; float d = left; while (d < L) { var p = Vector3.Lerp(raw[i - 1], raw[i], d / L); if ((track.Count == 0 || Vector3.Distance(track[track.Count - 1], p) > 1) && (p - warmSpot).magnitude > 6) track.Add(p); d += 2; } left = d - L; }
            for (int k = 0; k < 3; k++) for (int i = 1; i < track.Count - 1; i++) { var m = (track[i - 1] + track[i + 1]) * .5f; float lo = track[i].y; track[i] = Vector3.Lerp(track[i], m, .5f); Vector3 g; if (cave.Ground(track[i] + Vector3.up * 1.2f, out g) && g.y > lo - 1.5f) lo = g.y; track[i] = new Vector3(track[i].x, Mathf.Max(track[i].y, lo), track[i].z); }
            for (int i = 1; i < track.Count; i++) { var d = track[i] - track[i - 1]; if (d.sqrMagnitude < .01f) continue; Take(track[i], 1); if (i > 6 && P(.03f)) continue; props++; Props.Put("rail", (track[i] + track[i - 1]) * .5f + Vector3.up * .02f, Quaternion.LookRotation(d), new Vector3(1, 1, d.magnitude / 2 + .02f), deco, false); }
            if (track.Count > 14) { var d = Flat(track[13] - track[12]); Vector3 g; if (cave.Ground(track[12] + Vector3.Cross(d, Vector3.up) * 1.6f + Vector3.up * 1.5f, out g) && Mathf.Abs(g.y - track[12].y) < 1.5f) Put("sign_cart", g, Yaw(d) + 8); }
        }
        /// Grzybnia: wielkie grzyby rosna z dna przepasci az ponad wyspy, na wyspach mniejsze, a na dnie trampoliny z powrotem na gore
        void Grove()
        {
            Vector3 p, c, g; float t; var tall = new[] { 11.5f, 8.6f, 15f, 5.4f };
            foreach (var z in cave.zones)
            {
                Hue(z.rooms[0]); int want = Mathf.RoundToInt(z.a * z.b / 210), lit = 0; for (int i = 0; i < 90 && want > 0; i++)
                {
                    p = z.At(Rf(0, 6.283f), Rf(.1f, .92f)); if (!cave.Ground(new Vector3(p.x, z.floor + 8, p.z), out g) || !cave.Ceiling(g + Vector3.up * 2, out c)) continue; int k = cave.Ri(0, 3); float s = Mathf.Min(Rf(1.1f, 2.5f), (c.y - g.y) * .8f / tall[k]), cap = tall[k] * s * .42f, y = g.y + tall[k] * s; if (s < .7f) continue; bool ok = true;
                    foreach (var r in cave.rooms) if (Flat2(r.pos, g) < r.R * (y > r.pos.y - 1 ? 1 : 1.3f) + (y > r.pos.y - 2 && y < r.pos.y + 9 ? cap : 1.5f)) ok = false; foreach (var e in cave.tunnels) for (int j = 1; j < e.pts.Count && ok; j++) if (Cave.Near(g, e.pts[j - 1], e.pts[j], out t) < (Mathf.Abs(Mathf.Lerp(e.pts[j - 1].y, e.pts[j].y, t) - y + 1) < 5 ? cap + 1.5f : 2.6f)) ok = false; if (!ok) continue;
                    var o = Put("mush" + k, g + Vector3.down * .3f, Rf(0, 360), s, 4); var q = o.AddComponent<CapsuleCollider>(); q.radius = .85f; q.height = tall[k] * .7f; q.center = Vector3.up * tall[k] * .32f; Take(g, 1.6f * s); plots.Add(Lot(g, 0, 0, 0, 1.1f * s, 1.1f * s, 0, tall[k] * s * .6f)); want--; if (lit++ % 2 == 0) { if (P(.3f)) Hue(z.rooms[cave.Ri(0, z.rooms.Count)]); Shine(g + Vector3.up * tall[k] * s * .62f, "glow", 1.6f + s * 1.6f, o); }
                }
                // z dna mozna wyskoczyc na wyspe
                if (z.bottom != Bottom.Abyss) { int jumps = 2; foreach (var r in z.rooms) for (int i = 0; i < 8 && jumps > 0; i++) { var d = Dir(Rf(0, 6.283f)); var e = cave.Edge(r, d); if (!cave.Ground(new Vector3(e.x, z.floor + 7, e.z) + d * Rf(3, 5), out g) || cave.PathDist(e) < 1 || Mathf.Abs(e.y - g.y) > 15) continue; Bouncer(g, Mathf.Sqrt(36 * (e.y - g.y + 2.4f))); jumps--; break; } }
            }
            foreach (var r in cave.rooms)
            {
                Hue(r); if (r == cave.station || r == cave.landmark) continue; bool wide = !r.open && r.R > 9.5f; int n = r.open ? cave.Ri(1, 4) : wide ? Mathf.RoundToInt(r.R * r.R / 26) : cave.Ri(1, 3), lit = 0;
                for (int i = 0; i < n; i++)
                {
                    if (!cave.Spot(r, .3f, .85f, out p) || !cave.Ceiling(p + Vector3.up, out c)) continue; int k = cave.Ri(0, 4); float s = Mathf.Min(wide ? Rf(.4f, 1.35f) : Rf(.35f, .85f), (c.y - p.y) * .8f / tall[k]); if (s < .2f || !Free(p, .7f + 1.4f * s, .7f)) continue;
                    var o = Put("mush" + k, p + Vector3.down * .15f, Rf(0, 360), s, 4); var q = o.AddComponent<CapsuleCollider>(); q.radius = .85f; q.height = tall[k] * .7f; q.center = Vector3.up * tall[k] * .32f; Take(p, .7f + 1.2f * s); plots.Add(Lot(p, 0, 0, 0, 1.1f * s, 1.1f * s, 0, tall[k] * s * .6f)); if (lit++ < (wide ? 3 : 1)) Shine(p + Vector3.up * tall[k] * s * .60f, P(.25f) ? "warm" : "glow", .9f + 1.6f * s, o);
                }
                for (int i = 0; i < (wide ? 9 : 3); i++) if (cave.Spot(r, .3f, .98f, out p)) Drop("mclus", p, Rf(0, 360), Rf(.45f, 1.1f), .1f);
                if ((r.open || wide) && spores.Count < 5 && P(.4f) && cave.Spot(r, .3f, .7f, out p)) { var o = Drop("sporev", p, Rf(0, 360), 1.2f, .5f); if (o) spores.Add(o.transform.position); }
                if ((r.open || wide) && P(.4f)) for (int i = 0; i < 12; i++) if (cave.Spot(r, .1f, .6f, out p) && Free(p, 1.8f, -99) && Firm(p, 1.4f)) { Bouncer(p, 14.5f); if (cave.Ground(p + Dir(i) * 2.8f + Vector3.up * 1.5f, out c) && Mathf.Abs(c.y - p.y) < 1) Drop("sign_bounce", c, Yaw(Flat(r.pos - c)) + 180, 1, .2f); break; }
            }
            if (spores.Count == 0 && cave.Spot(cave.landmark, .5f, .8f, out p)) { var o = Drop("sporev", p, 0, 1.2f, -9, false); if (o) spores.Add(p); }
        }
        public readonly List<float> jumps = new List<float>();
        void Bouncer(Vector3 p, float v) { jumps.Add(v); var b = Put("bounce", p + Vector3.down * .75f, Rf(0, 360), 1.05f); var c = b.AddComponent<CapsuleCollider>(); c.radius = 1.3f; c.height = 2.6f; c.center = Vector3.up * .25f; bouncers.Add(p); Take(p, 2.3f); Claim("bounce", p, 0, 1.05f); Shine(p + Vector3.up * 1.5f, "glow", .6f, b); }

        // ---------- skarbiec i wyjscie ----------
        void ExitRoom(Room r)
        {
            Vector3 g, at; var o = Machine("exitlift", r, 1.6f, out at); if (!o) { cave.Ground(r.pos + Vector3.up * 2, out g); o = Put("exitlift", g, 0); Props.Solid(o, false); at = g; }
            Shine(o.transform.position + Vector3.up * 2.3f, "green", 1.6f, null); r.name = "Emergency exit"; Add(o.transform.position, "exit", r, () => "[E] Ride the lift to the surface", () => { game.Hub(); game.Note("You made it out. Found $" + game.cash + " in total.", 5); }, 3);
        }
        void VaultRoom(Room r)
        {
            Vector3 at; var o = Machine("chest0", r, .8f, out at); if (o) Chest(o, r, cave.Ri(20, 61) * 10); Machine("rack", r, .5f, out at); Machine("sacks", r, .7f, out at); Machine("crate", r, .7f, out at); if (cave.Spot(r, .2f, .5f, out at)) Hang(at, "warm", .8f, false);
        }
        void Chest(GameObject o, Room r, int cash)
        {
            var t = o.transform; Use u = null; u = Add(t.position + t.rotation * new Vector3(0, 0, -.9f), "chest", r, () => "[E] Open the chest", () => { u.gone = true; Put("chest1", t.position, t.rotation, t.localScale); Destroy(t.gameObject); int got = game.Earn(cash); game.Note("+$" + got, 3); Shine(t.position + Vector3.up * 1.2f, "warm", .5f, null); });
        }
    }
}
