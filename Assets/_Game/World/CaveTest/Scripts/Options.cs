using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CaveTest
{
    /// Ustawienia gracza: tu sa zapisane i stad trafiaja do gry. Ekran z nimi rysuje MainMenu.
    /// Jakosc grafiki, VSync, limit klatek i licznik trzyma Gfx, wyglad postaci MinerLook, a klawisze Binds.
    public static class Options
    {
        const string Key = "CaveTest.opt."; static VolumeProfile post; static Camera cam; static float exposure;
        /// Ustawienia gracza dzialaja (jest menu). Bez niego, np. w scenach testowych innych osob, kod gracza zostaje przy swoich liczbach
        public static bool Live { get; private set; }

        // ---------- gra ----------
        public static float Fov; public static bool Shake, Hints;
        /// The look of what lies over the game: false = stone, true = thin strokes
        public static bool Thin { get { return MineYourBusiness.Core.Hud.Thin; } set { MineYourBusiness.Core.Hud.Thin = value; } }
        /// The tutorial with the narrator (Tutorial): is it on, and one bit for every step this player has heard in the game that runs. Not part of RESET
        public static bool Tutorial = true; public static int Lessons;
        /// The steps heard in the last games, "name=bits;name=bits", the newest at the end
        static string games = ""; const int Games = 40;
        // ---------- grafika ----------
        public static bool Grain;
        /// Jasnosc od -1 do 1, 0 = tak, jak zaprojektowano
        public static float Bright;
        // ---------- dzwiek ----------
        /// Glosnosc 0-1. Glowna dziala na wszystko sama; przez Effects i Music kazdy skrypt mnozy glosnosc swoich dzwiekow
        public static float Master, Effects, Music; public static bool Quiet;
        // ---------- sterowanie ----------
        public static float Sense; public static bool Invert;

        static Options() { Defaults(); }
        static void Defaults() { for (int i = 0; i < 4; i++) Reset(i, false); }
        /// Przywraca jedna strone ustawien: 0 gra, 1 grafika, 2 dzwiek, 3 sterowanie
        public static void Reset(int page, bool use = true)
        {
            if (page == 0) { Fov = 75; Shake = Hints = true; Thin = false; if (use) Gfx.Counter = true; }
            if (page == 1) { Grain = true; Bright = 0; if (use) { Gfx.VSync = true; Gfx.Cap = Gfx.Render = 0; } }
            if (page == 2) { Master = Effects = Music = 1; Quiet = true; if (use) MineYourBusiness.Core.VoiceOptions.Reset(); }
            if (page == 3) { Sense = 1; Invert = false; if (use) Binds.Reset(); }
            if (use) { Apply(); Save(); }
        }

        /// Wczytuje zapis i wlacza ustawienia na czas gry
        public static void Begin(VolumeProfile p, Camera c)
        {
            post = p; cam = c; Live = true; ColorAdjustments ca; exposure = p.TryGet(out ca) ? ca.postExposure.value : 0;
            Defaults(); Fov = Get("fov", Fov, 60, 100); Bright = Get("bright", Bright, -1, 1); Master = Get("master", Master, 0, 1); Effects = Get("effects", Effects, 0, 1); Music = Get("music", Music, 0, 1); Sense = Get("sense", Sense, .2f, 3);
            Shake = Get("shake", Shake); Hints = Get("hints", Hints); Thin = Get("thinhud", Thin); Grain = Get("grain", Grain); Quiet = Get("quiet", Quiet); Invert = Get("invert", Invert); games = PlayerPrefs.GetString(Key + "lessongames", "");
            // up to 0.13.1 the tutorial switched "tutorial" off after the last step and when it was skipped, so that one says nothing about what the player wants
            Tutorial = Get("tutorialon", true);
            Binds.Load(); Apply();
        }
        public static void End() { Save(); AudioListener.volume = Silent ? 0 : 1; post = null; cam = null; Live = false; }

        public static void Apply()
        {
            if (!cam || !post) return; cam.fieldOfView = Fov;
            ColorAdjustments ca; if (post.TryGet(out ca)) ca.postExposure.Override(exposure + Bright); FilmGrain fg; if (post.TryGet(out fg)) fg.active = Grain; Hear();
        }
        /// Test runs make no sound at all
        public static bool Silent;
        /// Co klatke, bo zalezy tez od tego, czy okno gry jest na wierzchu
        public static void Hear() { AudioListener.volume = Silent || Quiet && !Application.isFocused ? 0 : Master; }
        public static void Save()
        {
            Put("fov", Fov); Put("bright", Bright); Put("master", Master); Put("effects", Effects); Put("music", Music); Put("sense", Sense); Put("shake", Shake); Put("hints", Hints); Put("thinhud", Thin); Put("grain", Grain); Put("quiet", Quiet); Put("invert", Invert); Put("tutorialon", Tutorial); PlayerPrefs.SetString(Key + "lessongames", games);
            Binds.Save(); PlayerPrefs.Save();
        }
        /// The steps this player has heard in that game, 0 = a new one
        public static int HeardIn(string game) { return HeardIn(games, game); }
        public static void Remember(string game, int steps) { games = With(games, game, steps); }
        public static int HeardIn(string all, string game)
        {
            int steps; foreach (var one in all.Split(';')) { int at = one.LastIndexOf('='); if (at > 0 && one.Substring(0, at) == game && int.TryParse(one.Substring(at + 1), out steps)) return steps; } return 0;
        }
        /// The list with that game as its newest. The oldest ones drop out.
        public static string With(string all, string game, int steps)
        {
            var rest = all.Split(';').Where(s => s.Length > 0 && !s.StartsWith(game + "=")).ToList(); rest.Add(game + "=" + steps); return string.Join(";", rest.Skip(Mathf.Max(0, rest.Count - Games)).ToArray());
        }
        static float Get(string n, float d, float lo, float hi) { return Mathf.Clamp(PlayerPrefs.GetFloat(Key + n, d), lo, hi); }
        static bool Get(string n, bool d) { return PlayerPrefs.GetInt(Key + n, d ? 1 : 0) == 1; }
        static void Put(string n, float v) { PlayerPrefs.SetFloat(Key + n, v); }
        static void Put(string n, bool v) { PlayerPrefs.SetInt(Key + n, v ? 1 : 0); }
    }

    /// Klawisze wybrane przez gracza. W kodzie zostaja klawisze domyslne (np. Key.E), a Inp pyta tutaj, ktory naprawde sprawdzic.
    /// Zmiana zawsze zamienia dwa klawisze miejscami, wiec dwie rzeczy nigdy nie trafia na jeden klawisz.
    public static class Binds
    {
        const string Key_ = "CaveTest.keys"; static readonly Dictionary<Key, Key> map = new Dictionary<Key, Key>();
        /// Klawisze, ktore mozna zmienic w menu
        public static readonly KeyValuePair<Key, string>[] List =
        {
            Row(Key.W, "MOVE FORWARD"), Row(Key.S, "MOVE BACK"), Row(Key.A, "MOVE LEFT"), Row(Key.D, "MOVE RIGHT"), Row(Key.LeftShift, "RUN"), Row(Key.Space, "JUMP"),
            Row(Key.E, "USE, PICK UP"), Row(Key.T, "HELMET LAMP"), Row(Key.G, "DYNAMITE"), Row(Key.M, "MAP"), Row(Key.Q, "MAP FLOOR")
        };
        /// To samo w grze sieciowej: nie ma tam dynamitu, a jest kucanie, karta zdrowia i wyciaganie klow pajaka; rzeczy trzyma prawy przycisk, a Q rzuca (na mapie dalej zmienia pietro)
        public static readonly KeyValuePair<Key, string>[] Net = List.Where(b => b.Key != Key.G).Select(b => b.Key == Key.E ? Row(Key.E, "USE") : b.Key == Key.Q ? Row(Key.Q, "THROW, FLOOR") : b).Concat(new[] { Row(Key.LeftCtrl, "CROUCH"), Row(Key.B, "CHECK WOUNDS"), Row(Key.F, "LEFT HAND"), Row(Key.G, "BACKPACK"), Row(Key.X, "PULL OUT FANG"), Row(Key.V, "TALK, MUTE MIC"), Row(Key.Digit1, "TOOL SLOT 1"), Row(Key.Digit2, "TOOL SLOT 2"), Row(Key.Digit3, "TOOL SLOT 3"), Row(Key.N, "SKIP TUTORIAL PART") }).ToArray();
        /// Rosnie po kazdej zmianie klawiszy, zeby napisy wiedzialy, kiedy sie odswiezyc
        public static int Stamp { get; private set; }
        static KeyValuePair<Key, string> Row(Key k, string n) { return new KeyValuePair<Key, string>(k, n); }

        public static Key Of(Key k) { Key to; return map.TryGetValue(k, out to) ? to : k; }
        /// Te klawisze maja stale znaczenie: menu, licznik, jakosc, zatwierdzanie
        public static bool Free(Key k) { return k != Key.None && k != Key.Escape && k != Key.Enter && k != Key.NumpadEnter && k != Key.F7 && k != Key.F8 && k != Key.F9 && k != Key.LeftMeta && k != Key.RightMeta && k != Key.PrintScreen; }
        public static bool Set(Key action, Key to)
        {
            if (!Free(to)) return false; var was = Of(action); if (was == to) return true;
            var other = to; foreach (var p in map) if (p.Value == to) other = p.Key; Put(action, to); Put(other, was); Stamp++; return true;
        }
        static void Put(Key action, Key to) { if (action == to) map.Remove(action); else map[action] = to; }
        public static void Reset() { map.Clear(); Stamp++; }

        /// Nazwa klawisza do napisow, zgodna z ukladem klawiatury gracza
        public static string Name(Key action)
        {
            var k = Of(action); string s = Keyboard.current != null ? Keyboard.current[k].displayName : null; return (string.IsNullOrEmpty(s) ? k.ToString() : s).ToUpperInvariant().Replace("CONTROL", "CTRL");
        }
        /// Podpowiedzi w grze maja wpisane [E]
        public static string Fix(string hint) { return map.Count == 0 || hint == null ? hint : hint.Replace("[E]", "[" + Name(Key.E) + "]"); }

        public static void Save() { PlayerPrefs.SetString(Key_, string.Join(" ", map.Select(p => p.Key + ">" + p.Value))); }
        public static void Load()
        {
            map.Clear(); Stamp++; foreach (var s in PlayerPrefs.GetString(Key_, "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) { var p = s.Split('>'); Key a, b; if (p.Length == 2 && Enum.TryParse(p[0], out a) && Enum.TryParse(p[1], out b) && Free(b)) map[a] = b; }
            // uszkodzony zapis (klawisz uzyty dwa razy albo zgubiony) = klawisze domyslne
            if (!new HashSet<Key>(map.Keys).SetEquals(map.Values) || map.Values.Distinct().Count() != map.Count) map.Clear();
        }
    }
}
