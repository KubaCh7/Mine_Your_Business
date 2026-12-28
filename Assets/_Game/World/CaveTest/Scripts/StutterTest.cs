using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace CaveTest
{
    /// Szuka winowajcy przyciec: gracz stoi w lobby, a test wylacza po kolei czesci gry i liczy dlugie klatki. Na koncu zostaje sam edytor.
    /// Menu: Szyb 09 > Test stutter (ok. 4 minuty). Wynik: Logs/CaveTest/stutter_*.txt, osobny plik dla kazdego sterownika grafiki.
    /// W zbudowanej grze rusza po uruchomieniu z dopiskiem -stutter.
    [DefaultExecutionOrder(-1000)]
    public class StutterTest : MonoBehaviour
    {
        const float Long = 15; const int Top = 40;
        class Mark { public string name; public ProfilerRecorder r; public double slow, calm; }
        Game g; StreamWriter log; ProfilerRecorder garbage; readonly List<float> all = new List<float>(4096); double bytes; bool on; readonly List<Mark> marks = new List<Mark>(); int slow, calm, tick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ask() { if (!Application.isEditor && Array.IndexOf(Environment.GetCommandLineArgs(), "-stutter") >= 0) new GameObject("Test przyciec").AddComponent<StutterTest>(); }

        void Update()
        {
            if (!on) return; float ms = Time.unscaledDeltaTime * 1000; all.Add(ms); bytes += garbage.LastValue; if (marks.Count == 0) return;
            // znaczniki pokazuja poprzednia klatke, tak samo jak unscaledDeltaTime; spokojne klatki wystarczy probkowac
            bool s = ms > Long; if (!s && (ms > 8 || ++tick % 10 != 0)) return; if (s) slow++; else calm++; foreach (var m in marks) { double v = m.r.LastValue / 1e6; if (s) m.slow += v; else m.calm += v; }
        }
        IEnumerator Start()
        {
            g = FindAnyObjectByType<Game>(); Directory.CreateDirectory(AutoTest.Dir); log = new StreamWriter(Path.Combine(AutoTest.Dir, "stutter_" + SystemInfo.graphicsDeviceType + (Application.isEditor ? "" : "_gra") + ".txt"), false) { AutoFlush = true }; Application.logMessageReceived += Got; Inp.test = true; garbage = new ProfilerRecorder("GC Allocated In Frame"); garbage.Start();
            yield return new WaitForSeconds(5); var p = g.player; p.Teleport(Lobby.Spawn, 90); p.locked = false; yield return new WaitForSeconds(3);
            W("START " + Application.unityVersion + " | " + SystemInfo.graphicsDeviceName + " | " + SystemInfo.graphicsDeviceType + " | " + Screen.width + "x" + Screen.height + " | " + Gfx.Level + " | limit " + Application.targetFrameRate + " | monitor " + Screen.currentResolution.refreshRateRatio.value.ToString("0") + " Hz | okno aktywne " + Application.isFocused);
#if UNITY_EDITOR
            W("OKNA EDYTORA " + string.Join(", ", Array.ConvertAll(Resources.FindObjectsOfTypeAll<UnityEditor.EditorWindow>(), w => w.GetType().Name)));
#endif
            var cam = p.cam; var view = cam.GetComponent<UniversalAdditionalCameraData>(); var dust = FindAnyObjectByType<Dust>(); int fps = Application.targetFrameRate;
            for (int turn = 1; turn <= 2; turn++)
            {
                W("RUNDA " + turn); yield return Phase("wszystko wlaczone");
                if (dust) { dust.On = false; yield return Phase("bez pylu"); dust.On = true; }
                view.renderShadows = false; yield return Phase("bez cieni"); view.renderShadows = true;
                view.renderPostProcessing = false; yield return Phase("bez efektow obrazu"); view.renderPostProcessing = true;
                cam.enabled = false; yield return Phase("bez rysowania swiata"); cam.enabled = true;
                p.locked = true; g.lobby.gameObject.SetActive(false); yield return Phase("bez lobby"); g.lobby.gameObject.SetActive(true); p.Teleport(Lobby.Spawn, 90); p.locked = false;
                Application.targetFrameRate = 60; yield return Phase("limit 60"); Application.targetFrameRate = -1; yield return Phase("bez limitu"); Application.targetFrameRate = fps;
#if UNITY_EDITOR
                var game = UnityEditor.EditorWindow.focusedWindow; foreach (var w in Resources.FindObjectsOfTypeAll<UnityEditor.EditorWindow>()) if (w.GetType().Name == "GameView") game = w;
                if (game) { bool was = game.maximized; game.maximized = true; yield return Phase("okno gry na caly edytor"); if (!was) foreach (var w in Resources.FindObjectsOfTypeAll<UnityEditor.EditorWindow>()) if (w.GetType().Name == "GameView") w.maximized = false; }
#endif
            }
            // co dokladnie trwa dluzej w dlugich klatkach: najpierw glowny watek, potem wszystkie watki razem
            yield return Causes("GLOWNY WATEK", true); yield return Causes("WSZYSTKIE WATKI", false);
            yield return Trash();
            // na koniec sam edytor: nic nie rysuje i zaden skrypt gry nie dziala
            cam.enabled = false; g.lobby.gameObject.SetActive(false); foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)) if (b != this && b.GetType().Namespace == "CaveTest") b.enabled = false; yield return Phase("pusta gra, sam edytor");
            W("KONIEC");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
        void OnDestroy() { Free(); garbage.Dispose(); Inp.test = false; Application.logMessageReceived -= Got; if (log != null) log.Close(); log = null; }
        void W(string s) { if (log != null) log.WriteLine(s); }
        int errors; void Got(string m, string st, LogType t) { if ((t == LogType.Error || t == LogType.Exception) && ++errors < 20) W("BLAD " + m); }

        IEnumerator Collect(float time) { yield return new WaitForSecondsRealtime(1.5f); all.Clear(); bytes = 0; on = true; yield return new WaitForSecondsRealtime(time); on = false; }
        IEnumerator Phase(string name) { yield return Collect(8); W("  " + name + ": " + Numbers()); }
        string Numbers()
        {
            if (all.Count == 0) return "brak klatek"; double sum = 0; int n15 = 0, n25 = 0; foreach (var f in all) { sum += f; if (f > Long) n15++; if (f > 25) n25++; } all.Sort(); double sec = sum / 1000;
            return "srednio " + (sum / all.Count).ToString("0.0") + " ms, polowa ponizej " + all[all.Count / 2].ToString("0.0") + ", 99% ponizej " + all[(int)(all.Count * .99f)].ToString("0.0") + ", najgorsza " + all[all.Count - 1].ToString("0") + ", powyzej 15 ms " + (n15 / sec).ToString("0.0") + "/s, powyzej 25 ms " + (n25 / sec).ToString("0.0") + "/s, smieci " + (bytes / all.Count / 1024).ToString("0.0") + " KB";
        }
        void Free() { foreach (var m in marks) m.r.Dispose(); marks.Clear(); }

        /// Wlacza wszystkie znaczniki czasu, jakie zna Unity, i porownuje dlugie klatki ze spokojnymi
        IEnumerator Causes(string name, bool main)
        {
            var known = new List<ProfilerRecorderHandle>(); ProfilerRecorderHandle.GetAvailable(known); var o = ProfilerRecorderOptions.Default; if (main) o |= ProfilerRecorderOptions.CollectOnlyOnCurrentThread; var seen = new HashSet<string>();
            foreach (var h in known) { var d = ProfilerRecorderHandle.GetDescription(h); if (d.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds || !seen.Add(d.Category.Name + "/" + d.Name)) continue; var r = new ProfilerRecorder(d.Category, d.Name, 1, o); if (!r.Valid) { r.Dispose(); continue; } r.Start(); marks.Add(new Mark { name = d.Name, r = r }); }
            slow = calm = tick = 0; yield return Collect(15); W(name + ": znacznikow " + marks.Count + ", dlugich klatek " + slow + ", " + Numbers());
            if (slow > 0 && calm > 0) { foreach (var m in marks) { m.slow /= slow; m.calm /= calm; } marks.Sort((a, b) => (b.slow - b.calm).CompareTo(a.slow - a.calm)); for (int i = 0; i < Top && i < marks.Count; i++) W("  " + marks[i].name + ": dluga " + marks[i].slow.ToString("0.00") + " ms, spokojna " + marks[i].calm.ToString("0.00") + " ms"); }
            Free();
        }
        /// Ile pamieci na klatke zostawia kazdy skrypt gry: wylacza jeden rodzaj na chwile i mierzy roznice
        IEnumerator Trash()
        {
            W("SMIECI (KB na klatke mniej po wylaczeniu skryptu)"); var kinds = new Dictionary<Type, List<MonoBehaviour>>(); foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)) { var t = b.GetType(); if (b == this || !b.enabled || t.Namespace != "CaveTest" || t == typeof(FrameLog) || t == typeof(Gfx)) continue; List<MonoBehaviour> l; if (!kinds.TryGetValue(t, out l)) kinds[t] = l = new List<MonoBehaviour>(); l.Add(b); }
            foreach (var k in kinds) { yield return Mean(); double a = mean; foreach (var b in k.Value) if (b) b.enabled = false; yield return Mean(); double c = mean; foreach (var b in k.Value) if (b) b.enabled = true; yield return Mean(); double less = (a + mean) / 2 - c; if (less > 1) W("  " + k.Key.Name + " x" + k.Value.Count + ": " + less.ToString("0.0")); }
        }
        double mean; IEnumerator Mean() { for (int i = 0; i < 3; i++) yield return null; double s = 0; for (int i = 0; i < 80; i++) { yield return null; s += garbage.LastValue; } mean = s / 80 / 1024; }
    }
}
