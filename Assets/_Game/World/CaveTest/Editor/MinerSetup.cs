using System.IO;
using System.Linq;
using MineYourBusiness.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CaveTest.EditorTools
{
    /// Sklada prefab Miner z pliku MinerCharacter.fbx (model + ubrania + animacje) i raz po nowej wersji sprawdza garderobe.
    [InitializeOnLoad]
    public static class MinerSetup
    {
        const string Key = "CaveTest.miner.auto";
        static MinerSetup() { EditorApplication.update += First; EditorApplication.playModeStateChanged += Changed; }
        static string Find(string file) { return AssetDatabase.FindAssets(Path.GetFileNameWithoutExtension(file)).Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p => Path.GetFileName(p) == file); }

        [MenuItem("Szyb 09/Build miner prefab")]
        public static void Build()
        {
            string fbx = Find("MinerCharacter.fbx"), shader = Find("Miner.shader"); var model = fbx == null ? null : AssetDatabase.LoadAssetAtPath<GameObject>(fbx); if (!model || shader == null) { Debug.LogError("CaveTest: brak MinerCharacter.fbx albo Miner.shader"); return; }
            // osobna scena, zeby nie ruszac tej, ktora jest otwarta
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var o = (GameObject)PrefabUtility.InstantiatePrefab(model, scene); o.name = "Miner"; o.AddComponent<CharacterCustomizer>(); var m = o.AddComponent<MinerModel>(); m.clips = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToArray();
                PrefabUtility.SaveAsPrefabAsset(o, Prefab(shader)); Debug.Log("CaveTest: prefab gornika gotowy, animacje " + m.clips.Length);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
        static string Prefab(string shader) { return Path.GetDirectoryName(shader).Replace('\\', '/') + "/Miner.prefab"; }
        static bool Missing() { string s = Find("Miner.shader"); if (s == null) return false; var p = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab(s)); var m = p ? p.GetComponent<MinerModel>() : null; return !m || m.clips == null || m.clips.Length == 0 || m.clips.Any(c => !c); }

        static void First()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return; EditorApplication.update -= First; if (Missing()) Build();
            string done = Path.Combine(AutoTest.Dir, "miner_done.txt"); if (Missing() || File.Exists(done) && File.ReadAllText(done) == MinerTest.Version || SessionState.GetString(Key + ".tried", "") == MinerTest.Version) return;
            // duzy test ma pierwszenstwo, oba naraz przeszkadzalyby sobie
            string main = Path.Combine(AutoTest.Dir, "done.txt"); if (!File.Exists(main) || File.ReadAllText(main) != AutoTest.Version || EditorSceneManager.GetActiveScene().isDirty) return;
            SessionState.SetString(Key + ".tried", MinerTest.Version); Test();
        }
        [MenuItem("Szyb 09/Test wardrobe")]
        public static void Test()
        {
            string scene = Find("CaveTest.unity"); if (scene == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return; EditorSceneManager.OpenScene(scene); SessionState.SetBool(Key, true); EditorApplication.isPlaying = true;
        }
        static void Changed(PlayModeStateChange s) { if (s != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return; SessionState.SetBool(Key, false); new GameObject("Test garderoby").AddComponent<MinerTest>(); }
    }
}
