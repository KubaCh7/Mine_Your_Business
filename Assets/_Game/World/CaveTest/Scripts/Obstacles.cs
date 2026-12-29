// Przeszkody i sposoby na ich pokonanie: lina nad rozpadlina, drabina, zabite przejscie, brama z zaworem, para, zalany tunel.
// Do tego stalowe rusztowania, stemple w chodnikach i pomosty. Wszystko losowe, ale zawsze do przejscia.
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    public partial class World
    {
        void Hurdles()
        {
            foreach (var t in cave.tunnels)
            {
                if (t.bar == Bar.Gap) Rope(t); else if (t.bar == Bar.Climb) Ladder(t); else if (t.bar == Bar.Ram) RamWay(t); else if (t.bar == Bar.Caps) CapWay(t); else if (t.bar == Bar.Spring) SpringWay(t); else if (t.bar == Bar.Puff) PuffWay(t); else if (t.bar == Bar.Door) DoorWay(t); else if (t.bar == Bar.Raft) RaftWay(t); else if (t.bar == Bar.Gate) Gate(t); else if (t.bar == Bar.Steam) Leak(t); else if (t.bar == Bar.Sump) Sump(t);
                if (Rust && t.way == Way.Gorge) Props_(t);
            }
            foreach (var h in cave.hides) Niche(h); foreach (var r in cave.rooms) { if (r.open || r == cave.station || r == cave.exit) continue; if (r.pocket) Stash(r); if (Rust && (r == cave.landmark || r.h > 7.4f)) for (int i = 0, n = r == cave.landmark ? 3 : 1; i < n; i++) Scaffold(r); if (Wet && r.R > 15) { foreach (var b in r.bumps) if (b.kind == BumpKind.Lake) { Jetty(r, b); Afloat(b); } } }
        }
        static Vector3 Along(Tunnel t, Vector3 p) { int k = 0; for (int i = 1; i < t.pts.Count; i++) if (Flat2(t.pts[i], p) < Flat2(t.pts[k], p)) k = i; return Flat(t.pts[Mathf.Min(t.pts.Count - 1, k + 1)] - t.pts[Mathf.Max(0, k - 1)]); }
        /// Mierzy przekroj tunelu: srodek na ziemi, odleglosci do obu scian i wysokosc
        bool Section(Vector3 p, Vector3 d, out Vector3 g, out Vector3 sd, out float l, out float r, out float h)
        {
            Vector3 a, c; sd = Vector3.Cross(Vector3.up, d); l = r = h = 0; if (!cave.Ground(p + Vector3.up * 1.5f, out g)) return false; l = r = 9; for (float y = .5f; y < 2.6f; y += .7f) { if (cave.March(g + Vector3.up * y, sd, 9, out a)) l = Mathf.Min(l, Flat2(a, g)); if (cave.March(g + Vector3.up * y, -sd, 9, out a)) r = Mathf.Min(r, Flat2(a, g)); } h = cave.Ceiling(g + Vector3.up, out c) ? c.y - g.y : 12; g += sd * (l - r) * .5f; l = r = (l + r) * .5f; return true;
        }

        // ---------- lina ----------
        /// Brakuje kawalka drogi, ale ze stropu zwisa lina (w grzybni pnacze). [E] lapie, rozpedzasz sie i puszczasz [SPACJA] po drugiej stronie.
        void Rope(Tunnel t)
        {
            Vector3 a = t.p0, b = t.p1, c; float L = Flat2(a, b); if (t.way == Way.Bridge && L > 10.2f) { float k = 3.9f / L; a = t.Deck(.5f - k); b = t.Deck(.5f + k); } var m = (a + b) * .5f; var pivot = m + Vector3.up * 9.5f; if (cave.Ceiling(m + Vector3.up * 1.5f, out c)) { if (c.y - m.y < 10) pivot = c + Vector3.down * .1f; else wires.Line(pivot, c, .03f, Fung ? "twig" : "rust"); }
            if (!Fung) Put("hook", pivot, Rf(0, 360), 1.5f); var o = new GameObject("Lina"); o.transform.SetParent(transform, false); var s = o.AddComponent<Swing>(); var bd = new Boards(); if (Fung) { var vp = new Vector3[25]; for (int i = 0; i < 25; i++) vp[i] = new Vector3(Mathf.Sin(i * 1.1f) * .05f * Mathf.Min(1, i * .3f), Mathf.Cos(i * .9f) * .05f * Mathf.Min(1, i * .3f), i / 24f); bd.Tube(vp, .075f, .05f, "leaf3", 8, .1f); } else bd.Rope(Vector3.zero, Vector3.forward, .06f, "rope", 9); s.rope = bd.Flush("sznur", o.transform, 0).transform; bd = new Boards(); if (Fung) { for (int i = 0; i < 5; i++) bd.Beam(Vector3.up * i * .22f, Dir(i * 2.1f) * .28f + Vector3.up * (i * .22f + .12f), .09f, "leaf1"); } else { for (int i = 0; i < 3; i++) bd.Lash(Vector3.up * (.09f - i * .08f), Dir(i * 2) * .35f + Vector3.up, .075f, 2); for (int i = 0; i < 7; i++) bd.Beam(Vector3.down * .05f, Dir(i * .9f) * .09f + Vector3.down * Rf(.34f, .46f), .03f, "straw"); } s.knot = bd.Flush("wezel", o.transform, 0).transform;
            s.w = this; s.pivot = pivot; s.a = a; s.b = b; s.phase = Rf(0, 9); s.len = pivot.y - m.y - .6f; for (int i = 0; i < 2; i++) { var e = i == 0 ? a : b; Add(e, "swing", null, () => s.busy ? null : Fung ? "[E] Grab the vine" : "[E] Grab the rope", () => s.Grab(game.player), 2.4f); }
            Shine(m + Vector3.up * 3.4f, Fung ? "glow" : "warm", .8f, null); if (t.way == Way.Gorge) { var l = Shine(m + Vector3.down * 9, "deep", .8f, null); l.haze = 7; pits.Add(new Vector4(m.x, m.y, m.z, 8)); } swings.Add(s);
            // zostaly poszarpane konce desek albo kraty
            if (t.way == Way.Gorge) { var d = Flat(b - a); var sd = Vector3.Cross(Vector3.up, d); bd = new Boards(); for (int e = 0; e < 2; e++) { var q = e == 0 ? a : b; var f = e == 0 ? d : -d; for (int i = 0; i < 4; i++) { var p = q + sd * ((i - 1.5f) * .42f + Rf(-.05f, .05f)) + Vector3.up * .05f; bd.Beam(p - f * Rf(.7f, 1.3f), p + f * Rf(.25f, 1.1f) + Vector3.down * Rf(0, .22f), Rust ? .13f : .2f, Rust ? i % 2 == 0 ? "rust" : "iron" : Fung ? "dry3" : Wood[i]); } } bd.Flush("Resztki kladki", deco, 0); }
        }
        public readonly List<Swing> swings = new List<Swing>(); /// Rozpadliny w tunelach (x, y brzegu, z, promien)
        public readonly List<Vector4> pits = new List<Vector4>();

        // ---------- drabina ----------
        void Ladder(Tunnel t) { var d = Flat(t.p1 - t.p0); Climbable(t.p0, t.p1, d, Fung ? 2 : Rust || Wet && P(.5f) ? 1 : 0); Shine(t.p1 + Vector3.up * 2 - d * .3f, Fung ? "glow" : "lantern", .9f, null); if (!Fung) Drop("lantern", t.p1 + d * .4f + Vector3.Cross(Vector3.up, d) * .9f, 0, 1.2f, -9); }
        /// kind: 0 drewniana, 1 stalowa, 2 pnacza
        void Climbable(Vector3 low, Vector3 high, Vector3 d, int kind)
        {
            Vector3 a; var sd = Vector3.Cross(Vector3.up, d); float H = high.y - low.y; var at = low; float near = 9; for (float y = .5f; y < H - .1f; y += .35f) if (cave.March(low - d * .9f + Vector3.up * y, d, 4.5f, out a)) near = Mathf.Min(near, Flat2(a, low - d * .9f)); if (near < 8) at = low + d * (near - .9f - .24f); float over = kind == 2 ? .1f : .95f; var bd = new Boards(); string m = kind == 0 ? "plank3" : "rust", m2 = kind == 0 ? "plank1" : "steel";
            if (kind == 2) { for (int e = -1; e <= 1; e++) { var p = at + sd * e * .3f; for (float y = 0; y < H + over; y += .55f) { var q = at + sd * (e * .3f + Rf(-.09f, .09f)) + Vector3.up * Mathf.Min(H + over, y + .55f) + d * Rf(-.05f, .05f); bd.Beam(p, q, .1f, e == 0 ? "leaf3" : "dry3"); if (P(.55f)) bd.Beam(q, q + sd * Rf(-.3f, .3f) - d * Rf(.1f, .28f) + Vector3.up * Rf(-.1f, .16f), .1f, P(.6f) ? "leaf1" : "leaf2"); p = q; } } }
            else { for (int e = -1; e <= 1; e += 2) { bd.Beam(at + sd * .27f * e - Vector3.up * .1f, at + sd * .27f * e + Vector3.up * (H + over), kind == 1 ? .07f : .1f, m); if (kind == 1) bd.Beam(at + sd * .27f * e + Vector3.up * (H + over), at + sd * .27f * e + d * .8f + Vector3.up * (H + over), .07f, m); } for (float y = .3f; y < H + over - .1f; y += .32f) if (P(.95f)) bd.Beam(at - sd * .27f + Vector3.up * y, at + sd * .27f + Vector3.up * (y + Rf(-.02f, .02f)), kind == 1 ? .045f : .07f, m2);
                if (kind == 1)
                {
                    for (int e = -1; e <= 1; e += 2) { bd.Plate(at + sd * .27f * e + Vector3.up * .02f, Quaternion.LookRotation(Vector3.up, d), .2f, .2f); for (float y = 1.3f; y < H; y += 2) { var j = at + sd * .27f * e + Vector3.up * y; bd.Clamp(j, Vector3.up, .07f, sd * e); bd.Pipe(j, j + d * .4f, .045f, "iron"); } bd.Hazard(at + sd * .27f * e + Vector3.up * (H + .35f), at + sd * .27f * e + Vector3.up * (H + over), .078f); }
                    // obrecze ochronne na wysokich drabinach
                    if (H > 4.2f) { for (float y = 2.6f; y < H + .8f; y += .85f) bd.Arc(at - d * .28f + Vector3.up * y, sd, -d, .46f, -.55f, 3.7f, .04f, "yellow"); for (int i = -1; i <= 1; i++) { float x = 1.571f + i * .85f; var o = at - d * .28f + (sd * Mathf.Cos(x) - d * Mathf.Sin(x)) * .46f; bd.Pipe(o + Vector3.up * 2.6f, o + Vector3.up * (H + .7f), .03f, "rust"); } }
                }
                else for (float y = .3f; y < H + over - .1f; y += .64f) for (int e = -1; e <= 1; e += 2) bd.Lash(at + sd * .27f * e + Vector3.up * y, Vector3.up, .06f, 2); }
            bd.Flush("Drabina", deco, 0); Claim(at - d * .7f, at + d * .15f, .5f, 0, H); Vector3 foot = at - d * .52f, exit = high; Add(low, "ladder", null, () => game.player.Free_ ? Fung ? "[E] Climb the vines" : "[E] Climb up" : null, () => game.player.Climb(foot, foot + Vector3.up * H, exit, false), 1.9f); Add(high, "ladder", null, () => game.player.Free_ ? "[E] Climb down" : null, () => game.player.Climb(foot, foot + Vector3.up * H, exit, true), 1.7f); ladders.Add(new[] { low, high });
        }
        public readonly List<Vector3[]> ladders = new List<Vector3[]>();

        /// Przesuwa srodek obiektu do srodka siatki, zeby obracal sie wokol siebie
        static void Center(GameObject g) { var f = g.GetComponent<MeshFilter>(); var m = f.sharedMesh; var c = m.bounds.center; var v = m.vertices; for (int i = 0; i < v.Length; i++) v[i] -= c; m.vertices = v; m.RecalculateBounds(); g.transform.position += c; }

        // ---------- brama ----------
        /// Stalowa brama w grodzi. Otwiera ja zawor w innej komorze; prowadzi do niego rura po scianie.
        void Gate(Tunnel t)
        {
            Vector3 g, sd, at; float l, r, h; var d = Along(t, t.mid); if (!Section(t.mid, d, out g, out sd, out l, out r, out h)) return; h = Mathf.Min(h, 6); const float W = 1.15f, H = 2.6f; var q = Quaternion.LookRotation(d); var bd = new Boards(); float side = (l + .7f - W) * .5f; for (int e = -1; e <= 1; e += 2) { bd.Box(g + sd * (W + side) * e + Vector3.up * (h * .5f), q, new Vector3(side, h * .5f + .5f, .12f), "iron"); bd.Beam(g + sd * (W + .06f) * e - Vector3.up * .1f - d * .14f, g + sd * (W + .06f) * e + Vector3.up * (H + .25f) - d * .14f, .2f, "yellow"); for (float y = .4f; y < h; y += .7f) bd.Box(g + sd * (W + .32f) * e + Vector3.up * y - d * .14f, q, new Vector3(.05f, .05f, .04f), "steel"); }
            bd.Box(g + Vector3.up * ((h + .5f + H) * .5f), q, new Vector3(W, Mathf.Max(.1f, (h + .5f - H) * .5f), .12f), "iron"); for (int i = 0; i < 10; i++) bd.Box(g + sd * ((i - 4.5f) * (W + .2f) * .2f) + Vector3.up * (H + .1f) - d * .14f, q, new Vector3((W + .2f) * .1f, .11f, .11f), i % 2 == 0 ? "yellow" : "black"); for (int e = -1; e <= 1; e += 2) { bd.Girder(g + sd * (W + .75f) * e - d * .2f, g + sd * (W + .75f) * e - d * .2f + Vector3.up * h, .2f); bd.Pipe(g + sd * (W + .42f) * e - d * .22f, g + sd * (W + .42f) * e - d * .22f + Vector3.up * h, .09f, "copper"); } Props.Solid(bd.Flush("Grodz", deco, 0), false); Claim(g - d * .6f, g + d * .6f, l + 1, -1, h);
            bd = new Boards(); for (int i = 0; i < 6; i++) bd.Beam(sd * (i - 2.5f) * .4f, sd * (i - 2.5f) * .4f + Vector3.up * H, .085f, "rust"); for (int i = 0; i < 4; i++) bd.Beam(-sd * W + Vector3.up * (.15f + i * .76f), sd * W + Vector3.up * (.15f + i * .76f), .07f, "steel"); for (int e = -1; e <= 1; e += 2) { bd.Pipe(-sd * W * e + Vector3.up * .95f - d * .05f, sd * W * e + Vector3.up * 1.65f - d * .05f, .05f, "steel"); } bd.Plate(Vector3.up * 1.3f - d * .09f, Quaternion.LookRotation(-d), .55f, .42f, "yellow"); for (int i = 0; i < 6; i++) bd.Tube(new[] { sd * (i - 2.5f) * .4f + Vector3.up * .12f, sd * (i - 2.5f) * .4f - Vector3.up * .02f }, .05f, .012f, "steel", 8); var door = bd.Flush("Krata", deco, 0); door.transform.position = g + d * .02f; var box = door.AddComponent<BoxCollider>(); box.center = Vector3.up * H * .5f; box.size = new Vector3(Mathf.Abs(sd.x) * W * 2 + .25f, H, Mathf.Abs(sd.z) * W * 2 + .25f);
            t.shut = true; var red = Shine(g - d * .7f + Vector3.up * (H + .5f), "red", .6f, null); Use u = null; var door_ = door.AddComponent<Slider>(); door_.up = H - .25f; Add(g, "hazard", null, () => t.shut ? "Locked. Find the gate valve [M]" : null, () => { }, 2.6f); var o = Machine("valve", t.lever, .7f, out at); if (!o) { if (!cave.Ground(t.lever.pos + Vector3.up * 2, out at)) at = t.lever.pos; o = Put("valve", at + Vector3.down * .04f, 0); at += Vector3.forward * .8f; }
            Shine(at + Vector3.up * 2, "warm", .7f, null); u = Add(at, "valve", t.lever, () => "[E] Open the gate", () => { u.gone = true; door_.go = true; t.shut = false; red.l.color = new Color(.3f, 1, .4f); game.MapChanged(); events.Say("GATE OPEN", "", 3); });
        }

        // ---------- para ----------
        /// Pekla rura: co kilka sekund para bucha w poprzek chodnika. Mozna przebiec w przerwie albo zakrecic zawor.
        void Leak(Tunnel t)
        {
            Vector3 g, sd; float l, r, h; var d = Along(t, t.mid); if (!Section(t.mid, d, out g, out sd, out l, out r, out h)) return; if (P(.5f)) sd = -sd; var bd = new Boards(); var w = g + sd * (l - .1f) + Vector3.up * 1.15f; { var pp = new List<Vector3>(); pp.Add(w - d * 2.2f + sd * 1.2f); for (int i = 0; i <= 4; i++) { float x = i * .3927f; pp.Add(w - d * (1.95f + .25f * Mathf.Cos(x)) + sd * (.25f - .25f * Mathf.Sin(x))); } for (int i = 4; i >= 0; i--) { float x = i * .3927f; pp.Add(w + d * (1.95f + .25f * Mathf.Cos(x)) + sd * (.25f - .25f * Mathf.Sin(x))); } pp.Add(w + d * 2.2f + sd * 1.2f); bd.Tube(pp.ToArray(), .1f, .1f, "rust", 12); } for (int e = -1; e <= 1; e += 2) { for (int f = 0; f < 2; f++) { var c = w + d * (1.1f + f * .05f) * e; bd.Tube(new[] { c - d * .02f, c + d * .02f }, .165f, .165f, "steel", 12); } for (int i = 0; i < 6; i++) bd.Bolt(w + d * 1.07f * e + (sd * Mathf.Cos(i * 1.047f) + Vector3.up * Mathf.Sin(i * 1.047f)) * .133f, -d * e, .018f); bd.Clamp(w + d * .55f * e, d, .2f, Vector3.up); bd.Pipe(w + d * .55f * e, w + d * .55f * e + sd * .6f, .05f, "iron"); } bd.Pipe(w - Vector3.up * .34f - d * 2.6f, w - Vector3.up * .34f + d * 2.6f, .07f, "copper"); bd.Sag(w + Vector3.up * .5f - d * 2.6f, w + Vector3.up * .5f + d * 2.6f, .25f, .02f, "black"); bd.Tube(new[] { w - d * .16f, w + d * .02f, w + d * .15f }, .125f, .115f, "black", 9, .12f); bd.Beam(w + d * 1.7f, w + d * 1.7f - sd * .28f, .07f, "steel"); var wheel = new Boards(); for (int i = 0; i < 8; i++) { float a = i * .785f; System.Func<float, Vector3> c = x => (d * Mathf.Cos(x) + Vector3.up * Mathf.Sin(x)) * .2f; wheel.Beam(c(a), c(a + .785f), .045f, "red"); if (i % 2 == 0) wheel.Beam(Vector3.zero, c(a), .035f, "red"); }
            bd.Flush("Rura", deco, 0); var k = wheel.Flush("Kolo zaworu", deco, 0).transform; k.position = w + d * 1.7f - sd * .28f; var j = new GameObject("Para").AddComponent<Steam>(); j.transform.SetParent(transform, false); j.w = this; j.from = w - sd * .2f; j.dir = -sd; j.reach = l * 2; j.wheel = k; j.next = Rf(0, 3); Use u = null; u = Add(w + d * 1.7f - sd * .5f - Vector3.up, "hazard", null, () => "[E] Close the steam valve", () => { u.gone = true; j.Close(); }, 1.9f); Shine(w - sd + Vector3.up * 1.4f, "red", .4f, null); steams.Add(j);
        }
        public readonly List<Steam> steams = new List<Steam>();
        /// Zalany tunel: trzeba zanurkowac. Lampki pokazuja kierunek, a po obu stronach stoi woda.
        void Sump(Tunnel t) { Vector3 g; for (int k = t.from; k <= t.to; k += 3) if (t.pts[k].y < water && cave.Ground(t.pts[k] + Vector3.up * 1.5f, out g)) { Put("algae", g + Dir(k) * 1.2f, Rf(0, 360), Rf(.7f, 1.2f)); if (k % 2 == 0) Shine(g + Vector3.up * .8f, "river", .5f, null); } for (int e = 0; e < 2; e++) { var p = t.pts[e == 0 ? t.from + 1 : t.to - 1]; var d = Along(t, p); if (cave.Ground(p + Vector3.Cross(Vector3.up, d) * t.width * .38f + Vector3.up * 1.5f, out g)) Drop("lantern", g, 0, 1.3f, -9); } }

        // ---------- kopalnia: stemple i rusztowania ----------
        readonly List<Vector3> posts = new List<Vector3>();
        void Props_(Tunnel t)
        {
            Vector3 g, sd, c; float l, r, h; int last = -9; for (int k = t.from + 1; k < t.to; k++)
            {
                if (k - last < 2 || t.tight && t.Sq(k) > .2f || t.bar != Bar.None && Flat2(t.pts[k], t.mid) < (Cave.Pit(t.bar) ? 7 : 3.4f)) continue; bool near = false; foreach (var x in cave.hides) if (Flat2(x[0], t.pts[k]) < t.width * .5f + 1.8f) near = true; if (near) continue; var d = Along(t, t.pts[k]); if (!Section(t.pts[k], d, out g, out sd, out l, out r, out h) || l > 2.9f || l < 1.25f || h < 2.7f || h > 5.2f) continue; bool tie = false; foreach (var x in posts) if (Flat2(x, g) < l + 1 && Mathf.Abs(x.y - g.y) < 4) tie = true; if (tie) continue; last = k; h = Mathf.Min(h, 3.9f); bool bent = P(.12f), steel = P(.22f); var bd = new Boards(); float w = l + .02f, th = steel ? .16f : .27f; string m = steel ? "rust" : P(.5f) ? "plank1" : "plank2";
                Vector3 a = g + sd * (w - th * .4f), b = g - sd * (w - th * .4f), top = Vector3.up * (h - th * .7f); bd.Beam(a - Vector3.up * .3f + sd * Rf(0, .12f), a + top - sd * .06f, th, m); bd.Beam(b - Vector3.up * .3f - sd * Rf(0, .12f), b + top + sd * .06f, th, m); float dip = bent ? Rf(.12f, .3f) : 0; var mid = g + top + Vector3.up * (th * .5f - dip); bd.Beam(a + top + sd * .25f + Vector3.up * th * .5f, mid, th * 1.1f, m); bd.Beam(mid, b + top - sd * .25f + Vector3.up * th * .5f, th * 1.1f, m); if (P(.5f)) for (int e = -1; e <= 1; e += 2) bd.Beam(g + sd * e * w * .94f + Vector3.up * (h - .85f), g + sd * e * (w - .62f) + top, th * .55f, m);
                // deski za stemplami i nad glowa
                if (P(.45f)) { int e = P(.5f) ? 1 : -1; for (int i = 0; i < 3; i++) bd.Plank(g + sd * e * (w + .1f) - d * Rf(.9f, 1.4f) + Vector3.up * (.7f + i * .62f), g + sd * e * (w + .1f) + d * Rf(.9f, 1.4f) + Vector3.up * (.7f + i * .62f + Rf(-.06f, .06f)), .26f, .06f, sd, Wood[cave.Ri(0, 4)]); } if (P(.35f)) for (int i = -1; i <= 1; i++) bd.Plank(g + top + sd * i * w * .5f + Vector3.up * th * 1.12f - d * Rf(.8f, 1.3f), g + top + sd * i * w * .5f + Vector3.up * th * 1.12f + d * Rf(.8f, 1.3f), .3f, .06f, Vector3.up, Wood[cave.Ri(0, 4)]);
                for (int e = -1; e <= 1; e += 2)
                {
                    var z = e < 0 ? b : a; var j = z + top - sd * e * .06f; if (P(.75f)) for (int f = -1; f <= 1; f += 2) bd.Plate(j + d * f * th * .58f - Vector3.up * .02f, Quaternion.LookRotation(d * f), th * 1.05f, th * 1.7f, steel ? "iron" : "rust"); bd.Box(z + Vector3.up * .02f, Quaternion.LookRotation(d), new Vector3(th * .8f, .06f, th * .8f), steel ? "iron" : "dwood");
                    if (!steel) { if (P(.4f)) bd.Lash(z + Vector3.up * Rf(1, 1.9f) + sd * e * .03f, Vector3.up, th * .56f, 3); bd.Box(j + Vector3.up * (th * 1.02f) - sd * e * .3f, Quaternion.LookRotation(d) * Quaternion.Euler(0, 0, 8 * e), new Vector3(.13f, .03f, .07f), "lwood"); }
                }
                if (P(.4f)) bd.Sag(a + top * .93f - sd * .2f + d * .16f, b + top * .93f + sd * .2f + d * .16f, Rf(.1f, .25f), .016f, "black");
                var o = bd.Flush("Stemple", deco, 0); for (int e = -1; e <= 1; e += 2) { var x = new GameObject("slup"); x.transform.SetParent(o.transform, false); x.transform.position = (e < 0 ? b : a) + Vector3.up * h * .5f; x.transform.rotation = Quaternion.LookRotation(d); x.AddComponent<BoxCollider>().size = new Vector3(th, h, th); posts.Add(x.transform.position); Take((e < 0 ? b : a), .25f); }
                if (P(.16f)) { var q = g + top - Vector3.up * .15f; if (P(.5f)) { Put("cage", q, Rf(0, 360), .8f); Shine(q - Vector3.up * .9f, "lamp", .55f, null); } else wires.Line(q, q - Vector3.up * Rf(.3f, .7f), .02f, "rope"); }
            }
        }
        /// Stalowe rusztowanie pod sciana: kilka przesel, 1-3 pomosty, drabinka na gore, a na gorze lampa i graty
        void Scaffold(Room r)
        {
            Vector3 c, a, n, g, u; if (!cave.Ground(r.pos + Vector3.up * 2, out c)) return; float t0 = Rf(0, 6.283f); for (int tr = 0; tr < 22; tr++)
            {
                if (!Wall(c + Vector3.up * 1.4f, Dir(t0 + tr * 2.4f), r.R * 1.7f, out a, out n) || !cave.Ground(a + n * 1.6f, out g) || Mathf.Abs(g.y - r.pos.y) > 1.6f) continue; var sd = Vector3.Cross(Vector3.up, n); const float B = 2.3f, D = 1.5f, F = 2.25f; var o = g; int bays = 0; for (int i = 0; i < 4; i++) { var p = o + sd * (i * B); if (!cave.Ground(p + Vector3.up * 1.6f, out u) || Mathf.Abs(u.y - o.y) > .9f || !Free(p, 1.1f, .35f) || !cave.Ceiling(p + Vector3.up, out u) || u.y - o.y < F + 2.3f || cave.Sample(p + Vector3.up * F) < .7f) break; bays++; } if (bays < 2) continue;
                cave.Ceiling(o + sd * B * .5f + Vector3.up, out u); int lv = Mathf.Clamp(Mathf.FloorToInt((u.y - o.y - 2.1f) / F), 1, r == cave.landmark ? 3 : 2); bays = Mathf.Min(bays, cave.Ri(2, 5)); var bd = new Boards(); var root = new GameObject("Rusztowanie"); root.transform.SetParent(deco, false); var q = Quaternion.LookRotation(n);
                System.Func<int, int, float, Vector3> P3 = (i, e, y) => o + sd * ((i - .5f) * B) + n * (D * .5f * e) + Vector3.up * y; float top = lv * F;
                for (int i = 0; i <= bays; i++) for (int e = -1; e <= 1; e += 2) { Vector3 f = P3(i, e, 0); if (cave.Ground(f + Vector3.up * 1.5f, out u)) f.y = Mathf.Min(f.y, u.y); bd.Beam(f - Vector3.up * .1f, P3(i, e, top + 1.05f), .075f, P(.7f) ? "rust" : "steel"); bd.Box(f + Vector3.up * .03f, q, new Vector3(.13f, .03f, .13f), "iron"); for (int k = 1; k <= lv; k++) { bd.Clamp(P3(i, e, k * F - .07f), Vector3.up, .075f, n * e); bd.Clamp(P3(i, e, k * F + .98f), Vector3.up, .075f, n * e); } bd.Clamp(P3(i, e, .5f), Vector3.up, .075f, n * e); for (int j = 0; j < 4; j++) bd.Bolt(f + Vector3.up * .06f + q * new Vector3(j % 2 * .18f - .09f, 0, j / 2 * .18f - .09f), Vector3.up, .016f); var x = new GameObject("rura"); x.transform.SetParent(root.transform, false); x.transform.position = P3(i, e, top * .5f); x.AddComponent<BoxCollider>().size = new Vector3(.1f, top + 2, .1f); }
                for (int k = 1; k <= lv; k++)
                {
                    float y = k * F; for (int i = 0; i <= bays; i++) bd.Beam(P3(i, -1, y - .07f), P3(i, 1, y - .07f), .06f, "steel"); for (int e = -1; e <= 1; e += 2) { bd.Beam(P3(0, e, y - .07f), P3(bays, e, y - .07f), .07f, "rust"); if (e > 0) bd.Hazard(P3(0, e, y + 1), P3(bays, e, y + 1), .05f); else bd.Pipe(P3(0, e, y + 1), P3(bays, e, y + 1), .05f, "yellow"); for (int i = 0; i < bays; i++) if (P(.85f)) bd.Plank(P3(i, e, y + .1f) + sd * .06f, P3(i + 1, e, y + .1f + Rf(-.03f, .03f)) - sd * .06f, .17f, .05f, n, Wood[cave.Ri(0, 4)]); if (P(.7f)) bd.Sag(P3(0, e, y + .92f), P3(bays, e, y + .92f), Rf(.12f, .4f), .015f, "black"); bd.Beam(P3(0, e, y + .5f), P3(bays, e, y + .5f), .04f, "steel"); } for (int i = 0; i < bays; i++) for (int e = -1; e <= 1; e += 2) if (P(.6f)) { bool z = (i + k) % 2 == 0; bd.Beam(P3(z ? i : i + 1, e, y - F + .15f), P3(z ? i + 1 : i, e, y - .1f), .045f, "steel"); }
                    // kratownica podestu, w pierwszym przesle dziura na drabinke
                    for (float x = k == lv ? .02f : .02f; x < bays * B; x += .2f) { if (P(.03f)) continue; var p = P3(0, 0, y) + sd * x; bd.Box(p, q, new Vector3(.055f, .02f, D * .5f), "iron"); } for (int j = -1; j <= 1; j++) bd.Box(P3(0, 0, y - .02f) + sd * bays * B * .5f + n * j * D * .42f, q, new Vector3(bays * B * .5f, .03f, .03f), "rust"); var pl = new GameObject("podest"); pl.transform.SetParent(root.transform, false); pl.transform.position = P3(0, 0, y - .06f) + sd * bays * B * .5f; pl.transform.rotation = q; pl.AddComponent<BoxCollider>().size = new Vector3(bays * B, .14f, D);
                }
                for (int i = 0; i < bays; i++) if (P(.5f)) { var z = P3(i, 0, lv * F + .035f) + sd * B * .5f; for (int j = 0; j < 3; j++) bd.Plank(z - sd * Rf(.9f, 1.2f) + n * ((j - 1) * .27f), z + sd * Rf(.8f, 1.1f) + n * ((j - 1) * .27f + Rf(-.04f, .04f)), .24f, .045f, Vector3.up, Wood[cave.Ri(0, 4)]); } if (P(.7f)) { var z = P3(cave.Ri(0, bays + 1), 1, lv * F) + n * .1f; bd.Rope(z, z + Vector3.down * Rf(1, F * lv - .4f), .025f, "rope"); }
                bd.Flush("Rury", root.transform, 0); Claim(P3(0, 0, 0) - sd * .2f, P3(bays, 0, 0) + sd * 1.3f, D * .5f + .15f, -.5f, top + 1); var foot = P3(bays, 0, 0) + sd * .5f; if (cave.Ground(foot + Vector3.up * 1.4f, out u) && Mathf.Abs(u.y - o.y) < 1.2f && cave.Sample(foot + Vector3.up * 1.5f) > .4f) { var hi = P3(bays, 0, top + .05f) - sd * .7f; Climbable(new Vector3(foot.x, u.y, foot.z), hi, -sd, 1); }
                var end = P3(0, 0, top + .02f) + sd * .7f; Props.Box(Put(P(.5f) ? "toolbox" : "crate", end, Yaw(n) + Rf(-20, 20), .8f)); Put("lantern", end + sd * .9f + n * .3f, Rf(0, 360), 1.2f); Shine(end + sd * .9f + Vector3.up * .8f, "lantern", 1.3f, null); if (P(.7f)) { var s = P3(bays, 1, 0); Put(P(.5f) ? "barrel" : "spool", P3(1, 0, F + .02f), Rf(0, 360), .8f); } for (int i = 0; i < bays; i++) Take(P3(i, 0, 0) + sd * B * .5f, 1.5f); rigs.Add(new[] { o + sd * bays * B * .5f, n }); return;
            }
        }
        public readonly List<Vector3[]> rigs = new List<Vector3[]>();
        /// Boczny schowek za przeszkoda: zawsze jest po co tam isc
        void Stash(Room r) { Vector3 at; var o = Machine("chest0", r, .8f, out at); if (o) Chest(o, r, cave.Ri(9, 26) * 10); if (P(.45f)) Machine(P(.5f) ? "crate" : "sacks", r, .7f, out at); }
        void Niche(Vector3[] h) { Vector3 g; var c = h[1]; if (!cave.Ground(c + Vector3.up * 1.2f, out g)) return; float k = Rf(0, 1); if (k < .22f) { Put(Fung ? "mclus" : "barrel", g + h[2] * .7f, Rf(0, 360), .8f); } else if (Rust && k < .36f) { Put("candle1", g + h[2] * .7f, Rf(0, 360), 1); Shine(g + h[2] * .5f + Vector3.up * .5f, "candle", 1, null); } else if (k < .48f) Put("bones", g + h[2] * .6f, Rf(0, 360), .8f); }

        // ---------- zalany szyb: pomosty i to, co plywa ----------
        void Jetty(Room r, Bump b)
        {
            if (P(.25f)) return; Vector3 g; var d = Flat(b.p - r.pos); var from = r.pos; bool ok = false; for (float s = 2; s < 40; s += .5f) { var p = r.pos + d * s; if (!cave.Ground(p + Vector3.up * 3, out g)) break; if (g.y < water - .15f) { from = p - d * 1.2f; ok = true; break; } } if (!ok) return; float y = Mathf.Max(water + .55f, r.pos.y - .1f), L = 0; for (float s = 1.5f; s < 11; s += .5f) { var p = from + d * s; p.y = y; if (cave.Sample(p) < .9f || cave.Sample(p + Vector3.up * 1.6f) < .5f) break; L = s; } if (L < 4) return; from.y = y;
            var sd = Vector3.Cross(Vector3.up, d); var q = Quaternion.LookRotation(d); var bd = new Boards(); for (float s = 0; s < L; s += .3f) if (P(.94f)) bd.Box(from + d * s + sd * Rf(-.04f, .04f), q * Quaternion.Euler(Rf(-1, 1), Rf(-3, 3), Rf(-1.5f, 1.5f)), new Vector3(.85f, .03f, .125f), Wood[cave.Ri(0, 4)]); for (int e = -1; e <= 1; e += 2) { bd.Beam(from + sd * .7f * e - Vector3.up * .1f, from + d * L + sd * .7f * e - Vector3.up * .1f, .13f, "plank2"); for (float s = 1; s <= L; s += 2) { var p = from + d * s + sd * .8f * e; if (cave.March(p, Vector3.down, 9, out g)) bd.Beam(g - Vector3.up * .3f, p + Vector3.up * (P(.35f) ? .7f : .1f), .17f, "plank2"); } }
            var o = bd.Flush("Pomost", deco, 0); Claim(from - d * .8f, from + d * L, 1, -3, .8f); var x = new GameObject("plyta"); x.transform.SetParent(o.transform, false); x.transform.position = from + d * (L - .8f) * .5f - Vector3.up * .05f; x.transform.rotation = q; x.AddComponent<BoxCollider>().size = new Vector3(1.75f, .16f, L + .8f); var end = from + d * (L - .5f); Put("lantern", end + sd * .55f + Vector3.up * .03f, Rf(0, 360), 1.3f); Shine(end + sd * .5f + Vector3.up, "lantern", 1.5f, null); if (P(.6f)) Props.Box(Put(P(.5f) ? "crate" : "barrel", end - sd * .45f + Vector3.up * .03f, Rf(0, 360), .75f)); if (P(.5f)) Put("ropecoil", end - d * 1.4f + sd * .4f + Vector3.up * .03f, Rf(0, 360), .9f);
        }
        void Afloat(Bump b)
        {
            Vector3 g; for (int i = 0, n = cave.Ri(1, 4); i < n; i++) { float an = Rf(0, 6.283f), q = Rf(0, .65f); var p = b.p + Dir(an) * q * b.b; p.y = water; if (cave.Sample(p) < 1.2f || cave.Sample(p + Vector3.down * .8f) < .2f) continue; string m = P(.4f) ? "buoy" : P(.5f) ? "boat" : "raft"; if (m == "raft") Put(m, p, Rf(0, 360), .8f).AddComponent<Floater>().w = this; else Put(m, p, Rf(0, 360)).AddComponent<Floater>().w = this; }
            for (int i = 0, n = Mathf.RoundToInt(b.a * .6f); i < n; i++) { var p = b.p + Dir(Rf(0, 6.283f)) * Rf(0, b.b); if (cave.Ground(new Vector3(p.x, water + 1, p.z), out g) && g.y < water - .8f) Put("algae", g, Rf(0, 360), Rf(.6f, 1.4f)); }
            for (int i = 0; i < 2; i++) { var p = b.p + Dir(b.turn + i * 3.14f) * b.a * .4f; p.y = water - .7f; Shine(p, "river", 1.7f, null).haze = 5; }
        }
    }

    /// Lina do przebujania sie. Kolysze sie sama; zlapana trzyma dlonie gracza.
    public class Swing : MonoBehaviour
    {
        public World w; public Vector3 pivot, a, b; public float phase, len; public Transform rope, knot; public bool busy; float pull; Player p; Vector3 tip;
        void Start() { tip = pivot + Vector3.down * len; }
        public void Grab(Player pl)
        {
            // network mode: swinging on a rope needs the body's own movement, which belongs to the player code there. It comes later.
            if (pl.Net) { w.game.Note("This rope is not safe yet. Find another way round.", 4); return; }
            if (busy) return; busy = true; p = pl; pull = 0; pl.swing = this; pl.locked = false;
        }
        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f); if (!busy && (w.game.player.transform.position - pivot).sqrMagnitude > 3600) return; Vector3 want;
            if (busy && p) { var h = p.Hands; if (pull < 1) { pull = Mathf.Min(1, pull + dt * 3.4f); want = Vector3.Lerp(tip, h, pull * pull); if (pull >= 1) { var to = (Flat(p.transform.position, a) < Flat(p.transform.position, b) ? b : a) - p.transform.position; to.y = 0; p.Hang(pivot, to.normalized); } } else want = h; if (p.swing != this) { busy = false; p = null; } }
            else { float k = Time.time * .9f + phase; var d = (b - a).normalized; want = pivot + (Vector3.down + d * Mathf.Sin(k) * .05f + Vector3.Cross(Vector3.up, d) * Mathf.Sin(k * .7f) * .03f).normalized * len; want = Vector3.Lerp(tip, want, dt * 2.2f); }
            tip = want; var v = tip - pivot; float L = Mathf.Max(.1f, v.magnitude); var n = v / L; float tail = busy ? .9f : 0; rope.position = pivot; rope.rotation = Quaternion.LookRotation(v, Vector3.right); rope.localScale = new Vector3(1, 1, L + tail); knot.position = tip + n * tail; knot.rotation = Quaternion.FromToRotation(Vector3.down, n);
        }
        static float Flat(Vector3 x, Vector3 y) { x.y = y.y = 0; return (x - y).sqrMagnitude; }
    }
    /// Krata jedzie w gore
    public class Slider : MonoBehaviour { public float up = 2.4f; public bool go; float k; Vector3 o; void Start() { o = transform.position; } void Update() { if (!go || k >= 1) return; k = Mathf.Min(1, k + Time.deltaTime * .38f); float s = k * k * (3 - 2 * k); transform.position = o + Vector3.up * up * s + (k < 1 ? new Vector3(Random.Range(-.008f, .008f), 0, Random.Range(-.008f, .008f)) : Vector3.zero); } }
    /// Buchajaca para w poprzek chodnika
    public class Steam : MonoBehaviour
    {
        public World w; public Vector3 from, dir; public float reach, next; public Transform wheel; public bool on, closed; ParticleSystem ps; float spin;
        public void Close() { closed = true; on = false; }
        void Update()
        {
            if (closed) { if (spin < 1) { spin += Time.deltaTime; wheel.rotation = Quaternion.AngleAxis(Time.deltaTime * 420, dir) * wheel.rotation; } if (ps) { var e = ps.emission; e.rateOverTime = 0; } return; } var p = w.game.player.transform.position; if ((p - from).sqrMagnitude > 1600 || !w.events) return;
            if (!ps) { ps = w.events.Fx("Para", from, new Color(.86f, .88f, .9f, .5f), 0, .8f, 1.1f, 0, -.05f, Vector3.one * .15f); var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = dir.x * 6.5f; v.y = .5f; v.z = dir.z * 6.5f; } if (Time.time > next) { on = !on; next = Time.time + (on ? 2 : 2.7f); } { var e = ps.emission; e.rateOverTime = on ? 70 : 4; }
            if (!on) return; var d = p + Vector3.up - from; float x = Vector3.Dot(d, dir); d -= dir * x; if (x > -.5f && x < reach + .3f && d.magnitude < 1.15f) w.game.Hit(dir * 6 + Vector3.up * 2.5f, 15, true, "Steam. Hot steam.");
        }
    }
}
