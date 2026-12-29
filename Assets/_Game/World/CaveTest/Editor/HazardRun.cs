using UnityEditor;
using UnityEditor.SceneManagement;

namespace CaveTest.EditorTools
{
    /// Runs the automatic test of the cave events (HazardTest.cs) without anybody at the computer:
    /// Unity.exe -batchmode -projectPath ... -hazards -executeMethod CaveTest.EditorTools.HazardRun.Run     (no -quit, no -nographics)
    public static class HazardRun
    {
        public static void Run() { EditorSceneManager.OpenScene("Assets/_Game/World/CaveTest/CaveTest.unity"); EditorApplication.EnterPlaymode(); }
    }
}
