using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CaveTest.EditorTools
{
    /// Uruchamia pomiar szybkosci (GfxTest). Tylko z menu: Szyb 09 > Test graphics.
    [InitializeOnLoad]
    public static class GfxSetup
    {
        const string Key = "CaveTest.gfx.test";
        static GfxSetup() { EditorApplication.playModeStateChanged += Changed; }
        [MenuItem("Szyb 09/Test graphics")]
        public static void Test()
        {
            string scene = null; foreach (var g in AssetDatabase.FindAssets("CaveTest t:Scene")) { var p = AssetDatabase.GUIDToAssetPath(g); if (Path.GetFileName(p) == "CaveTest.unity") scene = p; }
            if (scene == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return; EditorSceneManager.OpenScene(scene); SessionState.SetBool(Key, true); EditorApplication.isPlaying = true;
        }
        static void Changed(PlayModeStateChange s) { if (s != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return; SessionState.SetBool(Key, false); new GameObject("Test grafiki").AddComponent<GfxTest>(); }
    }
}
