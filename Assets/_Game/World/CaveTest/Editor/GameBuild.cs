using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CaveTest.EditorTools
{
    /// Sklada zwykla gre na Windows, bez edytora: Szyb 09 > Build game. Wynik: Builds/Szyb09/Szyb09.exe (folder poza gitem).
    /// Wersja testowa, zeby dzialal zapis przyciec (FrameLog). Z wiersza polecen: -executeMethod CaveTest.EditorTools.GameBuild.Make
    public static class GameBuild
    {
        [MenuItem("Szyb 09/Build game")]
        public static void Make()
        {
            string scene = null; foreach (var g in AssetDatabase.FindAssets("CaveTest t:Scene")) { var p = AssetDatabase.GUIDToAssetPath(g); if (Path.GetFileName(p) == "CaveTest.unity") scene = p; }
            if (scene == null) { Debug.LogError("CaveTest: brak sceny CaveTest.unity"); if (Application.isBatchMode) EditorApplication.Exit(1); return; }
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { scene }, locationPathName = "Builds/Szyb09/Szyb09.exe", target = BuildTarget.StandaloneWindows64, targetGroup = BuildTargetGroup.Standalone, options = BuildOptions.Development });
            bool ok = r.summary.result == BuildResult.Succeeded; string s = "CaveTest: budowanie " + r.summary.result + ", bledy " + r.summary.totalErrors + ", " + r.summary.totalSize / 1048576 + " MB, " + r.summary.totalTime.TotalMinutes.ToString("0.0") + " min"; if (ok) Debug.Log(s); else Debug.LogError(s); if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
