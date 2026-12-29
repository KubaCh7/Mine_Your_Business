// Losowy generator jaskini. Czysta logika: ten sam seed daje zawsze te sama jaskinie
// (w grze sieciowej wystarczy, ze host wysle graczom typ jaskini i seed).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    public enum CaveType { RustyVein, FungalHollow, FloodedShaft }
    public enum RoomKind { Station, Landmark, Medium, Small, Vault, Exit }
    /// Way: szczelina w skale, most, naturalny luk skalny, rampa
    public enum Way { Gorge, Bridge, Arch, Ramp }
    /// Co jest na dnie przepasci: otchlan z mgla, rzeka z kamieniami, dno, po ktorym mozna chodzic
    public enum Bottom { Abyss, River, Basin }

    /// Wielka przepasc. Wyspy i polki stoja w srodku, na roznych wysokosciach.
    public class Zone
    {
        public int id; public Vector3 pos; public float a, b, turn, floor, top, sky; public Bottom bottom; public bool exit; public Zone from; public List<Room> rooms = new List<Room>();
        /// 0 = srodek, 1 = sciana
        public float Q(float x, float z) { float dx = x - pos.x, dz = z - pos.z, c = Mathf.Cos(turn), s = Mathf.Sin(turn), u = (dx * c + dz * s) / a, v = (dz * c - dx * s) / b; return Mathf.Sqrt(u * u + v * v); }
        public float Ext(Vector3 d) { float c = Mathf.Cos(turn), s = Mathf.Sin(turn), u = (d.x * c + d.z * s) / a, v = (d.z * c - d.x * s) / b; return 1 / Mathf.Sqrt(u * u + v * v + 1e-6f); }
        public Vector3 At(float an, float q) { float c = Mathf.Cos(turn), s = Mathf.Sin(turn), u = Mathf.Cos(an) * a * q, v = Mathf.Sin(an) * b * q; return new Vector3(pos.x + u * c - v * s, pos.y, pos.z + u * s + v * c); }
    }
    /// Miejsce, po ktorym sie chodzi: wyspa albo polka w przepasci (open) lub grota w scianie
    public class Room
    {
        public int id; public RoomKind kind; public Vector3 pos; public float rx, rz, h; public bool open; public string name; public Zone zone; public Room host;
        // wyglad losowany osobno dla kazdego miejsca. step = wysokosc uskoku na srodku, neck = wciecie pod spodem, flare = szeroka podstawa
        public RockCut cut; public Color tint = Color.white; public float wet, moss, turn, step, neck, flare;
        /// Ksztalt zamknietej komory: kopula, kanciaste wyrobisko (yaw = obrot) albo kilka zlepionych kopul (dx, dz, promien, wysokosc)
        public RoomUse use; public float depth; public Shape shape; public float yaw; public bool pocket; public readonly List<Vector4> lobes = new List<Vector4>(); public readonly List<Bump> bumps = new List<Bump>();
        /// 0 = srodek, 1 = sciana
        public float Q(float x, float z)
        {
            float dx = x - pos.x, dz = z - pos.z; if (shape == Shape.Lobes) { float m = 99; foreach (var l in lobes) { float u = dx - l.x, v = dz - l.y; m = Mathf.Min(m, Mathf.Sqrt(u * u + v * v) / l.z); } return m; }
            if (yaw != 0) { float c = Mathf.Cos(yaw), s = Mathf.Sin(yaw), u = dx * c + dz * s; dz = dz * c - dx * s; dx = u; } dx = Mathf.Abs(dx / rx); dz = Mathf.Abs(dz / rz); if (shape == Shape.Box) { dx *= dx * dx; dz *= dz * dz; dx *= dx; dz *= dz; return Mathf.Pow(dx * dx + dz * dz, 1 / 12f); } return Mathf.Sqrt(dx * dx + dz * dz);
        }
        /// Odleglosc od srodka do sciany w danym kierunku
        public float Ext(Vector3 d) { if (shape != Shape.Lobes) return 1 / Mathf.Max(1e-4f, Q(pos.x + d.x, pos.z + d.z)); float m = 0; foreach (var l in lobes) { float t = l.x * d.x + l.y * d.z, o = l.x * d.z - l.y * d.x; if (Mathf.Abs(o) < l.z) m = Mathf.Max(m, t + Mathf.Sqrt(l.z * l.z - o * o)); } return m; }
        public Vector3 At(float an, float q) { var d = new Vector3(Mathf.Cos(an), 0, Mathf.Sin(an)); return pos + d * (Ext(d) * q); }
        public float R { get { return Mathf.Max(rx, rz); } }
        public string Name { get { return name != null ? name : kind == RoomKind.Station ? "Train stop" : kind == RoomKind.Landmark ? "Great hall" : kind == RoomKind.Vault ? "Vault" : kind == RoomKind.Exit ? "Emergency exit" : "Place " + id; } }
    }
    /// Przejscie miedzy dwoma miejscami. pts = srodek sciezki razem z wysokoscia.
    public class Tunnel
    {
        public Room a, b; public Way way; public float width, height; public bool loop, blocked; /// Haulage drift with the track
        public bool haul; public int from, to; public List<Vector3> pts = new List<Vector3>();
        /// Ciasne przejscie: w srodku zweza sie do ok. 2,3 m szerokosci i 2,6 m wysokosci. Sq = jak bardzo jest scisniete w danym punkcie (0-1)
        public bool tight;
        public float Sq(float i) { if (!tight || to <= from) return 0; float k = Mathf.Clamp01((i - from) / (to - from)), s = Mathf.Clamp01(Mathf.Min(k, 1 - k) * 4); return s * s * (3 - 2 * s); }
        /// Most i przeszkody: dokladne punkty na obu brzegach. mid = srodek przeszkody, lever = komora z dzwignia do bramy
        public Vector3 p0, p1, mid; public Bar bar; public Room lever; /// Zabite deskami albo zamknieta brama
        public bool shut;
        public float Length { get { float l = 0; for (int i = 1; i < pts.Count; i++) l += Vector3.Distance(pts[i - 1], pts[i]); return l; } }
        /// Punkt na moscie (0-1), z lekkim zwisem
        public Vector3 Deck(float k) { return Vector3.Lerp(p0, p1, k) + Vector3.down * (4 * k * (1 - k) * Sag); }
        public float Sag { get { return Mathf.Min(1.5f, (p1 - p0).magnitude * .055f); } }
    }
    /// Komora zamknieta w skale. Wejsc mozna tylko po wysadzeniu sciany dynamitem.
    public class Secret { public Room room; public Vector3 wall, dir; public bool open, seen, sign; public int loot; public List<Vector3> way = new List<Vector3>(); }

    public class CaveSpec
    {
        public CaveType type; public string title, blurb, hall, vaultName; /// Mnoznik zarobku i trudnosc 1-5
        public float pay = 1; public int danger = 1; public float w = 300, d = 230;
        // wyglad: rock = jasna skala, ciemna skala, warstwy na scianach, pyl na podlodze, nalot
        public string[] rock; public Color fog, ambTop, ambLow, ambSide, tint, lamp; /// Poswiata z dna, swiatlo wpadajace z gory i dwa kolory krysztalow
        public Color deep, sky, crysA, crysB;
        /// Woda w rzekach i wodospadach: Rusty pomaranczowa od zelaza, Fungal swiecaca zielona, Flooded niebieska
        public Color river { get { return type == CaveType.RustyVein ? new Color(1, .52f, .12f) : type == CaveType.FungalHollow ? new Color(.16f, 1, .70f) : new Color(.18f, .62f, 1); } } public Color[] glow; public float fogDensity = .025f; public int skin;

        public static CaveSpec Get(CaveType t)
        {
            var s = new CaveSpec { type = t };
            if (t == CaveType.RustyVein) { s.title = "RUSTY VEIN"; s.blurb = "Old copper mine. Cave-ins, power cuts, runaway carts."; s.hall = "The heart"; s.vaultName = "Foreman vault"; s.pay = 1; s.danger = 2; }
            else if (t == CaveType.FungalHollow) { s.title = "FUNGAL HOLLOW"; s.blurb = "Giant glowing mushrooms. Jump on the caps, mind the spores."; s.hall = "Mother cap"; s.vaultName = "Hidden shelf"; s.pay = 1.8f; s.danger = 3; }
            else { s.title = "FLOODED SHAFT"; s.blurb = "The water keeps rising and it never goes back down."; s.hall = "The great lake"; s.vaultName = "Safe room"; s.pay = 2.2f; s.danger = 4; }
            s.Skin(0); return s;
        }
        /// Jak jasne sa cienie i mgla. 1 = wszystko widac, 0 = calkiem czarno poza swiatlami. Tym jednym pokretlem ustawia sie groze.
        public static float Dark = .10f;
        /// r = kolory skaly, f = mgla w oddali, a = kolor cieni, l = lampy, t = lekki odcien calego obrazu
        void Set(string r, Color f, Color a, Color l, Color t) { rock = r.Split(' '); fog = f * Dark; fog.a = 1; f = fog; lamp = l; tint = t; a *= 1.75f * Dark; ambTop = a * 1.15f; ambLow = a * .60f + f * .5f; ambSide = new Color(a.r * .66f - a.b * .10f, a.g * .42f, a.b * .44f); }
        void Glow(float r, float g, float b, float sr, float sg, float sb, string a, string c) { deep = new Color(r, g, b); sky = new Color(sr, sg, sb); crysA = Cave.Hx(a); crysB = Cave.Hx(c); }
        /// Cztery dobrane recznie zestawy kolorow na kazdy typ jaskini. Cienie sa kolorowe (granat, fiolet, zielen), a lampy im przeciwne.
        public void Skin(int k)
        {
            skin = k; int g = (type == CaveType.RustyVein ? 0 : type == CaveType.FungalHollow ? 4 : 8) + k;
            if (g == 0) Glow(.16f, .42f, 1, 1, .84f, .66f, "5A4BE0", "2E8CF0"); else if (g == 1) Glow(.12f, .55f, 1, 1, .88f, .74f, "3A7CF0", "8A5AF0"); else if (g == 2) Glow(.42f, .30f, 1, 1, .90f, .70f, "8A4AE8", "E05AB0"); else if (g == 3) Glow(.62f, .22f, .95f, 1, .78f, .62f, "D04AC8", "6A5AF0");
            else if (g == 4) Glow(.08f, .85f, .95f, 1, .74f, .72f, "2EC8E0", "9A6AF0"); else if (g == 5) Glow(.46f, .30f, 1, 1, .86f, .78f, "7A5AF0", "E060B8"); else if (g == 6) Glow(.10f, .75f, .62f, 1, .88f, .60f, "F09A3A", "3AC8A0"); else if (g == 7) Glow(.14f, .66f, 1, 1, .80f, .80f, "4AB0F8", "F07AA0");
            else if (g == 8) Glow(.05f, .72f, 1, .78f, .92f, 1, "1EC8D8", "F0704A"); else if (g == 9) Glow(.06f, .95f, .78f, .92f, 1, .84f, "2ED8A8", "F0A03A"); else if (g == 10) Glow(.08f, .60f, .95f, 1, .86f, .70f, "3A9AF0", "F0643A"); else Glow(.04f, .80f, .92f, .82f, .94f, 1, "2ED0E8", "E8508A");
            Color warm = new Color(1, .97f, .93f), cool = new Color(.95f, .98f, 1), green = new Color(.95f, 1, .97f);
            if (type == CaveType.RustyVein)
            {
                if (k == 0) Set("8E6E5E 4C3A44 A65E3C 8E7662 5E7C72", new Color(.030f, .024f, .046f), new Color(.070f, .056f, .118f), new Color(1, .66f, .34f), warm);      // brazowa, fioletowe cienie
                else if (k == 1) Set("70748A 343850 94563A 7A7470 8C8676", new Color(.018f, .026f, .050f), new Color(.046f, .064f, .124f), new Color(1, .68f, .36f), warm); // szary lupek i rdza
                else if (k == 2) Set("A68A5E 5E4C4E 90603E 9E8862 70744A", new Color(.034f, .026f, .040f), new Color(.082f, .062f, .100f), new Color(1, .74f, .42f), warm); // piaskowiec
                else Set("94564A 482832 B8653C 825E4E 5C786C", new Color(.038f, .018f, .040f), new Color(.088f, .044f, .100f), new Color(1, .60f, .30f), warm);            // zelazista czerwien
            }
            else if (type == CaveType.FungalHollow)
            {
                // kolory poswiaty grzybow: kazda komora wylosuje jeden z nich
                Color teal = new Color(.40f, 1, .82f), violet = new Color(.66f, .50f, 1), amber = new Color(1, .74f, .36f), rose = new Color(1, .52f, .56f), blue = new Color(.42f, .74f, 1), lime = new Color(.72f, 1, .42f);
                glow = k == 0 ? new[] { teal, teal, amber, violet } : k == 1 ? new[] { violet, violet, teal, rose } : k == 2 ? new[] { amber, amber, lime, teal } : new[] { blue, blue, rose, teal };
                if (k == 0) Set("44706E 203844 3A5A58 426050 5C8436", new Color(.008f, .036f, .042f), new Color(.024f, .084f, .096f), new Color(.42f, 1, .82f), green);       // morska zielen
                else if (k == 1) Set("5A7A5A 26403A 6A5A7E 4E6A44 6E8E3A", new Color(.012f, .036f, .030f), new Color(.034f, .088f, .070f), new Color(.70f, .55f, 1), green);  // zielen z fioletem
                else if (k == 2) Set("6E7A48 34402E 5A6A3A 66703E 78863A", new Color(.020f, .036f, .022f), new Color(.052f, .084f, .052f), new Color(1, .76f, .38f), green);  // oliwka i bursztyn
                else Set("6E9E90 30524E 4E8480 5E7A64 6A9258", new Color(.010f, .038f, .040f), new Color(.030f, .088f, .092f), new Color(.55f, .9f, 1), green); // jasny szmaragd
            }
            else
            {
                if (k == 0) Set("527894 20354C 426E7C 5E6E78 4E8E7E", new Color(.008f, .024f, .052f), new Color(.022f, .060f, .124f), new Color(.80f, .93f, 1), cool);        // niebieski lupek
                else if (k == 1) Set("628674 284240 4E7462 627264 729E52", new Color(.010f, .034f, .038f), new Color(.026f, .076f, .084f), new Color(.88f, 1, .82f), green); // zielonkawy beton
                else if (k == 2) Set("5A6E8C 222E48 46607E 5C687A 4AA0A0", new Color(.008f, .022f, .056f), new Color(.024f, .054f, .130f), new Color(.74f, .92f, 1), cool); // granat
                else Set("4A5C72 1C2636 3E566C 505A66 427E7C", new Color(.006f, .018f, .042f), new Color(.018f, .048f, .102f), new Color(.78f, .89f, 1), cool);              // czarny lupek
            }
        }
    }

    public partial class Cave
    {
        public int tries; public string fault = ""; public readonly CaveSpec spec; public readonly int seed; public readonly System.Random rnd;
        public List<Zone> zones = new List<Zone>(); public List<Room> rooms = new List<Room>(); public List<Tunnel> tunnels = new List<Tunnel>();
        /// Kamienie do skakania (x, y, z, promien), zejscia na dno i dziury w stropie, przez ktore wpada swiatlo
        public List<Vector4> stones = new List<Vector4>(), skies = new List<Vector4>(); public List<List<Vector3>> descents = new List<List<Vector3>>();
        public Room station, landmark, vault, exit; public float floorMin, floorMax; readonly bool whole;

        /// Tworzy jaskinie i sprawdza, czy da sie dojsc do kazdego miejsca i wrocic. Jak nie, losuje jeszcze raz.
        /// Ten sam typ i seed daja u kazdego gracza dokladnie ta sama jaskinie.
        public static Cave Make(CaveType t, int seed)
        {
            Cave c = null; for (int i = 0; i < 24 && (c == null || !c.Good); i++) { c = new Cave(t, seed, i); c.tries = i + 1; c.Good = c.whole && c.rail && c.Walkable() && c.Sound(); Faults?.Invoke(c); } c.Mesh(); return c;
        }
        /// Passed every check. Faults: tests hear about every drawn cave, the rejected ones too
        public bool Good { get; private set; } public static Action<Cave> Faults;
        public Cave(CaveType t, int seed, int attempt = 0)
        {
            spec = CaveSpec.Get(t); this.seed = seed; rnd = new System.Random(seed * 7919 + (int)t * 101 + 17 + attempt * 1000003);
            spec.Skin(Ri(0, 4)); for (int i = 0; i < 60 && !whole; i++) whole = Layout(); if (!whole) return; Looks();
            if (Flooded) FloodExtras(); else Extras();
            Cuts(); Fill(); /* no Secrets(): dynamite does not work online yet, so there are no walls to blow up */
        }
        public float Rf(float a, float b) { return a + (float)rnd.NextDouble() * (b - a); }
        public int Ri(int a, int b) { return rnd.Next(a, b); }
        bool Chance(float p) { return rnd.NextDouble() < p; }

        // ---------- pomocnicze ----------
        /// Najnizsze dno w calej jaskini
        public float Lowest { get { float l = 1e9f; foreach (var z in zones) l = Mathf.Min(l, z.floor); foreach (var r in rooms) l = Mathf.Min(l, r.pos.y); foreach (var s in shafts) l = Mathf.Min(l, s.floor.y); return l; } }
        static float D2(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return Mathf.Sqrt(x * x + z * z); }
        static Vector3 To(Vector3 a, Vector3 b) { var d = b - a; d.y = 0; return d.normalized; }
        static float SegD(Vector3 p, Vector3 a, Vector3 b, out float t)
        {
            float x = b.x - a.x, z = b.z - a.z, l = x * x + z * z; t = l < 1e-5f ? 0 : Mathf.Clamp01(((p.x - a.x) * x + (p.z - a.z) * z) / l);
            float dx = p.x - a.x - x * t, dz = p.z - a.z - z * t; return Mathf.Sqrt(dx * dx + dz * dz);
        }
        static float Cr(Vector3 p, Vector3 q, Vector3 r) { return (q.x - p.x) * (r.z - p.z) - (q.z - p.z) * (r.x - p.x); }
        static bool Crosses(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { return Cr(a, b, c) * Cr(a, b, d) < 0 && Cr(c, d, a) * Cr(c, d, b) < 0; }
        static float Gap(Room a, Room b) { var d = To(a.pos, b.pos); return D2(a.pos, b.pos) - E(a, d) - E(b, -d); }
        Room Add(RoomKind k, Zone z, Vector3 p, float r, bool open) { var o = new Room { id = rooms.Count, kind = k, zone = z, pos = p, rx = r, rz = r * Rf(.82f, 1), h = open ? 11 : r * Rf(.95f, 1.2f), open = open }; rooms.Add(o); if (open) z.rooms.Add(o); return o; }
        Tunnel Link(Room a, Room b, Way w, bool loop) { var t = new Tunnel { a = a, b = b, way = w, loop = loop, width = w == Way.Bridge ? Rf(1.9f, 2.7f) : w == Way.Arch ? Rf(3, 4.2f) : w == Way.Ramp ? Rf(3.6f, 5) : Rf(4.2f, 6.4f), height = w == Way.Gorge ? Rf(9, 16) : 5 }; tunnels.Add(t); return t; }

        // ---------- uklad ----------
        float Cost(Room a, Room b)
        {
            float g = Gap(a, b), c = Mathf.Max(1, g) + Mathf.Max(0, g - 25) * 9, t; foreach (var o in a.zone.rooms) if (o != a && o != b && SegD(o.pos, a.pos, b.pos, out t) < o.R + 2.6f) c += 150;
            foreach (var e in tunnels) if (e.a.zone == a.zone && e.a != a && e.b != a && e.a != b && e.b != b && Crosses(a.pos, b.pos, e.a.pos, e.b.pos)) c += 90; return c;
        }
        /// Koszt przejscia: przeszkoda liczy sie jak dluga droga, wiec trasa do pociagu ja omija
        static int Toll(Tunnel t) { return t.bar == Bar.None || t.bar == Bar.Steam || t.bar == Bar.Puff ? 1 : 7; }
        public int[] Dist(Room from, Tunnel without = null)
        {
            var d = new int[rooms.Count]; for (int i = 0; i < d.Length; i++) d[i] = 999; d[from.id] = 0; bool more = true;
            while (more) { more = false; foreach (var e in tunnels) if (!e.blocked && e != without) { int a = d[e.a.id], b = d[e.b.id], c = Toll(e); if (a + c < b) { d[e.b.id] = a + c; more = true; } else if (b + c < a) { d[e.a.id] = b + c; more = true; } } }
            return d;
        }
        /// Czy po zamknieciu przejscia nadal da sie dojsc wszedzie?
        public bool CanBlock(Tunnel t) { if (t.blocked) return false; foreach (int x in Dist(station, t)) if (x == 999) return false; return true; }
        public List<Tunnel> Route(Room from, Room to)
        {
            var d = Dist(to); var r = new List<Tunnel>(); var u = from; int guard = 0;
            while (u != to && guard++ < 99) { Tunnel n = null; Room nr = null; foreach (var e in tunnels) if (!e.blocked) { Room v = e.a == u ? e.b : e.b == u ? e.a : null; if (v != null && d[v.id] + Toll(e) == d[u.id] && (n == null || !e.loop)) { n = e; nr = v; } } if (n == null) break; r.Add(n); u = nr; }
            return r;
        }

        // ---------- wysokosci i sciezki ----------
        static float Steep(Way w) { return w == Way.Bridge ? .30f : w == Way.Arch ? .38f : w == Way.Ramp ? .50f : .42f; }
        /// Dodatkowe przejscia. Moga przechodzic nad innymi, jesli jest dosc miejsca w pionie.
        void Loops(Bag<Way> W)
        {
            foreach (var z in zones)
            {
                var c = new List<Tunnel>(); foreach (var a in z.rooms) foreach (var b in z.rooms)
                    {
                        if (a.id >= b.id) continue; bool has = false; foreach (var e in tunnels) if (e.a == a && e.b == b || e.a == b && e.b == a) has = true; float g = Gap(a, b), dy = Mathf.Abs(a.pos.y - b.pos.y), t; if (has || g > 30 || dy > g * .34f) continue; bool ok = true;
                        foreach (var o in z.rooms) if (o != a && o != b && SegD(o.pos, a.pos, b.pos, out t) < o.R + 2.4f && Mathf.Lerp(a.pos.y, b.pos.y, t) - o.pos.y < 5.5f) ok = false; foreach (var e in tunnels) if (Crosses(a.pos, b.pos, e.a.pos, e.b.pos)) { float k = Meet(a.pos, b.pos, e.a.pos, e.b.pos), m = Meet(e.a.pos, e.b.pos, a.pos, b.pos); if (Mathf.Abs(Mathf.Lerp(a.pos.y, b.pos.y, k) - Mathf.Lerp(e.a.pos.y, e.b.pos.y, m)) < 5.5f) ok = false; }
                        if (ok) c.Add(new Tunnel { a = a, b = b, width = g * Rf(.7f, 1.4f) });
                    }
                c.Sort((x, y) => x.width.CompareTo(y.width)); int n = 0, want = Ri(1, 3); foreach (var t in c) { if (n >= want) break; bool ok = true; foreach (var e in tunnels) if (e.loop && Crosses(t.a.pos, t.b.pos, e.a.pos, e.b.pos)) ok = false; if (!ok) continue; var w = W.Next(); Link(t.a, t.b, w == Way.Ramp ? (Rusty ? Way.Bridge : Way.Arch) : w, true); n++; }
            }
        }
        static float Meet(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { float x = b.x - a.x, z = b.z - a.z, u = d.x - c.x, v = d.z - c.z, k = x * v - z * u; return Mathf.Abs(k) < 1e-5f ? .5f : ((c.x - a.x) * v - (c.z - a.z) * u) / k; }
        /// Czesc szczelin w skale jest naprawde ciasna (zawsze co najmniej jedna)
        void Narrow()
        {
            var l = new List<Tunnel>(); foreach (var t in tunnels) if (t.way == Way.Gorge && t.bar == Bar.None && t.a != station && t.b != station && Gap(t.a, t.b) > 7 && (t.loop || t.a.pocket || t.b.pocket)) l.Add(t); if (l.Count == 0) return; int sure = Ri(0, l.Count);
            for (int i = 0; i < l.Count; i++) if (i == sure || Chance(Rusty ? .34f : .2f)) { l[i].tight = true; l[i].width = Mathf.Min(l[i].width, 4.6f); l[i].height = Mathf.Min(l[i].height, 7); }
        }
        /// Dodatkowe, waskie szczeliny wykute w skale za sciana przepasci: ciemny skrot miedzy dwiema polkami (1-2 na jaskinie)
        void Crevices()
        {
            int left = 1; foreach (var z in zones)
            {
                if (left <= 0) break; var rim = z.rooms.FindAll(r => r != landmark && z.Q(r.pos.x, r.pos.z) > .78f); if (rim.Count < 2) continue; bool done = false;
                for (int k = 0; k < 30 && !done; k++)
                {
                    Room a = rim[Ri(0, rim.Count)], b = rim[Ri(0, rim.Count)]; if (a == b) continue; float a0 = Ang(z, a.pos), d = Mathf.DeltaAngle(a0 * Mathf.Rad2Deg, Ang(z, b.pos) * Mathf.Rad2Deg) * Mathf.Deg2Rad; if (Mathf.Abs(d) < .4f || Mathf.Abs(d) > 1.7f) continue;
                    float qa = z.Q(a.pos.x, a.pos.z), qb = z.Q(b.pos.x, b.pos.z), dig = 1 + Rf(9, 12) / z.b, wob = Rf(0, 6.283f); var raw = new List<Vector3>(); for (int i = 0; i <= 90; i++) { float s = i / 90f, e = Mathf.Clamp01(Mathf.Min(s, 1 - s) * 4.5f); e = e * e * (3 - 2 * e); raw.Add(z.At(a0 + d * s, Mathf.Lerp(Mathf.Lerp(qa, qb, s), dig, e) + e * .045f * Mathf.Sin(s * 19 + wob))); }
                    raw[0] = a.pos; raw[90] = b.pos; float L = 0; for (int i = 1; i < raw.Count; i++) L += D2(raw[i - 1], raw[i]); float ea = a.R * .92f, eb = b.R * .92f, g = L - ea - eb; if (g < 14 || L > 78 || Mathf.Abs(a.pos.y - b.pos.y) > g * .36f) continue;
                    int n = Mathf.CeilToInt(L / 2), j = 1; float run = 0; var t = new Tunnel { a = a, b = b, way = Way.Gorge, loop = true, tight = true, width = 3.4f, height = 4.2f, from = n, to = 0 }; bool ok = true;
                    for (int i = 0; i <= n; i++)
                    {
                        float at = L * i / n; while (j < raw.Count - 1 && run + D2(raw[j - 1], raw[j]) < at) { run += D2(raw[j - 1], raw[j]); j++; } var p = Vector3.Lerp(raw[j - 1], raw[j], (at - run) / Mathf.Max(.01f, D2(raw[j - 1], raw[j]))); float s = Mathf.Clamp01((at - ea) / g); p.y = Mathf.Lerp(a.pos.y, b.pos.y, s); if (s > 0 && s < 1) { t.from = Mathf.Min(t.from, i); t.to = Mathf.Max(t.to, i); } t.pts.Add(p); if (D2(p, a.pos) < a.R + 2 || D2(p, b.pos) < b.R + 2) continue;
                        foreach (var o in rooms) if (o != a && o != b && D2(o.pos, p) < o.R + 3.6f && p.y > o.pos.y - 7) ok = false; foreach (var o in zones) if (o != z && (o.Q(p.x, p.z) - 1) * o.b < 8) ok = false;
                        foreach (var e in tunnels) if (e.way == Way.Gorge) foreach (var q in e.pts) if (D2(q, p) < e.width * .5f + 3.6f && p.y > q.y - 7) ok = false; if (!ok) break;
                    }
                    if (ok) { tunnels.Add(t); done = true; left--; }
                }
            }
        }
        static float Ang(Zone z, Vector3 p) { float dx = p.x - z.pos.x, dz = p.z - z.pos.z, c = Mathf.Cos(z.turn), s = Mathf.Sin(z.turn); return Mathf.Atan2((dz * c - dx * s) / z.b, (dx * c + dz * s) / z.a); }
        /// Worek losowan: kazdy element wypada raz, zanim cokolwiek sie powtorzy. Dzieki temu sasiednie miejsca sie roznia.
        public class Bag<T> { readonly T[] all; readonly List<T> left = new List<T>(); readonly System.Random r; public Bag(System.Random r, params T[] a) { this.r = r; all = a; } public T Next() { if (left.Count == 0) left.AddRange(all); int i = r.Next(left.Count); var t = left[i]; left.RemoveAt(i); return t; } }
        void Looks()
        {
// odcienie miejsc trzymaja sie charakteru mapy: Rusty cieple, Fungal zielone, Flooded niebieskie
            var tint = spec.type == CaveType.RustyVein ? new Bag<Color>(rnd, new Color(1, 1, 1), new Color(1.18f, 1.02f, .84f), new Color(1.2f, 1.12f, 1.02f), new Color(.74f, .70f, .72f), new Color(1.14f, .86f, .78f), new Color(1.06f, .88f, 1.02f)) : spec.type == CaveType.FungalHollow ? new Bag<Color>(rnd, new Color(1, 1, 1), new Color(.88f, 1.10f, .92f), new Color(1.08f, 1.12f, .84f), new Color(.72f, .78f, .74f), new Color(.86f, 1.02f, 1.10f), new Color(1.02f, .94f, 1.08f)) : new Bag<Color>(rnd, new Color(1, 1, 1), new Color(.80f, .92f, 1.12f), new Color(.84f, 1.04f, 1.08f), new Color(.70f, .74f, .84f), new Color(1.06f, 1.12f, 1.2f), new Color(.92f, .96f, 1.04f));
            bool fung = spec.type == CaveType.FungalHollow, wetc = spec.type == CaveType.FloodedShaft; var wet = wetc ? new Bag<float>(rnd, .35f, .6f, .85f, 1) : new Bag<float>(rnd, 0, 0, .1f, .35f, .8f); var moss = fung ? new Bag<float>(rnd, .1f, .3f, .5f, .7f) : new Bag<float>(rnd, 0, 0, .1f, .35f, wetc ? .7f : .2f);
            // kroje 0-2 to skala wykuta i tunele, 3-4 dzikie sciany przepasci (Rusty) albo beton (Flooded)
            bool mine = Rusty; var cut = new Bag<RockCut>(rnd, mine ? new[] { (RockCut)0, (RockCut)1, (RockCut)2 } : Flooded ? new[] { (RockCut)0, (RockCut)1, (RockCut)2, (RockCut)3 } : new[] { (RockCut)0, (RockCut)1, (RockCut)2, (RockCut)3, (RockCut)4 }); wayA = (int)cut.Next(); wayB = (int)cut.Next(); foreach (var z in zones) zoneCut.Add(mine ? Ri(3, 5) : (int)cut.Next());
            foreach (var r in rooms) { r.cut = r.open && (mine || Chance(.6f)) ? (RockCut)zoneCut[r.zone.id] : Flooded && r.shape == Shape.Box ? (RockCut)4 : cut.Next(); r.turn = Rf(0, 6.283f); r.tint = tint.Next(); r.wet = wet.Next(); r.moss = moss.Next(); r.neck = Rf(0, .42f); r.flare = Rf(.1f, .7f); r.step = r == station || !r.open && r.shape == Shape.Box && r != landmark ? 0 : r == landmark ? Rf(.8f, 1.5f) : Chance(.7f) ? Rf(.7f, 1.9f) : 0; if (r == station) r.tint = Color.white; }
        }
        readonly List<int> zoneCut = new List<int>();
        void Extras()
        {
            // z powierzchni wpada swiatlo takze do wielkiej hali
            { var q = landmark.At(Rf(0, 6.283f), Rf(.3f, .5f)); skies.Add(new Vector4(q.x, landmark.pos.y + landmark.h * .9f, q.z, Rf(2.4f, 3.6f))); }
            // kamienie do skakania miedzy miejscami bez mostu
            foreach (var z in zones)
            {
                int left = Ri(1, 3); foreach (var a in z.rooms) foreach (var b in z.rooms)
                    {
                        if (left <= 0 || a.id >= b.id) continue; float g = Gap(a, b), dy = Mathf.Abs(a.pos.y - b.pos.y), t; if (g < 7 || g > 17 || dy > g * .28f) continue; bool ok = true; foreach (var e in tunnels) if (e.a == a && e.b == b || e.a == b && e.b == a || Crosses(a.pos, b.pos, e.a.pos, e.b.pos)) ok = false; foreach (var o in z.rooms) if (o != a && o != b && SegD(o.pos, a.pos, b.pos, out t) < o.R + 2) ok = false; if (!ok) continue; left--;
                        var u = To(a.pos, b.pos); var sd = new Vector3(-u.z, 0, u.x); int n = Mathf.Max(2, Mathf.RoundToInt(g / 3.7f)); for (int i = 1; i <= n; i++) { float k = (i - .5f) / n; var p = a.pos + u * (a.R + g * k) + sd * Rf(-.9f, .9f); stones.Add(new Vector4(p.x, Mathf.Lerp(a.pos.y, b.pos.y, k) + Rf(-.5f, .3f), p.z, Rf(1.25f, 1.9f))); }
                    }
                // zejscie na dno, tam gdzie da sie po nim chodzic
                if (z.bottom != Bottom.Abyss || spec.type == CaveType.FloodedShaft)
                {
                    var l = new List<Room>(z.rooms); l.Sort((x, y) => x.pos.y.CompareTo(y.pos.y)); bool done = false; foreach (var r in l) for (int i = 0; i < 150 && !done; i++)
                        {
                            float an = Rf(0, 6.283f), need = (r.pos.y - Mathf.Max(z.floor - 1, spec.type == CaveType.FloodedShaft ? floorMin - 5 : -999)) / .52f; var d = new Vector3(Mathf.Cos(an), 0, Mathf.Sin(an)); var p = new List<Vector3> { r.pos }; var at = r.pos + d * r.R * .9f; float bend = Rf(-26, 26); bool ok = true; for (float s = 0; s <= need && ok; s += 2) { var q = new Vector3(at.x, r.pos.y - s * .52f, at.z); p.Add(q); if (z.Q(at.x, at.z) > .9f) ok = false; foreach (var o in z.rooms) if (o != r && D2(o.pos, at) < o.R * 1.25f + 4) ok = false; d = Quaternion.Euler(0, bend * .5f, 0) * d; at += d * 2; }
                            if (ok) { descents.Add(p); done = z.exit = true; }
                        }
                }
                // dziury w stropie
                int hole = Flooded ? Ri(3, 5) : Ri(1, 3); for (int i = 0; i < hole; i++) { var p = z.At(Rf(0, 6.283f), Rf(0, .6f)); skies.Add(new Vector4(p.x, z.top, p.z, Rf(2.2f, 4.6f))); }
            }
        }
    }
}
