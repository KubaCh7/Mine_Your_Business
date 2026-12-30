using System.Linq;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MineYourBusiness.Core.EditorTools
{
    // Builds Bar.prefab and Roulette.prefab with their settings. Prices and chips live in BarSettings.asset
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

            // Six pieces of the counter side by side, one solid box for all. A post hides each joint of the panels.
            const float piece = 2.1f, half = 3 * piece;
            for (int i = 0; i < 6; i++) Prop(at, "Bar/BarCounter", new Vector3(piece * (i - 2.5f), 0, 0), 180, 2.12f);
            for (int i = 0; i < 5; i++) Cube(at, "Joint", new Vector3(piece * (i - 2), .49f, 0), new Vector3(.2f, .98f, .5f), dark, false);
            Solid(at, "Counter", new Vector3(0, CounterTop / 2, 0), new Vector3(2 * half, CounterTop, .66f));

            // Two sets of cards, so two people can order at once. The taps of the model stand between all of this.
            // The cards stand on feet, so the wide aim of the player does not touch the counter before them.
            int kinds = settings.drinks.Length;
            var cards = new PixelPlate[2 * kinds];
            for (int i = 0; i < cards.Length; i++)
            {
                float x = (i < kinds ? -2.1f : 2.1f) + .36f * (i % kinds);
                var card = Child(at, "Card " + settings.drinks[i % kinds].name, new Vector3(x, CounterTop, -.18f));
                Cube(card, "Foot", new Vector3(0, .06f, .01f), new Vector3(.03f, .12f, .02f), metal, false);
                Cube(card, "Board", new Vector3(0, .22f, .01f), new Vector3(.34f, .2f, .02f), dark, false);
                cards[i] = Plate(card, "Text", new Vector3(0, .22f, -.002f), .32f, 72, 40);
                var touch = card.gameObject.AddComponent<BoxCollider>();
                touch.center = new Vector3(0, .22f, .005f);
                touch.size = new Vector3(.35f, .22f, .04f);
                var order = card.gameObject.AddComponent<DrinkCard>();
                Set(order, "bar", bar);
                Number(order, "drink", i % kinds);
            }
            var serve = new Transform[6];
            for (int i = 0; i < serve.Length; i++) serve[i] = Child(at, "Serve spot", new Vector3(i < 3 ? -3f - .3f * i : 4.1f + .3f * (i - 3), CounterTop, -.17f));
            var till = Register(Child(at, "Till", new Vector3(.02f, CounterTop, .1f)));
            var change = Child(at, "Change", new Vector3(.62f, CounterTop, -.08f));
            Behind(at, clerk, Clerk.Look.Barmaid, new Vector3(.8f, 0, .85f), out var speech, out var bubble);

            var shelf = Child(at, "Shelf", new Vector3(0, 0, 1.55f));
            const float shelfWide = 11.6f;
            Frame(shelf, shelfWide, 1.95f);
            foreach (float top in new[] { 1.05f, 1.5f })
            {
                Cube(shelf, "Board", new Vector3(0, top - .025f, 0), new Vector3(shelfWide - .1f, .05f, .4f), wood);
                Cube(shelf, "Lamp", new Vector3(0, top - .06f, -.17f), new Vector3(shelfWide - .2f, .02f, .03f), lamp, false);
                for (int i = 0; i < 25; i++)
                    Prop(shelf, (i + (top > 1.2f ? 1 : 0)) % 3 == 0 ? "Bar/VodkaBottle" : "Bar/BeerBottle",
                        new Vector3(.46f * (i - 12), top, -.03f), 180, .28f);
            }
            foreach (float x in new[] { -5.2f, -4.5f, -3.8f, 3.1f, 3.8f }) Prop(shelf, "Bar/Keg", new Vector3(x, 0, -.05f), 180, .62f);
            foreach (float x in new[] { -2.6f, 4.7f, 5.25f })
                for (int i = 0; i < 2; i++) Prop(shelf, "Bar/BeerCrate", new Vector3(x, .31f * i, -.05f), 180, .45f);
            Prop(at, "Bar/NeonSign", new Vector3(0, 2.02f, 1.5f), 180, 2.4f);

            foreach (float x in new[] { -5.9f, -5.15f, -4.4f, 5.3f, 5.95f }) Stool(at, new Vector3(x, 0, -.75f), 180);
            foreach (float x in new[] { -4f, 0f, 4f }) Lamp(at, new Vector3(x, 2.1f, -.7f), 4.5f);

            // The guests' side: two tables on each side of the way from the door to the counter.
            RoundTable(at, new Vector3(-4.4f, 0, -4.8f), 10, "Bar/BeerMug", "Bar/Ashtray");
            RoundTable(at, new Vector3(4.4f, 0, -4.8f), 70, "Bar/BeerBottle", "Casino/Cards");
            RoundTable(at, new Vector3(-7.5f, 0, -3.5f), 40, "Bar/BeerCan", "Casino/Dice");
            RoundTable(at, new Vector3(7.5f, 0, -3.5f), 100, "Bar/VodkaBottle", "Bar/ShotGlass");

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
            const float scale = RouletteLayout.Scale;
            var wheelAt = new Vector3(RouletteLayout.Wheel.x, 0, RouletteLayout.Wheel.y) / scale;
            if (Mathf.Abs(middle.x - wheelAt.x) > .03f || Mathf.Abs(middle.z - wheelAt.z) > .03f)
                throw new System.InvalidOperationException("ShopBuilder: the wheel of Roulette.fbx is at " + middle.ToString("0.000") + ", RouletteLayout expects it elsewhere");
            var wheel = Child(at, "Wheel", wheelAt + Vector3.up * .88f);
            wheelPart.transform.SetParent(wheel, true);
            var ball = Child(at, "Ball", ballPart.bounds.center);
            ballPart.transform.SetParent(ball, true);
            foreach (var part in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(part);
            // Larger along the floor only: the felt keeps its height. The parts are apart by now, so each grows by itself.
            holder.localScale = new Vector3(scale, 1, scale);
            wheel.localScale = new Vector3(scale, 1, scale);
            wheel.localPosition = Vector3.Scale(wheel.localPosition, wheel.localScale);
            ball.localScale = Vector3.one * 1.3f;
            ball.localPosition = Vector3.Scale(ball.localPosition, wheel.localScale);
            Solid(at, "Table", new Vector3(0, .43f, 0), new Vector3(2.5f * scale, .86f, 1.25f * scale));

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
            for (int i = 0; i < 4; i++) Cube(marker, "Bar", Vector3.zero, new Vector3(.1f, .004f, .012f), glow, false);
            marker.gameObject.SetActive(false);

            var chips = Child(at, "Chips", new Vector3(0, RouletteLayout.Felt, 0));
            var colours = new[] { new Color(.16f, .38f, .75f), new Color(.75f, .14f, .12f), new Color(.08f, .08f, .09f) };
            var chipModels = new GameObject[settings.chips.Length];
            for (int i = 0; i < chipModels.Length; i++)
            {
                var one = Child(chips, "Chip " + settings.chips[i], Vector3.zero);
                Disc(one, "Edge", 0, new Vector3(.046f * scale, .0045f, .046f * scale), Paint("CasinoChip" + i, colours[i % colours.Length]));
                Disc(one, "Face", .0004f, new Vector3(.028f * scale, .0045f, .028f * scale), Paint("CasinoChipFace", new Color(.92f, .88f, .78f)));
                one.gameObject.SetActive(false);
                chipModels[i] = one.gameObject;
            }

            Behind(at, clerk, Clerk.Look.Croupier, new Vector3(.96f, 0, 1.42f), out var speech, out var bubble);
            // The screen stands behind the wheel, next to the croupier.
            foreach (float side in new[] { -.86f, .86f })
                Cube(at, "Post", new Vector3(-1.2f + side, 1.35f, 1.35f), new Vector3(.06f, 2.7f, .06f), steel);
            Cube(at, "Screen case", new Vector3(-1.2f, 1.72f, 1.35f), new Vector3(1.72f, 1f, .06f), steel);
            var screen = Plate(at, "Screen", new Vector3(-1.2f, 1.72f, 1.317f), 1.64f, 158, 86);
            Cube(at, "Sign", new Vector3(-1.2f, 2.5f, 1.35f), new Vector3(1.72f, .42f, .06f), paint, false);
            Plate(at, "Sign text", new Vector3(-1.2f, 2.5f, 1.317f), 1.64f, 88, 20, "CASINO");
            // A tray at the end of the table for the cash that comes back. The croupier is out of reach across the wide
            // table, so the sign on it says where to ask for the money.
            Cube(at, "Tray", new Vector3(2.24f, .84f, -.35f), new Vector3(.44f, .04f, .7f), wood);
            Cube(at, "Tray leg", new Vector3(2.24f, .41f, -.35f), new Vector3(.08f, .82f, .08f), steel);
            var change = Child(at, "Change", new Vector3(2.24f, .86f, -.45f));
            Cube(at, "Cashier sign", new Vector3(2.24f, .93f, -.06f), new Vector3(.46f, .14f, .03f), steel);
            Plate(at, "Cashier text", new Vector3(2.24f, .93f, -.077f), .44f, 104, 26, "CASH OUT");
            foreach (float x in new[] { -1.4f, 1.4f }) Lamp(at, new Vector3(x, 2.1f, -.3f), 4f);

            // A carpet for the players, and tables to wait at on both sides.
            Cube(at, "Carpet edge", new Vector3(0, .022f, -.4f), new Vector3(6.2f, .02f, 4.6f), Paint("CasinoCarpetEdge", new Color(.62f, .46f, .16f)), false);
            Cube(at, "Carpet", new Vector3(0, .028f, -.4f), new Vector3(6f, .02f, 4.4f), Paint("CasinoCarpet", new Color(.36f, .05f, .07f)), false);
            RoundTable(at, new Vector3(-5f, 0, -2.6f), 20, "Casino/Cards", "Casino/ChipStacks");
            RoundTable(at, new Vector3(5f, 0, -2.6f), 80, "Casino/Dice", "Bar/BeerMug");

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

        private static void Stool(Transform parent, Vector3 place, float yaw)
        {
            Prop(parent, "Bar/BarStool", place, yaw, .77f);
            Solid(parent, "Stool", place + new Vector3(0, .38f, 0), new Vector3(.34f, .76f, .34f)).AddComponent<DeskFurniture>();
        }

        // A high table with three stools, two things on it and a lamp above it.
        private static void RoundTable(Transform parent, Vector3 place, float yaw, string left, string right)
        {
            var at = Child(parent, "Round table", place);
            Disc(at, "Foot", .02f, new Vector3(.56f, .02f, .56f), dark);
            Disc(at, "Pole", .51f, new Vector3(.1f, .49f, .1f), steel);
            Disc(at, "Edge", 1f, new Vector3(1.04f, .025f, 1.04f), dark);
            Disc(at, "Top", 1.03f, new Vector3(.98f, .01f, .98f), wood);
            Solid(at, "Table", new Vector3(0, .52f, 0), new Vector3(.8f, 1.04f, .8f)).AddComponent<DeskFurniture>();
            foreach (var (model, x) in new[] { (left, -.2f), (right, .22f) })
                Prop(at, model, new Vector3(x, 1.04f, .05f), yaw, model.EndsWith("Bottle") ? .28f : model.EndsWith("Dice") ? .05f : model.EndsWith("ShotGlass") ? .07f : model.EndsWith("BeerMug") ? .2f : .16f);
            for (int i = 0; i < 3; i++)
            {
                float angle = yaw + 120 * i;
                Stool(at, Quaternion.Euler(0, angle, 0) * new Vector3(0, 0, .82f), angle);
            }
            Cube(at, "Cord", new Vector3(0, 3.05f, 0), new Vector3(.02f, 1.1f, .02f), dark, false);
            Disc(at, "Cap", 2.55f, new Vector3(.2f, .05f, .2f), steel);
            Disc(at, "Shade", 2.47f, new Vector3(.44f, .03f, .44f), paint);
            Disc(at, "Bulb", 2.43f, new Vector3(.32f, .015f, .32f), lamp);
            Lamp(at, new Vector3(0, 2.2f, 0), 3.5f);
        }

        private static void Lamp(Transform parent, Vector3 position, float range)
        {
            Lamp(parent, position);
            parent.GetChild(parent.childCount - 1).GetComponent<Light>().range = range;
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

        private static GameObject Solid(Transform parent, string name, Vector3 middle, Vector3 size)
        {
            var solid = Child(parent, name, middle).gameObject;
            solid.AddComponent<BoxCollider>().size = size;
            return solid;
        }

        private static void Number(Component target, string field, int value)
        {
            var data = new SerializedObject(target);
            Find(data, field).intValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
