using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CaveTest
{
    /// Menu glowne (na tle zywego lobby), ustawienia i menu pod Esc w trakcie gry.
    /// Play wola Game.Intro, a gdy intra nie ma, od razu oddaje sterowanie graczowi.
    /// Menu w trakcie gry nie zatrzymuje swiata, bo w co-opie tez nie bedzie moglo.
    [DefaultExecutionOrder(-200)]
    public class MainMenu : MonoBehaviour
    {
        public enum Page { None, Title, Pause, Settings }
        public enum Cmd { Up, Down, Left, Right, Enter, Back, Next, Previous }

        /// Kamera menu: plac z ogniskiem po prawej, po lewej miejsce na napisy
        static readonly Vector3 Eye = new Vector3(-19, 2.6f, -6); const float Yaw = 62, Pitch = 1;
        const float FadeOut = .6f, FadeIn = 1.4f;
        static readonly string[] Tabs = { "GAME", "GRAPHICS", "AUDIO", "CONTROLS" };

        public Page page; public int tab, pick; Page back; Game game; bool title; float shown, leave = -1;
        /// Menu jest na ekranie
        public bool On { get { return page != Page.None; } }
        /// Akcja, dla ktorej gracz wlasnie wybiera klawisz
        Key catching; readonly List<Row> rows = new List<Row>(); AudioSource voice; AudioClip tick, press;
        Vector2 mouse; int dragged = -1; float again;

        /// Jeden wiersz menu. bar = suwak 0-1, step = zmiana strzalkami, act = Enter albo klikniecie
        class Row { public string name, help; public Func<string> value; public Func<float> bar; public Action<float> drag; public Action<int> step; public Action act; public Func<bool> off; public Rect at; public bool Dead { get { return off != null && off(); } } }

        public static MainMenu Create(Game g)
        {
            var m = g.gameObject.AddComponent<MainMenu>(); m.game = g; Inp.shut = false; Options.Begin(g);
            m.voice = new GameObject("Dzwiek menu").AddComponent<AudioSource>(); m.voice.transform.SetParent(g.transform, false); m.voice.playOnAwake = false; m.tick = Synth.Knock("Menu ruch", 900, .008f, .4f); m.press = Synth.Knock("Menu wybor", 320, .03f, .3f); return m;
        }
        void OnDestroy() { Inp.shut = false; Options.End(); if (shade) Destroy(shade); Destroy(tick); Destroy(press); }

        // ---------- otwieranie i zamykanie ----------
        /// Ekran startowy. Gracz czeka w lobby, a kamera pokazuje plac
        public void Title()
        {
            title = true; game.cut = true; leave = -1; shown = Time.unscaledTime; game.player.locked = true; game.player.lamp.enabled = game.player.spill.enabled = false; Show(Page.Title); Aim();
        }
        void Show(Page p) { page = p; pick = 0; catching = Key.None; dragged = -1; Fill(); if (p == Page.None) return; Inp.shut = true; Game.Lock(false); mouse = Point(); }
        public void Open(int tab) { if (page != Page.Settings) back = page; this.tab = tab; Show(Page.Settings); }

        /// Czy Esc nalezy teraz do menu, a nie do komputera, mapy, bilardu, windy...
        bool Calm { get { var l = game.lobby; return !game.cut && !game.busy && !game.menu && !game.map && !Inp.down && !Inp.test && !l.screens.dress && l.screens.Full <= 0 && !(l.lift && l.lift.Busy) && !(l.parlor && l.parlor.Busy); } }
        public bool Pause() { if (On || !Calm) return false; Show(Page.Pause); return true; }
        /// Inp.shut znika dopiero w nastepnej klatce, zeby klikniecie "Resume" nie rzucilo rzecza z reki
        public void Resume() { Show(Page.None); Game.Lock(true); }

        void Play() { leave = Time.unscaledTime; }
        /// Koniec menu: kamera wraca do glowy gracza, dalej prowadzi intro
        void Leave(bool intro)
        {
            title = false; leave = -1; Show(Page.None); Inp.shut = false; var p = game.player; p.cam.transform.localPosition = new Vector3(0, 1.62f, 0); p.cam.transform.localRotation = Quaternion.identity; p.lamp.enabled = p.spill.enabled = true; Game.Lock(true);
            bool once = false; Action done = () => { if (once) return; once = true; game.cut = false; p.locked = false; Game.Lock(true); };
            if (!intro) { done(); return; } if (Game.Intro == null) { game.fade = 1; done(); return; }
            try { Game.Intro(game, done); } catch (Exception e) { Debug.LogException(e); done(); }
        }
        void ToTitle() { game.Hub(); Title(); }
        static void Quit()
        {
            Options.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------- zawartosc stron ----------
        void Fill()
        {
            rows.Clear(); if (page == Page.Title) { Button("PLAY", Play); Button("SETTINGS", () => Open(0)); Button("EXIT", Quit); }
            if (page == Page.Pause) { Button("RESUME", Resume); Button("SETTINGS", () => Open(0)); Button("MAIN MENU", ToTitle); Button("EXIT", Quit); }
            if (page != Page.Settings) return;
            if (tab == 0)
            {
                Slider("FIELD OF VIEW", "How wide you see. Higher feels faster, lower is calmer.", 60, 100, 1, () => Options.Fov, v => Options.Fov = v, v => v.ToString("0"));
                Toggle("FPS COUNTER", "Shows frames per second at the top of the screen. Also on F8.", () => Gfx.Counter, v => Gfx.Counter = v);
                Toggle("CAMERA SHAKE", "Shaking from explosions, trains and hard landings.", () => Options.Shake, v => Options.Shake = v);
                Toggle("CONTROL HINTS", "The list of keys in the top left corner.", () => Options.Hints, v => Options.Hints = v);
            }
            if (tab == 1)
            {
                Choice("QUALITY", "Low looks almost the same and runs much faster. Also on F9.", new[] { "LOW", "MEDIUM", "HIGH" }, () => (int)Gfx.Level, i => Gfx.Set((GfxLevel)i));
                Screens();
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
            }
            if (tab == 3)
            {
                Slider("MOUSE SENSITIVITY", "How fast you look around.", .2f, 3, .1f, () => Options.Sense, v => Options.Sense = v, v => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
                Toggle("INVERT MOUSE Y", "Mouse up looks down.", () => Options.Invert, v => Options.Invert = v);
                foreach (var b in Binds.List) { var k = b.Key; rows.Add(new Row { name = b.Value, help = "Enter or click, then press the new key. If the key is taken, the two swap.", value = () => catching == k ? "PRESS A KEY..." : Binds.Name(k), act = () => catching = k }); }
            }
            rows.Add(new Row { name = "RESET THIS PAGE", help = tab == 1 ? "Back to the original settings on this page. Quality stays as you chose it." : "Back to the original settings on this page.", act = () => { Options.Reset(tab); want = null; int at = pick; Show(page); pick = at; } });
            rows.Add(new Row { name = "BACK", help = "", act = Back });
        }
        static readonly int[] Limits = { 0, 30, 60, 90, 120, 144, 165, 240 };
        void Button(string n, Action a) { rows.Add(new Row { name = n, act = a }); }
        void Toggle(string n, string help, Func<bool> get, Action<bool> set) { Action flip = () => { set(!get()); Options.Apply(); }; rows.Add(new Row { name = n, help = help, value = () => get() ? "ON" : "OFF", step = d => flip(), act = flip }); }
        void Choice(string n, string help, string[] all, Func<int> get, Action<int> set, Func<bool> off = null) { Action<int> go = d => { if (all.Length > 0) set((get() + d + all.Length) % all.Length); }; rows.Add(new Row { name = n, help = help, value = () => all.Length > 0 ? all[Mathf.Clamp(get(), 0, all.Length - 1)] : "-", step = go, act = () => go(1), off = off }); }
        void Slider(string n, string help, float lo, float hi, float by, Func<float> get, Action<float> set, Func<float, string> text)
        {
            Action<float> put = v => { set(Mathf.Clamp(Mathf.Round(v / by) * by, lo, hi)); Options.Apply(); }; rows.Add(new Row { name = n, help = help, value = () => text(get()), bar = () => Mathf.InverseLerp(lo, hi, get()), drag = k => put(Mathf.Lerp(lo, hi, k)), step = d => put(get() + d * by) });
        }
        void Volume(string n, string help, Func<float> get, Action<float> set) { Slider(n, help, 0, 1, .05f, get, set, v => (v * 100).ToString("0") + "%"); }

        // ---------- okno i rozdzielczosc: zmieniaja sie dopiero po APPLY ----------
        class Window { public int w, h; public FullScreenMode mode; }
        Window want;
        void Screens()
        {
            if (want == null) want = new Window { w = Screen.width, h = Screen.height, mode = Screen.fullScreenMode };
            var modes = new List<FullScreenMode> { FullScreenMode.FullScreenWindow, FullScreenMode.Windowed }; if (Application.platform == RuntimePlatform.WindowsPlayer) modes.Insert(1, FullScreenMode.ExclusiveFullScreen);
            var sizes = Screen.resolutions.Select(r => new Vector2Int(r.width, r.height)).Concat(new[] { new Vector2Int(want.w, want.h) }).Distinct().OrderBy(r => r.x).ThenBy(r => r.y).ToList();
            Func<bool> off = () => Application.isEditor; string note = Application.isEditor ? "Works only in the built game, not in the Unity editor." : null;
            Choice("DISPLAY MODE", note ?? "Borderless switches between windows fastest.", modes.Select(m => m == FullScreenMode.Windowed ? "WINDOW" : m == FullScreenMode.ExclusiveFullScreen ? "FULLSCREEN" : "BORDERLESS").ToArray(), () => Mathf.Max(0, modes.IndexOf(want.mode)), i => want.mode = modes[i], off);
            Choice("RESOLUTION", note ?? "Lower is faster and less sharp.", sizes.Select(r => r.x + " x " + r.y).ToArray(), () => Mathf.Max(0, sizes.IndexOf(new Vector2Int(want.w, want.h))), i => { want.w = sizes[i].x; want.h = sizes[i].y; }, off);
            rows.Add(new Row { name = "APPLY SCREEN CHANGES", help = note ?? "Uses the display mode and resolution chosen above.", act = () => Screen.SetResolution(want.w, want.h, want.mode), off = () => off() || want.w == Screen.width && want.h == Screen.height && want.mode == Screen.fullScreenMode });
        }

        // ---------- sterowanie menu ----------
        void Back()
        {
            if (page == Page.Settings) { Options.Save(); want = null; Show(back); pick = 1; } else if (page == Page.Pause) Resume();
        }
        /// Jedno polecenie z klawiatury (albo z testu)
        public void Do(Cmd c)
        {
            if (!On || leave >= 0) return; var r = rows[pick]; int d = c == Cmd.Up ? -1 : c == Cmd.Down ? 1 : 0;
            if (d != 0) { do pick = (pick + d + rows.Count) % rows.Count; while (rows[pick].Dead); Sound(tick); }
            else if (c == Cmd.Back) { Sound(press); Back(); }
            else if (c == Cmd.Next || c == Cmd.Previous) { if (page == Page.Settings) { tab = (tab + (c == Cmd.Next ? 1 : Tabs.Length - 1)) % Tabs.Length; Show(page); Sound(tick); } }
            else if (r.Dead) return; else if (c == Cmd.Enter) { if (r.act != null) { Sound(press); r.act(); } }
            else if (r.step != null) { r.step(c == Cmd.Left ? -1 : 1); Sound(tick); }
        }
        /// Zaznacza wiersz po nazwie; false, gdy go nie ma
        public bool Find(string name) { int i = rows.FindIndex(r => r.name == name); if (i >= 0) pick = i; return i >= 0; }
        public string Value { get { var r = rows[pick]; return r.value != null ? r.value() : r.name; } }
        void Sound(AudioClip c) { voice.PlayOneShot(c, .35f * Options.Effects); }

        void Update()
        {
            Options.Hear(); if (!On) { if (Inp.shut) Inp.shut = false; var k = Keyboard.current; if (k != null && k.escapeKey.wasPressedThisFrame) Pause(); return; }
            // testy z menu Szyb 09 zaczynaja od razu w lobby
            if (title && (Inp.test || Time.unscaledTime - shown < 5 && FindAnyObjectByType<AutoTest>())) { Leave(false); return; }
            if (leave >= 0) { if (Time.unscaledTime - leave > FadeOut) Leave(true); return; }
            if (game.busy) return; if (catching != Key.None) Catch(); else { Keys(); if (On) Mouse_(); }
        }
        void LateUpdate() { if (title) Aim(); }
        /// Kamera stoi prawie w miejscu i lekko plywa
        void Aim()
        {
            float t = Time.unscaledTime; var c = game.player.cam.transform; c.position = Eye + new Vector3(Mathf.Sin(t * .11f) * .5f, Mathf.Sin(t * .17f) * .12f, Mathf.Sin(t * .07f) * .6f); c.rotation = Quaternion.Euler(Pitch + Mathf.Sin(t * .13f) * .6f, Yaw + Mathf.Sin(t * .09f) * 3, 0);
        }
        void Catch()
        {
            var k = Keyboard.current; if (k == null) { catching = Key.None; return; } if (k.escapeKey.wasPressedThisFrame) { catching = Key.None; return; }
            foreach (var x in k.allKeys) if (x != null && x.wasPressedThisFrame && Binds.Set(catching, x.keyCode)) { catching = Key.None; Sound(press); return; }
        }
        void Keys()
        {
            var k = Keyboard.current; if (k == null) return;
            if (k.escapeKey.wasPressedThisFrame) { Do(Cmd.Back); return; } if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame) { Do(Cmd.Enter); return; }
            if (k.eKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame) { Do(Cmd.Next); return; } if (k.qKey.wasPressedThisFrame) { Do(Cmd.Previous); return; }
            if (k.wKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame) Do(Cmd.Up); if (k.sKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame) Do(Cmd.Down);
            // przytrzymana strzalka przesuwa suwak dalej
            bool l = k.aKey.isPressed || k.leftArrowKey.isPressed, r = k.dKey.isPressed || k.rightArrowKey.isPressed; if (l == r) { again = 0; return; }
            if (again == 0 || rows[pick].bar != null && Time.unscaledTime > again) { Do(l ? Cmd.Left : Cmd.Right); again = Time.unscaledTime + (again == 0 ? .4f : .06f); }
        }
        void Mouse_()
        {
            var m = Mouse.current; if (m == null) return; var p = Point(); bool moved = (p - mouse).sqrMagnitude > 1, click = m.leftButton.wasPressedThisFrame; mouse = p; Lay();
            if (dragged >= 0) { if (m.leftButton.isPressed) { var b = Bar(rows[dragged].at); rows[dragged].drag(Mathf.Clamp01((p.x - b.x) / b.width)); } else dragged = -1; return; }
            if (page == Page.Settings && click) for (int i = 0; i < Tabs.Length; i++) if (TabAt(i).Contains(p)) { tab = i; Show(page); Sound(tick); return; }
            int hit = rows.FindIndex(x => x.at.Contains(p)); if (hit < 0 || rows[hit].Dead) return; if ((moved || click) && hit != pick) { pick = hit; if (!click) Sound(tick); } if (!click) return; var r = rows[hit];
            if (r.bar != null) { var b = Bar(r.at); if (p.x > b.x - 14 && p.x < b.xMax + 14) { dragged = hit; r.drag(Mathf.Clamp01((p.x - b.x) / b.width)); } } else if (r.step != null) Do(p.x > r.at.xMax - ValueW && p.x < r.at.xMax - ValueW / 2 ? Cmd.Left : Cmd.Right); else Do(Cmd.Enter);
        }

        // ---------- uklad: wysokosc ekranu to zawsze 900 ----------
        const float H = 900, ValueW = 380, RowH = 38; static float W { get { return Screen.width * H / Screen.height; } }
        static Vector2 Point() { var p = Inp.Point; float k = H / Screen.height; return new Vector2(p.x * k, (Screen.height - p.y) * k); }
        static float Wide { get { return Mathf.Min(W - 120, 1000); } } static float Left { get { return (W - Wide) / 2; } }
        static Rect TabAt(int i) { float w = Wide / Tabs.Length; return new Rect(Left + i * w, 140, w - 8, 46); }
        /// Suwak w prawej czesci wiersza; za nim liczba
        static Rect Bar(Rect r) { return new Rect(r.xMax - ValueW + 24, r.center.y - 4, ValueW - 134, 8); }
        void Lay()
        {
            float y = page == Page.Settings ? 214 : 470; for (int i = 0; i < rows.Count; i++) { if (page == Page.Settings) { if (i == rows.Count - 2) y += 12; rows[i].at = new Rect(Left, y, Wide, RowH); y += RowH; } else { rows[i].at = new Rect(70, y, 420, 62); y += 66; } }
        }

        // ---------- rysowanie ----------
        static readonly Color Amber = new Color(1, .66f, .24f), Cream = new Color(.96f, .90f, .78f), Dim = new Color(.96f, .90f, .78f, .55f), Ink = new Color(.030f, .024f, .020f);
        GUIStyle big, item, head, text, right, mid; Texture2D shade;
        void OnGUI()
        {
            GUI.depth = 5; if (!On || Event.current.type != EventType.Repaint) return; float k = Screen.height / H, w = W; GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1)); if (big == null) Styles(); Lay();
            if (page == Page.Settings) Settings(w); else Front(w);
            float dark = title ? Mathf.Clamp01(1 - (Time.unscaledTime - shown - .3f) / FadeIn) : 0; if (leave >= 0) dark = Mathf.Max(dark, Mathf.Clamp01((Time.unscaledTime - leave) / (FadeOut * .85f))); if (dark > 0) Box(new Rect(0, 0, w, H), new Color(0, 0, 0, dark));
        }
        void Front(float w)
        {
            if (!title) Box(new Rect(0, 0, w, H), new Color(0, 0, 0, .35f)); GUI.color = Ink; GUI.DrawTexture(new Rect(0, 0, Mathf.Min(w, 900), H), shade); GUI.color = Color.white;
            Txt(new Rect(68, 150, 900, 84), "MINE YOUR", big, Cream); Txt(new Rect(68, 226, 900, 84), "BUSINESS", big, Amber); Hazard(new Rect(72, 326, 420, 12)); Txt(new Rect(72, 350, 600, 34), title ? "SHAFT 09 IS HIRING. NOBODY ASKS WHY." : "PAUSED. THE MINE IS NOT.", text, Dim);
            for (int i = 0; i < rows.Count; i++) { var r = rows[i]; bool on = i == pick; if (on) { Box(new Rect(r.at.x - 70, r.at.y + 4, 420, r.at.height - 8), new Color(1, .66f, .24f, .13f)); Box(new Rect(r.at.x - 70, r.at.y + 4, 10, r.at.height - 8), Amber); } Txt(new Rect(r.at.x + (on ? 14 : 0), r.at.y, r.at.width, r.at.height), r.name, item, on ? Amber : Cream); }
            Txt(new Rect(72, H - 62, 800, 30), title ? "W/S choose     Enter select" : "W/S choose     Enter select     Esc back to the game", text, Dim);
        }
        void Settings(float w)
        {
            Box(new Rect(0, 0, w, H), new Color(Ink.r, Ink.g, Ink.b, .86f)); float x = Left, wide = Wide; Txt(new Rect(x, 58, wide, 60), "SETTINGS", head, Cream); Hazard(new Rect(x, 122, wide - 8, 6));
            for (int i = 0; i < Tabs.Length; i++) { var t = TabAt(i); bool on = i == tab; Box(t, on ? Amber : t.Contains(mouse) ? new Color(1, .66f, .24f, .22f) : new Color(1, .66f, .24f, .10f)); if (on) Flat(t, Tabs[i], mid, Ink); else Txt(t, Tabs[i], mid, Cream); }
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i]; bool on = i == pick, dead = r.Dead; var c = dead ? new Color(Cream.r, Cream.g, Cream.b, .28f) : on ? Amber : Cream; if (on) { Box(r.at, new Color(1, .66f, .24f, .12f)); Box(new Rect(r.at.x, r.at.y, 5, r.at.height), Amber); } else if (i % 2 == 0) Box(r.at, new Color(1, 1, 1, .025f));
                Txt(new Rect(r.at.x + 20, r.at.y, wide - ValueW - 20, r.at.height), r.name, text, c); if (r.value == null) continue; var v = new Rect(r.at.xMax - ValueW, r.at.y, ValueW - 20, r.at.height);
                if (r.bar != null) { var b = Bar(r.at); float q = b.width * r.bar(); Box(b, new Color(1, 1, 1, .14f)); Box(new Rect(b.x, b.y, q, b.height), c); Box(new Rect(b.x + q - 5, b.y - 6, 10, b.height + 12), on ? Cream : c); Txt(v, r.value(), right, c); }
                else { Txt(v, r.value(), mid, c); if (r.step != null && !dead) { Txt(new Rect(v.x + 4, v.y, 30, v.height), "<", mid, on ? Amber : Dim); Txt(new Rect(v.xMax - 34, v.y, 30, v.height), ">", mid, on ? Amber : Dim); } }
            }
            if (!string.IsNullOrEmpty(rows[pick].help)) Txt(new Rect(x + 20, H - 92, wide, 30), rows[pick].help, text, Cream); Txt(new Rect(x + 20, H - 54, wide, 30), "W/S choose     A/D change     Q/E page     Esc back", text, Dim);
        }
        /// Pasek ostrzegawczy z ukosnych czesci
        void Hazard(Rect r) { Box(r, Ink); float s = r.height * 1.6f; int n = Mathf.CeilToInt(r.width / (s * 2)); for (int i = 0; i < n; i++) for (int j = 0; j < 4; j++) { float a = r.x + i * s * 2 + (3 - j) * r.height / 4, b = Mathf.Min(a + s, r.xMax); if (b > a) Box(new Rect(a, r.y + j * r.height / 4, b - a, r.height / 4), Amber); } }
        void Styles()
        {
            var f = Resources.Load<Font>("CaveTest/MapFont"); var t = Resources.Load<Font>("CaveTest/MapTitle"); big = new GUIStyle(GUI.skin.label) { font = t, fontSize = 74, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Overflow }; item = new GUIStyle(big) { fontSize = 38 }; head = new GUIStyle(big) { fontSize = 44 };
            text = new GUIStyle(big) { font = f, fontSize = 20 }; right = new GUIStyle(text) { alignment = TextAnchor.MiddleRight }; mid = new GUIStyle(text) { alignment = TextAnchor.MiddleCenter };
            // ciemna strona pod napisami, gasnaca w prawo
            shade = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave }; for (int i = 0; i < 64; i++) { float a = 1 - i / 63f; shade.SetPixel(i, 0, new Color(1, 1, 1, .94f * a * a * (3 - 2 * a))); } shade.Apply(false, true);
        }
        static void Flat(Rect r, string s, GUIStyle g, Color c) { GUI.color = c; GUI.Label(r, s, g); GUI.color = Color.white; }
        static void Txt(Rect r, string s, GUIStyle g, Color c) { Flat(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), s, g, new Color(0, 0, 0, .75f * c.a)); Flat(r, s, g, c); }
        static void Box(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
    }
}
