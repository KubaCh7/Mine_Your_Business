using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// Wystroj: kazda komora losuje scenki, swiatlo, podloge i sufit z zestawow dobranych pod typ jaskini.
    public partial class World
    {
        // Zapis scenki: "model x z obrot skala". x = w bok wzdluz sciany, z = odleglosc od sciany w glab komory, obrot 0 = przodem do komory.
        //   ?  = czasem pomijane      a|b = jeden z nich       @h = postaw na wysokosci h      ~ = przewrocone
        //   w: na scianie (x, wysokosc)      c: pod sufitem      H wiszaca lampa      T swietlowka      B czerwona lampa na scianie
        //   F reflektor na trojnogu          L:rodzaj x z h = samo swiatlo
        class Scene { public string names, items; public float r; public Scene(float r, string n, string i) { this.r = r; names = n; items = i; } }
        static readonly Scene Camp = new Scene(5, "Old camp|Night shift|Gary's corner", "tent -1.3 2.1 12; camp 1.5 1.9 -8; brazier .6 4.3; logs? 2.7 5 35 .8; lantern -2.9 3.3; boots 1 3.4 50; radio? 2.5 1.2 -20; jerry? -3.1 1.4 30; trash? 3.5 2.6; w:tally .7 1.7; w:poster? 2.4 1.7");
        static readonly Scene Work = new Scene(5, "Workshop|Tool room", "table 0 1.4; rack -2.6 .55; toolbox 1.7 1 15; spool? -1.3 3.6; barrel|drum 3.9 3.3; w:poster .9 1.9; H 0 2.3; crate .9 3.5 25; jerry 2.1 2.9; ropecoil? -3.7 2.4");
        static readonly Scene Timber = new Scene(5, "Timber yard|Prop store", "logs -1.7 1.3 4; logs? -1.5 3.1 -9; planks 2 1.3 8; planks? 2.6 3.1 75; barrow .4 4 120; ladder .2 .95; lantern 3.7 1.1; toolbox? .9 2.5 -30; support_b? 4.9 2.6 60 .8");
        static readonly Scene Collapse = new Scene(4.2f, "The cave-in|Collapsed stope", "rubble2 0 .7; rubble0 -2.4 1.3 40; rubble0 2.3 1.1 90; support_b -.4 2.3 8 .85; planks 1.7 2.7 40; skeleton? -2.7 .9 20; barrier .2 4.8 4; lantern 2.9 3.3; barrow? -3.1 3.5 60");
        static readonly Scene Bay = new Scene(7, "Loading bay|Ore dock", "conveyor -2.2 4.2 0; cart 1.3 2 90; cart? 3.4 2.3 80; rubble1 -2.2 .8; drum 4.6 1; drum? 5.3 1.9; pallet .9 4.7 12; crate .9 4.7 20 .9 @.15; H .7 3.2; spool? -4.3 2.2; sacks? 3.8 4.6 20");
        static readonly Scene Face = new Scene(5, "Drill face|Heading 7", "drill 0 2.3 180; rubble1 1.7 .8; rubble1 -1.8 .9 70; gaspair -3.4 1.9; crate|drum 2.7 3.4 30; F -2.6 4.7 165; toolbox 1.5 3.3 -20; ropecoil? 3.5 1.8");
        static readonly Scene Vent = new Scene(5, "Duct room|Dead end", "sacks 0 1.5; c:duct .2 4.3; crate 2.9 1.6 -14; barrel? -3.3 1.6; trash? 4 3; H 1.6 3.6; w:gauges -2.2 1.7; spool? -2.6 3.4");
        static readonly Scene Lockers = new Scene(4.5f, "Locker room|Shift change", "lockers 0 .6; bench 0 2.9 180; boots 1.5 2 40; trash 2.5 .8; w:poster -2.3 1.8; T .1 2.2; barrel? 3.5 1.6; duck? -1.4 2.1 30; ropecoil? -2.9 1.4");
        static readonly Scene Tank = new Scene(4.5f, "Pipe store|Water store", "rack 0 .55; w:gauges 2.4 1.6; valve 2.3 1.7; barrel -2.3 1.3; barrel? -2.6 2.3; drum? -3.3 1.5; jerry 1.9 3.4; H .5 3.7; planks? -2.9 3.6 15 .7");
        static readonly Scene Shrine = new Scene(3.4f, "The shrine|He watches", "candles 0 1; bones -1.4 1.9 40; bones? 1.7 2.1 -30; w:web? -1.7 2.6; lantern? 2 1.1");
        static readonly Scene Dead = new Scene(3.4f, "Day 22|Gary's last stop", "skeleton 0 .8; w:tally .3 2.1; lantern .95 1.4; bones? 2.1 1.5; planks? -2.2 1.3 20 .7; sign_dead? 1.9 3 -20; trash? -1.6 2.6; w:web -1.9 2.7");
        static readonly Scene NoExit = new Scene(4.5f, "Not an exit|Bulkhead 4", "bulkhead 0 .4; B 2.4 2.6; barrier 0 3 2; drum 2.7 1.1; drum? 3.4 1.6; crate -2.9 1.3 15; sacks? -2.7 2.9 40");
        static readonly Scene Rest = new Scene(4.5f, "Break room|Canteen", "table .3 1.9; armchair -2 1.7 25; brazier 2.7 1.4; radio 1.5 .7; trash -3.1 .9; monstera|planter -3 2.6; w:poster -.6 1.8; crate 1.5 3.6 40; H .2 2.6");
        static readonly Scene Store = new Scene(4.2f, "Storage|Depot|Dry store", "crate -2 1 4; crate? -2.1 1 9 .9 @.66; barrel .2 .9; barrel 1 1.3; drum 1.8 .9; pallet 3.1 1.6 10; sacks 3.1 1.6 8 .8 @.16; spool -.6 2.4; tyres? 2.2 2.9; crate? -3.4 1.9 30; jerry? .9 2.4; H 0 2.7");
        static readonly Scene Booth = new Scene(2.9f, "The office|Out of order", "outhouse 0 .9 0; lantern 1.3 1.5; trash? -1.4 .9; bones? 1.7 .7; w:tally? 1.6 1.8");
        static readonly Scene Nap = new Scene(2.9f, "Sleeping nook|Quiet corner", "camp 0 1.4 6; lantern -1.1 1.9; boots 1.1 2.1 30; radio? 1.6 .7 -20; w:poster .2 1.7; jerry? -1.6 .8");
        static readonly Scene Corner = new Scene(2.9f, "Tool corner|Scrap pile", "crate 0 .9; crate? .1 .9 8 .9 @.66; toolbox 1.3 1.1 20; barrel|drum -1.3 .9; spool? -1.2 2.1; jerry 1.1 2 -30; ropecoil? 2 .9; w:gauges? 1.5 1.8");
        static readonly Scene Up = new Scene(2.9f, "Ladder to nowhere|Dead ladder", "ladder 0 .95; crate 1.2 .9 12; lantern .9 1.9; sign_dead? -1.5 1.5 15; ropecoil? -1 .8; planks? .4 2.6 70 .7");
        static readonly Scene Patch = new Scene(2.9f, "Spore nook|Little garden", "mclus -.9 .9; mclus .8 1.1 40 1.2; moss 0 1.8; grass 1.6 1.7; grass? -1.6 1.9; bones? .2 2.4; c:roots? 0 1.2; L:glow 0 1.3 1.1");
        static readonly Scene Drain = new Scene(2.9f, "Drain corner|Leaky corner", "valve 0 1; w:gauges 1.4 1.7; drum -1.3 .9; jerry 1.1 1.7 25; toolbox? -.6 2 -15; w:tally? -1.7 1.9; ropecoil? 1.9 1");
        static readonly Scene Wreck = new Scene(4.2f, "Cart graveyard|Derailed", "cart -1.2 1.4 40; ~cart 1.4 1.7 -25; cart? 3 1.2 70; rubble1 .2 .8; tyres -2.8 2.4; planks? 1 3.5 15 .8; drum -3 1; lantern .1 2.6");
        // grzybnia
        static readonly Scene Lost = new Scene(5, "Lost camp|Quiet camp", "tent -1.2 2.1 14; camp? 1.7 2 -10; moss .3 3.5; grass 2.8 3.2; mclus -2.9 3.2; lantern 1.9 3.7; skeleton? 3.2 .9; rootf? -3.2 1.3 30; c:roots? .5 1.4; radio? .6 1.1 20");
        static readonly Scene Cellar = new Scene(4.2f, "Root cellar|Pantry", "rack -1.3 .55; rootf 1.4 2 20 .8; barrel 2.5 .9; c:roots 0 2.2; c:roots 2 2.9; mclus -3 1.7; crate .8 1 -12; lantern .3 2.6; sacks? 3.4 1.7 60 .8");
        static readonly Scene Nest = new Scene(4.2f, "The nest|Cocoon nook", "c:cocoon -1.4 2.2; c:cocoon .9 1.6; c:cocoon? 2.4 3.1; bones -.4 2.4; bones? 2 2.1 70; w:web -2.5 2.6; w:web 2.2 2.8; mclus 2.9 1.2; L:green 0 2.2 1.7; moss .8 3.4");
        static readonly Scene Lab = new Scene(5, "Field lab|Botanist's desk", "table 0 1.6; planter -2.6 .9; planter 2.6 1; rack 4.6 .55; fern -2.9 1.9; lantern -1 3; F 3.4 4.3 200; mclus -2.3 3.4; toolbox? 1.4 2.9 20; w:poster -1.1 1.8");
        static readonly Scene Farm = new Scene(5, "Grow beds|Mushroom farm", "planter -3 1.1; planter -1.1 1.1; planter .8 1.1; planter? -2.1 3; planter? -.1 3; mclus 2.3 1.4 0 1.1; mclus? 2.4 2.9; sacks 3.7 1.4 70; barrow -4.6 2.8 60; T -.9 1.9; jerry 1.6 2.6");
        static readonly Scene Green = new Scene(4.5f, "Overgrown cart|Green cart", "cart 0 1.9 80; moss .1 3.1; c:roots .5 1.6; rootf -1.9 1.3 0 .8; grass 1.9 2.7; mclus 1.8 1; barrel -3.1 1.6; L:glow .6 2.6 1.4; w:web? -2.2 2.6; jerry? -1.6 3");
        static readonly Scene Eaten = new Scene(3.4f, "Dead botanist|The quiet one", "skeleton 0 .8; mclus -1 1; mclus 1.1 .8; moss 0 2.2; grass 1.9 2; lantern -1.6 2.2; w:tally? .4 2.1; bones? 2.5 1.2");
        static readonly Scene Compost = new Scene(4.2f, "Compost pit|Rot corner", "rubble1 0 .9; barrow 1.9 2.4 70; sacks -2.2 1.4; mclus -.6 2.4; mclus 1.4 1.1; grass 3 1.5; moss -.2 3.6; barrel? -3.5 2.4; L:glow 0 1.8 1");
        static readonly Scene Still = new Scene(4.5f, "Old still|Spore cellar", "rack 0 .55; c:roots 1.3 2; mclus -1.9 1.2; mclus 1.7 2.8; barrel 2.4 1.1; barrel? 3 2; moss .3 3.7; L:green -1.3 2.8 1.2; valve? -2.6 2.3");
        // zalany szyb
        static readonly Scene Shaft = new Scene(5, "Ladder room|Access shaft", "scaffold 0 1.6; ladder -3 .95; ropecoil 2.7 1.4; w:gauges 2.5 1.7; T 0 3.4; crate 3.1 2.8 30; valve? -2.3 2.8; jerry? 1.4 3");
        static readonly Scene Dock = new Scene(5, "Raft dock|Slipway", "raft 0 2.3 10; ropecoil 2.3 1.6; barrel 3.1 .9; sacks -2.9 2.7 80; lantern 1.8 3.3; boots -.8 4.2 20; jerry? 3.4 2.2; crate? -2.8 .9 5");
        static readonly Scene Divers = new Scene(4.5f, "Divers' lockers|Wet room", "lockers 0 .6; bench .2 2.9 180; gaspair 2.6 1.1; gaspair? 3.4 1.5 30; boots -1.5 2 -30; ropecoil -2.7 1.5; T 0 2.2; duck? 1.3 2 200");
        static readonly Scene Valves = new Scene(4.5f, "Valve hall|Flood control", "table -1.8 1.5; w:gauges .8 1.7; w:gauges 2.2 1.7; valve 1.3 1.4; valve 2.8 1.6 -20; T .2 2.6; rack? -3.8 .55; trash 3.6 .8; jerry? .4 2.8");
        static readonly Scene Bags = new Scene(4.5f, "Last line|Sandbag post", "sacks -1.6 2.8 6; sacks 1 2.9 -5; F .2 1.3 0; crate 2.8 1.2 12; lantern -2 1.2; skeleton? -3 .9 30; radio? 1.8 1; ropecoil? .9 1.9");
        static readonly Scene Pipes = new Scene(4.5f, "Pipe gallery|Pipe annex", "valve -1.6 1.2; valve 0 1.2; valve 1.6 1.2; w:gauges -2.8 1.8; w:gauges 2.9 1.8; drum 3.3 1.4; T 0 2.4; toolbox 1 2.6 25; barrel? -3.2 1.9; planks? -1.4 3.2 8 .7");
        static readonly Dictionary<CaveType, Scene[]> Scenes = new Dictionary<CaveType, Scene[]>
        {
            { CaveType.RustyVein, new[] { Camp, Work, Timber, Collapse, Bay, Face, Lockers, Dead, Rest, Wreck, Booth, Corner, Up } },
            { CaveType.FungalHollow, new[] { Lost, Cellar, Nest, Lab, Farm, Green, Eaten, Compost, Still, Patch, Patch, Shrine } },
            { CaveType.FloodedShaft, new[] { Shaft, Dock, Divers, Valves, Bags, Pipes, Tank, Drain, NoExit, Vent, Store, Nap } },
        };

        // ---------- zapis -> rzeczy ----------
        class Item { public string[] n; public char mode = 'g'; public float x, z, yaw, s = 1, y; public bool maybe, tip; }
        static readonly Dictionary<string, List<Item>> parsed = new Dictionary<string, List<Item>>();
        static List<Item> Parse(string s)
        {
            List<Item> o; if (parsed.TryGetValue(s, out o)) return o; o = new List<Item>(); var ci = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var part in s.Split(';'))
            {
                var w = part.Trim().Split(' '); if (w[0] == "") continue; var i = new Item(); string n = w[0]; if (n[0] == '~') { i.tip = true; n = n.Substring(1); } if (n.EndsWith("?")) { i.maybe = true; n = n.Substring(0, n.Length - 1); }
                if (n.Length == 1) { i.mode = n[0]; n = ""; } else if (n[1] == ':') { i.mode = n[0]; n = n.Substring(2); } i.n = n.Split('|'); int k = 0;
                for (int j = 1; j < w.Length; j++) { if (w[j][0] == '@') { i.y = float.Parse(w[j].Substring(1), ci); continue; } float v = float.Parse(w[j], ci); if (k == 0) i.x = v; else if (k == 1) i.z = v; else if (k == 2) i.yaw = v; else i.s = v; k++; }
                o.Add(i);
            }
            parsed[s] = o; return o;
        }

        // ---------- miejsce na ziemi ----------
        readonly List<Vector4> taken = new List<Vector4>(); // x, z, promien, wysokosc
        static readonly HashSet<string> Soft = new HashSet<string> { "lantern", "bones", "boots", "duck", "jerry", "ropecoil", "toolbox", "moss", "grass", "web", "fern", "radio", "walk", "planks", "mclus", "rootf", "camp", "candles", "skeleton" };
        static readonly HashSet<string> Hollow = new HashSet<string> { "tent", "scaffold", "support", "support_b", "cframe", "table", "conveyor", "tank", "exitlift", "fan", "drill", "barrier", "flood" };
        static float Radius(string n, float s) { Mesh m; return Props.mesh.TryGetValue(n, out m) ? Mathf.Max(m.bounds.size.x, m.bounds.size.z) * .42f * s : .5f; }
        int upTo = int.MaxValue; // rzeczy z tej samej scenki stoja tak, jak je rozplanowano
        bool Free(Vector3 p, float r, float path)
        {
            for (int i = 0; i < taken.Count && i < upTo; i++) { var t = taken[i]; float dx = t.x - p.x, dz = t.y - p.z, q = r + t.z; if (dx * dx + dz * dz < q * q && Mathf.Abs(t.w - p.y) < 3) return false; }
            return path < -9 || cave.PathDist(p) > path + r * .55f;
        }
        /// Prostokaty zajete przez twarde rzeczy: srodek, polowa wymiarow, kierunek, wysokosci. Modele nie moga na siebie nachodzic.
        struct Plot { public float x, z, a, b, c, s, y0, y1; }
        readonly List<Plot> plots = new List<Plot>();
        static Plot Lot(Vector3 p, float yaw, float cx, float cz, float a, float b, float y0, float y1) { yaw *= Mathf.Deg2Rad; float c = Mathf.Cos(yaw), s = Mathf.Sin(yaw); return new Plot { x = p.x + cx * c + cz * s, z = p.z - cx * s + cz * c, a = a, b = b, c = c, s = s, y0 = p.y + y0, y1 = p.y + y1 }; }
        static Plot Lot(string n, Vector3 p, float yaw, float s) { var b = Props.mesh[n].bounds; return Lot(p, yaw, b.center.x * s, b.center.z * s, b.size.x * .5f * s, b.size.z * .5f * s, b.min.y * s, b.max.y * s); }
        void Claim(string n, Vector3 p, float yaw, float s) { plots.Add(Lot(n, p, yaw, s)); }
        /// Pas od a do b o polowie szerokosci w (rusztowania, grodzie, pomosty)
        void Claim(Vector3 a, Vector3 b, float w, float y0, float y1) { var d = b - a; plots.Add(Lot((a + b) * .5f, Yaw(Flat(d)), 0, 0, w, Flat2(a, b) * .5f, y0, y1)); }
        bool Clash(string n, Vector3 p, float yaw, float s) { var m = Lot(n, p, yaw, s); foreach (var o in plots) if (o.y1 > m.y0 + .1f && o.y0 < m.y1 - .1f && Touch(o, m) && Touch(m, o)) return true; return false; }
        static bool Touch(Plot o, Plot m)
        {
            float dx = m.x - o.x, dz = m.z - o.z, u = dx * o.c - dz * o.s, v = dx * o.s + dz * o.c, c = Mathf.Abs(o.c * m.c + o.s * m.s), s = Mathf.Abs(o.s * m.c - o.c * m.s), k = .94f; return Mathf.Abs(u) < (o.a + m.a * c + m.b * s) * k && Mathf.Abs(v) < (o.b + m.a * s + m.b * c) * k;
        }
        void Take(Vector3 p, float r) { taken.Add(new Vector4(p.x, p.z, r, p.y)); }
        /// Nachylenie podlogi z wysokosci dookola (sciana obok nie przeszkadza)
        Vector3 Slope(Vector3 g)
        {
            Vector3 a, b; float x = 0, z = 0; var u = g + Vector3.up * 1.1f; const float e = .45f; if (cave.March(u + Vector3.right * e, Vector3.down, 2.4f, out a) && cave.March(u - Vector3.right * e, Vector3.down, 2.4f, out b)) x = (a.y - b.y) / (2 * e); if (cave.March(u + Vector3.forward * e, Vector3.down, 2.4f, out a) && cave.March(u - Vector3.forward * e, Vector3.down, 2.4f, out b)) z = (a.y - b.y) / (2 * e); return new Vector3(-x, 1, -z).normalized;
        }
        /// Stawia rzecz na ziemi, lekko dopasowana do nachylenia. Nie wchodzi w inne rzeczy i nie zastawia przejscia.
        GameObject Drop(string n, Vector3 p, float yaw, float s, float path = .5f, bool check = true, float lift = 0, bool tip = false)
        {
            Vector3 g; if (!cave.Ground(p + Vector3.up * 1.7f, out g) || Mathf.Abs(g.y - p.y) > 1.7f) return null; float r = Radius(n, s); if (check && !Free(g, r, path)) return null; if (cave.Sample(g + Vector3.up * Mathf.Min(1.1f, .2f + Props.mesh[n].bounds.size.y * s * .5f)) < (Props.rocky.Contains(n) ? -.2f : .12f)) return null;
            var nr = Slope(g); bool low = Soft.Contains(n) || Props.rocky.Contains(n) || n == "logs" || n == "pallet" || n == "sacks"; if (nr.y < (low ? .72f : .84f)) return null; var q = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, nr, low ? .85f : .12f).normalized) * Quaternion.Euler(0, yaw, 0);
            if (tip) { q = q * Quaternion.Euler(0, 0, 84); g += Vector3.up * Props.mesh[n].bounds.size.x * .42f * s; }
            bool hard = !Soft.Contains(n) && !Props.rocky.Contains(n) && n != "moss"; if (hard && lift == 0 && Clash(n, g, yaw, s)) return null; if (hard && lift == 0) Claim(n, g, yaw, s); if (Props.rocky.Contains(n) && check && Clash(n, g, yaw, s * .9f)) return null;
            var o = Put(n, g + Vector3.up * (lift - (lift > 0 ? 0 : .03f + (1 - nr.y) * r * .5f)), q, Vector3.one * s); if (!Soft.Contains(n)) { if (Hollow.Contains(n)) Props.Solid(o, false); else if (Props.rocky.Contains(n)) Props.Solid(o, n.StartsWith("boulder")); else Props.Box(o); }
            if (lift == 0) Take(g, r * .9f); Glow(n, o, s); return o;
        }

        /// Latarnie, ogniska, piece i swiece swieca same z siebie
        void Glow(string n, GameObject o, float s)
        {
            var p = o.transform.position; var f = o.transform.rotation * Vector3.back; if (n == "lantern") Shine(p + Vector3.up * (.5f + .1f * s), "lantern", 1, null); else if (n == "brazier") Shine(p + Vector3.up * 1.25f, "fire", 1.1f, null); else if (n == "stove" || n == "boiler") Shine(p + f * .8f + Vector3.up * .8f, "fire", .7f, null); else if (n == "candles") { Shine(p + f * .7f + Vector3.up * .8f, "candle", 1.5f, null); Shine(p - f * .1f + Vector3.up * 1.3f, "candle", 1, null); }
        }

        // ---------- swiatla ----------
        /// Jedno miejsce na rodzaje swiatla: kolor, moc, zasieg i zachowanie
        Color glowTint = Color.clear; readonly Dictionary<Room, Color> hue = new Dictionary<Room, Color>();
        /// Kazda komora z grzybami ma swoj kolor poswiaty
        void Hue(Room r) { if (cave.spec.glow == null) return; Color c; if (!hue.TryGetValue(r, out c)) hue[r] = c = cave.spec.glow[cave.Ri(0, cave.spec.glow.Length)]; glowTint = c; }
        Lamp Shine(Vector3 p, string kind, float power, GameObject src)
        {
            Color c = cave.spec.lamp; float i = 15, r = 14; var f = Flick.Steady; bool cable = true;
            switch (kind)
            {
                case "warm": c = new Color(1, .70f, .42f); i = 11; r = 12; cable = false; break;
                case "fire": c = new Color(1, .55f, .24f); i = 13; r = 14; f = Flick.Fire; cable = false; break;
                case "lantern": c = new Color(1, .62f, .30f); i = 6; r = 9; f = Flick.Fire; cable = false; break;
                case "candle": c = new Color(1, .58f, .26f); i = 2.6f; r = 5.5f; f = Flick.Fire; cable = false; break;
                case "cold": c = new Color(.70f, .88f, 1); i = 10; r = 13; f = P(.3f) ? Flick.Broken : Flick.Steady; break;
                case "red": c = new Color(1, .13f, .08f); i = 7; r = 11; f = Flick.Beacon; break;
                case "green": c = new Color(.45f, 1, .50f); i = 6; r = 9; cable = false; break;
                case "glow": i = 7; r = 9; cable = false; if (glowTint.a > 0) c = glowTint; break;
                case "moon": c = new Color(.62f, .78f, 1); i = 30; r = 20; cable = false; break;
                case "deep": c = cave.spec.deep; i = 26; r = 26; cable = false; break;
                case "river": c = cave.spec.river; i = 9; r = 14; cable = false; break;
                case "crysa": c = cave.spec.crysA; i = 8; r = 11; cable = false; break;
                case "crysb": c = cave.spec.crysB; i = 8; r = 11; cable = false; break;
                case "lamp": i = 10; r = 12; f = P(.3f) ? Flick.Broken : Flick.Steady; break;
            }
            // co trzecia lampa na kablu jest martwa, a reszta swieci slabiej: miedzy swiatlami ma byc ciemno
            bool dead = cable && src && kind != "red" && P(.34f); if (kind == "deep") power *= .55f; else if (kind == "moon") power *= .5f; else if (kind == "lamp" || kind == "cold") power *= .85f; else if (kind == "river" || kind == "glow") power *= .75f;
            var g = new GameObject("Swiatlo"); g.transform.SetParent(transform, false); g.transform.position = p; var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.intensity = i * power; l.range = r * Mathf.Sqrt(power); l.shadows = LightShadows.None; l.shadowBias = .06f; l.shadowNormalBias = .5f; l.enabled = false;
            var a = new Lamp { l = l, i = i * power, p = p, r = src ? src.GetComponent<MeshRenderer>() : null, f = f, power = cable, phase = Rf(0, 90), glow = kind == "moon" ? .5f : kind == "red" ? .5f : kind == "deep" ? 1.6f : 1 }; if (dead) { if (a.r) a.r.sharedMaterial = Props.matOff; } else look.lamps.Add(a); return a;
        }
        bool Wall(Vector3 from, Vector3 dir, float max, out Vector3 at, out Vector3 nor) { nor = -dir; if (!cave.March(from, dir, max, out at)) return false; nor = Flat(cave.Normal(at)); if (nor == Vector3.zero || Vector3.Dot(nor, -dir) < .2f) nor = -dir; return true; }
        GameObject OnWall(string n, Vector3 from, Vector3 dir, float max, float s, out Vector3 nor) { Vector3 at; if (!Wall(from, dir, max, out at, out nor)) return null; float w = Radius(n, s); foreach (var q in hung) if (Mathf.Abs(q.y - at.y) < 1.1f && Flat2(q, at) < q.w + w + .1f) return null; hung.Add(new Vector4(at.x, at.y, at.z, w)); return Put(n, at - nor * .06f, Yaw(-nor), s); }
        readonly List<Vector4> hung = new List<Vector4>();
        /// Lampa na scianie z kablem do sufitu
        bool WallLamp(Vector3 from, Vector3 dir, float max, string kind, float power)
        {
            Vector3 n, c; var g = OnWall(kind == "red" ? "beacon" : "wlamp", from, dir, max, kind == "red" ? 1.2f : 1.1f, out n); if (!g) return false; var p = g.transform.position; foreach (var q in posts) if ((q - p).sqrMagnitude < 1.7f && Mathf.Abs(q.x - p.x) + Mathf.Abs(q.z - p.z) < 1.1f || Flat2(q, p) < .75f) { Destroy(g); return false; } Shine(p + n * (kind == "red" ? .55f : .8f) + Vector3.down * .3f, kind, power, g); if (cave.Ceiling(p + n * .35f, out c) && c.y - p.y < 9) wires.Sag(p + n * .05f + Vector3.up * .15f, c, .15f, .018f, "black"); return true;
        }
        /// Lampa na kablu ze stropu; wisi ok. 3 m nad ziemia
        bool Hang(Vector3 p, string kind, float power, bool tube)
        {
            Vector3 g, c; if (!cave.Ground(p + Vector3.up * 1.6f, out g) || !cave.Ceiling(g + Vector3.up * .5f, out c) || c.y - g.y < 2.9f) return false; float drop = tube ? .72f : .9f, y = Mathf.Min(c.y, g.y + Rf(3.1f, 3.7f) + drop); var top = new Vector3(g.x, y, g.z); float yaw = Rf(0, 360); var q = Quaternion.Euler(Rf(-4, 4), yaw, Rf(-4, 4));
            var o = Put(tube ? "tubel" : "cage", top, q, Vector3.one); if (c.y - y > .1f) { if (tube) for (int s = -1; s <= 1; s += 2) wires.Line(top + q * Vector3.right * .55f * s, c + q * Vector3.right * .55f * s, .012f, "dark"); else wires.Line(top, c, .018f, "black"); }
            Shine(top + Vector3.down * (drop + (tube ? .55f : .75f)), kind, power, o); return true;
        }
        /// Duza lampa wysoko w hali
        void Beam(Vector3 g, float y, float top) { var p = new Vector3(g.x, y, g.z); var o = Put("cage", p, Quaternion.identity, Vector3.one * 2.6f); if (top - y > .1f) wires.Line(p, new Vector3(g.x, top, g.z), .04f, "black"); var l = Shine(p + Vector3.down * 3.6f, T == CaveType.FungalHollow ? "glow" : "lamp", 4.6f, o); l.f = Flick.Steady; }
        /// Reflektor na trojnogu: jedno ostre swiatlo, dlugie cienie
        void Flood(Vector3 p, float yaw)
        {
            var o = Drop("flood", p, yaw, 1, .2f); if (!o) return; var t = o.transform; var g = new GameObject("Reflektor"); g.transform.SetParent(transform, false); g.transform.position = t.position + t.rotation * new Vector3(0, 2.2f, -.35f); g.transform.rotation = t.rotation * Quaternion.Euler(16, 180, 0);
            var l = g.AddComponent<Light>(); l.type = LightType.Spot; l.spotAngle = 98; l.innerSpotAngle = 40; l.color = Color.Lerp(cave.spec.lamp, Color.white, .5f); l.intensity = 95; l.range = 26; l.shadows = LightShadows.None; l.enabled = false; look.lamps.Add(new Lamp { l = l, i = 95, p = g.transform.position, r = o.GetComponent<MeshRenderer>(), glow = .05f, f = P(.2f) ? Flick.Broken : Flick.Steady, phase = Rf(0, 90) });
        }

        // ---------- scenka przy scianie ----------
        bool Stage(Room r, Scene sc, float angle)
        {
            Vector3 c, a, n, g; if (!cave.Ground(r.pos + Vector3.up * 2, out c)) return false; var d = Dir(angle); if (!Wall(c + Vector3.up * 1.4f, d, 90, out a, out n) || !cave.Ground(a + n * 1.1f, out g) || Mathf.Abs(g.y - r.pos.y) > 3.6f) return false;
            var mid = g + n * 1.4f; bool small = r.kind != RoomKind.Medium && r.kind != RoomKind.Landmark; if (!Free(mid, Mathf.Min(3, sc.r * .5f), small ? -1.6f : -.2f)) return false; var side = Vector3.Cross(Vector3.up, n); float m = P(.5f) ? 1 : -1, yaw = Yaw(-n); var o = new Vector3(a.x, g.y, a.z); int placed = 0; upTo = taken.Count; bool under = false;
            foreach (var i in Parse(sc.items))
            {
                if (i.y > 0 && !under) continue; if (i.y == 0) under = false; if (i.maybe && P(.42f)) continue; string nm = i.n[cave.Ri(0, i.n.Length)]; float jx = Rf(-.18f, .18f), jz = Rf(-.12f, .15f); var p = o + side * (i.x * m + jx) + n * (i.z + jz); Vector3 t, w;
                if (Fung && (nm == "lantern" || i.mode == 'H' || i.mode == 'T' || i.mode == 'F')) { if (Drop("mclus", p, Rf(0, 360), .8f, small ? -1.4f : -.2f)) Shine(p + Vector3.up * 1.1f, "glow", .9f, null); continue; } // w grzybni nie ma ludzkich lamp
                switch (i.mode)
                {
                    case 'g': if (Drop(nm, p, yaw + i.yaw * m + Rf(-7, 7), i.s * Rf(.95f, 1.06f), small ? -1.4f : -.2f, i.y == 0, i.y, i.tip)) { placed++; under = true; } break;
                    case 'w': OnWall(nm, o + side * i.x * m + n * 2.2f + Vector3.up * (i.z + .1f), -n, 4, i.s, out w); break;
                    case 'c': if (cave.Ground(p + Vector3.up * 1.5f, out t) && cave.Ceiling(t + Vector3.up * .5f, out w) && w.y - t.y > (nm == "duct" ? 3.4f : 3)) { float h = nm == "duct" ? Mathf.Min(w.y, t.y + 4.2f) - 1.05f : w.y + .1f, s = nm == "duct" ? 1 : Mathf.Min(i.s, (w.y - t.y - 1.9f) / 3.3f); if (s > .25f) Put(nm, new Vector3(p.x, h, p.z), yaw + i.yaw + Rf(-20, 20), s); } break;
                    case 'H': Hang(p, "lamp", 1.05f, false); break;
                    case 'T': Hang(p, "cold", 1.05f, true); break;
                    case 'B': WallLamp(o + side * i.x * m + n * 2 + Vector3.up * i.z, -n, 4, "red", 1); break;
                    case 'F': Flood(p, yaw + i.yaw * m); break;
                    case 'L': if (cave.Ground(p + Vector3.up * 1.5f, out t)) Shine(t + Vector3.up * i.yaw + n * .1f, nm, 1, null); break;
                }
            }
            upTo = int.MaxValue; if (placed == 0) return false; stages.Add(new KeyValuePair<string, Vector3[]>(sc.names.Split('|')[0], new[] { mid, n })); Take(mid, Mathf.Min(2.6f, sc.r * .5f)); if (r.name == null) r.name = Pick(sc.names); return true;
        }
        readonly HashSet<string> used = new HashSet<string>();
        string Pick(string names) { var l = names.Split('|'); int k = cave.Ri(0, l.Length); for (int i = 0; i < l.Length; i++) { var s = l[(i + k) % l.Length]; if (used.Add(s)) return s; } string b = l[k]; for (int i = 2; ; i++) if (used.Add(b + " " + i)) return b + " " + i; }

        void Mood(Room r, string m, float k)
        {
            Vector3 p; bool wet = T == CaveType.FloodedShaft; int n = r == cave.landmark ? 6 : r.kind == RoomKind.Medium ? cave.Ri(2, 4) : 1; float a0 = Rf(0, 6.283f);
            if (m == "walls") for (int i = 0; i < n; i++) WallLamp(r.pos + Vector3.up * 2.5f, Dir(a0 + i * 6.283f / n + Rf(-.4f, .4f)), r.R * 1.7f, "lamp", k);
            else if (m == "cages") for (int i = 0; i < n + 1; i++) { if (cave.Spot(r, .1f, .75f, out p)) Hang(p, "lamp", k, false); }
            else if (m == "tubes") for (int i = 0; i < n; i++) { if (cave.Spot(r, .1f, .7f, out p)) Hang(p, "cold", k, true); }
            else if (m == "red") for (int i = 0; i < Mathf.Max(1, n - 1); i++) WallLamp(r.pos + Vector3.up * 2.8f, Dir(a0 + i * 6.283f / n), r.R * 1.7f, "red", k * 1.1f);
            else if (m == "lanterns") for (int i = 0; i < n + 1; i++) { if (cave.Spot(r, .4f, .9f, out p)) Drop("lantern", p, Rf(0, 360), 1.25f, .1f); }
            else if (m == "flood") { if (cave.Spot(r, .3f, .7f, out p)) Flood(p, Yaw(Flat(p - r.pos)) + Rf(-50, 50)); }
        }
        void Floor(Room r, string kind, float k)
        {
            Vector3 p; int n = Mathf.Min(40, Mathf.RoundToInt((r.rx * r.rz * .06f + 2) * k)); float big = r == cave.landmark ? 2.1f : 1.15f;
            for (int i = 0; i < n; i++)
            {
                if (!cave.Spot(r, .3f, 1, out p)) continue;
                switch (kind)
                {
                    case "stones": Drop("boulder" + cave.Ri(0, 4), p, Rf(0, 360), Rf(.3f, big), .6f); break;
                    case "mites": { var o = Drop("mite" + cave.Ri(0, 3), p, Rf(0, 360), Rf(.4f, .55f + big * .4f), .7f); if (o) { foreach (var c in o.GetComponents<Collider>()) Destroy(c); var q = o.AddComponent<CapsuleCollider>(); q.radius = .42f; q.height = 2.6f; q.center = Vector3.up * .9f; } break; }
                    case "grass": Drop(P(.6f) ? "grass" : P(.5f) ? "moss" : "fern", p, Rf(0, 360), Rf(.7f, 1.5f), -.5f); break;
                    case "moss": Drop(P(.6f) ? "moss" : "grass", p, Rf(0, 360), Rf(.6f, 1.2f), -.4f); break;
                    case "shrooms": Drop("mclus", p, Rf(0, 360), Rf(.5f, 1.3f), .1f); break;
                    case "roots": if (i % 3 == 0) Drop("rootf", p, Rf(0, 360), Rf(.6f, 1.1f), .3f); else Drop("grass", p, Rf(0, 360), Rf(.6f, 1.1f), -.4f); break;
                    case "walk": if (i % 2 == 0) Drop("walk", p, Rf(0, 360), 1, -99); else Drop("boulder" + cave.Ri(0, 4), p, Rf(0, 360), Rf(.25f, .7f), .6f); break;
                    case "planks": if (i % 3 == 0) Drop(P(.5f) ? "planks" : "walk", p, Rf(0, 360), Rf(.7f, 1), .1f); else Drop("rubble1", p, Rf(0, 360), Rf(.4f, .8f), .6f); break;
                    case "junk": Drop(new[] { "barrel", "drum", "crate", "tyres", "trash", "spool", "pallet", "jerry", "sacks" }[cave.Ri(0, 9)], p, Rf(0, 360), Rf(.9f, 1.05f), .6f, true, 0, P(.2f)); if (i > 9) return; break;
                }
            }
        }
        void Ceil(Room r, string kind)
        {
            Vector3 p, c; int n = Mathf.Min(46, Mathf.RoundToInt((r.rx * r.rz * .075f + 2) * (kind == "spikes" ? 1.3f : .55f)));
            if (kind == "cables") { for (int i = 0; i < 2 + n / 5; i++) { Vector3 a, b, w; float t = Rf(0, 6.283f); if (Wall(r.pos + Vector3.up * Rf(3, 4.4f), Dir(t), r.R * 1.7f, out a, out w) && Wall(r.pos + Vector3.up * Rf(3, 4.4f), Dir(t + Rf(2, 4.2f)), r.R * 1.7f, out b, out w)) { Vector3 q; float drop = (a - b).magnitude * Rf(.03f, .09f); if (cave.Ground((a + b) * .5f, out q)) drop = Mathf.Min(drop, (a.y + b.y) * .5f - q.y - 3); if (drop > .1f) wires.Sag(a, b, drop, .024f, "black"); } } return; }
            for (int i = 0; i < n; i++)
            {
                if (!cave.Spot(r, 0, .95f, out p) || !cave.Ceiling(p + Vector3.up, out c)) continue; float h = c.y - p.y; if (h < 3.1f) continue; bool flat = cave.Normal(c).y < -.72f;
                switch (kind)
                {
                    case "spikes": { float s = Mathf.Min(Rf(.4f, r == cave.landmark ? 1.6f : 1.1f), (h - 2.4f) / 4.2f); if (flat && s > .16f) Put("tite" + cave.Ri(0, 3), c + Vector3.up * (.12f + .5f * s), Rf(0, 360), s, 4); break; }
                    case "roots": { float s = Mathf.Min(1.3f, (h - 2.1f) / 3.4f); if (s > .25f) Put("roots", c, Rf(0, 360), s); break; }
                    case "bulbs": { float s = Mathf.Min(1.5f, (h - 2.2f) / 4.3f); if (s > .3f) { var o = Put("bulbs", c + Vector3.up * .2f, Rf(0, 360), s); if (i % 3 == 0) Shine(c + Vector3.down * 3.2f * s, "glow", .9f, o); } break; }
                    case "cocoon": if (i % 2 == 0) { float s = Mathf.Min(1.1f, (h - 2) / 3.5f); if (s > .4f) Put("cocoon", c, Rf(0, 360), s, 4); } break;
                    case "chain": { float s = Mathf.Min(1, (h - 1.9f) / 3.4f); if (s > .3f) { float y = Mathf.Min(c.y, p.y + 6.5f); Put("chain", new Vector3(c.x, y, c.z), Rf(0, 360), s, 2); if (c.y - y > .1f) wires.Line(new Vector3(c.x, y, c.z), c, .02f, "rust"); } break; }
                    case "duct": if (i % 4 == 0) Pipe("duct", r, 1); break;
                    case "pipes": if (i % 4 == 0) Pipe("pipe", r, .8f); break;
                    case "web": { Vector3 a, w; var g = Dir(Rf(0, 6.283f)); if (i % 2 == 0 && Wall(r.pos + Vector3.up * Rf(2.2f, 3), g, r.R * 1.7f, out a, out w) && cave.Ceiling(a + w * .4f, out c) && c.y - a.y < 4) Put("web", c + w * .1f, Yaw(w) + 90 + Rf(-20, 20), Rf(.8f, 1.5f)); break; }
                }
            }
        }
        /// Rura albo rekaw wentylacyjny od sciany do sciany pod stropem
        void Pipe(string n, Room r, float s)
        {
            float t = Rf(0, 6.283f), y = Mathf.Min(r.h * .62f, 5.2f); Vector3 a, b, w, c; if (!Wall(r.pos + Vector3.up * y, Dir(t), r.R * 1.7f, out a, out w) || !Wall(r.pos + Vector3.up * y, Dir(t + Rf(1.9f, 4.3f)), r.R * 1.7f, out b, out w)) return; var d = b - a; float L = d.magnitude, along; if (L < 5 || r == cave.landmark && Cave.Near(r.pos, a, b, out along) < 5.5f) return; int k = Mathf.Max(1, Mathf.RoundToInt(L / (4 * s)));
            for (int i = 0; i < k; i++) { var p = a + d * ((i + .5f) / k); if (cave.Sample(p) < .1f) continue; Put(n, p, Quaternion.LookRotation(d), new Vector3(s, s, L / k / 4 + .01f)); if (cave.Ceiling(p, out c) && c.y - p.y < 12) wires.Line(p, c, .016f, "dark"); }
        }
        void Frame(string n, Vector3 g, Vector3 dir, float width, float h)
        {
            float w = width / 4.15f, k = Mathf.Clamp(h / 3.45f, .72f, 1.3f); var o = Put(n, g + Vector3.down * .08f, Quaternion.Euler(Rf(-2, 2), Yaw(dir), Rf(-2, 2)), new Vector3(w, k, 1.05f)); for (int s = -1; s <= 1; s += 2) { var b = o.AddComponent<BoxCollider>(); b.center = new Vector3(1.88f * s, 1.5f, 0); b.size = new Vector3(.34f, 3, .36f); }
        }

        // ---------- kable ----------
        readonly Wires wires = new Wires();
        /// Kable, lancuchy i linki scalane w jedna siatke na okolice
        class Wires
        {
            readonly Dictionary<int, List<object>> all = new Dictionary<int, List<object>>();
            public void Line(Vector3 a, Vector3 b, float r, string m) { Path(new[] { a, b }, r, m); }
            public void Sag(Vector3 a, Vector3 b, float drop, float r, string m) { var p = new Vector3[9]; for (int i = 0; i < 9; i++) { float t = i / 8f; p[i] = Vector3.Lerp(a, b, t) + Vector3.down * drop * 4 * t * (1 - t); } Path(p, r, m); }
            void Path(Vector3[] p, float r, string m)
            {
                int key = Mathf.FloorToInt(p[0].x / 30) * 1000 + Mathf.FloorToInt(p[0].z / 30); List<object> l; if (!all.TryGetValue(key, out l)) all[key] = l = new List<object> { new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<int>() }; var v = (List<Vector3>)l[0]; var n = (List<Vector3>)l[1]; var u = (List<Vector2>)l[2]; var t = (List<int>)l[3]; var uv = Props.Uv(m); const int K = 6; if (m == "rope" && r > .018f) { Boards.Twist(p, r, m, 1, v, n, u, t); return; }
                for (int i = 0; i < p.Length; i++)
                {
                    var d = (p[Mathf.Min(i + 1, p.Length - 1)] - p[Mathf.Max(i - 1, 0)]).normalized; var s = Vector3.Cross(Mathf.Abs(d.y) > .9f ? Vector3.right : Vector3.up, d).normalized; var o = Vector3.Cross(d, s); int b = v.Count;
                    for (int k = 0; k < K; k++) { float a = k * 6.283f / K; var q = s * Mathf.Cos(a) + o * Mathf.Sin(a); v.Add(p[i] + q * r); n.Add(q); u.Add(uv); if (i == 0) continue; int c = b - K + k, e = b - K + (k + 1) % K; t.Add(c); t.Add(e); t.Add(c + K); t.Add(c + K); t.Add(e); t.Add(e + K); }
                }
            }
            public void Flush(Transform root) { foreach (var l in all.Values) { var g = new GameObject("Kable") { layer = 29 }; g.transform.SetParent(root, false); g.AddComponent<MeshFilter>().sharedMesh = Props.Build("kable", (List<Vector3>)l[0], (List<Vector3>)l[1], (List<Vector2>)l[2], ((List<int>)l[3]).ToArray()); var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = Props.mat; r.shadowCastingMode = ShadowCastingMode.Off; } all.Clear(); }
        }
    }
}
