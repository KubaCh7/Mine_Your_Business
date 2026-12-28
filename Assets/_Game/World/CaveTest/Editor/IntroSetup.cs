using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CaveTest.EditorTools
{
    /// Test intro (IntroTest). Rusza tylko z menu: Szyb 09 > Test intro.
    [InitializeOnLoad]
    public static class IntroSetup
    {
        const string Key = "CaveTest.intro.auto";
        static IntroSetup() { EditorApplication.playModeStateChanged += Changed; }
        [MenuItem("Szyb 09/Test intro")]
        public static void Test() { string scene = null; foreach (var g in AssetDatabase.FindAssets("CaveTest t:Scene")) { var p = AssetDatabase.GUIDToAssetPath(g); if (Path.GetFileName(p) == "CaveTest.unity") scene = p; } if (scene == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return; EditorSceneManager.OpenScene(scene); SessionState.SetBool(Key, true); EditorApplication.isPlaying = true; }
        static void Changed(PlayModeStateChange s) { if (s != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return; SessionState.SetBool(Key, false); new GameObject("Test intro").AddComponent<IntroTest>(); }
    }
}
