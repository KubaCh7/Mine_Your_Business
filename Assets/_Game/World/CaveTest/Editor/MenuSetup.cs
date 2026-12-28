using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CaveTest.EditorTools
{
    /// Uruchamia test menu (MenuTest). Tylko z menu: Szyb 09 > Test menu.
    [InitializeOnLoad]
    public static class MenuSetup
    {
        const string Key = "CaveTest.menu.test";
        static MenuSetup() { EditorApplication.playModeStateChanged += Changed; }
        [MenuItem("Szyb 09/Test menu")]
        public static void Test()
        {
            string scene = null; foreach (var g in AssetDatabase.FindAssets("CaveTest t:Scene")) { var p = AssetDatabase.GUIDToAssetPath(g); if (Path.GetFileName(p) == "CaveTest.unity") scene = p; }
            if (scene == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return; EditorSceneManager.OpenScene(scene); SessionState.SetBool(Key, true); EditorApplication.isPlaying = true;
        }
        static void Changed(PlayModeStateChange s) { if (s != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return; SessionState.SetBool(Key, false); new GameObject("Test menu").AddComponent<MenuTest>(); }
    }
}
