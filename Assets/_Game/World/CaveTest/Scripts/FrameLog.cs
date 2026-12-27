using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;

namespace CaveTest
{
    /// Szuka przyciec w zwyklej grze: zapisuje kazda dluga klatke i to, co sie w niej dzialo (smieci w pamieci, fizyka, skrypty, komunikaty).
    /// Dziala tylko w edytorze i wersji testowej. Wynik po wyjsciu z gry: Logs/CaveTest/fps.txt.
    public class FrameLog : MonoBehaviour
    {
        /// Od ilu milisekund klatka jest przycieciem
        const float Long = 25; const int Rows = 200;
        static readonly string[] Marks = { "GC.Collect", "Physics.Simulate", "Update.ScriptRunBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate", "UniversalRenderTotal", "Gfx.WaitForPresentOnGfxThread", "Shader.CreateGPUProgram", "LogStringToConsole" };
        public Game game; static FrameLog me; readonly int[] bins = new int[2000]; readonly List<string> rows = new List<string>(); ProfilerRecorder garbage; ProfilerRecorder[] marks; int frames, stalls, collects, logs, seen; double total, bytes; float worst, skip;

        void OnEnable()
        {
            me = this; garbage = new ProfilerRecorder("GC Allocated In Frame"); garbage.Start(); marks = Array.ConvertAll(Marks, n => { var r = new ProfilerRecorder(n); r.Start(); return r; }); Application.logMessageReceived += Logged; Clear();
        }
        void OnDisable() { Application.logMessageReceived -= Logged; Write(); garbage.Dispose(); foreach (var r in marks) r.Dispose(); if (me == this) me = null; }
        void Logged(string m, string st, LogType t) { logs++; seen++; }
        void Clear() { Array.Clear(bins, 0, bins.Length); rows.Clear(); frames = stalls = logs = seen = 0; total = bytes = 0; worst = 0; collects = GC.CollectionCount(0); skip = Time.unscaledTime + 3; }

        /// Liczy od nowa (test); pierwsze 3 sekundy i wczytywanie sa pomijane
        public static void Restart() { if (me) me.Clear(); }
        public static string Summary { get { return me ? me.Sum() : "brak pomiaru"; } }
        public static string[] Found { get { return me ? me.rows.ToArray() : new string[0]; } }

        void Update()
        {
            int gc = GC.CollectionCount(0) - collects; collects += gc; int said = seen; seen = 0; if (Time.unscaledTime < skip || !game || game.busy) return;
            float ms = Time.unscaledDeltaTime * 1000; long fresh = garbage.Valid ? garbage.LastValue : 0; frames++; total += ms; bytes += fresh; worst = Mathf.Max(worst, ms); bins[Mathf.Clamp((int)(ms * 10), 0, bins.Length - 1)]++; if (ms < Long) return;
            stalls++; if (rows.Count >= Rows) return; var p = game.player.transform.position; var s = new StringBuilder(); s.Append(Time.unscaledTime.ToString("0.0")).Append(" s: ").Append(ms.ToString("0")).Append(" ms, smieci ").Append(fresh / 1024).Append(" KB, sprzatanie ").Append(gc).Append(", komunikaty ").Append(said);
            for (int i = 0; i < marks.Length; i++) if (marks[i].Valid && marks[i].LastValue > 500000) s.Append(", ").Append(Marks[i]).Append(' ').Append((marks[i].LastValue / 1e6f).ToString("0.0"));
            s.Append(game.world ? ", jaskinia " : ", lobby ").Append(p.ToString("0")).Append(", pociag ").Append(game.train.stage); rows.Add(s.ToString());
        }
        /// Tylu procent klatek nie przekracza tej liczby milisekund
        float Under(float part) { int need = Mathf.CeilToInt(frames * part), n = 0; for (int i = 0; i < bins.Length; i++) { n += bins[i]; if (n >= need) return (i + 1) * .1f; } return worst; }
        string Sum()
        {
            if (frames == 0) return "brak klatek"; float avg = (float)(total / frames); return Gfx.Level + ": klatki " + frames + ", srednio " + avg.ToString("0.0") + " ms (" + (1000 / avg).ToString("0") + " FPS), 99% ponizej " + Under(.99f).ToString("0.0") + " ms, 99,9% ponizej " + Under(.999f).ToString("0.0") + " ms, najgorsza " + worst.ToString("0") + " ms, przyciec " + stalls + ", smieci " + (bytes / frames / 1024).ToString("0.0") + " KB na klatke, komunikaty " + logs;
        }
        void Write()
        {
            if (frames < 60) return; try { Directory.CreateDirectory(AutoTest.Dir); var l = new List<string> { DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "  " + Application.unityVersion + "  " + SystemInfo.graphicsDeviceName + "  " + Screen.width + "x" + Screen.height, Sum(), "" }; l.AddRange(rows); File.WriteAllLines(Path.Combine(AutoTest.Dir, "fps.txt"), l.ToArray()); }
            catch (IOException) { } // plik akurat otwarty w innym programie: pomiar przepada, gra dziala dalej
        }
    }
}
