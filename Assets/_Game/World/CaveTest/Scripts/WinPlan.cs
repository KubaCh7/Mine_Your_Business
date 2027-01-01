using System.Collections.Generic;
using MineYourBusiness.Player;
using UnityEngine;

namespace CaveTest
{
    /// Scenariusz filmu wygranej. Az do strzalu idzie dokladnie jak przegrana (LossPlan), zeby nikt nie wiedzial, co bedzie: ci sami ludzie, deszcz i pistolet.
    /// Z lufy wyskakuje choragiewka, zapala sie swiatlo i zamiast kaskow na lozku jest impreza na dywanie. Czasy ujec sa te same, wiec dlugosc nocy tez.
    public static class WinPlan
    {
        static float Go(float t, float from, float to) { return IntroPlan.Ease((t - from) / (to - from)); }
        static Vector3 V(float x, float y, float z) { return new Vector3(x, y, z); }
        static float Chance(int i, int k) { return LossPlan.Chance(i, k); }
        public static bool Party(LossShot s) { return s == LossShot.Helmets; }

        // ---------- kamera i swiatlo ----------
        /// Drugiego strzalu nie ma: po choragiewce pistolet stoi w miejscu
        public static float Aim(float t) { return Mathf.Min(t, LossPlan.Shot2 - .05f); }
        /// Sekunda ujecia Gun, w ktorej ktos zapala swiatlo
        public const float Lit = LossPlan.Shot1 + .4f;
        public static IntroPlan.View Camera(LossShot s, float t, int crew)
        {
            if (s == LossShot.Gun) { float j = Pop(t); return new IntroPlan.View { p = V(28.62f, 5.24f - .02f * j, 7.18f + .03f * j), at = V(28.62f, 5.70f, 6.1f), fov = 70 - 5 * j - 4 * Go(t, Lit, 4) }; }
            if (!Party(s)) return LossPlan.Camera(s, t); if (t >= Crash) return Close(t, crew); float k = IntroPlan.Ease(t / (LossPlan.Length(s) + More)); return Wide_(k, crew);
        }
        static IntroPlan.View Wide_(float k, int crew)
        {
            return new IntroPlan.View { p = Vector3.Lerp(V(27.15f, 5.85f, .8f), V(27.85f, 6.10f, .6f), k), at = Vector3.Lerp(V(27.5f, 5.42f, 4.4f), V(27.62f, 5.42f, 4.4f), k), fov = crew == 1 ? 46 : crew == 2 ? 49 : 53 };
        }
        /// Rachunek za tort: najpierw szybki najazd na gracza, a gdy padna dolary, bum i drugi, na sama twarz
        static IntroPlan.View Close(float t, int crew)
        {
            var from = Wide_(IntroPlan.Ease(Crash / (LossPlan.Length(LossShot.Helmets) + More)), crew); var me = Spot(false, 0, crew); var ahead = Ahead(false, 0, crew); float a = Go(t, Crash, Crash + .38f), b = Go(t, Boom - .05f, Boom + .13f), hit = t < Boom ? 0 : Mathf.Exp(-(t - Boom) * 5), slow = Mathf.Max(0, t - Boom);
            var near = me + V(0, Face + .02f, 0) + ahead * Mathf.Lerp(2.1f, 1.45f - .03f * slow, b); var shake = V(Mathf.Sin(t * 71), Mathf.Sin(t * 83 + 1), 0) * (.035f * hit); return new IntroPlan.View { p = Vector3.Lerp(from.p, near, a) + shake, at = Vector3.Lerp(from.at, me + V(0, Mathf.Lerp(Face - .10f, Face, b), 0), a) + shake * .5f, fov = Mathf.Lerp(from.fov, Mathf.Lerp(38, 31, b), a) };
        }
        /// Wysokosc twarzy nad podloga
        const float Face = 1.42f;
        static float Pop(float t) { return t < LossPlan.Shot1 ? 0 : Mathf.Exp(-(t - LossPlan.Shot1) * 9); }
        public static bool Night(LossShot s, float t) { return !(Party(s) || s == LossShot.Gun && t > Lit); }
        public static float Dark(LossShot s, float t) { return s == LossShot.Walk ? LossPlan.Dark(s, t) : Party(s) ? Mathf.Clamp01((t - LossPlan.Length(s) - More + .6f) / .5f) : 0; }

        static readonly Color Bulb = new Color(1, .84f, .62f), Pink = new Color(1, .35f, .62f), Blue = new Color(.30f, .72f, 1);
        static LossPlan.Bulb Lamp(LossShot s, Vector3 p, Color c, float i, float range) { return new LossPlan.Bulb { shot = s, p = p, c = c, i = i, range = range }; }
        public static readonly Vector3 Cake = V(26.72f, 4.29f, 2.95f);
        /// Lampy z przegranej w tej samej kolejnosci, a za nimi te z imprezy
        public static readonly LossPlan.Bulb[] Lamps = Join();
        static LossPlan.Bulb[] Join()
        {
            var l = new List<LossPlan.Bulb>(LossPlan.Lamps) { Lamp(LossShot.Gun, V(28.2f, 7.2f, 5.4f), Bulb, 9, 10), Lamp(LossShot.Helmets, V(27.4f, 7.2f, 2.3f), Bulb, 10, 12), Lamp(LossShot.Helmets, V(24.9f, 6.6f, 4.6f), Pink, 9, 8), Lamp(LossShot.Helmets, V(30.4f, 6.6f, 4.6f), Blue, 9, 8), Lamp(LossShot.Helmets, Cake + V(0, .75f, -.15f), new Color(1, .7f, .35f), .8f, 3) }; return l.ToArray();
        }
        /// Kolorowe swiatla przeskakuja co takt, a zarowka nad lozkiem zapala sie z mrugnieciem
        public static float Shade(LossShot s, float t, int i)
        {
            int n = i - LossPlan.Lamps.Length; if (n < 0) return Party(s) || i == Bang ? 0 : LossPlan.Shade(s, Aim(t), i);
            if (n == 0) return t < Lit ? 0 : t < Lit + .06f ? .7f : t < Lit + .12f ? .1f : 1; float left_ = Party(s) ? 1 - .85f * Go(t, Boom, Boom + .12f) : 1; if (n == 1) return .45f + .55f * left_; if (n == 4) return .85f + .15f * Mathf.Sin(t * 13) * Mathf.Sin(t * 7.3f); float b = Mathf.Repeat(Beat(t) * .5f + (n == 2 ? 0 : .5f), 1); return (t > Hush ? .5f : .25f + .75f * Mathf.Exp(-b * 3)) * left_;
        }
        const int Bang = 13;

        // ---------- choragiewka ----------
        /// Po "strzale" opuszcza rece, zeby nad choragiewka bylo widac jego mine
        static Vector3 Lower(float t) { return V(0, -.09f, -.11f) * Go(t, LossPlan.Shot1 + .3f, LossPlan.Shot1 + .75f); }
        public static IntroPlan.Thing Pistol(LossShot s, float t) { var g = LossPlan.Pistol(s, Aim(t)); g.p += Lower(t); return g; }
        static Vector3 Muzzle(float t) { return LossPlan.Muzzle(Aim(t)) + Lower(t); }
        public static IntroPlan.Pose Hold(float t, out Vector3 right, out Vector3 left) { var p = LossPlan.Hold(Aim(t), out right, out left); right += Lower(t); left += Lower(t); return p; }
        /// Ile choragiewki juz wyskoczylo z lufy: 0 = nic, lekko przestrzeliwuje i wraca
        public static float Flag(LossShot s, float t) { float a = t - LossPlan.Shot1; return s != LossShot.Gun || a < 0 ? 0 : 1 - Mathf.Exp(-a * 16) * Mathf.Cos(a * 30); }
        /// Srodek poprzeczki przed lufa i obrot choragiewki: zawsze przodem do lezacego
        public static Vector3 Banner(float t, Vector3 eye, out Quaternion turn) { var g = Pistol(LossShot.Gun, t); var p = Muzzle(t) + g.ahead * (Rod * Flag(LossShot.Gun, t)); turn = Quaternion.LookRotation(p - eye, Vector3.up) * Quaternion.Euler(0, 0, Sway(t)); return p; }
        /// Lekko buja sie na drazku, w stopniach
        public static float Sway(float t) { float a = t - LossPlan.Shot1; return 14 * Mathf.Exp(-a * 2.2f) * Mathf.Sin(a * 15); }
        public const float Rod = .11f; static readonly Color Paper = new Color(.93f, .90f, .82f), Ink = new Color(.72f, .06f, .05f), Stick = new Color(.55f, .38f, .20f);
        static readonly string[] Bitmap = { "###...##..#...#.####.#", "#..#.#..#.##..#.#....#", "###..####.#.#.#.#.##.#", "#..#.#..#.#..##.#..#..", "###..#..#.#...#.####.#" };
        /// Material wisi pod poprzeczka, x = w prawo dla patrzacego, -z = do niego
        public static readonly LossPlan.Block[] Cloth = Sew();
        static LossPlan.Block[] Sew()
        {
            const float C = .0092f, W = .235f, H = .098f; var l = new List<LossPlan.Block> { Bit(0, 0, 0, W + .02f, .008f, .008f, Stick), Bit(0, -H / 2 - .004f, 0, W, H, .002f, Paper) };
            // litery sa z klockow: jeden na kazdy ciag pol w wierszu
            for (int y = 0; y < Bitmap.Length; y++) { var row = Bitmap[y] + "."; int from = -1; for (int x = 0; x < row.Length; x++) { if (row[x] == '#') { if (from < 0) from = x; } else if (from >= 0) { l.Add(Bit(((from + x) * .5f - 11) * C, -.004f - H / 2 + (2 - y) * C * 1.5f, -.002f, (x - from) * C, C * 1.5f, .002f, Ink)); from = -1; } } }
            return l.ToArray();
        }
        static LossPlan.Block Bit(float x, float y, float z, float w, float h, float l, Color c) { return new LossPlan.Block { p = V(x, y, z), size = V(w, h, l), c = c }; }

        // ---------- konfetti ----------
        public static readonly Color[] Bright = { new Color(.95f, .22f, .25f), new Color(1, .78f, .18f), new Color(.25f, .75f, .38f), new Color(.22f, .55f, .95f), new Color(.95f, .45f, .75f), new Color(.95f, .93f, .88f) };
        public const int Shot = 110, Rain = 420, Papers = Shot + Rain;
        /// Papierek i: srodek i dwa boki kartki (polowa dlugosci i szerokosci). false = nie ma go w tej chwili
        public static bool Confetti(int i, LossShot s, float t, out Vector3 p, out Vector3 a, out Vector3 b)
        {
            p = a = b = Vector3.zero; float size = i < Shot ? .006f + .004f * Chance(i, 40) : .014f + .008f * Chance(i, 40), spin = 4 + 7 * Chance(i, 41); var q = Quaternion.Euler(360 * Chance(i, 42), 360 * Chance(i, 43), 0);
            if (i < Shot)
            {
                // z lufy: rozpryskuje sie na boki, hamuje w powietrzu i opada
                float x = t - LossPlan.Shot1; if (s != LossShot.Gun || x < 0) return false; float w = 6.28f * Chance(i, 44), r = .25f + .75f * Chance(i, 45), k = (1 - Mathf.Exp(-x * 4)) / 4; var g = Muzzle(LossPlan.Shot1);
                p = g + V(Mathf.Cos(w) * r * 3.4f, .6f + 3 * Mathf.Sin(w) * r, -.8f + 1.5f * Chance(i, 46)) * k + V(.02f * Mathf.Sin(x * 6 + i), -.32f * x * x / (1 + .7f * x), 0); q = q * Quaternion.Euler(x * spin * 57, x * spin * 31, 0);
            }
            else
            {
                // spod sufitu: buja sie jak lisc, a potem lezy na podlodze do konca
                if (!Party(s)) return false; float start = -3 + 14.5f * Chance(i, 44), fall = .75f + .35f * Chance(i, 45), x = t - start; if (x < 0) return false; var from = V(24.4f + 6 * Chance(i, 46), 7.5f, 2 + 4.6f * Chance(i, 47)); float ground = LossPlan.Under(30) + Rug(from) + .006f + .004f * Chance(i, 48), down = (from.y - ground) / fall; bool lies = x > down; if (lies) x = down;
                float f = 1.4f + Chance(i, 49), h = Mathf.Min(1, (down - x) * 2); p = V(from.x + .10f * Mathf.Sin(x * f * 2 + i) * h, from.y - fall * x, from.z + .10f * Mathf.Cos(x * f * 1.7f + i) * h); q = lies ? Quaternion.Euler(0, 360 * Chance(i, 43), 0) : q * Quaternion.Euler(x * spin * 40, 0, x * spin * 25);
            }
            a = q * V(size, 0, 0); b = q * V(0, 0, size * .6f); return true;
        }

        // ---------- goscie ----------
        /// Dywan: srodek i grubosc
        static readonly Vector3 Mat = V(27.6f, 0, 4.3f); public static float Rug(Vector3 p) { float r = new Vector2(p.x - Mat.x, p.z - Mat.z).magnitude; return Mathf.Lerp(.031f, 0, (r - .3f) / .98f) * (r < 1.28f ? 1 : 0); }
        static readonly float[][] front = { new[] { 0f }, new[] { -.62f, .62f }, new[] { -1.2f, 0, 1.2f }, new[] { -1.8f, -.6f, .6f, 1.8f } }, back = { new[] { -1.12f, .52f, 1.45f }, new[] { -1.32f, 0, 1.32f }, new[] { -.62f, .62f, 1.85f }, new[] { -1.2f, 0, 1.2f } };
        /// Gornicy stoja z przodu, ludzie szefa za nimi, w przerwach. Wszyscy patrza w kamere
        public static Vector3 Spot(bool boss, int i, int crew) { var row = boss ? back : front; return V(Mat.x + row[crew - 1][i], LossPlan.Under(30), boss ? 4.95f + (i == 1 ? .12f : 0) : 3.95f + (i % 2) * .12f); }
        public static Vector3 Ahead(bool boss, int i, int crew) { var a = V(27.4f, 0, .6f) - Spot(boss, i, crew); a.y = 0; return a.normalized; }
        public static FaceMood Mood(LossShot s, float t) { return Party(s) ? t < Hush + .3f ? FaceMood.Happy : t < Boom - .1f ? FaceMood.Scared : t < Boom + 1.7f ? FaceMood.Terror : FaceMood.Sad : LossPlan.Mood(s, t); }
        /// Ludzie szefa tancza z ta sama mina, z ktora przyszli
        public static FaceMood MenMood(LossShot s, float t, int i) { return Party(s) ? FaceMood.Calm : LossPlan.MenMood(s, t, i); }

        // ---------- taniec ----------
        /// O ile dluzsza od ostatniego ujecia przegranej jest impreza (DaySettings.winSeconds) i kiedy gasnie muzyka: wtedy wszyscy zamieraja, opuszczaja rece i sluchaja rachunku
        public const float More = 5.5f, Hush = 7.4f;
        /// Zblizenie na gracza przy "four hundred" i uderzenie zaraz po "dollars"
        public const float Crash = Hush + 5.5f, Boom = Hush + 7.1f;
        /// Gornicy z zapalem, garnitury rowno i oszczednie
        public static float Late(bool boss, int i) { return boss ? 0 : .04f * i; } public static float Big(bool boss) { return boss ? .7f : 1; }
        const float Tempo = 130 / 60f; public static float Beat(float t) { return t * Tempo; }
        /// Poza tancerza. Uklad postaci: x = jego prawa, y = gora, z = przod. hips = przesuniecie bioder, yaw i lean w stopniach, foot = jak wysoko jest stopa (0 = stoi), calm = 1, gdy muzyka zgasla i postac juz tylko stoi, drop = jak nisko wisi wtedy glowa
        public struct Move { public Vector3 hips, right, left; public float yaw, lean, tilt, nod, footR, footL, calm, drop; }
        /// Wszyscy tancza to samo rowno do muzyki; late = spoznienie w taktach, big = rozmach
        public static Move Dance(float t, float late, float big)
        {
            float b = Beat(Mathf.Min(t, Hush)) - late, s = Mathf.Clamp(1.5f * Mathf.Sin(Mathf.PI * b), -1, 1), bounce = .5f - .5f * Mathf.Cos(2 * Mathf.PI * b); var m = new Move { hips = V(.075f * s, -.05f - .035f * bounce, 0) * big, yaw = 9 * s * big, lean = 4 + 3 * bounce, tilt = -5 * s * big, nod = 9 * bounce - 3, footR = .075f * Mathf.Max(0, -s) * big, footL = .075f * Mathf.Max(0, s) * big };
            m.calm = IntroPlan.Ease((t - Hush - .55f) / .9f); m.drop = 12 - 11 * Go(t, Crash, Crash + .4f) + 9 * Go(t, Boom + 1.6f, Boom + 2.6f); int i = 0; while (i < parts.Length - 1 && b >= parts[i + 1].x) i++; Vector3 r, l; Arms((int)parts[i].y, b, out r, out l); if (i > 0 && b < parts[i].x + .5f) { Vector3 r0, l0; float k = IntroPlan.Ease((b - parts[i].x) / .5f); Arms((int)parts[i - 1].y, b, out r0, out l0); r = Vector3.Lerp(r0, r, k); l = Vector3.Lerp(l0, l, k); }
            m.right = r; m.left = l; return m;
        }
        /// Takt poczatku i figura. Rece ida w gore dokladnie na pieczatke
        static readonly Vector2[] parts = { new Vector2(-9, 0), new Vector2(8, 1), new Vector2(Stamp * Tempo - .25f, 2), new Vector2(17, 3), new Vector2(21, 0) };
        static void Arms(int kind, float b, out Vector3 r, out Vector3 l)
        {
            float k = .5f + .5f * Mathf.Cos(Mathf.PI * b);
            if (kind == 0)
            {
                // palec w sufit i w dol na skos, druga reka na biodrze; co cztery takty zmiana strony
                bool left = Mathf.Repeat(b, 8) >= 4; float q = Mathf.Repeat(b, 4), turn = IntroPlan.Ease(Mathf.Min(q, 4 - q) / .3f); Vector3 hip = V(.34f, .86f, .06f), a = Vector3.Lerp(V(-.10f, .88f, .36f), V(.50f, 1.60f, .14f), IntroPlan.Ease(k)); a = Vector3.Lerp(hip, a, turn); r = left ? hip : a; l = left ? a : hip; l.x = -l.x; return;
            }
            // mlynek z piesci przed brzuchem
            if (kind == 1) { float a = 2 * Mathf.PI * b; var c = V(0, 1.0f + .06f * Mathf.Sin(Mathf.PI * b * .5f), .43f); var d = V(0, Mathf.Sin(a), Mathf.Cos(a)) * .10f; r = c + d + V(.07f, 0, 0); l = c - d - V(.07f, 0, 0); return; }
            if (kind == 2) { float x = .03f * Mathf.Sin(4 * Mathf.PI * b); r = V(.50f + x, 1.62f, .06f); l = V(-.50f + x, 1.62f, .06f); return; }
            // obie rece nad glowa na boki
            float w = Mathf.Sin(Mathf.PI * b); r = V(.46f + .13f * w, 1.58f - .10f * w, .10f); l = V(-.46f + .13f * w, 1.58f + .10f * w, .10f);
        }

        // ---------- czapeczki i tort ----------
        /// Bryla obrotowa: srodek dolnej podstawy, promienie, wysokosc
        public struct Ring { public Vector3 p; public float low, high, tall, glow; public Color c; }
        static Ring Turned(float x, float y, float z, float low, float high, float tall, Color c, float glow = 0) { return new Ring { p = V(x, y, z), low = low, high = high, tall = tall, c = c, glow = glow }; }
        /// Czapeczka urodzinowa w paski, zero = na czubku glowy
        public static Ring[] Hat(int i)
        {
            Color a = Bright[i * 2 % 5], b = Bright[(i * 2 + 1) % 5]; const float R = Wide, H = .30f; var l = new Ring[5]; for (int k = 0; k < 4; k++) l[k] = Turned(0, H * k / 4, 0, R * (1 - k / 4f), R * (1 - (k + 1) / 4f), H / 4, k % 2 == 0 ? a : b); l[4] = Turned(0, H - .02f, 0, .032f, .032f, .05f, Bright[5]); return l;
        }
        /// Promien czapeczki, w ilu miejscach dookola mierzymy glowe i o ile brzeg schodzi we wlosy (przekrzywiona unosi sie z jednej strony)
        const float Wide = .125f, Sit = .022f; public const int Rim = 12;
        /// Jak wysoko siega ta czesc glowy pod kazdym punktem brzegu
        public static void Feel(Vector3[] v, int[] id, float[] rim)
        {
            for (int k = 0; k < rim.Length; k++)
            {
                float a = k * 2 * Mathf.PI / rim.Length, x = Mathf.Cos(a) * Wide, z = Mathf.Sin(a) * Wide; for (int i = 0; i < id.Length; i += 3)
                {
                    Vector3 p = v[id[i]], q = v[id[i + 1]], r = v[id[i + 2]]; float d = (q.z - r.z) * (p.x - r.x) + (r.x - q.x) * (p.z - r.z); if (Mathf.Abs(d) < 1e-9f) continue; float f = ((q.z - r.z) * (x - r.x) + (r.x - q.x) * (z - r.z)) / d, g = ((r.z - p.z) * (x - r.x) + (p.x - r.x) * (z - r.z)) / d; if (f < 0 || g < 0 || f + g > 1) continue; rim[k] = Mathf.Max(rim[k], f * p.y + g * q.y + (1 - f - g) * r.y);
                }
            }
        }
        /// Wysokosc brzegu czapeczki: najnizsze miejsce pod nim, zeby nigdzie nie wisiala
        public static float Seat(float[] rim) { float y = float.MaxValue; foreach (var h in rim) y = Mathf.Min(y, h); return y - Sit; }
        /// Ile stopni jest przekrzywiona
        public static float Tip(int i) { return (i % 2 == 0 ? 1 : -1) * (4 + 2 * (i % 3)); }
        public static readonly Ring[] Sweet = Bake();
        static Ring[] Bake()
        {
            Color wood = new Color(.42f, .26f, .14f), cream = new Color(.96f, .90f, .80f), pink = new Color(.93f, .48f, .60f), brown = new Color(.35f, .19f, .11f); var l = new List<Ring> { Turned(0, 0, 0, .20f, .23f, .42f, wood), Turned(0, .42f, 0, .31f, .31f, .025f, cream * .9f), Turned(0, .445f, 0, .25f, .25f, .12f, brown), Turned(0, .565f, 0, .26f, .25f, .035f, pink), Turned(0, .60f, 0, .16f, .16f, .10f, brown), Turned(0, .70f, 0, .17f, .16f, .03f, cream) };
            for (int i = 0; i < 5; i++) { float a = i * 1.2566f, x = Mathf.Cos(a) * .10f, z = Mathf.Sin(a) * .10f; l.Add(Turned(x, .73f, z, .010f, .010f, .085f, Bright[i])); l.Add(Turned(x, .82f, z, .010f, 0, .035f, new Color(1, .72f, .25f), 6)); } return l.ToArray();
        }

        // ---------- lektor, efekty, napis koncowy ----------
        static LossPlan.Cue Say(string clip, LossShot shot, float at, float length, string text) { return new LossPlan.Cue { clip = clip, shot = shot, at = at, length = length, text = text }; }
        public static readonly LossPlan.Cue[] Voice =
        {
            Say("6_paid", LossShot.Walk, 1.0f, 3.97f, "The last quota was paid. The boss sent his men anyway."),
            Say("7_clause", LossShot.Sleep, .5f, 4.83f, "The contract had a line about winning, too. You did not read that one either."),
            Say("3_shh", LossShot.Face, 1.5f, 2.16f, "\"Shh. Don't get up.\""),
            Say("8_surprise", LossShot.Gun, 3.55f, 1.4f, "\"Surprise.\""),
            Say("9_free", LossShot.Helmets, 1.2f, 4.28f, "Congratulations. You no longer owe anybody anything."),
            Say("10_sigh", LossShot.Helmets, Hush + .4f, 2.6f, "Ehhh..."),
            Say("11_cake", LossShot.Helmets, Hush + 3.15f, 4.0f, "Except for the cake. The cake was four hundred and ninety dollars."),
            Say("12_mine", LossShot.Helmets, Hush + 9.2f, 1.2f, "See you in the mine."),
        };
        static LossPlan.Hit On(LossShot shot, float at, string clip, float loud) { return new LossPlan.Hit { clip = clip, shot = shot, at = at, loud = loud }; }
        public static string File(string clip) { return clip.StartsWith("win_") ? "Loss/fx_" + clip : LossPlan.File(clip); }
        public static readonly LossPlan.Hit[] Sounds = Mix();
        static LossPlan.Hit[] Mix()
        {
            var l = new List<LossPlan.Hit>(); foreach (var h in LossPlan.Sounds) if (h.shot < LossShot.Gun || h.shot == LossShot.Gun && h.at < LossPlan.Shot1) l.Add(h);
            l.Add(On(LossShot.Gun, LossPlan.Shot1, "win_pop", 1)); l.Add(On(LossShot.Gun, LossPlan.Shot1 + .05f, "rustle", .5f)); l.Add(On(LossShot.Helmets, 0, "win_music", .55f)); l.Add(On(LossShot.Helmets, Stamp, "stamp", .55f)); l.Add(On(LossShot.Helmets, Boom, "win_boom", .6f)); return l.ToArray();
        }
        public static float Clock(LossShot s, float t) { return Party(s) ? 0 : LossPlan.Clock(s, t); }
        public static float Hum(LossShot s, float t) { return Party(s) ? 0 : LossPlan.Hum(s, t); }
        public static float Patter(LossShot s, float t) { return s == LossShot.Gun ? .26f : LossPlan.Patter(s, t); }
        /// Pieczatka DEBT PAID jest wyzej niz GAME OVER, zeby nie zaslaniala twarzy (High, wysokosc na ekranie 900), a na dole nowy dlug, gdy lektor powie, ile kosztowal tort
        public const float Stamp = LossPlan.Stamp, Bill = Boom, High = 138; public const int Price = 490;
    }
}
