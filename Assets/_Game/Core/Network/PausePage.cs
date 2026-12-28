using System;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The small panel of the crew terminal in the game. It shows while the mouse is free (Esc) and sits in a corner,
    // so the game stays visible: back to the game, leave to the menu, and who is on the line.
    public sealed class PausePage : TermPage
    {
        public const int Wide = 220, Tall = 132;
        public const int ReturnRow = 0, LeaveRow = 1;

        // Set by the owner before every paint.
        public bool Hosting;
        public string Address = "";
        public int Crew = 1, Places = 4;

        public Action Resume, LeaveGame;

        public PausePage() : base("Crew terminal panel", TermTheme.Ice, Wide, Tall)
        {
            Rows = 2;
        }

        protected override void Draw()
        {
            Background();
            Header("CREW TERMINAL", null, Hosting ? "HOST" : "ON THE LINE");
            RowAt(ReturnRow, 6, 22, W - 12, 18, "RETURN TO GAME", null, "ESC", TermTone.Normal, Resume);
            RowAt(LeaveRow, 6, 41, W - 12, 18, "LEAVE TO MENU", null, null, TermTone.Normal, LeaveGame);
            C.Box(Pad, 64, W - 2 * Pad, 1, T.Dark);
            C.Text(Pad, 70, Hosting ? "YOUR LAN ADDRESS" : "CONNECTED TO", T.Mid);
            C.Text(Pad, 81, Address, T.Pale, 2);
            C.Text(Pad, 103, "CREW " + Crew + "/" + Places, T.Ink);
            for (int i = 0; i < Places; i++)
            {
                // One helmet for every place, lit when a miner is in it.
                int x = W - Pad - Places * 13 + i * 13 + 3;
                Color32 c = i < Crew ? T.Warn : T.Dark;
                C.Box(x + 1, 102, 8, 4, c);
                C.Box(x, 106, 10, 2, c);
            }
            Footer("W/S ROW   E GO   CLICK", null);
            C.Frame(0, 0, W, H, T.Mid);
        }
    }
}
