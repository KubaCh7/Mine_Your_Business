using UnityEngine;

namespace CaveTest
{
    /// Ujecia filmu przegranej po kolei
    public enum LossShot { Walk, Sleep, Door, Face, Pillow, Helmets }

    /// Scenariusz filmu przegranej: noc po trzecim dniu, norma niezaplacona, przychodza ludzie szefa. Same liczby, bez obiektow Unity, wiec kadry mozna podejrzec poza silnikiem.
    /// Uklad: lobby. Film dzieje sie na galerii i w pierwszej kwaterze (Quarters, numer 0), ktora jest otwarta zawsze.
    public static class LossPlan
    {
        /// Miejsce i kierunek, w ktory patrzy postac. walk = idzie, turn = przesuniecie animacji w sekundach
        public struct Stand { public Vector3 p, ahead; public bool walk; public float turn; }
        public struct Bulb { public LossShot shot; public Vector3 p; public Color c; public float i, range; }

        /// Czern na poczatku: w tym czasie powstaja aktorzy
        public const float Lead = 1;
        static readonly float[] time = { 5, 6.5f, 5, 3.5f, 4, 7 };
        public static float Length(LossShot s) { return time[(int)s]; }
        /// Dlugosc calosci. Tyle trzyma ekipe host (DaySettings.lossSeconds)
        public const float Seconds = 32;
        /// Ktore ujecie trwa w tej sekundzie filmu i ile juz trwa. false = koniec
        public static bool At(float age, out LossShot s, out float t) { t = age - Lead; s = LossShot.Walk; if (t < 0) { t = 0; return true; } for (int i = 0; i < time.Length; i++) { s = (LossShot)i; if (t < time[i]) return true; t -= time[i]; } t = time[time.Length - 1]; return false; }
        /// Sekunda filmu, w ktorej zaczyna sie ujecie
        public static float Start(LossShot s) { float t = Lead; for (int i = 0; i < (int)s; i++) t += time[i]; return t; }

        static float Go(float t, float from, float to) { return IntroPlan.Ease((t - from) / (to - from)); }
        static Vector3 V(float x, float y, float z) { return new Vector3(x, y, z); }
        static IntroPlan.View Move(Vector3 p0, Vector3 p1, Vector3 a0, Vector3 a1, float fov, float k) { return new IntroPlan.View { p = Vector3.Lerp(p0, p1, k), at = Vector3.Lerp(a0, a1, k), fov = fov }; }

        const float Floor = 4.28f;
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
                case LossShot.Walk: return Move(V(20.72f, 4.52f, 3.5f), V(20.72f, 4.60f, 3.5f), V(21.1f, 5.0f, -3), V(21.15f, 5.55f, 0), 44, e);
                case LossShot.Sleep: return Move(V(30.3f, 6.5f, 4.9f), V(29.75f, 6.05f, 5.45f), V(29.2f, 4.9f, 6.95f), V(28.95f, 5.0f, 6.95f), 42, e);
                case LossShot.Door: return Move(V(30.9f, 5.75f, 7.35f), V(30.5f, 5.72f, 7.2f), V(24.6f, 5.0f, 3), V(24.4f, 5.05f, 2.8f), 44, k);
                case LossShot.Face: return Move(V(29.12f, 5.66f, 6.4f), V(28.98f, 5.58f, 6.5f), V(28.55f, 5.16f, 7.02f), V(28.55f, 5.16f, 7.02f), 44, e);
                // oczami spiacego
                case LossShot.Pillow: return Move(V(28.6f, 5.12f, 7.18f), V(28.6f, 5.12f, 7.18f), V(28.6f, 5.66f, 6.1f), V(28.6f, 5.66f, 6.1f), 72, 0);
                default: return Move(V(29.75f, 5.85f, 5.0f), V(29.95f, 6.15f, 4.35f), V(29.45f, 5.02f, 6.95f), V(29.45f, 5.10f, 6.95f), 44, e);
            }
        }

        // ---------- ludzie szefa ----------
        public const int Men = 3;
        /// Kod wygladu jak w garderobie: ciemne garnitury i okulary przeciwsloneczne, chociaz jest noc
        public static readonly string[] Looks =
        {
            "Eyes_Angry,Mouth_Grumpy,Hair_Short,,Hat_FlatCap,Eyewear_Sunglasses,Top_Suit,,Bottom_TrackPants,Shoes_DressShoes,Gloves_Work,,,;1F1A18;D9A07A;0.5|Top_Suit=1E1E24,Bottom_TrackPants=1E1E24|0",
            "Eyes_Angry,Mouth_Grumpy,Hair_Balding,,,Eyewear_Sunglasses,Top_Suit,,Bottom_TrackPants,Shoes_DressShoes,Gloves_Work,,,;1F1A18;E2A27C;0.5|Top_Suit=1E1E24,Bottom_TrackPants=1E1E24|0",
            "Eyes_Angry,Mouth_Grumpy,Hair_Mullet,,,Eyewear_Sunglasses,Top_Suit,,Bottom_TrackPants,Shoes_DressShoes,Gloves_Work,,,;1F1A18;8A5A3C;0.5|Top_Suit=1E1E24,Bottom_TrackPants=1E1E24|0",
        };
        static readonly Vector2[] from = { new Vector2(21.6f, 2.3f), new Vector2(21.2f, 1.6f), new Vector2(21.3f, 2.6f) }, to = { new Vector2(24.3f, 2.6f), new Vector2(24.7f, 1.4f), new Vector2(23.9f, 3.8f) };
        static readonly Vector2[] face = { new Vector2(28, 5.75f), new Vector2(29.7f, 5.7f), new Vector2(27, 5.2f) }, over = { new Vector2(27.85f, 6.05f), new Vector2(28.6f, 5.95f), new Vector2(29.4f, 6.05f) };
        static readonly float[] lane = { 21.2f, 20.85f, 21.45f }, behind = { 0, 1.25f, 2.3f }, late = { 0, .35f, .6f };
        public static bool Crew(LossShot s) { return s != LossShot.Sleep && s != LossShot.Helmets; }
        public static Stand Man(LossShot s, float t, int i)
        {
            var o = new Stand { turn = i * .3f };
            if (s == LossShot.Walk) { o.p = V(lane[i], Floor, -4.6f + 1.25f * t - behind[i]); o.ahead = Vector3.forward; o.walk = true; return o; }
            if (s == LossShot.Door) { float k = Mathf.Clamp01((t - late[i]) / 1.9f); var q = Vector2.Lerp(from[i], to[i], k); o.p = V(q.x, Floor, q.y); o.walk = k < 1; o.ahead = o.walk ? V(to[i].x - from[i].x, 0, to[i].y - from[i].y) : V(5, 0, 2 - to[i].y * .3f); return o; }
            var a = s == LossShot.Face ? face[i] : over[i]; o.p = V(a.x, Floor, a.y + (s == LossShot.Pillow && i == 1 ? .33f * Down(t) : 0)); o.ahead = V(28.6f - a.x, 0, s == LossShot.Face ? 1.2f : 1); return o;
        }

        // ---------- poduszka ----------
        public static readonly Vector3 PillowSize = V(.66f, .2f, .44f);
        /// 0 = trzyma ja przed soba, 1 = na twarzy
        static float Down(float t) { return Go(t, 1.3f, 3.1f); }
        public static IntroPlan.Thing Pillow(LossShot s, float t) { float h = Down(t); var p = Vector3.Lerp(V(28.6f, 5.33f, 6.30f), V(28.6f, 5.22f, 7.02f), h); p.y += .18f * Mathf.Sin(h * Mathf.PI); return new IntroPlan.Thing { on = s == LossShot.Pillow, p = p, ahead = V(0, .98f, .2f - .5f * h), up = V(0, -.2f, .98f) }; }
        /// Ten w srodku trzyma poduszke za boki i pochyla sie nad lozkiem. Miejsca dloni sa w ukladzie lobby
        public static IntroPlan.Pose Hold(float t, out Vector3 right, out Vector3 left) { var p = Pillow(LossShot.Pillow, t).p; right = p + V(.33f, 0, -.05f); left = p + V(-.33f, 0, -.05f); return new IntroPlan.Pose { arms = 1, lean = 32 * Go(t, 1.1f, 2.9f), palmR = V(-.2f, .5f, .85f), palmL = V(.2f, .5f, .85f) }; }

        // ---------- spiacy ----------
        /// Do tej sekundy ujecia Face ma zamkniete oczy
        public const float Wake = 1.5f; public static bool Shut(LossShot s, float t) { return s < LossShot.Face || s == LossShot.Face && t < Wake; }
        /// Powieki: srodek nad okiem w ukladzie stojacej postaci (x w obie strony) i polosie
        public static readonly Vector3 Lid = V(.082f, 1.537f, .186f), LidSize = V(.066f, .068f, .046f);

        // ---------- swiatlo i czern ----------
        static readonly Color Warm = new Color(1, .72f, .42f), Cold = new Color(.45f, .80f, .95f), Day = new Color(1, .81f, .64f);
        static Bulb Lamp(LossShot s, float x, float y, float z, Color c, float i, float range) { return new Bulb { shot = s, p = V(x, y, z), c = c, i = i, range = range }; }
        public static readonly Bulb[] Lamps =
        {
            Lamp(LossShot.Walk, 21, 7, -8.5f, Warm, 20, 16), Lamp(LossShot.Walk, 20.6f, 5.2f, 3.9f, Cold, .5f, 6),
            Lamp(LossShot.Sleep, 23.2f, 6.5f, 2.2f, Warm, 5.6f, 14), Lamp(LossShot.Sleep, 28, 7.3f, 4, Cold, 1.9f, 9),
            Lamp(LossShot.Door, 20.9f, 6.4f, 2, Warm, 26, 16), Lamp(LossShot.Door, 28.5f, 7.3f, 5, Cold, .9f, 9), Lamp(LossShot.Door, 27, 6.4f, 3.4f, Cold, .3f, 6),
            Lamp(LossShot.Face, 28.6f, 6.9f, 4.9f, Warm, 1.9f, 8), Lamp(LossShot.Face, 29.6f, 5.9f, 6.2f, Cold, .55f, 5),
            Lamp(LossShot.Pillow, 28.6f, 7.4f, 4.6f, Warm, 2.5f, 8), Lamp(LossShot.Pillow, 28.6f, 5.2f, 7.4f, Cold, .45f, 4),
            Lamp(LossShot.Helmets, 27, 6.7f, 4, Day, 8, 12), Lamp(LossShot.Helmets, 28.8f, 6.6f, 5.2f, Day, 1.9f, 7),
        };
        /// Cien przechodzi po lozku, zanim widac, kto wszedl
        public static float Shade(LossShot s, float t, int lamp) { if (s == LossShot.Sleep && lamp == 2) return 1 - .85f * Go(t, 5.2f, 6.2f); if (s == LossShot.Face && lamp == 7) return 1 - .6f * Go(t, .4f, 1.3f); return 1; }
        /// Pokoj jest ciemny az do rana
        public static bool Night(LossShot s) { return s != LossShot.Helmets; }
        /// 0 = widac, 1 = czern. Poduszka zakrywa twarz i juz nie jest jasno az do rana
        public static float Dark(LossShot s, float t)
        {
            if (s == LossShot.Walk) return 1 - Mathf.Clamp01(t / .9f); if (s == LossShot.Pillow) return Mathf.Clamp01((t - 2.65f) / .35f); if (s == LossShot.Helmets) return Mathf.Max(1 - Mathf.Clamp01((t - 1) / .5f), Mathf.Clamp01((t - 6.4f) / .5f)); return 0;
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
        };
        public struct Hit { public string clip; public LossShot shot; public float at, loud; }
        static Hit On(LossShot shot, float at, string clip, float loud) { return new Hit { clip = clip, shot = shot, at = at, loud = loud }; }
        /// Prawdziwe nagrania z intro (CaveTest/Intro/fx_*), te same pliki i autorzy
        public static readonly Hit[] Sounds =
        {
            On(LossShot.Walk, .2f, "steps_come", .30f), On(LossShot.Walk, 1.7f, "steps_come", .40f), On(LossShot.Walk, 3.2f, "steps_come", .52f), On(LossShot.Sleep, 4.6f, "groan", .16f), On(LossShot.Sleep, 5.2f, "steps_come", .22f),
            On(LossShot.Door, .1f, "steps_come", .46f), On(LossShot.Door, 2.1f, "chair", .34f), On(LossShot.Face, 1.45f, "boss", .50f), On(LossShot.Pillow, .2f, "point", .55f), On(LossShot.Pillow, 1.3f, "nod", .70f), On(LossShot.Pillow, 2.2f, "rustle", .40f), On(LossShot.Pillow, 3.0f, "power_off", .85f),
            On(LossShot.Helmets, .95f, "hall", .60f), On(LossShot.Helmets, Stamp, "stamp", .95f),
        };
        /// Tlo w petli: zegar w kwaterze i cisza nocy
        public static float Clock(LossShot s, float t) { return s == LossShot.Walk ? 0 : s == LossShot.Pillow ? (t < 2.9f ? .85f : 0) : s == LossShot.Helmets ? 0 : .85f; }
        public static float Hum(LossShot s, float t) { return s == LossShot.Pillow && t > 2.9f || s == LossShot.Helmets && t < 1 ? 0 : .22f; }
        /// GAME OVER przybija sie jak pieczatka na umowie
        public const float Stamp = 3.85f;
    }
}
