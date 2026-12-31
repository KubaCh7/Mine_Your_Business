using System;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// Poczekalnia po HOST GAME: kod gry, kto juz jest i ilu graczy. Stoi tez u tych, ktorzy dolaczyli. Gospodarz klika START GAME i wtedy intro rusza u wszystkich naraz.
    /// Stan trzyma host (ICrewRoom). Gracze stoja juz w lobby za menu, ale nikt jeszcze nie chodzi.
    /// Kto dolaczy, gdy u innych leci intro, oglada je od poczatku. Kto dolaczy pozniej, wchodzi prosto do lobby.
    public partial class MainMenu
    {
        const string NickKey = "CaveTest.name";
        /// Najkrotszy film bez przewijania: wszystkie ujecia i wjazd winda (ostatnie ujecie czeka na platforme)
        static float FilmSeconds { get { float s = 5; for (var i = Shot.Home; i < Shot.Eyes; i++) s += IntroPlan.Length(i); return s; } }
        /// Imie gracza na liscie. Puste: host wpisze MINER i numer miejsca
        public readonly TermField Nick = new TermField { Max = DayManager.NameLength, Allowed = DayManager.NameSigns };
        /// Lobby juz stoi, ale nie wiadomo jeszcze, czy ekipa czeka, oglada intro, czy gra. since = od kiedy
        bool entering; float since, toldAt; string told;
        /// Wybrane jest pole z imieniem: litery naleza do niego, a po menu chodza strzalki
        bool Naming { get { return page == Page.Room && rows.Count > 0 && rows[pick].name == "NAME"; } }
        /// Od zbudowania lobby do pierwszej strony, filmu albo gry: czern. Pierwsza klatka lobby trwa ponad sekunde, wiec bez tego widac je zamiast poczekalni
        bool Blind { get { return net && Playing && entering && !On; } }
        bool Hosting { get { return net && net.Connection && net.Connection.Hosting; } }

        /// Lobby stoi i gracz w nim jest
        public void Enter(Game g)
        {
            game = g; g.front = this; title = false; leave = -1; Show(Page.None); Inp.shut = false; Game.Lock(true); since = Time.unscaledTime; told = null; entering = true; Settle();
        }
        /// Co dalej: poczekalnia, intro albo od razu gra. Pytane co klatke, dopoki nie wiadomo na pewno
        void Settle()
        {
            var room = GameServices.Room;
            // PLAY: film rusza od razu, a wiesc o nim idzie do innych, gdy tylko DayManager stanie
            if (intro) { if (!game.cut) Film(); if (room == null) return; room.StartGame(); intro = entering = false; return; }
            if (room == null) { if (page == Page.Room || !game) return; Hold(true); if (Time.unscaledTime - since > 3) Begin(false); return; }
            if (room.Waiting) { Hold(true); if (page == Page.None) Show(Page.Room); return; }
            // ustawienia otwarte z poczekalni tez sie zamykaja
            if (On) { if (page == Page.Settings) { Options.Save(); want = null; } Show(Page.None); Inp.shut = false; Game.Lock(true); }
            Begin(room.FilmAge >= 0 && room.FilmAge < FilmSeconds);
        }
        void Hold(bool on) { game.cut = on; if (game.player) game.player.locked = on; }
        void Begin(bool film)
        {
            entering = false; if (film) { Film(); return; } Hold(false); if (used) game.fade = 1; used = false;
        }
        void Film()
        {
            var g = game; used = false; if (Game.Intro == null) { Hold(false); g.fade = 1; return; } Hold(true); bool once = false;
            Action done = () => { if (once) return; once = true; if (!g) return; g.cut = false; if (g.player) g.player.locked = false; Game.Lock(true); };
            try { Game.Intro(g, done); } catch (Exception e) { Debug.LogException(e); done(); }
        }

        // ---------- strona ----------
        void RoomRows()
        {
            if (Hosting) Button("START GAME", () => { if (GameServices.Room != null) GameServices.Room.StartGame(); });
            rows.Add(new Row { name = "NAME", text = () => Nick.Text + (Naming && Mathf.Repeat(Time.unscaledTime, 1) < .55f ? "_" : "") });
            if (Hosting) CodeRow(); Button("SETTINGS", () => Open(0)); rows.Add(new Row { name = "BACK", text = () => "LEAVE", act = NetLeave });
        }
        /// Esc najpierw tylko wybiera LEAVE, bo wyjscie gospodarza konczy gre wszystkim
        void RoomBack() { if (rows[pick].name == "BACK") NetLeave(); else Find("BACK"); }
        /// Imie idzie do hosta od razu po wejsciu, a potem chwile po kazdej zmianie
        void Tell()
        {
            if (GameServices.Room == null || Nick.Text == told || told != null && Time.unscaledTime - toldAt < .25f) return;
            told = Nick.Text; toldAt = Time.unscaledTime; GameServices.Room.SetName(told); PlayerPrefs.SetString(NickKey, told);
        }
        void RoomHelp(Row now, float foot)
        {
            int n = GameServices.Room != null ? GameServices.Room.Count : 0; string a, b;
            if (now.name == "BACK") { a = Hosting ? "Leaving closes the game for everybody." : "Back to the main menu."; b = "Esc again leaves."; }
            else if (now.name == "NAME") { a = "This is how the crew sees you here."; b = "Up to " + DayManager.NameLength + " letters and digits."; }
            else if (!Hosting) { a = "Waiting for the host to start."; b = "The game begins for everybody at once."; }
            else { a = n < 2 ? "Nobody else is here yet. You can also start alone." : n < ConnectionManager.MaxPlayers ? n + " miners are ready. There is room for more." : "The crew is full."; b = "The game begins for everybody at once."; }
            Txt(new Rect(74, foot - 2, 900, 28), a, text, Cream); Txt(new Rect(74, foot + 24, 900, 28), b, text, Dim);
        }
        /// Prawa strona: kod na gorze, pod nim cztery miejsca
        void Roster(float w)
        {
            const float x = 620; float wide = Mathf.Min(620, w - x - 40); var room = GameServices.Room; int n = room != null ? room.Count : 0;
            var sign = new Rect(x, 88, wide, 140); Stone.Slab(sign); string code = net.Address; int size = 62; while (size > 24 && Stone.Wide(code, size, true) > wide - 100) size--;
            Stone.Text(new Rect(x + 50, 104, wide, 30), Hosting ? net.Connection.Online ? "CODE FOR YOUR FRIENDS" : "ADDRESS FOR YOUR FRIENDS" : "YOU ARE IN THE CREW OF", 20, Stone.Soft); Stone.Text(new Rect(x + 50, 136, wide, 74), code, size, Stone.Amber, true);
            Stone.Text(new Rect(x + 4, 262, wide, 44), "CREW", 34, Stone.Cream, true); Stone.Text(new Rect(x, 262, wide - 6, 44), n + " / " + ConnectionManager.MaxPlayers, 34, Stone.Amber, true, TextAnchor.MiddleRight);
            for (int i = 0; i < ConnectionManager.MaxPlayers; i++)
            {
                var r = new Rect(x, 326 + i * 84, wide, 72); ulong id = 0; string name = ""; bool here = room != null && room.Seat(i, out id, out name); Stone.Slab(r, here ? "slab" : "slab_dark", here ? 1 : .6f);
                Stone.Picture(here ? "helmet_on" : "helmet_off", new Rect(r.x + 32, r.y + 17, 47, 38), here ? 1 : .55f); if (!here) { Stone.Text(new Rect(r.x + 104, r.y, wide, r.height), "Free place", 21, Dim); continue; }
                bool me = GameServices.LocalBody != null && Mine(id), host = id == Unity.Netcode.NetworkManager.ServerClientId; Stone.Text(new Rect(r.x + 104, r.y, wide, r.height), name, 27, me ? Stone.Amber : Stone.Cream, true);
                Stone.Text(new Rect(r.x, r.y, wide - 34, r.height), host && me ? "HOST, YOU" : host ? "HOST" : me ? "YOU" : "", 20, Stone.Soft, anchor: TextAnchor.MiddleRight);
            }
        }
        static bool Mine(ulong id) { var m = Unity.Netcode.NetworkManager.Singleton; return m && m.LocalClientId == id; }
    }
}
