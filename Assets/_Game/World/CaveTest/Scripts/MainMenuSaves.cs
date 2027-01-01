using System;
using System.Collections.Generic;
using System.Globalization;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// Strona po PLAY i HOST GAME: wszystkie zapisy tego komputera, najnowszy pierwszy i od razu wybrany, a po lewej NEW GAME. Bez zapisow jej nie ma i gra rusza od razu.
    /// Pliki czyta SaveFiles, a zapisuje i wczytuje DayManager.Save. Wczytana gra zaczyna sie w lobby bez intra.
    public partial class MainMenu
    {
        const int SavesSeen = 6; const float SavesX = 620, SavesY = 150, SaveH = 92, SaveBy = 102, DropW = 62, AskFor = 4;
        List<SaveGame> saves = new List<SaveGame>(); /* z HOST GAME: po wyborze ekipa zbiera sie w poczekalni */ bool crew; SaveGame chosen; int top; string doomed; float doomedAt = -99;

        void Choose(bool crew)
        {
            this.crew = crew; chosen = null; top = 0; doomed = null; net.Forget(); saves = SaveFiles.All(); if (saves.Count == 0) { Go(null); return; } Show(Page.Saves);
        }
        /// save = null: nowa gra
        void Go(SaveGame save)
        {
            chosen = save; if (net.Connection.DirectOnly) { Host(crew); return; }
            // PLAY otwiera zapis tak, jak ostatnio w niego grano. Przez internet: od razu po nowy kod. Nie wiadomo jak: pyta
            string how = crew ? "" : save == null ? "alone" : How(save.id); if (how == "alone" || how == "lan") { Host(how == "lan"); return; }
            net.Forget(); Show(Page.Host); if (how == "net") OpenLine();
        }
        void SavesBack() { Show(Page.Title); Find(crew ? "HOST GAME" : "PLAY"); }
        void SaveRows()
        {
            foreach (var s in saves) { var save = s; rows.Add(new Row { name = save.id, save = save, act = () => Go(save) }); }
            Button("NEW GAME", () => Go(null)); Button("BACK", Back);
        }
        /// A i D przechodza miedzy lista a przyciskami po lewej
        void SaveSide(bool left) { if (saves.Count == 0) return; if (left == pick >= saves.Count) return; pick = left ? saves.Count : top; Sound(tick); }
        /// Kolko myszy przewija liste
        void SaveWheel(float by) { int to = pick + (by > 0 ? -1 : 1); if (by == 0 || pick >= saves.Count || to < 0 || to >= saves.Count) return; pick = to; Sound(tick); }
        /// Delete albo krzyzyk: pierwszy raz pyta, drugi raz kasuje
        void Drop(int i)
        {
            if (i < 0 || i >= saves.Count) return; pick = i; string id = saves[i].id; if (!Asked(id)) { doomed = id; doomedAt = Time.unscaledTime; Sound(press); return; }
            SaveFiles.Delete(id); PlayerPrefs.DeleteKey(HowKey + id); doomed = null; Knock(); saves = SaveFiles.All(); if (saves.Count == 0) { SavesBack(); return; } Show(Page.Saves); pick = Mathf.Min(i, saves.Count - 1);
        }
        bool Asked(string id) { return doomed == id && Time.unscaledTime - doomedAt < AskFor; }
        static Rect DropAt(Rect r) { return new Rect(r.xMax - DropW, r.y, DropW, r.height); }

        void SaveLay()
        {
            if (pick < saves.Count) top = Mathf.Clamp(top, pick - SavesSeen + 1, pick); top = Mathf.Clamp(top, 0, Mathf.Max(0, saves.Count - SavesSeen)); float wide = Mathf.Min(620, W - SavesX - 40), y = 326;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i]; if (r.save != null) { r.at = i >= top && i < top + SavesSeen ? new Rect(SavesX, SavesY + (i - top) * SaveBy, wide, SaveH) : new Rect(-9999, 0, 0, 0); continue; }
                bool back = r.name == "BACK"; r.at = new Rect(71, y, back ? 330 : PlateW, back ? 50 : 80); y += r.at.height + 12;
            }
        }
        void SavePage()
        {
            float wide = Mathf.Min(620, W - SavesX - 40); Stone.Text(new Rect(SavesX + 4, 88, wide, 44), "SAVED GAMES", 34, Stone.Cream, true); Stone.Text(new Rect(SavesX, 88, wide - 6, 44), saves.Count.ToString(), 34, Stone.Amber, true, TextAnchor.MiddleRight);
            foreach (var r in rows) if (r.save != null && r.at.width > 0) Saved_(r);
            int under = saves.Count - top - SavesSeen; string more = (top > 0 ? top + " newer above" : "") + (top > 0 && under > 0 ? "     " : "") + (under > 0 ? under + " older below" : ""); Stone.Text(new Rect(SavesX, SavesY + SavesSeen * SaveBy, wide - 6, 28), more, 18, Dim, anchor: TextAnchor.MiddleRight);
        }
        void Saved_(Row r)
        {
            var s = r.save; var at = r.at; bool on = rows[pick] == r, ask = Asked(s.id); Stone.Slab(Grow(at, on ? Edge : 0), on ? "slab" : "slab_dark"); if (on) Stone.Picture("marker", new Rect(at.x + 12, at.center.y - 9, 18, 18));
            float x = at.x + 42, w = at.width - 42 - DropW; var up = new Rect(x, at.y + 12, w, 36); var low = new Rect(x, at.y + 50, w, 26);
            Stone.Text(up, "DAY " + s.day, 29, on ? Stone.Amber : Stone.Cream, true);
            if (ask) Stone.Text(low, "Delete it for good? Once more to confirm.", 18, Red); else { Stone.Text(up, When(s.Time), 18, Stone.Soft, anchor: TextAnchor.MiddleRight); Stone.Text(low, Story(s), 18, Stone.Cream); if (!s.fresh) Stone.Text(low, "$" + (s.cash + s.ore), 20, Stone.Amber, anchor: TextAnchor.MiddleRight); }
            var x_ = DropAt(at); bool over = x_.Contains(mouse); Stone.Text(x_, "X", 24, ask || over ? Red : Dim, true, TextAnchor.MiddleCenter);
        }
        /// Druga linia zapisu: norma i ile dni zostalo
        static string Story(SaveGame s)
        {
            if (s.fresh) return s.lost > 1 ? "Quota missed " + s.lost + " times. Starts over." : "Quota missed. Starts over."; string q = "Quota " + (s.round + 1) + ": ";
            return s.paid ? q + "paid" : q + "$" + s.earned + " of $" + s.target + ", " + (s.daysLeft <= 0 ? "due now" : s.daysLeft == 1 ? "last day" : s.daysLeft + " days left");
        }
        static string When(DateTime t)
        {
            var c = CultureInfo.InvariantCulture; int days = (DateTime.Now.Date - t.Date).Days; return days == 0 ? "Today " + t.ToString("HH:mm", c) : days == 1 ? "Yesterday " + t.ToString("HH:mm", c) : t.ToString(t.Year == DateTime.Now.Year ? "d MMM HH:mm" : "d MMM yyyy", c);
        }
        void SaveHelp(Row now, float foot)
        {
            string a = now.name == "BACK" ? "Back to the main menu." : now.save == null ? "A new crew with a new debt." : now.save.fresh ? "Day one again, with nothing." : "Goes on in the lobby, where you left it.", b = now.save == null ? "Your saved games stay as they are." : crew ? "Your friends join you in it." : How(now.save.id) == "net" ? "You get a new code for your friends." : "The game saves itself at home.";
            Txt(new Rect(74, foot - 2, 540, 28), a, text, Cream); if (now.name != "BACK") Txt(new Rect(74, foot + 24, 540, 28), b, text, Dim);
        }
        /// Menu pod Esc u gospodarza: czy wyjscie teraz cos kosztuje
        void SaveLine(float y)
        {
            var d = GameServices.Day as DayManager; if (!d || !d.Saves) return; bool safe = d.SavesNow;
            Txt(new Rect(74, y, 900, 28), safe ? "The game saves itself. Leaving is safe now." : "Leave now and you lose everything since the lobby" + (d.SavedAt != "" ? ", saved at " + d.SavedAt + "." : "."), text, safe ? Dim : Amber);
        }
    }
}
