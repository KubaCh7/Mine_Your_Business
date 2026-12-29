using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// Zycie w przepasciach: scenki na wyspach i w grotach, mosty, kolce, krysztaly, rosliny, pochodnie, swiatlo z gory i z dolu.
    /// Wszystko losowe: kazda jaskinia i kazde miejsce wyglada inaczej.
    public partial class World
    {
        /// Most w swiecie gry. Moze sie zawalic (wydarzenie) i mozna go naprawic.
        public class Span { public Tunnel t; public GameObject deck; /// Przesla z modeli jaskin (puste = most z jednej siatki)
            public readonly List<GameObject> parts = new List<GameObject>(); public bool down; public List<Vector3> boards = new List<Vector3>(); public List<GameObject> extra = new List<GameObject>(); public List<Lamp> bulbs = new List<Lamp>(); }
        public readonly List<Span> spans = new List<Span>(); bool Fung { get { return T == CaveType.FungalHollow; } } bool Wet { get { return T == CaveType.FloodedShaft; } } bool Rust { get { return T == CaveType.RustyVein; } }

        void Furnish()
        {
            var sc = new Cave.Bag<Scene>(cave.rnd, Scenes[T]); var ceil = Fung ? new Cave.Bag<string>(cave.rnd, "bulbs", "bulbs", "roots", "cocoon") : Wet ? new Cave.Bag<string>(cave.rnd, "spikes", "spikes", "pipes") : new Cave.Bag<string>(cave.rnd, "cables", "chain", "web", "cables");
            // swiatlo: Rusty ogien i lampy naftowe, Fungal tylko to, co swieci samo, Flooded zimne swietlowki i czerwone lampy
            var glow = Fung ? new Cave.Bag<string>(cave.rnd, "none") : Wet ? new Cave.Bag<string>(cave.rnd, "walls", "tubes", "tubes", "red") : new Cave.Bag<string>(cave.rnd, "lanterns", "cages", "lanterns");
            foreach (var t in cave.tunnels) if (t.way == Way.Bridge) Bridge(t);
            foreach (var r in cave.rooms)
            {
                Hue(r); if (r == cave.exit) ExitRoom(r); if (r == cave.vault) { VaultRoom(r); Ceil(r, ceil.Next()); continue; } float room = r.rx * r.rz; int want = r == cave.station ? 0 : r.open ? P(.72f) ? 1 : 0 : Mathf.Clamp(Mathf.RoundToInt(room / (Rust ? 30 : 60)), 1, 6), n = 0; float a0 = Rf(0, 6.283f);
                for (int i = 0; i < want * 12 && n < want; i++) { var s = sc.Next(); if (s.r > Mathf.Min(r.rx, r.rz) * (r.open ? .92f : 1.05f)) continue; if (r.open ? Camp_(r, s, a0 + i * .9f) : Stage(r, s, a0 + (i % 9) * .698f)) n++; }
                // srodek duzych komor tez zyje: obozy, warsztaty i kepy skal, za ktorymi mozna sie schowac
                if (!r.open && r.R > 12 && r != cave.station) { for (int i = 0, k = Mathf.Clamp(Mathf.RoundToInt(room / 190), 1, 4); i < 26 && k > 0; i++) { var s = sc.Next(); if (s.r < 6 && Camp_(r, s, Rf(0, 6.283f))) k--; } Floor(r, Fung ? "roots" : Wet ? "mites" : "planks", .6f); Floor(r, Fung ? "shrooms" : Wet ? "junk" : "stones", .5f); if (Wet) Pipe("pipe", r, 1.3f); }
                if (!r.open) { if (r != cave.station) { Mood(r, glow.Next(), 1); if (Rust && P(.6f)) Torch(r); } if (r != cave.station) Ceil(r, ceil.Next()); Foot(r); } else { Rim(r); if (n == 0 || P(.5f)) Torch(r); }
                Grow(r); if (r.name == null && !r.open && r != cave.station) r.name = Pick(Rust ? "Level 3|Dry stope|Low gallery|Old face|Crosscut|Short shift|The bend|Pillar room|Dust hole|Dead vein|Number nine|Ore pass|Knee breaker|Blind heading|The squeeze" : Fung ? "Soft floor|Damp hollow|The nursery|Spore garden|Low canopy|Round room|The burrow|Mossy bowl|Warm corner|The gills|Root hall|Quiet hollow" : "Still water|Drowned hall|The basin|Cold shore|Wet feet|Low tide|Mirror room|The sump|Dripping hall|Black pool|High water mark|Lost pier");
                if (r.name == null && r != cave.station) r.name = Pick("Windy edge|The long drop|Lookout|Gary's leap|High shelf|Lonely rock|Echo point|The needle|Mind the gap|Broken ledge|Loose rock|Quiet spot|No railing|Half way|Bad idea|Crow's nest|Last light|Cold feet|Short cut|Long way home|Slippery one|Watch your step|Deep breath|Dizzy point|The balcony|Pigeon rock|Do not lean|Nobody's island|Lunch spot|The anvil|Old lookout|Far side|Second thoughts");
            }
            foreach (var z in cave.zones) { Falls(z); Depths(z); } foreach (var t in cave.tunnels) Trail(t); if (slim != null) slim.Flush("Stemple", deco, 0); foreach (var q in cave.skies) Sky(q);
        }

        // ---------- scenka na wyspie ----------
        /// Czy w tym miejscu jest podloga takze dookola (nie na samym brzegu przepasci)
        bool Firm(Vector3 p, float r) { Vector3 g; for (int i = 0; i < 5; i++) if (!cave.Ground(p + (i == 4 ? Vector3.zero : Dir(i * 1.571f) * r) + Vector3.up * 1.5f, out g) || Mathf.Abs(g.y - p.y) > 1.1f) return false; return true; }
        bool Camp_(Room r, Scene sc, float angle)
        {
            Vector3 g; var n = -Dir(angle); float m = Mathf.Min(r.rx, r.rz); var o = r.pos - n * m * Rf(.42f, .62f); if (!cave.Ground(o + n * 1.5f + Vector3.up * 2, out g) || Mathf.Abs(g.y - r.pos.y) > 2.6f) return false; var mid = o + n * 2; mid.y = g.y; if (!Free(mid, Mathf.Min(2.6f, sc.r * .45f), -.4f)) return false;
            o.y = g.y; var side = Vector3.Cross(Vector3.up, n); float f = P(.5f) ? 1 : -1, yaw = Yaw(-n); int placed = 0; upTo = taken.Count; bool under = false;
            foreach (var i in Parse(sc.items))
            {
                if (i.y > 0 && !under) continue; if (i.y == 0) under = false; if (i.maybe && P(.5f)) continue; string nm = i.n[cave.Ri(0, i.n.Length)]; var p = o + side * (i.x * f + Rf(-.18f, .18f)) + n * (i.z + Rf(-.1f, .15f)); Vector3 t; if (i.mode == 'w' || i.mode == 'c' || i.mode == 'B') continue; if (!cave.Ground(p + Vector3.up * 2, out t) || !Firm(t, .55f)) continue; p = t;
                if (i.mode == 'g') { if (Drop(nm, p, yaw + i.yaw * f + Rf(-7, 7), i.s * Rf(.95f, 1.06f), -.5f, i.y == 0, i.y, i.tip)) { placed++; under = true; } } else if (i.mode == 'F') Flood(p, yaw + i.yaw * f); else if (i.mode == 'L') Shine(p + Vector3.up * i.yaw, nm, 1, null); else Fire(p, 1);
            }
            // za scenka stoi skala, zeby nie wygladala na wrzucona na srodek
            for (int i = -1; i <= 1; i++) if (P(.75f) && cave.Ground(o + side * i * Rf(1.4f, 2.2f) - n * Rf(.7f, 1.3f) + Vector3.up * 2, out g) && Mathf.Abs(g.y - o.y) < 1.5f) Drop(P(.55f) ? "shard" + cave.Ri(3, 5) : "boulder" + cave.Ri(0, 5), g, Rf(0, 360), Rf(.7f, 1.25f), -.3f);
            upTo = int.MaxValue; if (placed == 0) return false; stages.Add(new KeyValuePair<string, Vector3[]>(sc.names.Split('|')[0], new[] { mid, n })); Take(mid, Mathf.Min(2.4f, sc.r * .45f)); if (r.name == null) r.name = Pick(sc.names); return true;
        }

        // ---------- ogien ----------
        readonly List<Transform> flames = new List<Transform>();
        /// Pochodnia: misa na slupku, plomien sie rusza
        bool Fire(Vector3 p, float s)
        {
            var o = Drop("torch", p, Rf(0, 360), s, -.6f); if (!o) return false; var t = o.transform; Flame("fire", t.position + t.rotation * Vector3.up * 1.3f * s, s); var l = Shine(t.position + Vector3.up * (1.3f * s + .75f), "fire", 1.15f * s, null); return l != null;
        }
        void Flame(string n, Vector3 p, float s) { var o = Put(n, p, Rf(0, 360), s); o.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off; flames.Add(o.transform); }
        void Torch(Room r) { Vector3 p; for (int i = 0, n = r == cave.landmark ? 4 : 1; i < 14 && n > 0; i++) if (cave.Spot(r, .25f, .8f, out p) && Firm(p, .6f)) { if (Beacon_(p)) n--; } }
        /// Naturalne swiatlo danej mapy: pochodnia, kepa swiecacych grzybow albo krysztal
        bool Beacon_(Vector3 p) { if (Rust) return Fire(p, Rf(.9f, 1.15f)); if (Fung) { if (!Drop("mclus", p, Rf(0, 360), Rf(.8f, 1.3f), -.6f)) return false; Shine(p + Vector3.up * 1.2f, "glow", 1.1f, null); return true; } if (!Free(p, .7f, -.3f)) return false; Crystal(p, (Slope(p) + Dir(Rf(0, 6.28f)) * .2f).normalized, Rf(.7f, 1.3f), P(.3f), true); Take(p, .8f); return true; }
        /// Drobna ozdoba podlogi, inna na kazdej mapie
        string Bump_() { return Rust ? "boulder" + cave.Ri(0, 5) : Fung ? P(.45f) ? "caps" + cave.Ri(0, 3) : P(.7f) ? "leaf" + cave.Ri(0, 3) : "mclus" : "mite" + cave.Ri(0, 5); }
        string Stone_() { return Rust ? "shard" + cave.Ri(3, 5) : Fung ? P(.5f) ? "rootf" : "leaf" + cave.Ri(0, 3) : "slab" + cave.Ri(0, 3); }
        void Candles(Vector3 p, float s) { var o = Drop("candle1", p, Rf(0, 360), s, -.9f); if (!o) return; var t = o.transform; foreach (var c in new[] { new Vector3(0, .26f, 0), new Vector3(.13f, .15f, .05f), new Vector3(-.08f, .19f, .12f) }) Flame("spark", t.position + t.rotation * c * s, s); if (P(.45f)) Shine(t.position + Vector3.up * (.55f + .2f * s), "candle", 1.1f, null); }

        // ---------- skaly ----------
        /// Brzeg wyspy: glazy, kolce, pnacza zwisajace w dol
        void Rim(Room r)
        {
            int n = Mathf.RoundToInt(r.R * 2.4f); for (int i = 0; i < n; i++)
            {
                float a = (i + Rf(-.3f, .3f)) * 6.283f / n; var d = Dir(a); var q = cave.Edge(r, d); if (cave.PathDist(q) < 1.1f) continue; float k = Rf(0, 1);
                if (Fung && k < .55f) { Put(Vine, q + d * .55f + Vector3.down * .05f, Rf(0, 360), Rf(.8f, 1.6f)); if (Fung && P(.6f)) Drop("leaf" + cave.Ri(0, 3), q - d * .35f, Rf(0, 360), Rf(.7f, 1.3f), .2f); }
                else if (k < .72f) Drop(P(.62f) ? "boulder" + cave.Ri(0, 5) : "rubble1", q - d * Rf(.1f, .6f), Rf(0, 360), Rf(.35f, .95f), .9f); else if (k < .88f) Drop(Rust ? "shard3" : Bump_(), q - d * .4f, Rf(0, 360), Rf(.6f, 1), 1);
            }
        }
        /// Kamienie pod scianami groty
        void Foot(Room r)
        {
            Vector3 a, n, g; float step = 2.4f / Mathf.Max(3, r.R); for (float t = Rf(0, .3f); t < 6.283f; t += step * Rf(.7f, 1.5f)) { if (!Wall(r.pos + Vector3.up * 1.3f, Dir(t), r.R * 1.7f, out a, out n) || !cave.Ground(a + n * .5f, out g) || cave.PathDist(g) < .5f) continue; float k = Rf(0, 1); if (k < (Rust ? .5f : Fung ? .12f : .25f)) Put("rubble" + (P(.72f) ? 1 : 0), g + n * .15f + Vector3.down * .12f, Rf(0, 360), Rf(.55f, 1.2f), 6); else if (Rust && k < .72f) continue; else if (k < .8f) Drop(Stone_(), g + n * .3f, Rf(0, 360), Rf(.6f, 1.1f), .4f); else Drop(Bump_(), g + n * .5f, Rf(0, 360), Rf(.4f, .9f), .4f); }
        }
        /// Krysztaly to tylko ozdoba i swiatlo. Rosna z podlogi albo ze sciany.
        void Crystal(Vector3 p, Vector3 up, float s, bool b, bool light)
        {
            int k = s > 1.5f ? 2 : cave.Ri(0, 4); var o = Put("crys" + (b ? "b" : "a") + k, p - up * .1f, Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(Rf(-6, 6), Rf(0, 360), Rf(-6, 6)), Vector3.one * s); if (light) Shine(p + up * (1.1f + s * 1.1f), b ? "crysb" : "crysa", Mathf.Clamp(.55f + s * .5f, .6f, 2.4f), null);
        }
        /// To, co wyroslo samo: stalagmity ze swiecami, krysztaly, suche galezie, liscie, grzybki. Kazde miejsce ma inny zestaw.
        void Grow(Room r)
        {
            Vector3 p; bool fam = P(.5f); float area = r.rx * r.rz; int big = r == cave.landmark ? 3 : 1; string theme = Pick3(); System.Func<float, float, bool> at = (a, b) => cave.Spot(r, a, b, out spot) && (!r.open || Firm(spot, .5f));
            int mites = !Wet ? 0 : theme == "mites" ? cave.Ri(5, 10) * big : cave.Ri(0, 4) * big, crys = !Wet ? 0 : theme == "crystals" ? cave.Ri(3, 6) * big : P(.45f) ? big : 0, twigs = !Fung ? 0 : theme == "twigs" ? cave.Ri(4, 8) * big : cave.Ri(0, 3), wax = theme == "candles" ? cave.Ri(3, 6) * big : 0, stones = Mathf.RoundToInt(area * (Rust ? .06f : .025f)); for (int i = 0; i < wax; i++) if (at(.5f, .97f)) Candles(spot, Rf(.9f, 1.3f));
            for (int i = 0; i < mites; i++) if (at(.3f, .95f)) { p = spot; float s = Rf(.45f, 1.25f) * (r == cave.landmark ? 1.4f : 1); Drop("mite" + cave.Ri(0, 5), p, Rf(0, 360), s, .5f); }
            for (int i = 0; i < crys; i++) if (at(.45f, 1)) if (Free(spot, .7f, .3f)) { Crystal(spot, (Slope(spot) + Dir(Rf(0, 6.28f)) * Rf(0, .35f)).normalized, Rf(.6f, 1.5f), fam, i % 2 == 0); Take(spot, .8f); }
            for (int i = 0; i < twigs; i++) if (at(.3f, 1)) Drop("twig" + cave.Ri(0, 3), spot, Rf(0, 360), Rf(.7f, 1.3f), .2f); for (int i = 0; i < stones; i++) if (at(.3f, 1)) Drop("boulder" + cave.Ri(0, 5), spot, Rf(0, 360), Rf(.2f, .75f), .5f);
            if (Fung) { int leaves = Mathf.RoundToInt(area * .10f); for (int i = 0; i < leaves; i++) if (at(.35f, 1)) Drop(P(.6f) ? "leaf" + cave.Ri(0, 3) : P(.6f) ? "caps" + cave.Ri(0, 3) : "fern", spot, Rf(0, 360), Rf(.7f, 1.4f), .1f); }
            if (Wet && (theme == "steps" || P(.4f))) for (int i = 0; i < big * 2; i++) if (at(.5f, .95f)) Drop("slab" + cave.Ri(0, 3), spot, Rf(0, 360), Rf(.7f, 1.2f), .6f);
        }
        Vector3 spot; Cave.Bag<string> themes; string Pick3() { if (themes == null) themes = Fung ? new Cave.Bag<string>(cave.rnd, "twigs", "leaves", "leaves") : Wet ? new Cave.Bag<string>(cave.rnd, "mites", "mites", "steps", "bare", "crystals") : new Cave.Bag<string>(cave.rnd, "candles", "bare", "bare", "bare"); return themes.Next(); }

        // ---------- glebia ----------
        /// Dno, sciany i strop przepasci
        void Depths(Zone z)
        {
            Vector3 g, a, n, c; float area = z.a * z.b; bool fam = P(.5f), abyss = z.bottom == Bottom.Abyss; Color deep = cave.spec.deep; int lamps = Mathf.RoundToInt(area / 170);
            // zimna poswiata z dolu, zeby bylo widac, jak gleboko jest
            for (int i = 0; i < lamps; i++) { var p = z.At((i + Rf(-.3f, .3f)) * 6.283f / lamps * 2.4f, Rf(.15f, .85f)); if (!cave.Ground(new Vector3(p.x, z.floor + 9, p.z), out g)) continue; var l = Shine(g + Vector3.up * Rf(2.5f, 5), "deep", abyss ? 1.5f : 1, null); l.haze = abyss ? 13 : 8; }
            if (z.bottom == Bottom.River && !Wet) { Pool(z); for (int i = 0; i < 3; i++) { var p = z.At(i * 2.1f + Rf(0, 1), Rf(0, .5f)); if (cave.Ground(new Vector3(p.x, z.floor + 8, p.z), out g)) Shine(new Vector3(g.x, Cave.River(z) + 1.2f, g.z), "river", .8f, null); } }
            int rocks = Mathf.RoundToInt(area * .055f); for (int i = 0; i < rocks; i++)
            {
                var p = z.At(Rf(0, 6.283f), Mathf.Sqrt(Rf(0, 1)) * .98f); if (!cave.Ground(new Vector3(p.x, z.floor + 8, p.z), out g) || g.y > z.floor + 7) continue; float k = Rf(0, 1), s = Rf(.7f, 1.9f);
                if (k < .34f) Drop(Fung ? "rootf" : Wet ? "slab" + cave.Ri(0, 3) : "shard" + cave.Ri(0, 5), g, Rf(0, 360), s * 1.15f, .3f); else if (k < .62f) Drop(Bump_(), g, Rf(0, 360), s * 1.2f, .3f); else if (k < .80f) Drop("boulder" + cave.Ri(0, 5), g, Rf(0, 360), s * 1.1f, .3f); else if (k < .88f) Drop(Stone_(), g, Rf(0, 360), s, .3f); else if (Fung) Drop(P(.5f) ? "leaf2" : "caps2", g, Rf(0, 360), s, .1f); else Drop(Wet ? "algae" : "rubble1", g, Rf(0, 360), s, .1f);
            }
            for (int i = 0, k = Wet ? Mathf.RoundToInt(area / 300) : 0; i < k; i++) { var p = z.At(Rf(0, 6.283f), Rf(.3f, .95f)); if (cave.Ground(new Vector3(p.x, z.floor + 8, p.z), out g) && Free(g, 1.4f, .5f)) { Crystal(g, (Vector3.up + Dir(Rf(0, 6.28f)) * .3f).normalized, Rf(1.4f, 2.8f), fam, true); Take(g, 1.6f); } }
            // sciany: krysztaly i skalne kolce, takze wysoko
            int wall = Mathf.RoundToInt((z.a + z.b) * .62f); for (int i = 0; i < wall; i++)
            {
                float an = Rf(0, 6.283f); var from = z.At(an, .55f); from.y = Mathf.Lerp(z.floor + 3, z.top - 6, Rf(0, 1)); if (cave.Sample(from) < .5f) continue; var d = Flat(z.At(an, 1) - z.At(an, 0)); if (!cave.March(from, d, z.a, out a)) continue; if (cave.PathDist(a) < 1) continue; n = cave.Normal(a); if (n.y < -.5f) continue; var up = (n + Vector3.up * Rf(.3f, 1.1f)).normalized;
                if (Wet && P(.3f)) Crystal(a, up, Rf(.9f, 2.2f), P(.2f) ? !fam : fam, i % 2 == 0); else if (Fung) Put(P(.7f) ? "leaf" + cave.Ri(0, 3) : "caps" + cave.Ri(0, 3), a, Quaternion.FromToRotation(Vector3.up, up), Vector3.one * Rf(1, 2.2f)); else Put("shard" + cave.Ri(0, 5), a - n * .4f, Quaternion.FromToRotation(Vector3.up, (Vector3.up + n * Rf(.15f, .7f)).normalized) * Quaternion.Euler(0, Rf(0, 360), 0), Vector3.one * Rf(.9f, 2.4f));
            }
            // strop: wielkie sople i kolce
            int top = Wet ? Mathf.RoundToInt(area * .05f) : 0; for (int i = 0; i < top; i++)
            {
                var p = z.At(Rf(0, 6.283f), Mathf.Sqrt(Rf(0, 1)) * .95f); p.y = z.pos.y + 4; if (cave.Sample(p) < .4f || !cave.Ceiling(p, out c)) continue; float s = Rf(1, 3.4f) * (P(.25f) ? 1.6f : 1), room = c.y - Highest(p) - 5.5f; string m = P(.55f) ? "fang" + cave.Ri(0, 4) : "tite" + cave.Ri(0, 4); float len = Props.mesh[m].bounds.size.y; s = Mathf.Min(s, room / len); if (s > .45f) Put(m, c + Vector3.up * (.15f + .25f * s), Rf(0, 360), s, 4);
            }
            if (Rust) for (int i = 0, k = cave.Ri(2, 5); i < k; i++) BigChain(z); if (Fung) for (int i = 0; i < 3; i++) { var p = z.At(Rf(0, 6.283f), Rf(.1f, .8f)); p.y = z.pos.y + 4; if (cave.Sample(p) > .4f && cave.Ceiling(p, out c)) { float s = Mathf.Min(3.4f, (c.y - Highest(p) - 5) / 4.2f); if (s > .8f) Put("vine2", c + Vector3.up * .2f, Rf(0, 360), s); } }
        }
        /// Najwyzszy punkt, po ktorym ktos moze chodzic w poblizu (zeby nic nie wisialo na wysokosci glowy)
        float Highest(Vector3 p) { float h = -999, t; foreach (var r in cave.rooms) if (Flat2(p, r.pos) < r.R + 3) h = Mathf.Max(h, r.pos.y + r.step); foreach (var e in cave.tunnels) for (int i = 1; i < e.pts.Count; i++) if (Cave.Near(p, e.pts[i - 1], e.pts[i], out t) < 3.5f) h = Mathf.Max(h, Mathf.Lerp(e.pts[i - 1].y, e.pts[i].y, t)); return h; }
        static float Flat2(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return Mathf.Sqrt(x * x + z * z); }
        /// Gruby lancuch od wyspy do sciany albo stropu
        void BigChain(Zone z)
        {
            var r = z.rooms[cave.Ri(0, z.rooms.Count)]; float an = Rf(0, 6.283f); var a = cave.Edge(r, Dir(an)); if (cave.PathDist(a) < 1.2f) return; a += Vector3.down * .2f; Vector3 b; var d = (Dir(an) + Vector3.up * Rf(.5f, 1.1f)).normalized; if (!cave.March(a + d * 1.5f + Vector3.up * .5f, d, 60, out b) || (b - a).magnitude < 9) return; float s = Rf(1.7f, 2.6f), L = (b - a).magnitude; int n = Mathf.RoundToInt(L * 1.06f / (.47f * s)); var bd = new Boards(); var q = a;
            for (int i = 1; i <= n; i++) { float t = i / (float)n; var p = Vector3.Lerp(a, b, t) + Vector3.down * (4 * t * (1 - t) * L * .07f); bd.Copy("link", (p + q) * .5f, Quaternion.LookRotation(p - q) * Quaternion.Euler(0, 0, i % 2 * 90), s); q = p; } bd.Flush("Lancuch", deco, 0); Drop("boulder1", a - Dir(an) * .8f, 0, .8f, -9, false);
        }
        /// Plytka rzeka na dnie
        void Pool(Zone z)
        {
            var g = new GameObject("Rzeka"); g.transform.SetParent(transform, false); g.transform.position = new Vector3(z.pos.x, Cave.River(z), z.pos.z); var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>(); int K; float h; var wet = cave.Stream(z, out h, out K); var at = new Dictionary<int, int>();
            System.Func<int, int, int> P_ = (i, j) => { int o, k = i + j * (K + 1); if (!at.TryGetValue(k, out o)) { at[k] = o = v.Count; v.Add(new Vector3((i / (float)K * 2 - 1) * h, 0, (j / (float)K * 2 - 1) * h)); n.Add(Vector3.up); } return o; };
            for (int j = 0; j < K; j++) for (int i = 0; i < K; i++) if (wet[i, j] || wet[i + 1, j] || wet[i, j + 1] || wet[i + 1, j + 1]) { int a = P_(i, j), b = P_(i + 1, j), c = P_(i, j + 1), d = P_(i + 1, j + 1); t.AddRange(new[] { a, c, d, a, d, b }); }
            g.AddComponent<MeshFilter>().sharedMesh = Props.Build("rzeka", v, n, null, t.ToArray()); var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = Water_(); r.shadowCastingMode = ShadowCastingMode.Off;
        }
        Material wm; Material Water_() { if (!wm) { wm = Props.New("Water", Props.water); var d = cave.spec.river; wm.SetColor("_Deep", new Color(d.r * .10f, d.g * .10f, d.b * .10f)); wm.SetColor("_Shallow", new Color(d.r * .42f, d.g * .42f, d.b * .42f)); } return wm; }
        /// Miejsca, gdzie woda uderza o dno (x, y, z, szerokosc): tam unosi sie mgielka
        public readonly List<Vector4> splash = new List<Vector4>(); Material fm;
        /// Wodospady: losowe miejsce, szerokosc i wysokosc. Najwiecej w zalanym szybie, prawie zawsze tam, gdzie plynie rzeka.
        void Falls(Zone z)
        {
            int want = Wet ? cave.Ri(1, 4) : z.bottom == Bottom.River ? cave.Ri(1, 3) : P(.35f) ? 1 : 0; Vector3 a, n, g; float t;
            for (int k = 0; k < 60 && want > 0; k++)
            {
                float an = Rf(0, 6.283f), w = Rf(1.6f, Wet ? 5.5f : 3.6f); var from = z.At(an, .5f); from.y = Mathf.Lerp(z.pos.y, z.top - 3, Rf(.25f, .95f)); if (cave.Sample(from) < 1 || !cave.March(from, Flat(z.At(an, 1) - z.At(an, 0)), z.a, out a)) continue; n = Flat(cave.Normal(a, 2)); if (n == Vector3.zero) continue; var side = Vector3.Cross(Vector3.up, n); var p = a + n * 1.9f; if (!cave.March(p, Vector3.down, 90, out g)) continue; float low = Mathf.Max(g.y, Wet ? water : Mathf.Max(Cave.River(z), g.y)), H = a.y - low; if (H < 9 || low > z.floor + 9 && !(Wet && low <= water + .1f)) continue; bool ok = true;
                foreach (var r in cave.rooms) if (r.pos.y < a.y + 2 && Flat2(p, r.pos) < r.R + w * .5f + 1) ok = false; foreach (var e in cave.tunnels) for (int i = 1; i < e.pts.Count && ok; i++) if (Cave.Near(p, e.pts[i - 1], e.pts[i], out t) < w * .5f + e.width * .5f + 1.2f) ok = false; foreach (var s in splash) if (Flat2(p, s) < 14) ok = false; if (!ok) continue; want--;
                // wstega: 6 plaskich pasow, wyplywa ze skaly lukiem i spada
                var v = new List<Vector3>(); var no = new List<Vector3>(); var u = new List<Vector2>(); var ix = new List<int>(); const int C = 6; int R = 5 + Mathf.RoundToInt(H / 3.5f); var bend = new float[C + 1]; for (int i = 0; i <= C; i++) bend[i] = Rf(-.28f, .28f);
                System.Func<int, int, Vector3> at = (r, c) => { float f = r / (float)R, y = f < .25f ? f * f * 1.2f : .075f + (f - .25f) * 1.2333f, x = (c / (float)C - .5f) * w * (1 + .25f * f); return a - n * .8f + n * Mathf.Min(2.7f, 1 + r * .85f) + side * x + n * bend[c] * (1 + f) + Vector3.up * (.4f - y * (H + .6f)); };
                for (int r = 0; r < R; r++) for (int c = 0; c < C; c++) { int o = v.Count; v.Add(at(r, c)); v.Add(at(r, c + 1)); v.Add(at(r + 1, c)); v.Add(at(r + 1, c + 1)); var q = Vector3.Cross(v[o + 1] - v[o], v[o + 2] - v[o]).normalized; if (Vector3.Dot(q, n) < 0) q = -q; for (int i = 0; i < 4; i++) { no.Add(q); u.Add(new Vector2((c + (i & 1)) / (float)C, v[o].y > a.y + .3f && i < 2 ? 0 : a.y + .4f - v[o + i].y)); } ix.AddRange(new[] { o, o + 1, o + 2, o + 1, o + 3, o + 2 }); }
                var g2 = new GameObject("Wodospad"); g2.transform.SetParent(transform, false); g2.AddComponent<MeshFilter>().sharedMesh = Props.Build("wodospad", v, no, u, ix.ToArray()); var mr = g2.AddComponent<MeshRenderer>(); if (!fm) { fm = Props.New("Fall", null); fm.SetColor("_Color", cave.spec.river); fm.SetFloat("_Self", Fung ? .30f : Rust ? .10f : .06f); } mr.sharedMaterial = fm; mr.shadowCastingMode = ShadowCastingMode.Off;
                var hit = new Vector3(p.x, low, p.z); splash.Add(new Vector4(hit.x, hit.y, hit.z, w)); Shine(hit + n * 2 + Vector3.up * 2.4f, "river", 1.5f, null).haze = 4; Shine(a + n * 2.5f + Vector3.down * H * .35f, "river", .7f, null); for (int i = 0; i < 6; i++) { var b = hit + Dir(i * 1.05f) * (w * .5f + Rf(.3f, 1.4f)); if (!cave.Ground(b + Vector3.up * 3, out g)) continue; if (plan != null) CaveModels.Put("cv_boulder_" + (char)('a' + cave.Ri(0, 5)), g + Vector3.down * .1f, Rf(0, 360), deco); else Drop("boulder" + cave.Ri(0, 5), g, Rf(0, 360), Rf(.6f, 1.5f), -.5f); } Take(hit, w * .6f + 1);
            }
        }
        /// Snop swiatla z dziury w stropie
        void Sky(Vector4 q)
        {
            Vector3 g; var top = new Vector3(q.x, q.y + 5, q.z); if (!cave.March(top + Vector3.down * 4, Vector3.down, 90, out g)) return; float L = top.y - g.y; var o = new GameObject("Snop swiatla"); o.transform.SetParent(transform, false); o.transform.position = top; o.transform.rotation = Quaternion.Euler(Rf(-7, 7), Rf(0, 360), Rf(-7, 7)); var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>(); var t = new List<int>(); const int K = 28;
            for (int i = 0; i <= K; i++) { float a = i * 6.283f / K; var d = Dir(a); v.Add(d * q.w * .62f); v.Add(d * (q.w * .9f + L * .12f) + Vector3.down * L); n.Add(d); n.Add(d); u.Add(new Vector2(i / (float)K, 0)); u.Add(new Vector2(i / (float)K, 1)); if (i == K) continue; int b = i * 2; t.AddRange(new[] { b, b + 1, b + 2, b + 2, b + 1, b + 3 }); }
            o.AddComponent<MeshFilter>().sharedMesh = Props.Build("snop", v, n, u, t.ToArray()); var r = o.AddComponent<MeshRenderer>(); r.sharedMaterial = Beam_(); r.shadowCastingMode = ShadowCastingMode.Off;
            var s = new GameObject("Swiatlo z gory"); s.transform.SetParent(transform, false); s.transform.position = top; s.transform.rotation = o.transform.rotation * Quaternion.Euler(90, 0, 0); var l = s.AddComponent<Light>(); l.type = LightType.Spot; l.spotAngle = 34; l.innerSpotAngle = 16; l.color = cave.spec.sky; l.intensity = 300; l.range = L + 12; l.shadows = LightShadows.None; l.enabled = false; look.lamps.Add(new Lamp { l = l, i = 300, p = Vector3.Lerp(top, g, .5f), glow = 0, power = false });
        }
        Material bm; Material Beam_() { if (!bm) { bm = Props.New("Shaft", null); bm.SetColor("_Color", cave.spec.sky * .5f); } return bm; }

        // ---------- przejscia ----------
        void Trail(Tunnel t)
        {
            var dir = Cave.Way2(t.a.pos, t.b.pos); if (t.way == Way.Bridge) { foreach (var e in new[] { t.p0, t.p1 }) if (P(.55f)) { var sd = Vector3.Cross(Vector3.up, dir) * (P(.5f) ? 1 : -1); Vector3 g; if (cave.Ground(e + sd * (t.width * .5f + 1) - dir * (e == t.p0 ? .7f : -.7f) + Vector3.up * 1.5f, out g) && Mathf.Abs(g.y - e.y) < 1.2f) { Beacon_(g); } } return; }
            float lamp = Rf(3, 8), last = 0; int side = 1; string st = Fung ? "roots" : Wet ? P(.6f) ? "spikes" : "pipes" : "cable"; bool fam = P(.5f); Vector3 prev = Vector3.zero; bool has = false;
            for (int k = 1; k < t.pts.Count - 1; k++)
            {
                last += 2; lamp += 2; if (k < t.from || k > t.to) { has = false; continue; } Vector3 g, a, n, c; if (!cave.Ground(t.pts[k] + Vector3.up * 1.6f, out g)) continue; var d = Flat(t.pts[k + 1] - t.pts[k - 1]); var sd = new Vector3(-d.z, 0, d.x); side = -side;
                if (t.tight && t.Sq(k) > .3f) { Slim(t, k, g, d, sd * side); has = false; continue; }
                if (t.way != Way.Gorge) { if (P(.4f)) Drop(P(.6f) ? "boulder" + cave.Ri(0, 5) : Fung ? "leaf1" : Rust ? "rubble1" : "mite1", g + sd * side * t.width * .46f, Rf(0, 360), Rf(.25f, .6f), -.6f); if (lamp > 13 && P(.5f)) { lamp = 0; if (Rust) Candles(g + sd * side * t.width * .4f, 1.2f); else if (Fung) { if (Drop("mclus", g + sd * side * t.width * .4f, 0, .6f, -.8f)) Shine(g + sd * side * t.width * .4f + Vector3.up, "glow", .6f, null); } else Drop("lantern", g + sd * side * t.width * .4f, 0, 1.2f, -.8f); } continue; }
                if (!Wall(g + Vector3.up * 1.4f, sd * side, 9, out a, out n)) continue; Vector3 f; if (cave.Ground(a + n * .55f, out f)) { float q = Rf(0, 1); if (q < .3f) Drop(Stone_(), f, Rf(0, 360), Rf(.6f, 1.1f), -.2f); else if (q < .55f) Drop(Bump_(), f + n * .2f, Rf(0, 360), Rust ? Rf(.2f, .5f) : Rf(.4f, .9f), -.2f); else if (q < (Rust ? .8f : .6f)) Put("rubble1", f + Vector3.down * .1f, Rf(0, 360), Rf(.6f, 1.1f), 6); else if (Fung) Drop(P(.5f) ? "leaf0" : "caps0", f, Rf(0, 360), Rf(.8f, 1.4f), -.3f); }
                if (cave.Ceiling(g + Vector3.up, out c)) { float h = c.y - g.y; if (st == "roots" && P(.5f)) Put(Vine, c + sd * Rf(-1, 1), Rf(0, 360), Mathf.Min(1.6f, (h - 2.4f) / 4.2f)); else if (Wet && st == "spikes" && P(.8f)) { string m = "fang" + cave.Ri(0, 4); float s = Mathf.Min(Rf(.6f, 1.6f), (h - 3.2f) / Props.mesh[m].bounds.size.y); if (s > .3f) Put(m, c + sd * Rf(-1, 1) + Vector3.up * .3f, Rf(0, 360), s, 5); } if (st == "cable" && !Fung && k % 2 == 0) { var w = a + n * .25f + Vector3.up * 2.2f; if (has) wires.Sag(prev, w, .35f, .03f, "black"); prev = w; has = false; } }
                if (lamp > 12) { lamp = Rf(-3, 2); if (Wet && P(.5f)) { if (cave.Ground(a + n * .6f, out f)) Crystal(f, (Vector3.up + n * .5f).normalized, Rf(.7f, 1.5f), fam, true); } else if (Rust && P(.75f)) { if (P(.6f)) Fire(f + n * .3f, .9f); else Drop("lantern", f + n * .2f, Rf(0, 360), 1.2f, -.6f); } else if (Fung) { if (P(.5f)) OnWall("mshelf", a + n * 2 + Vector3.up * .3f, -n, 5, Rf(.8f, 1.3f), out n); Shine(a + n * 1.1f + Vector3.up * .9f, "glow", .9f, null); } else WallLamp(g + Vector3.up * 2.3f, sd * side, 8, Wet ? P(.3f) ? "red" : "cold" : "lamp", 1); }
            }
        }
    
        Boards slim; int frames;
        /// Ciasna szczelina: stemple i belka nad glowa, czasem pajeczyna, kosci albo jedna swieczka. Srodek zostaje wolny.
        void Slim(Tunnel t, int k, Vector3 g, Vector3 d, Vector3 sd)
        {
            Vector3 a, b, n, c, f; if (slim == null) slim = new Boards(); if (!Wall(g + Vector3.up * 1.2f, sd, 4, out a, out n)) return;
            if (!Fung && k % 2 == 0 && P(.72f) && Wall(g + Vector3.up * 1.2f, -sd, 4, out b, out c) && cave.Ceiling(g + Vector3.up, out c))
            {
                float w0 = Flat2(a, g) - .10f, w1 = Flat2(b, g) - .10f, h = Mathf.Min(c.y - g.y - .02f, 2.75f); if (w0 > .75f && w1 > .75f && w0 + w1 < 3.6f && h > 2.15f)
                {
                    string m = Wet ? P(.5f) ? "rust" : "iron" : P(.5f) ? "plank1" : "plank2"; float th = Wet ? .13f : .19f, tip = P(.25f) ? Rf(-.22f, .22f) : Rf(-.05f, .05f); var p0 = g + sd * w0; var p1 = g - sd * w1; var top = Vector3.up * (h - th * .5f); slim.Beam(p0 - Vector3.up * .3f + d * Rf(-.08f, .08f), p0 + top - sd * Rf(0, .08f), th, m); slim.Beam(p1 - Vector3.up * .3f, p1 + top + sd * Rf(0, .08f), th, m); slim.Beam(p0 + top + sd * .2f + Vector3.up * tip * .5f, p1 + top - sd * .2f - Vector3.up * tip * .5f, th * 1.1f, m);
                    if (P(.4f)) slim.Beam(p0 + Vector3.up * (h - .62f), p0 + top - sd * .45f, th * .6f, m); if (P(.3f)) { var q = p0 + top - sd * Rf(.3f, .8f) - Vector3.up * th * .5f; wires.Line(q, q - Vector3.up * Rf(.12f, .3f), .02f, "rope"); }
                }
            }
            if (Fung && P(.5f) && cave.Ceiling(g + Vector3.up, out c)) Put(Vine, c + sd * Rf(.4f, .9f), Rf(0, 360), Rf(.12f, .26f)); if (P(.16f) && cave.Ground(a + n * .32f + Vector3.up * .4f, out f)) Put("bones", f, Rf(0, 360), Rf(.5f, .75f));
            if (P(t.loop ? .10f : .16f) && cave.Ground(a + n * .3f + Vector3.up * .4f, out f)) { if (Fung) { Put("mclus", f, Rf(0, 360), .55f); Shine(f + n * .4f + Vector3.up * .5f, "glow", .35f, null); } else { Put("candle1", f, Rf(0, 360), .8f); Shine(f + n * .1f + Vector3.up * .42f, "candle", 1, null); } }
        }
    }
}
