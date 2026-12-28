using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CaveTest
{
    /// Mierzy szybkosc na trzech poziomach jakosci w tych samych miejscach: lobby i trzy jaskinie. Menu: Szyb 09 > Test graphics.
    /// Wynik: Logs/CaveTest/gfx.txt i zdjecia G_*.jpg do porownania wygladu.
    public class GfxTest : MonoBehaviour
    {
        const int Wide = 1920, High = 1080, Frames = 120; Game g; StreamWriter log; RenderTexture rt; Texture2D dot; GfxLevel was; int errors;

        IEnumerator Start()
        {
            g = FindAnyObjectByType<Game>(); was = Gfx.Level; Directory.CreateDirectory(AutoTest.Dir); log = new StreamWriter(Path.Combine(AutoTest.Dir, "gfx.txt"), false) { AutoFlush = true }; Application.logMessageReceived += Got;
            W("START " + Application.unityVersion + " | " + SystemInfo.graphicsDeviceName + " " + SystemInfo.graphicsMemorySize + " MB | " + SystemInfo.processorType + " | RAM " + SystemInfo.systemMemorySize + " MB | poziom dobrany sam: " + was);
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
            rt = new RenderTexture(Wide, High, 24, RenderTextureFormat.ARGB32); dot = new Texture2D(1, 1, TextureFormat.RGB24, false); Inp.test = true; yield return new WaitForSeconds(2);
            foreach (var yaw in new[] { -90f, 90f }) { g.player.Teleport(Lobby.Spawn, yaw); yield return new WaitForSeconds(1); yield return StartCoroutine(Compare("lobby_" + (yaw < 0 ? "peron" : "plac"))); }
            yield return StartCoroutine(Walk(GfxLevel.High)); yield return StartCoroutine(Walk(GfxLevel.Low)); Inp.test = true;
            foreach (CaveType t in System.Enum.GetValues(typeof(CaveType)))
            {
                g.Go(t, 200 + (int)t); yield return null; float limit = Time.realtimeSinceStartup + 90; while ((g.busy || !g.world) && Time.realtimeSinceStartup < limit) yield return null;
                if (g.busy || !g.world) { W("BLAD jaskinia sie nie wczytala: " + t); continue; }
                yield return new WaitForSeconds(1); yield return StartCoroutine(Compare(t + "_stacja"));
            }
            W("KONIEC bledy " + errors);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
        void OnDestroy()
        {
            Gfx.hold = false; if (g) Gfx.Set(was, false); Inp.test = false; Application.logMessageReceived -= Got; if (log != null) log.Close(); log = null; if (rt) { rt.Release(); Destroy(rt); } if (dot) Destroy(dot);
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = true;
#endif
        }
        void W(string s) { if (log != null) log.WriteLine(s); }
        void Got(string m, string st, LogType t) { if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; if (errors < 30) W("BLAD " + m + "\n" + st); } }

        /// Zwykla gra: 30 sekund chodzenia wokol windy z ustawieniami gracza. Wypisuje srednia, najgorsze klatki i co sie w nich dzialo
        IEnumerator Walk(GfxLevel level)
        {
            Gfx.hold = false; Gfx.Set(level, false); Gfx.VSync = Gfx.VSync; var p = g.player; p.Teleport(Lobby.Spawn, 90); p.locked = false; FrameLog.Restart(); float end = Time.time + 33, stuck = 0, turn = 0; var was = p.transform.position;
            while (Time.time < end)
            {
                var a = p.transform.position; float r = new Vector2(a.x, a.z).magnitude; var way = new Vector3(-a.z, 0, a.x).normalized - new Vector3(a.x, 0, a.z).normalized * Mathf.Clamp((r - 12) * .3f, -1, 1);
                stuck = (a - was).magnitude < Time.deltaTime ? stuck + Time.deltaTime : 0; was = a; if (stuck > .6f) { stuck = 0; turn = 1; p.autoJump = true; } turn = Mathf.MoveTowards(turn, 0, Time.deltaTime); if (!p.locked) p.Face(Quaternion.Euler(0, turn > 0 ? 75 : 0, 0) * way); p.auto = Vector2.up; yield return null;
            }
            p.auto = Vector2.zero; W("CHODZENIE lobby " + FrameLog.Summary); foreach (var s in FrameLog.Found) W("  " + s); FrameLog.Restart();
        }
        IEnumerator Compare(string place)
        {
            // kazdy poziom w pelnej rozdzielczosci i jeszcze raz z najwiekszym oszczedzaniem
            foreach (var level in new[] { GfxLevel.High, GfxLevel.Medium, GfxLevel.Low }) for (int most = 0; most < (level == GfxLevel.High ? 1 : 2); most++)
            {
                Gfx.Set(level, false); Gfx.hold = true; if (most > 0) Gfx.Force(Gfx.Steps - 1); string name = level + (most > 0 ? "_min" : ""); Application.targetFrameRate = -1; yield return new WaitForSeconds(most > 0 ? 1.5f : level == GfxLevel.Medium ? 15 : 3);
                // zwykla gra: srednia i 99 procent klatek (razem z licznikami edytora)
                var all = new List<float>(); for (int i = 0; i < Frames; i++) { yield return null; all.Add(Time.unscaledDeltaTime * 1000); } all.Sort(); float sum = 0; foreach (var f in all) sum += f;
                // samo rysowanie w 1920x1080, razem z karta graficzna
                var c = g.player.cam; c.targetTexture = rt; c.Render(); Wait(); var w = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 30; i++) c.Render(); Wait(); double draw = w.Elapsed.TotalMilliseconds / 30; c.targetTexture = null;
                int lamps = 0, casters = 0; var look = g.world ? g.world.look : g.lobby.look; foreach (var a in look.lamps) if (a.l && a.l.enabled) { lamps++; if (a.l.shadows != LightShadows.None) casters++; }
                W(place + " " + name + " (rozdzielczosc " + (Gfx.Sharpness * 100).ToString("0") + "%): rysowanie " + draw.ToString("0.00") + " ms, klatka srednio " + (sum / all.Count).ToString("0.00") + " ms, 99% klatek ponizej " + all[(int)(all.Count * .99f)].ToString("0.00") + " ms, lampy " + lamps + ", z cieniem " + casters); Save(place + "_" + name);
            }
        }
        /// Czeka, az karta graficzna skonczy
        void Wait() { var old = RenderTexture.active; RenderTexture.active = rt; dot.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = old; }
        void Save(string n)
        {
            var old = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(Wide, High, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, Wide, High), 0, 0); t.Apply(); RenderTexture.active = old; File.WriteAllBytes(Path.Combine(AutoTest.Dir, "G_" + n + ".jpg"), t.EncodeToJPG(90)); Destroy(t);
        }
    }
}
