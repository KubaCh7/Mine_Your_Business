using UnityEditor;
using UnityEditor.SceneManagement;

namespace CaveTest.EditorTools
{
    /// Runs the automatic test of what only Flooded Shaft has (FloodedTest.cs) without anybody at the computer:
    /// Unity.exe -batchmode -projectPath ... -flooded -executeMethod CaveTest.EditorTools.FloodedRun.Run     (no -quit, no -nographics)
    public static class FloodedRun
    {
        public static void Run() { EditorSceneManager.OpenScene("Assets/_Game/World/CaveTest/CaveTest.unity"); EditorApplication.EnterPlaymode(); }
    }
}
