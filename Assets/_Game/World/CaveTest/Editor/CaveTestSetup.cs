using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CaveTest.EditorTools
{
    /// Tworzy scene testowa i raz po kazdej nowej wersji robi automatyczny test. Menu: Szyb 09.
    [InitializeOnLoad]
    public static class CaveTestSetup
    {
        const string Key = "CaveTest.auto"; static bool stopping;
        /// Scena lezy obok folderu Editor, w ktorym jest ten plik, wiec caly folder CaveTest mozna przenosic
        static string Scene { get { foreach (var g in AssetDatabase.FindAssets("CaveTestSetup")) { string p = AssetDatabase.GUIDToAssetPath(g); if (p.EndsWith("/Editor/CaveTestSetup.cs")) return p.Substring(0, p.Length - "Editor/CaveTestSetup.cs".Length) + "CaveTest.unity"; } return "Assets/CaveTest.unity"; } }
        static CaveTestSetup()
        {
            EditorApplication.playModeStateChanged += Changed; EditorApplication.update += First; Note("zaladowane");
            // skrypty zmienily sie w trakcie gry: stan gry przepadl, wiec wychodzimy z Play
            if (EditorApplication.isPlayingOrWillChangePlaymode && !SessionState.GetBool(Key + ".enter", false)) { stopping = true; EditorApplication.update += Halt; }
        }
        static void Halt() { EditorApplication.update -= Halt; Note("zatrzymuje Play po zmianie skryptow"); EditorApplication.isPlaying = false; }
        static void First()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { if (!stopping) EditorApplication.update -= First; return; }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return; EditorApplication.update -= First; stopping = false;
            string done = Path.Combine(AutoTest.Dir, "done.txt"); // na komputerze, na ktorym test nigdy nie byl uruchamiany, nic nie wlacza sie samo; pierwszy raz: menu Szyb 09 > Run automatic test
            if (!File.Exists(done) || File.ReadAllText(done) == AutoTest.Version) return; if (SessionState.GetString(Key + ".tried", "") == AutoTest.Version) return; SessionState.SetString(Key + ".tried", AutoTest.Version);
            if (EditorSceneManager.GetActiveScene().isDirty) { Note("scena niezapisana"); Debug.Log("CaveTest: masz niezapisana scene. Otworz test z menu Szyb 09 > Cave test."); return; }
            Note("start testu"); Open(); SessionState.SetBool(Key, true); EditorApplication.isPlaying = true;
        }
        static void Note(string t) { Directory.CreateDirectory(AutoTest.Dir); File.AppendAllText(Path.Combine(AutoTest.Dir, "setup.txt"), System.DateTime.Now.ToString("HH:mm:ss ") + t + "\n"); }
        static void Changed(PlayModeStateChange s)
        {
            Note(s.ToString()); if (s == PlayModeStateChange.ExitingEditMode) SessionState.SetBool(Key + ".enter", true); if (s != PlayModeStateChange.EnteredPlayMode) return; SessionState.SetBool(Key + ".enter", false);
            if (SessionState.GetBool(Key, false)) { SessionState.SetBool(Key, false); new GameObject("Auto test").AddComponent<AutoTest>(); }
        }
        [MenuItem("Szyb 09/Cave test (open scene)")]
        public static void Menu() { if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) Open(); }
        [MenuItem("Szyb 09/Run automatic test")]
        public static void Auto() { if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return; Open(); SessionState.SetBool(Key, true); EditorApplication.isPlaying = true; }
        static void Open()
        {
            string scene = Scene; if (File.Exists(scene)) { EditorSceneManager.OpenScene(scene); return; }
            var s = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); new GameObject("CAVE TEST (press Play)").AddComponent<Game>(); EditorSceneManager.SaveScene(s, scene);
        }
    }
}
