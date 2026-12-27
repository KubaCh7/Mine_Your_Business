using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace CaveTest
{
    /// Sprawdza winde sam: podchodzi do komputera, otwiera ekran, zjezdza, obchodzi pokoj pracodawcy, wraca na gore. Zdjecia i log w Logs/CaveTest (W_*.jpg, lift.txt).
    public class LiftTest : MonoBehaviour
    {
        public const string Version = "w2"; Game g; StreamWriter log; int errors; RenderTexture rt;

        IEnumerator Start()
        {
            g = FindAnyObjectByType<Game>(); Directory.CreateDirectory(AutoTest.Dir); log = new StreamWriter(Path.Combine(AutoTest.Dir, "lift.txt"), false) { AutoFlush = true }; Application.logMessageReceived += Got; File.WriteAllText(Path.Combine(AutoTest.Dir, "lift_done.txt"), Version); W("START " + Version);
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = false; foreach (var n in new[] { "Boss", "BossGlass", "BossScreen" }) { var s = Resources.Load<Shader>("CaveTest/" + n); if (!s) { W("BRAK SHADERA " + n); continue; } foreach (var m in UnityEditor.ShaderUtil.GetShaderMessages(s)) W("SHADER " + n + " " + m.severity + ": " + m.message + " (" + Path.GetFileName(m.file) + ":" + m.line + ")"); }
#endif
            Inp.test = true; yield return new WaitForSeconds(1.5f); yield return StartCoroutine(Run()); W("KONIEC bledy " + errors); Inp.test = false;
#if UNITY_EDITOR
            foreach (var n in new[] { "Boss", "BossGlass", "BossScreen" }) { var s = Resources.Load<Shader>("CaveTest/" + n); if (s) foreach (var m in UnityEditor.ShaderUtil.GetShaderMessages(s)) W("SHADER " + n + " " + m.severity + ": " + m.message + " (" + Path.GetFileName(m.file) + ":" + m.line + ")"); }
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
        void OnDestroy()
        {
            Inp.test = false; Application.logMessageReceived -= Got; if (log != null) log.Close(); log = null; if (rt) { rt.Release(); Destroy(rt); }
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = true;
#endif
        }
        void W(string s) { if (log != null) log.WriteLine(Time.realtimeSinceStartup.ToString("0.0") + " " + s); }
        void Got(string m, string st, LogType t) { if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; if (errors < 30) W("BLAD " + m + "\n" + st); } }
        /// Obraz z kamery gracza, dziala tez przy schowanym oknie
        void Cam(string n) { var c = g.player.cam; if (!rt) rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); c.targetTexture = rt; c.Render(); c.targetTexture = null; var old = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(1280, 720, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); t.Apply(); RenderTexture.active = old; Save(t, n); }
        /// Caly ekran z napisami; wychodzi tylko, gdy okno gry jest widoczne
        IEnumerator Full(string n) { yield return new WaitForEndOfFrame(); Save(ScreenCapture.CaptureScreenshotAsTexture(), n); }
        void Save(Texture2D t, string n) { File.WriteAllBytes(Path.Combine(AutoTest.Dir, "W_" + n + ".jpg"), t.EncodeToJPG(90)); Destroy(t); }
        /// Czy sciany i podloga pokoju naprawde sie rysuja
        void Seen(string when)
        {
            string x = ""; foreach (var r in g.lobby.lift.room.GetComponentsInChildren<MeshRenderer>()) if (r.name == "Sciany" || r.name == "Podloga") x += " " + r.name + "=" + r.isVisible; int n = 0, sh = 0; foreach (var a in g.lobby.look.lamps) if (a.l && a.l.enabled) { n++; if (a.l.shadows != LightShadows.None) sh++; }
#if UNITY_EDITOR
            x += " kompiluje " + UnityEditor.ShaderUtil.anythingCompiling;
#endif
            W("BEZ LAMPY " + when + ":" + x + " lampy " + n + " z cieniem " + sh + " kamera " + g.player.cam.transform.position);
        }
        IEnumerator View(string n, float x, float z, float yaw, float tilt) { g.player.Teleport(new Vector3(x, BossRoom.Floor + .1f, z), yaw); g.player.Tilt(tilt); yield return new WaitForSeconds(.9f); Cam(n); }

        IEnumerator Ride(string n, Lift l, float to)
        {
            float t0 = Time.time, worst = 0; int shot = 0; bool par = false; while (l.Moving == 0 && Time.time - t0 < 5) yield return null; W(n + ": rusza po " + (Time.time - t0).ToString("0.0") + " s"); t0 = Time.time;
            while (l.Moving != 0 && Time.time - t0 < 40) { yield return null; float d = g.player.transform.position.y - l.Y; worst = Mathf.Max(worst, Mathf.Abs(d - .09f)); par |= g.player.transform.parent; float k = Mathf.Abs(l.Y / BossRoom.Floor); if (n == "DOL" && shot < 4 && k > new[] { .2f, .58f, .80f, .92f }[shot]) Cam("3_zjazd" + shot++); }
            W(n + ": " + (Time.time - t0).ToString("0.0") + " s, platforma " + l.Y.ToString("0.00") + " (cel " + to + "), gracz " + g.player.transform.position + ", najwieksze odchylenie od podlogi " + worst.ToString("0.00") + " m, na platformie " + l.On(g.player.transform.position) + ", jechal z platforma " + par + ", zdrowie " + g.player.health.ToString("0"));
        }
        IEnumerator Run()
        {
            var l = g.lobby.lift; W("WINDA " + (l != null) + " pokoj " + (l && l.room) + " pracodawca " + (l && l.room && l.room.boss)); if (!l) yield break; var stand = new Vector3(2.05f, .3f, 2.55f);
            g.player.Teleport(new Vector3(-1.5f, .3f, -2.2f), 45); yield return new WaitForSeconds(.8f); Cam("1_winda"); g.player.Teleport(stand, 45); g.player.Tilt(12); yield return new WaitForSeconds(.8f); Cam("1_monitor");
            Action act; string h = l.Hint(out act); W("PODPOWIEDZ [" + h + "] gracz " + g.player.transform.position); if (act == null) yield break; act(); yield return new WaitForSeconds(2); W("OTWARTE " + l.open + " ekran " + l.Full + " gracz stoi " + g.player.locked); yield return StartCoroutine(Full("2_ekran_dol")); l.page.Row(-1); yield return new WaitForSeconds(.8f); yield return StartCoroutine(Full("2_ekran_zamkniete")); bool sent = l.page.Ready; l.page.Row(1); yield return null; W("ZAPIECZETOWANE nie jedzie " + !sent + ", na dol gotowe " + l.page.Ready); l.page.Press(); yield return new WaitForSeconds(.5f); yield return StartCoroutine(Full("2_ekran_rusza"));
            g.player.Tilt(0); yield return StartCoroutine(Ride("DOL", l, BossRoom.Floor)); W("KURSOR " + Cursor.lockState + " gracz wolny " + !g.player.locked + " rodzic " + (g.player.transform.parent != null)); g.player.Tilt(0); g.player.Face(Vector3.forward); yield return new WaitForSeconds(1.2f); Cam("4_przyjazd"); yield return StartCoroutine(View("4_tabliczka", 2.1f, 5.4f, 12, 4));
            // przejscie na wlasnych nogach z windy pod lade: czy nic nie blokuje i nic nie przeszkadza
            g.player.Teleport(new Vector3(0, BossRoom.Floor + .15f, 1), 0); g.player.auto = new Vector2(0, 1); yield return new WaitForSeconds(7.5f); g.player.auto = Vector2.zero; var p = g.player.transform.position; W("SPACER do z " + p.z.ToString("0.0") + ", wysokosc nad podloga " + (p.y - BossRoom.Floor).ToString("0.00") + ", nie cofnelo do lobby " + BossRoom.Inside(p));
            yield return StartCoroutine(View("5_przed_szefem", 0, 23.4f, 0, -12)); yield return StartCoroutine(Full("5_przed_szefem_ekran")); yield return StartCoroutine(View("5_blisko", 0, 27, 0, -18)); yield return StartCoroutine(View("6_skarbiec", 3, 17.5f, -90, -4)); yield return StartCoroutine(View("6_ekran", -3, 17.6f, 90, -10)); yield return StartCoroutine(View("6_gablota", -4.6f, 12.2f, -90, 14)); yield return StartCoroutine(View("6_kilof", -4.6f, 17.8f, -90, 14)); yield return StartCoroutine(View("7_powrot", 0, 22, 180, -4)); yield return StartCoroutine(View("7_straznik", 2.4f, 25.2f, 40, -8));
            g.player.lamp.enabled = g.player.spill.enabled = false; yield return StartCoroutine(View("8_bez_lampy", 0, 8, 0, -4)); Seen("od razu"); yield return new WaitForSeconds(3); Cam("8_bez_lampy_pozniej"); Seen("po 3 s"); yield return StartCoroutine(View("8_bez_lampy_szef", 0, 23.4f, 0, -12)); yield return StartCoroutine(Full("8_bez_lampy_ekran")); g.player.lamp.enabled = g.player.spill.enabled = true;
            // czas rysowania klatki w pokoju i na placu
            var sw = System.Diagnostics.Stopwatch.StartNew(); int f0 = Time.frameCount; yield return new WaitForSeconds(2); W("KLATKI w pokoju " + ((Time.frameCount - f0) / sw.Elapsed.TotalSeconds).ToString("0") + " na sekunde");
            g.player.Teleport(new Vector3(2.05f, BossRoom.Floor + .3f, 2.55f), 45); g.player.Tilt(12); yield return new WaitForSeconds(.8f); h = l.Hint(out act); W("PODPOWIEDZ NA DOLE [" + h + "]"); if (act == null) yield break; act(); yield return new WaitForSeconds(2); yield return StartCoroutine(Full("9_ekran_gora")); l.page.Press(); yield return StartCoroutine(Ride("GORA", l, 0)); yield return new WaitForSeconds(1); Cam("9_plac");
            // gracz znika z dolu bez windy: platforma sama wraca na plac
            l.Send(true); while (l.Moving != 0) yield return null; W("na dole " + l.Y.ToString("0.0")); g.player.Teleport(Lobby.Spawn, -90); yield return new WaitForSeconds(.5f); W("PO PRZENIESIENIU platforma na gorze " + (l.Y > -.01f) + ", gracz " + g.player.transform.position);
        }
    }
}
