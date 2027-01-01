using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace CaveTest
{
    /// Sprawdza menu glowne, ustawienia i menu pod Esc. Zdjecia i log w Logs/CaveTest (N_*.jpg, menu.txt). Menu: Szyb 09 > Test menu.
    /// Okno Game musi byc widoczne, bo zdjecia sa z calego ekranu. Ustawienia gracza wracaja po tescie.
    public class MenuTest : MonoBehaviour
    {
        Game g; StreamWriter log; int errors, bad; float[] was; bool[] flags; int cap; GfxLevel level; string keys; bool kept;
        IEnumerator Start()
        {
            g = FindAnyObjectByType<Game>(); Directory.CreateDirectory(AutoTest.Dir); log = new StreamWriter(Path.Combine(AutoTest.Dir, "menu.txt"), false) { AutoFlush = true }; Application.logMessageReceived += Got; W("START n1 " + Application.unityVersion); Keep(); yield return new WaitForSecondsRealtime(3);
            yield return StartCoroutine(Run()); W("KONIEC bledy " + errors + " zle wyniki " + bad);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
        void OnDestroy() { Back(); Application.logMessageReceived -= Got; if (log != null) log.Close(); log = null; }
        void Keep()
        {
            was = new[] { Options.Fov, Options.Bright, Options.Master, Options.Effects, Options.Music, Options.Sense }; flags = new[] { Gfx.Counter, Options.Shake, Options.Hints, Gfx.VSync, Options.Grain, Options.Quiet, Options.Invert, Options.Thin }; cap = Gfx.Cap; level = Gfx.Level; Binds.Save(); keys = PlayerPrefs.GetString("CaveTest.keys", ""); kept = true;
        }
        void Back()
        {
            if (!kept) return; kept = false; Options.Fov = was[0]; Options.Bright = was[1]; Options.Master = was[2]; Options.Effects = was[3]; Options.Music = was[4]; Options.Sense = was[5]; Gfx.Counter = flags[0]; Options.Shake = flags[1]; Options.Hints = flags[2]; Gfx.VSync = flags[3]; Options.Grain = flags[4]; Options.Quiet = flags[5]; Options.Invert = flags[6]; Options.Thin = flags[7]; Gfx.Cap = cap;
            PlayerPrefs.SetString("CaveTest.keys", keys); Binds.Load(); if (Gfx.Level != level) Gfx.Set(level); Options.Apply(); Options.Save();
        }
        void W(string s) { if (log != null) log.WriteLine(Time.realtimeSinceStartup.ToString("0.0") + " " + s); }
        void Got(string m, string st, LogType t) { if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; W("BLAD " + m + "\n" + st); } }
        void Is(string what, bool ok) { if (!ok) bad++; W((ok ? "OK " : "ZLE ") + what); }
        IEnumerator Shot(string n) { yield return null; yield return new WaitForEndOfFrame(); var t = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(AutoTest.Dir, "N_" + n + ".jpg"), t.EncodeToJPG(92)); Destroy(t); }

        IEnumerator Run()
        {
            var f = g.front; Is("start w menu, gracz czeka", f.page == MainMenu.Page.Title && g.cut && g.player.locked && Cursor.lockState != CursorLockMode.Locked); yield return StartCoroutine(Shot("1_menu"));
            var eye = g.player.cam.transform.position; Is("scenka z pociagiem stoi pod lobby", FindAnyObjectByType<MenuScene>() && eye.y < -500); yield return new WaitForSecondsRealtime(2); yield return StartCoroutine(Shot("1_menu_2s_pozniej"));
            foreach (var n in new[] { "HOST GAME", "JOIN GAME" }) { Is("jest przycisk " + n, f.Find(n)); f.Do(MainMenu.Cmd.Enter); yield return null; Is(n + " na razie nic nie uruchamia", f.page == MainMenu.Page.Title && g.cut); } yield return new WaitForSecondsRealtime(1.5f); yield return StartCoroutine(Shot("1_menu_host_join"));
            f.Find("SETTINGS"); f.Do(MainMenu.Cmd.Enter); Is("ustawienia otwarte", f.page == MainMenu.Page.Settings); string[] tabs = { "gra", "grafika", "dzwiek", "sterowanie" };
            for (int i = 0; i < 4; i++) { f.Open(i); yield return new WaitForSecondsRealtime(.3f); yield return StartCoroutine(Shot("2_" + tabs[i])); }

            f.Open(0); Options.Reset(0); f.Find("FIELD OF VIEW"); f.Do(MainMenu.Cmd.Right); Is("pole widzenia " + g.player.cam.fieldOfView, Mathf.Abs(g.player.cam.fieldOfView - 76) < .01f); Is("SAVE jest na stronie", f.Find("SAVE")); f.Do(MainMenu.Cmd.Enter); Is("SAVE zapisuje i zostaje w ustawieniach", f.Saved && f.page == MainMenu.Page.Settings && Mathf.Abs(PlayerPrefs.GetFloat("CaveTest.opt.fov", 0) - 76) < .01f); yield return StartCoroutine(Shot("2_zapisane")); f.Find("FPS COUNTER"); f.Do(MainMenu.Cmd.Enter); Is("licznik FPS wylaczony", !g.GetComponent<FrameMeter>().enabled); f.Do(MainMenu.Cmd.Enter); Is("licznik FPS wlaczony", g.GetComponent<FrameMeter>().enabled);
            Is("HUD z kamienia na start", !Options.Thin); f.Find("GAME HUD"); f.Do(MainMenu.Cmd.Right); Is("cienki HUD: " + f.Value, Options.Thin && f.Value == "THIN"); Options.Save(); Is("wybor HUD zapisany", PlayerPrefs.GetInt("CaveTest.opt.thinhud", 0) == 1); f.Do(MainMenu.Cmd.Right); Is("znowu kamienny HUD: " + f.Value, !Options.Thin && f.Value == "STONE");
            f.Find("CAMERA SHAKE"); f.Do(MainMenu.Cmd.Enter); g.player.shake = 1; Is("bez trzesienia kamery", g.player.shake == 0); f.Do(MainMenu.Cmd.Enter);
            f.Open(1); Options.Reset(1); f.Find("QUALITY"); for (int i = 0; i < 3; i++) { f.Do(MainMenu.Cmd.Right); Is("jakosc w menu i w grze: " + f.Value + " " + Gfx.Level, string.Equals(f.Value, Gfx.Level.ToString(), StringComparison.OrdinalIgnoreCase)); yield return new WaitForSecondsRealtime(.3f); }
            f.Find("FPS LIMIT"); int free = Gfx.Cap; f.Do(MainMenu.Cmd.Right); Is("limit nie dziala przy VSync", Gfx.Cap == free); f.Find("VSYNC"); f.Do(MainMenu.Cmd.Enter); Is("vsync wylaczony", !Gfx.VSync && QualitySettings.vSyncCount == 0); f.Find("FPS LIMIT"); f.Do(MainMenu.Cmd.Right); Is("limit 30: " + Application.targetFrameRate, Application.targetFrameRate == 30); f.Do(MainMenu.Cmd.Left); Is("bez limitu: " + Application.targetFrameRate, Application.targetFrameRate == -1);
            ColorAdjustments ca; g.post.TryGet(out ca); float e = ca.postExposure.value; f.Find("BRIGHTNESS"); f.Do(MainMenu.Cmd.Right); Is("jasnosc", Mathf.Abs(ca.postExposure.value - e - .1f) < .001f);
            f.Open(2); Options.Reset(2); f.Find("MASTER VOLUME"); f.Do(MainMenu.Cmd.Left); yield return null; Is("glosnosc " + Options.Master, Mathf.Abs(Options.Master - .95f) < .001f && (!Application.isFocused || Mathf.Abs(AudioListener.volume - .95f) < .001f));
            f.Open(3); Options.Reset(3); Binds.Set(Key.E, Key.F); Is("E i F zamienione miejscami", Binds.Of(Key.E) == Key.F && Binds.Of(Key.F) == Key.E); Binds.Save(); Binds.Load(); Is("klawisze zapisane, podpowiedz " + Binds.Fix("[E] Use"), Binds.Of(Key.E) == Key.F && Binds.Fix("[E] Use") != "[E] Use"); Is("Esc nie mozna przypisac", !Binds.Set(Key.E, Key.Escape)); yield return StartCoroutine(Shot("3_zamienione_klawisze"));
            Options.Reset(3); Is("klawisze domyslne", Binds.Of(Key.E) == Key.E); f.Do(MainMenu.Cmd.Back); Is("powrot do menu", f.page == MainMenu.Page.Title);

            // Play: najpierw bez intra, potem z udawanym intrem
            var intro = Game.Intro; try
            {
                Game.Intro = null; f.Find("PLAY"); f.Do(MainMenu.Cmd.Enter); yield return new WaitForSecondsRealtime(1.2f); Is("gra ruszyla", !f.On && !g.cut && !g.player.locked && !Inp.shut); var c = g.player.cam.transform; Is("kamera w glowie gracza", (c.position - g.player.transform.position).magnitude < 2.2f); Is("lampa swieci", g.player.lamp.enabled); Is("scenka menu usunieta, pole widzenia gracza", !FindAnyObjectByType<MenuScene>() && Mathf.Abs(g.player.cam.fieldOfView - Options.Fov) < .01f); yield return new WaitForSecondsRealtime(1.5f); yield return StartCoroutine(Shot("4_gra"));
                Is("pauza sie otwiera", f.Pause() && f.On && Inp.shut); yield return new WaitForSecondsRealtime(.3f); yield return StartCoroutine(Shot("5_pauza")); f.Do(MainMenu.Cmd.Back); yield return null; yield return null; Is("powrot do gry", !f.On && !Inp.shut);
                f.Pause(); f.Find("MAIN MENU"); f.Do(MainMenu.Cmd.Enter); yield return null; Is("znowu menu glowne", f.page == MainMenu.Page.Title && g.cut && g.player.locked);
                Action end = null; Game.Intro = (x, done) => end = done; f.Find("PLAY"); f.Do(MainMenu.Cmd.Enter); yield return new WaitForSecondsRealtime(1.2f); Is("intro wywolane, gra czeka", end != null && g.cut && g.player.locked && !f.On); if (end != null) end(); Is("po intrze gra rusza", !g.cut && !g.player.locked);
            }
            finally { Game.Intro = intro; }
        }
    }
}
