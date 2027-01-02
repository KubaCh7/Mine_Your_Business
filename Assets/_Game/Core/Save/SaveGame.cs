using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // One ore or one stack of cash as numbers, the same as CartLoad.
    [Serializable]
    public struct SavedLoad
    {
        public int kind, seed, dollars;
        public float kg, condition;
    }

    // The numbers of both enums are in the files of the players. New ones go to the end (SaveRules checks it before a build).
    public enum SavedKind { Ore, Crystal, Cart, Backpack, Trolley, Goods }

    // Where somebody had a thing. Floor: nobody had it.
    public enum SavedHold { Floor, Right, Left, Slot1, Slot2, Slot3, Back, Pocket }

    // A thing that lay in the lobby or that somebody had on them, with what is in it.
    [Serializable]
    public sealed class SavedThing
    {
        public SavedKind kind;
        // It was in the train, which is away when the game goes on: the thing comes back on the floor beside the old trolley.
        // Format 1 says this of everything that was carried or lay on the lift, too.
        public bool moved;
        public bool lift;                     // it was on the lift: at is measured from the platform
        public int item;                      // Goods: the ItemId
        // Whose it was and where they had it. The host of a save is always Host, the others have the key of their computer.
        // at is then the floor beside them: there it waits until they are back.
        public string owner = "";
        public SavedHold hold;
        public bool drawn;                    // the tool of the slot that was chosen
        public Vector3 at;
        public Quaternion turn;
        public List<SavedLoad> loads = new();
    }

    // Everything the crew owns between two trips. DayManager.Save.cs fills it and puts it back.
    [Serializable]
    public sealed class SaveGame
    {
        public const int Newest = 2;
        public const string Host = "host";

        public int format = Newest;
        public string id = "", saved = "", version = "";   // saved: when, in UTC, empty = never written
        // Nothing to put back: a game that has not begun, or one the crew has lost.
        public bool fresh = true;
        public int lost;                      // how often this crew has started over

        public int day = 1, inQuota = 1;
        public bool home;                     // the trip of this day is over, the crew has to sleep
        public int round, earned, change;
        public bool paid;
        public int target, daysLeft;          // these four only for the list in the menu
        public int cash, ore;
        public int tab, chips, workshop, till;   // money at the bar, the roulette table, the mechanic and the shop
        public long upgrades;
        public int pickaxes;
        public List<int> goods = new();       // ItemId of everything on the storage rack
        public List<SavedThing> things = new();

        public bool IsNew => string.IsNullOrEmpty(saved);
        public DateTime Time => DateTime.TryParse(saved, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time) ? time.ToLocalTime() : DateTime.MinValue;
    }

    // The saved games of this computer: one file each, in the folder Saves next to the game's settings. Only the host has
    // one, whoever joins plays on in the host's game.
    public static class SaveFiles
    {
        private const string Ending = ".json", Old = ".bak", Half = ".tmp", Kept = ".old";
        private const int KeptCopies = 3;

        // Automated tests neither see nor write the saves of the player. The test of the saves sets both.
        public static bool Off { get; set; }
        public static string Folder { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Off = Array.IndexOf(Environment.GetCommandLineArgs(), "-netsmoke") >= 0;
            Folder = Path.Combine(Application.persistentDataPath, "Saves");
        }

        // For a new game. Its file appears once there is something to keep. Null: nothing is saved.
        public static SaveGame New() => Off ? null : new SaveGame
        {
            id = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + UnityEngine.Random.Range(1000, 10000)
        };

        // The one played last comes first. A damaged file is read from its last good copy. A file nobody can read, and
        // one of a newer version of the game, is left alone and not shown.
        public static List<SaveGame> All()
        {
            var all = new List<SaveGame>();
            if (Off || !Directory.Exists(Folder)) return all;
            try
            {
                foreach (string file in Directory.GetFiles(Folder, "*" + Ending))
                {
                    var game = Read(file, out bool newer);
                    // An older copy of a game that went on in a newer version would be written over it.
                    if (game == null && newer) continue;
                    game ??= Read(file + Old, out _);
                    if (game == null)
                        foreach (string copy in Copies(file))
                            if ((game = Read(copy, out _)) != null) break;
                    if (game == null) continue;
                    game.id = Path.GetFileNameWithoutExtension(file);
                    all.Add(game);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning("SaveFiles: the folder cannot be read. " + e.Message);
            }
            all.Sort((a, b) => b.Time.CompareTo(a.Time));
            return all;
        }

        public static bool Exists(string id) => File.Exists(PathOf(id));

        private static string PathOf(string id) => Path.Combine(Folder, id + Ending);

        // What the file held before each new version of the game first wrote to it, the newest first.
        private static List<string> Copies(string file)
        {
            var copies = new List<string>(Directory.GetFiles(Folder, Path.GetFileName(file) + ".*" + Kept));
            copies.Sort((a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
            return copies;
        }

        // Call it before a loaded game is written for the first time. After an update the file stays beside the new one the
        // way the old version left it, <id>.json.<old version>.old, so nothing is lost for good if the new one has a fault.
        // False: there should be a copy and there is none.
        public static bool Keep(SaveGame game)
        {
            if (game.IsNew || game.version == Application.version) return true;
            try
            {
                string file = PathOf(game.id), version = "";
                foreach (char c in game.version) version += char.IsLetterOrDigit(c) || c == '.' || c == '-' ? c : '_';
                string from = Read(file, out _) != null ? file : file + Old, copy = file + "." + version + Kept;
                // Neither is whole: the game was read from such a copy, which is still there.
                if (Read(from, out _) == null) return true;
                File.Copy(from, copy, true);
                File.SetLastWriteTimeUtc(copy, DateTime.UtcNow);
                var copies = Copies(file);
                for (int i = KeptCopies; i < copies.Count; i++) File.Delete(copies[i]);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("SaveFiles: no copy of " + game.id + " from before the update. " + e.Message);
                return false;
            }
        }

        private static SaveGame Read(string file, out bool newer)
        {
            newer = false;
            if (!File.Exists(file)) return null;
            try
            {
                var game = JsonUtility.FromJson<SaveGame>(File.ReadAllText(file));
                if (game != null && game.format >= 1 && game.format <= SaveGame.Newest && !game.IsNew && game.day >= 1 && game.inQuota >= 1 && game.round >= 0) return game;
                newer = game != null && game.format > SaveGame.Newest;
                Debug.LogWarning("SaveFiles: " + Path.GetFileName(file) + " is not a save this version can read");
            }
            catch (Exception e)
            {
                Debug.LogWarning("SaveFiles: " + Path.GetFileName(file) + " cannot be read. " + e.Message);
            }
            return null;
        }

        // Written beside the old file first, so a crash in the middle leaves the old one whole.
        public static bool Write(SaveGame game)
        {
            string before = game.saved;
            try
            {
                Directory.CreateDirectory(Folder);
                game.version = Application.version;
                game.saved = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                string file = PathOf(game.id);
                File.WriteAllText(file + Half, JsonUtility.ToJson(game));
                if (File.Exists(file)) File.Replace(file + Half, file, file + Old);
                else File.Move(file + Half, file);
                return true;
            }
            catch (Exception e)
            {
                game.saved = before;
                Debug.LogWarning("SaveFiles: the game could not be saved. " + e.Message);
                return false;
            }
        }

        public static void Delete(string id)
        {
            try
            {
                if (Directory.Exists(Folder)) foreach (string copy in Copies(PathOf(id))) File.Delete(copy);
                foreach (string ending in new[] { Old, Half, "" }) File.Delete(PathOf(id) + ending);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning("SaveFiles: " + id + " could not be deleted. " + e.Message);
            }
        }
    }
}
