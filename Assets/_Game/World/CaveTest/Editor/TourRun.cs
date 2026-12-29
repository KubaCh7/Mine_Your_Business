using UnityEditor;
using UnityEditor.SceneManagement;

namespace CaveTest.EditorTools
{
    /// Runs the tour of the planned caves (CaveTour.cs) without anybody at the computer:
    /// Unity.exe -batchmode -projectPath ... -tour -executeMethod CaveTest.EditorTools.TourRun.Run     (no -quit, no -nographics)
    public static class TourRun
    {
        public static void Run() { EditorSceneManager.OpenScene("Assets/_Game/World/CaveTest/CaveTest.unity"); EditorApplication.EnterPlaymode(); }
    }
}
