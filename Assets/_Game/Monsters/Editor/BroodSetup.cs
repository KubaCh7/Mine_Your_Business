using System.Linq;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MineYourBusiness.Monsters.EditorTools
{
    internal sealed class BroodImport : AssetPostprocessor
    {
        private void OnPreprocessModel()
        {
            if (assetPath != BroodSetup.Model) return;
            var model = (ModelImporter)assetImporter;
            model.bakeAxisConversion = true;
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.importAnimation = false;
        }
    }

    internal static class BroodSetup
    {
        public const string Model = "Assets/_Game/Monsters/Prefabs/Brood.fbx";
        private const string Path = "Assets/_Game/Monsters/Prefabs/SpiderColony.prefab";

        private static void Bind(SpiderColony colony)
        {
            var parts = AssetDatabase.LoadAssetAtPath<GameObject>(Model).GetComponentsInChildren<MeshFilter>()
                .ToDictionary(f => f.name, f => f.sharedMesh);
            colony.hollow = parts["WidowHollow"];
            colony.distant = parts["WeaverFar"];
            colony.stride = Enumerable.Range(0,6).Select(i => parts["Weaver" + i]).ToArray();
            Debug.Log($"BROOD hollow={colony.hollow.bounds} spider={colony.stride[0].bounds}");
            if (colony.hollow.bounds.size.x < 1.8f || colony.hollow.bounds.size.y > .7f ||
                colony.stride[0].bounds.size.z < .22f || colony.stride[0].bounds.size.y > .2f)
                throw new System.Exception("Unexpected FBX axes or units");
        }

        public static void RefreshModels()
        {
            using (var edit = new PrefabUtility.EditPrefabContentsScope(Path))
                Bind(edit.prefabContentsRoot.GetComponent<SpiderColony>());
            var settings = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            settings.pullSeconds = 2.4f;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
        }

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
            if (AssetDatabase.LoadAssetAtPath<GameObject>(Path)) { RefreshModels(); return; }
            var root = new GameObject("SpiderColony");
            root.AddComponent<NetworkObject>();
            var colony = root.AddComponent<SpiderColony>();
            colony.broodShader = Shader.Find("Mine Your Business/Brood");
            if (!colony.broodShader) throw new System.Exception("Missing shader");
            Bind(colony);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Path);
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
