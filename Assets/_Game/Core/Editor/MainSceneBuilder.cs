using System;
using System.Collections.Generic;
using System.Reflection;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Core.EditorTools
{
    // Builds what scene Main needs for network play, so nobody writes prefab or scene files by hand:
    // the NetworkManager prefab and, in the scene, the manager, the world entry point and the menu (NetMenu).
    // Also the pieces of the working day: the DaySettings, CaveMonsterSettings and CaveOreSettings assets (kept as they
    // are when they already exist), the DayManager prefab the host spawns with the shop and the storage rack on its list
    // of lobby fixtures, and the PlatformRider and PlayerMiner components on the player prefab.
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
        private const string CrystalPath = "Assets/_Game/Player/Prefabs/HeavyCrystal.prefab";
        private const string QuotaSettingsPath = "Assets/_Game/Economy/Data/QuotaSettings.asset";
        private const string LoosePath = "Assets/_Game/Player/Prefabs/LooseItem.prefab";
        private const string PackPath = "Assets/_Game/Player/Prefabs/Backpack.prefab";
        private const string PickaxePath = "Assets/_Game/Player/Prefabs/Pickaxe.prefab";
        private const string PickaxeModel = "Assets/_Game/World/Models/Tools/PickaxeMiner.fbx";
        private const string PickaxeColor = "Assets/_Game/World/Models/Tools/PickaxeMiner_Color.png";
        private const string PickaxeMaterials = "Assets/_Game/Player/Prefabs/Mining/";
        private const string ImpactPath = "Assets/_Game/Player/Prefabs/OreImpact.prefab";
        private const string MiningPath = "Assets/_Game/Player/Data/MiningSettings.asset";
        private const string OreItemPath = "Assets/_Game/Player/Prefabs/OreItem.prefab";
        // The monster prefab of Monsters, by the id in its .meta file: the reference holds whatever becomes of the
        // prefab's content or name.
        private const string MonsterGuid = "b1b776756dde9504dba533c29b9f4cd4";
        // Which monsters and colonies live in which cave.
        private const string PoolPath = "Assets/_Game/Player/Resources/CaveEncounterSettings.asset";
        // What the host stands in the lobby, and what those things spawn themselves: the goods.
        private static readonly (string path, string place)[] Fixtures =
        {
            ("Assets/_Game/Economy/Prefabs/Shop.prefab", LobbyPlaces.Shop),
            ("Assets/_Game/Economy/Prefabs/StorageRack.prefab", LobbyPlaces.StorageRack),
            ("Assets/_Game/Economy/Prefabs/Upgrades.prefab", LobbyPlaces.Upgrades),
            ("Assets/_Game/Economy/Prefabs/OreBay.prefab", LobbyPlaces.OreBay),
            ("Assets/_Game/Economy/Prefabs/Bar.prefab", LobbyPlaces.Bar),
            ("Assets/_Game/Economy/Prefabs/Roulette.prefab", LobbyPlaces.Casino)
        };
        private static readonly string[] SpawnedLater =
        {
            "Assets/_Game/Player/Prefabs/NoiseLure.prefab", "Assets/_Game/Economy/Prefabs/Cart.prefab", LoosePath, PackPath
        };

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
            BuildPickaxe();
            BuildLoosePrefab();
            BuildBackpack();
            BuildVoiceSettings();
            var day = BuildDayPrefab(BuildSettings());
            CompletePlayer();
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

        // How far voices carry. An existing asset is left alone.
        private static void BuildVoiceSettings()
        {
            const string path = CoreFolder + "/Resources/VoiceSettings.asset";
            if (!AssetDatabase.LoadAssetAtPath<VoiceSettings>(path)) AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<VoiceSettings>(), path);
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

        // The sums the boss asks for. An existing asset is left alone.
        private static QuotaSettings BuildQuotaSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<QuotaSettings>(QuotaSettingsPath);
            if (settings) return settings;
            settings = ScriptableObject.CreateInstance<QuotaSettings>();
            AssetDatabase.CreateAsset(settings, QuotaSettingsPath);
            return settings;
        }

        // The host spawns this one. An existing prefab is edited in place, so its ids and with them its network
        // prefab hash stay the same.
        private static GameObject BuildDayPrefab(DaySettings settings)
        {
            var monsterSettings = BuildMonsterSettings();
            var monster = AssetDatabase.LoadAssetAtPath<NetworkObject>(AssetDatabase.GUIDToAssetPath(MonsterGuid));
            if (!monster) Debug.LogWarning("Build Main scene: no monster prefab with id " + MonsterGuid + ", the caves stay empty.");
            var pool = AssetDatabase.LoadAssetAtPath<MonsterPool>(PoolPath);
            if (!pool) Debug.LogWarning("Build Main scene: missing " + PoolPath + ", only one kind of monster lives in the caves.");
            var oreSettings = BuildOreSettings();
            var deposit = AssetDatabase.LoadAssetAtPath<NetworkObject>(DepositPath);
            if (!deposit) Debug.LogWarning("Build Main scene: missing " + DepositPath + ", the caves hold no ore.");
            var crystal = AssetDatabase.LoadAssetAtPath<NetworkObject>(CrystalPath);
            if (!crystal) Debug.LogWarning("Build Main scene: missing " + CrystalPath + ", no cave holds a big crystal.");
            var quotaSettings = BuildQuotaSettings();
            var cash = AssetDatabase.LoadAssetAtPath<OreItem>(OreItemPath);
            if (!cash) Debug.LogWarning("Build Main scene: missing " + OreItemPath + ", the pipe gives out no cash.");
            bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(DayPath);
            var root = exists ? PrefabUtility.LoadPrefabContents(DayPath) : new GameObject("DayManager");
            try
            {
                if (!root.GetComponent<NetworkObject>()) root.AddComponent<NetworkObject>();
                var manager = root.GetComponent<DayManager>();
                if (!manager) manager = root.AddComponent<DayManager>();
                if (!root.GetComponent<CargoKeeper>()) root.AddComponent<CargoKeeper>();
                var lobby = root.GetComponent<LobbyFixtures>();
                if (!lobby) lobby = root.AddComponent<LobbyFixtures>();
                Furnish(lobby);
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
                lair.FindProperty("pool").objectReferenceValue = pool;
                lair.FindProperty("settings").objectReferenceValue = monsterSettings;
                lair.ApplyModifiedPropertiesWithoutUndo();
                var veins = new SerializedObject(ores);
                veins.FindProperty("prefab").objectReferenceValue = deposit;
                veins.FindProperty("crystalPrefab").objectReferenceValue = crystal;
                veins.FindProperty("settings").objectReferenceValue = oreSettings;
                veins.ApplyModifiedPropertiesWithoutUndo();
                var quota = root.GetComponent<QuotaManager>();
                if (!quota) quota = root.AddComponent<QuotaManager>();
                var bill = new SerializedObject(quota);
                bill.FindProperty("settings").objectReferenceValue = quotaSettings;
                bill.FindProperty("cashPrefab").objectReferenceValue = cash;
                bill.ApplyModifiedPropertiesWithoutUndo();
                var keeper = root.GetComponent<LooseKeeper>();
                if (!keeper) keeper = root.AddComponent<LooseKeeper>();
                var things = new SerializedObject(keeper);
                things.FindProperty("prefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<LooseItem>(LoosePath);
                things.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, DayPath);
            }
            finally
            {
                if (exists) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }
            SaveNetworkId(DayPath);
            return AssetDatabase.LoadAssetAtPath<GameObject>(DayPath);
        }

        // Netcode works out a prefab's network id when Unity validates the asset. Make that happen now and save
        // it, so the id stands in the file and not only in this editor's memory.
        private static void SaveNetworkId(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var network = AssetDatabase.LoadAssetAtPath<NetworkObject>(path);
            typeof(NetworkObject).GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                ?.Invoke(network, null);
            EditorUtility.SetDirty(network);
            AssetDatabase.SaveAssetIfDirty(network);
        }

        // The look of the pickaxe. Pickaxe.prefab is used by the arms, the figure and LooseItem, so only the mesh and
        // the materials of its one part change, and every place gets the new model.
        private static void BuildPickaxe()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(PickaxeModel);
            if (!model) throw new InvalidOperationException("Missing " + PickaxeModel);
            var from = model.GetComponentInChildren<MeshFilter>();
            var color = AssetDatabase.LoadAssetAtPath<Texture2D>(PickaxeColor);
            var wood = PickaxeMaterial("PickaxeWood", color, 0f, .15f);
            var steel = PickaxeMaterial("PickaxeSteel", color, .15f, .40f);
            var names = from.GetComponent<MeshRenderer>().sharedMaterials;
            var materials = Array.ConvertAll(names, m => m && m.name.Contains("Steel") ? steel : wood);
            if (Array.IndexOf(materials, steel) < 0 || Array.IndexOf(materials, wood) < 0)
                throw new InvalidOperationException(PickaxeModel + " has no materials PickaxeWood and PickaxeSteel.");
            var root = PrefabUtility.LoadPrefabContents(PickaxePath);
            try
            {
                var part = root.GetComponentInChildren<MeshFilter>();
                var renderer = part.GetComponent<MeshRenderer>();
                var turn = Quaternion.Inverse(model.transform.rotation) * from.transform.rotation;
                // The importer may turn or scale the node instead of the mesh.
                if (from.transform == model.transform) turn = model.transform.localRotation;
                part.sharedMesh = from.sharedMesh;
                part.transform.SetLocalPositionAndRotation(from.transform == model.transform ? Vector3.zero : from.transform.localPosition, turn);
                part.transform.localScale = from.transform.lossyScale;
                renderer.sharedMaterials = materials;
                renderer.receiveShadows = true;
                PrefabUtility.SaveAsPrefabAsset(root, PickaxePath);
                var b = from.sharedMesh.bounds;
                var middle = part.transform.TransformPoint(b.center);
                var size = part.transform.TransformVector(b.size);
                Debug.Log("Build Main scene: the pickaxe is " + size.ToString("0.000") + " m around " + middle.ToString("0.000") +
                          " (expected 0.088, 0.689, 0.531 around 0.000, 0.073, 0.051).");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static Material PickaxeMaterial(string name, Texture2D color, float metallic, float smoothness)
        {
            string path = PickaxeMaterials + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            material.SetTexture("_BaseMap", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        // One prefab for every pickaxe, mug and barrel (LooseItem). Its body and its network settings are those of an ore.
        private static void BuildLoosePrefab()
        {
            bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(LoosePath);
            var root = exists ? PrefabUtility.LoadPrefabContents(LoosePath) : new GameObject("LooseItem");
            try
            {
                if (!root.GetComponent<NetworkObject>()) root.AddComponent<NetworkObject>();
                var body = root.GetComponent<Rigidbody>();
                if (!body) body = root.AddComponent<Rigidbody>();
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var place = root.GetComponent<NetworkTransform>();
                if (!place) place = root.AddComponent<NetworkTransform>();
                place.SyncScaleX = place.SyncScaleY = place.SyncScaleZ = false;
                if (!root.GetComponent<NetworkRigidbody>()) root.AddComponent<NetworkRigidbody>();
                var item = root.GetComponent<LooseItem>();
                if (!item) item = root.AddComponent<LooseItem>();
                var wired = new SerializedObject(item);
                wired.FindProperty("settings").objectReferenceValue = Need<MiningSettings>(MiningPath);
                wired.FindProperty("pickaxe").objectReferenceValue = Need<GameObject>(PickaxePath);
                wired.FindProperty("impactEffect").objectReferenceValue = Need<OreImpact>(ImpactPath);
                wired.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, LoosePath);
            }
            finally
            {
                if (exists) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }
            SaveNetworkId(LoosePath);
        }

        // The ore backpack. Its look and its hull are made by the script. Can also be run alone.
        [MenuItem("Mine Your Business/Build backpack")]
        public static void BuildBackpack()
        {
            bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(PackPath);
            var root = exists ? PrefabUtility.LoadPrefabContents(PackPath) : new GameObject("Backpack");
            try
            {
                if (!root.GetComponent<NetworkObject>()) root.AddComponent<NetworkObject>();
                var body = root.GetComponent<Rigidbody>();
                if (!body) body = root.AddComponent<Rigidbody>();
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var place = root.GetComponent<NetworkTransform>();
                if (!place) place = root.AddComponent<NetworkTransform>();
                place.SyncScaleX = place.SyncScaleY = place.SyncScaleZ = false;
                if (!root.GetComponent<NetworkRigidbody>()) root.AddComponent<NetworkRigidbody>();
                var pack = root.GetComponent<Backpack>();
                if (!pack) pack = root.AddComponent<Backpack>();
                var wired = new SerializedObject(pack);
                wired.FindProperty("settings").objectReferenceValue = Need<MiningSettings>(MiningPath);
                wired.FindProperty("itemPrefab").objectReferenceValue = Need<OreItem>(OreItemPath);
                wired.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, PackPath);
            }
            finally
            {
                if (exists) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }
            SaveNetworkId(PackPath);
        }

        private static T Need<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            return asset ? asset : throw new InvalidOperationException("Missing " + path);
        }

        private static void Furnish(LobbyFixtures lobby)
        {
            var wired = new SerializedObject(lobby);
            var list = wired.FindProperty("fixtures");
            list.arraySize = Fixtures.Length;
            for (int i = 0; i < Fixtures.Length; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(Fixtures[i].path);
                if (!prefab) throw new InvalidOperationException("Missing " + Fixtures[i].path);
                var entry = list.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("prefab").objectReferenceValue = prefab;
                entry.FindPropertyRelative("place").stringValue = Fixtures[i].place;
                entry.FindPropertyRelative("middle").vector3Value = Middle(prefab.gameObject);
            }
            var later = wired.FindProperty("spawnedLater");
            later.arraySize = SpawnedLater.Length;
            for (int i = 0; i < SpawnedLater.Length; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(SpawnedLater[i]);
                if (!prefab) throw new InvalidOperationException("Missing " + SpawnedLater[i]);
                later.GetArrayElementAtIndex(i).objectReferenceValue = prefab;
            }
            wired.ApplyModifiedPropertiesWithoutUndo();
        }

        // The middle of what a prefab takes up on the floor, from its pivot: everything solid in it.
        private static Vector3 Middle(GameObject prefab)
        {
            var root = PrefabUtility.LoadPrefabContents(AssetDatabase.GetAssetPath(prefab));
            try
            {
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Physics.SyncTransforms();
                Bounds? solid = null;
                foreach (var collider in root.GetComponentsInChildren<Collider>())
                {
                    if (collider.isTrigger) continue;
                    // A prefab stage has no running physics, so the box is worked out from the collider's own numbers.
                    var bounds = collider is BoxCollider box ? Box(box) : collider.bounds;
                    if (solid is Bounds sum)
                    {
                        sum.Encapsulate(bounds);
                        solid = sum;
                    }
                    else solid = bounds;
                }
                if (!(solid is Bounds all)) return Vector3.zero;
                Debug.Log("Build Main scene: " + prefab.name + " takes up " + all.size.ToString("0.00") + " m, its middle is " + all.center.ToString("0.000") + " from the pivot.");
                return new Vector3(Mathf.Round(all.center.x * 100f) / 100f, 0f, Mathf.Round(all.center.z * 100f) / 100f);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static Bounds Box(BoxCollider box)
        {
            var bounds = new Bounds(box.transform.TransformPoint(box.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                bounds.Encapsulate(box.transform.TransformPoint(box.center + Vector3.Scale(box.size,
                    new Vector3((i & 1) - .5f, (i >> 1 & 1) - .5f, (i >> 2) - .5f))));
            return bounds;
        }

        // Players on the train and on the lift are drawn in the right place for the others (PlatformRider),
        // and everybody looks like the miner they dressed in the wardrobe (PlayerMiner).
        private static void CompletePlayer()
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerPath);
            try
            {
                bool ready = root.GetComponent<PlatformRider>() && root.GetComponent<PlayerMiner>();
                if (ready) return;
                if (!root.GetComponent<PlatformRider>()) root.AddComponent<PlatformRider>();
                if (!root.GetComponent<PlayerMiner>()) root.AddComponent<PlayerMiner>();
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
            var terminal = menu.GetComponent<CaveTest.NetMenu>();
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
                // A machine that builds a cave takes no packets for seconds. With the usual 128 its queue runs over.
                transport.MaxPacketQueueSize = 512;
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

            var terminal = new SerializedObject(menu.AddComponent<CaveTest.NetMenu>());
            terminal.FindProperty("connection").objectReferenceValue = manager.GetComponent<ConnectionManager>();
            terminal.FindProperty("menuCamera").objectReferenceValue = camera;
            terminal.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + ScenePath);
        }
    }
}
