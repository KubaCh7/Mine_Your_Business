using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MineYourBusiness.Core.EditorTools
{
    // Runs the world's own tests of its solo scene one after another: the caves, the wardrobe, the lift.
    // Each one starts after the one before has left Play mode; the report comes after the last one.
    // Result: Logs/SmokeTest/solo.txt, the last line is "END errors <n>". Details: Logs/CaveTest/run.txt, miner.txt, lift.txt.
    // It takes about eight minutes in Play mode.
    // Menu: Mine Your Business > Smoke test. Command line:
    // -executeMethod MineYourBusiness.Core.EditorTools.SmokeTestSolo.Run -soloExit
    [InitializeOnLoad]
    public static class SmokeTestSolo
    {
        private const string Key = "MineYourBusiness.SmokeTestSolo.";
        private const float Timeout = 1200f;   // seconds for the whole chain
        private static readonly string[] Logs = { "run.txt", "miner.txt", "lift.txt" };
        private static readonly string[] Markers = { "done.txt", "miner_done.txt", "lift_done.txt" };
        // The world's tests start only when asked, so the chain asks for each of them after the one before has left Play mode.
        private static readonly Action[] Tests = { CaveTest.EditorTools.CaveTestSetup.Auto, CaveTest.EditorTools.MinerSetup.Test, CaveTest.EditorTools.LiftSetup.Test };

        private static string WorldDir => Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/CaveTest");
        private static string ResultPath => Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/SmokeTest/solo.txt");

        // Entering Play mode reloads the scripts, so a running chain continues from SessionState.
        static SmokeTestSolo()
        {
            if (SessionState.GetBool(Key + "active", false)) EditorApplication.update += Tick;
        }

        [MenuItem("Mine Your Business/Smoke test/World solo chain (8 min)")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("Solo chain: leave Play mode first.");
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));
            File.WriteAllText(ResultPath, "START solo chain Unity " + Application.unityVersion + "\n");
            foreach (string name in Markers.Concat(Logs))
            {
                string file = Path.Combine(WorldDir, name);
                if (File.Exists(file)) File.Delete(file);
            }
            SessionState.SetBool(Key + "active", true);
            SessionState.SetInt(Key + "asked", 0);
            SessionState.SetFloat(Key + "start", (float)EditorApplication.timeSinceStartup);
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            float elapsed = (float)EditorApplication.timeSinceStartup - SessionState.GetFloat(Key + "start", 0f);
            int asked = SessionState.GetInt(Key + "asked", 0);
            if (asked < Tests.Length && elapsed < Timeout)
            {
                // Each asked once, from an idle editor, so it also works right after the editor starts.
                if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
                SessionState.SetInt(Key + "asked", asked + 1);
                Tests[asked]();
                return;
            }
            bool done = asked >= Tests.Length && !EditorApplication.isPlayingOrWillChangePlaymode && Ended(Logs[Logs.Length - 1]);
            if (!done && elapsed < Timeout) return;
            if (!done && EditorApplication.isPlaying)
            {
                // Out of time. Leave Play mode first; the report follows on the next tick.
                EditorApplication.isPlaying = false;
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            int errors = 0;
            foreach (string name in Logs)
            {
                string last = LastLine(name);
                bool clean = last.Contains("KONIEC bledy 0");
                if (!clean) errors++;
                File.AppendAllText(ResultPath, (clean ? "OK   " : "FAIL ") + name + ": " + (last.Length > 0 ? last : "no result") + "\n");
            }
            if (!done) File.AppendAllText(ResultPath, "FAIL the chain did not finish in " + Timeout + " s\n");
            File.AppendAllText(ResultPath, "END errors " + errors + " after " + elapsed.ToString("0") + " s\n");
            SessionState.SetBool(Key + "active", false);
            EditorApplication.update -= Tick;
            if (Environment.GetCommandLineArgs().Contains("-soloExit")) EditorApplication.Exit(errors == 0 ? 0 : 1);
        }

        private static bool Ended(string name) => LastLine(name).Contains("KONIEC");

        // The world's test may still hold its log open for writing.
        private static string LastLine(string name)
        {
            string file = Path.Combine(WorldDir, name);
            try
            {
                if (!File.Exists(file)) return "";
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream))
                {
                    string[] lines = reader.ReadToEnd().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    return lines.Length > 0 ? lines[lines.Length - 1].Trim() : "";
                }
            }
            catch (IOException)
            {
                return "";
            }
        }
    }
}
