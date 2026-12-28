using System.Linq;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MineYourBusiness.Monsters.EditorTools
{
    internal static class BroodSetup
    {
        public static void BuildCheck()
        {
            if (!Application.isBatchMode) throw new System.InvalidOperationException("Run the build check in batch mode.");
            // EditorOnly on the arena roots normally strips the entire test environment from a build.
            var scene = EditorSceneManager.OpenScene("Assets/_Game/Scenes/Test_Antek.unity");
            foreach (var root in scene.GetRootGameObjects())
                foreach (var part in root.GetComponentsInChildren<Transform>(true))
                    if (part.CompareTag("EditorOnly")) part.tag = "Untagged";
            string copy = AssetDatabase.GenerateUniqueAssetPath("Assets/_Game/Player/Fakes/BroodCheck.unity");
            if (!EditorSceneManager.SaveScene(scene, copy, true)) throw new System.Exception("Cannot save test copy.");
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { copy },
                    locationPathName = "Logs/BroodCheck/Check.exe",
                    target = BuildTarget.StandaloneWindows64,
                    extraScriptingDefines = new[] { "MYB_BROOD_TEST" }
                });
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new System.Exception("Brood test build failed.");
            }
            finally { AssetDatabase.DeleteAsset(copy); }
        }

        public static void Build()
        {
            const string path = "Assets/_Game/Monsters/Prefabs/SpiderColony.prefab";
            var root = new GameObject("SpiderColony");
            root.AddComponent<NetworkObject>();
            var colony = root.AddComponent<SpiderColony>();
            colony.broodShader = Shader.Find("Mine Your Business/Brood");
            if (!colony.broodShader) throw new System.Exception("Missing shader");
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            EditorUtility.SetDirty(prefab.GetComponent<NetworkObject>());
            AssetDatabase.SaveAssetIfDirty(prefab);
            var settings = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            GameObject[] Add(GameObject[] pool) => pool.Contains(prefab) ? pool : pool.Append(prefab).ToArray();
            settings.rustyVeinMonsters = Add(settings.rustyVeinMonsters);
            settings.fungalHollowMonsters = Add(settings.fungalHollowMonsters);
            settings.floodedShaftMonsters = Add(settings.floodedShaftMonsters);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
        }
    }
}
