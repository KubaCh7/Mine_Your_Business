using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CaveTest.EditorTools
{
    /// Uruchamia pomiar szybkosci (GfxTest) i szukanie przyciec (StutterTest). Tylko z menu: Szyb 09 > Test graphics, Test stutter.
    [InitializeOnLoad]
    public static class GfxSetup
    {
        const string Key = "CaveTest.gfx.test";
        static GfxSetup() { EditorApplication.playModeStateChanged += Changed; }
        [MenuItem("Szyb 09/Test graphics")]
        public static void Test() { Run(Key); }
        [MenuItem("Szyb 09/Test stutter")]
        public static void Stutter() { Run(Key + ".stutter"); }
        static void Run(string key)
        {
            string scene = null; foreach (var g in AssetDatabase.FindAssets("CaveTest t:Scene")) { var p = AssetDatabase.GUIDToAssetPath(g); if (Path.GetFileName(p) == "CaveTest.unity") scene = p; }
            if (scene == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return; EditorSceneManager.OpenScene(scene); SessionState.SetBool(key, true); EditorApplication.isPlaying = true;
        }
        static void Changed(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return; if (SessionState.GetBool(Key, false)) { SessionState.SetBool(Key, false); new GameObject("Test grafiki").AddComponent<GfxTest>(); }
            if (SessionState.GetBool(Key + ".stutter", false)) { SessionState.SetBool(Key + ".stutter", false); new GameObject("Test przyciec").AddComponent<StutterTest>(); }
        }
    }
}
