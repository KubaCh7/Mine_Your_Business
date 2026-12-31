using MineYourBusiness.Player;
using UnityEngine;

namespace CaveTest
{
    /// Ujecia intro po kolei. Kartki (Letter, Contract) gracz moze przewinac klawiszem E.
    public enum Shot { Home, Door, Read, Letter, Dark, Office, Boss, Nod, Contract, Order, Leave, Ride, Eyes }

    /// Scenariusz intro: czasy, kamery, pozy i kwestie. Same liczby, bez obiektow Unity, wiec kadry mozna podejrzec poza silnikiem.
    /// Uklad: mieszkanie i pokoj pracodawcy maja zero na podlodze (jak IntroSet i BossPlan), a ujecia Ride i Eyes sa liczone od platformy windy.
    public static class IntroPlan
    {
        public struct View { public Vector3 p, at; public float fov; }
        /// Poza w ukladzie postaci: x = jej prawa strona, y = gora, z = przod. arms = ile rece sluchaja celow (0 = animacja)
        public struct Pose { public bool sit; public Vector3 hips, right, left, palmR, palmL; public float lean, yaw, pitch, arms; }
        /// Kartka, koperta albo szklanka: miejsce, gdzie patrzy gora modelu i gdzie jego przod (z)
        public struct Thing { public Vector3 p, up, ahead; public bool on; }

        static readonly float[] time = { 7.5f, 3.2f, 3.6f, 16, 4.6f, 4.2f, 3.6f, 3.4f, 7.5f, 3.2f, 3.4f, 5.2f, 60 };
        public static float Length(Shot s) { return time[(int)s]; }
        public static bool Paper(Shot s) { return s == Shot.Letter || s == Shot.Contract; }
        public static bool AtHome(Shot s) { return s <= Shot.Dark; }
        public static bool InOffice(Shot s) { return s > Shot.Dark && s <= Shot.Order; }

        /// Krzeslo Janusza, drzwi i sterta listow w mieszkaniu (te same liczby sa w intro_modele.py)
        public static readonly Vector3 Seat = new Vector3(.60f, 0, .70f), Slot = new Vector3(2.03f, .98f, -.55f), Pile = new Vector3(1.70f, .095f, -.55f), Glass = new Vector3(.71f, .664f, .12f);

        public static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }
        static float Go(float t, float from, float to) { return Ease((t - from) / (to - from)); }
        static Vector3 V(float x, float y, float z) { return new Vector3(x, y, z); }
        static View Move(Vector3 p0, Vector3 p1, Vector3 a0, Vector3 a1, float f0, float f1, float k) { return new View { p = Vector3.Lerp(p0, p1, k), at = Vector3.Lerp(a0, a1, k), fov = Mathf.Lerp(f0, f1, k) }; }

        // ---------- kamera ----------
        /// t = sekundy od poczatku ujecia, up = jak wysoko nad pokojem jest platforma windy
        public static View Camera(Shot s, float t, float up = 0)
        {
            float k = t / Length(s);
            switch (s)
            {
                // z miasta, tylem przez okno, az widac caly pokoj
                case Shot.Home: { float q = Go(t, .6f, 6.6f); return Move(V(-.62f, 1.62f, 4.2f), V(-.72f, 1.50f, -2.55f), V(-.2f, .9f, 24), V(.28f, 1.02f, .55f), 58, 50, q); }
                case Shot.Door: return Move(V(.35f, .80f, -1.35f), V(.50f, .72f, -1.25f), V(1.98f, .72f, -.55f), V(1.86f, .34f, -.55f), 42, 42, Go(t, .8f, 2.6f));
                case Shot.Read: case Shot.Letter: return Move(V(-.18f, 1.30f, -.72f), V(.02f, 1.30f, -.55f), V(.58f, .98f, .62f), V(.58f, 1.00f, .62f), 44, 40, Ease(k));
                case Shot.Dark: return Move(V(.98f, 1.10f, -.62f), V(.90f, 1.12f, -.50f), V(.58f, 1.06f, .62f), V(.58f, 1.08f, .62f), 42, 38, Ease(k));
                case Shot.Office: return Move(V(1.55f, 1.55f, 19.6f), V(1.15f, 1.75f, 20.9f), V(-.25f, 2.7f, 32), V(-.25f, 3.0f, 32), 46, 44, Ease(k));
                case Shot.Boss: return Move(V(-1.25f, 3.55f, 29.2f), V(-1.0f, 3.65f, 29.7f), V(.05f, 4.45f, 33.9f), V(.05f, 4.5f, 33.9f), 40, 38, Ease(k));
                case Shot.Nod: case Shot.Contract: return Move(V(1.95f, 5.0f, 32.6f), V(1.7f, 4.8f, 31.8f), V(0, .95f, 24), V(0, 1.0f, 24), 34, 30, Ease(k));
                case Shot.Order: return Move(V(.9f, 3.0f, 28.0f), V(.8f, 3.1f, 28.4f), V(.1f, 4.35f, 33.9f), V(.1f, 4.5f, 33.9f), 42, 42, Ease(k));
                // zuraw: kamera wznosi sie obok platformy, troche wolniej od niej, ale zawsze patrzy ponad barierka
                case Shot.Leave: return new View { p = V(-2.3f, 2.6f + up * .92f, 8.6f), at = V(0, 1.15f + up * .97f, 0), fov = 36 };
                case Shot.Ride: { float a = Mathf.Lerp(-150, -62, k) * Mathf.Deg2Rad; return new View { p = V(Mathf.Cos(a) * 2.7f, Mathf.Lerp(1.0f, 1.75f, k), Mathf.Sin(a) * 2.7f), at = V(0, 1.25f, 0), fov = 50 }; }
                default: return new View { p = V(0, 1.62f, 0), at = V(-1, 1.62f, 0), fov = 75 };
            }
        }
        /// Ostatnie ujecie: zza plecow do oczu gracza. 1 = kamera jest juz w glowie
        public const float IntoEyes = 2.4f; public static readonly Vector3 Behind = new Vector3(1.75f, 2.05f, -.55f);

        // ---------- Janusz w mieszkaniu ----------
        /// Szklanka: na stole, przy ustach i znowu na stole
        public static Thing Tea(Shot s, float t)
        {
            float k = s == Shot.Home ? Go(t, 3.6f, 4.5f) - Go(t, 5.7f, 6.6f) : 0; var p = Vector3.Lerp(Glass, Seat + V(.0f, 1.115f, -.37f), k); p.y += .05f * Mathf.Sin(k * Mathf.PI); float tip = k * k * .75f;
            return new Thing { on = true, p = p, up = V(0, Mathf.Cos(tip), Mathf.Sin(tip)), ahead = V(0, -Mathf.Sin(tip), Mathf.Cos(tip)) };
        }
        /// List w rekach; w ujeciu Dark opada na stol
        public static Thing List(Shot s, float t)
        {
            float k = s == Shot.Dark ? Go(t, .2f, 1.3f) : 0, a = Mathf.Lerp(62, 14, k) * Mathf.Deg2Rad; return new Thing { on = s >= Shot.Read && s <= Shot.Dark, p = Seat + Vector3.Lerp(V(0, .80f, -.44f), V(0, .700f, -.40f), k), up = V(0, Mathf.Cos(a), Mathf.Sin(a)), ahead = V(0, Mathf.Sin(a), -Mathf.Cos(a)) };
        }
        /// Koperta: wsuwa sie przez szpare, spada i kladzie sie na stercie. ahead = krotszy bok
        public static Thing Mail(Shot s, float t)
        {
            float push = Go(t, .75f, 1.25f), fall = Mathf.Clamp01((t - 1.35f) / .55f); var from = Slot + V(Mathf.Lerp(.16f, -.17f, push), 0, 0); var p = Vector3.Lerp(from, Pile, fall); p.y = Mathf.Lerp(from.y, Pile.y, fall * fall); p.x -= .12f * Mathf.Sin(fall * Mathf.PI); float a = Mathf.Sin(fall * Mathf.PI) * .9f + fall * .06f, turn = fall * .55f;
            return new Thing { on = s == Shot.Door && t > .7f, p = p, up = V(Mathf.Sin(a), Mathf.Cos(a), 0), ahead = V(Mathf.Cos(a) * Mathf.Cos(turn), -Mathf.Sin(a) * Mathf.Cos(turn), Mathf.Sin(turn)) };
        }
        /// Klapka na listy, w stopniach
        public static float Flap(float t) { float shut = Mathf.Clamp01((t - 1.3f) / .12f), back = t > 1.42f ? Mathf.Sin((t - 1.42f) * 26) * 14 * Mathf.Exp(-(t - 1.42f) * 6) : 0; return 74 * Go(t, .55f, .8f) * (1 - shut) + Mathf.Abs(back); }
        /// Zarowka gasnie w ujeciu Dark: dwa mrugniecia i ciemno
        public const float Out = 1.9f; public static bool Lit(Shot s, float t) { return s < Shot.Dark || s == Shot.Dark && t < Out && !(t > 1.45f && t < 1.53f) && !(t > 1.66f && t < 1.76f); }

        static Vector3 ToSeat(Vector3 world) { var d = world - Seat; return V(-d.x, d.y, -d.z); }
        /// Siedzacy Janusz: lewa reka pilnuje szklanki, prawa podpiera policzek, a potem obie trzymaja list
        public static Pose Sit(Shot s, float t)
        {
            var o = new Pose { sit = true, hips = V(0, .475f, .02f + Mathf.Sin(t * 1.7f) * .002f), lean = 12 + Mathf.Sin(t * 1.7f) * .8f, arms = 1 };
            if (s <= Shot.Door)
            {
                var g = ToSeat(Tea(s, t).p); float sip = Mathf.Clamp01((g.y - Glass.y) / .4f), look = s == Shot.Door ? 1 : 0; o.left = g + V(-.075f - .12f * (1 - sip), .035f - .02f * (1 - sip), -.075f); o.palmL = V(.55f, .05f, .8f); o.right = V(.235f, 1.015f, .30f); o.palmR = V(-.25f, .95f, -.1f); o.lean += 5; o.pitch = 14 - 20 * sip; o.yaw = -6 + 60 * look; return o;
            }
            var l = List(s, t); var c = ToSeat(l.p); var up = V(-l.ahead.x, l.ahead.y, -l.ahead.z); float shake = s == Shot.Dark ? Mathf.Sin((t - 2.6f) * 5.2f) * 13 * Go(t, 2.5f, 2.9f) * (1 - Go(t, 3.9f, 4.4f)) : 0, gaze = s == Shot.Dark ? Go(t, 1.4f, 2.2f) : 0;
            o.right = c + up * .10f + V(.155f, -.015f, -.045f); o.left = c + up * .10f + V(-.155f, -.015f, -.045f); o.palmR = V(-.45f, .35f, .8f); o.palmL = V(.45f, .35f, .8f); o.pitch = Mathf.Lerp(20, s == Shot.Dark ? Mathf.Lerp(26, -16, gaze) + Go(t, 2.3f, 2.8f) * 24 : 20, 1); o.yaw = (s == Shot.Dark ? 0 : Mathf.Sin(t * 2.3f) * 5) + shake; return o;
        }

        // ---------- Janusz w pokoju pracodawcy i na windzie ----------
        /// Stoi skromnie, z rekami zlozonymi na brzuchu
        public static Pose Stand(Shot s, float t)
        {
            var o = new Pose { arms = 1, lean = 3, right = V(.09f, .90f, .395f), left = V(-.09f, .89f, .405f), palmR = V(-.9f, -.05f, .25f), palmL = V(.9f, -.05f, .25f), pitch = -14 }; if (s == Shot.Nod || s == Shot.Contract) o.pitch = -12 + 17 * Mathf.Abs(Mathf.Sin((t - 1.7f) * 4.5f)) * Go(t, 1.6f, 1.8f) * (1 - Go(t, 2.9f, 3.2f)); if (s >= Shot.Leave) { o.arms = 0; o.lean = 0; o.pitch = -6 - 16 * (s == Shot.Leave ? Go(t, .5f, 1.6f) : 1); o.yaw = s == Shot.Ride ? Mathf.Sin(t * .9f) * 22 : 0; } return o;
        }
        /// Pracodawca pokazuje palcem w gore: tam jest praca
        public static Pose Point(float t) { float k = Go(t, .7f, 1.15f), jab = Mathf.Sin(Mathf.Clamp01((t - 1.3f) / .7f) * Mathf.PI * 4) * .035f; return new Pose { arms = k, right = V(.42f, 1.50f + jab, .20f), left = Vector3.zero, palmR = V(.08f, 1, .05f) }; }

        // ---------- miny ----------
        /// Mina gornika. Te same miny, ktore gracze maja w grze (FaceMoods)
        public static FaceMood Mood(Shot s, float t)
        {
            switch (s)
            {
                // zmeczony po pracy, lyk herbaty i od razu lepiej
                case Shot.Home: return t < 4.2f ? FaceMood.Tired : t < 5.9f ? FaceMood.Drinking : FaceMood.Happy;
                case Shot.Door: return FaceMood.Calm;
                case Shot.Read: return t < 1.1f ? FaceMood.Calm : t < 2.4f ? FaceMood.Scared : FaceMood.Terror;
                // za kartka: dlug, a potem ogloszenie o pracy
                case Shot.Letter: return t < 9.35f ? FaceMood.Scared : t < 14 ? FaceMood.Happy : FaceMood.Scared;
                case Shot.Dark: return t < 1.45f ? FaceMood.Sad : t < 2.4f ? FaceMood.Terror : FaceMood.Sad;
                case Shot.Office: case Shot.Boss: return FaceMood.Scared;
                // przytakuje z wymuszonym usmiechem
                case Shot.Nod: return t < 1.5f ? FaceMood.Scared : FaceMood.Happy;
                case Shot.Contract: return t < 3.4f ? FaceMood.Happy : t < 5.7f ? FaceMood.Strain : FaceMood.Terror;
                case Shot.Order: return FaceMood.Scared;
                case Shot.Leave: return t < 1.8f ? FaceMood.Sad : FaceMood.Calm;
                case Shot.Ride: return t < 1.9f ? FaceMood.Happy : t < 3.7f ? FaceMood.Scared : FaceMood.Terror;
                default: return FaceMood.Calm;
            }
        }
        /// Mina pracodawcy: zly, a po "Good enough" zadowolony
        public static FaceMood BossMood(Shot s, float t) { return s == Shot.Boss && t > 1.9f || s == Shot.Contract ? FaceMood.Happy : FaceMood.Strain; }
        /// Czy to zdanie mowi pracodawca. Jego kwestie sa w cudzyslowie, wiec wtedy rusza ustami
        public static bool BossSays(Cue c) { return c.text[0].StartsWith("\""); }

        // ---------- lektor ----------
        /// Jedno nagranie lektora (Resources/CaveTest/Intro/clip). Rusza w ujeciu shot po at sekundach i moze przejsc na nastepne ujecie. length = dlugosc nagrania,
        /// text i from = napisy pod obrazem i sekundy nagrania, od ktorych je widac
        public struct Cue { public string clip; public Shot shot; public float at, length; public string[] text; public float[] from; }
        static Cue Say(string clip, Shot shot, float at, float length, string[] text, params float[] from) { return new Cue { clip = clip, shot = shot, at = at, length = length, text = text, from = from }; }
        /// W kolejnosci filmu. Zmiana nagrania = nowa dlugosc i nowe sekundy napisow
        public static readonly Cue[] Voice =
        {
            Say("01_home", Shot.Home, 1, 6.08f, new[] { "Debt Hole City, level 7. This is you.", "Rent day was three weeks ago." }, 0, 4.2f),
            Say("02_mail", Shot.Door, .3f, 3.68f, new[] { "Then came the mail.", "It was not a love letter." }, 0, 1.8f),
            Say("03_debt", Shot.Letter, .5f, 8.08f, new[] { "Your landlord wanted 490 dollars. You had one cent.", "The power would go off at eight.", "It was now eight." }, 0, 4.85f, 6.82f),
            Say("04_hiring", Shot.Letter, 9.35f, 6.08f, new[] { "The good news: the mine was hiring. No experience needed.", "That should have worried you." }, 0, 4.7f),
            Say("05_dark", Shot.Dark, 2.2f, 1.68f, new[] { "Right on time." }, .4f),
            Say("06_rent", Shot.Office, 1, 2.8f, new[] { "\"You. You owe me rent.\"" }, 0),
            Say("07_mine", Shot.Boss, .05f, 3.6f, new[] { "\"Lucky for you, I also own a mine.\"" }, 0),
            Say("08_pickaxe", Shot.Nod, .1f, 1.84f, new[] { "\"Can you lift a pickaxe?\"" }, 0),
            Say("09_enough", Shot.Nod, 2, 1.52f, new[] { "\"Good enough.\"" }, 0),
            Say("10_contract", Shot.Contract, .6f, 6, new[] { "One cent a day. After rent, nothing.", "You signed it without reading a word." }, 0, 3.9f),
            Say("11_lift", Shot.Order, .05f, 3.36f, new[] { "\"The lift is behind you. Up. Now.\"" }, 0),
            Say("12_miner", Shot.Leave, .5f, 4.56f, new[] { "And so, miner number 4813 went up to work." }, 0),
            Say("13_nobody", Shot.Ride, 1.9f, 4.24f, new[] { "Nobody mentioned what happened to the first 4812." }, 0),
        };
        /// Napis pod obrazem w sekundzie t nagrania. Pusty = lektor milczy
        public static string Line(Cue c, float t) { string s = ""; if (t < c.length) for (int i = 0; i < c.text.Length; i++) if (t >= c.from[i]) s = c.text[i]; return s; }
    }
}
