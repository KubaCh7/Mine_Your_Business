using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The UPDATE button, one window, no internet: a zip on this computer stands in for the release.
    //   -netsmoke host -update -updatezip <zip> [-updatebad] [-out <folder>] [-shots <folder>]
    // Copy a build to a folder of its own first, because the run replaces it with the game in the zip. That game has to
    // be built from this code too: it is started with -netsmoke client -update and writes client.txt.
    // -updatebad gives a wrong checksum: the game has to stay as it is, no restart.
    public partial class NetSmoke
    {
        private bool updateRun;
        // A save of its own, next to those of the player, which this test never touches.
        private const string UpdateSave = "update-test";

        private static bool OnMac => Application.platform == RuntimePlatform.OSXPlayer;
        // The folder the game stands in.
        private static string UpdateHome => Path.GetDirectoryName(OnMac ? MacUpdate.AppOf(Application.dataPath) : Application.dataPath);

        // What the script starts the new game with.
        internal static string AfterUpdate()
        {
            var smoke = FindFirstObjectByType<NetSmoke>();
            return smoke ? "-screen-fullscreen 0 -netsmoke client -update -out \"" + Path.GetFullPath(smoke.folder).TrimEnd('\\') + "\""
                + (smoke.shots != null ? " -shots \"" + Path.GetFullPath(smoke.shots).TrimEnd('\\') + "\"" : "") : "";
        }

        private IEnumerator UpdateBefore()
        {
            bool bad = Array.IndexOf(Environment.GetCommandLineArgs(), "-updatebad") >= 0;
            string game = UpdateHome, work = Path.Combine(game, UpdateFiles.Folder);
            CaveTest.MainMenu front = null;
            yield return Until(() =>
            {
                if (!menu) menu = FindFirstObjectByType<CaveTest.NetMenu>();
                front = menu ? menu.Front : null;
                return front && front.Live;
            }, 30f, "the main menu is up");
            if (failed) yield break;
            SaveFiles.Off = false;
            Check(SaveFiles.Write(new SaveGame { id = UpdateSave, fresh = false, day = 2, cash = 123 }), "a saved game is written before the update");
            yield return Until(() => Array.IndexOf(front.Names, "UPDATE") >= 0, 20f, "the menu offers the update");
            if (failed) yield break;
            Check(Updater.State == Updater.Phase.Offer && !Directory.Exists(work), "nothing is downloaded before the click");
            Check(front.Picked == "PLAY", "PLAY is still the chosen button");
            yield return Wait(2f);
            front.Do(CaveTest.MainMenu.Cmd.Enter);
            Check(front.page == CaveTest.MainMenu.Page.Saves && Array.IndexOf(front.Names, "UPDATE") < 0, "the list of saves has no UPDATE on it, page " + front.page);
            yield return Wait(.5f);
            yield return Snap("update_saves");
            front.Do(CaveTest.MainMenu.Cmd.Back);
            Check(front.page == CaveTest.MainMenu.Page.Title && Array.IndexOf(front.Names, "UPDATE") >= 0, "back in the main menu the button is there again");
            front.Find("UPDATE");
            yield return Wait(.5f);
            yield return Snap("update_offer");
            if (!bad) Application.quitting += () =>
            {
                Check(Updater.State == Updater.Phase.Restarting, "the game quits to swap its files");
                Write("END errors " + errors);
            };
            front.Do(CaveTest.MainMenu.Cmd.Enter);
            Check(Updater.State == Updater.Phase.Downloading, "one click starts the download");
            if (bad)
            {
                yield return Until(() => Updater.State == Updater.Phase.Offer, 60f, "a wrong checksum stops the update");
                Check(Updater.Trouble != "", "the player reads why: " + Updater.Trouble);
                Check(!Directory.Exists(work) && (OnMac ? Directory.Exists(Path.Combine(game, MacUpdate.App)) : File.Exists(Path.Combine(game, UpdateFiles.Exe))), "nothing is left behind and the game is in its place");
                yield return Wait(.5f);
                yield return Snap("update_failed");
                SaveFiles.Delete(UpdateSave);
                yield break;
            }
            yield return Until(() => Updater.State == Updater.Phase.Unpacking, 60f, "the file is there");
            yield return Snap("update_unpacking");
            yield return Until(() => Updater.State == Updater.Phase.Restarting, 90f, "it unpacks and restarts by itself");
            // The game is closing now. Coming back here for long means that it does not.
            yield return Wait(10f);
            Check(false, "the game closed");
        }

        private IEnumerator UpdateAfter()
        {
            string game = UpdateHome;
            Check(Updater.Fresh, "this is the first start after an update that worked");
            Check(!Directory.Exists(Path.Combine(game, UpdateFiles.Folder)), "the old version and the work folder are gone");
            SaveFiles.Off = false;
            var kept = SaveFiles.All().Find(save => save.id == UpdateSave);
            Check(kept != null && kept.day == 2 && kept.cash == 123, "the saved game from before the update is still there");
            SaveFiles.Delete(UpdateSave);
            CaveTest.MainMenu front = null;
            yield return Until(() =>
            {
                if (!menu) menu = FindFirstObjectByType<CaveTest.NetMenu>();
                front = menu ? menu.Front : null;
                return front && front.Live;
            }, 30f, "the main menu is up");
            if (failed) yield break;
            Check(Array.IndexOf(front.Names, "UPDATE") < 0, "no button without a newer version");
            yield return Wait(2f);
            yield return Snap("update_done");
        }
    }
}
