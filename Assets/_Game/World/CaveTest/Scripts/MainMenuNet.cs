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
        const float Shout = 20;
        NetMenu net; bool intro, loud, used; float callAt = -1, shoutTo = -1, eraseAt; Keyboard typing;
        /// Pole adresu na stronie JOIN GAME
        public readonly TermField Address = new TermField { Text = "127.0.0.1" };

        public static MainMenu Create(NetMenu n)
        {
            var m = n.gameObject.AddComponent<MainMenu>(); m.net = n; m.Setup(n.transform); m.Address.Allowed = "0123456789.ABCDEFGHIJKLMNOPQRSTUVWXYZ"; m.Address.Text = PlayerPrefs.GetString("CaveTest.join", ""); return m;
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
            game = null; title = true; leave = shoutTo = -1; intro = used = false; shown = Time.unscaledTime; if (!scene) scene = MenuScene.Create(net.Stage.look); scene.View(net.Stage.cam);
            // kto stracil polaczenie albo sie nie dodzwonil, wraca na strone z adresem i widzi dlaczego
            Show(Page.Title); if (Error != null && net.Joined != "") Dial();
        }
        /// Kod dziala tylko, dopoki trwa gra, wiec stary znika z pola. Adres w sieci domowej zostaje
        void Dial() { if (Error == null && ConnectionManager.LooksLikeCode(Address.Text)) Address.Clear(); Show(Page.Join); }
        /// Scenka znika, bo zaraz powstanie lobby
        public void Strike() { title = false; if (scene) DestroyImmediate(scene.gameObject); scene = null; }
        void Host(bool tell) { loud = tell; Play(); }
        void NetStart() { leave = -1; intro = used = true; if (!net.Host()) NetTitle(); }
        void Join() { if (Calling || Address.Text == "") return; used = true; PlayerPrefs.SetString("CaveTest.join", Address.Text); callAt = Time.unscaledTime; net.Join(Address.Text); }
        void NetLeave() { Options.Save(); Show(Page.None); net.Leave(); }

        /// Lobby stoi i gracz w nim jest. Gospodarz, ktory kliknal PLAY albo HOST GAME, najpierw oglada intro
        public void Enter(Game g)
        {
            game = g; g.front = this; title = false; leave = -1; Show(Page.None); Inp.shut = false; Game.Lock(true); bool film = intro && Game.Intro != null; if (used && !film) g.fade = 1; if (loud) shoutTo = Time.unscaledTime + Shout; bool tell = loud; intro = used = loud = false; if (!film) return;
            g.cut = true; g.player.locked = true; if (tell) shoutTo = float.MaxValue; bool once = false;
            Action done = () => { if (once) return; once = true; if (tell) shoutTo = Time.unscaledTime + Shout; if (!g) return; g.cut = false; if (g.player) g.player.locked = false; Game.Lock(true); };
            try { Game.Intro(g, done); } catch (Exception e) { Debug.LogException(e); done(); }
        }

        // ---------- strona z adresem ----------
        void NetRows()
        {
            if (page == Page.Title)
            {
                Button("PLAY", () => Host(false)); rows.Add(new Row { name = "HOST GAME", help = "Open your own shaft. Up to 3 friends can join.", act = () => { if (net.Connection.DirectOnly) { Host(true); return; } net.Forget(); Show(Page.Host); } }); rows.Add(new Row { name = "JOIN GAME", help = "Go down with a crew that is already in the lobby.", act = () => { net.Forget(); Dial(); } });
                Button("SETTINGS", () => Open(0)); Button("EXIT", Quit);
            }
            if (page == Page.Host)
            {
                rows.Add(new Row { name = "INTERNET", text = () => Opening ? "OPENING..." : "OVER THE INTERNET", full = () => Opening ? (Time.unscaledTime - callAt) / 12 : 0, help = "Friends anywhere join with a short code. Nobody has to set up a router.", act = OpenLine });
                rows.Add(new Row { name = "LOCAL", text = () => "LOCAL NETWORK", help = "Friends in the same house join with your address. Works without internet.", act = () => { if (!Opening) Host(true); } });
                rows.Add(new Row { name = "BACK", text = () => Opening ? "CANCEL" : "BACK", act = Back });
            }
            if (page != Page.Join) return;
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
        void HostBack() { if (Opening) { net.Connection.CancelLine(); return; } net.Forget(); Show(Page.Title); Find("HOST GAME"); }
        /// W menu pod Esc: kod gry do schowka
        void CodeRow()
        {
            if (!net.Connection || !net.Connection.Online) return; float at = -9; rows.Add(new Row { name = "COPY CODE", text = () => Time.unscaledTime - at < 1.5f ? "COPIED" : "COPY CODE", act = () => { GUIUtility.systemCopyBuffer = net.Address; at = Time.unscaledTime; } });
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
        void Typed(char c) { if (page == Page.Join && !Calling) Address.Type(c); }
        void Edit()
        {
            var k = Keyboard.current; if (k == null || Calling) return; float t = Time.unscaledTime; if (k.backspaceKey.wasPressedThisFrame) { Address.Erase(); eraseAt = t + .4f; } else if (k.backspaceKey.isPressed && t >= eraseAt) { Address.Erase(); eraseAt = t + .05f; }
            if (k.deleteKey.wasPressedThisFrame) Address.Clear(); if ((k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed || k.leftMetaKey.isPressed || k.rightMetaKey.isPressed) && k.vKey.wasPressedThisFrame) Address.Paste(GUIUtility.systemCopyBuffer);
        }

        // ---------- dopiski ----------
        /// Pod tabliczkami: blad, pomoc do wybranej tabliczki, a w trakcie gry adres i ekipa
        void Below(Row now, float foot)
        {
            if (!title) { if (Playing) Line(foot); return; }
            string e = Error; if (e != null) { Txt(new Rect(74, foot - 2, 900, 28), e, text, Red); Txt(new Rect(74, foot + 24, 900, 28), Advice(net.Connection.Message), text, Cream); return; }
            if (page == Page.Join) { Txt(new Rect(74, foot - 2, 900, 28), "Type the code or the address your friend sees after HOST GAME.", text, Cream); Txt(new Rect(74, foot + 24, 900, 28), "They also find it in the pause menu, under Esc.", text, Dim); return; }
            if (now.help == null) return; if (page == Page.Host) { Txt(new Rect(74, foot - 2, 900, 28), now.help, text, Cream); return; } Crew(new Rect(74, foot, 46, 46), now.name == "JOIN GAME" ? 4 : 1); Txt(new Rect(300, foot + 10, 700, 26), now.help, text, Cream);
        }
        static readonly Color Red = new Color(1, .42f, .30f);
        string Advice(string m)
        {
            if (m == ConnectionManager.Lost) return "The game you were in is gone, or the network let go."; if (m == "Lobby is full") return "Four miners is all this shaft takes."; if (m == "Shift in progress") return "The crew is away with the train. Try again when they are back."; if (m == "Crew is asleep") return "The crew sleeps right now. Try again in half a minute.";
            if (m == OnlineServices.NoGame) return "Check the code. It stops working when the host leaves."; if (m == OnlineServices.NoService) return "Check your internet. A game in the local network still works."; if (page == Page.Join && ConnectionManager.LooksLikeCode(Address.Text)) return "Check the code, and that your friend is still hosting.";
            return m == "Invalid host address" ? "A code like QX7T9M or an address like 192.168.0.10." : m == "Could not start the host" ? "Another game on this computer may be hosting already." : "Check the address, and that your friend is hosting.";
        }
        void Line(float foot)
        {
            var c = net.Connection; int n = PlayerRegistry.All.Count; Crew(new Rect(74, foot, 46, 46), n); Txt(new Rect(300, foot - 2, 700, 26), (c.Hosting ? c.Online ? "YOUR CODE   " : "YOUR ADDRESS   " : "CONNECTED TO   ") + net.Address, text, Amber);
            Txt(new Rect(300, foot + 24, 700, 26), n + " of " + ConnectionManager.MaxPlayers + " miners here." + (c.Hosting && n < ConnectionManager.MaxPlayers ? " Friends choose JOIN GAME and type it in." : ""), text, Dim);
        }
        /// Po HOST GAME adres stoi u gory ekranu: przez cale intro (na czarnym pasku) i jeszcze chwile w lobby
        void Announce(float w)
        {
            if (!net || !Playing || On || game.busy || Time.unscaledTime > shoutTo) return; string s = (net.Connection.Online ? "YOUR CODE   " : "YOUR ADDRESS   ") + net.Address + "     FRIENDS CHOOSE JOIN GAME"; float a = shoutTo == float.MaxValue ? 1 : Mathf.Clamp01(shoutTo - Time.unscaledTime); GUI.depth = -5;
            float wide = mid.CalcSize(new GUIContent(s)).x + 48; var r = game.cut ? new Rect(24, 12, wide, 38) : new Rect((w - wide) / 2, 96, wide, 38); if (!game.cut) Box(r, new Color(Ink.r, Ink.g, Ink.b, .82f * a)); Txt(r, s, mid, new Color(Amber.r, Amber.g, Amber.b, a));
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
