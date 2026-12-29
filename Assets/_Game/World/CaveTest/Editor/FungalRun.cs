using UnityEditor;
using UnityEditor.SceneManagement;

namespace CaveTest.EditorTools
{
    /// Runs the automatic test of what only Fungal Hollow has (FungalTest.cs) without anybody at the computer:
    /// Unity.exe -batchmode -projectPath ... -fungal -executeMethod CaveTest.EditorTools.FungalRun.Run     (no -quit, no -nographics)
    public static class FungalRun
    {
        public static void Run() { EditorSceneManager.OpenScene("Assets/_Game/World/CaveTest/CaveTest.unity"); EditorApplication.EnterPlaymode(); }
    }
}
