using System;
using System.Collections.Generic;
using System.Linq;
using MineYourBusiness.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CaveTest
{
    /// Menu glowne (za nim jedzie pociag z MenuScene), ustawienia i menu pod Esc w trakcie gry.
    /// Play wola Game.Intro, a gdy intra nie ma, od razu oddaje sterowanie graczowi.
    /// Menu w trakcie gry nie zatrzymuje swiata, bo w co-opie tez nie bedzie moglo.
    [DefaultExecutionOrder(-200)]
    public partial class MainMenu : MonoBehaviour
    {
        public enum Page { None, Title, Pause, Settings, Join, Host, Room, Saves, Report }
        public enum Cmd { Up, Down, Left, Right, Enter, Back, Next, Previous }

        const float FadeOut = .6f, FadeIn = 1.4f;
        static readonly string[] Tabs = { "GAME", "GRAPHICS", "AUDIO", "CONTROLS" };

        public Page page; public int tab, pick; Page back; Game game; MenuScene scene; bool title; float shown, leave = -1;
        /// Menu jest na ekranie
        public bool On { get { return page != Page.None; } }
        /// Akcja, dla ktorej gracz wlasnie wybiera klawisz
        Key catching; readonly List<Row> rows = new List<Row>(); AudioSource voice; AudioClip tick, press;
        Vector2 mouse; int dragged = -1; float again; /* ostatnie klikniecie: strona, miejsce, czas */ Page clicked; Vector2 clickOn; float clickAt = -9;

        /// Jeden wiersz menu. bar = suwak 0-1, step = zmiana strzalkami, act = Enter albo klikniecie
        class Row { public string name, help; /* napis zamiast nazwy i pasek postepu 0-1 na tabliczce */ public Func<string> text; public Func<float> full; public float lit, deny = -9; public bool soon; /* przycisk na dole ustawien */ public bool foot; /* poza kolumna: UPDATE w prawym dolnym rogu */ public bool side; /* poza kolumna: REPORT A BUG w prawym gornym rogu */ public bool corner; /* pole na opis bledu */ public bool box; /* zapisana gra na liscie */ public SaveGame save; public Func<string> value; public Func<float> bar; public Action<float> drag; public Action<int> step; public Action act; public Func<bool> off; public Rect at; public bool Dead { get { return off != null && off(); } } }

        public static MainMenu Create(Game g)
        {
            var m = g.gameObject.AddComponent<MainMenu>(); m.game = g; Options.Begin(g.post, g.player.cam); m.Setup(g.transform); return m;
        }
        void Setup(Transform t)
        {
            var m = this; Inp.shut = false; Stone.Ready(); m.voice = new GameObject("Dzwiek menu").AddComponent<AudioSource>(); m.voice.transform.SetParent(t, false); m.voice.playOnAwake = false; m.tick = Resources.Load<AudioClip>("GameSounds/screen_off_1"); m.press = Resources.Load<AudioClip>("GameSounds/screen_on_1");
        }
        void OnDestroy() { Typing(false); Inp.shut = false; Options.End(); if (shade) Destroy(shade); if (scene) Destroy(scene.gameObject); }

        // ---------- otwieranie i zamykanie ----------
        /// Ekran startowy. Gracz czeka w lobby, a jego kamera oglada scenke z pociagiem
        public void Title()
        {
            if (net) { NetTitle(); return; } title = true; game.cut = true; leave = -1; shown = Time.unscaledTime; game.player.locked = true; game.player.lamp.enabled = game.player.spill.enabled = false; Show(Page.Title); if (!scene) scene = MenuScene.Create(game.lobby.look); scene.View(game.player.cam);
        }
        void Show(Page p) { Typing(p == Page.Join || p == Page.Room || p == Page.Report); page = p; pick = 0; catching = Key.None; dragged = -1; Fill(); if (p == Page.None) { breaks.Clear(); return; } Inp.shut = true; Game.Lock(false); mouse = Point(); }
        public void Open(int tab) { if (page != Page.Settings) back = page; this.tab = tab; Show(Page.Settings); }

        /// Czy Esc nalezy teraz do menu, a nie do komputera, mapy, bilardu, windy...
        bool Calm { get { if (net && (!Playing || Reading)) return false; var l = game.lobby; return !game.cut && !game.busy && !game.menu && !game.map && !Inp.down && !Inp.test && !l.screens.dress && l.screens.Full <= 0 && !(l.lift && l.lift.Busy) && !(l.parlor && l.parlor.Busy); } }
        public bool Pause() { if (On || !Calm) return false; Show(Page.Pause); return true; }
        /// Inp.shut znika dopiero w nastepnej klatce, zeby klikniecie "Resume" nie rzucilo rzecza z reki
        public void Resume() { Show(Page.None); Game.Lock(true); }

        void Play() { leave = Time.unscaledTime; }
        /// Koniec menu: kamera wraca do glowy gracza, dalej prowadzi intro
        void Leave(bool intro)
        {
            if (net) { NetStart(); return; }
            title = false; leave = -1; if (scene) Destroy(scene.gameObject); scene = null; Options.Apply(); Show(Page.None); Inp.shut = false; var p = game.player; p.cam.transform.localPosition = new Vector3(0, 1.62f, 0); p.cam.transform.localRotation = Quaternion.identity; p.lamp.enabled = p.spill.enabled = true; Game.Lock(true);
            bool once = false; Action done = () => { if (once) return; once = true; game.cut = false; p.locked = false; Game.Lock(true); };
            if (!intro) { done(); return; } if (Game.Intro == null) { game.fade = 1; done(); return; }
            try { Game.Intro(game, done); } catch (Exception e) { Debug.LogException(e); done(); }
        }
        void ToTitle() { if (net) { NetLeave(); return; } game.Hub(); Title(); }
        void Quit()
        {
            Options.Save(); if (net) net.Leave();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------- zawartosc stron ----------
        void Fill()
        {
            rows.Clear(); if (net) NetRows(); else if (page == Page.Title) { Button("PLAY", Play); Soon("HOST GAME", "Open your own shaft. Up to 3 friends can join."); Soon("JOIN GAME", "Go down with a crew that is already digging."); Button("SETTINGS", () => Open(0)); Button("EXIT", Quit); }
            if (page == Page.Pause) { Button("RESUME", Resume); Button("SETTINGS", () => Open(0)); Button("MAIN MENU", ToTitle); Button("EXIT", Quit); if (net) { CodeRow(); ReportButton(); } }
            if (page != Page.Settings) return;
            if (tab == 0)
            {
                Slider("FIELD OF VIEW", "How wide you see. Higher feels faster, lower is calmer.", 60, 100, 1, () => Options.Fov, v => Options.Fov = v, v => v.ToString("0"));
                Choice("GAME HUD", "The look of health, stamina and tools while you play.", new[] { "STONE", "THIN" }, () => Options.Thin ? 1 : 0, i => Options.Thin = i == 1);
                Toggle("FPS COUNTER", "Shows frames per second at the top of the screen. Also on F8.", () => Gfx.Counter, v => Gfx.Counter = v);
                Toggle("CAMERA SHAKE", "Shaking from explosions, trains and hard landings.", () => Options.Shake, v => Options.Shake = v);
                Toggle("CONTROL HINTS", "The list of keys in the top left corner.", () => Options.Hints, v => Options.Hints = v);
                if (net) Toggle("TUTORIAL", "The narrator explains the job. Turn it on again to hear it from the start.", () => Options.Tutorial, Tutorial.Set);
            }
            if (tab == 1)
            {
                Choice("QUALITY", "Low looks almost the same and runs much faster. Also on F9.", new[] { "LOW", "MEDIUM", "HIGH" }, () => (int)Gfx.Level, i => Gfx.Set((GfxLevel)i));
                Screens();
                Choice("RENDER SCALE", "How sharp the world is drawn. Lower is faster, the menu stays sharp. Auto keeps the game smooth.", Scales.Select(n => n == 0 ? "AUTO" : n + "%").ToArray(), () => Mathf.Max(0, Array.IndexOf(Scales, Gfx.Render)), i => Gfx.Render = Scales[i]);
                Toggle("VSYNC", "Frames match your monitor: smoothest picture, no tearing.", () => Gfx.VSync, v => Gfx.VSync = v);
                Choice("FPS LIMIT", "A limit keeps the computer cooler and quieter. Works when VSync is off.", Limits.Select(n => n == 0 ? "OFF" : n.ToString()).ToArray(), () => Mathf.Max(0, Array.IndexOf(Limits, Gfx.Cap)), i => Gfx.Cap = Limits[i], () => Gfx.VSync);
                Slider("BRIGHTNESS", "Turn it up if the caves are too dark to read.", -1, 1, .1f, () => Options.Bright, v => Options.Bright = v, v => (100 + v * 50).ToString("0") + "%");
                Toggle("FILM GRAIN", "Fine noise over the picture.", () => Options.Grain, v => Options.Grain = v);
            }
            if (tab == 2)
            {
                Volume("MASTER VOLUME", "Everything you hear.", () => Options.Master, v => Options.Master = v);
                Volume("EFFECTS", "Knocks, clicks and other sounds of the world.", () => Options.Effects, v => Options.Effects = v);
                Volume("MUSIC", "Music and the piano in the bar.", () => Options.Music, v => Options.Music = v);
                Toggle("MUTE IN BACKGROUND", "Silence when you switch to another window.", () => Options.Quiet, v => Options.Quiet = v);
                if (net) VoiceRows();
            }
            if (tab == 3)
            {
                Slider("MOUSE SENSITIVITY", "How fast you look around.", .2f, 3, .1f, () => Options.Sense, v => Options.Sense = v, v => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
                Toggle("INVERT MOUSE Y", "Mouse up looks down.", () => Options.Invert, v => Options.Invert = v);
                foreach (var b in net ? Binds.Net : Binds.List) { var k = b.Key; rows.Add(new Row { name = b.Value, help = "Enter or click, then press the new key. If the key is taken, the two swap.", value = () => catching == k ? "PRESS A KEY..." : Binds.Name(k), act = () => catching = k }); }
            }
            rows.Add(new Row { name = "SAVE", foot = true, text = () => Saved ? "SAVED" : "SAVE", help = "Saves all pages and switches to the chosen display mode and resolution.", act = Keep });
            rows.Add(new Row { name = "RESET THIS PAGE", foot = true, help = tab == 1 ? "Back to the original settings on this page. Quality stays as you chose it." : "Back to the original settings on this page.", act = () => { Options.Reset(tab); want = null; int at = pick; Show(page); pick = at; } });
            rows.Add(new Row { name = "BACK", foot = true, help = "", act = Back });
        }
        static readonly int[] Scales = { 0, 100, 85, 75, 65, 50 };
        static readonly int[] Limits = { 0, 30, 60, 90, 120, 144, 165, 240 };
        void Button(string n, Action a) { rows.Add(new Row { name = n, act = a }); }
        /// Gra przez siec: przycisk juz jest, ale na razie tylko mowi, ze to bedzie. Pozniej wystarczy tu podpiac hosta i dolaczanie
        void Soon(string n, string help) { var r = new Row { name = n, help = help, soon = true }; r.act = () => r.deny = Time.unscaledTime; rows.Add(r); }
        void Toggle(string n, string help, Func<bool> get, Action<bool> set) { Action flip = () => { set(!get()); Options.Apply(); }; rows.Add(new Row { name = n, help = help, value = () => get() ? "ON" : "OFF", step = d => flip(), act = flip }); }
        void Choice(string n, string help, string[] all, Func<int> get, Action<int> set, Func<bool> off = null) { Action<int> go = d => { if (all.Length > 0) set((get() + d + all.Length) % all.Length); }; rows.Add(new Row { name = n, help = help, value = () => all.Length > 0 ? all[Mathf.Clamp(get(), 0, all.Length - 1)] : "-", step = go, act = () => go(1), off = off }); }
        void Slider(string n, string help, float lo, float hi, float by, Func<float> get, Action<float> set, Func<float, string> text)
        {
            Action<float> put = v => { set(Mathf.Clamp(Mathf.Round(v / by) * by, lo, hi)); Options.Apply(); }; rows.Add(new Row { name = n, help = help, value = () => text(get()), bar = () => Mathf.InverseLerp(lo, hi, get()), drag = k => put(Mathf.Lerp(lo, hi, k)), step = d => put(get() + d * by) });
        }
        void Volume(string n, string help, Func<float> get, Action<float> set) { Slider(n, help, 0, 1, .05f, get, set, v => (v * 100).ToString("0") + "%"); }

        // ---------- okno i rozdzielczosc: zmieniaja sie dopiero po SAVE ----------
        class Window { public int w, h; public FullScreenMode mode; /* gracz cos wybral, a jeszcze nie zapisal */ public bool fresh; }
        Window want; float savedAt = -9;
        /// Przed chwila zapisano: przycisk mowi SAVED
        public bool Saved { get { return Time.unscaledTime - savedAt < 1.6f; } }
        /// Przycisk SAVE: zapisuje wszystkie strony, a okno zmienia tylko wtedy, gdy gracz wybral tu cos nowego
        void Keep()
        {
            Options.Save(); savedAt = Time.unscaledTime; if (want == null || !want.fresh || Application.isEditor) return;
            want.fresh = false; Screen.SetResolution(want.w, want.h, want.mode);
        }
        void Screens()
        {
            if (want == null) want = new Window { w = Screen.width, h = Screen.height, mode = Screen.fullScreenMode };
            var modes = new List<FullScreenMode> { FullScreenMode.FullScreenWindow, FullScreenMode.Windowed }; if (Application.platform == RuntimePlatform.WindowsPlayer) modes.Insert(1, FullScreenMode.ExclusiveFullScreen);
            var sizes = Screen.resolutions.Select(r => new Vector2Int(r.width, r.height)).Concat(new[] { new Vector2Int(want.w, want.h) }).Distinct().OrderBy(r => r.x).ThenBy(r => r.y).ToList();
            Func<bool> off = () => Application.isEditor; string note = Application.isEditor ? "Works only in the built game, not in the Unity editor." : null;
            Choice("DISPLAY MODE", note ?? "Borderless switches between windows fastest. Changes after SAVE.", modes.Select(m => m == FullScreenMode.Windowed ? "WINDOW" : m == FullScreenMode.ExclusiveFullScreen ? "FULLSCREEN" : "BORDERLESS").ToArray(), () => Mathf.Max(0, modes.IndexOf(want.mode)), i => { want.mode = modes[i]; want.fresh = true; }, off);
            Choice("RESOLUTION", note ?? "Lower is faster and less sharp. Changes after SAVE.", sizes.Select(r => r.x + " x " + r.y).ToArray(), () => Mathf.Max(0, sizes.IndexOf(new Vector2Int(want.w, want.h))), i => { want.w = sizes[i].x; want.h = sizes[i].y; want.fresh = true; }, off);
        }

        // ---------- sterowanie menu ----------
        void Back()
        {
            if (page == Page.Settings) { Options.Save(); want = null; Show(back); Find("SETTINGS"); } else if (page == Page.Pause) Resume(); else if (page == Page.Join) Hang(); else if (page == Page.Host) HostBack(); else if (page == Page.Room) RoomBack(); else if (page == Page.Saves) SavesBack(); else if (page == Page.Report) ReportBack();
        }
        /// Jedno polecenie z klawiatury (albo z testu)
        public void Do(Cmd c)
        {
            if (!On || leave >= 0) return; var r = rows[pick]; int d = c == Cmd.Up ? -1 : c == Cmd.Down ? 1 : 0;
            if (d != 0) { do pick = (pick + d + rows.Count) % rows.Count; while (rows[pick].Dead); Sound(tick); }
            else if (c == Cmd.Back) { Sound(press); Back(); }
            else if (c == Cmd.Next || c == Cmd.Previous) { if (page == Page.Settings) Turn((tab + (c == Cmd.Next ? 1 : Tabs.Length - 1)) % Tabs.Length); }
            else if (r.Dead) return; else if (c == Cmd.Enter) { if (r.act != null) { Sound(press); r.act(); } }
            else if (page == Page.Saves) SaveSide(c == Cmd.Left);
            else if (r.foot) { int to = pick + (c == Cmd.Left ? -1 : 1); if (to < rows.Count && rows[to].foot) { pick = to; Sound(tick); } }
            else if (r.step != null) { r.step(c == Cmd.Left ? -1 : 1); Sound(tick); }
            // klawisze stoja w dwoch kolumnach: A i D przechodza miedzy nimi
            else if (IsKey(r)) { int to = pick + (c == Cmd.Left ? -KeysDown : KeysDown); if (to >= 0 && to < rows.Count && IsKey(rows[to])) { pick = to; Sound(tick); } }
        }
        /// Zaznacza wiersz po nazwie; false, gdy go nie ma
        public bool Find(string name) { int i = rows.FindIndex(r => r.name == name); if (i >= 0) pick = i; return i >= 0; }
        public string Value { get { var r = rows[pick]; return r.value != null ? r.value() : r.name; } }
        void Sound(AudioClip c) { if (c) voice.PlayOneShot(c, (c == tick ? .1f : .25f) * Options.Effects); }

        void Update()
        {
            Options.Hear(); if (net && !title && !Playing) { if (On) Show(Page.None); Inp.shut = false; return; } if (entering) Settle(); for (int i = 0; i < rows.Count; i++) rows[i].lit = Mathf.MoveTowards(rows[i].lit, i == pick ? 1 : 0, Time.unscaledDeltaTime * 7); if (!On) { if (Inp.shut) Inp.shut = false; var k = Keyboard.current; if (k != null && k.escapeKey.wasPressedThisFrame && !Inp.typing) Pause(); return; }
            // testy z menu Szyb 09 zaczynaja od razu w lobby
            if (title && !net && (Inp.test || Time.unscaledTime - shown < 5 && FindAnyObjectByType<AutoTest>())) { Leave(false); return; }
            if (leave >= 0) { if (Time.unscaledTime - leave > FadeOut) Leave(true); return; }
            if (game && game.busy) return; if (!On) return; Updates(); if (!On || leave >= 0) return; if (page == Page.Join || Naming) Edit(); else if (Writing) ReportEdit(); if (page == Page.Room) Tell(); if (catching != Key.None) Catch(); else { Keys(); if (On) Mouse_(); }
        }
        void LateUpdate() { if (net) MineYourBusiness.Core.Hud.Hidden = On || Playing && game.cut; if (title && scene) scene.View(net ? net.Stage.cam : game.player.cam); }
        void Catch()
        {
            var k = Keyboard.current; if (k == null) { catching = Key.None; return; } if (k.escapeKey.wasPressedThisFrame) { catching = Key.None; return; }
            foreach (var x in k.allKeys) if (x != null && x.wasPressedThisFrame && Binds.Set(catching, x.keyCode)) { catching = Key.None; Sound(press); return; }
        }
        void Keys()
        {
            var k = Keyboard.current; if (k == null) return;
            if (k.escapeKey.wasPressedThisFrame) { Do(Cmd.Back); return; } if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame) { Hit(); return; }
            if (k.eKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame) { Do(Cmd.Next); return; } if (k.qKey.wasPressedThisFrame) { Do(Cmd.Previous); return; }
            if (page == Page.Saves && k.deleteKey.wasPressedThisFrame) { Drop(pick); return; }
            bool words = page == Page.Join || Naming || Writing; /* litery sa tam czescia kodu */ if (!words && k.wKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame) Do(Cmd.Up); if (!words && k.sKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame) Do(Cmd.Down);
            // przytrzymana strzalka przesuwa suwak dalej
            bool l = k.aKey.isPressed || k.leftArrowKey.isPressed, r = k.dKey.isPressed || k.rightArrowKey.isPressed; if (l == r) { again = 0; return; }
            if (again == 0 || rows[pick].bar != null && Time.unscaledTime > again) { Do(l ? Cmd.Left : Cmd.Right); again = Time.unscaledTime + (again == 0 ? .4f : .06f); }
        }
        void Mouse_()
        {
            var m = Mouse.current; if (m == null) return; var p = Point(); bool moved = (p - mouse).sqrMagnitude > 1, click = m.leftButton.wasPressedThisFrame; mouse = p; Lay();
            if (dragged >= 0) { if (m.leftButton.isPressed) { var b = Bar(rows[dragged].at); rows[dragged].drag(Mathf.Clamp01((p.x - b.x) / b.width)); } else dragged = -1; return; }
            // strona zmienia sie od razu, wiec drugie klikniecie z dwukliku trafiloby w to, co lezy w tym samym miejscu na nowej stronie
            if (click) { if (page != clicked && Time.unscaledTime - clickAt < .55f && (p - clickOn).sqrMagnitude < 200) return; clicked = page; clickAt = Time.unscaledTime; clickOn = p; }
            if (page == Page.Settings && click) for (int i = 0; i < Tabs.Length; i++) if (TabAt(i).Contains(p)) { if (i != tab) Turn(i); return; }
            if (page == Page.Saves) { SaveWheel(m.scroll.ReadValue().y); int x_ = click ? rows.FindIndex(x => x.save != null && DropAt(x.at).Contains(p)) : -1; if (x_ >= 0) { Drop(x_); return; } }
            int hit = rows.FindIndex(x => x.at.Contains(p)); if (hit < 0 || rows[hit].Dead) return; if ((moved || click) && hit != pick) { pick = hit; if (!click) Sound(tick); } if (!click) return; var r = rows[hit];
            if (r.bar != null) { var b = Bar(r.at); if (p.x > b.x - 14 && p.x < b.xMax + 14) { dragged = hit; r.drag(Mathf.Clamp01((p.x - b.x) / b.width)); } } else if (r.step != null) Do(p.x > r.at.xMax - ValueW && p.x < r.at.xMax - ValueW / 2 ? Cmd.Left : Cmd.Right); else Hit();
        }

        // ---------- uklad: wysokosc ekranu to zawsze 900 ----------
        const float H = 900, ValueW = 390, PlateW = 432; static float W { get { return Screen.width * H / Screen.height; } }
        /// Klawisze na stronie CONTROLS: stoja w dwoch kolumnach pod dwoma zwyklymi wierszami
        bool IsKey(Row r) { return page == Page.Settings && tab == 3 && !r.foot && r.step == null; }
        int KeysDown { get { int n = 0; foreach (var r in rows) if (IsKey(r)) n++; return (n + 1) / 2; } }
        static Vector2 Point() { var p = Inp.Point; float k = H / Screen.height; return new Vector2(p.x * k, (Screen.height - p.y) * k); }
        static float Wide { get { return Mathf.Min(1120, W - Left * 2); } } static float Left { get { return Mathf.Max(40, (W - 1240) / 2); } }
        static Rect TabAt(int i) { float w = (Wide - 32) / Tabs.Length; return new Rect(Left + i * (w + 10.6f), 150, w, 56); }
        /// Suwak w prawej czesci wiersza; za nim liczba
        static Rect Bar(Rect r) { return new Rect(r.xMax - ValueW, r.center.y + 10, 290, 4); }
        /// Przyciski na dole ustawien stoja zawsze w tym samym miejscu: SAVE, reset strony, powrot
        static Rect FootAt(int i) { float k = Wide / 1120; return i == 0 ? new Rect(Left, 739, 432 * k, 60) : new Rect(Left + (i == 1 ? 446 : 790) * k, 744, 330 * k, 50); }
        void Lay()
        {
            if (page == Page.Saves) { SaveLay(); return; } if (page == Page.Report) { ReportLay(); return; }
            float y = page == Page.Settings ? 230 : 326; int keys = 0, down = KeysDown; float high = down > 0 ? Mathf.Min(39, 370f / down) : 39, half = (Wide - 16) / 2;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i]; if (r.corner) r.at = new Rect(W - 402, 84, 330, 50); else if (r.side) r.at = new Rect(W - 432, H - 122, 360, 56); else if (r.foot) r.at = FootAt(i - rows.Count + 3); else if (IsKey(r)) { r.at = new Rect(Left + (keys < down ? 0 : half + 16), y + 12 + keys % down * high, half, high - 1); keys++; }
                else if (page == Page.Settings) { r.at = new Rect(Left, y, Wide, 46); y += 46; }
                else { float h = i == 0 ? page == Page.Host ? 72 : 80 : r.name == "BACK" ? 50 : 60; r.at = new Rect(71, y, r.name == "BACK" ? 330 : PlateW, h); y += h + 12; }
            }
        }

        // ---------- rysowanie ----------
        static readonly Color Amber = new Color(1, .66f, .24f), Cream = new Color(.96f, .90f, .78f), Dim = new Color(.96f, .90f, .78f, .55f), Ink = new Color(.030f, .024f, .020f);
        GUIStyle big, text, right, mid; Texture2D shade;
        void OnGUI()
        {
            GUI.depth = 5; if (Event.current.type != EventType.Repaint || !On && !Blind) return; float k = Screen.height / H, w = W; GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1)); if (big == null) Styles(); if (!On) { Box(new Rect(0, 0, w, H), Color.black); return; } Lay();
            if (page == Page.Settings) Settings(w); else Front(w);
            float dark = title ? Mathf.Clamp01(1 - (Time.unscaledTime - shown - .3f) / FadeIn) : 0; if (leave >= 0) dark = Mathf.Max(dark, Mathf.Clamp01((Time.unscaledTime - leave) / (FadeOut * .85f))); if (dark > 0) Box(new Rect(0, 0, w, H), new Color(0, 0, 0, dark));
        }
        void Front(float w)
        {
            if (page == Page.Report) Box(new Rect(0, 0, w, H), new Color(Ink.r, Ink.g, Ink.b, .88f)); else if (!title) Box(new Rect(0, 0, w, H), new Color(0, 0, 0, .35f)); GUI.color = Ink; GUI.DrawTexture(new Rect(0, 0, Mathf.Min(w, 900), H), shade); GUI.color = Color.white;
            // szyld z tytulem
            Txt(new Rect(71, 78, 900, 84), "MINE YOUR", big, Cream); Txt(new Rect(71, 154, 900, 84), "BUSINESS", big, Amber); Stone.Picture("rail_short", new Rect(71, 250, PlateW, 14)); Txt(new Rect(71, 275, 600, 34), page == Page.Join ? "WHERE IS YOUR CREW?" : page == Page.Host ? "HOW FAR AWAY IS YOUR CREW?" : page == Page.Saves ? "THE DEBT REMEMBERS YOU." : page == Page.Report ? "THE MINE BROKE? TELL US." : page == Page.Room ? "NOBODY GOES DOWN ALONE. USUALLY." : title ? "DEBT HOLE IS HIRING. NOBODY ASKS WHY." : "PAUSED. THE MINE IS NOT.", text, Dim);
            foreach (var r in rows) if (r.save == null && !r.box) Plate(r); if (page == Page.Room) Roster(w); else if (page == Page.Saves) SavePage(); else if (page == Page.Report) ReportPage(); else if (page == Page.Title || page == Page.Pause) PlayersNow(w);
            var now = rows[pick]; float foot = rows.FindLast(r => !r.side && !r.corner).at.yMax + 22;
            if (net) Below(now, foot); else if (now.soon) { Crew(new Rect(74, foot, 46, 46), 1); Txt(new Rect(300, foot - 2, 700, 26), now.help, text, Cream); Txt(new Rect(300, foot + 24, 700, 26), "Co-op is not ready yet.", text, Time.unscaledTime - now.deny < 1.2f ? Amber : Dim); }
            Txt(new Rect(72, H - 50, 800, 30), page == Page.Join ? "Type the code     Ctrl+V paste     Enter join     Esc back" : page == Page.Saves ? "W/S choose     Enter play     Delete remove     Esc back" : page == Page.Report ? Writing ? "Type what happened     Arrows choose     Esc back" : "W/S choose     Enter select     Esc back" : page == Page.Host ? "W/S choose     Enter select     Esc back" : page == Page.Room ? Naming ? "Type your name     Arrows choose     Esc leave" : "W/S choose     Enter select     Esc leave" : title ? "W/S choose     Enter select" : "W/S choose     Enter select     Esc back to the game", text, Dim);
            Shatter();
            // the number of the release, set in Project Settings > Player > Version. The crew compares it: everyone needs the same one
            Txt(new Rect(w - 372, H - 50, 300, 30), (Updater.Fresh ? "UPDATED TO VERSION " : "VERSION ") + Application.version, right, Updater.Fresh ? Amber : Cream);
        }
        void Styles()
        {
            var f = Resources.Load<Font>("CaveTest/MapFont"); var t = Resources.Load<Font>("CaveTest/MapTitle"); big = new GUIStyle(GUI.skin.label) { font = t, fontSize = 74, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Overflow };
            text = new GUIStyle(big) { font = f, fontSize = 20 }; right = new GUIStyle(text) { alignment = TextAnchor.MiddleRight }; mid = new GUIStyle(text) { alignment = TextAnchor.MiddleCenter };
            // ciemna strona pod napisami, gasnaca w prawo
            shade = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave }; for (int i = 0; i < 64; i++) { float a = 1 - i / 63f; shade.SetPixel(i, 0, new Color(1, 1, 1, .94f * a * a * (3 - 2 * a))); } shade.Apply(false, true);
        }
        static void Flat(Rect r, string s, GUIStyle g, Color c) { GUI.color = c; GUI.Label(r, s, g); GUI.color = Color.white; }
        static void Txt(Rect r, string s, GUIStyle g, Color c) { Flat(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), s, g, new Color(0, 0, 0, .75f * c.a)); Flat(r, s, g, c); }
        static void Box(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
    }
}
