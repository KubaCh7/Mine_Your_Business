using MineYourBusiness.Economy;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MineYourBusiness.Core.EditorTools
{
    // Builds Upgrades.prefab, the board and the mechanic in the workshop. Prices and effects live in
    // UpgradeSettings.asset and are kept. Menu: Mine Your Business > Build upgrades. Clerk.prefab must be there
    // already (Build shop). Afterwards Build Main scene puts it on the list of the lobby.
    // The front is local -Z, the pivot lies on the floor.
    public static partial class ShopBuilder
    {
        // For a machine without a window: the prefab, then the lobby's list.
        public static void BuildUpgradesAndMain()
        {
            BuildUpgrades();
            MainSceneBuilder.Build();
        }

        [MenuItem("Mine Your Business/Build upgrades")]
        public static void BuildUpgrades()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Materials();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var settings = Asset<UpgradeSettings>("UpgradeSettings");

            var root = new GameObject("Upgrades");
            root.AddComponent<NetworkObject>();
            var desk = root.AddComponent<UpgradeDesk>();
            var at = root.transform;

            // The board: two rows of four cards at eye height, a sign over them.
            const float middle = -.6f, wide = .78f, step = .81f, face = .3f;
            foreach (float side in new[] { -1.55f, 1.55f })
                Cube(at, "Leg", new Vector3(middle + side, .3f, face + .06f), new Vector3(.08f, .6f, .12f), steel);
            Cube(at, "Board", new Vector3(middle, 1.5f, face + .06f), new Vector3(3.3f, 1.9f, .08f), dark);
            Cube(at, "Lamp", new Vector3(middle, 2.06f, face - .03f), new Vector3(3.2f, .02f, .05f), lamp, false);
            Cube(at, "Sign", new Vector3(middle, 2.27f, face), new Vector3(2f, .3f, .05f), paint, false);
            Plate(at, "Sign text", new Vector3(middle, 2.27f, face - .028f), 1.9f, 130, 18, "UPGRADES");
            var cards = new PixelPlate[CrewUpgrades.Count];
            for (int i = 0; i < cards.Length; i++)
            {
                var card = Child(at, "Card " + settings.offers[i].name, new Vector3(middle + step * (i % 4 - 1.5f), i < 4 ? 1.71f : 1.05f, face));
                Cube(card, "Back", Vector3.zero, new Vector3(wide + .02f, .65f, .02f), steel, false);
                cards[i] = Plate(card, "Text", new Vector3(0, 0, -.013f), wide, 96, 78);
                card.gameObject.AddComponent<BoxCollider>().size = new Vector3(wide, .63f, .05f);
                var buy = card.gameObject.AddComponent<UpgradeCard>();
                Set(buy, "desk", desk);
                Number(buy, "kind", i);
            }

            // The mechanic at a small counter, with the drawer's screen and room for the change.
            const float stand = 1.65f, top = .95f;
            Cube(at, "Counter", new Vector3(stand, .45f, -.3f), new Vector3(1.1f, .9f, .4f), paint);
            Cube(at, "Counter top", new Vector3(stand, .925f, -.3f), new Vector3(1.16f, .05f, .46f), wood);
            Cube(at, "Till", new Vector3(stand - .3f, top + .16f, -.22f), new Vector3(.52f, .32f, .05f), steel, false);
            var till = Plate(at, "Screen", new Vector3(stand - .3f, top + .16f, -.247f), .48f, 86, 53);
            var change = Child(at, "Change", new Vector3(stand + .32f, top, -.3f));
            Behind(at, Load<GameObject>(Root + "Prefabs/Clerk.prefab"), Clerk.Look.Mechanic, new Vector3(stand, 0, .22f), out var speech, out var bubble);
            Lamp(at, new Vector3(middle, 1.7f, -.9f));

            Set(desk, "settings", settings);
            Set(desk, "cards", cards);
            Set(desk, "till", till);
            Desk(desk, change, speech, bubble);
            Save(root, "Upgrades");
            AssetDatabase.SaveAssets();
            Debug.Log("ShopBuilder: upgrades done");
        }
    }
}
