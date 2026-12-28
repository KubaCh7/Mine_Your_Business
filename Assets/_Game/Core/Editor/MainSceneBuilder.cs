using System;
using System.Collections.Generic;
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
            var prefab = BuildManagerPrefab();
            BuildScene(prefab);
            AssetDatabase.SaveAssets();
            Debug.Log("Build Main scene: done.");
        }

        // NetworkConfig values follow the manager that Test_Antek uses: 30 ticks, approval on, no scene management.
        private static GameObject BuildManagerPrefab()
        {
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabListPath);
            if (!player) throw new InvalidOperationException("Missing " + PlayerPath);
            if (!list) throw new InvalidOperationException("Missing " + PrefabListPath);
            if (!AssetDatabase.IsValidFolder(CoreFolder + "/Prefabs")) AssetDatabase.CreateFolder(CoreFolder, "Prefabs");

            var root = new GameObject("NetworkManager");
            try
            {
                var transport = root.AddComponent<UnityTransport>();
                var manager = root.AddComponent<NetworkManager>();
                root.AddComponent<ConnectionManager>();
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
