using System.Collections;
using System.IO;
using UnityEngine;

namespace CaveTest
{
    /// Sprawdza intro sam: oglada cale, potem pomija je w mieszkaniu i na windzie. Zdjecia i log w Logs/CaveTest (I_*.jpg, intro.txt).
    public class IntroTest : MonoBehaviour
    {
        public const string Version = "i2"; Game g; StreamWriter log; int errors, calls; RenderTexture rt;

        IEnumerator Start()
        {
            g = FindAnyObjectByType<Game>(); Directory.CreateDirectory(AutoTest.Dir); log = new StreamWriter(Path.Combine(AutoTest.Dir, "intro.txt"), false) { AutoFlush = true }; Application.logMessageReceived += Got; File.WriteAllText(Path.Combine(AutoTest.Dir, "intro_done.txt"), Version); W("START " + Version);
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
            Inp.test = true; yield return new WaitForSeconds(1.5f); yield return StartCoroutine(Whole()); yield return StartCoroutine(Skipped("MIESZKANIE", Shot.Home, 2)); yield return StartCoroutine(Skipped("WINDA", Shot.Leave, 1.5f)); W("KONIEC bledy " + errors); Inp.test = false;
#if UNITY_EDITOR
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
        void Save(Texture2D t, string n) { File.WriteAllBytes(Path.Combine(AutoTest.Dir, "I_" + n + ".jpg"), t.EncodeToJPG(90)); Destroy(t); }
        /// To samo, co robi menu po kliknieciu Play
        void Play() { calls = 0; g.player.Teleport(Lobby.Spawn, -90); g.player.locked = true; g.cut = true; Game.Intro(g, () => { calls++; g.cut = false; g.player.locked = false; }); }
        void After(string n, int lamps, float fov) { var p = g.player; var l = g.lobby.lift; W(n + ": done " + calls + " raz, gracz " + p.transform.position + ", na platformie " + l.On(p.transform.position) + ", platforma " + l.Y.ToString("0.00") + ", kamera " + p.cam.transform.localPosition + " fov " + p.cam.fieldOfView.ToString("0") + " (bylo " + fov.ToString("0") + "), lampa na kasku " + p.lamp.enabled + ", gracz stoi " + p.locked + ", lampy " + g.lobby.look.lamps.Count + " (bylo " + lamps + "), mieszkanie zostalo " + (FindAnyObjectByType<IntroSet>() != null)); }

        /// Zdjecia w wybranych sekundach kazdego ujecia i czas klatki
        IEnumerator Whole()
        {
            int lamps = g.lobby.look.lamps.Count; float fov = g.player.cam.fieldOfView, t0 = Time.realtimeSinceStartup; if (Game.Intro == null) { W("BRAK Game.Intro"); yield break; } Play(); while (IntroFilm.Now && !IntroFilm.Now.Ready) yield return null; if (!IntroFilm.Now) { W("INTRO NIE RUSZYLO"); After("PO", lamps, fov); yield break; } W("wczytanie " + (Time.realtimeSinceStartup - t0).ToString("0.00") + " s");
            var at = new[] { new[] { 1.2f, 4.6f, 7 }, new[] { 1, 1.7f, 2.8f }, new[] { 2f }, new[] { 4f }, new[] { 1, 3f }, new[] { 1, 3.5f }, new[] { 2f }, new[] { 1, 2.2f }, new[] { 4, 6.5f }, new[] { 1.8f }, new[] { 1, 2.8f }, new[] { 1, 4f }, new[] { .3f, 1.4f, 2, 3f } }; var seen = Shot.Home; int k = 0, frames = 0; float sum = 0, worst = 0; bool shot = true;
            while (IntroFilm.Now)
            {
                yield return new WaitForEndOfFrame(); var f = IntroFilm.Now; if (!f) break; if (f.shot != seen) { Pace(seen, frames, sum, worst); seen = f.shot; k = frames = 0; sum = worst = 0; shot = true; }
                // klatki ze zdjeciem i pierwsza po cieciu nie licza sie do czasu
                float d = Time.unscaledDeltaTime; if (!shot && f.t > .1f) { frames++; sum += d; worst = Mathf.Max(worst, d); } shot = false; var a = at[(int)f.shot]; if (k >= a.Length || f.t < a[k]) continue; string n = ((int)f.shot + 1).ToString("00") + "_" + f.shot + k++; shot = true; Cam(n); if (IntroPlan.Paper(f.shot)) Save(ScreenCapture.CaptureScreenshotAsTexture(), n + "_ekran"); if (f.Actor && f.Actor.gameObject.activeInHierarchy) { var h = g.player.cam.WorldToViewportPoint(f.Actor.pose.head.position); W(n + " glowa Janusza w kadrze " + h.x.ToString("0.00") + " " + h.y.ToString("0.00") + " odleglosc " + h.z.ToString("0.0")); }
            }
            Pace(seen, frames, sum, worst); W("cale intro " + (Time.realtimeSinceStartup - t0).ToString("0") + " s"); yield return null; After("PO", lamps, fov); yield return new WaitForSeconds(.5f); Cam("20_po"); var p0 = g.player.transform.position; g.player.auto = new Vector2(0, 1); yield return new WaitForSeconds(1); g.player.auto = Vector2.zero; W("po intro gracz idzie: " + (g.player.transform.position - p0).magnitude.ToString("0.0") + " m w sekunde");
        }
        void Pace(Shot s, int n, float sum, float worst) { if (n > 0) W("CZAS " + s + ": srednio " + (sum / n * 1000).ToString("0.0") + " ms, najgorzej " + (worst * 1000).ToString("0.0") + " ms, klatek " + n); }
        IEnumerator Skipped(string n, Shot s, float t)
        {
            int lamps = g.lobby.look.lamps.Count; float fov = g.player.cam.fieldOfView; Play(); while (IntroFilm.Now && !(IntroFilm.Now.shot == s && IntroFilm.Now.t > t)) yield return null; if (IntroFilm.Now) IntroFilm.Now.Skip(); float t0 = Time.time; while (IntroFilm.Now && Time.time - t0 < 5) yield return null; yield return null; After("POMINIETE " + n, lamps, fov); yield return new WaitForSeconds(1.6f); Cam("21_pominiete_" + n);
        }
    }
}
