using MineYourBusiness.Player;
using UnityEngine;

namespace CaveTest
{
    /// Ujecia filmu przy oddaniu za malej kwoty po kolei
    public enum ShortShot { Count, Look }

    /// Scenariusz krotkiej sceny, gdy ekipa oddala szefowi za malo: liczy jedna paczke, podnosi wzrok i mowi, ze to nie wystarczy. Zaraz po niej leci film przegranej (LossPlan).
    /// Kamery, pozy i pieniadze sa z PaidPlan, bo to ten sam czlowiek przy tym samym biurku. Zero jest na podlodze jego pokoju.
    public static class ShortPlan
    {
        /// Czern na poczatku: w tym czasie budzi sie pokoj pracodawcy
        public const float Lead = 1.2f;
        static readonly float[] time = { 5.2f, 6 };
        public static float Length(ShortShot s) { return time[(int)s]; }
        /// Dlugosc calosci. Tyle trzyma ekipe host (DaySettings.shortSeconds)
        public const float Seconds = 12.4f;
        /// Ktore ujecie trwa w tej sekundzie filmu i ile juz trwa. false = koniec
        public static bool At(float age, out ShortShot s, out float t)
        {
            t = age - Lead; s = ShortShot.Count; if (t < 0) { t = 0; return true; }
            for (int i = 0; i < time.Length; i++) { s = (ShortShot)i; if (t < time[i]) return true; t -= time[i]; }
            t = time[time.Length - 1]; return false;
        }
        /// Sekunda filmu, w ktorej zaczyna sie ujecie
        public static float Start(ShortShot s) { float t = Lead; for (int i = 0; i < (int)s; i++) t += time[i]; return t; }

        /// To samo ujecie w filmie po pierwszej normie
        static PaidShot Same(ShortShot s) { return s == ShortShot.Count ? PaidShot.Pile : PaidShot.Alive; }
        public static IntroPlan.View Camera(ShortShot s, float t) { return PaidPlan.Camera(Same(s), t); }
        public static IntroPlan.Pose Boss(ShortShot s, float t) { return PaidPlan.Boss(Same(s), t); }
        public static Vector3 Held(ShortShot s, float t) { return PaidPlan.Held(Same(s), t); }
        public static float Tilt(ShortShot s, float t) { return PaidPlan.Tilt(Same(s), t); }
        public static bool Stares(ShortShot s, float t) { return PaidPlan.Stares(Same(s), t); }
        public static FaceMood Mood(ShortShot s, float t) { return FaceMood.Strain; }
        /// 0 = widac, 1 = czern
        public static float Dark(ShortShot s, float t) { return s == ShortShot.Count ? 1 - Mathf.Clamp01((t - .2f) / .6f) : 1 - Mathf.Clamp01((Length(s) - t - .15f) / .6f); }

        static Cue Say(string clip, ShortShot shot, float at, float length, string text) { return new Cue { clip = clip, shot = shot, at = at, length = length, text = text }; }
        public struct Cue { public string clip, text; public ShortShot shot; public float at, length; }
        /// Zmiana nagrania = nowa dlugosc. Kwestie w cudzyslowie mowi pracodawca, wiec rusza wtedy ustami
        public static readonly Cue[] Voice =
        {
            Say("19_count", ShortShot.Count, 1.2f, 3.28f, "The boss counted it. It did not take long."),
            Say("20_short", ShortShot.Look, .8f, 2.7f, "\"This... is not enough.\""),
        };
        public static bool BossSays(Cue c) { return c.text.StartsWith("\""); }
        public struct Hit { public string clip; public ShortShot shot; public float at, loud; }
        static Hit On(ShortShot shot, float at, string clip, float loud) { return new Hit { clip = clip, shot = shot, at = at, loud = loud }; }
        /// Prawdziwe nagrania z intro (CaveTest/Intro/fx_*)
        public static readonly Hit[] Sounds = { On(ShortShot.Count, .15f, "hall", .6f), On(ShortShot.Count, .7f, "rustle", .30f), On(ShortShot.Look, .1f, "boss", .30f), On(ShortShot.Look, Stamp, "stamp", .9f) };
        public const float Office = .16f;
        /// Pieczatka QUOTA NOT PAID, a pod nia ile brakuje
        public const float Stamp = 3.7f, Missing = 4.1f;
    }
}
