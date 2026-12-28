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
        // The game's shared screen palette: Ice for price plates and the speech bubble, Amber for the
        // register. All panel colours are here, so another style is one edit and one rebuild.
        private static readonly Color IceBack = Hex(0x11161B), IceFrame = Hex(0x6C8090), IceText = Hex(0xC4D6E6),
            AmberBack = Hex(0x0B0704), AmberDark = Hex(0x2A1708), AmberDim = Hex(0x8A5520), AmberAmount = Hex(0xFFA83C),
            AmberBright = Hex(0xFFE2B0), Alarm = Hex(0xFF5030),
            SignColor = new(.12f, .36f, .30f), SignTextColor = new(1f, .95f, .82f), LampColor = new(1f, .84f, .60f);
        private static Material wood, dark, steel, paint, floor, metal, lamp, ice, iceFrame, amber, amberDark, amberFrame;

        [MenuItem("Mine Your Business/Build shop (prefabs and Test_Kuba)")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            foreach (var folder in new[] { "Prefabs", "Data", "Materials", "Animations" }) Directory.CreateDirectory(Root + folder);
            AssetDatabase.Refresh();
            wood = Paint("ShopWood", new Color(.50f, .31f, .16f));
            dark = Paint("ShopDarkWood", new Color(.27f, .16f, .09f));
            steel = Paint("ShopSteel", new Color(.23f, .26f, .29f));
            paint = Paint("ShopPaint", SignColor);
            ice = Paint("ShopIceBack", IceBack);
            iceFrame = Paint("ShopIceFrame", IceFrame);
            amber = Paint("ShopAmberBack", AmberBack);
            amberDark = Paint("ShopAmberDark", AmberDark);
            amberFrame = Paint("ShopAmberFrame", AmberDim);
            metal = Paint("ShopMetal", new Color(.55f, .58f, .60f));
            lamp = Paint("ShopLamp", LampColor, 1.6f);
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
                new ShopSettings.Offer { name = "Beer", itemId = 2, price = 8 },
                new ShopSettings.Offer { name = "Vodka", itemId = 3, price = 12 },
                new ShopSettings.Offer { name = "Whisky", itemId = 5, price = 18 },
                new ShopSettings.Offer { name = "???", itemId = 4, price = 10 },
                new ShopSettings.Offer { name = "Rattle", itemId = 1, price = 15 },
                new ShopSettings.Offer { name = "Bandage", itemId = 6, price = 20 }
            };
            AssetDatabase.CreateAsset(settings, path);
            return settings;
        }

        private static GameObject BuildShop(ShopSettings settings)
        {
            var root = new GameObject("Shop");
            root.AddComponent<NetworkObject>();
            var shop = root.AddComponent<Shop>();

            // Shelves on the left: two boards, six goods each. Goods stand at the front edge, right
            // above their own price plate, so the pair also reads from the side.
            const float edge = -.2f, step = .47f;
            var shelf = Child(root.transform, "Shelf", new Vector3(-1.5f, 0, 1.2f));
            Frame(shelf, 3f, 1.95f);
            var shelfSpots = new Transform[12];
            var tags = new TMP_Text[12];
            for (int row = 0; row < 2; row++)
            {
                float top = row == 0 ? 1.45f : .95f;
                Cube(shelf, "Board", new Vector3(0, top - .025f, 0), new Vector3(2.9f, .05f, .4f), wood);
                Cube(shelf, "Tag rail", new Vector3(0, top - .085f, -.205f), new Vector3(2.9f, .17f, .012f), dark, false);
                Cube(shelf, "Lamp", new Vector3(0, top - .06f, -.17f), new Vector3(2.8f, .02f, .03f), lamp, false);
                for (int i = 0; i < 6; i++)
                {
                    float x = step * (i - 2.5f);
                    int item = settings.offers[(row * 6 + i) % settings.offers.Length].itemId;
                    // The two widest goods stand further back, so from the counter they would drift
                    // off their plates to the right. A small shift evens that out.
                    float shift = item == 1 || item == 6 ? -.03f : 0;
                    shelfSpots[row * 6 + i] = Child(shelf, "Spot", new Vector3(x + shift, top, edge + Radius(item) + .01f));
                    Cube(shelf, "Price frame", new Vector3(x, top - .085f, -.213f), new Vector3(.416f, .162f, .006f), iceFrame, false);
                    Cube(shelf, "Price plate", new Vector3(x, top - .085f, -.216f), new Vector3(.404f, .15f, .006f), ice, false);
                    var tag = Text(shelf, "Price", new Vector3(x, top - .085f, -.223f), new Vector2(.4f, .15f), .6f);
                    tag.color = IceText;
                    tag.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
                    tags[row * 6 + i] = tag;
                    // Not solid: a collider here would block the aim at the goods behind it.
                    if (i > 0) Cube(shelf, "Divider", new Vector3(x - step / 2, top + .035f, 0), new Vector3(.014f, .07f, .4f), iceFrame, false);
                }
            }
            Cube(shelf, "Board", new Vector3(0, .425f, 0), new Vector3(2.9f, .05f, .4f), wood);
            Prop(shelf, "Mining/Crate", new Vector3(-.8f, .45f, 0), 180, .45f);
            Prop(shelf, "Bar/BeerCrate", new Vector3(.8f, .45f, 0), 180, .45f);
            Lamp(shelf, new Vector3(.3f, 1.3f, -1f));

            // One interactive group: counter, register and cashier.
            var checkout = Child(root.transform, "Checkout", new Vector3(1.9f, 0, .2f));
            var spot = checkout.gameObject.AddComponent<CheckoutSpot>();
            Set(spot, "shop", shop);
            Cube(checkout, "Counter", new Vector3(0, .47f, 0), new Vector3(2.3f, .94f, .62f), paint);
            Cube(checkout, "Counter top", new Vector3(0, .97f, 0), new Vector3(2.42f, .06f, .74f), wood);
            Cube(checkout, "Kick board", new Vector3(0, .06f, -.32f), new Vector3(2.32f, .12f, .02f), dark, false);
            var counterSpots = new Transform[4];
            for (int i = 0; i < 4; i++) counterSpots[i] = Child(checkout, "Counter spot", new Vector3(-.5f + .36f * i, 1f, -.12f));
            var register = Register(Child(checkout, "Register", new Vector3(-.9f, 1f, .1f)));
            Prop(checkout, "Items/MoneyStack", new Vector3(.95f, 1f, .1f), 160, .16f);

            // He stands on a step, so the prompt in the middle of the screen stays below his face.
            Cube(checkout, "Step", new Vector3(0, .07f, .85f), new Vector3(1f, .14f, .7f), dark);
            var cashier = Child(checkout, "Cashier", new Vector3(0, .14f, .85f));
            var capsule = cashier.gameObject.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0, .9f, 0);
            capsule.height = 1.8f;
            capsule.radius = .3f;
            Cashier(cashier);
            // The bubble shows only while he talks. Shop fits the panel to the line.
            var bubble = Child(checkout, "Speech bubble", new Vector3(0, 1.99f, .7f));
            var speechPanel = Cube(bubble, "Panel", new Vector3(0, .17f, 0), new Vector3(1.8f, .34f, .02f), ice, false);
            var speechFrame = Cube(bubble, "Frame", new Vector3(0, .17f, .004f), new Vector3(1.82f, .36f, .02f), iceFrame, false);
            Cube(bubble, "Tail", new Vector3(0, 0, .006f), new Vector3(.1f, .1f, .018f), iceFrame, false)
                .localRotation = Quaternion.Euler(0, 0, 45);
            var speech = Text(bubble, "Speech", new Vector3(0, .17f, -.016f), new Vector2(1.7f, .32f), .95f);
            speech.color = IceText;
            speech.fontStyle = FontStyles.UpperCase;

            // Sign over the shelves, clear of the speech bubble, and a wall behind, so the shop reads from across the lobby.
            Cube(root.transform, "Back wall", new Vector3(0, 1.45f, 1.62f), new Vector3(6.3f, 2.9f, .1f), dark);
            Cube(root.transform, "Sign", new Vector3(-1.5f, 2.62f, 1.5f), new Vector3(2.4f, .46f, .08f), paint, false);
            Text(root.transform, "Sign text", new Vector3(-1.5f, 2.62f, 1.45f), new Vector2(2.3f, .44f), 3f).text = "SHOP";

            Set(shop, "settings", settings);
            Set(shop, "shelfSpots", shelfSpots);
            Set(shop, "counterSpots", counterSpots);
            Set(shop, "priceTags", tags);
            Set(shop, "register", register);
            Set(shop, "speech", speech);
            Set(shop, "speechBubble", bubble.gameObject);
            Set(shop, "speechPanel", speechPanel);
            Set(shop, "speechFrame", speechFrame);
            Set(shop, "amountColor", AmberAmount);
            Set(shop, "alarmColor", Alarm);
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
                Cube(root.transform, "Lamp", new Vector3(0, heights[row] - .06f, -.17f), new Vector3(3.2f, .02f, .03f), lamp, false);
                for (int i = 0; i < 8; i++)
                    spots[row * 8 + i] = Child(root.transform, "Spot", new Vector3(.4f * (i - 3.5f), heights[row], 0));
            }
            Cube(root.transform, "Sign", new Vector3(0, 2.12f, -.05f), new Vector3(1.9f, .34f, .06f), paint, false);
            Text(root.transform, "Sign text", new Vector3(0, 2.12f, -.09f), new Vector2(1.85f, .32f), 2f).text = "STORAGE";
            Lamp(root.transform, new Vector3(0, 1.3f, -1f));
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
            Text(root, "Mine text", new Vector3(0, 1.6f, -35), new Vector2(8, 1), 6f).text = "RAID (test)";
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

        // Roughly half the depth of each item, so all of them line up with the front edge.
        // The belly of the rattle and the rim of the bandage reach a little over it.
        private static float Radius(int itemId) => itemId switch { 3 => .045f, 4 => .07f, 1 => .085f, 6 => .125f, _ => .087f };

        // Till facing the customer: drawer, sloped keys, and the amount on a pole, high enough
        // to stay clear of the hands at the bottom of the player's view.
        private static TMP_Text Register(Transform parent)
        {
            Cube(parent, "Drawer box", new Vector3(0, .05f, 0), new Vector3(.44f, .1f, .42f), steel);
            Cube(parent, "Drawer", new Vector3(0, .05f, -.214f), new Vector3(.39f, .07f, .012f), metal, false);
            Cube(parent, "Drawer handle", new Vector3(0, .055f, -.226f), new Vector3(.12f, .016f, .014f), dark, false);
            Cube(parent, "Body", new Vector3(0, .19f, .11f), new Vector3(.42f, .2f, .18f), steel);
            Cube(parent, "Key bed", new Vector3(0, .115f, -.08f), new Vector3(.42f, .05f, .2f), steel);
            var keys = Child(parent, "Keys", new Vector3(0, .175f, -.075f));
            keys.localRotation = Quaternion.Euler(-28, 0, 0);
            Cube(keys, "Key plate", Vector3.zero, new Vector3(.42f, .03f, .23f), steel);
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < 5; i++)
                    Cube(keys, "Key", new Vector3(.075f * (i - 2), .022f, .068f * (row - 1)),
                        new Vector3(.055f, .022f, .048f), i == 4 ? amberFrame : metal, false);
            Cube(parent, "Pole", new Vector3(0, .33f, .11f), new Vector3(.05f, .1f, .05f), metal, false);
            Cube(parent, "Screen case", new Vector3(0, .54f, .115f), new Vector3(.64f, .35f, .05f), steel);
            Cube(parent, "Screen frame", new Vector3(0, .54f, .088f), new Vector3(.6f, .31f, .006f), amberFrame, false);
            Cube(parent, "Screen", new Vector3(0, .54f, .085f), new Vector3(.588f, .298f, .006f), amber, false);
            Cube(parent, "Screen header", new Vector3(0, .656f, .083f), new Vector3(.588f, .066f, .006f), amberDark, false);
            var header = Text(parent, "Header text", new Vector3(0, .656f, .078f), new Vector2(.57f, .06f), .42f);
            header.text = "CHECKOUT";
            header.color = AmberBright;
            var text = Text(parent, "Register text", new Vector3(0, .507f, .078f), new Vector2(.57f, .22f), .6f);
            text.color = AmberBright;
            text.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
            return text;
        }

        // One small light without shadows per prefab. The strips under the boards only glow.
        private static void Lamp(Transform parent, Vector3 position)
        {
            var light = Child(parent, "Light", position).gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = LampColor;
            light.range = 3.5f;
            light.intensity = 1.6f;
            light.shadows = LightShadows.None;
        }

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

        private static Transform Cube(Transform parent, string name, Vector3 position, Vector3 size, Material material, bool solid = true)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = position;
            cube.transform.localScale = size;
            cube.GetComponent<Renderer>().sharedMaterial = material;
            if (!solid) Object.DestroyImmediate(cube.GetComponent<Collider>());
            return cube.transform;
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
            text.color = SignTextColor;
            return text;
        }

        private static Material Paint(string name, Color color, float glow = 0)
        {
            string path = Root + "Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                material.SetFloat("_Smoothness", .15f);
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            if (glow > 0)
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                material.SetColor("_EmissionColor", color * glow);
            }
            EditorUtility.SetDirty(material);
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

        private static void Set(Component target, string field, Color value)
        {
            var data = new SerializedObject(target);
            Find(data, field).colorValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Color Hex(int rgb) =>
            new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        private static SerializedProperty Find(SerializedObject data, string field) =>
            data.FindProperty(field) ?? throw new System.ArgumentException("ShopBuilder: no field " + field);
    }
}
