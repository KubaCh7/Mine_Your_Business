using MineYourBusiness.Player;
using UnityEngine;

namespace CaveTest
{
    /// Ujecia filmu po pierwszej normie po kolei
    public enum PaidShot { Pile, Smell, Alive, Sleep, Double, Shop, Workshop }

    /// Scenariusz filmu po pierwszej splaconej normie: w nocy pracodawca liczy pieniadze, wacha je, dziwi sie, ze ekipa jeszcze zyje, i podwaja norme. Na koniec lektor pokazuje, gdzie mozna wydac reszte: sklep i warsztat. Same liczby, bez obiektow Unity, wiec kadry mozna podejrzec poza silnikiem.
    /// Uklad: ujecia u pracodawcy maja zero na podlodze jego pokoju (jak BossPlan), ujecie Sleep jest w lobby (jak LossPlan). Poza pracodawcy jest w jego wlasnym ukladzie, a on jest BossSize razy wiekszy od gornika.
    public static class PaidPlan
    {
        /// Czern na poczatku: w tym czasie powstaja aktorzy i budzi sie pokoj pracodawcy
        public const float Lead = 2;
        static readonly float[] time = { 6.4f, 6.2f, 4.6f, 5.4f, 7.4f, 4.5f, 5.5f };
        public static float Length(PaidShot s) { return time[(int)s]; }
        /// Dlugosc calosci. Tyle trzyma ekipe host (DaySettings.paidSeconds)
        public const float Seconds = 42;
        /// Ktore ujecie trwa w tej sekundzie filmu i ile juz trwa. false = koniec
        public static bool At(float age, out PaidShot s, out float t)
        {
            t = age - Lead; s = PaidShot.Pile; if (t < 0) { t = 0; return true; }
            for (int i = 0; i < time.Length; i++) { s = (PaidShot)i; if (t < time[i]) return true; t -= time[i]; }
            t = time[time.Length - 1]; return false;
        }
        /// Sekunda filmu, w ktorej zaczyna sie ujecie
        public static float Start(PaidShot s) { float t = Lead; for (int i = 0; i < (int)s; i++) t += time[i]; return t; }
        public static bool InOffice(PaidShot s) { return s != PaidShot.Sleep && s < PaidShot.Shop; }
        /// Ostatnie ujecia sa w zwyklym lobby: jego lampy i powietrze, bez aktorow
        public static bool InLobby(PaidShot s) { return s >= PaidShot.Shop; }

        static float Go(float t, float from, float to) { return IntroPlan.Ease((t - from) / (to - from)); }
        static Vector3 V(float x, float y, float z) { return new Vector3(x, y, z); }
        static IntroPlan.View Move(Vector3 p0, Vector3 p1, Vector3 a0, Vector3 a1, float f0, float f1, float k) { return new IntroPlan.View { p = Vector3.Lerp(p0, p1, k), at = Vector3.Lerp(a0, a1, k), fov = Mathf.Lerp(f0, f1, k) }; }

        // ---------- kamera i czern ----------
        public static IntroPlan.View Camera(PaidShot s, float t)
        {
            float k = IntroPlan.Ease(t / Length(s));
            switch (s)
            {
                // znad lady: wielkie biurko, wielki czlowiek i dwa male stosiki
                case PaidShot.Pile: return Move(V(1.9f, 4.3f, 28.7f), V(.95f, 4.0f, 30.0f), V(-.15f, 3.9f, 33.6f), V(-.15f, 3.95f, 33.4f), 44, 40, k);
                case PaidShot.Smell: return Move(V(-1.25f, 4.45f, 31.2f), V(-1.0f, 4.45f, 31.55f), V(.05f, 4.1f, 33.5f), V(.05f, 4.3f, 33.5f), 42, 38, k);
                case PaidShot.Alive: return Move(V(.25f, 3.95f, 30.4f), V(.15f, 4.05f, 31.2f), V(0, 4.35f, 33.8f), V(0, 4.4f, 33.8f), 36, 32, k);
                case PaidShot.Sleep: return LossPlan.Camera(LossShot.Sleep, t);
                // wzdluz polek, z bliska, zeby bylo widac towar, i do sprzedawcy
                case PaidShot.Shop: return Before(21.85f, 21.85f, 45, V(-2.3f, 1.66f, -.95f), V(-.85f, 1.75f, -2.6f), V(-2.05f, 1.22f, 1.2f), V(.05f, 1.42f, .8f), 50, 58, k);
                // od ikonek STAMINA i SECOND WIND do calej tablicy i mechanika
                case PaidShot.Workshop: return Before(4.8f, 29.24f, 0, V(-1.35f, 1.58f, -1.4f), V(-.95f, 1.7f, -2.5f), V(-1.35f, 1.42f, .3f), V(.1f, 1.4f, .2f), 52, 64, k);
                default: return Move(V(.9f, 3.3f, 28.6f), V(.75f, 3.4f, 29.1f), V(.1f, 4.3f, 33.9f), V(.1f, 4.4f, 33.9f), 42, 42, k);
            }
        }
        /// Widok na miejsce w lobby (Lobby.Kept): x = w prawo, patrzac na nie, z = w glab
        static IntroPlan.View Before(float x, float z, float yaw, Vector3 p0, Vector3 p1, Vector3 a0, Vector3 a1, float f0, float f1, float k)
        {
            float a = yaw * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a); var v = Move(p0, p1, a0, a1, f0, f1, k); v.p = V(x + v.p.x * c + v.p.z * s, v.p.y, z + v.p.z * c - v.p.x * s); v.at = V(x + v.at.x * c + v.at.z * s, v.at.y, z + v.at.z * c - v.at.x * s); return v;
        }
        /// 0 = widac, 1 = czern. Przed zmiana miejsca i zaraz po niej jest ciemno: pokoj pracodawcy budzi sie dopiero, gdy kamera w nim stoi
        public static float Dark(PaidShot s, float t)
        {
            float left = Length(s) - t; if (s == PaidShot.Pile) return 1 - Mathf.Clamp01((t - .2f) / .9f); if (s == PaidShot.Alive) return 1 - Mathf.Clamp01((left - .05f) / .35f);
            if (s == PaidShot.Sleep) return 1 - Mathf.Min(Mathf.Clamp01((t - .1f) / .4f), Mathf.Clamp01((left - .05f) / .4f)); if (s == PaidShot.Double) return 1 - Mathf.Min(Mathf.Clamp01((t - .2f) / .3f), Mathf.Clamp01((left - .1f) / .5f)); if (s == PaidShot.Shop) return 1 - Mathf.Clamp01((t - .2f) / .3f); if (s == PaidShot.Workshop) return 1 - Mathf.Clamp01((left - .1f) / .7f); return 0;
        }

        // ---------- pieniadze ----------
        public const float BossSize = 1.9f;
        /// Stos to tyle paczek po 100 $, kazda z papierowa opaska. W filmie sa wieksze niz w grze, bo ich wlasciciel tez jest wiekszy
        public const int Bundles = 5; public const float CashSize = 1.5f; const float Wide = .32f, Deep = .15f, Thick = .034f;
        static readonly Color Note = new Color(.36f, .56f, .34f), Ink = new Color(.13f, .27f, .15f), Band = new Color(.93f, .86f, .66f);
        /// Stos z klockow, zero = srodek
        public static readonly LossPlan.Block[] Cash = Pack();
        static LossPlan.Block[] Pack()
        {
            var l = new LossPlan.Block[Bundles * 6]; int n = 0; for (int i = 0; i < Bundles; i++)
            {
                float y = (i - (Bundles - 1) / 2f) * Thick, x = .010f * (LossPlan.Chance(i, 50) - .5f), z = .012f * (LossPlan.Chance(i, 51) - .5f), h = Thick - .003f; l[n++] = Bit(x, y, z, Wide, h, Deep, Note); l[n++] = Bit(x, y, z, Wide * .17f, h + .004f, Deep + .004f, Band);
                foreach (float s in new[] { -1f, 1f }) { l[n++] = Bit(x + s * Wide * .29f, y, z, Wide * .33f, h + .002f, Deep * .8f, Ink); l[n++] = Bit(x + s * Wide * .29f, y, z, Wide * .28f, h + .003f, Deep * .66f, Note); }
            }
            return l;
        }
        static LossPlan.Block Bit(float x, float y, float z, float w, float h, float l, Color c) { return new LossPlan.Block { p = V(x, y, z), size = V(w, h, l), c = c }; }
        /// Drugi stos lezy na biurku, na wysokosci jego blatu
        public static readonly Vector3 Rest = V(-.75f, BossPlan.Dais + 1.07f + Bundles * Thick * CashSize / 2, 32.2f);
        /// 1 = stos przy nosie
        static float Nose(PaidShot s, float t) { return s == PaidShot.Smell ? Go(t, 2.9f, 3.5f) - Go(t, 5.3f, 5.9f) : 0; }
        /// 1 = prawa reka puscila stos i pokazuje palcem w gore: wiecej
        static float Up(PaidShot s, float t) { return s == PaidShot.Double ? Go(t, .35f, .85f) : 0; }
        /// Stos w rekach w ukladzie pracodawcy. Jest troche pochylony do niego
        public static Vector3 Held(PaidShot s, float t) { var p = Vector3.Lerp(V(0, 1.02f, .43f), V(0, 1.37f, .37f), Nose(s, t)); return Vector3.Lerp(p, V(-.14f, 1.04f, .42f), Up(s, t)) + V(0, .006f * Mathf.Sin(t * 1.9f), 0); }
        public static float Tilt(PaidShot s, float t) { return Mathf.Lerp(-24, -8, Nose(s, t)); }

        // ---------- pracodawca ----------
        /// Trzyma stos z obu stron i kciukiem prawej reki przelicza banknoty
        public static IntroPlan.Pose Boss(PaidShot s, float t)
        {
            float nose = Nose(s, t), up = Up(s, t), sniff = nose * .5f * (1 + Mathf.Sin((t - 3.5f) * 4.2f)), half = Wide * CashSize / BossSize / 2; bool counts = s == PaidShot.Pile || s == PaidShot.Smell && t < 2.75f; float flick = counts ? Mathf.Max(0, Mathf.Sin(t * 15)) * .035f : 0;
            var c = Held(s, t); var right = c + V(half + .06f, -.03f + flick, -.12f); var left = c + V(-half - .06f, -.03f, -.12f); var point = V(.42f, 1.50f + .035f * Mathf.Sin(Mathf.Clamp01((t - 1) / .7f) * Mathf.PI * 4), .20f); var o = new IntroPlan.Pose { arms = 1, lean = 5 - 5 * sniff, left = left, palmL = V(.55f, .25f, .8f) };
            o.right = Vector3.Lerp(right, point, up); o.palmR = Vector3.Lerp(V(-.55f, .25f, .8f), V(.08f, 1, .05f), up).normalized;
            // patrzy na pieniadze, a przy wachaniu zamyka sie w sobie; w Alive i Double podnosi wzrok
            o.pitch = s == PaidShot.Alive ? 24 * (1 - Go(t, .2f, .9f)) : s == PaidShot.Double ? 0 : Mathf.Lerp(24, 4 - 9 * sniff, nose); return o;
        }
        /// Od kiedy patrzy w kamere, a nie na pieniadze (BossRoom.Stare)
        public static bool Stares(PaidShot s, float t) { return s == PaidShot.Double || s == PaidShot.Alive && t > .2f; }
        public static FaceMood Mood(PaidShot s, float t)
        {
            if (s == PaidShot.Pile) return FaceMood.Strain; if (s == PaidShot.Smell) return t < 3.3f ? FaceMood.Strain : FaceMood.Happy; if (s == PaidShot.Alive) return t < 1.5f ? FaceMood.Calm : FaceMood.Scared; return s == PaidShot.Double && t > 1.7f ? FaceMood.Happy : FaceMood.Strain;
        }

        // ---------- lektor, efekty, napis ----------
        static Cue Say(string clip, PaidShot shot, float at, float length, string text) { return new Cue { clip = clip, shot = shot, at = at, length = length, text = text }; }
        public struct Cue { public string clip, text; public PaidShot shot; public float at, length; }
        /// Zmiana nagrania = nowa dlugosc
        public static readonly Cue[] Voice =
        {
            Say("13_first", PaidShot.Pile, 1.3f, 4.19f, "Night three. The first quota was paid. All of it."),
            Say("14_twice", PaidShot.Smell, .5f, 4.55f, "The boss counted the money twice. Then he smelled it, to be sure."),
            Say("15_alive", PaidShot.Alive, .6f, 3.51f, "\"Huh. They are still alive.\""),
            Say("16_slept", PaidShot.Sleep, .6f, 3.99f, "You slept well that night. You thought the hard part was over."),
            Say("17_double", PaidShot.Double, .7f, .96f, "\"Double it.\""),
            Say("18_over", PaidShot.Double, 4.5f, 1.51f, "It was not over."),
            // kwestia o sklepie przechodzi przez ciecie: o warsztacie jest juz mowa przy warsztacie
            Say("21_spend", PaidShot.Shop, .5f, 5.97f, "Whatever was left, you could keep. The shop sold gear. The workshop sold upgrades."),
            Say("22_both", PaidShot.Workshop, 2.5f, 1.64f, "You were going to need both."),
        };
        /// Kwestie w cudzyslowie mowi pracodawca, wiec rusza wtedy ustami
        public static bool BossSays(Cue c) { return c.text.StartsWith("\""); }
        public struct Hit { public string clip; public PaidShot shot; public float at, loud; }
        static Hit On(PaidShot shot, float at, string clip, float loud) { return new Hit { clip = clip, shot = shot, at = at, loud = loud }; }
        /// Prawdziwe nagrania z intro (CaveTest/Intro/fx_*)
        public static readonly Hit[] Sounds =
        {
            On(PaidShot.Pile, .15f, "hall", .6f), On(PaidShot.Pile, .8f, "rustle", .30f), On(PaidShot.Pile, 5.5f, "sheet", .35f),
            On(PaidShot.Smell, .1f, "rustle", .30f), On(PaidShot.Smell, 2.9f, "nod", .40f), On(PaidShot.Smell, 5.3f, "nod", .30f),
            On(PaidShot.Alive, .1f, "boss", .30f), On(PaidShot.Sleep, 3.4f, "groan", .12f),
            On(PaidShot.Double, .35f, "point", .5f), On(PaidShot.Double, Stamp, "stamp", .9f), On(PaidShot.Double, Next, "contract", .6f),
            On(PaidShot.Shop, .15f, "hall", .35f), On(PaidShot.Workshop, .05f, "point", .3f),
        };
        /// Tlo w petli: pokoj pracodawcy, a w kwaterze zegar
        public static float Office(PaidShot s) { return InOffice(s) ? .16f : 0; }
        public static float Clock(PaidShot s) { return s == PaidShot.Sleep ? .7f : 0; }
        /// Pieczatka QUOTA PAID, a pod nia nowa norma, gdy pracodawca ja juz podwoil
        public const float Stamp = 2.2f, Next = 3.3f;
    }
}
