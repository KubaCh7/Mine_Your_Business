using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace MineYourBusiness.Core
{
    // The Mac side of the UPDATE button. Like UpdateFiles no Unity in here, so it can be tried outside the game.
    //
    // On a Mac the whole game is one folder, "Mine Your Business.app". The work folder "_update" stands next to it and holds
    // the same things as on Windows, only the script is for sh. The game is unpacked with ditto, which keeps the right to
    // run and the signature. Files the game downloads by itself carry no quarantine mark, so macOS does not ask again.
    public static class MacUpdate
    {
        public const string App = "Mine Your Business.app";
        // UpdateFiles.Clean looks for this name to see that a swap is under way.
        private const string Swap = "swap.cmd";

        // The .app around the data folder ("...app/Contents").
        public static string AppOf(string data) => Path.GetDirectoryName(Path.GetFullPath(data).TrimEnd('/'));

        // A renamed game, or one started straight from the downloads: macOS runs that one from a hidden read-only copy.
        public static bool Fixed(string app) => Path.GetFileName(app) != App || app.IndexOf("/AppTranslocation/", StringComparison.Ordinal) >= 0;

        // Checks the download and unpacks it. Returns the names at the top of the new version.
        public static List<string> Unpack(string game, long size, string sum, Action<float> progress)
        {
            string work = Path.Combine(game, UpdateFiles.Folder), zip = Path.Combine(work, "game.zip"), fresh = Path.Combine(work, "new");
            if (new FileInfo(zip).Length != size || !string.Equals(UpdateFiles.Sum(zip), sum, StringComparison.OrdinalIgnoreCase))
                throw new UpdateFiles.Problem("The download arrived damaged.");
            progress?.Invoke(.3f);
            if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
            Directory.CreateDirectory(fresh);
            if (Run("/usr/bin/ditto", "-x -k game.zip new", work) != 0) throw new UpdateFiles.Problem("The download could not be unpacked. Is the disk full?");
            progress?.Invoke(.8f);
            string app = Path.Combine(fresh, App);
            if (!Directory.Exists(Path.Combine(app, "Contents", "MacOS")) || !File.Exists(Path.Combine(app, "Contents", "Info.plist")))
                throw new UpdateFiles.Problem("The download holds no game.");
            // A Mac does not start a game with a broken signature, so it must not replace one that works.
            if (Run("/usr/bin/codesign", "--verify --deep \"new/" + App + "\"", work) != 0) throw new UpdateFiles.Problem("The download arrived damaged.");
            File.Delete(zip);
            progress?.Invoke(1f);
            return new List<string> { App };
        }

        // Writes the script and starts it. It waits until the game with this process id is gone.
        public static void StartSwap(string game, int id, string arguments)
        {
            string work = Path.Combine(game, UpdateFiles.Folder);
            Directory.CreateDirectory(Path.Combine(work, "old"));
            File.WriteAllText(Path.Combine(work, Swap), Script(id, arguments), new UTF8Encoding(false));
            // In the background of a shell that ends at once, so the script does not end with the game.
            using (Process.Start(new ProcessStartInfo("/bin/sh", "-c \"nohup /bin/sh ./" + Swap + " >/dev/null 2>&1 &\"")
                { WorkingDirectory = work, UseShellExecute = false })) { }
        }

        // Runs inside the work folder and holds no path, as on Windows.
        private static string Script(int id, string arguments)
        {
            var s = new StringBuilder();
            void Line(string line) => s.Append(line).Append('\n');
            Line("app='" + App + "'");
            Line("tries=0");
            Line("while kill -0 " + id + " 2>/dev/null && [ $tries -lt 60 ]; do sleep 1; tries=$((tries+1)); done");
            Line("said=failed");
            Line("if ! kill -0 " + id + " 2>/dev/null && mv \"../$app\" \"old/$app\"; then");
            Line("  if mv \"new/$app\" \"../$app\"; then said=ok; else mv \"old/$app\" \"../$app\"; fi");
            Line("fi");
            Line("echo $said > result.txt");
            Line("cd ..");
            Line("open -n \"./$app\"" + (string.IsNullOrEmpty(arguments) ? "" : " --args " + arguments));
            return s.ToString();
        }

        private static int Run(string program, string arguments, string folder)
        {
            using var process = Process.Start(new ProcessStartInfo(program, arguments) { WorkingDirectory = folder, UseShellExecute = false });
            process.WaitForExit();
            return process.ExitCode;
        }
    }
}
