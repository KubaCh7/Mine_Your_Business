using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using MineYourBusiness.Core;

namespace MineYourBusiness.Installer
{
    // Puts the game where Windows looks for programs, for this user only, so no administrator is needed.
    // The files are fetched and checked the same way as by the UPDATE button (UpdateFiles), which goes on working in this folder.
    internal static class Install
    {
        public const string Name = "Mine Your Business";
        private const string Remover = "Uninstall.exe", Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MineYourBusiness";
        private const string Repo = "KubaCh7/Mine_Your_Business", Asset = "MineYourBusiness-win64.zip";

        public static string Home => Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "Programs", Name);
        public static string Game => Path.Combine(Home, UpdateFiles.Exe);
        public static string Menu => Path.Combine(Folder(Environment.SpecialFolder.Programs), Name + ".lnk");
        public static string Desktop => Path.Combine(Folder(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk");

        private static string Folder(Environment.SpecialFolder folder)
        {
            string path = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.Create);
            if (string.IsNullOrEmpty(path)) throw new UpdateFiles.Problem("Windows did not say where the " + folder + " folder is.");
            return path;
        }

        // Everything, from the question to GitHub to the shortcuts. say: what is going on, and how much of it is done.
        public static void Run(bool desktop, Action<string, float> say, CancellationToken stop)
        {
            say("Looking for the newest version", 0f);
            NotRunning();
            Directory.CreateDirectory(Home);
            var found = Newest();
            long room = new DriveInfo(Path.GetPathRoot(Home)).AvailableFreeSpace;
            if (room < found.size * 5) throw new UpdateFiles.Problem("Not enough room on the disk. The game needs " + (found.size * 5 >> 20) + " MB free while it installs.");
            string work = Path.Combine(Home, UpdateFiles.Folder);
            FileStream busy;
            try { busy = UpdateFiles.Begin(Home); }
            catch (UpdateFiles.Problem) { throw new UpdateFiles.Problem("The game is updating itself. If it got stuck, remove it in Windows settings and install it again."); }
            try
            {
                Download(found, Path.Combine(work, "game.zip"), say, stop);
                var tops = UpdateFiles.Unpack(Home, found.size, found.sum, k => { stop.ThrowIfCancellationRequested(); say("Unpacking", k); });
                NotRunning();
                say("Putting everything in place", 1f);
                Swap(work, tops);
            }
            finally
            {
                busy.Dispose();
                try { Directory.Delete(work, true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            }
            Register(desktop);
        }

        private struct Found { public string version, url, sum; public long size; }

        private static Found Newest()
        {
            Dictionary<string, object> release;
            try
            {
                using var answer = Ask("https://api.github.com/repos/" + Repo + "/releases/latest").GetResponse();
                using var reader = new StreamReader(answer.GetResponseStream());
                release = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
            }
            catch (WebException e) when (e.Response is HttpWebResponse busy && ((int)busy.StatusCode == 403 || (int)busy.StatusCode == 429))
            {
                throw new UpdateFiles.Problem("GitHub gets too many questions from your network. Try again in an hour.");
            }
            string tag = release["tag_name"] as string;
            foreach (Dictionary<string, object> file in (System.Collections.IEnumerable)release["assets"])
            {
                if (file["name"] as string != Asset) continue;
                string digest = file["digest"] as string ?? "", url = file["browser_download_url"] as string;
                if (digest.StartsWith("sha256:", StringComparison.Ordinal) && url == "https://github.com/" + Repo + "/releases/download/" + tag + "/" + Asset)
                    return new Found { version = tag.TrimStart('v'), url = url, sum = digest.Substring(7), size = Convert.ToInt64(file["size"]) };
            }
            throw new UpdateFiles.Problem("The newest version is not ready yet. Try again in a few minutes.");
        }

        private static HttpWebRequest Ask(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "MineYourBusiness-Setup";
            request.Timeout = request.ReadWriteTimeout = 30000;
            return request;
        }

        private static void Download(Found found, string to, Action<string, float> say, CancellationToken stop)
        {
            using var answer = Ask(found.url).GetResponse();
            using var from = answer.GetResponseStream();
            using var file = File.Create(to);
            var part = new byte[1 << 16];
            long done = 0;
            for (int n; (n = from.Read(part, 0, part.Length)) > 0;)
            {
                stop.ThrowIfCancellationRequested();
                file.Write(part, 0, n);
                done += n;
                say("Downloading version " + found.version + ", " + (done >> 20) + " of " + (found.size >> 20) + " MB", Math.Min(1f, (float)done / found.size));
            }
        }

        // The old things go to old\ and the new ones take their places. When one does not move, all goes back.
        private static void Swap(string work, List<string> tops)
        {
            string old = Path.Combine(work, "old"), fresh = Path.Combine(work, "new");
            Directory.CreateDirectory(old);
            var undo = new Stack<Action>();
            try
            {
                foreach (string top in tops)
                {
                    string here = Path.Combine(Home, top), away = Path.Combine(old, top), next = Path.Combine(fresh, top);
                    if (File.Exists(here) || Directory.Exists(here)) { Move(here, away); undo.Push(() => Move(away, here)); }
                    Move(next, here);
                    undo.Push(() => Move(here, next));
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                while (undo.Count > 0) undo.Pop()();
                throw new UpdateFiles.Problem("Some files of the game are in use. Close the game and try again.");
            }
        }

        // An antivirus likes to hold fresh files for a moment.
        private static void Move(string from, string to)
        {
            for (int i = 0; ; i++)
                try { Directory.Move(from, to); return; }
                catch (Exception e) when (i < 20 && (e is IOException || e is UnauthorizedAccessException)) { Thread.Sleep(250); }
        }

        private static void Register(bool desktop)
        {
            string remover = Path.Combine(Home, Remover), me = Assembly.GetExecutingAssembly().Location;
            if (!string.Equals(me, remover, StringComparison.OrdinalIgnoreCase)) File.Copy(me, remover, true);
            Shortcut(Menu, remover);
            if (desktop) Shortcut(Desktop, remover);
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            key.SetValue("DisplayName", Name);
            key.SetValue("DisplayIcon", remover);
            key.SetValue("Publisher", Name);
            key.SetValue("InstallLocation", Home);
            key.SetValue("UninstallString", "\"" + remover + "\" /uninstall");
            key.SetValue("QuietUninstallString", "\"" + remover + "\" /uninstall /quiet");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            long size = 0;
            foreach (var file in new DirectoryInfo(Home).EnumerateFiles("*", SearchOption.AllDirectories)) size += file.Length;
            key.SetValue("EstimatedSize", (int)(size >> 10), RegistryValueKind.DWord);
            // No DisplayVersion: the game updates itself, so a number here would soon be wrong.
        }

        // The icon is the one of this program, because the game had none of its own up to 0.11.
        private static void Shortcut(string at, string icon)
        {
            var link = (IShellLinkW)new ShellLink();
            link.SetPath(Game);
            link.SetWorkingDirectory(Home);
            link.SetIconLocation(icon, 0);
            link.SetDescription(Name);
            ((IPersistFile)link).Save(at, true);
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink { }

        // The methods must stay in the order Windows has them, also those not used here.
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath(IntPtr file, int length, IntPtr data, uint flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription(IntPtr text, int length);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory(IntPtr folder, int length);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
            void GetArguments(IntPtr text, int length);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int how);
            void SetShowCmd(int how);
            void GetIconLocation(IntPtr file, int length, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string file, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint zero);
            void Resolve(IntPtr window, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        // Takes away the game and its shortcuts. Saves and settings stay, they are in another folder.
        public static void Remove()
        {
            NotRunning();
            string me = Assembly.GetExecutingAssembly().Location;
            // A running program cannot be deleted, but it can be moved.
            if (string.Equals(me, Path.Combine(Home, Remover), StringComparison.OrdinalIgnoreCase))
            {
                string away = Path.Combine(Path.GetTempPath(), "myb-uninstall-" + Guid.NewGuid().ToString("N") + ".exe");
                File.Move(me, away);
                Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 6 127.0.0.1 >nul & del " + Path.GetFileName(away))
                    { WorkingDirectory = Path.GetTempPath(), CreateNoWindow = true, UseShellExecute = false });
            }
            foreach (string link in new[] { Menu, Desktop }) File.Delete(link);
            for (int i = 0; Directory.Exists(Home); i++)
                try { Directory.Delete(Home, true); }
                catch (Exception e) when (i < 20 && (e is IOException || e is UnauthorizedAccessException)) { Thread.Sleep(250); }
            Registry.CurrentUser.DeleteSubKeyTree(Key, false);
        }

        private static void NotRunning()
        {
            foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(UpdateFiles.Exe)))
                using (process)
                {
                    string file;
                    try { file = process.MainModule.FileName; } catch (Exception) { continue; }
                    if (string.Equals(file, Game, StringComparison.OrdinalIgnoreCase)) throw new UpdateFiles.Problem("The game is running. Close it and try again.");
                }
        }
    }
}
