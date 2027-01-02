using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// Zloty przycisk UPDATE w prawym dolnym rogu menu glownego. Jest tylko wtedy, gdy wyszla nowsza wersja; pobieranie i podmiane robi Updater.
    /// Jedno klikniecie: pobiera, sprawdza, wylacza gre i wlacza nowa. Kto w tym czasie zacznie grac, gra spokojnie dalej: po powrocie do menu czeka RESTART.
    public partial class MainMenu
    {
        static bool UpdateBusy { get { return Updater.State == Updater.Phase.Downloading || Updater.State == Updater.Phase.Unpacking || Updater.State == Updater.Phase.Restarting; } }

        void UpdateRow()
        {
            if (Updater.State == Updater.Phase.None) return;
            rows.Add(new Row { name = "UPDATE", side = true, text = UpdateText, full = () => UpdateBusy ? Updater.Progress : 0, act = () => { if (Updater.State == Updater.Phase.Ready) UpdateNow(); else Updater.Go(); } });
        }
        static string UpdateText()
        {
            switch (Updater.State)
            {
                case Updater.Phase.Downloading: return "DOWNLOADING " + (int)(Updater.Progress * 100) + "%"; case Updater.Phase.Unpacking: return "UNPACKING..."; case Updater.Phase.Ready: return "RESTART TO UPDATE"; case Updater.Phase.Restarting: return "RESTARTING...";
                default: return Updater.ByHand ? "GET VERSION " + Updater.Number : Updater.Trouble != "" ? "TRY AGAIN: " + Updater.Number : "UPDATE TO " + Updater.Number;
            }
        }
        /// Co klatke w menu: pyta o nowa wersje, dostawia przycisk i po pobraniu od razu wlacza gre od nowa
        void Updates()
        {
            if (!net || !title || page != Page.Title || leave >= 0) return; Updater.Look();
            if (Updater.State != Updater.Phase.None && !rows.Exists(r => r.side)) UpdateRow();
            if (Updater.State == Updater.Phase.Ready && Updater.Eager) UpdateNow();
        }
        static string ByHandHelp { get { return Application.platform == RuntimePlatform.OSXPlayer ? "Enter opens the download page. Put the new game into Applications." : "Enter opens the download page. Unpack the zip over the game."; } }
        void UpdateNow() { if (Updater.Restart()) Quit(); }
        /// Pod tabliczkami, gdy wybrany jest UPDATE
        void UpdateHelp(float foot)
        {
            string a, b; bool bad = Updater.Trouble != "" && Updater.State == Updater.Phase.Offer; string mb = " of " + Mathf.CeilToInt(Updater.Size / 1048576f) + " MB";
            if (bad) { a = Updater.Trouble; b = Updater.ByHand ? ByHandHelp : "Nothing was changed. Enter tries again."; }
            else if (Updater.State == Updater.Phase.Downloading) { a = Mathf.FloorToInt(Updater.Progress * Updater.Size / 1048576f) + mb + ". The game restarts by itself."; b = "You can play in the meantime. Then it waits for you here."; }
            else if (Updater.State == Updater.Phase.Unpacking) { a = "Almost there. The game restarts by itself."; b = "Settings stay as they are."; }
            else if (Updater.State == Updater.Phase.Ready) { a = "Version " + Updater.Number + " is ready."; b = "The game closes and opens again."; }
            else if (Updater.State == Updater.Phase.Restarting) { a = "The game closes and opens again."; b = "Give it a few seconds."; }
            else if (Updater.ByHand) { a = "Version " + Updater.Number + " is out."; b = ByHandHelp; }
            else { a = "One click: downloads it and restarts the game."; b = "The whole crew needs the same version."; }
            Txt(new Rect(74, foot - 2, 900, 28), a, text, bad ? Red : Cream); Txt(new Rect(74, foot + 24, 900, 28), b, text, Dim);
        }
    }
}
