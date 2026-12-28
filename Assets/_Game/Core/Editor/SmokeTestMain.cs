using System;
using System.IO;
using System.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Core.EditorTools
{
    // Smoke tests for scene Main. SmokeTest opens the scene, enters Play mode and starts the host. This class then
    // runs one of three scripts and reports every failed check with Debug.LogError, which SmokeTest counts in
    // Logs/SmokeTest/result.txt (last line "END errors <n>").
    //   host:    the local player stands in the lobby the world built around it, leaves to the menu, hosts again.
    //            The main menu is checked on the way: closed in the game, open in the menu.
    //   screens: the world's own self-test opens and closes the wardrobe screen and the lift screen.
    //            The pause menu must stay away while one of them is open.
    //   lift:    the world's own self-test rides the lift down.
    // Details: Logs/SmokeTest/main.txt and Logs/CaveTest/net_*.txt. Screenshots: Logs/SmokeTest/main_*.png.
    // Menu: Mine Your Business > Smoke test. Command line:
    // -executeMethod MineYourBusiness.Core.EditorTools.SmokeTestMain.RunMain -smokeExit
    // (also RunMainScreens and RunMainLift)
    [InitializeOnLoad]
    public static class SmokeTestMain
    {
        private const string ActiveKey = "MineYourBusiness.SmokeTestMain.active";
        private const string ScriptKey = "MineYourBusiness.SmokeTestMain.script";
        private const ushort TestPort = 7792;
        private static string Dir => Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/SmokeTest");
        private static string WorldDir => Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/CaveTest");

        // Seconds after the host started. SmokeTest ends the run at 20.
        private static readonly (float at, Action run)[] HostSteps =
        {
            (5.0f, () => Shot("main_1")),
            (6.5f, () => Look(0f, 55f)),
            (7.5f, () => Shot("main_2_down")),
            (8.5f, () => Look(180f, 0f)),
            (9.5f, () => Shot("main_3_back")),
            (10.5f, () => { Look(0f, 0f); CheckPlaying("first host"); }),
            (11.5f, () => { Note("leaving to the menu"); GameServices.Connection?.Leave(); }),
            (13.5f, () => { CheckMenu(); Shot("main_4_menu"); }),
            (14.5f, () => { Note("hosting again"); GameServices.Connection?.HostAsync(); }),
            (18.0f, () => { CheckPlaying("second host"); Shot("main_5_again"); })
        };

        private static readonly (float at, Action run)[] ScreenSteps =
        {
            (3.0f, () => WorldTest("screens")),
            (5.6f, () => { Shot("main_screen_wardrobe"); CheckPanelAway("the wardrobe screen"); }),
            (9.4f, () => { Shot("main_screen_lift"); CheckPanelAway("the lift screen"); }),
            (13.0f, () => Shot("main_screen_after")),
            (14.0f, () => CheckWorldTest("screens"))
        };

        private static readonly (float at, Action run)[] LiftSteps =
        {
            (3.0f, () => WorldTest("lift")),
            (10.0f, () => Shot("main_lift_riding")),
            (18.6f, () => Shot("main_lift_bottom")),
            (19.2f, () => CheckWorldTest("lift"))
        };

        private static (float at, Action run)[] Steps
        {
            get
            {
                switch (SessionState.GetString(ScriptKey, "host"))
                {
                    case "screens": return ScreenSteps;
                    case "lift": return LiftSteps;
                    default: return HostSteps;
                }
            }
        }

        private static int next = -1;
        private static double started;
        private static float homeYaw;

        // Entering Play mode reloads the scripts, so a running test continues from SessionState.
        static SmokeTestMain()
        {
            if (SessionState.GetBool(ActiveKey, false)) EditorApplication.update += Tick;
        }

        [MenuItem("Mine Your Business/Smoke test/Main (host)")]
        public static void RunMain() => Run("host");

        [MenuItem("Mine Your Business/Smoke test/Main, lobby screens")]
        public static void RunMainScreens() => Run("screens");

        [MenuItem("Mine Your Business/Smoke test/Main, lift ride")]
        public static void RunMainLift() => Run("lift");

        private static void Run(string script)
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path.Combine(Dir, "main.txt"), "START Main " + script + " Unity " + Application.unityVersion + "\n");
            string old = Path.Combine(WorldDir, "net_" + script + ".txt");
            if (File.Exists(old)) File.Delete(old);
            SessionState.SetString(ScriptKey, script);
            SessionState.SetBool(ActiveKey, true);
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            SmokeTest.Run("Assets/_Game/Scenes/Main.unity");
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying)
            {
                // The run is over once Play mode has been entered and left again.
                if (next >= 0 && !EditorApplication.isPlayingOrWillChangePlaymode) Stop();
                return;
            }
            var manager = NetworkManager.Singleton;
            if (next < 0)
            {
                // Before SmokeTest starts the host: a test port, and this computer only, so no firewall question appears.
                if (GameServices.Connection is ConnectionManager connection && connection.State == ConnectionManager.Phase.Menu)
                {
                    connection.Port = TestPort;
                    connection.ListenAddress = "127.0.0.1";
                }
                if (!manager || !manager.IsListening) return;
                next = 0;
                started = EditorApplication.timeSinceStartup;
                var body = GameServices.LocalBody;
                homeYaw = body != null ? body.Root.eulerAngles.y : 0f;
                Note("host is listening");
            }
            var steps = Steps;
            float elapsed = (float)(EditorApplication.timeSinceStartup - started);
            while (next < steps.Length && elapsed >= steps[next].at)
            {
                var step = steps[next++];
                try { step.run(); }
                catch (Exception e) { Debug.LogError("Smoke test Main: step at " + step.at + " s threw " + e); }
            }
        }

        private static void Stop()
        {
            int all = Steps.Length;
            if (next < all) Debug.LogError("Smoke test Main: only " + next + " of " + all + " steps ran.");
            Note("END steps " + next + "/" + all);
            next = -1;
            SessionState.SetBool(ActiveKey, false);
            EditorApplication.update -= Tick;
        }

        // ---------- checks ----------

        private static void CheckPlaying(string label)
        {
            var body = GameServices.LocalBody;
            var world = GameServices.World;
            Expect(body != null, label + ": the local body is registered");
            Expect(world != null && world.Ready, label + ": the world reports Ready");
            if (body == null || world == null) return;

            world.GetLobbySpawn(0, out var spawn, out _);
            var at = body.Root.position;
            bool grounded = body.Controller && body.Controller.isGrounded;
            Expect(grounded && Mathf.Abs(at.y - spawn.y) < .5f,
                label + ": the player is grounded near its spawn height (grounded " + grounded + ", y " + at.y.ToString("0.00") +
                ", spawn y " + spawn.y.ToString("0.00") + ")");
            Expect(new Vector2(at.x - spawn.x, at.z - spawn.z).magnitude < .5f,
                label + ": the player stands on its spawn place (" + at.ToString("0.00") + " vs " + spawn.ToString("0.00") + ")");
            Expect(body.Eyes && Camera.main == body.Eyes,
                label + ": Camera.main is the player's camera (it is " + (Camera.main ? Camera.main.name : "null") + ")");
            var listeners = Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(l => l.enabled).Select(l => l.name).ToArray();
            Expect(listeners.Length == 1, label + ": exactly one enabled AudioListener (" + string.Join(", ", listeners) + ")");
            Expect(body.Eyes && body.Eyes.GetComponentsInChildren<Light>(true).Any(l => l.name == "Helmet lamp"),
                label + ": the helmet lamp exists under the player's camera");
            Expect(!body.InputLocked, label + ": input is not locked");
            var menu = Object.FindFirstObjectByType<CaveTest.NetMenu>();
            Expect(menu, label + ": the scene has the main menu");
            if (menu)
            {
                Expect(!menu.Front.On && !menu.Front.Live, label + ": the main menu and the pause menu are closed in the game (page " + menu.Front.page + ")");
                Expect(!menu.Stage && !Object.FindFirstObjectByType<CaveTest.MenuScene>(), label + ": the stage of the menu is gone (cursor " + Cursor.lockState + ")");
            }

            // The other three lobby places: floor below and room for a standing player.
            for (int slot = 1; slot < 4; slot++)
            {
                world.GetLobbySpawn(slot, out var place, out _);
                bool floor = Physics.Raycast(place + Vector3.up * .5f, Vector3.down, out var hit, 2f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool blocked = Physics.CheckCapsule(place + Vector3.up * .65f, place + Vector3.up * 1.6f, .35f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                Expect(floor && !blocked, label + ": lobby place " + slot + " at " + place.ToString("0.00") + " is free floor (floor " +
                    floor + (floor ? " at y " + hit.point.y.ToString("0.00") : "") + ", blocked " + blocked + ")");
            }
            Note(label + ": cameras " + string.Join(", ", Camera.allCameras.Select(c => c.name)) +
                 ", players " + PlayerRegistry.All.Count + ", scene roots " + RootNames());
        }

        private static void CheckMenu()
        {
            Expect(GameServices.LocalBody == null, "menu: no local body after leaving");
            Expect(GameServices.World != null && !GameServices.World.Ready, "menu: the world is gone after leaving");
            var manager = NetworkManager.Singleton;
            Expect(manager && !manager.IsListening, "menu: the network manager stopped");
            var cameras = Camera.allCameras.Select(c => c.name).ToArray();
            Expect(cameras.Length == 1 && cameras[0] == "Menu camera", "menu: only the menu camera renders (" + string.Join(", ", cameras) + ")");
            var listeners = Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(l => l.enabled).Select(l => l.name).ToArray();
            Expect(listeners.Length == 1, "menu: exactly one enabled AudioListener (" + string.Join(", ", listeners) + ")");
            Expect(PlayerRegistry.All.Count == 0, "menu: no registered players (" + PlayerRegistry.All.Count + ")");
            var menu = Object.FindFirstObjectByType<CaveTest.NetMenu>();
            Expect(menu && menu.Front.Live && menu.Stage, "menu: the main menu is open on its stage");
            Expect(menu && menu.Front.page == CaveTest.MainMenu.Page.Title, "menu: it is on the plates, not on the pause menu (" + (menu ? menu.Front.page.ToString() : "") + ")");
            Expect(menu && menu.Front.Error == null, "menu: leaving on purpose shows no red line (" + (menu ? menu.Front.Error : "") + ")");
            Expect(Cursor.lockState == CursorLockMode.None, "menu: the mouse is free (" + Cursor.lockState + ")");
            Note("menu: scene roots " + RootNames());
        }

        // A screen of the world has freed the mouse. The pause menu must not show on top of it.
        private static void CheckPanelAway(string during)
        {
            var menu = Object.FindFirstObjectByType<CaveTest.NetMenu>();
            var body = GameServices.LocalBody;
            Expect(menu && body != null, during + ": the menu and the player exist");
            if (!menu || body == null) return;
            Expect(body.InputLocked && Cursor.lockState == CursorLockMode.None, during + ": it is open (input locked " + body.InputLocked + ", cursor " + Cursor.lockState + ")");
            Expect(!menu.Front.On, during + ": the pause menu stays hidden");
        }

        // The world tests itself (its own screens and lift). Core only asks for it by name and reads the verdict.
        private static void WorldTest(string what)
        {
            var world = GameObject.Find("World");
            Expect(world, "the scene has the World object");
            if (!world) return;
            Note("world self-test " + what + " started");
            world.SendMessage("SelfTest", what, SendMessageOptions.RequireReceiver);
        }

        private static void CheckWorldTest(string what)
        {
            string file = Path.Combine(WorldDir, "net_" + what + ".txt");
            string text = "";
            try
            {
                // The world may still hold the file open for writing.
                if (File.Exists(file))
                    using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var reader = new StreamReader(stream))
                        text = reader.ReadToEnd();
            }
            catch (IOException e)
            {
                text = "could not read: " + e.Message;
            }
            Expect(text.Contains("END errors 0"), "world self-test " + what + " ended with no errors (" + file + ")");
            foreach (string line in text.Split('\n').Where(l => l.Contains("FAIL"))) Note("  " + line.Trim());
        }

        // ---------- helpers ----------

        private static string RootNames()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            return string.Join(", ", scene.GetRootGameObjects().Select(o => o.name).OrderBy(n => n));
        }

        private static void Look(float turn, float pitch) => GameServices.LocalBody?.LookAt(homeYaw + turn, pitch);

        private static void Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, name + ".png"));
            Note("screenshot " + name);
        }

        private static void Expect(bool ok, string what)
        {
            Note((ok ? "OK   " : "FAIL ") + what);
            if (!ok) Debug.LogError("Smoke test Main failed: " + what);
        }

        private static void Note(string line) => File.AppendAllText(Path.Combine(Dir, "main.txt"), line + "\n");
    }
}
