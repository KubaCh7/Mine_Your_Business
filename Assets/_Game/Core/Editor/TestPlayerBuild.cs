using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MineYourBusiness.Core.EditorTools
{
    // Builds a Windows development player of scene Main for testing with two game windows on one computer.
    // The scene list is passed here, so the project's build settings stay as they are.
    // Output: a folder next to the project folder, or the folder given with -buildOut. It is never inside the repo.
    // Menu: Mine Your Business > Build test player. Command line:
    // -executeMethod MineYourBusiness.Core.EditorTools.TestPlayerBuild.Build [-buildOut <folder>] [-buildRelease] [-buildProduct <name>]
    // A development player listens for the Unity profiler, so Windows asks about the firewall the first time a new
    // build folder is started. -buildRelease builds a plain player that does not: automated runs then need nobody
    // at the computer, as long as they host on 127.0.0.1 only (NetSmoke does).
    // -buildProduct "Mine Your Business Test" gives this one build its own name, and with it its own settings and log:
    // the registry key and the log folder follow the name. So test runs leave the settings of the player alone.
    // The project keeps its name. Never use it for a release.
    public static class TestPlayerBuild
    {
        private const string ExeName = "MineYourBusiness.exe";
        private static readonly string[] Scenes = { "Assets/_Game/Scenes/Main.unity" };

        [MenuItem("Mine Your Business/Build test player (Windows)")]
        public static void Build()
        {
            string project = Path.GetDirectoryName(Application.dataPath);
            string folder = Arg("-buildOut") ?? Path.Combine(Path.GetDirectoryName(project), "MYB_builds", "test");
            folder = Path.GetFullPath(folder);
            if (folder.StartsWith(Path.GetFullPath(project), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The build folder must be outside the project folder: " + folder);

            string name = PlayerSettings.productName, other = Arg("-buildProduct");
            BuildReport report;
            try
            {
                if (!string.IsNullOrWhiteSpace(other)) PlayerSettings.productName = other;
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = Scenes,
                    locationPathName = Path.Combine(folder, ExeName),
                    targetGroup = BuildTargetGroup.Standalone,
                    target = BuildTarget.StandaloneWindows64,
                    options = Array.IndexOf(Environment.GetCommandLineArgs(), "-buildRelease") >= 0 ? BuildOptions.None : BuildOptions.Development
                });
            }
            finally { PlayerSettings.productName = name; }
            var summary = report.summary;
            string line = "Build test player: " + summary.result + (string.IsNullOrWhiteSpace(other) ? "" : " as " + other) + ", errors " + summary.totalErrors + ", size " +
                          (summary.totalSize / (1024 * 1024)) + " MB, folder " + folder;
            if (summary.result == BuildResult.Succeeded)
            {
                // For testing with two windows: every start of this file opens one 1280 x 720 window instead of full screen.
                const string window = "\" -screen-fullscreen 0 -screen-width 1280 -screen-height 720";
                File.WriteAllText(Path.Combine(folder, "start-okno.cmd"),
                    "@echo off\r\nstart \"\" \"%~dp0" + ExeName + window + "\r\n");
                // The same window with a shift of three minutes instead of fifteen, enough to dig an ore out and carry it home.
                // Only the instance that hosts uses the number.
                File.WriteAllText(Path.Combine(folder, "start-okno-krotka-zmiana.cmd"),
                    "@echo off\r\nstart \"\" \"%~dp0" + ExeName + window + " -shift 180\r\n");
                Debug.Log(line);
                return;
            }
            Debug.LogError(line);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }

        private static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, name);
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        }
    }
}
