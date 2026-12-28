using System;
using System.IO;
using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MineYourBusiness.Core.EditorTools
{
    // Editor-only smoke test. Opens a scene, enters Play mode, starts a host and lets the scene
    // run for a while. Result: Logs/SmokeTest/result.txt, the last line is "END errors <n>".
    // Menu: Mine Your Business > Smoke test. Command line:
    // -executeMethod MineYourBusiness.Core.EditorTools.SmokeTest.RunTestAntek -smokeExit
    [InitializeOnLoad]
    public static class SmokeTest
    {
        private const string Key = "MineYourBusiness.SmokeTest.";
        private const string DoneKey = Key + "done";    // a scripted test sets it to end the run early
        private const float EnterTimeout = 180f; // seconds allowed for entering Play mode
        private const float StartDelay = 3f;     // seconds in Play mode before the host starts
        private const float RunTime = 28f;       // seconds the host keeps running, other limit with -smokeSeconds <n>

        private static string Dir => Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/SmokeTest");
        private static string ResultPath => Path.Combine(Dir, "result.txt");
        private static bool Active => SessionState.GetString(Key + "scene", "").Length > 0;

        // Entering Play mode reloads the scripts, so a running test continues from SessionState.
        static SmokeTest()
        {
            if (Active) Hook();
        }

        [MenuItem("Mine Your Business/Smoke test/Test_Antek (host)")]
        public static void RunTestAntek() => Run("Assets/_Game/Scenes/Test_Antek.unity");

        [MenuItem("Mine Your Business/Smoke test/Test_Kuba (shop and storage)")]
        public static void RunTestKuba() => Run("Assets/_Game/Scenes/Test_Kuba.unity");

        public static void Run(string scenePath)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("Smoke test: leave Play mode first.");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Directory.CreateDirectory(Dir);
            File.WriteAllText(ResultPath, "START " + scenePath + " Unity " + Application.unityVersion + "\n");
            SessionState.SetString(Key + "scene", scenePath);
            SessionState.SetInt(Key + "errors", 0);
            SessionState.SetBool(Key + "asked", false);
            SessionState.EraseBool(DoneKey);
            Next(0);
            Hook();

            if (!File.Exists(scenePath))
            {
                Fail("scene not found");
                return;
            }
            EditorSceneManager.OpenScene(scenePath);
        }

        private static void Hook()
        {
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        // Phases: 0 waiting for Play mode, 1 waiting to start the host, 2 host running, 3 leaving Play mode.
        private static void Tick()
        {
            if (EditorApplication.isPaused) EditorApplication.isPaused = false;
            switch (SessionState.GetInt(Key + "phase", 0))
            {
                case 0:
                    if (EditorApplication.isPlaying) Next(1);
                    else if (Elapsed() > EnterTimeout) Fail("Play mode did not start");
                    else if (!SessionState.GetBool(Key + "asked", false) && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
                    {
                        // Asked once, from an idle editor, so it also works right after the editor starts.
                        SessionState.SetBool(Key + "asked", true);
                        EditorApplication.isPlaying = true;
                    }
                    break;
                case 1:
                    if (Elapsed() >= StartDelay) StartHost();
                    break;
                case 2:
                    if (!EditorApplication.isPlaying) Fail("Play mode ended early");
                    else if (Elapsed() >= Argument("-smokeSeconds", RunTime) || SessionState.GetBool(DoneKey, false)) Report();
                    break;
                default:
                    if (!EditorApplication.isPlayingOrWillChangePlaymode) Finish();
                    break;
            }
        }

        private static void StartHost()
        {
            var manager = NetworkManager.Singleton;
            if (!manager)
            {
                Fail("no NetworkManager in the scene");
                return;
            }
            if (!manager.IsListening)
            {
                // Two tests can run at the same time when each has its own -smokePort <n>.
                float port = Argument("-smokePort", 0f);
                if (port > 0f && manager.TryGetComponent<UnityTransport>(out var transport))
                    transport.SetConnectionData("127.0.0.1", (ushort)port, "127.0.0.1");
                // Test scenes start the host from their own bootstrap (key H in Test_Antek).
                manager.gameObject.SendMessage("Begin", true, SendMessageOptions.DontRequireReceiver);
                if (!manager.IsListening) manager.StartHost();
            }
            Write("HOST started, listening " + manager.IsListening);
            if (!manager.IsListening)
            {
                Fail("the host did not start");
                return;
            }
            // Scenes with a scripted check run it here and report failures with Debug.LogError.
            manager.gameObject.SendMessage("SmokeScenario", SendMessageOptions.DontRequireReceiver);
            Next(2);
        }

        private static void Report()
        {
            var manager = NetworkManager.Singleton;
            bool listening = manager && manager.IsListening;
            var player = listening ? manager.LocalClient?.PlayerObject : null;
            Write("PLAYER " + (player ? player.name : "none") + ", registered players " + PlayerRegistry.All.Count);
            if (listening)
            {
                var spawned = manager.SpawnManager.SpawnedObjectsList;
                Write("SPAWNED " + spawned.Count + ": " + string.Join(", ", spawned.Select(o => o.name).OrderBy(n => n)));
            }
            if (!listening) Count("host is not listening");
            else if (!player) Count("local player did not spawn");
            Next(3);
            EditorApplication.isPlaying = false;
        }

        private static void Finish()
        {
            int errors = SessionState.GetInt(Key + "errors", 0);
            Write("END errors " + errors);
            Application.logMessageReceived -= OnLog;
            EditorApplication.update -= Tick;
            SessionState.EraseString(Key + "scene");
            if (Environment.GetCommandLineArgs().Contains("-smokeExit")) EditorApplication.Exit(errors == 0 ? 0 : 1);
        }

        private static void Fail(string reason)
        {
            Count(reason);
            Next(3);
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
        }

        private static void Count(string reason)
        {
            SessionState.SetInt(Key + "errors", SessionState.GetInt(Key + "errors", 0) + 1);
            Write("FAIL " + reason);
        }

        private static void Next(int phase)
        {
            SessionState.SetInt(Key + "phase", phase);
            SessionState.SetFloat(Key + "time", (float)EditorApplication.timeSinceStartup);
        }

        private static float Argument(string name, float normal)
        {
            var arguments = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(arguments, name);
            return index >= 0 && index + 1 < arguments.Length && float.TryParse(arguments[index + 1], out float value) ? value : normal;
        }

        private static float Elapsed() => (float)EditorApplication.timeSinceStartup - SessionState.GetFloat(Key + "time", 0);

        // Errors, exceptions and missing scripts fail the test. Other warnings are only listed.
        private static void OnLog(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Log) return;
            bool bad = type != LogType.Warning || message.Contains("referenced script");
            if (bad) SessionState.SetInt(Key + "errors", SessionState.GetInt(Key + "errors", 0) + 1);
            Write((bad ? "ERROR " : "WARN ") + type + ": " + message + (bad ? "\n" + stackTrace : ""));
        }

        private static void Write(string line) => File.AppendAllText(ResultPath, line + "\n");
    }
}
