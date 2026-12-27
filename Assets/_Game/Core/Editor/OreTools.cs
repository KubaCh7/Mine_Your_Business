using System.IO;
using UnityEditor;
using UnityEngine;

namespace MineYourBusiness.Core.EditorTools
{
    // Menu: Mine Your Business > Ores. Command line: -executeMethod
    // MineYourBusiness.Core.EditorTools.OreTools.BuildCatalog or .RunOreTest (add -smokeExit).
    public static class OreTools
    {
        private const string CatalogPath = "Assets/_Game/Core/Resources/OreCatalog.asset";

        [MenuItem("Mine Your Business/Ores/Create ore catalog")]
        public static void BuildCatalog()
        {
            // Prices are tuned in the asset, so an existing one is never overwritten.
            if (AssetDatabase.LoadAssetAtPath<OreCatalog>(CatalogPath))
            {
                Debug.Log("OreTools: catalog already exists");
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath));
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<OreCatalog>(), CatalogPath);
            AssetDatabase.SaveAssets();
            Debug.Log("OreTools: catalog created");
        }

        // Copies only the names from the defaults in OreCatalog.cs. Tuned prices and looks stay.
        [MenuItem("Mine Your Business/Ores/Update ore names")]
        public static void UpdateNames()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<OreCatalog>(CatalogPath);
            var defaults = ScriptableObject.CreateInstance<OreCatalog>();
            if (!catalog || catalog.types.Length != defaults.types.Length)
            {
                Debug.LogError("OreTools: no catalog, or it has other ores than the code");
                return;
            }
            for (int i = 0; i < catalog.types.Length; i++) catalog.types[i].name = defaults.types[i].name;
            Object.DestroyImmediate(defaults);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            Debug.Log("OreTools: names updated");
        }

        // Starts Test_Antek as a host. Player/Fakes/OreTest sees the flag file, runs its checks and
        // writes Logs/SmokeTest/ores.txt and pictures. "-oreParts Mine,Rocks" runs only those parts.
        [MenuItem("Mine Your Business/Ores/Run ore test")]
        public static void RunOreTest()
        {
            string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/SmokeTest");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "ores.flag"), Argument("-oreParts", "all"));
            SmokeTest.RunTestAntek();
        }

        // Films the pickaxe swing in the owner's view. Player/Fakes/SwingTest writes
        // Logs/SmokeTest/swing.txt and the frames in Logs/SwingTest/<name>, name from -swingName.
        [MenuItem("Mine Your Business/Player/Run pickaxe swing test")]
        public static void RunSwingTest()
        {
            string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/SmokeTest");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "swing.flag"), Argument("-swingName", "new"));
            SmokeTest.RunTestAntek();
        }

        private static string Argument(string name, string normal)
        {
            var arguments = System.Environment.GetCommandLineArgs();
            int index = System.Array.IndexOf(arguments, name);
            return index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : normal;
        }
    }
}
