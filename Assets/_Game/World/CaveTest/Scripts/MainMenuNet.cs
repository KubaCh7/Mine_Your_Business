using System;
using System.Linq;
using MineYourBusiness.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CaveTest
{
    /// Menu glowne w scenie Main: to samo menu, ale stoi, zanim jest gracz i lobby, a jego przyciski zakladaja gre i dolaczaja do gry.
    /// Miejsce dla scenki i polaczenie daje NetMenu. Bez NetMenu (solo) nic z tego pliku nie dziala.
    public partial class MainMenu
    {
        NetMenu net; bool intro, wait, used; float callAt = -1, eraseAt; Keyboard typing;
        /// Pole adresu na stronie JOIN GAME
        public readonly TermField Address = new TermField { Text = "127.0.0.1" };

        public static MainMenu Create(NetMenu n)
        {
            var m = n.gameObject.AddComponent<MainMenu>(); m.net = n; m.Setup(n.transform); m.Address.Allowed = "0123456789.ABCDEFGHIJKLMNOPQRSTUVWXYZ"; m.Address.Text = PlayerPrefs.GetString("CaveTest.join", ""); m.Nick.Text = PlayerPrefs.GetString(NickKey, ""); return m;
        }

        bool Playing { get { return game && game.gameObject.activeInHierarchy; } }
        bool Calling { get { return net && net.Connection && net.Connection.State == ConnectionManager.Phase.Connecting; } }
        /// Czerwona linia pod tabliczkami albo null
        public string Error { get { return !net || !net.Connection || net.Connection.State != ConnectionManager.Phase.Menu || net.Connection.Message == "" ? null : net.Connection.Message.ToUpperInvariant(); } }
        /// Ekran pracownika (karta zdrowia) sam zamyka sie na Esc
        static bool Reading { get { var b = GameServices.LocalBody; return b != null && b.EscTaken; } }

        // ---------- przebieg ----------
        void NetTitle()
        {
            game = null; title = true; leave = -1; intro = used = entering = false; shown = Time.unscaledTime; if (!scene) scene = MenuScene.Create(net.Stage.look); scene.View(net.Stage.cam);
            // kto stracil polaczenie albo sie nie dodzwonil, wraca na strone z adresem i widzi dlaczego
            Show(Page.Title); if (Error != null && net.Joined != "") Dial();
        }
        /// Kod dziala tylko, dopoki trwa gra, wiec stary znika z pola. Adres w sieci domowej zostaje
        void Dial() { stale = ConnectionManager.LooksLikeCode(Address.Text); if (Error == null && stale) Address.Clear(); Show(Page.Join); }
        /// W polu stoi kod gry, ktora sie skonczyla. Enter probuje jeszcze raz, a pierwsza litera albo wklejenie zaczyna nowy kod
        bool stale; void Renew() { if (stale && page == Page.Join) Address.Clear(); stale = false; }
        /// Scenka znika, bo zaraz powstanie lobby
        public void Strike() { title = false; Updater.Eager = false; if (scene) DestroyImmediate(scene.gameObject); scene = null; }
        /// room = HOST GAME: ekipa zbiera sie w poczekalni (MainMenuRoom). PLAY zaczyna od razu
        void Host(bool room) { wait = room; Play(); }
        void NetStart()
        {
            leave = -1; intro = !wait && chosen == null; used = true; var save = chosen ?? SaveFiles.New(); shared = wait; if (!net.Host(wait, save)) { NetTitle(); return; }
            if (save != null && !net.Connection.DirectOnly) PlayerPrefs.SetString(HowKey + save.id, net.Connection.Online ? "net" : wait ? "lan" : "alone");
        }
        /// Jak ostatnio grano w ten zapis: "net" (kod), "lan" (adres), "alone", a "" = nie wiadomo (zapis sprzed tej wersji)
        const string HowKey = "CaveTest.how."; static string How(string id) { return PlayerPrefs.GetString(HowKey + id, ""); }
        /// Gospodarz zaprosil ekipe (HOST GAME). Bez tego gra jest dla jednego i menu nie pokazuje adresu
        bool shared;
        void Join() { if (Calling || Address.Text == "") return; used = true; PlayerPrefs.SetString("CaveTest.join", Address.Text); callAt = Time.unscaledTime; net.Join(Address.Text); }
        void NetLeave() { entering = false; Options.Save(); Show(Page.None); net.Leave(); }

        // ---------- strona z adresem ----------
        void NetRows()
        {
            if (page == Page.Title)
            {
                Button("PLAY", () => Choose(false)); rows.Add(new Row { name = "HOST GAME", help = "Open your own shaft. Up to 3 friends can join.", act = () => Choose(true) }); rows.Add(new Row { name = "JOIN GAME", help = "Go down with a crew that is already in the lobby.", act = () => { net.Forget(); Dial(); } });
                Button("SETTINGS", () => Open(0)); Button("EXIT", Quit); ReportButton(); UpdateRow();
            }
            if (page == Page.Host)
            {
                rows.Add(new Row { name = "INTERNET", text = () => Opening ? "OPENING..." : "OVER THE INTERNET", full = () => Opening ? (Time.unscaledTime - callAt) / 12 : 0, help = "Friends anywhere join with a short code. Nobody has to set up a router.", act = OpenLine });
                rows.Add(new Row { name = "LOCAL", text = () => "LOCAL NETWORK", help = "Friends in the same house join with your address. Works without internet.", act = () => { if (!Opening) Host(true); } });
                if (!crew) rows.Add(new Row { name = "ALONE", help = "Only you. No code and no waiting room.", act = () => { if (!Opening) Host(false); } });
                rows.Add(new Row { name = "BACK", text = () => Opening ? "CANCEL" : "BACK", act = Back });
            }
            if (page == Page.Room) RoomRows(); if (page == Page.Report) ReportRows(); if (page == Page.Saves) SaveRows(); if (page != Page.Join) return;
            rows.Add(new Row { name = "ADDRESS", text = () => Address.Text + (!Calling && Mathf.Repeat(Time.unscaledTime, 1) < .55f ? "_" : ""), act = Join });
            rows.Add(new Row { name = "JOIN", text = () => Calling ? "CALLING..." : "JOIN", full = () => Calling ? (Time.unscaledTime - callAt) / net.CallTime() : 0, act = Join }); rows.Add(new Row { name = "BACK", text = () => Calling ? "CANCEL" : "BACK", act = Back });
        }
        /// Esc albo BACK: najpierw konczy dzwonienie, potem wraca do tabliczek
        void Hang() { if (Calling) { net.Leave(); return; } net.Forget(); Show(Page.Title); Find("JOIN GAME"); }

        // ---------- strona HOST GAME: przez internet (kod) albo w sieci lokalnej (adres) ----------
        bool Opening { get { return net && net.Connection && net.Connection.Opening; } }
        async void OpenLine()
        {
            if (Opening) return; net.Forget(); callAt = Time.unscaledTime; bool ok = await net.Connection.OpenLineAsync(); if (!this) return; if (ok && page == Page.Host && leave < 0) Host(true); else if (ok) net.Connection.CancelLine();
        }
        /// Esc albo BACK: najpierw przerywa otwieranie linii, potem wraca do tabliczek
        void HostBack() { if (Opening) { net.Connection.CancelLine(); return; } net.Forget(); if (saves.Count > 0) { Show(Page.Saves); if (chosen == null || !Find(chosen.id)) Find("NEW GAME"); } else SavesBack(); }
        /// W menu pod Esc: kod gry do schowka
        void CodeRow()
        {
            if (!net.Connection || !net.Connection.Online && page != Page.Room) return; float at = -9; rows.Add(new Row { name = "COPY CODE", text = () => Time.unscaledTime - at < 1.5f ? "COPIED" : "COPY CODE", act = () => { GUIUtility.systemCopyBuffer = net.Address; at = Time.unscaledTime; } });
        }

        // ---------- rozmowa glosowa w ustawieniach dzwieku ----------
        void VoiceRows()
        {
            Choice("VOICE CHAT", "Open: the crew always hears you, " + Binds.Name(Key.V) + " mutes. Hold: only while you hold " + Binds.Name(Key.V) + ".", new[] { "OPEN MIC", "HOLD TO TALK", "OFF" }, () => (int)VoiceOptions.Mode, i => VoiceOptions.Mode = (TalkMode)i); Func<bool> off = () => VoiceOptions.Mode == TalkMode.Off;
            Slider("VOICES", "How loud the rest of the crew is.", 0, 2, .1f, () => VoiceOptions.Hear, v => VoiceOptions.Hear = v, v => (v * 100).ToString("0") + "%"); rows[rows.Count - 1].off = off;
            Slider("YOUR MICROPHONE", "How loud the crew hears you.", 0, 2, .1f, () => VoiceOptions.Speak, v => VoiceOptions.Speak = v, v => (v * 100).ToString("0") + "%"); rows[rows.Count - 1].off = off;
            // jakie sa mikrofony, wiadomo dopiero, gdy rozmowa raz ruszy
            var found = VoiceChat.Instance ? VoiceChat.Instance.Devices : new string[0]; if (found.Length == 0) return; var all = new[] { "" }.Concat(found.Where(d => d != "Default System Device")).ToArray();
            Choice("MICROPHONE", "Which one listens to you.", all.Select(d => d == "" ? "SYSTEM DEFAULT" : Short(d)).ToArray(), () => Mathf.Max(0, Array.IndexOf(all, VoiceOptions.Device)), i => VoiceOptions.Device = all[i], off);
        }
        static string Short(string d) { d = d.ToUpperInvariant(); return d.Length > 26 ? d.Substring(0, 25) + "." : d; }

        void Typing(bool on)
        {
            var k = on ? Keyboard.current : null; if (k == typing) return; if (typing != null) typing.onTextInput -= Typed; typing = k; if (k != null) k.onTextInput += Typed;
        }
        void Typed(char c) { if (page == Page.Join && !Calling) { if (c > ' ' && c < 127) Renew(); Address.Type(c); } else if (Naming) Nick.Type(c); else if (Writing) BugReport.Put(c.ToString()); }
        void Edit()
        {
            var k = Keyboard.current; if (k == null || Calling) return; float t = Time.unscaledTime; var f = Naming ? Nick : Address; if (k.backspaceKey.wasPressedThisFrame) { f.Erase(); eraseAt = t + .4f; } else if (k.backspaceKey.isPressed && t >= eraseAt) { f.Erase(); eraseAt = t + .05f; }
            if (k.deleteKey.wasPressedThisFrame) f.Clear(); if ((k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed || k.leftMetaKey.isPressed || k.rightMetaKey.isPressed) && k.vKey.wasPressedThisFrame) { Renew(); f.Paste(GUIUtility.systemCopyBuffer); }
        }

        // ---------- dopiski ----------
        /// Pod tabliczkami: blad, pomoc do wybranej tabliczki, a w trakcie gry adres i ekipa
        void Below(Row now, float foot)
        {
            if (page == Page.Room) { RoomHelp(now, foot); return; } if (page == Page.Saves) { SaveHelp(now, foot); return; } if (page == Page.Report) { ReportHelp(now, foot); return; } if (!title) { if (Playing) Line(foot); return; }
            if (now.side) { UpdateHelp(foot); return; } string e = Error; if (e != null) { Txt(new Rect(74, foot - 2, 900, 28), e, text, Red); Txt(new Rect(74, foot + 24, 900, 28), Advice(net.Connection.Message), text, Cream); return; }
            if (page == Page.Join) { Txt(new Rect(74, foot - 2, 900, 28), "Type the code or the address your friend sees after HOST GAME.", text, Cream); Txt(new Rect(74, foot + 24, 900, 28), "They also find it in the pause menu, under Esc.", text, Dim); return; }
            if (now.help == null) return; if (page == Page.Host) { Txt(new Rect(74, foot - 2, 900, 28), now.help, text, Cream); return; } Crew(new Rect(74, foot, 46, 46), now.name == "JOIN GAME" ? 4 : 1); Txt(new Rect(300, foot + 10, 700, 26), now.help, text, Cream);
        }
        static readonly Color Red = new Color(1, .42f, .30f);
        string Advice(string m)
        {
            if (m == ConnectionManager.Lost) return "The game you were in is gone, or the network let go."; if (m == "Lobby is full") return "Four miners is all this shaft takes."; if (m == "Shift in progress") return "The crew is away with the train. Try again when they are back."; if (m == "Crew is asleep") return "The crew sleeps right now. Try again in half a minute.";
            if (m == OnlineServices.NoGame) return "Ask for the new code. Every time the host starts, the code changes."; if (m == OnlineServices.NoService) return "Check your internet. A game in the local network still works."; if (page == Page.Join && ConnectionManager.LooksLikeCode(Address.Text)) return "Check the code, and that your friend is still hosting.";
            return m == "Invalid host address" ? "A code like QX7T9M or an address like 192.168.0.10." : m == "Could not start the host" ? "Another game on this computer may be hosting already." : "Check the address, and that your friend is hosting.";
        }
        void Line(float foot)
        {
            var c = net.Connection; int n = PlayerRegistry.All.Count; Crew(new Rect(74, foot, 46, 46), n);
            if (c.Hosting && !shared && n < 2 && !c.DirectOnly) { Txt(new Rect(300, foot - 2, 700, 26), "YOU PLAY ALONE", text, Amber); Txt(new Rect(300, foot + 24, 700, 26), "For a code for friends: MAIN MENU, HOST GAME, then this save.", text, Dim); SaveLine(foot + 58); return; }
            Txt(new Rect(300, foot - 2, 700, 26), (c.Hosting ? c.Online ? "YOUR CODE   " : "YOUR ADDRESS   " : "CONNECTED TO   ") + net.Address, text, Amber);
            Txt(new Rect(300, foot + 24, 700, 26), n + " of " + ConnectionManager.MaxPlayers + " miners here." + (c.Hosting && n < ConnectionManager.MaxPlayers ? " Friends choose JOIN GAME and type it in." : ""), text, Dim); SaveLine(foot + 58);
        }

        // ---------- testy ----------
        /// Srodek tabliczki albo wiersza jako polozenie myszy z Input System (piksele od lewego dolnego rogu okna)
        public bool PointerAt(string name, out Vector2 at) { at = Vector2.zero; Lay(); int i = rows.FindIndex(r => r.name == name); if (i < 0) return false; float k = Screen.height / H; var c = rows[i].at.center; at = new Vector2(c.x * k, Screen.height - c.y * k); return true; }
        /// Nazwa wybranego wiersza
        public string Picked { get { return On ? rows[pick].name : ""; } }
        /// Wszystkie wiersze strony i dol ostatniego jako czesc wysokosci ekranu
        public string[] Names { get { return rows.ConvertAll(r => r.name).ToArray(); } }
        public float Bottom { get { Lay(); return rows.Count == 0 ? 0 : rows[rows.Count - 1].at.yMax / H; } }
        /// Menu glowne stoi i przyjmuje polecenia
        public bool Live { get { return title && On && leave < 0; } }
    }
}
