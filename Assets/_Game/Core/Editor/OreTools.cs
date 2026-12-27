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

        // Starts Test_Antek as a host. Player/Fakes/OreTest sees the flag file, runs its checks and
        // writes Logs/SmokeTest/ores.txt and two pictures.
        [MenuItem("Mine Your Business/Ores/Run ore test")]
        public static void RunOreTest()
        {
            string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/SmokeTest");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "ores.flag"), "");
            SmokeTest.RunTestAntek();
        }
    }
}
