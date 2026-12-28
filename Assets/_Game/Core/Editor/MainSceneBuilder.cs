using System;
using System.Collections.Generic;
using System.Reflection;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Core.EditorTools
{
    // Builds what scene Main needs for network play, so nobody writes prefab or scene files by hand:
    // the NetworkManager prefab and, in the scene, the manager, the world entry point and the menu (crew terminal).
    // Also the pieces of the working day: the DaySettings, CaveMonsterSettings and CaveOreSettings assets (kept as they are when they
    // already exist), the DayManager prefab the host spawns, and the PlatformRider component on the player prefab.
    // Safe to run again: it replaces its own objects and leaves everything else in the scene alone.
    // Menu: Mine Your Business > Build Main scene. Command line:
    // -executeMethod MineYourBusiness.Core.EditorTools.MainSceneBuilder.Build
    public static class MainSceneBuilder
    {
        private const string ScenePath = "Assets/_Game/Scenes/Main.unity";
        private const string CoreFolder = "Assets/_Game/Core";
        private const string PrefabPath = CoreFolder + "/Prefabs/NetworkManager.prefab";
        private const string PlayerPath = "Assets/_Game/Player/Prefabs/Player.prefab";
        private const string PrefabListPath = "Assets/DefaultNetworkPrefabs.asset";
        private const string SettingsPath = CoreFolder + "/Data/DaySettings.asset";
        private const string DayPath = CoreFolder + "/Prefabs/DayManager.prefab";
        private const string MonsterSettingsPath = CoreFolder + "/Data/CaveMonsterSettings.asset";
        private const string OreSettingsPath = CoreFolder + "/Data/CaveOreSettings.asset";
        private const string DepositPath = "Assets/_Game/Player/Prefabs/OreDeposit.prefab";
        // The monster prefab of Monsters, by the id in its .meta file: the reference holds whatever becomes of the
        // prefab's content or name.
        private const string MonsterGuid = "b1b776756dde9504dba533c29b9f4cd4";

        // The world brings its own camera, lights and post-processing. These template objects would change its look.
        private static readonly string[] Template = { "Main Camera", "Directional Light", "Global Volume" };
        private static readonly string[] Ours = { "NetworkManager", "World", "Menu" };

        [MenuItem("Mine Your Business/Build Main scene")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("Build Main scene: leave Play mode first.");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!AssetDatabase.IsValidFolder(CoreFolder + "/Prefabs")) AssetDatabase.CreateFolder(CoreFolder, "Prefabs");
            var day = BuildDayPrefab(BuildSettings());
            AddRider();
            var prefab = BuildManagerPrefab(day);
            BuildScene(prefab);
            AssetDatabase.SaveAssets();
            Debug.Log("Build Main scene: done.");
        }

        // The numbers of the day. An existing asset is left alone, so tuned values survive a rebuild.
        private static DaySettings BuildSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<DaySettings>(SettingsPath);
            if (settings) return settings;
            if (!AssetDatabase.IsValidFolder(CoreFolder + "/Data")) AssetDatabase.CreateFolder(CoreFolder, "Data");
            settings = ScriptableObject.CreateInstance<DaySettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
            return settings;
        }

        // Where the monster of a shift starts. An existing asset is left alone.
        private static CaveMonsterSettings BuildMonsterSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<CaveMonsterSettings>(MonsterSettingsPath);
            if (settings) return settings;
            if (!AssetDatabase.IsValidFolder(CoreFolder + "/Data")) AssetDatabase.CreateFolder(CoreFolder, "Data");
            settings = ScriptableObject.CreateInstance<CaveMonsterSettings>();
            AssetDatabase.CreateAsset(settings, MonsterSettingsPath);
            return settings;
        }

        // How the ores of a cave are spread. An existing asset is left alone.
        private static CaveOreSettings BuildOreSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<CaveOreSettings>(OreSettingsPath);
            if (settings) return settings;
            if (!AssetDatabase.IsValidFolder(CoreFolder + "/Data")) AssetDatabase.CreateFolder(CoreFolder, "Data");
            settings = ScriptableObject.CreateInstance<CaveOreSettings>();
            AssetDatabase.CreateAsset(settings, OreSettingsPath);
            return settings;
        }

        // The host spawns this one. An existing prefab is edited in place, so its ids and with them its network
        // prefab hash stay the same.
        private static GameObject BuildDayPrefab(DaySettings settings)
        {
            var monsterSettings = BuildMonsterSettings();
            var monster = AssetDatabase.LoadAssetAtPath<NetworkObject>(AssetDatabase.GUIDToAssetPath(MonsterGuid));
            if (!monster) Debug.LogWarning("Build Main scene: no monster prefab with id " + MonsterGuid + ", the caves stay empty.");
            var oreSettings = BuildOreSettings();
            var deposit = AssetDatabase.LoadAssetAtPath<NetworkObject>(DepositPath);
            if (!deposit) Debug.LogWarning("Build Main scene: missing " + DepositPath + ", the caves hold no ore.");
            bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(DayPath);
            var root = exists ? PrefabUtility.LoadPrefabContents(DayPath) : new GameObject("DayManager");
            try
            {
                if (!root.GetComponent<NetworkObject>()) root.AddComponent<NetworkObject>();
                var manager = root.GetComponent<DayManager>();
                if (!manager) manager = root.AddComponent<DayManager>();
                if (!root.GetComponent<CargoKeeper>()) root.AddComponent<CargoKeeper>();
                if (!root.GetComponent<LobbyFixtures>()) root.AddComponent<LobbyFixtures>();
                if (!root.GetComponent<ShiftPanel>()) root.AddComponent<ShiftPanel>();
                var cave = root.GetComponent<CaveMonster>();
                if (!cave) cave = root.AddComponent<CaveMonster>();
                // After CaveMonster: the monster takes its lair first, the rocks keep away from it.
                var ores = root.GetComponent<CaveOres>();
                if (!ores) ores = root.AddComponent<CaveOres>();
                var day = new SerializedObject(manager);
                day.FindProperty("settings").objectReferenceValue = settings;
                day.ApplyModifiedPropertiesWithoutUndo();
                var lair = new SerializedObject(cave);
                lair.FindProperty("prefab").objectReferenceValue = monster;
                lair.FindProperty("settings").objectReferenceValue = monsterSettings;
                lair.ApplyModifiedPropertiesWithoutUndo();
                var veins = new SerializedObject(ores);
                veins.FindProperty("prefab").objectReferenceValue = deposit;
                veins.FindProperty("settings").objectReferenceValue = oreSettings;
                veins.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, DayPath);
            }
            finally
            {
                if (exists) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }
            // Netcode works out a prefab's network id when Unity validates the asset. Make that happen now and save
            // it, so the id stands in the file and not only in this editor's memory.
            AssetDatabase.ImportAsset(DayPath, ImportAssetOptions.ForceSynchronousImport);
            var network = AssetDatabase.LoadAssetAtPath<NetworkObject>(DayPath);
            typeof(NetworkObject).GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                ?.Invoke(network, null);
            EditorUtility.SetDirty(network);
            AssetDatabase.SaveAssetIfDirty(network);
            return AssetDatabase.LoadAssetAtPath<GameObject>(DayPath);
        }

        // Players on the train and on the lift are drawn in the right place for the others (PlatformRider).
        private static void AddRider()
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerPath);
            try
            {
                if (root.GetComponent<PlatformRider>()) return;
                root.AddComponent<PlatformRider>();
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool Built(UnityEngine.SceneManagement.Scene scene, GameObject managerPrefab)
        {
            GameObject manager = null, world = null, menu = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (Array.IndexOf(Template, root.name) >= 0) return false;
                if (root.name == "NetworkManager") manager = root;
                else if (root.name == "World") world = root;
                else if (root.name == "Menu") menu = root;
            }
            if (!manager || !world || !menu) return false;
            if (PrefabUtility.GetCorrespondingObjectFromSource(manager) != managerPrefab) return false;
            if (!world.GetComponent<CaveTest.NetWorld>()) return false;
            var terminal = menu.GetComponent<ConnectMenu>();
            if (!terminal) return false;
            var wired = new SerializedObject(terminal);
            return wired.FindProperty("connection").objectReferenceValue == manager.GetComponent<ConnectionManager>() &&
                   wired.FindProperty("menuCamera").objectReferenceValue;
        }

        // NetworkConfig values follow the manager that Test_Antek uses: 30 ticks, approval on, no scene management.
        private static GameObject BuildManagerPrefab(GameObject day)
        {
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabListPath);
            if (!player) throw new InvalidOperationException("Missing " + PlayerPath);
            if (!list) throw new InvalidOperationException("Missing " + PrefabListPath);

            var root = new GameObject("NetworkManager");
            try
            {
                var transport = root.AddComponent<UnityTransport>();
                var manager = root.AddComponent<NetworkManager>();
                var connection = new SerializedObject(root.AddComponent<ConnectionManager>());
                connection.FindProperty("dayManager").objectReferenceValue = day.GetComponent<NetworkObject>();
                connection.ApplyModifiedPropertiesWithoutUndo();
                // Ten one-second attempts instead of sixty before a client gives up on an address.
                transport.MaxConnectAttempts = 10;
                manager.NetworkConfig = new NetworkConfig
                {
                    NetworkTransport = transport,
                    PlayerPrefab = player,
                    TickRate = 30,
                    ConnectionApproval = true,
                    EnableSceneManagement = false,
                    NetworkTopology = NetworkTopologyTypes.ClientServer
                };
                manager.NetworkConfig.Prefabs.NetworkPrefabsLists = new List<NetworkPrefabsList> { list };
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void BuildScene(GameObject managerPrefab)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            // A scene that already has the three objects, wired up, is left as it is: building them again would
            // only give them new ids and a large diff with no change in it.
            if (Built(scene, managerPrefab)) return;
            foreach (var root in scene.GetRootGameObjects())
                if (Array.IndexOf(Template, root.name) >= 0 || Array.IndexOf(Ours, root.name) >= 0)
                    Object.DestroyImmediate(root);

            var manager = (GameObject)PrefabUtility.InstantiatePrefab(managerPrefab, scene);

            // The world's entry point. It builds the lobby around the local player once that player exists.
            new GameObject("World").AddComponent<CaveTest.NetWorld>();

            var menu = new GameObject("Menu");
            var eye = new GameObject("Menu camera");
            eye.transform.SetParent(menu.transform, false);
            // Not tagged MainCamera: while playing, Camera.main must be the local player's camera.
            var camera = eye.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.02f, .024f, .026f);
            camera.cullingMask = 0;
            eye.AddComponent<AudioListener>();

            var terminal = new SerializedObject(menu.AddComponent<ConnectMenu>());
            terminal.FindProperty("connection").objectReferenceValue = manager.GetComponent<ConnectionManager>();
            terminal.FindProperty("menuCamera").objectReferenceValue = camera;
            terminal.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + ScenePath);
        }
    }
}
