using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;

namespace MineYourBusiness.Core
{
    // Updates the game from inside: asks GitHub for the newest release, and after a click in the menu downloads it,
    // checks it, swaps the files and starts the game again. The menu shows it (MainMenuUpdate), files are in UpdateFiles.
    // The Windows and the Mac game do this, each with a zip of its own (MacUpdate has the Mac files). Off in the editor, in tests without -update, and in a game installed by Steam.
    public class Updater : MonoBehaviour
    {
        public enum Phase { None, Offer, Downloading, Unpacking, Ready, Restarting }

        // The one place updates come from. An answer that points anywhere else is ignored.
        private const string Repo = "KubaCh7/Mine_Your_Business";
        private const string Newest = "https://api.github.com/repos/" + Repo + "/releases/latest";
        private const string Files = "https://github.com/" + Repo + "/releases/download/";
        private const string Page = "https://github.com/" + Repo + "/releases/latest";
        private static bool Mac => Application.platform == RuntimePlatform.OSXPlayer;
        private static string Asset => Mac ? "MineYourBusiness-mac.zip" : "MineYourBusiness-win64.zip";
        private const float AskAgain = 600f, Stall = 30f;

        [Serializable] private class Release { public string tag_name; public bool draft, prerelease; public Attached[] assets; }
        [Serializable] private class Attached { public string name, digest, browser_download_url; public long size; }

        private static Updater me;

        public static Phase State { get; private set; }
        // The number of the version on offer, like "0.10".
        public static string Number { get; private set; } = "";
        // What went wrong the last time, for the player. Empty when nothing did.
        public static string Trouble { get; private set; } = "";
        // This game cannot replace itself, so the button opens the download page.
        public static bool ByHand { get; private set; }
        // This is the first start after an update that worked.
        public static bool Fresh { get; private set; }
        // The player clicked UPDATE and has not started a game since: the restart needs no second click.
        public static bool Eager { get; set; }
        // 0 to 1 within the current phase.
        public static float Progress { get; private set; }
        public static long Size { get; private set; }

        private string game, url, sum, trial;
        private float asked = -AskAgain;
        private bool asking;
        private List<string> tops;
        private FileStream busy;
        // Set by the thread that unpacks.
        private volatile float unpacked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            me = null;
            State = Phase.None;
            Number = Trouble = "";
            ByHand = Fresh = Eager = false;
            Progress = 0f;
            Size = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer && !Mac) return;
            string[] args = Environment.GetCommandLineArgs();
            bool test = Array.IndexOf(args, "-netsmoke") >= 0;
            if (test && Array.IndexOf(args, "-update") < 0) return;
            string data = Path.GetFullPath(Application.dataPath);
            if (data.Replace('\\', '/').IndexOf("/steamapps/", StringComparison.OrdinalIgnoreCase) >= 0) return;
            me = new GameObject("Updater").AddComponent<Updater>();
            DontDestroyOnLoad(me.gameObject);
            me.game = Path.GetDirectoryName(Mac ? MacUpdate.AppOf(data) : data);
            // A renamed game has other file names than the zip, and cmd cannot work in a network folder.
            ByHand = Mac ? MacUpdate.Fixed(MacUpdate.AppOf(data)) : Path.GetFileName(data) != UpdateFiles.Data || data.StartsWith("\\\\", StringComparison.Ordinal);
            int at = Array.IndexOf(args, "-updatezip");
            if (test) me.trial = at >= 0 && at + 1 < args.Length ? args[at + 1] : "";
            try
            {
                UpdateFiles.Clean(me.game, out bool? ok);
                Fresh = ok == true;
                if (ok == false) Trouble = "The files were in use. Close other windows of the game.";
                if (ok != null) Debug.Log("Update: the last one " + (Fresh ? "worked" : "was undone") + ", this is " + Application.version);
            }
            catch (Exception e) { Debug.LogWarning("Update: could not clean up, next time. " + e.Message); }
        }

        // The main menu is on the screen: looks for a newer version, at most every ten minutes.
        public static void Look()
        {
            if (!me || me.asking || State != Phase.None && State != Phase.Offer || Time.realtimeSinceStartup - me.asked < AskAgain) return;
            me.asked = Time.realtimeSinceStartup;
            if (me.trial != null) me.Try();
            else me.StartCoroutine(me.Ask());
        }

        private IEnumerator Ask()
        {
            asking = true;
            using var request = UnityWebRequest.Get(Newest);
            request.timeout = 15;
            request.SetRequestHeader("Accept", "application/vnd.github+json");
            yield return request.SendWebRequest();
            asking = false;
            // No internet is no trouble: the game works as it is.
            if (request.result != UnityWebRequest.Result.Success) { Debug.Log("Update: no answer, " + request.error); yield break; }
            if (State != Phase.None && State != Phase.Offer) yield break;
            Release release = null;
            try { release = JsonUtility.FromJson<Release>(request.downloadHandler.text); }
            catch (ArgumentException) { }
            if (release == null || release.draft || release.prerelease || release.assets == null || !UpdateFiles.Newer(release.tag_name, Application.version)) yield break;
            foreach (var file in release.assets)
                if (file.name == Asset && file.size > 0 && file.browser_download_url == Files + release.tag_name + "/" + Asset
                    && file.digest != null && file.digest.StartsWith("sha256:", StringComparison.Ordinal))
                    Offer(release.tag_name.TrimStart('v'), file.browser_download_url, file.size, file.digest.Substring(7));
        }

        // Test: the zip on this computer stands in for the release.
        private void Try()
        {
            if (trial == "" || !File.Exists(trial)) return;
            string right = UpdateFiles.Sum(trial);
            bool wrong = Array.IndexOf(Environment.GetCommandLineArgs(), "-updatebad") >= 0;
            Offer("99.0", new Uri(Path.GetFullPath(trial)).AbsoluteUri, new FileInfo(trial).Length, wrong ? new string('0', 64) : right);
        }

        private void Offer(string number, string from, long size, string check)
        {
            Number = number;
            url = from;
            Size = size;
            sum = check;
            State = Phase.Offer;
            Debug.Log("Update: " + Application.version + " can become " + number);
        }

        // The click on UPDATE.
        public static void Go()
        {
            if (!me || State != Phase.Offer) return;
            if (ByHand) { Application.OpenURL(Page); return; }
            Eager = true;
            Trouble = "";
            Progress = 0f;
            State = Phase.Downloading;
            // Without this the game stands still, and the update with it, while another window is in front.
            Application.runInBackground = true;
            me.StartCoroutine(me.Fetch());
        }

        private IEnumerator Fetch()
        {
            try { busy = UpdateFiles.Begin(game); }
            catch (Exception e) { Fail(e); yield break; }
            string zip = Path.Combine(game, UpdateFiles.Folder, "game.zip");
            string wrong = null;
            using (var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET))
            {
                request.downloadHandler = new DownloadHandlerFile(zip) { removeFileOnAbort = true };
                var sent = request.SendWebRequest();
                ulong had = 0;
                float moved = Time.realtimeSinceStartup;
                while (!sent.isDone)
                {
                    ulong got = request.downloadedBytes;
                    if (got != had) { had = got; moved = Time.realtimeSinceStartup; }
                    Progress = Mathf.Clamp01((float)((double)got / Size));
                    if (got > (ulong)Size) wrong = "The download is not what it should be.";
                    else if (Time.realtimeSinceStartup - moved > Stall) wrong = "The download stopped. Check your internet.";
                    if (wrong != null) { request.Abort(); break; }
                    yield return null;
                }
                if (wrong == null && request.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning("Update: download, " + request.error);
                    wrong = request.result == UnityWebRequest.Result.DataProcessingError ? "The file could not be saved. Is the disk full?" : "The download failed. Check your internet.";
                }
            }
            if (wrong != null) { Fail(new UpdateFiles.Problem(wrong)); yield break; }
            State = Phase.Unpacking;
            Progress = unpacked = 0f;
            long size = Size;
            string check = sum, folder = game;
            bool mac = Mac;
            var work = Task.Run(() => mac ? MacUpdate.Unpack(folder, size, check, k => unpacked = k) : UpdateFiles.Unpack(folder, size, check, k => unpacked = k));
            while (!work.IsCompleted) { Progress = unpacked; yield return null; }
            if (work.IsFaulted) { Fail(work.Exception.GetBaseException()); yield break; }
            tops = work.Result;
            Progress = 1f;
            State = Phase.Ready;
        }

        // Hands the files over to the script. True: quit the game now, the script waits for that.
        public static bool Restart()
        {
            if (!me || State != Phase.Ready) return false;
            try
            {
                string after = me.trial == null ? "" : NetSmoke.AfterUpdate();
                if (!Mac) UpdateFiles.WriteSwap(me.game, me.tops, after);
                me.busy?.Dispose();
                me.busy = null;
                if (Mac) MacUpdate.StartSwap(me.game, Process.GetCurrentProcess().Id, after);
                else using (Process.Start(new ProcessStartInfo("cmd.exe", "/d /c .\\swap.cmd")
                {
                    WorkingDirectory = Path.Combine(me.game, UpdateFiles.Folder), UseShellExecute = false, CreateNoWindow = true
                })) { }
            }
            catch (Exception e)
            {
                // Nobody will run it, and it would make the next try wait.
                try { File.Delete(Path.Combine(me.game, UpdateFiles.Folder, "swap.cmd")); } catch (Exception) { }
                me.Fail(e);
                return false;
            }
            State = Phase.Restarting;
            Debug.Log("Update: restarting into " + Number);
            return true;
        }

        // The old game is untouched: the swap begins only after Restart. The button offers another try.
        private void Fail(Exception e)
        {
            Debug.LogWarning("Update: " + e);
            State = Phase.Offer;
            Eager = false;
            busy?.Dispose();
            busy = null;
            int code = e.HResult & 0xFFFF;
            if (e is UpdateFiles.Problem) Trouble = e.Message;
            else if (e is UnauthorizedAccessException)
            {
                Trouble = (Mac ? "macOS" : "Windows") + " does not let the game change its own folder.";
                ByHand = true;
            }
            else if (code == 0x70 || code == 0x27) Trouble = "The disk is full. The update needs about 350 MB for a moment.";
            else Trouble = (Mac ? "macOS" : "Windows or an antivirus") + " stopped the update.";
            try { UpdateFiles.Clean(game, out _); }
            catch (Exception again) { Debug.LogWarning("Update: could not clean up, next time. " + again.Message); }
        }

        private void OnDestroy() => busy?.Dispose();
    }
}
