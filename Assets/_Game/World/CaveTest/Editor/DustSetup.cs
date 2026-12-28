using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CaveTest.EditorTools
{
    /// Uruchamia test pylu (DustTest). Tylko z menu: Szyb 09 > Test dust.
    [InitializeOnLoad]
    public static class DustSetup
    {
        const string Key = "CaveTest.dust.test";
        static DustSetup() { EditorApplication.playModeStateChanged += Changed; }
        [MenuItem("Szyb 09/Test dust")]
        public static void Test()
        {
            string scene = null; foreach (var g in AssetDatabase.FindAssets("CaveTest t:Scene")) { var p = AssetDatabase.GUIDToAssetPath(g); if (Path.GetFileName(p) == "CaveTest.unity") scene = p; }
            if (scene == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return; EditorSceneManager.OpenScene(scene); SessionState.SetBool(Key, true); EditorApplication.isPlaying = true;
        }
        static void Changed(PlayModeStateChange s) { if (s != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return; SessionState.SetBool(Key, false); new GameObject("Test pylu").AddComponent<DustTest>(); }
    }
}
