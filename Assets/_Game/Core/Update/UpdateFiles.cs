using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace MineYourBusiness.Core
{
    // The work on files behind the UPDATE button. No Unity in here, so it can be tried outside the game.
    //
    // Everything happens in the folder "_update" inside the game's own folder, so the swap only renames things on one drive:
    //   game.zip   the download          new\   the unpacked new version
    //   swap.cmd   renames, see Script   old\   the version it replaces
    //   busy       held open by the game that is updating
    //   result.txt "ok" or "failed", written by swap.cmd
    // Only what the zip holds at its top is replaced. Any other file next to the game stays, and so do saves and
    // settings, which Windows keeps elsewhere.
    public static class UpdateFiles
    {
        public const string Folder = "_update", Exe = "MineYourBusiness.exe", Data = "MineYourBusiness_Data";
        private const string Result = "result.txt", Swap = "swap.cmd";

        // For a problem the player can read about on the button's help.
        public sealed class Problem : Exception { public Problem(string say) : base(say) { } }

        // "v0.10" is 0.10 and newer than "v0.9". Anything else, like "test-2026-12-30", is no version.
        public static bool TryVersion(string tag, out Version version)
        {
            version = null;
            if (string.IsNullOrEmpty(tag)) return false;
            return Version.TryParse(tag[0] == 'v' ? tag.Substring(1) : tag, out version);
        }

        public static bool Newer(string tag, string mine) =>
            TryVersion(tag, out var there) && TryVersion(mine, out var here) && there > here;

        public static string Sum(string file)
        {
            using var sha = SHA256.Create();
            using var stream = File.OpenRead(file);
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        // An empty work folder. The stream marks it as in use: keep it open until the game quits.
        public static FileStream Begin(string game)
        {
            string work = Path.Combine(game, Folder);
            if (!Clean(game, out _)) throw new Problem("Another window of the game is updating, or an old update got stuck.");
            Directory.CreateDirectory(work);
            return new FileStream(Path.Combine(work, "busy"), FileMode.Create, FileAccess.Write, FileShare.None);
        }

        // Removes what an earlier update left. ok: that update went through, false: it was undone, null: there was none.
        // Returns false and touches nothing when the folder is in use or still holds the only copy of the old game.
        public static bool Clean(string game, out bool? ok)
        {
            ok = null;
            string work = Path.Combine(game, Folder);
            if (!Directory.Exists(work)) return true;
            string busy = Path.Combine(work, "busy"), swap = Path.Combine(work, Swap), result = Path.Combine(work, Result), old = Path.Combine(work, "old");
            try
            {
                if (File.Exists(busy)) using (new FileStream(busy, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            }
            catch (IOException) { return false; }
            bool swapping = File.Exists(swap);
            if (File.Exists(result)) ok = File.ReadAllText(result).Trim() == "ok";
            else if (swapping && DateTime.UtcNow - File.GetLastWriteTimeUtc(swap) < TimeSpan.FromMinutes(3)) return false;
            if (ok != true && Directory.Exists(old) && Directory.GetFileSystemEntries(old).Length > 0) return false;
            Directory.Delete(work, true);
            return true;
        }

        // Checks the download and unpacks it. Returns the names at the top of the new version, the data folder first.
        public static List<string> Unpack(string game, long size, string sum, Action<float> progress)
        {
            string work = Path.Combine(game, Folder), zip = Path.Combine(work, "game.zip"), fresh = Path.Combine(work, "new");
            if (new FileInfo(zip).Length != size || !string.Equals(Sum(zip), sum, StringComparison.OrdinalIgnoreCase))
                throw new Problem("The download arrived damaged.");
            if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
            string root = Path.GetFullPath(fresh) + Path.DirectorySeparatorChar;
            var tops = new List<string>();
            using (var archive = ZipFile.OpenRead(zip))
            {
                string inside = null;
                long all = 0, done = 0;
                foreach (var entry in archive.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/');
                    if (name == Exe || name.EndsWith("/" + Exe, StringComparison.Ordinal)) inside = name.Substring(0, name.Length - Exe.Length);
                    all += entry.Length;
                }
                if (inside == null) throw new Problem("The download holds no game.");
                foreach (var entry in archive.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/');
                    if (!name.StartsWith(inside, StringComparison.Ordinal) || name.EndsWith("/", StringComparison.Ordinal)) continue;
                    name = name.Substring(inside.Length);
                    string to = Path.GetFullPath(Path.Combine(fresh, name));
                    if (!to.StartsWith(root, StringComparison.Ordinal)) throw new Problem("The download holds a file with a bad name.");
                    string top = name.Split('/')[0];
                    if (!tops.Contains(top))
                    {
                        if (!Plain(top)) throw new Problem("The download holds a file with a bad name.");
                        tops.Add(top);
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    entry.ExtractToFile(to, true);
                    done += entry.Length;
                    progress?.Invoke(all > 0 ? (float)done / all : 1f);
                }
            }
            foreach (string must in new[] { Exe, "UnityPlayer.dll", Data + "/globalgamemanagers" })
                if (!File.Exists(Path.Combine(fresh, must))) throw new Problem("A file of the new version is missing. An antivirus may have taken it.");
            File.Delete(zip);
            // A running game keeps files in its data folder open, so this rename fails until the game is really gone.
            tops.Remove(Data);
            tops.Insert(0, Data);
            return tops;
        }

        // The names go into a script, so only letters, digits and a few signs.
        private static bool Plain(string name)
        {
            foreach (char c in name)
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_' || c == '-' || c == '.')) return false;
            return name.Length > 0 && name[0] != '.' && !name.Equals(Folder, StringComparison.OrdinalIgnoreCase);
        }

        // Writes swap.cmd. Start it with the work folder as its current folder: it holds no path, so letters like the
        // Polish ones in a user name cannot break it.
        public static void WriteSwap(string game, List<string> tops, string arguments = "", int tries = 30)
        {
            string work = Path.Combine(game, Folder);
            Directory.CreateDirectory(Path.Combine(work, "old"));
            File.WriteAllText(Path.Combine(work, Swap), Script(tops, arguments, tries), new UTF8Encoding(false));
        }

        // Moves each old thing to old\ and each new one into its place, about one try a second until all is done.
        // When that does not work out, everything goes back. Then the game starts again, whichever version it is now.
        private static string Script(List<string> tops, string arguments, int tries)
        {
            var s = new StringBuilder();
            void Line(string line) => s.Append(line).Append("\r\n");
            void Each(string label) { foreach (string top in tops) Line("call :" + label + " " + top); }
            Line("@echo off");
            Line("setlocal DisableDelayedExpansion");
            Line("set tries=0");
            Line(":try");
            Line("set bad=");
            Each("swap");
            Line("if not defined bad goto ok");
            Line("set /a tries+=1");
            Line("if %tries% geq " + tries + " goto undo");
            Line("ping -n 2 127.0.0.1 >nul");
            Line("goto try");
            Line(":ok");
            Line("> result.txt echo ok");
            Line("goto run");
            Line(":undo");
            Line("set tries=0");
            Line(":undoagain");
            Line("set bad=");
            Each("back");
            Line("if not defined bad goto undone");
            Line("set /a tries+=1");
            Line("if %tries% geq " + tries + " goto undone");
            Line("ping -n 2 127.0.0.1 >nul");
            Line("goto undoagain");
            Line(":undone");
            Line("> result.txt echo failed");
            Line(":run");
            Line("cd ..");
            Line("start \"\" \".\\" + Exe + "\"" + (string.IsNullOrEmpty(arguments) ? "" : " " + arguments.Replace("%", "%%")));
            Line("exit");
            // One thing at a time, and nothing more after the first that does not move. What is done already is skipped.
            Line(":swap");
            Line("if defined bad exit /b");
            Line("if not exist \"new\\%~1\" exit /b");
            Line("if not exist \"..\\%~1\" goto put");
            Line("move \"..\\%~1\" \"old\\%~1\" >nul 2>&1");
            Line("if exist \"..\\%~1\" set bad=1");
            Line("if defined bad exit /b");
            Line(":put");
            Line("move \"new\\%~1\" \"..\\%~1\" >nul 2>&1");
            Line("if exist \"new\\%~1\" set bad=1");
            Line("exit /b");
            Line(":back");
            Line("if exist \"new\\%~1\" goto old");
            Line("move \"..\\%~1\" \"new\\%~1\" >nul 2>&1");
            Line("if exist \"..\\%~1\" set bad=1");
            Line(":old");
            Line("if not exist \"old\\%~1\" exit /b");
            Line("if exist \"..\\%~1\" exit /b");
            Line("move \"old\\%~1\" \"..\\%~1\" >nul 2>&1");
            Line("if exist \"old\\%~1\" set bad=1");
            Line("exit /b");
            return s.ToString();
        }
    }
}
