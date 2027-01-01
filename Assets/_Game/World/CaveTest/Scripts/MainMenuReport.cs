using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CaveTest
{
    /// Zglaszanie bledow i licznik graczy. Przycisk REPORT A BUG stoi w prawym gornym rogu menu glownego i menu pod Esc, nad nim liczba grajacych (gdy jest znana).
    /// Strona: po prawej pole na opis i wszystko, co z nim pojdzie. Wysyla BugReport, liczy Headcount, a serwer jest nasz (Core/Hotline).
    public partial class MainMenu
    {
        const int TextSize = 21, TextLine = 27, TextRows = 9; Page reportFrom; string wrapped; float wrapWide; List<string> wrap = new List<string>();
        /// Wybrane jest pole na opis: litery ida do niego, Enter zaczyna nowa linie, a po menu chodza strzalki
        bool Writing { get { return page == Page.Report && rows.Count > 0 && rows[pick].name == "TEXT"; } }

        void ReportButton() { if (Hotline.Instance) rows.Add(new Row { name = "REPORT A BUG", corner = true, act = () => { reportFrom = page; BugReport.Prepare(); Show(Page.Report); } }); }
        void ReportBack() { Show(reportFrom); Find("REPORT A BUG"); }
        void ReportRows()
        {
            rows.Add(new Row { name = "TEXT", box = true }); rows.Add(new Row { name = "SEND", text = () => BugReport.State == BugReport.Phase.Sending ? "SENDING..." : BugReport.State == BugReport.Phase.Sent ? "SENT" : "SEND", act = BugReport.Send });
            rows.Add(new Row { name = "ERRORS", text = () => "WITH GAME ERRORS: " + (BugReport.WithErrors ? "YES" : "NO"), act = () => { if (BugReport.State != BugReport.Phase.Sending) BugReport.WithErrors = !BugReport.WithErrors; } }); Button("BACK", Back);
        }
        static Rect TextAt { get { return new Rect(620, 132, Mathf.Min(620, W - 660), 276); } }
        void ReportLay()
        {
            float y = 326; foreach (var r in rows) { if (r.box) { r.at = TextAt; continue; } float h = r.name == "SEND" ? 80 : r.name == "BACK" ? 50 : 60; r.at = new Rect(71, y, r.name == "BACK" ? 330 : PlateW, h); y += h + 12; }
        }
        void ReportEdit()
        {
            var k = Keyboard.current; if (k == null) return; float t = Time.unscaledTime; if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) BugReport.Put("\n");
            if (k.backspaceKey.wasPressedThisFrame) { BugReport.Erase(); eraseAt = t + .4f; } else if (k.backspaceKey.isPressed && t >= eraseAt) { BugReport.Erase(); eraseAt = t + .04f; }
            if ((k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed || k.leftMetaKey.isPressed || k.rightMetaKey.isPressed) && k.vKey.wasPressedThisFrame) BugReport.Put(GUIUtility.systemCopyBuffer);
        }

        // ---------- rysowanie ----------
        void ReportPage()
        {
            var at = TextAt; bool on = Writing, empty = BugReport.Text == ""; float wide = at.width; Stone.Text(new Rect(at.x + 4, 76, wide, 44), "WHAT HAPPENED?", 34, Stone.Cream, true); Stone.Text(new Rect(at.x, 76, wide - 6, 44), BugReport.Text.Length + " / " + BugReport.Longest, 20, BugReport.Text.Length == BugReport.Longest ? Stone.Amber : Stone.Soft, anchor: TextAnchor.MiddleRight);
            Frame(at, on ? Amber : new Color(Cream.r, Cream.g, Cream.b, .25f)); string caret = on && Mathf.Repeat(Time.unscaledTime, 1) < .55f ? "_" : ""; float x = at.x + 20, y = at.y + 17;
            if (empty)
            {
                Stone.Text(new Rect(x, y, wide, TextLine), caret, TextSize, Stone.Cream); bool sent = BugReport.State == BugReport.Phase.Sent; Stone.Text(new Rect(x, y + TextLine, wide, TextLine), sent ? "Sent. Thank you!" : "What did you do, and what went wrong?", TextSize, sent ? Stone.Amber : Dim);
                Stone.Text(new Rect(x, y + TextLine * 2, wide, TextLine), sent ? "You can write another one." : "Want an answer? Add your Discord name.", TextSize, Dim);
            }
            else
            {
                if (wrapped != BugReport.Text || wrapWide != wide) { wrapped = BugReport.Text; wrapWide = wide; Wrap(wrapped, wide - 44, wrap); }
                int from = Mathf.Max(0, wrap.Count - TextRows); for (int i = from; i < wrap.Count; i++) Stone.Text(new Rect(x, y + (i - from) * TextLine, wide, TextLine), wrap[i] + (i == wrap.Count - 1 ? caret : ""), TextSize, Stone.Cream);
            }
            // wszystko, co pojdzie razem z opisem
            float foot = at.yMax + 20; Stone.Text(new Rect(at.x + 4, foot, wide, 30), "SENT WITH IT", 22, Stone.Cream, true); foot += 32; foreach (var s in BugReport.Facts) { Small(at.x + 4, foot, wide, s, 17, Stone.Soft); foot += 22; }
            foot += 10; var all = BugReport.Errors; Small(at.x + 4, foot, wide, !BugReport.WithErrors ? "Errors of the game stay here." : all.Length == 0 ? "The game has seen no errors." : "Last errors of the game:", 17, Stone.Cream); foot += 23; if (BugReport.WithErrors) foreach (var s in all) { Small(at.x + 4, foot, wide, s, 14, Dim); foot += 18; }
        }
        /// Ciemne pole z cienka ramka. Kamien tej wysokosci bylby rozciagniety, a tekst na nim nieczytelny
        static void Frame(Rect r, Color c) { Box(r, new Color(.11f, .09f, .08f)); Box(new Rect(r.x, r.y, r.width, 2), c); Box(new Rect(r.x, r.yMax - 2, r.width, 2), c); Box(new Rect(r.x, r.y, 2, r.height), c); Box(new Rect(r.xMax - 2, r.y, 2, r.height), c); }
        /// Jedna linia, pomniejszona, gdy sie nie miesci
        static void Small(float x, float y, float wide, string s, int size, Color c) { while (size > 9 && Stone.Wide(s, size) > wide - 8) size--; Stone.Text(new Rect(x, y, wide, size + 6), s, size, c); }
        static void Wrap(string s, float wide, List<string> into)
        {
            into.Clear(); foreach (var part in s.Split('\n'))
            {
                string line = ""; foreach (char c in part)
                {
                    if (line == "" || Stone.Wide(line + c, TextSize) <= wide) { line += c; continue; }
                    // lamie po ostatniej spacji, a slowo dluzsze niz linia w srodku
                    int cut = c == ' ' ? -1 : line.LastIndexOf(' '); if (cut > 0) { into.Add(line.Substring(0, cut)); line = line.Substring(cut + 1) + c; } else { into.Add(line); line = c == ' ' ? "" : c.ToString(); }
                }
                into.Add(line);
            }
        }
        void ReportHelp(Row now, float foot)
        {
            string a = "Your report goes straight to the people", b = "who make this game."; var c = Cream; if (BugReport.State == BugReport.Phase.Failed) { a = BugReport.Trouble; b = "Your text is still here."; c = Red; } else if (BugReport.State == BugReport.Phase.Sending) { a = "On its way..."; b = ""; }
            else if (BugReport.State == BugReport.Phase.Sent) { a = "It is with us. Thank you!"; b = ""; c = Amber; } else if (now.name == "SEND" && !BugReport.Ready) { a = "Write a few words first."; b = ""; } else if (now.name == "ERRORS") { a = "They help us find the bug. Names, folders,"; b = "addresses and codes are cut out."; }
            Txt(new Rect(74, foot - 2, 540, 28), a, text, c); if (b != "") Txt(new Rect(74, foot + 24, 540, 28), b, text, Dim);
        }
        /// Nad przyciskiem w rogu: ile osob ma teraz wlaczona gre
        void PlayersNow(float w) { int n = Headcount.Online; if (n < 0) return; string s = n == 1 ? "1 MINER PLAYING NOW" : n + " MINERS PLAYING NOW"; Stone.Picture("helmet_on", new Rect(w - 72 - Stone.Wide(s, 22) - 48, 42, 37, 30)); Stone.Text(new Rect(w - 372, 40, 300, 34), s, 22, Stone.Amber, anchor: TextAnchor.MiddleRight); }
    }
}
