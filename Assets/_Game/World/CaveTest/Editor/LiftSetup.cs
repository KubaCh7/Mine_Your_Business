using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CaveTest.EditorTools
{
    /// Raz po nowej wersji windy uruchamia jej test (LiftTest). Menu: Szyb 09 > Test lift.
    [InitializeOnLoad]
    public static class LiftSetup
    {
        const string Key = "CaveTest.lift.auto"; static double next;
        static LiftSetup() { EditorApplication.update += First; EditorApplication.playModeStateChanged += Changed; }
        static bool Done(string file, string version) { string p = Path.Combine(AutoTest.Dir, file); return File.Exists(p) && File.ReadAllText(p) == version; }
        static void First()
        {
            if (EditorApplication.timeSinceStartup < next || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return; next = EditorApplication.timeSinceStartup + 2; if (Done("lift_done.txt", LiftTest.Version) || SessionState.GetString(Key + ".tried", "") == LiftTest.Version) { EditorApplication.update -= First; return; }
            // test jaskin i test garderoby maja pierwszenstwo
            if (!Done("done.txt", AutoTest.Version) || !Done("miner_done.txt", MinerTest.Version) || EditorSceneManager.GetActiveScene().isDirty) return; EditorApplication.update -= First; SessionState.SetString(Key + ".tried", LiftTest.Version); Test();
        }
        [MenuItem("Szyb 09/Test lift")]
        public static void Test() { string scene = null; foreach (var g in AssetDatabase.FindAssets("CaveTest t:Scene")) { var p = AssetDatabase.GUIDToAssetPath(g); if (Path.GetFileName(p) == "CaveTest.unity") scene = p; } if (scene == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return; EditorSceneManager.OpenScene(scene); SessionState.SetBool(Key, true); EditorApplication.isPlaying = true; }
        static void Changed(PlayModeStateChange s) { if (s != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return; SessionState.SetBool(Key, false); new GameObject("Test windy").AddComponent<LiftTest>(); }
    }
}
