using MineYourBusiness.Economy;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MineYourBusiness.Core.EditorTools
{
    // Builds OreBay.prefab, the open bay for ore in the lobby. Menu: Mine Your Business > Build ore bay.
    // Afterwards Build Main scene puts it on the list of the lobby. The front is local -Z, the pivot lies on the floor.
    public static partial class ShopBuilder
    {
        // For a machine without a window: the prefab, then the lobby's list.
        public static void BuildOreBayAndMain()
        {
            BuildOreBay();
            MainSceneBuilder.Build();
        }

        [MenuItem("Mine Your Business/Build ore bay")]
        public static void BuildOreBay()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Materials();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            const float wide = OreBay.Wide, deep = OreBay.Deep, wall = OreBay.Wall, sill = OreBay.Sill, slab = OreBay.Slab, thick = .1f;
            var root = new GameObject("OreBay");
            root.AddComponent<NetworkObject>();
            var bay = root.AddComponent<OreBay>();
            var at = root.transform;

            // The slab reaches into the ground, which is not quite flat. The colliders of the walls are one piece each.
            Cube(at, "Floor", new Vector3(0, slab - .1f, 0), new Vector3(wide + 2 * thick, .2f, deep + 2 * thick), dark);
            BayWall(at, "Back", new Vector3(0, 0, (deep + thick) / 2), 0, wide + 2 * thick, wall, thick);
            foreach (float side in new[] { -1f, 1f })
                BayWall(at, "Side", new Vector3(side * (wide + thick) / 2, 0, 0), 90, deep + 2 * thick, wall, thick);
            // Low enough to step over, high enough to stop what rolls.
            Cube(at, "Sill", new Vector3(0, sill / 2, -(deep + thick) / 2), new Vector3(wide + 2 * thick, sill, thick), wood);
            Cube(at, "Sill edge", new Vector3(0, sill + .01f, -(deep + thick) / 2), new Vector3(wide + 2 * thick, .02f, thick + .02f), amberFrame, false);

            // The screen stands over the back wall on two posts.
            const float middle = 1.83f, back = (deep + thick) / 2;
            foreach (float side in new[] { -1.2f, 1.2f })
                Cube(at, "Post", new Vector3(side, 1.2f, back + .02f), new Vector3(.1f, 2.4f, .06f), steel, false);
            Cube(at, "Screen case", new Vector3(0, middle, back - .03f), new Vector3(2.9f, 1f, .08f), steel);
            var screen = Plate(at, "Screen", new Vector3(0, middle, back - .075f), 2.8f, 150, 50);
            Cube(at, "Sign", new Vector3(0, 2.51f, back - .03f), new Vector3(1.9f, .3f, .06f), paint, false);
            Plate(at, "Sign text", new Vector3(0, 2.51f, back - .065f), 1.8f, 122, 18, "ORE BAY");
            Lamp(at, new Vector3(-1.7f, 1.7f, 0));
            Lamp(at, new Vector3(1.7f, 1.7f, 0));

            Set(bay, "screen", screen);
            Save(root, "OreBay");
            AssetDatabase.SaveAssets();
            Debug.Log("ShopBuilder: ore bay done");
        }

        // Planks between steel posts, one solid box.
        private static void BayWall(Transform parent, string name, Vector3 position, float yaw, float length, float height, float thick)
        {
            var wall = Child(parent, name, position);
            wall.localRotation = Quaternion.Euler(0, yaw, 0);
            var box = wall.gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0, height / 2, 0);
            box.size = new Vector3(length, height, thick);
            const int planks = 4;
            float step = height / planks;
            for (int i = 0; i < planks; i++)
                Cube(wall, "Plank", new Vector3(0, step * (i + .5f), 0), new Vector3(length - .02f, step - .03f, thick * .6f), wood, false);
            int posts = Mathf.Max(2, Mathf.RoundToInt(length / 1.5f) + 1);
            for (int i = 0; i < posts; i++)
                Cube(wall, "Post", new Vector3((i / (posts - 1f) - .5f) * (length - thick), height / 2 + .02f, 0), new Vector3(thick, height + .04f, thick), steel, false);
        }
    }
}
