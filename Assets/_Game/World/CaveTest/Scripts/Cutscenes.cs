using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Ktore cutscenki ten komputer juz obejrzal do konca. Pominac mozna tylko taka. Nic nie idzie do sieci: kazdy gracz ma swoj zapis
    public static class Cutscenes
    {
        public const string Intro = "intro", Loss = "loss", Win = "win", Paid = "paid", Short = "short";
        /// Napis dla kogos, kto trzyma spacje, a filmu jeszcze nie widzial
        public const string Locked = "Watch it once to skip it next time";
        /// Film po kolejnej splaconej normie: kazdy ma swoj zapis
        public static string PaidBy(int film) { return film <= 1 ? Paid : Paid + film; }
        const string Key = "CaveTest.seen.";
        /// Tylko dla testu: zapis w pamieci zamiast prawdziwego
        public static HashSet<string> Trial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() { Trial = null; }
        public static bool Seen(string film) { return Trial != null ? Trial.Contains(film) : PlayerPrefs.GetInt(Key + film, 0) == 1; }
        /// Film dobiegl konca. Zapis od razu na dysk, bo gracz moze zaraz wylaczyc gre
        public static void Done(string film) { if (Seen(film)) return; if (Trial != null) { Trial.Add(film); return; } PlayerPrefs.SetInt(Key + film, 1); PlayerPrefs.Save(); }
    }
}
