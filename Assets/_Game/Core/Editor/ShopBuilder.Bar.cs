using System.Linq;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MineYourBusiness.Core.EditorTools
{
    // Builds Bar.prefab and Roulette.prefab with their settings. Prices, chips and the bank live in BarSettings.asset
    // and RouletteSettings.asset and are kept. Menu: Mine Your Business > Build bar and casino. Clerk.prefab must be
    // there already (Build shop). Afterwards Build Main scene puts both on the list of the lobby.
    // Front of both prefabs is local -Z, the pivot lies on the floor.
    public static partial class ShopBuilder
    {
        private const float CounterTop = 1.06f;

        // For a machine without a window: both prefabs, then the lobby's list.
        public static void BuildBarAndMain()
        {
            BuildBarAndCasino();
            MainSceneBuilder.Build();
        }

        [MenuItem("Mine Your Business/Build bar and casino")]
        public static void BuildBarAndCasino()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Materials();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var clerk = Load<GameObject>(Root + "Prefabs/Clerk.prefab");
            var drinks = Asset<BarSettings>("BarSettings");
            drinks.goodsPrefab = Load<GameObject>(GoodsPath);
            EditorUtility.SetDirty(drinks);
            BuildBar(drinks, clerk);
            BuildRoulette(Asset<RouletteSettings>("RouletteSettings"), clerk);
            AssetDatabase.SaveAssets();
            Debug.Log("ShopBuilder: bar and casino done");
        }

        private static T Asset<T>(string name) where T : ScriptableObject
        {
            string path = Root + "Data/" + name + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static void BuildBar(BarSettings settings, GameObject clerk)
        {
            var root = new GameObject("Bar");
            root.AddComponent<NetworkObject>();
            var bar = root.AddComponent<Bar>();
            var at = root.transform;

            // Two pieces of the counter side by side, one solid box for both.
            Prop(at, "Bar/BarCounter", new Vector3(-1.06f, 0, 0), 180, 2.12f);
            Prop(at, "Bar/BarCounter", new Vector3(1.06f, 0, 0), 180, 2.12f);
            Solid(at, "Counter", new Vector3(0, CounterTop / 2, 0), new Vector3(4.24f, CounterTop, .66f));

            // The cards stand on feet, so the wide aim of the player does not touch the counter before them.
            var cards = new PixelPlate[settings.drinks.Length];
            for (int i = 0; i < cards.Length; i++)
            {
                var card = Child(at, "Card " + settings.drinks[i].name, new Vector3(-1.93f + .36f * i, CounterTop, -.18f));
                Cube(card, "Foot", new Vector3(0, .06f, .01f), new Vector3(.03f, .12f, .02f), metal, false);
                Cube(card, "Board", new Vector3(0, .22f, .01f), new Vector3(.34f, .2f, .02f), dark, false);
                cards[i] = Plate(card, "Text", new Vector3(0, .22f, -.002f), .32f, 72, 40);
                var touch = card.gameObject.AddComponent<BoxCollider>();
                touch.center = new Vector3(0, .22f, .005f);
                touch.size = new Vector3(.35f, .22f, .04f);
                var order = card.gameObject.AddComponent<DrinkCard>();
                Set(order, "bar", bar);
                Number(order, "drink", i);
            }
            var serve = new Transform[3];
            for (int i = 0; i < serve.Length; i++) serve[i] = Child(at, "Serve spot", new Vector3(.05f + .3f * i, CounterTop, -.17f));
            var till = Register(Child(at, "Till", new Vector3(1.15f, CounterTop, .1f)));
            var change = Child(at, "Change", new Vector3(1.88f, CounterTop, -.08f));
            Behind(at, clerk, Clerk.Look.Barmaid, new Vector3(.35f, 0, .85f), out var speech, out var bubble);

            var shelf = Child(at, "Shelf", new Vector3(0, 0, 1.55f));
            Frame(shelf, 3.9f, 1.95f);
            foreach (float top in new[] { 1.05f, 1.5f })
            {
                Cube(shelf, "Board", new Vector3(0, top - .025f, 0), new Vector3(3.8f, .05f, .4f), wood);
                Cube(shelf, "Lamp", new Vector3(0, top - .06f, -.17f), new Vector3(3.7f, .02f, .03f), lamp, false);
                for (int i = 0; i < 11; i++)
                    Prop(shelf, (i + (top > 1.2f ? 1 : 0)) % 3 == 0 ? "Bar/VodkaBottle" : "Bar/BeerBottle",
                        new Vector3(-1.7f + .34f * i, top, -.03f), 180, .28f);
            }
            Prop(shelf, "Bar/Keg", new Vector3(-1.45f, 0, -.05f), 180, .62f);
            Prop(shelf, "Bar/Keg", new Vector3(-.75f, 0, -.05f), 180, .62f);
            Prop(shelf, "Bar/BeerCrate", new Vector3(1.4f, 0, -.05f), 180, .45f);
            Prop(at, "Bar/NeonSign", new Vector3(0, 2.02f, 1.5f), 180, 1.5f);
            foreach (float x in new[] { 1.5f, 2f })
            {
                Prop(at, "Bar/BarStool", new Vector3(x, 0, -.75f), 180, .77f);
                Solid(at, "Stool", new Vector3(x, .38f, -.75f), new Vector3(.34f, .76f, .34f));
            }
            Lamp(at, new Vector3(0, 2.1f, -.7f));

            Set(bar, "settings", settings);
            Set(bar, "serveSpots", serve);
            Set(bar, "cards", cards);
            Set(bar, "till", till);
            Desk(bar, change, speech, bubble);
            Save(root, "Bar");
        }

        private static void BuildRoulette(RouletteSettings settings, GameObject clerk)
        {
            var root = new GameObject("Roulette");
            root.AddComponent<NetworkObject>();
            var table = root.AddComponent<RouletteTable>();
            var at = root.transform;

            var model = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(Models + "Casino/Roulette.fbx"));
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var holder = Child(at, "Model", Vector3.zero);
            holder.localRotation = Quaternion.Euler(0, 180, 0);
            model.transform.SetParent(holder, false);
            var wheelPart = Piece(model, "RouletteWheel");
            var ballPart = Piece(model, "RouletteBall");
            var middle = wheelPart.bounds.center;
            if (Mathf.Abs(middle.x - RouletteLayout.Wheel.x) > .03f || Mathf.Abs(middle.z - RouletteLayout.Wheel.y) > .03f)
                throw new System.InvalidOperationException("ShopBuilder: the wheel of Roulette.fbx is at " + middle.ToString("0.000") + ", RouletteLayout expects it elsewhere");
            var wheel = Child(at, "Wheel", new Vector3(RouletteLayout.Wheel.x, .88f, RouletteLayout.Wheel.y));
            wheelPart.transform.SetParent(wheel, true);
            var ball = Child(at, "Ball", ballPart.bounds.center);
            ballPart.transform.SetParent(ball, true);
            foreach (var part in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(part);
            Solid(at, "Table", new Vector3(0, .43f, 0), new Vector3(2.5f, .86f, 1.25f));

            // The model has these words in Polish.
            foreach (var (field, text) in new[]
                     {
                         (RouletteLayout.Dozen, "1ST 12"), (RouletteLayout.Dozen + 1, "2ND 12"), (RouletteLayout.Dozen + 2, "3RD 12"),
                         (RouletteLayout.Even, "EVEN"), (RouletteLayout.Odd, "ODD")
                     }) Flat(at, "Field " + text, field, .012f, text);
            var chip = Flat(at, "Chip button", RouletteLayout.Chip, .01f);
            var back = Flat(at, "Back button", RouletteLayout.Back, .01f);
            var spin = Flat(at, "Spin button", RouletteLayout.Spin, .01f);

            var marker = Child(at, "Marker", new Vector3(0, RouletteLayout.Felt + .007f, 0));
            var glow = Paint("CasinoMarker", new Color(1f, .78f, .25f), 1.8f);
            for (int i = 0; i < 4; i++) Cube(marker, "Bar", Vector3.zero, new Vector3(.1f, .004f, .008f), glow, false);
            marker.gameObject.SetActive(false);

            var chips = Child(at, "Chips", new Vector3(0, RouletteLayout.Felt, 0));
            var colours = new[] { new Color(.16f, .38f, .75f), new Color(.75f, .14f, .12f), new Color(.08f, .08f, .09f) };
            var chipModels = new GameObject[settings.chips.Length];
            for (int i = 0; i < chipModels.Length; i++)
            {
                var one = Child(chips, "Chip " + settings.chips[i], Vector3.zero);
                Disc(one, "Edge", 0, new Vector3(.046f, .0045f, .046f), Paint("CasinoChip" + i, colours[i % colours.Length]));
                Disc(one, "Face", .0004f, new Vector3(.028f, .0045f, .028f), Paint("CasinoChipFace", new Color(.92f, .88f, .78f)));
                one.gameObject.SetActive(false);
                chipModels[i] = one.gameObject;
            }

            Behind(at, clerk, Clerk.Look.Croupier, new Vector3(.6f, 0, 1.05f), out var speech, out var bubble);
            // The screen stands behind the wheel, next to the croupier.
            foreach (float side in new[] { -.52f, .52f })
                Cube(at, "Post", new Vector3(-.75f + side, 1.1f, .95f), new Vector3(.05f, 2.2f, .05f), steel);
            Cube(at, "Screen case", new Vector3(-.75f, 1.5f, .95f), new Vector3(1.04f, .74f, .05f), steel);
            var screen = Plate(at, "Screen", new Vector3(-.75f, 1.5f, .922f), .98f, 158, 86);
            Cube(at, "Sign", new Vector3(-.75f, 2.06f, .95f), new Vector3(1.04f, .26f, .05f), paint, false);
            Plate(at, "Sign text", new Vector3(-.75f, 2.06f, .922f), .98f, 88, 20, "CASINO");
            // A tray at the end of the table for the cash that comes back.
            Cube(at, "Tray", new Vector3(1.45f, .84f, -.2f), new Vector3(.4f, .04f, .5f), wood);
            Cube(at, "Tray leg", new Vector3(1.45f, .41f, -.2f), new Vector3(.08f, .82f, .08f), steel);
            var change = Child(at, "Change", new Vector3(1.45f, .86f, -.2f));
            Lamp(at, new Vector3(0, 2.1f, -.2f));

            Set(table, "settings", settings);
            Set(table, "wheel", wheel);
            Set(table, "ball", ball);
            Set(table, "marker", marker);
            Set(table, "chipModels", chipModels);
            Set(table, "chipHolder", chips);
            Set(table, "screen", screen);
            Set(table, "chipPlate", chip);
            Set(table, "backPlate", back);
            Set(table, "spinPlate", spin);
            Desk(table, change, speech, bubble);
            Save(root, "Roulette");
        }

        private static void Desk(CashDesk desk, Transform change, PixelPlate speech, GameObject bubble)
        {
            Set(desk, "cashPrefab", Load<OreItem>(OrePath));
            Set(desk, "changeSpot", change);
            Set(desk, "speech", speech);
            Set(desk, "speechBubble", bubble);
        }

        // Somebody on a step behind a counter, with the bubble for what is said.
        private static void Behind(Transform parent, GameObject clerk, Clerk.Look look, Vector3 place, out PixelPlate speech, out GameObject bubble)
        {
            Cube(parent, "Step", place + new Vector3(0, .07f, 0), new Vector3(.8f, .14f, .6f), dark);
            var body = (GameObject)PrefabUtility.InstantiatePrefab(clerk);
            body.transform.SetParent(parent, false);
            body.transform.localPosition = place + new Vector3(0, .14f, 0);
            Number(body.GetComponent<Clerk>(), "look", (int)look);
            var talk = Child(parent, "Speech bubble", place + new Vector3(0, 1.99f, -.15f));
            Cube(talk, "Tail", new Vector3(0, 0, .006f), new Vector3(.1f, .1f, .018f), iceFrame, false).localRotation = Quaternion.Euler(0, 0, 45);
            speech = Plate(talk, "Speech", new Vector3(0, .17f, -.016f), 1.6f, 170, 29);
            bubble = talk.gameObject;
        }

        private static Renderer Piece(GameObject model, string name) =>
            model.GetComponentsInChildren<Renderer>(true).FirstOrDefault(part => part.name == name) ??
            throw new System.InvalidOperationException("ShopBuilder: no " + name + " in Roulette.fbx");

        // A sign that lies on the felt and is read from the front. It covers its field up to a small margin.
        private static PixelPlate Flat(Transform parent, string name, int field, float margin, string sign = "")
        {
            var place = RouletteLayout.Place(field);
            float wide = place.width - margin, deep = place.height - margin;
            const int rows = 24;
            var plate = Plate(parent, name, new Vector3(place.center.x, RouletteLayout.Felt + .003f, place.center.y), wide, Mathf.RoundToInt(rows * wide / deep), rows, sign);
            plate.transform.localRotation = Quaternion.Euler(90, 0, 0);
            return plate;
        }

        private static void Disc(Transform parent, string name, float y, Vector3 size, Material material)
        {
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = name;
            Object.DestroyImmediate(disc.GetComponent<Collider>());
            disc.transform.SetParent(parent, false);
            disc.transform.localPosition = new Vector3(0, y, 0);
            disc.transform.localScale = size;
            disc.GetComponent<Renderer>().sharedMaterial = material;
        }

        private static void Solid(Transform parent, string name, Vector3 middle, Vector3 size) =>
            Child(parent, name, middle).gameObject.AddComponent<BoxCollider>().size = size;

        private static void Number(Component target, string field, int value)
        {
            var data = new SerializedObject(target);
            Find(data, field).intValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
