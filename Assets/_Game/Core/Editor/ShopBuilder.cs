using System.IO;
using System.Linq;
using MineYourBusiness.Core.Fakes;
using MineYourBusiness.Economy;
using MineYourBusiness.World;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MineYourBusiness.Core.EditorTools
{
    // Builds Shop.prefab, StorageRack.prefab, their materials and settings, and the scene Test_Kuba.
    // Run it again after changing the layout below. Prices live in ShopSettings.asset and are kept.
    // Menu: Mine Your Business > Build shop. Front of both prefabs is local -Z, pivot on the floor.
    public static class ShopBuilder
    {
        private const string Root = "Assets/_Game/Economy/", Models = "Assets/_Game/World/Models/";
        private const string GoodsPath = "Assets/_Game/Player/Prefabs/NoiseLure.prefab";
        private const string ScenePath = "Assets/_Game/Scenes/Test_Kuba.unity";
        private static Material wood, dark, steel, paint, floor;

        [MenuItem("Mine Your Business/Build shop (prefabs and Test_Kuba)")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            foreach (var folder in new[] { "Prefabs", "Data", "Materials", "Animations" }) Directory.CreateDirectory(Root + folder);
            AssetDatabase.Refresh();
            wood = Paint("ShopWood", new Color(.50f, .31f, .16f));
            dark = Paint("ShopDarkWood", new Color(.27f, .16f, .09f));
            steel = Paint("ShopSteel", new Color(.23f, .26f, .29f));
            paint = Paint("ShopPaint", new Color(.12f, .36f, .30f));
            floor = Paint("ShopTestFloor", new Color(.33f, .31f, .29f));

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var settings = Settings();
            var shop = BuildShop(settings);
            var rack = BuildRack(settings.goodsPrefab);
            BuildScene(shop, rack, settings.goodsPrefab);
            AssetDatabase.SaveAssets();
            Debug.Log("ShopBuilder: done");
        }

        private static ShopSettings Settings()
        {
            const string path = Root + "Data/ShopSettings.asset";
            var settings = AssetDatabase.LoadAssetAtPath<ShopSettings>(path);
            if (settings) return settings;
            settings = ScriptableObject.CreateInstance<ShopSettings>();
            settings.goodsPrefab = Load<GameObject>(GoodsPath);
            settings.offers = new[]
            {
                new ShopSettings.Offer { name = "Piwo", itemId = 2, price = 8 },
                new ShopSettings.Offer { name = "Wódka", itemId = 3, price = 12 },
                new ShopSettings.Offer { name = "Whisky", itemId = 5, price = 18 },
                new ShopSettings.Offer { name = "???", itemId = 4, price = 10 },
                new ShopSettings.Offer { name = "Grzechotka", itemId = 1, price = 15 },
                new ShopSettings.Offer { name = "Bandaż", itemId = 6, price = 20 }
            };
            AssetDatabase.CreateAsset(settings, path);
            return settings;
        }

        private static GameObject BuildShop(ShopSettings settings)
        {
            var root = new GameObject("Shop");
            root.AddComponent<NetworkObject>();
            var shop = root.AddComponent<Shop>();

            // Shelves on the left: two boards, six goods each. The front edge carries the price tags.
            var shelf = Child(root.transform, "Shelf", new Vector3(-1.5f, 0, 1.2f));
            Frame(shelf, 3f, 1.95f);
            var shelfSpots = new Transform[12];
            var tags = new TMP_Text[12];
            for (int row = 0; row < 2; row++)
            {
                float top = row == 0 ? 1.45f : .95f;
                Cube(shelf, "Board", new Vector3(0, top - .025f, 0), new Vector3(2.9f, .05f, .4f), wood);
                Cube(shelf, "Tag rail", new Vector3(0, top - .075f, -.205f), new Vector3(2.9f, .15f, .012f), dark, false);
                for (int i = 0; i < 6; i++)
                {
                    float x = .47f * (i - 2.5f);
                    shelfSpots[row * 6 + i] = Child(shelf, "Spot", new Vector3(x, top, 0));
                    tags[row * 6 + i] = Text(shelf, "Price", new Vector3(x, top - .075f, -.215f), new Vector2(.45f, .15f), .55f);
                }
            }
            Cube(shelf, "Board", new Vector3(0, .425f, 0), new Vector3(2.9f, .05f, .4f), wood);
            Prop(shelf, "Mining/Crate", new Vector3(-.8f, .45f, 0), 180, .45f);
            Prop(shelf, "Bar/BeerCrate", new Vector3(.8f, .45f, 0), 180, .45f);

            // One interactive group: counter, register and cashier.
            var checkout = Child(root.transform, "Checkout", new Vector3(1.9f, 0, .2f));
            var spot = checkout.gameObject.AddComponent<CheckoutSpot>();
            Set(spot, "shop", shop);
            Cube(checkout, "Counter", new Vector3(0, .47f, 0), new Vector3(2.3f, .94f, .62f), paint);
            Cube(checkout, "Counter top", new Vector3(0, .97f, 0), new Vector3(2.42f, .06f, .74f), wood);
            Cube(checkout, "Kick board", new Vector3(0, .06f, -.32f), new Vector3(2.32f, .12f, .02f), dark, false);
            var counterSpots = new Transform[4];
            for (int i = 0; i < 4; i++) counterSpots[i] = Child(checkout, "Counter spot", new Vector3(-.95f + .36f * i, 1f, -.12f));
            Cube(checkout, "Register", new Vector3(.78f, 1.09f, .05f), new Vector3(.42f, .18f, .36f), steel);
            Cube(checkout, "Register screen", new Vector3(.78f, 1.33f, .08f), new Vector3(.62f, .26f, .05f), dark);
            var register = Text(checkout, "Register text", new Vector3(.78f, 1.33f, .05f), new Vector2(.6f, .24f), .55f);
            register.color = new Color(1f, .78f, .35f);
            Prop(checkout, "Items/MoneyStack", new Vector3(.45f, 1f, .18f), 160, .16f);

            var cashier = Child(checkout, "Cashier", new Vector3(0, 0, .85f));
            var capsule = cashier.gameObject.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0, .9f, 0);
            capsule.height = 1.8f;
            capsule.radius = .3f;
            Cashier(cashier);
            var speech = Text(checkout, "Speech", new Vector3(0, 2.03f, .7f), new Vector2(1.7f, .4f), 1.1f);

            // Sign over the counter and a wall behind, so the shop reads from across the lobby.
            Cube(root.transform, "Back wall", new Vector3(0, 1.45f, 1.62f), new Vector3(6.3f, 2.9f, .1f), dark);
            Cube(root.transform, "Sign", new Vector3(0, 2.62f, 1.5f), new Vector3(2.4f, .46f, .08f), paint, false);
            Text(root.transform, "Sign text", new Vector3(0, 2.62f, 1.45f), new Vector2(2.3f, .44f), 3f).text = "SKLEP";

            Set(shop, "settings", settings);
            Set(shop, "shelfSpots", shelfSpots);
            Set(shop, "counterSpots", counterSpots);
            Set(shop, "priceTags", tags);
            Set(shop, "register", register);
            Set(shop, "speech", speech);
            return Save(root, "Shop");
        }

        private static GameObject BuildRack(GameObject goods)
        {
            var root = new GameObject("StorageRack");
            root.AddComponent<NetworkObject>();
            var rack = root.AddComponent<StorageRack>();
            Frame(root.transform, 3.4f, 2f);
            // Fill the boards at hand height first, the lowest one last.
            var heights = new[] { .95f, 1.45f, .45f };
            var spots = new Transform[24];
            for (int row = 0; row < 3; row++)
            {
                Cube(root.transform, "Board", new Vector3(0, heights[row] - .025f, 0), new Vector3(3.3f, .05f, .4f), wood);
                for (int i = 0; i < 8; i++)
                    spots[row * 8 + i] = Child(root.transform, "Spot", new Vector3(.4f * (i - 3.5f), heights[row], 0));
            }
            Cube(root.transform, "Sign", new Vector3(0, 2.12f, -.05f), new Vector3(1.9f, .34f, .06f), paint, false);
            Text(root.transform, "Sign text", new Vector3(0, 2.12f, -.09f), new Vector2(1.85f, .32f), 2f).text = "MAGAZYN";
            Set(rack, "goodsPrefab", goods);
            Set(rack, "spots", spots);
            return Save(root, "StorageRack");
        }

        private static void BuildScene(GameObject shop, GameObject rack, GameObject goods)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            // Keep the camera, the light and the volume. Everything else in this scene comes from here.
            foreach (var old in scene.GetRootGameObjects())
                if (old.name == "Shop test") Object.DestroyImmediate(old);
            var root = new GameObject("Shop test").transform;
            Cube(root, "Lobby floor", new Vector3(3, -.1f, -2), new Vector3(18, .2f, 12), floor);
            Cube(root, "Mine floor", new Vector3(0, -.1f, -40), new Vector3(12, .2f, 12), floor);
            Text(root, "Mine text", new Vector3(0, 1.6f, -35), new Vector2(8, 1), 6f).text = "RAJD (test)";
            var shopPoint = Child(root, "Shop point", Vector3.zero);
            var rackPoint = Child(root, "Rack point", new Vector3(7, 0, 1.2f));

            var camera = Object.FindFirstObjectByType<Camera>();
            if (camera) camera.transform.SetPositionAndRotation(new Vector3(3, 2.6f, -6.5f), Quaternion.Euler(10, 0, 0));

            // NetworkManager must be a root object.
            foreach (var old in scene.GetRootGameObjects())
                if (old.name == "NetworkManager (test)") Object.DestroyImmediate(old);
            var network = new GameObject("NetworkManager (test)");
            var transport = network.AddComponent<UnityTransport>();
            var manager = network.AddComponent<NetworkManager>();
            manager.NetworkConfig ??= new NetworkConfig();
            manager.NetworkConfig.NetworkTransport = transport;
            manager.NetworkConfig.PlayerPrefab = Load<GameObject>("Assets/_Game/Player/Prefabs/Player.prefab");
            manager.NetworkConfig.ConnectionApproval = true;
            manager.NetworkConfig.EnableSceneManagement = false;
            // The bootstrap registers the shop prefabs itself, so the shared list is not needed here.
            manager.NetworkConfig.Prefabs.NetworkPrefabsLists.Clear();
            var test = network.AddComponent<ShopTestBootstrap>();
            Set(test, "previewCamera", camera);
            Set(test, "shopPrefab", shop);
            Set(test, "rackPrefab", rack);
            Set(test, "goodsPrefab", goods);
            Set(test, "shopPoint", shopPoint);
            Set(test, "rackPoint", rackPoint);
            EditorUtility.SetDirty(manager);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        // ---------- pieces ----------

        private static void Cashier(Transform parent)
        {
            string path = Models + "Characters/MinerCharacter.fbx";
            var body = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(path));
            body.name = "Body";
            body.transform.SetParent(parent, false);
            body.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var look = new SerializedObject(body.AddComponent<CharacterCustomizer>());
            look.FindProperty("startPreset").intValue = 0;   // tank top, gold chain, moustache
            look.ApplyModifiedPropertiesWithoutUndo();

            var idle = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .FirstOrDefault(clip => !clip.name.StartsWith("__preview") && clip.name.EndsWith("Idle"));
            if (!idle)
            {
                Debug.LogError("ShopBuilder: no Idle clip in MinerCharacter.fbx");
                return;
            }
            // The imported clip is read-only and does not loop, so keep a looping copy.
            const string clipPath = Root + "Animations/CashierIdle.anim", controllerPath = Root + "Animations/Cashier.controller";
            var loop = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (!loop)
            {
                loop = Object.Instantiate(idle);
                var options = AnimationUtility.GetAnimationClipSettings(loop);
                options.loopTime = true;
                AnimationUtility.SetAnimationClipSettings(loop, options);
                AssetDatabase.CreateAsset(loop, clipPath);
            }
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (!controller) controller = AnimatorController.CreateAnimatorControllerAtPathWithClip(controllerPath, loop);
            var animator = body.GetComponent<Animator>();
            if (!animator) animator = body.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
        }

        private static void Frame(Transform parent, float width, float height)
        {
            foreach (float side in new[] { -.5f, .5f })
                Cube(parent, "Side", new Vector3(side * width, height / 2, 0), new Vector3(.06f, height, .42f), steel);
            Cube(parent, "Back", new Vector3(0, height / 2, .22f), new Vector3(width, height, .03f), dark);
        }

        private static Transform Child(Transform parent, string name, Vector3 position)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            child.localPosition = position;
            return child;
        }

        private static void Cube(Transform parent, string name, Vector3 position, Vector3 size, Material material, bool solid = true)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = position;
            cube.transform.localScale = size;
            cube.GetComponent<Renderer>().sharedMaterial = material;
            if (!solid) Object.DestroyImmediate(cube.GetComponent<Collider>());
        }

        // Decoration from the model pack, scaled so its largest side has the given size.
        private static void Prop(Transform parent, string model, Vector3 position, float yaw, float size)
        {
            var prop = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(Models + model + ".fbx"));
            var bounds = new Bounds();
            bool first = true;
            foreach (var part in prop.GetComponentsInChildren<Renderer>())
            {
                if (first) bounds = part.bounds;
                else bounds.Encapsulate(part.bounds);
                first = false;
            }
            float largest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            var turn = Quaternion.Euler(0, yaw, 0);
            float scale = largest > 0 ? size / largest : 1;
            // The holder keeps the model's own import rotation and scale untouched.
            var holder = Child(parent, prop.name, position - turn * new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale);
            holder.localRotation = turn;
            holder.localScale = Vector3.one * scale;
            prop.transform.SetParent(holder, false);
        }

        private static TMP_Text Text(Transform parent, string name, Vector3 position, Vector2 size, float fontSize)
        {
            var text = Child(parent, name, position).gameObject.AddComponent<TextMeshPro>();
            text.rectTransform.sizeDelta = size;
            text.rectTransform.localPosition = position;
            text.fontSize = fontSize;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.color = new Color(1f, .95f, .82f);
            return text;
        }

        private static Material Paint(string name, Color color)
        {
            string path = Root + "Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", .15f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!asset) throw new FileNotFoundException("ShopBuilder needs " + path);
            return asset;
        }

        private static GameObject Save(GameObject root, string name)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + "Prefabs/" + name + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static void Set(Component target, string field, Object value)
        {
            var data = new SerializedObject(target);
            Find(data, field).objectReferenceValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Set(Component target, string field, Object[] values)
        {
            var data = new SerializedObject(target);
            var list = Find(data, field);
            list.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static SerializedProperty Find(SerializedObject data, string field) =>
            data.FindProperty(field) ?? throw new System.ArgumentException("ShopBuilder: no field " + field);
    }
}
