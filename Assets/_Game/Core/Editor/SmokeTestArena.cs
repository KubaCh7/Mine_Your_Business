using System;
using System.IO;
using System.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Core.EditorTools
{
    // Smoke tests for the start page of the test arena (scene Test_Antek), which exists in the editor only.
    // SmokeTest opens the scene and enters Play mode. Before it would start the host itself (3 seconds in), this
    // class starts it the way a player does, through a simulated mouse or keyboard of the Input System:
    //   click: the pointer goes to the big button of the page and clicks.
    //   key:   the key H.
    // Then it looks at the small panels of the arena (stopwatch, microphone, health, stamina).
    // Failed checks are Debug.LogError, which SmokeTest counts in Logs/SmokeTest/result.txt ("END errors <n>").
    // Details: Logs/SmokeTest/arena.txt. Screenshots: Logs/SmokeTest/arena_*.png.
    // Menu: Mine Your Business > Smoke test. Command line:
    // -executeMethod MineYourBusiness.Core.EditorTools.SmokeTestArena.RunClick -smokeExit   (also RunKey)
    [InitializeOnLoad]
    public static class SmokeTestArena
    {
        private const string ActiveKey = "MineYourBusiness.SmokeTestArena.active";
        private const string ModeKey = "MineYourBusiness.SmokeTestArena.mode";
        private const string PageName = "Test arena";
        private static string Dir => Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/SmokeTest");
        private static bool ByKey => SessionState.GetString(ModeKey, "click") == "key";

        // Seconds after Play mode began. SmokeTest starts the host itself at 3 and ends the run at 23.
        private static readonly (float at, Action run)[] Steps =
        {
            (1.0f, Devices),
            (1.6f, () => { CheckPage(); Shot("arena_1_menu_" + (ByKey ? "key" : "click")); }),
            (1.9f, Aim),
            (2.1f, () => Press(true)),
            (2.3f, () => Press(false)),
            (2.8f, CheckStarted),
            (9.0f, () => { CheckPanels(); Shot("arena_2_playing_" + (ByKey ? "key" : "click")); }),
            (10.0f, Restore)
        };

        private static int next = -1;
        private static double started;
        private static Keyboard keys;
        private static Mouse mouse;
        private static Vector2 pointer;
        private static InputSettings.BackgroundBehavior background;
        private static InputSettings.EditorInputBehaviorInPlayMode editorInput;
        private static bool listeningBefore;

        // Entering Play mode reloads the scripts, so a running test continues from SessionState.
        static SmokeTestArena()
        {
            if (SessionState.GetBool(ActiveKey, false)) EditorApplication.update += Tick;
        }

        [MenuItem("Mine Your Business/Smoke test/Test_Antek, click on the start page")]
        public static void RunClick() => Run("click");

        [MenuItem("Mine Your Business/Smoke test/Test_Antek, key H")]
        public static void RunKey() => Run("key");

        private static void Run(string mode)
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path.Combine(Dir, "arena.txt"), "START Test_Antek " + mode + " Unity " + Application.unityVersion + "\n");
            SessionState.SetString(ModeKey, mode);
            SessionState.SetBool(ActiveKey, true);
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            SmokeTest.Run("Assets/_Game/Scenes/Test_Antek.unity");
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying)
            {
                // The run is over once Play mode has been entered and left again.
                if (next >= 0 && !EditorApplication.isPlayingOrWillChangePlaymode) Stop();
                return;
            }
            if (next < 0)
            {
                next = 0;
                started = EditorApplication.timeSinceStartup;
            }
            float elapsed = (float)(EditorApplication.timeSinceStartup - started);
            while (next < Steps.Length && elapsed >= Steps[next].at)
            {
                var step = Steps[next++];
                try { step.run(); }
                catch (Exception e) { Debug.LogError("Smoke test arena: step at " + step.at + " s threw " + e); }
            }
        }

        private static void Stop()
        {
            if (next < Steps.Length) Debug.LogError("Smoke test arena: only " + next + " of " + Steps.Length + " steps ran.");
            Note("END steps " + next + "/" + Steps.Length);
            next = -1;
            SessionState.SetBool(ActiveKey, false);
            EditorApplication.update -= Tick;
        }

        // ---------- steps ----------

        // A keyboard and a mouse that only this test moves. The real ones are switched off for the run, and the
        // game view gets the input whether or not the editor window is in front.
        private static void Devices()
        {
            background = InputSystem.settings.backgroundBehavior;
            editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            foreach (var device in InputSystem.devices.ToArray())
                if (device is Keyboard || device is Mouse) InputSystem.DisableDevice(device);
            keys = InputSystem.AddDevice<Keyboard>("Smoke test keyboard");
            mouse = InputSystem.AddDevice<Mouse>("Smoke test mouse");
            pointer = new Vector2(3f, 3f);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer });
            Note("simulated keyboard and mouse added");
        }

        private static void Restore()
        {
            if (keys != null) InputSystem.RemoveDevice(keys);
            if (mouse != null) InputSystem.RemoveDevice(mouse);
            keys = null;
            mouse = null;
            foreach (var device in InputSystem.devices.ToArray())
                if (device is Keyboard || device is Mouse) InputSystem.EnableDevice(device);
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
            Note("input devices and settings are as before");
        }

        private static TermScreen Screen(string page) => TermScreen.All.FirstOrDefault(s => s.Page.Name == page);

        private static void CheckPage()
        {
            var screen = Screen(PageName);
            Expect(screen != null && screen.Live, "the start page of the arena is open");
            var manager = NetworkManager.Singleton;
            listeningBefore = manager && manager.IsListening;
            Expect(!listeningBefore, "nothing is running before the input");
        }

        private static void Aim()
        {
            if (ByKey) return;
            var screen = Screen(PageName);
            bool found = screen != null && screen.PointerAt("button", out pointer);
            Expect(found, "the page has its big button");
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer });
        }

        private static void Press(bool down)
        {
            if (ByKey) InputSystem.QueueStateEvent(keys, down ? new KeyboardState(Key.H) : new KeyboardState());
            else InputSystem.QueueStateEvent(mouse, down ? new MouseState { position = pointer }.WithButton(MouseButton.Left) : new MouseState { position = pointer });
        }

        private static void CheckStarted()
        {
            var manager = NetworkManager.Singleton;
            Expect(manager && manager.IsHost && !listeningBefore, (ByKey ? "the key H" : "the click on START THE ARENA") + " started the host");
        }

        private static void CheckPanels()
        {
            var manager = NetworkManager.Singleton;
            Expect(manager && manager.IsHost && manager.LocalClient?.PlayerObject, "the local player is in the arena");
            var page = Screen(PageName);
            Expect(page != null && !page.Open && page.Shown <= 0f, "the start page is closed in the arena");
            foreach (string name in new[] { "Mining timer", "Health box", "Stamina box" })
            {
                var screen = Screen(name);
                Expect(screen != null && screen.Open && screen.Shown >= 1f, "the panel \"" + name + "\" shows");
            }
            Expect(TermScreen.All.Count(s => s.Page.Name == "Microphone panel" && s.Open) == 1, "exactly one microphone panel shows");
            Note("screens: " + string.Join(", ", TermScreen.All.Select(s => s.Page.Name + (s.Open ? " (open)" : ""))));
        }

        // ---------- helpers ----------

        private static void Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, name + ".png"));
            Note("screenshot " + name);
        }

        private static void Expect(bool ok, string what)
        {
            Note((ok ? "OK   " : "FAIL ") + what);
            if (!ok) Debug.LogError("Smoke test arena failed: " + what);
        }

        private static void Note(string line) => File.AppendAllText(Path.Combine(Dir, "arena.txt"), line + "\n");
    }
}
