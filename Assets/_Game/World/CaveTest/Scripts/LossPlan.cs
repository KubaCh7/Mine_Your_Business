using MineYourBusiness.Player;
using UnityEngine;

namespace CaveTest
{
    /// Ujecia filmu przegranej po kolei
    public enum LossShot { Walk, Sleep, Door, Face, Gun, Helmets }

    /// Scenariusz filmu przegranej: noc po trzecim dniu, norma niezaplacona, przychodza ludzie szefa. Same liczby, bez obiektow Unity, wiec kadry mozna podejrzec poza silnikiem.
    /// Uklad: lobby. Film dzieje sie na galerii i w pierwszej kwaterze (Quarters, numer 0), ktora jest otwarta zawsze.
    public static class LossPlan
    {
        /// Miejsce i kierunek, w ktory patrzy postac. walk = idzie, turn = przesuniecie animacji w sekundach
        public struct Stand { public Vector3 p, ahead; public bool walk; public float turn; }
        public struct Bulb { public LossShot shot; public Vector3 p; public Color c; public float i, range; }

        /// Czern na poczatku: w tym czasie powstaja aktorzy. Na wolnym PC trwa to poltorej sekundy, a zegar jest wspolny dla wszystkich, wiec film nie moze na nich czekac
        public const float Lead = 2;
        static readonly float[] time = { 5, 6.5f, 5, 3.5f, 4, 13 };
        public static float Length(LossShot s) { return time[(int)s]; }
        /// Dlugosc calosci. Tyle trzyma ekipe host (DaySettings.lossSeconds)
        public const float Seconds = 39;
        /// Ktore ujecie trwa w tej sekundzie filmu i ile juz trwa. more = o ile dluzsze jest ostatnie (film wygranej). false = koniec
        public static bool At(float age, out LossShot s, out float t, float more = 0) { t = age - Lead; s = LossShot.Walk; if (t < 0) { t = 0; return true; } for (int i = 0; i < time.Length; i++) { s = (LossShot)i; float l = time[i] + (i == time.Length - 1 ? more : 0); if (t < l) return true; t -= l; } t = time[time.Length - 1] + more; return false; }
        /// Sekunda filmu, w ktorej zaczyna sie ujecie
        public static float Start(LossShot s) { float t = Lead; for (int i = 0; i < (int)s; i++) t += time[i]; return t; }

        static float Go(float t, float from, float to) { return IntroPlan.Ease((t - from) / (to - from)); }
        static Vector3 V(float x, float y, float z) { return new Vector3(x, y, z); }
        static IntroPlan.View Move(Vector3 p0, Vector3 p1, Vector3 a0, Vector3 a1, float fov, float k) { return new IntroPlan.View { p = Vector3.Lerp(p0, p1, k), at = Vector3.Lerp(a0, a1, k), fov = fov }; }

        /// Podloga pokoju. Galeria przed drzwiami lezy 4 cm nizej, a prog jest na x = 22.95
        const float Floor = 4.28f, Deck = 4.237f;
        public static float Under(float x) { return Mathf.Lerp(Deck, Floor, (x - 22.7f) / .4f); }
        /// Spiacy: stopy przy koncu lozka, glowa na poduszce, twarz do gory
        public static readonly Vector3 Bed = V(30.2f, 5.08f, 6.99f), BedAhead = Vector3.up, BedUp = Vector3.left;
        /// Koldra: srodek rzedu kaskow i jej wierzch
        public static readonly Vector3 Row = V(29.68f, 4.94f, 6.95f); public const float RowStep = .42f, HelmetSize = .8f;

        public static IntroPlan.View Camera(LossShot s, float t)
        {
            float k = t / Length(s), e = IntroPlan.Ease(k);
            switch (s)
            {
                // z podlogi galerii: ida prosto na kamere
                case LossShot.Walk: return Move(V(21.12f, 4.52f, 3.6f), V(21.12f, 4.60f, 3.6f), V(21.05f, 5.0f, -3), V(21.12f, 5.5f, 0), 46, e);
                case LossShot.Sleep: return Move(V(30.3f, 6.5f, 4.9f), V(29.75f, 6.05f, 5.45f), V(29.2f, 4.9f, 6.95f), V(28.95f, 5.0f, 6.95f), 42, e);
                case LossShot.Door: return Move(V(30.9f, 5.75f, 7.35f), V(30.5f, 5.72f, 7.2f), V(24.6f, 5.0f, 3), V(24.4f, 5.05f, 2.8f), 44, k);
                case LossShot.Face: return Move(V(29.12f, 5.66f, 6.4f), V(28.98f, 5.58f, 6.5f), V(28.55f, 5.16f, 7.02f), V(28.55f, 5.16f, 7.02f), 44, e);
                // oczami spiacego
                case LossShot.Gun: { float h = Hurt(t); return Move(V(28.62f, 5.24f, 7.18f), V(28.68f, 5.20f, 7.22f), V(28.62f, 5.78f, 6.1f), V(28.88f, 5.98f, 6.2f), 72 - 7 * Jolt(t), h); }
                default: return Move(V(29.75f, 5.85f, 5.0f), V(29.95f, 6.15f, 4.35f), V(29.45f, 5.02f, 6.95f), V(29.45f, 5.10f, 6.95f), 44, e);
            }
        }

        // ---------- strzal ----------
        /// Sekundy ujecia Gun: odciagniety kurek, pierwszy i drugi strzal
        public const float Cock = 1.25f, Shot1 = 2.1f, Shot2 = 3.0f;
        static float Since(float t, float at) { return t < at ? 99 : t - at; }
        /// Szarpniecie po strzale: 1 w chwili strzalu, potem szybko gasnie
        static float Jolt(float t) { return Mathf.Exp(-Since(t, Shot1) * 7) + Mathf.Exp(-Since(t, Shot2) * 7); }
        /// Glowa opada na bok po pierwszym strzale
        static float Hurt(float t) { return t < Shot1 ? 0 : Mathf.Clamp01(.55f * (1 - Mathf.Exp(-(t - Shot1) * 14)) + .45f * Go(t, Shot1 + .1f, Shot2)); }
        /// Obrot kamery wokol osi patrzenia, w stopniach
        public static float Roll(LossShot s, float t) { return s == LossShot.Gun ? 17 * Hurt(t) + 4 * Jolt(t) * Mathf.Sin(t * 70) : 0; }
        /// 1 = blysk z lufy na cala klatke
        public static float Flash(LossShot s, float t) { if (s != LossShot.Gun) return 0; float a = Mathf.Min(Since(t, Shot1), Since(t, Shot2)); return Mathf.Clamp01(1 - a / .10f); }
        /// Czerwien na oczach i krople na obrazie
        public static float Red(LossShot s, float t) { return s != LossShot.Gun || t < Shot1 ? 0 : (.20f + .40f * Mathf.Exp(-(t - Shot1) * 3.5f)) * (1 - Flash(s, t)); }
        public static bool Splat(LossShot s, float t) { return s == LossShot.Gun && t > Shot1 + .05f; }

        /// Pistolet z klockow: srodek, wymiary, pochylenie w stopniach i kolor. Uklad: z = lufa, y = gora, zero = chwyt
        public struct Block { public Vector3 p, size; public float tilt; public Color c; }
        static Block Part(float x, float y, float z, float w, float h, float l, float tilt, Color c) { return new Block { p = V(x, y, z), size = V(w, h, l), tilt = tilt, c = c }; }
        static readonly Color Steel = new Color(.19f, .19f, .20f), Black = new Color(.11f, .11f, .12f), Hole = new Color(0, 0, 0), Chrome = new Color(.42f, .42f, .44f), Wood = new Color(.36f, .20f, .11f);
        public static readonly Block[] Gun =
        {
            Part(0, .058f, .060f, .040f, .042f, .250f, 0, Steel), Part(0, .026f, .050f, .034f, .026f, .210f, 0, Black), Part(0, -.045f, -.030f, .036f, .130f, .056f, 14, Wood),
            Part(0, .058f, .184f, .030f, .030f, .010f, 0, Chrome), Part(0, .058f, .188f, .021f, .021f, .006f, 0, Hole), Part(0, .024f, .150f, .016f, .016f, .012f, 0, Black),
            Part(0, .084f, .165f, .007f, .012f, .014f, 0, Black), Part(0, .083f, -.050f, .026f, .010f, .012f, 0, Black), Part(0, .066f, -.074f, .012f, .034f, .014f, -30, Black),
            Part(0, -.022f, .045f, .012f, .007f, .066f, 0, Black), Part(0, -.002f, .078f, .012f, .040f, .007f, 0, Black), Part(0, 0, .040f, .008f, .026f, .008f, -12, Black),
        };
        public const float GunSize = 1.35f; static readonly Vector3 GunMuzzle = V(0, .058f, .20f);
        /// Celuje w twarz lezacego, czyli w kamere. Po strzale lufa skacze w gore
        public static IntroPlan.Thing Pistol(LossShot s, float t)
        {
            float k = Go(t, .2f, .95f), j = Jolt(t); var p = Vector3.Lerp(V(28.50f, 5.02f, 6.42f), V(28.61f, 5.43f, 6.60f), k); var ahead = Vector3.Lerp(V(.1f, -.9f, .45f), V(28.65f, 5.29f, 7.18f) - p, k).normalized;
            p += V(0, .05f, -.08f) * j; ahead = (ahead + V(0, .32f, 0) * j).normalized; return new IntroPlan.Thing { on = s == LossShot.Gun, p = p, ahead = ahead, up = Vector3.up };
        }
        /// Wylot lufy: tam jest blysk
        public static Vector3 Muzzle(float t) { var g = Pistol(LossShot.Gun, t); return g.p + Quaternion.LookRotation(g.ahead, g.up) * (GunMuzzle * GunSize); }
        /// Ten w srodku trzyma pistolet oburacz. Miejsca nadgarstkow sa w ukladzie lobby
        public static IntroPlan.Pose Hold(float t, out Vector3 right, out Vector3 left)
        {
            var g = Pistol(LossShot.Gun, t); var b = g.p - g.ahead * .13f + V(0, -.03f, 0); right = b + V(.035f, 0, 0); left = b + V(-.06f, -.045f, .02f); return new IntroPlan.Pose { arms = 1, lean = 7, palmR = g.ahead, palmL = (g.ahead + V(.35f, 0, 0)).normalized };
        }

        // ---------- krew ----------
        public static readonly Color Blood = new Color(.42f, .015f, .02f);
        public const int Drops = 34;
        /// Kropla i po strzale (false = jeszcze albo juz jej nie widac). Leca od piersi lezacego do gory i opadaja
        public static bool Drop(int i, LossShot s, float t, out Vector3 p, out float size)
        {
            bool second = i % 3 == 2; float a = Since(t, second ? Shot2 : Shot1); p = Vector3.zero; size = .008f + .022f * Mathf.Pow(Chance(i, 3), 3); if (s != LossShot.Gun || a > .9f) return false;
            float x = Chance(i, 0) * 2 - 1, z = Chance(i, 1); p = V(28.6f + .10f * x, 5.10f, 6.80f) + V(1.15f * x, 1.5f + 1.6f * Chance(i, 2), -.9f * z) * a + V(0, -4.9f * a * a, 0); return p.y > 4.95f;
        }
        /// Ten sam los na kazdej maszynie i w podgladzie
        public static float Chance(int i, int k) { float a = Mathf.Sin(i * 12.9898f + k * 78.233f + 1.7f) * 437.585f; return a - Mathf.Floor(a); }
        /// Plamy rano: srodek, kierunek od powierzchni, promien. Poduszka, koc i sciana za lozkiem
        public struct Stain { public Vector3 p, n; public float r; }
        static Stain Spot(float x, float y, float z, Vector3 n, float r) { return new Stain { p = V(x, y, z), n = n, r = r }; }
        public static readonly Stain[] Stains =
        {
            Spot(28.66f, 5.009f, 6.99f, Vector3.up, .17f), Spot(28.52f, 5.011f, 6.84f, Vector3.up, .045f), Spot(28.77f, 5.011f, 7.2f, Vector3.up, .05f), Spot(29.02f, 4.987f, 6.93f, Vector3.up, .06f), Spot(29.0f, 4.987f, 7.16f, Vector3.up, .035f),
            Spot(28.72f, 5.46f, 7.812f, Vector3.back, .20f), Spot(28.95f, 5.62f, 7.81f, Vector3.back, .06f), Spot(28.50f, 5.63f, 7.81f, Vector3.back, .075f), Spot(28.86f, 5.80f, 7.81f, Vector3.back, .04f), Spot(29.13f, 5.47f, 7.81f, Vector3.back, .035f), Spot(28.60f, 5.86f, 7.81f, Vector3.back, .028f), Spot(29.06f, 5.76f, 7.81f, Vector3.back, .022f), Spot(28.40f, 5.44f, 7.81f, Vector3.back, .03f),
        };

        // ---------- deszcz ----------
        /// Pada na galerie i za balustrade, z wiatrem w strone kwater, wiec zacina pod okap. Smuga jest tam, gdzie wypada z zegara filmu, dlatego wszyscy widza ten sam deszcz
        public const int Rain = 1100, Splashes = 260; const float Sky = 8.1f, Edge = 20.25f, Pit = 3.2f; static readonly Vector3 Wind = V(1.3f, -9, .35f);
        public static bool Wet(LossShot s) { return s == LossShot.Walk || s == LossShot.Door; }
        /// Smuga i w tej sekundzie filmu: gorny i dolny koniec oraz jak mocno ja widac
        public static void Streak(int i, float age, out Vector3 a, out Vector3 b, out float strong)
        {
            float speed = .85f + .3f * Chance(i, 20), q = Chance(i, 21) + age * speed * -Wind.y / (Sky - Pit), n = Mathf.Floor(q); q -= n; int k = i + 1301 * ((int)n % 97);
            var top = V(16.4f + 5.1f * Chance(k, 22), Sky, -9 + 13.4f * Chance(k, 23)); var w = Wind / -Wind.y; float fall = q * (Sky - Pit), long_ = .26f + .24f * Chance(i, 24); b = top + w * fall; a = top + w * Mathf.Max(0, fall - long_);
            // na galerii konczy sie na deskach, za krawedzia leci dalej w dol
            strong = b.x > 21.95f || b.x > Edge && b.y < Deck ? 0 : .5f + .5f * Chance(i, 25);
        }
        /// Rozprysk kropli na deskach: kropelka i leci lukiem na bok (po dwie z jednego miejsca). strong = 0, gdy jej teraz nie ma
        public static void Spray(int i, float age, out Vector3 a, out Vector3 b, out float strong)
        {
            int j = i / 2; float q = Chance(j, 26) + age * (1.6f + .8f * Chance(j, 27)), n = Mathf.Floor(q), k = (q - n) / .32f; int m = j + 311 * ((int)n % 89); var p = V(Edge + 1.65f * Chance(m, 28), Deck, -7 + 11 * Chance(m, 29)); float turn = 6.28f * Chance(m, 30) + (i % 2) * 2.4f, far = .05f + .05f * Chance(m, 31); var side = V(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * far;
            strong = k < 1 ? 1 - k : 0; a = Hop(p, side, Mathf.Min(k + .22f, 1)); b = Hop(p, side, k);
        }
        static Vector3 Hop(Vector3 p, Vector3 side, float k) { return p + side * k + Vector3.up * (.22f * k * (1 - k) + .004f); }
        /// Kaluze na deskach: srodek i promien
        public static readonly Vector4[] Puddles =
        {
            new Vector4(20.75f, Deck + .004f, 1.75f, .42f), new Vector4(21.5f, Deck + .004f, .75f, .34f), new Vector4(20.95f, Deck + .004f, -.5f, .46f), new Vector4(21.62f, Deck + .004f, -1.7f, .33f), new Vector4(20.7f, Deck + .004f, -2.7f, .40f), new Vector4(21.35f, Deck + .004f, -4.1f, .5f), new Vector4(21.55f, Deck + .004f, 2.45f, .30f),
        };

        // ---------- ludzie szefa ----------
        public const int Men = 3;
        /// Kod wygladu jak w garderobie: ciemne garnitury i okulary przeciwsloneczne, chociaz jest noc
        public static readonly string[] Looks =
        {
            "Eyes_Angry,Mouth_Grumpy,Hair_Short,,Hat_FlatCap,Eyewear_Sunglasses,Top_Suit,,Bottom_TrackPants,Shoes_DressShoes,Gloves_Work,,,;1F1A18;D9A07A;0.5|Top_Suit=1E1E24,Bottom_TrackPants=1E1E24|0",
            "Eyes_Angry,Mouth_Grumpy,Hair_Balding,,,Eyewear_Sunglasses,Top_Suit,,Bottom_TrackPants,Shoes_DressShoes,Gloves_Work,,,;1F1A18;E2A27C;0.5|Top_Suit=1E1E24,Bottom_TrackPants=1E1E24|0",
            "Eyes_Angry,Mouth_Grumpy,Hair_Mullet,,,Eyewear_Sunglasses,Top_Suit,,Bottom_TrackPants,Shoes_DressShoes,Gloves_Work,,,;1F1A18;8A5A3C;0.5|Top_Suit=1E1E24,Bottom_TrackPants=1E1E24|0",
        };
        /// Drzwi sa szerokie na metr (z od 1.7 do 2.8), wiec wchodza gesiego srodkiem i dopiero w pokoju sie rozchodza. Na lewo od drzwi stoi automat (x od 24.3, z do 1.6)
        static readonly Vector2[][] way =
        {
            new[] { new Vector2(21.2f, -2.4f), new Vector2(21.35f, 1.5f), new Vector2(21.95f, 2.25f), new Vector2(23.1f, 2.25f), new Vector2(26.6f, 4.6f) },
            new[] { new Vector2(21.2f, -2.4f), new Vector2(21.35f, 1.5f), new Vector2(21.95f, 2.25f), new Vector2(23.1f, 2.25f), new Vector2(25.5f, 2.6f) },
            new[] { new Vector2(21.2f, -2.4f), new Vector2(21.35f, 1.5f), new Vector2(21.95f, 2.25f), new Vector2(23.1f, 2.25f), new Vector2(24.3f, 4.1f) },
        };
        /// Ida powoli, dlugim i ciezkim krokiem, na tych samych nogach co gracz (MinerWalk). Swing = ile zostaje z machania rekami, Twist = z bujania tulowiem na boki. Brake = czas wyhamowania
        const float Pace = .8f, Brake = .5f; public const float Stride = 1.7f, Soft = .15f, Swing = .3f, Twist = .12f;
        static float Long(Vector2[] w) { float d = 0; for (int i = 1; i < w.Length; i++) d += Vector2.Distance(w[i - 1], w[i]); return d; }
        /// Punkt sciezki; przed jej poczatkiem prosta idzie dalej wstecz
        static Vector2 Point(Vector2[] w, float d) { if (d < 0) return w[0] + (w[1] - w[0]).normalized * d; for (int i = 1; i < w.Length; i++) { float l = Vector2.Distance(w[i - 1], w[i]); if (d <= l) return Vector2.Lerp(w[i - 1], w[i], d / l); d -= l; } return w[w.Length - 1]; }
        /// Ta sama sciezka ze scietymi zakretami
        static Vector2 Along(Vector2[] w, float d) { var q = new Vector2(0, 0); for (int k = -3; k <= 3; k++) q += Point(w, d + k * .15f); return q * (1 / 7f); }
        /// Droga po t sekundach: rowny marsz, a na koncu wyhamowanie zamiast staniecia w miejscu
        static float Way(float l, float t) { float a = t - (l / Pace - Brake * .5f); return a < 0 ? Pace * t : l - Pace * Brake * .5f * Mathf.Pow(1 - Mathf.Clamp01(a / Brake), 2); }
        static readonly Vector2[] face = { new Vector2(28, 5.75f), new Vector2(29.7f, 5.7f), new Vector2(27, 5.2f) }, over = { new Vector2(27.85f, 6.05f), new Vector2(28.6f, 6.05f), new Vector2(29.4f, 6.05f) };
        static readonly float[] lane = { 21.12f, 20.74f, 21.6f }, behind = { 0, 1.1f, 1.7f }, late = { -5.75f, -4.35f, -2.95f };
        /// Galeria: gesiego zza rogu przy korytarzu, a na prostej kazdy swoim torem na kamere
        static Vector2[] Gallery(int i) { return new[] { new Vector2(12.1f, -17.3f), new Vector2(21.1f, -8.3f), new Vector2(lane[i], -4.5f), new Vector2(lane[i], 4) }; }
        public static bool Crew(LossShot s) { return s != LossShot.Sleep && s != LossShot.Helmets; }
        public static Stand Man(LossShot s, float t, int i)
        {
            var o = new Stand { turn = i * .3f };
            if (s == LossShot.Walk) { var w = Gallery(i); float d = Long(w) - 2.35f - Pace * (time[0] - t) - behind[i]; var q = Along(w, d); var h = (Along(w, d + .4f) - Along(w, d - .4f)).normalized; o.p = V(q.x, Under(q.x), q.y); o.ahead = V(h.x, 0, h.y); o.walk = true; return o; }
            if (s == LossShot.Door)
            {
                // na koncu obraca sie do lozka
                var w = way[i]; float l = Long(w), d = Way(l, t - late[i]), rest = t - late[i] - l / Pace; var q = Along(w, d); var h = (Along(w, d + .25f) - Along(w, d - .25f)).normalized; var bed = (new Vector2(28.6f, 6) - q).normalized;
                h = Vector2.Lerp(h, bed, Go(rest, -.1f, .35f)); o.p = V(q.x, Under(q.x), q.y); o.walk = rest < 0; o.ahead = V(h.x, 0, h.y); return o;
            }
            var a = s == LossShot.Face ? face[i] : over[i]; o.p = V(a.x, Floor, a.y); o.ahead = V(28.6f - a.x, 0, s == LossShot.Face ? 1.2f : 1); return o;
        }

        /// Ujecia, w ktorych ida
        public static bool Walks(LossShot s) { return s == LossShot.Walk || s == LossShot.Door; }
        /// O ile stopni w dol patrzy: w marszu spode lba
        public static float Gaze(LossShot s) { return s == LossShot.Face ? 14 : Walks(s) ? 6 : 0; }

        // ---------- spiacy ----------
        /// Koniec konczyny, dokad idzie lokiec albo kolano, kierunek palcow i grzbiet dloni. Uklad postaci: x = jej prawa, y = do glowy, z = w gore, bo lezy na plecach
        public struct Limb { public Vector3 at, bend, ahead, up; }
        /// breath: 0 = wydech, 1 = wdech. Katy w stopniach: look w prawo (do pokoju), tilt ucho do prawego barku, lift broda do piersi
        public struct Lying { public float breath, curl, look, tilt, lift; public Limb right, left, rightLeg, leftLeg; }
        /// O ile brzuch opada przy wydechu
        public const float Belly = .16f;
        static Limb Mix(Limb a, Limb b, float k) { return new Limb { at = Vector3.Lerp(a.at, b.at, k), bend = Vector3.Lerp(a.bend, b.bend, k), ahead = Vector3.Lerp(a.ahead, b.ahead, k), up = Vector3.Lerp(a.up, b.up, k) }; }
        public static Lying Sleep(LossShot s, float t)
        {
            // wdech jest krotszy niz wydech, a po nim chwila spokoju
            float age = s < LossShot.Face ? Start(s) + t : t, q = age / 3.6f; q -= Mathf.Floor(q); float up = q < .38f ? IntroPlan.Ease(q / .38f) : 1 - IntroPlan.Ease((q - .38f) / .47f), wake = s == LossShot.Face ? Go(t, Wake, Wake + .28f) : 0; up = Mathf.Lerp(up, .5f + .5f * Mathf.Sin(t * 11), wake);
            var belly = new Limb { at = V(.43f, .70f, -.09f), bend = V(1, 0, -.2f), ahead = V(.1f, -1, -.05f), up = V(.1f, 0, 1) }; var guard = new Limb { at = V(.20f, 1.16f, .47f), bend = V(1, -.6f, -.1f), ahead = V(-.15f, .9f, .35f), up = V(-.45f, .3f, -.9f) };
            return new Lying
            {
                breath = up, curl = 1.5f * up + 4 * wake, look = Mathf.Lerp(24 + 1.5f * up, 34, wake), tilt = Mathf.Lerp(9, 2, wake), lift = Mathf.Lerp(3 - 1.5f * up, 15, wake), right = Mix(belly, guard, wake),
                left = new Limb { at = V(-.19f, 1.43f, -.06f), bend = V(-1, .15f, -.05f), ahead = V(.85f, .45f, .05f), up = V(0, 0, -1) },
                rightLeg = new Limb { at = V(.20f, .125f, -.02f), bend = V(.35f, 0, 1), ahead = V(.55f, -.25f, .8f) }, leftLeg = new Limb { at = V(-.16f, .33f, -.02f), bend = V(-.45f, 0, 1), ahead = V(-.12f, -1, -.08f) },
            };
        }
        /// Do tej sekundy ujecia Face ma zamkniete oczy
        public const float Wake = 1.5f; public static bool Shut(LossShot s, float t) { return s < LossShot.Face || s == LossShot.Face && t < Wake; }
        /// Powieki: srodek nad okiem w ukladzie stojacej postaci (x w obie strony) i polosie
        public static readonly Vector3 Lid = V(.082f, 1.537f, .186f), LidSize = V(.066f, .068f, .046f);

        // ---------- miny ----------
        /// Spiacy: spokojny, a po otwarciu oczu najpierw nie rozumie, potem juz tak
        public static FaceMood Mood(LossShot s, float t) { return s != LossShot.Face || t < Wake ? FaceMood.Calm : t < Wake + .45f ? FaceMood.Scared : FaceMood.Terror; }
        /// Ludzie szefa: pierwszy jest zly, trzeciego to bawi, a srodkowy, ten z pistoletem, robi swoje
        public static FaceMood MenMood(LossShot s, float t, int i) { return i == 0 ? FaceMood.Strain : i == 2 ? s == LossShot.Walk ? FaceMood.Calm : FaceMood.Happy : s == LossShot.Gun ? FaceMood.Strain : FaceMood.Calm; }
        /// Kto mowi "Shh. Don't get up."
        public const int Speaker = 1;

        // ---------- swiatlo i czern ----------
        static readonly Color Warm = new Color(1, .72f, .42f), Cold = new Color(.45f, .80f, .95f), Day = new Color(1, .81f, .64f);
        static Bulb Lamp(LossShot s, float x, float y, float z, Color c, float i, float range) { return new Bulb { shot = s, p = V(x, y, z), c = c, i = i, range = range }; }
        public static readonly Bulb[] Lamps =
        {
            Lamp(LossShot.Walk, 21, 7, -8.5f, Warm, 20, 16), Lamp(LossShot.Walk, 20.9f, 5.3f, 4.2f, Cold, 1, 7),
            Lamp(LossShot.Sleep, 23.2f, 6.5f, 2.2f, Warm, 5.6f, 14), Lamp(LossShot.Sleep, 28, 7.3f, 4, Cold, 1.9f, 9),
            Lamp(LossShot.Door, 20.9f, 6.4f, 2, Warm, 26, 16), Lamp(LossShot.Door, 28.5f, 7.3f, 5, Cold, .9f, 9), Lamp(LossShot.Door, 27, 6.4f, 3.4f, Cold, .3f, 6),
            Lamp(LossShot.Face, 28.6f, 6.9f, 4.9f, Warm, 1.9f, 8), Lamp(LossShot.Face, 29.6f, 5.9f, 6.2f, Cold, .55f, 5),
            Lamp(LossShot.Gun, 28.6f, 7.4f, 4.6f, Warm, 2.5f, 8), Lamp(LossShot.Gun, 28.6f, 5.2f, 7.4f, Cold, .45f, 4),
            Lamp(LossShot.Helmets, 27, 6.7f, 4, Day, 8, 12), Lamp(LossShot.Helmets, 28.8f, 6.6f, 5.2f, Day, 1.9f, 7),
            Lamp(LossShot.Gun, 28.6f, 5.35f, 6.95f, new Color(1, .78f, .45f), 9, 7),
        };
        /// Cien przechodzi po lozku, zanim widac, kto wszedl
        public static float Shade(LossShot s, float t, int lamp) { if (s == LossShot.Sleep && lamp == 2) return 1 - .85f * Go(t, 5.2f, 6.2f); if (s == LossShot.Face && lamp == 7) return 1 - .6f * Go(t, .4f, 1.3f); if (lamp == Bang) return Flash(s, t); return 1; }
        /// Lampa, ktora swieci tylko w chwili strzalu
        const int Bang = 13;
        /// Pokoj jest ciemny az do rana
        public static bool Night(LossShot s) { return s != LossShot.Helmets; }
        /// 0 = widac, 1 = czern. Drugi strzal gasi obraz i juz nie jest jasno az do rana
        public static float Dark(LossShot s, float t)
        {
            if (s == LossShot.Walk) return 1 - Mathf.Clamp01(t / .9f); if (s == LossShot.Gun) return t > Shot2 + .10f ? 1 : .5f * Go(t, Shot1 + .15f, Shot2) * (1 - Flash(s, t)); if (s == LossShot.Helmets) return Mathf.Max(1 - Mathf.Clamp01((t - 1) / .5f), Mathf.Clamp01((t - Length(s) + .6f) / .5f)); return 0;
        }

        // ---------- lektor, efekty, napis koncowy ----------
        public struct Cue { public string clip, text; public LossShot shot; public float at, length; }
        static Cue Say(string clip, LossShot shot, float at, float length, string text) { return new Cue { clip = clip, shot = shot, at = at, length = length, text = text }; }
        /// Zmiana nagrania = nowa dlugosc
        public static readonly Cue[] Voice =
        {
            Say("1_unpaid", LossShot.Walk, 1.1f, 3.76f, "Night three. The quota was not paid."),
            Say("2_contract", LossShot.Sleep, .5f, 4.8f, "There was a line about this in the contract. You signed it without reading a word."),
            Say("3_shh", LossShot.Face, 1.5f, 2.16f, "\"Shh. Don't get up.\""),
            Say("4_beds", LossShot.Helmets, 1.5f, 4.56f, "And so the beds were free again. So were the helmets."),
            Say("5_over", LossShot.Helmets, 7.5f, 4.48f, "Game over. The good news? The mine is hiring again."),
        };
        static readonly Cue Alone = Say("4_bed", LossShot.Helmets, 1.5f, 3.75f, "And so the bed was free again. So was the helmet.");
        /// Kwestie dla tylu graczy: jeden gornik to jedno lozko i jeden kask
        public static Cue[] Lines(int crew) { var a = (Cue[])Voice.Clone(); if (crew == 1) a[3] = Alone; return a; }
        public struct Hit { public string clip; public LossShot shot; public float at, loud; }
        static Hit On(LossShot shot, float at, string clip, float loud) { return new Hit { clip = clip, shot = shot, at = at, loud = loud }; }
        /// Prawdziwe nagrania. gun_*, boot* i over leza w CaveTest/Loss, reszta to pliki z intro (CaveTest/Intro/fx_*)
        public static string File(string clip) { return (clip.StartsWith("gun_") || clip.StartsWith("boot") || clip == "over" ? "Loss/fx_" : "Intro/fx_") + clip; }
        public static readonly Hit[] Sounds =
        {
            On(LossShot.Sleep, .35f, "boots_wall", .75f), On(LossShot.Sleep, 4.6f, "groan", .16f),
            On(LossShot.Door, 2.1f, "chair", .34f), On(LossShot.Face, 1.45f, "boss", .50f), On(LossShot.Gun, .15f, "rustle", .45f), On(LossShot.Gun, Cock, "gun_cock", .80f), On(LossShot.Gun, Shot1, "gun_shot1", 1), On(LossShot.Gun, Shot2, "gun_shot2", 1),
            On(LossShot.Helmets, .95f, "hall", .60f), On(LossShot.Helmets, Stamp, "stamp", .55f), On(LossShot.Helmets, Stamp + .15f, "over", .8f),
        };
        /// Tlo w petli: zegar w kwaterze i cisza nocy
        public static float Clock(LossShot s, float t) { return s == LossShot.Walk ? 0 : s == LossShot.Gun ? (t < Shot1 ? .85f : 0) : s == LossShot.Helmets ? 0 : .85f; }
        public static float Hum(LossShot s, float t) { return s == LossShot.Gun && t > Shot1 || s == LossShot.Helmets && t < 1 ? 0 : .22f; }
        /// Deszcz na zewnatrz i ten sam deszcz slyszany przez sciane. Rano juz nie pada
        public static float Pour(LossShot s, float t) { return s == LossShot.Walk ? .38f : s == LossShot.Door ? .10f : 0; }
        public static float Patter(LossShot s, float t) { return s == LossShot.Walk || s == LossShot.Helmets || s == LossShot.Gun && t > Shot1 ? 0 : .26f; }
        /// Buty na galerii i w pokoju: nagran jest tyle, a najglosniej idzie ten na przedzie
        public const int Boots = 5; public static float Step(int i, float far) { return 1.1f * Mathf.Clamp(1 - far / 17, .1f, 1) * (i == 0 ? 1 : .3f); }
        /// GAME OVER przybija sie jak pieczatka na umowie, gdy lektor skonczy zdanie o kaskach. Potem ciche pianino (over) i ostatnie zdanie
        public const float Stamp = 6.4f;
    }
}
