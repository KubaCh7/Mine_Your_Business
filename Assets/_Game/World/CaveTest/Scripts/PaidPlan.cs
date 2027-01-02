using MineYourBusiness.Player;
using UnityEngine;

namespace CaveTest
{
    /// Ujecia filmow po splaconych normach. Ktore sa w ktorym filmie, mowi PaidPlan.Shots
    public enum PaidShot { Pile, Smell, Alive, Sleep, Double, Shop, Workshop, Tower, Grin, Dream, Raise, Chest, Tip, Told, More, Far, Call, Eye, Last }

    /// Scenariusz filmu po pierwszej splaconej normie: w nocy pracodawca liczy pieniadze, wacha je, dziwi sie, ze ekipa jeszcze zyje, i podwaja norme. Na koniec lektor pokazuje, gdzie mozna wydac reszte: sklep i warsztat. Same liczby, bez obiektow Unity, wiec kadry mozna podejrzec poza silnikiem.
    /// Filmow jest tyle, ile norm przed wygrana. Po 2. konczy mu sie miejsce na biurku i zamiast dac podwyzke, podnosi norme. Po 3. prawie daje napiwek, ale mu przechodzi. Po 4. dzwoni do trzech ludzi z filmu wygranej (WinPlan).
    /// Uklad: ujecia u pracodawcy maja zero na podlodze jego pokoju (jak BossPlan), ujecie Sleep jest w lobby (jak LossPlan). Poza pracodawcy jest w jego wlasnym ukladzie, a on jest BossSize razy wiekszy od gornika.
    public static class PaidPlan
    {
        /// Czern na poczatku: w tym czasie powstaja aktorzy i budzi sie pokoj pracodawcy
        public const float Lead = 2;
        static readonly float[] time = { 6.4f, 6.2f, 4.6f, 5.4f, 7.4f, 4.5f, 5.5f, 7.6f, 4.4f, 3.6f, 6.6f, 8.2f, 7.4f, 3.8f, 6.0f, 7.4f, 8.8f, 4.4f, 6.8f };
        static readonly PaidShot[][] films =
        {
            new[] { PaidShot.Pile, PaidShot.Smell, PaidShot.Alive, PaidShot.Sleep, PaidShot.Double, PaidShot.Shop, PaidShot.Workshop },
            new[] { PaidShot.Tower, PaidShot.Grin, PaidShot.Dream, PaidShot.Raise },
            new[] { PaidShot.Chest, PaidShot.Tip, PaidShot.Told, PaidShot.More },
            new[] { PaidShot.Far, PaidShot.Call, PaidShot.Eye, PaidShot.Last },
        };
        public const int Films = 4;
        /// Numer normy, po ktorej leci film: 1 do Films. Ustawia go PaidFilm.Play
        public static int Film = 1;
        public static PaidShot[] Shots { get { return films[Film - 1]; } }
        public static float Length(PaidShot s) { return time[(int)s]; }
        /// Dlugosc calosci. Tyle trzyma ekipe host (DaySettings.paidSeconds, po kolei dla kazdego filmu)
        public static float Seconds { get { float t = Lead; foreach (var s in Shots) t += Length(s); return t; } }
        /// Ktore ujecie trwa w tej sekundzie filmu i ile juz trwa. false = koniec
        public static bool At(float age, out PaidShot s, out float t)
        {
            t = age - Lead; s = Shots[0]; if (t < 0) { t = 0; return true; }
            foreach (var x in Shots) { s = x; if (t < Length(x)) return true; t -= Length(x); }
            t = Length(s); return false;
        }
        /// Sekunda filmu, w ktorej zaczyna sie ujecie
        public static float Start(PaidShot s) { float t = Lead; foreach (var x in Shots) { if (x == s) break; t += Length(x); } return t; }
        public static bool InBed(PaidShot s) { return s == PaidShot.Sleep || s == PaidShot.Dream || s == PaidShot.Told || s == PaidShot.Eye; }
        public static bool InOffice(PaidShot s) { return !InBed(s) && !InLobby(s); }
        /// Ostatnie ujecia sa w zwyklym lobby: jego lampy i powietrze, bez aktorow
        public static bool InLobby(PaidShot s) { return s == PaidShot.Shop || s == PaidShot.Workshop; }
        /// Ostatnie ujecie u pracodawcy: pieczatka QUOTA PAID i nowa norma
        public static bool Stamped(PaidShot s) { return s == PaidShot.Double || s == PaidShot.Raise || s == PaidShot.More || s == PaidShot.Last; }
        static bool Opens(PaidShot s) { return s == PaidShot.Pile || s == PaidShot.Tower || s == PaidShot.Chest || s == PaidShot.Far; }
        static bool BeforeBed(PaidShot s) { return s == PaidShot.Alive || s == PaidShot.Grin || s == PaidShot.Tip || s == PaidShot.Call; }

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
                case PaidShot.Tower: return Move(V(-1.5f, 4.5f, 28.8f), V(-.7f, 4.2f, 29.9f), V(.1f, 3.8f, 33.4f), V(.15f, 3.95f, 33.3f), 46, 42, k);
                case PaidShot.Grin: return Move(V(-.5f, 4.2f, 30.7f), V(-.3f, 4.25f, 31.3f), V(0, 4.25f, 33.8f), V(0, 4.3f, 33.8f), 36, 32, k);
                case PaidShot.Chest: return Move(V(1.6f, 4.4f, 29.0f), V(.9f, 4.15f, 30.3f), V(0, 3.9f, 33.5f), V(0, 4.05f, 33.5f), 44, 38, k);
                case PaidShot.Tip: return Move(V(.1f, 4.15f, 30.2f), V(.05f, 4.2f, 30.6f), V(0, 4.1f, 33.8f), V(0, 4.15f, 33.8f), 40, 37, k);
                case PaidShot.Far: return Move(V(0, 5.3f, 28.5f), V(0, 4.5f, 29.9f), V(0, 3.9f, 33.6f), V(0, 4.0f, 33.6f), 48, 42, k);
                case PaidShot.Call: return Move(V(-1.5f, 4.3f, 30.9f), V(-1.1f, 4.35f, 31.4f), V(-.05f, 4.2f, 33.7f), V(-.05f, 4.3f, 33.7f), 40, 36, k);
                // wieza stoi po prawej, wiec kamera musi zajsc z lewej, bo inaczej go zaslania
                case PaidShot.Raise: return Move(V(-1.5f, 3.4f, 28.8f), V(-1.25f, 3.5f, 29.3f), V(0, 4.25f, 33.9f), V(0, 4.35f, 33.9f), 42, 42, k);
                case PaidShot.Dream: return LossPlan.Camera(LossShot.Sleep, t + 1);
                // z drugiej strony lozka, zeby to nie byl za kazdym razem ten sam kadr
                case PaidShot.Told: return Move(V(28.2f, 7.1f, 5.3f), V(28.0f, 6.8f, 5.5f), V(28.9f, 4.9f, 7.0f), V(28.8f, 5.0f, 7.0f), 46, 42, k);
                case PaidShot.Eye: return Move(V(29.5f, 6.5f, 5.9f), V(29.2f, 6.2f, 6.25f), V(28.95f, 5.2f, 6.95f), V(28.9f, 5.2f, 6.95f), 36, 30, k);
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
            float left = Length(s) - t; if (Opens(s)) return 1 - Mathf.Clamp01((t - .2f) / .9f); if (BeforeBed(s)) return 1 - Mathf.Clamp01((left - .05f) / .35f);
            if (InBed(s)) return 1 - Mathf.Min(Mathf.Clamp01((t - .1f) / .4f), Mathf.Clamp01((left - .05f) / .4f)); if (Stamped(s)) return 1 - Mathf.Min(Mathf.Clamp01((t - .2f) / .3f), Mathf.Clamp01((left - .1f) / .5f)); if (s == PaidShot.Shop) return 1 - Mathf.Clamp01((t - .2f) / .3f); if (s == PaidShot.Workshop) return 1 - Mathf.Clamp01((left - .1f) / .7f); return 0;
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
        /// Wieze ze splaconych norm na biurku: po ktorej normie, ile stosow. Miejsce = srodek najnizszego stosu. Na pierwsza z nich pracodawca sam kladzie ostatni stos
        public struct Pillar { public Vector3 p; public int count; }
        public static readonly Pillar[][] Pillars =
        {
            new Pillar[0],
            new[] { new Pillar { p = V(.5f, Rest.y, 32.57f), count = 4 } },
            new[] { new Pillar { p = V(1.35f, Rest.y, 32.3f), count = 5 }, new Pillar { p = V(-1.3f, Rest.y, 32.35f), count = 3 } },
            new[] { new Pillar { p = V(1.35f, Rest.y, 32.3f), count = 5 }, new Pillar { p = V(-1.3f, Rest.y, 32.35f), count = 6 }, new Pillar { p = V(.72f, Rest.y, 31.7f), count = 2 }, new Pillar { p = V(1.95f, Rest.y, 32.1f), count = 3 } },
        };
        public const float Layer = Bundles * Thick * CashSize;
        /// Obrot stosu w wiezy: nikt ich nie ukladal od linijki
        public static float Askew(int pillar, int i) { return 16 * (LossPlan.Chance(pillar * 17 + i, 52) - .5f); }
        /// Szczyt pierwszej wiezy w ukladzie pracodawcy: tu laduje ostatni stos
        static readonly Vector3 TowerTop = Local(Pillars[1][0].p + V(0, Layer * 4, 0));
        static Vector3 Local(Vector3 p) { p -= BossPlan.Seat; return V(-p.x, p.y, -p.z) / BossSize; }
        static bool OnTower(PaidShot s, float t) { return s == PaidShot.Grin || s == PaidShot.Raise; }
        /// Ktore rekwizyty widac: stos w rekach, banknot, sluchawka
        public static bool HasStack(PaidShot s) { return InOffice(s) && s != PaidShot.Far && s != PaidShot.Call && s != PaidShot.Last; }
        public static bool HasNote(PaidShot s, float t) { return s == PaidShot.Tip && t > .25f && t < 5.3f; }
        public static bool HasPhone(PaidShot s) { return s == PaidShot.Call; }
        /// Jeden banknot, zero = srodek, lezy plasko
        public static readonly LossPlan.Block[] Single = { Bit(0, 0, 0, Wide, .004f, Deep, Note), Bit(0, 0, 0, Wide * .86f, .006f, Deep * .74f, Ink), Bit(0, 0, 0, Wide * .80f, .008f, Deep * .60f, Note), Bit(0, 0, 0, Wide * .24f, .010f, Deep * .46f, Ink) };
        static readonly Color Shell = new Color(.50f, .06f, .05f), Brass = new Color(.80f, .58f, .20f);
        /// Sluchawka: wzdluz y, ucho u gory, glosnik i mikrofon patrza w -x
        public static readonly LossPlan.Block[] Phone = { Bit(.035f, 0, 0, .05f, .30f, .06f, Shell), Bit(0, .135f, 0, .08f, .075f, .085f, Shell), Bit(0, -.135f, 0, .08f, .075f, .085f, Shell), Bit(-.04f, .135f, 0, .012f, .05f, .06f, Brass), Bit(-.04f, -.135f, 0, .012f, .05f, .06f, Brass) };
        static float Ring(PaidShot s, float t) { return s == PaidShot.Call ? Go(t, .2f, .8f) : 0; }
        static readonly Vector3 Ear = V(.265f, 1.46f, .10f);
        public static Vector3 PhoneAt(float t) { return Vector3.Lerp(V(.30f, .95f, .42f), Ear, Ring(PaidShot.Call, t)) + V(0, .004f * Mathf.Sin(t * 2.3f), 0); }
        /// Banknot jest podniesiony, zeby bylo go widac z przodu
        public const float NoteTilt = -66;
        /// Banknot w ukladzie pracodawcy: wyciaga go do kamery i zabiera
        static float Offer(PaidShot s, float t) { return s == PaidShot.Tip ? Go(t, .5f, 1.5f) - Go(t, 4.0f, 4.9f) : 0; }
        public static Vector3 NoteAt(float t) { return Vector3.Lerp(V(-.02f, 1.12f, .44f), V(.16f, 1.16f, .68f), Offer(PaidShot.Tip, t)); }
        /// 1 = stos przy nosie
        static float Nose(PaidShot s, float t) { return s == PaidShot.Smell ? Go(t, 2.9f, 3.5f) - Go(t, 5.3f, 5.9f) : 0; }
        /// 1 = prawa reka puscila stos i pokazuje palcem w gore: wiecej
        static float Up(PaidShot s, float t) { return Stamped(s) ? Go(t, .35f, .85f) : 0; }
        /// 1 = prawa reka na sercu
        static float Heart(PaidShot s, float t) { return s == PaidShot.Chest ? Go(t, 4.2f, 5.0f) : 0; }
        /// 1 = ostatni stos lezy juz na wiezy i rece sa wolne
        static float Free(PaidShot s, float t) { return OnTower(s, t) ? 1 : s == PaidShot.Tower ? Go(t, 4.5f, 5.2f) : 0; }
        /// Stos w rekach w ukladzie pracodawcy. Jest troche pochylony do niego
        public static Vector3 Held(PaidShot s, float t)
        {
            if (OnTower(s, t)) return TowerTop; if (s == PaidShot.Tower) { float lift = Go(t, 2.5f, 3.3f), over = Go(t, 3.0f, 3.9f), down = Go(t, 3.9f, 4.4f); var from = V(0, 1.02f, .43f) + V(0, .006f * Mathf.Sin(t * 1.9f), 0); var q = Vector3.Lerp(from, TowerTop, over); q.y = Mathf.Lerp(Mathf.Lerp(from.y, TowerTop.y + .09f, lift), TowerTop.y, down); return q; }
            var p = Vector3.Lerp(V(0, 1.02f, .43f), V(0, 1.37f, .37f), Nose(s, t)); return Vector3.Lerp(p, V(-.14f, 1.04f, .42f), Mathf.Max(Mathf.Max(Up(s, t), Heart(s, t)), s == PaidShot.Tip ? 1 : 0)) + V(0, .006f * Mathf.Sin(t * 1.9f), 0);
        }
        public static float Tilt(PaidShot s, float t) { if (OnTower(s, t)) return 0; if (s == PaidShot.Tower) return -24 * (1 - Go(t, 2.5f, 3.6f)); return Mathf.Lerp(-24, -8, Nose(s, t)); }

        // ---------- pracodawca ----------
        /// Trzyma stos z obu stron i kciukiem prawej reki przelicza banknoty
        public static IntroPlan.Pose Boss(PaidShot s, float t)
        {
            float nose = Nose(s, t), up = Up(s, t), sniff = nose * .5f * (1 + Mathf.Sin((t - 3.5f) * 4.2f)), half = Wide * CashSize / BossSize / 2; bool counts = s == PaidShot.Pile || s == PaidShot.Tower && t < 2.3f || s == PaidShot.Chest && t < 3.9f || s == PaidShot.Smell && t < 2.75f; float flick = counts ? Mathf.Max(0, Mathf.Sin(t * 15)) * .035f : 0;
            var c = Held(s, t); var right = c + V(half + .06f, -.03f + flick, -.12f); var left = c + V(-half - .06f, -.03f, -.12f); var point = V(.42f, 1.50f + .035f * Mathf.Sin(Mathf.Clamp01((t - 1) / .7f) * Mathf.PI * 4), .20f); var o = new IntroPlan.Pose { arms = 1, lean = 5 - 5 * sniff, left = left, palmL = V(.55f, .25f, .8f) };
            o.right = Vector3.Lerp(right, point, up); o.palmR = Vector3.Lerp(V(-.55f, .25f, .8f), V(.08f, 1, .05f), up).normalized;
            // patrzy na pieniadze, a przy wachaniu zamyka sie w sobie; w Alive i Double podnosi wzrok
            float free = Free(s, t), heart = Heart(s, t), offer = Offer(s, t), reach = s == PaidShot.Tower ? Go(t, 2.9f, 3.9f) * (1 - free) : 0;
            if (reach > 0) o.lean = Mathf.Lerp(5, 25, reach);
            // wolne rece leza przed nim; w Grin drapie sie po brodzie, bo mysli
            if (free > 0 || !HasStack(s))
            {
                float think = s == PaidShot.Grin ? 1 : 0; var r = Vector3.Lerp(V(.13f, .98f, .38f), V(.075f, 1.185f + .012f * Mathf.Sin(t * 5), .27f), think); var l = Vector3.Lerp(V(-.13f, .98f, .38f), V(-.06f, 1.0f, .36f), think); if (!HasStack(s)) free = 1;
                o.right = Vector3.Lerp(o.right, r, free * (1 - up)); o.left = Vector3.Lerp(o.left, l, free); o.palmR = Vector3.Lerp(o.palmR, Vector3.Lerp(V(-.9f, -.05f, .5f), V(-.5f, .8f, .1f), think), free * (1 - up)).normalized; o.palmL = Vector3.Lerp(o.palmL, V(.9f, -.05f, .5f), free).normalized;
            }
            if (heart > 0) { o.right = Vector3.Lerp(o.right, V(-.02f, 1.10f, .27f), heart); o.palmR = Vector3.Lerp(o.palmR, V(-1, .25f, -.1f), heart).normalized; }
            if (s == PaidShot.Tip) { o.right = NoteAt(t) + V(.10f, -.02f, -.13f); o.palmR = V(-.35f, .12f, 1).normalized; }
            if (s == PaidShot.Call) { float ring = Ring(s, t); o.right = PhoneAt(t) + V(.06f, -.05f, .01f); o.palmR = Vector3.Lerp(V(-.3f, .2f, 1), V(-.45f, .9f, .1f), ring).normalized; }
            o.pitch = s == PaidShot.Tower ? Mathf.Lerp(24, 14, reach) * (1 - free) : s == PaidShot.Chest ? 24 - 8 * heart : s == PaidShot.Tip ? 14 * (1 - offer) * (t < 2 ? 1 : .8f) : s == PaidShot.Grin ? -3 : !HasStack(s) ? 0 : s == PaidShot.Alive ? 24 * (1 - Go(t, .2f, .9f)) : Stamped(s) ? 0 : Mathf.Lerp(24, 4 - 9 * sniff, nose);
            if (s == PaidShot.Far) o.yaw = 7 * Mathf.Sin((t - 4.4f) * 4.5f) * (Go(t, 4.3f, 4.8f) - Go(t, 6.4f, 7.0f)); return o;
        }
        /// Od kiedy patrzy w kamere, a nie na pieniadze (BossRoom.Stare)
        public static bool Stares(PaidShot s, float t) { return Stamped(s) || s == PaidShot.Alive && t > .2f || s == PaidShot.Grin || s == PaidShot.Tip && t > .8f || s == PaidShot.Tower && t > 5.2f || s == PaidShot.Call && t > 4.2f; }
        public static FaceMood Mood(PaidShot s, float t)
        {
            if (s == PaidShot.Grin) return t < 1.9f ? FaceMood.Calm : FaceMood.Happy; if (s == PaidShot.Tower) return t > 4.6f ? FaceMood.Happy : FaceMood.Strain; if (s == PaidShot.Chest) return t < 4.3f ? FaceMood.Strain : FaceMood.Scared;
            if (s == PaidShot.Tip) return t > .9f && t < 4.0f ? FaceMood.Happy : FaceMood.Strain; if (s == PaidShot.Far) return t < 3.6f ? FaceMood.Strain : FaceMood.Scared; if (s == PaidShot.Call) return FaceMood.Strain; if (s == PaidShot.Pile) return FaceMood.Strain; if (s == PaidShot.Smell) return t < 3.3f ? FaceMood.Strain : FaceMood.Happy; if (s == PaidShot.Alive) return t < 1.5f ? FaceMood.Calm : FaceMood.Scared; return Stamped(s) && t > 1.7f ? FaceMood.Happy : FaceMood.Strain;
        }

        // ---------- lektor, efekty, napis ----------
        static Cue Say(string clip, PaidShot shot, float at, float length, string text) { return new Cue { clip = clip, shot = shot, at = at, length = length, text = text }; }
        public struct Cue { public string clip, text; public PaidShot shot; public float at, length; }
        /// Zmiana nagrania = nowa dlugosc
        public static Cue[] Voice { get { return lines[Film - 1]; } }
        static readonly Cue[][] lines =
        {
            new[] {
            Say("13_first", PaidShot.Pile, 1.3f, 4.19f, "Night three. The first quota was paid. All of it."),
            Say("14_twice", PaidShot.Smell, .5f, 4.55f, "The boss counted the money twice. Then he smelled it, to be sure."),
            Say("15_alive", PaidShot.Alive, .6f, 3.51f, "\"Huh. They are still alive.\""),
            Say("16_slept", PaidShot.Sleep, .6f, 3.99f, "You slept well that night. You thought the hard part was over."),
            Say("17_double", PaidShot.Double, .7f, .96f, "\"Double it.\""),
            Say("18_over", PaidShot.Double, 4.5f, 1.51f, "It was not over."),
            // kwestia o sklepie przechodzi przez ciecie: o warsztacie jest juz mowa przy warsztacie
            Say("21_spend", PaidShot.Shop, .5f, 5.97f, "Whatever was left, you could keep. The shop sold gear. The workshop sold upgrades."),
            Say("22_both", PaidShot.Workshop, 2.5f, 1.64f, "You were going to need both."),
            }, new[] {
            Say("23_six", PaidShot.Tower, 1.1f, 5.24f, "Night six. The second quota was paid. The boss was running out of desk."),
            Say("24_raise", PaidShot.Grin, .6f, 2.13f, "He thought about giving you a raise."),
            Say("25_dream", PaidShot.Dream, .8f, 1.70f, "You dreamed about it, too."),
            Say("26_raised", PaidShot.Raise, .6f, 1.68f, "So he raised the quota."),
            }, new[] {
            Say("27_nine", PaidShot.Chest, 1.1f, 5.93f, "Night nine. The third quota was paid. The boss felt something strange in his chest."),
            Say("28_thanks", PaidShot.Tip, 1.5f, 1.53f, "It was gratitude."),
            Say("29_passed", PaidShot.Tip, 4.9f, 1.21f, "It passed."),
            Say("30_told", PaidShot.Told, .7f, 2.11f, "Nobody ever told you about it."),
            Say("31_more", PaidShot.More, .7f, .51f, "\"More.\""),
            }, new[] {
            Say("32_twelve", PaidShot.Far, 1.1f, 5.46f, "Night twelve. The fourth quota was paid. Nobody had ever made it this far."),
            Say("33_call", PaidShot.Call, .7f, 3.01f, "The boss made a call. Three men picked up."),
            Say("34_visit", PaidShot.Call, 4.6f, 3.10f, "\"One more. Then we pay them a visit.\""),
            Say("35_eye", PaidShot.Eye, .8f, 1.93f, "You slept with one eye open."),
            Say("36_left", PaidShot.Last, 4.2f, 1.73f, "One quota left."),
            },
        };
        /// Kwestie w cudzyslowie mowi pracodawca, wiec rusza wtedy ustami
        public static bool BossSays(Cue c) { return c.text.StartsWith("\""); }
        public struct Hit { public string clip; public PaidShot shot; public float at, loud; }
        static Hit On(PaidShot shot, float at, string clip, float loud) { return new Hit { clip = clip, shot = shot, at = at, loud = loud }; }
        /// Prawdziwe nagrania z intro (CaveTest/Intro/fx_*)
        public static Hit[] Sounds { get { return hits[Film - 1]; } }
        static readonly Hit[][] hits =
        {
            new[] {
            On(PaidShot.Pile, .15f, "hall", .6f), On(PaidShot.Pile, .8f, "rustle", .30f), On(PaidShot.Pile, 5.5f, "sheet", .35f),
            On(PaidShot.Smell, .1f, "rustle", .30f), On(PaidShot.Smell, 2.9f, "nod", .40f), On(PaidShot.Smell, 5.3f, "nod", .30f),
            On(PaidShot.Alive, .1f, "boss", .30f), On(PaidShot.Sleep, 3.4f, "groan", .12f),
            On(PaidShot.Double, .35f, "point", .5f), On(PaidShot.Double, Stamp, "stamp", .9f), On(PaidShot.Double, Next, "contract", .6f),
            On(PaidShot.Shop, .15f, "hall", .35f), On(PaidShot.Workshop, .05f, "point", .3f),
            }, new[] {
            On(PaidShot.Tower, .15f, "hall", .6f), On(PaidShot.Tower, .8f, "rustle", .30f), On(PaidShot.Tower, 2.6f, "chair", .22f), On(PaidShot.Tower, 4.35f, "letter_down", .6f), On(PaidShot.Grin, .1f, "nod", .35f), On(PaidShot.Dream, 2.4f, "groan", .12f),
            On(PaidShot.Raise, .35f, "point", .5f), On(PaidShot.Raise, Stamp, "stamp", .9f), On(PaidShot.Raise, Next, "contract", .6f),
            }, new[] {
            On(PaidShot.Chest, .15f, "hall", .6f), On(PaidShot.Chest, .8f, "rustle", .30f), On(PaidShot.Chest, 4.3f, "nod", .35f), On(PaidShot.Tip, .5f, "sheet", .40f), On(PaidShot.Tip, 4.0f, "sheet", .45f), On(PaidShot.Told, 2.6f, "groan", .12f),
            On(PaidShot.More, .35f, "point", .5f), On(PaidShot.More, Stamp, "stamp", .9f), On(PaidShot.More, Next, "contract", .6f),
            }, new[] {
            On(PaidShot.Far, .15f, "hall", .6f), On(PaidShot.Far, 4.5f, "chair", .22f), On(PaidShot.Call, .15f, "boss", .25f), On(PaidShot.Call, .35f, "cup", .45f), On(PaidShot.Call, 8.0f, "cup", .3f), On(PaidShot.Eye, 3.0f, "groan", .10f),
            On(PaidShot.Last, .35f, "point", .5f), On(PaidShot.Last, Stamp, "stamp", .9f), On(PaidShot.Last, Next, "contract", .6f),
            },
        };
        /// Kiedy spiacemu otwiera sie jedno oko
        public static bool Peeks(PaidShot s, float t) { return s == PaidShot.Eye && t > 1.5f; }
        /// Tlo w petli: pokoj pracodawcy, a w kwaterze zegar
        public static float Office(PaidShot s) { return InOffice(s) ? .16f : 0; }
        public static float Clock(PaidShot s) { return InBed(s) ? .7f : 0; }
        /// Pieczatka QUOTA PAID, a pod nia nowa norma, gdy pracodawca ja juz podwoil
        public const float Stamp = 2.2f, Next = 3.3f;
    }
}
