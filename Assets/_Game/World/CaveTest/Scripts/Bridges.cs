using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Mosty: linowe, na palach i zwykle kladki. Dlugosc, szerokosc, brakujace deski i rodzaj sa za kazdym razem inne.
    public partial class World
    {
        Cave.Bag<string> spanKind; static readonly string[] Wood = { "plank1", "plank1", "plank2", "plank3" };
        /// Zerwana kladka: brakuje srodka (ok. 7,8 m), zostaja dwa kikuty
        bool Torn(Tunnel t, float k) { return t.bar == Bar.Gap && Mathf.Abs(k - .5f) * Flat2(t.p0, t.p1) < (plan != null ? CavePlan.Hole : 3.9f); }
        void Bridge(Tunnel t)
        {
            if (Rust) { Catwalk(t); return; }
            if (spanKind == null) spanKind = Rust ? new Cave.Bag<string>(cave.rnd, "rope", "rope", "trestle", "trestle", "planks") : Fung ? new Cave.Bag<string>(cave.rnd, "rope", "rope", "rope", "planks") : new Cave.Bag<string>(cave.rnd, "trestle", "trestle", "rope", "planks");
            var s = new Span { t = t }; spans.Add(s); string kind = spanKind.Next(); if (onTrack.Contains(t)) kind = "trestle"; Vector3 a = t.p0, b = t.p1, d = Flat(b - a), sd = Vector3.Cross(Vector3.up, d), g; float L = (b - a).magnitude, w = t.width * .5f; int n = Mathf.Max(4, Mathf.RoundToInt(L / .36f)); float miss = onTrack.Contains(t) ? .02f : Rf(.04f, .20f); var bd = new Boards(); bool gap = false;
            for (int i = 0; i < n; i++)
            {
                float k = (i + .5f) / n; if (Torn(t, k)) continue; var p = t.Deck(k); var q = Quaternion.LookRotation(t.Deck(k + .02f) - t.Deck(k - .02f)); s.boards.Add(p); bool edge = i < 2 || i > n - 3; if (!edge && !gap && P(miss)) { gap = P(.25f); if (P(.4f)) bd.Box(p + sd * w * .7f * (P(.5f) ? 1 : -1) + Vector3.down * .55f, q * Quaternion.Euler(Rf(-20, 20), Rf(-30, 30), Rf(60, 100)), new Vector3(w * .8f, .03f, .13f), "plank2"); continue; } gap = false;
                bd.Box(p + Vector3.up * Rf(-.015f, .02f) + sd * Rf(-.06f, .06f), q * Quaternion.Euler(Rf(-2, 2), Rf(-4, 4), Rf(-2.5f, 2.5f)), new Vector3(w * Rf(.93f, 1.09f), .032f, .145f), Wood[cave.Ri(0, 4)]);
            }
            int m = Mathf.Max(6, Mathf.RoundToInt(L / 1.3f)); System.Func<float, int, float, Vector3> at = (k, e, h) => t.Deck(k) + sd * (w + .08f) * e + Vector3.up * h;
            for (int e = -1; e <= 1; e += 2)
            {
                for (int i = 1; i <= m; i++) { float k0 = (i - 1f) / m, k1 = i / (float)m; if (Torn(t, k0) || Torn(t, k1)) continue; if (kind == "trestle") bd.Beam(at(k0, e, -.11f) - sd * e * .22f, at(k1, e, -.11f) - sd * e * .22f, .16f, "plank2"); else bd.Rope(at(k0, e, -.05f), at(k1, e, -.05f), .04f, "rope"); }
                if (kind == "planks") continue; float high = kind == "rope" ? 1.02f : 1.0f; System.Func<float, float> dip = k => kind == "rope" ? high - .22f * Mathf.Sin(k * Mathf.PI) : high;
                for (int i = 1; i <= m; i++) { float k0 = (i - 1f) / m, k1 = i / (float)m; if (Torn(t, k0) || Torn(t, k1)) continue; if (kind == "rope") { bd.Rope(at(k0, e, dip(k0)), at(k1, e, dip(k1)), .036f, "rope"); if (i < m) { bd.Tube(new[] { at(k1, e, -.05f), at(k1, e, dip(k1)) }, .018f, .018f, "rope", 5); bd.Lash(at(k1, e, dip(k1)), d, .045f, 2); if (i > 1) bd.Tube(new[] { at(k0, e, -.05f), at(k1, e, dip(k1)) }, .012f, .012f, "rope", 4); } } else if (P(.93f)) bd.Beam(at(k0, e, high), at(k1, e, high), .075f, Wood[cave.Ri(0, 4)]); }
                if (kind == "trestle") for (int i = 0; i <= m; i += 2) { float k = i / (float)m; if (!Torn(t, k)) bd.Beam(at(k, e, -.1f), at(k, e, high + .06f), .10f, "plank2"); }
                foreach (var z in new[] { a - d * .15f, b + d * .15f }) if (kind == "rope") Put("post", z + sd * (w + .08f) * e + Vector3.down * .05f, Rf(0, 360), 1.12f, 3);
            }
            // podpory az do skaly
            if (kind == "trestle") for (float x = 2.6f; x < L - 2; x += 5.2f)
                {
                    float k = x / L; if (Torn(t, k)) continue; var p = t.Deck(k) + Vector3.down * .2f; if (!cave.March(p + Vector3.down * .3f, Vector3.down, 34, out g)) continue; float h = p.y - g.y; if (h < 1.2f) continue; float lean = Mathf.Min(1.5f, h * .11f); var f = new Vector3[2]; for (int e = -1; e <= 1; e += 2) { Vector3 q, foot = p + sd * (w + lean) * e; if (!cave.March(foot + Vector3.down * .3f, Vector3.down, 40, out q)) q = new Vector3(foot.x, g.y, foot.z); f[(e + 1) / 2] = q; bd.Beam(p + sd * w * e * .86f, q + Vector3.down * .4f, .21f, Wood[cave.Ri(0, 3)]); }
                    int lv = Mathf.Clamp(Mathf.RoundToInt(h / 4), 1, 7); for (int i = 0; i < lv; i++) { float y0 = i / (float)lv, y1 = (i + 1f) / lv; System.Func<float, int, Vector3> leg = (y, e) => Vector3.Lerp(p + sd * w * e * .86f, f[(e + 1) / 2], y); bd.Beam(leg(y0, -1), leg(y0, 1), .15f, "plank2"); if (P(.88f)) bd.Beam(leg(y0, i % 2 == 0 ? -1 : 1), leg(y1, i % 2 == 0 ? 1 : -1), .11f, "plank1"); }
                }
            s.deck = bd.Flush("Most", deco, 0); Strip(s, w + .12f);
            if (!Rust && P(.5f)) for (int i = 1; i < m; i += 3) if (P(.5f) && !Torn(t, i / (float)m)) { var p = at(i / (float)m, P(.5f) ? 1 : -1, .62f); s.extra.Add(Put("lantern", p, Rf(0, 360), .9f)); s.bulbs.Add(Shine(p + Vector3.up * .5f, "lantern", .8f, null)); }
        }
        /// Rusty Vein: stalowa kladka na rusztowaniu zamiast drewnianego mostu
        void Catwalk(Tunnel t)
        {
            var s = new Span { t = t }; spans.Add(s); Vector3 a = t.p0, b = t.p1, d = Flat(b - a), sd = Vector3.Cross(Vector3.up, d), g; float L = (b - a).magnitude, w = Mathf.Clamp(t.width * .5f, .95f, 1.2f); var bd = new Boards(); int n = Mathf.Max(6, Mathf.RoundToInt(L / .17f)), m = Mathf.Max(4, Mathf.RoundToInt(L / 1.5f)); bool gap = false;
            System.Func<float, int, float, Vector3> at = (k, e, h) => t.Deck(k) + sd * (w + .03f) * e + Vector3.up * h;
            for (int i = 0; i < n; i++) { float k = (i + .5f) / n; if (Torn(t, k)) continue; if (i % 7 == 0) { gap = i > 6 && i < n - 8 && P(.05f); s.boards.Add(t.Deck(k)); } if (gap) continue; bd.Box(t.Deck(k), Quaternion.LookRotation(t.Deck(k + .02f) - t.Deck(k - .02f)), new Vector3(w, .022f, .05f), i % 7 == 0 ? "steel" : "iron"); }
            for (int i = 1; i <= m; i++) { float k0 = (i - 1f) / m, k1 = i / (float)m; bool cut = Torn(t, k0) || Torn(t, k1); for (int e = -1; e <= 1; e += 2) { if (cut) { if (Torn(t, k0) != Torn(t, k1)) { float k = Torn(t, k1) ? k0 : k1; var f = d * (Torn(t, k1) ? 1 : -1); bd.Beam(at(k, e, -.08f), at(k, e, -.08f) + f * Rf(.5f, 1) + Vector3.down * Rf(.05f, .3f), .15f, "rust"); bd.Beam(at(k, e, 1.02f), at(k, e, 1.02f) + f * Rf(.5f, 1.1f) + Vector3.down * Rf(.3f, .9f) + sd * e * Rf(0, .4f), .055f, "yellow"); } continue; } bd.Beam(at(k0, e, -.09f), at(k1, e, -.09f), .16f, "rust"); if (P(.95f)) bd.Beam(at(k0, e, 1.02f), at(k1, e, 1.02f), .055f, "yellow"); bd.Beam(at(k0, e, .52f), at(k1, e, .52f), .04f, "steel"); } if (!cut) bd.Beam(at(k0, -1, -.13f), at(k1, 1, -.13f), .05f, "iron"); }
            for (int i = 0; i <= m; i++) { float k = i / (float)m; if (!Torn(t, k)) for (int e = -1; e <= 1; e += 2) bd.Beam(at(k, e, -.12f), at(k, e, 1.05f), .06f, "rust"); }
            for (int i = 0; i <= m; i++) { float k = i / (float)m; if (Torn(t, k)) continue; for (int e = -1; e <= 1; e += 2) { bd.Clamp(at(k, e, 1), Vector3.up, .06f, sd * e); bd.Clamp(at(k, e, .52f), Vector3.up, .06f, sd * e); bd.Plate(at(k, e, -.09f) + sd * e * .085f, Quaternion.LookRotation(sd * e), .2f, .15f, "steel"); if (i == m || Torn(t, (i + 1f) / m)) continue; var x = at(k, e, .07f) - sd * e * .04f; var y = at((i + 1f) / m, e, .07f) - sd * e * .04f; if (P(.9f)) bd.Plank(x, y, .12f, .03f, sd, i % 3 == 1 ? "yellow" : "rust"); if (P(.8f)) bd.Sag(at(k, e, .95f) + sd * e * .05f, at((i + 1f) / m, e, .95f) + sd * e * .05f, Rf(.06f, .22f), .014f, "black"); if (i % 2 == 0) bd.Pipe(at(k, e, -.15f), at((i + 1f) / m, -e, -.2f), .04f, "steel"); } }
            foreach (var z in new[] { 0, 1 }) for (int e = -1; e <= 1; e += 2) { float k0 = z == 0 ? 0 : 1 - 1.2f / L; bd.Hazard(at(k0, e, 1.02f), at(k0 + 1.2f / L, e, 1.02f), .066f); }
            // wieze rusztowania az do skaly
            for (float x = Mathf.Min(3, L * .4f); x < L - 1.6f; x += 5.6f)
            {
                float k = x / L; if (Torn(t, k - .9f / L) || Torn(t, k + .9f / L)) continue; var p = t.Deck(k) + Vector3.down * .2f; if (!cave.March(p + Vector3.down * .3f, Vector3.down, 30, out g) || p.y - g.y < 1) continue; var foot = new Vector3[4]; float low = p.y; for (int i = 0; i < 4; i++) { var q = p + sd * w * (i % 2 == 0 ? 1 : -1) + d * .8f * (i < 2 ? 1 : -1); Vector3 u; if (!cave.March(q + Vector3.down * .2f, Vector3.down, 34, out u)) u = new Vector3(q.x, g.y, q.z); foot[i] = u; bd.Beam(q, u + Vector3.down * .3f, .085f, P(.75f) ? "rust" : "steel"); bd.Box(u + Vector3.up * .03f, Quaternion.identity, new Vector3(.16f, .03f, .16f), "iron"); low = Mathf.Min(low, u.y); }
                int lv = Mathf.Clamp(Mathf.RoundToInt((p.y - low) / 2.2f), 1, 13); for (int j = 1; j <= lv; j++) { float y1 = p.y - (p.y - low) * (j - 1) / lv, y0 = p.y - (p.y - low) * j / lv; System.Func<int, float, Vector3> leg = (i, y) => { var q = p + sd * w * (i % 2 == 0 ? 1 : -1) + d * .8f * (i < 2 ? 1 : -1); q.y = Mathf.Max(y, foot[i].y); return q; }; foreach (var e in new[] { new[] { 0, 1 }, new[] { 2, 3 }, new[] { 0, 2 }, new[] { 1, 3 } }) { if (j < lv) bd.Beam(leg(e[0], y0), leg(e[1], y0), .055f, "steel"); if (P(.8f)) bd.Beam(leg(e[j % 2], y0), leg(e[1 - j % 2], y1), .045f, "rust"); } }
            }
            s.deck = bd.Flush("Kladka", deco, 0); Strip(s, w + .06f); for (int i = 0; i < 2; i++) if (P(.6f)) { float k = i == 0 ? .06f : .94f; var p = at(k, P(.5f) ? 1 : -1, 1.05f); s.extra.Add(Put("lantern", p, Rf(0, 360), .9f)); s.bulbs.Add(Shine(p + Vector3.up * .5f, "lantern", 1, null)); }
        }
        /// Niewidzialna plyta, po ktorej sie chodzi
        void Strip(Span s, float w)
        {
            var g = new GameObject("Plyta mostu"); g.transform.SetParent(s.deck.transform, false); var v = new List<Vector3>(); var t = new List<int>(); var sd = Vector3.Cross(Vector3.up, Flat(s.t.p1 - s.t.p0)) * w; int n = Mathf.Max(6, Mathf.RoundToInt((s.t.p1 - s.t.p0).magnitude / (s.t.bar == Bar.Gap ? .3f : 1.2f))); var ext = Flat(s.t.p1 - s.t.p0) * .7f;
            for (int i = 0; i <= n; i++) { var p = s.t.Deck(i / (float)n) + Vector3.up * .035f + (i == 0 ? -ext : i == n ? ext : Vector3.zero); if (i == 0 || i == n) p.y -= .12f; v.Add(p - sd); v.Add(p + sd); v.Add(p - sd + Vector3.down * .25f); v.Add(p + sd + Vector3.down * .25f); if (i == 0 || Torn(s.t, (i - 1f) / n) || Torn(s.t, i / (float)n)) continue; int b = i * 4, a = b - 4; t.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1, a + 2, b + 3, b + 2, a + 2, a + 3, b + 3 }); }
            if (t.Count == 0) return; // zerwany na calej dlugosci: nie ma po czym chodzic, a pusta siatka zglasza blad
            var m = new Mesh { name = "plyta" }; m.SetVertices(v); m.SetTriangles(t.ToArray(), 0); m.RecalculateBounds(); g.AddComponent<MeshCollider>().sharedMesh = m;
        }
        /// Most sie urywa na dobre: deski leca w dol, przejscie znika z mapy
        public void Tear(Span s)
        {
            if (!s.down) StartCoroutine(Unzip(s));
        }
        readonly HashSet<Tunnel> onTrack = new HashSet<Tunnel>();
    }
}
