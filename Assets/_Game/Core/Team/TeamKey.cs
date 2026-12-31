using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Who is on the team. A member has the team code, and this computer remembers it.
    // The code itself is never in this repository, which is public: only its hash is, and a random code of that length
    // cannot be found from its hash. Never write the code into a file here, a log or a commit. To take the menu away from
    // everybody, or after a leak, make a new code and put its hash here.
    // It is not taken from the command line either, only from a file named there: other programs can read a command line.
    // Over the network the code is not sent either. The host asks a question that is new in every game, and only somebody
    // who has the code can work out the answer (Answer).
    public static class TeamKey
    {
        private const string Hash = "9042a9902af3a8f561b124d29fda21452a9d6409ca63e955399931386b111c49";
        private const string Pref = "MineYourBusiness.team";
        private const string Argument = "-teamcodefile";   // for tests: a text file with the code, for this one run, not remembered
        private const int Longest = 4096;

        private static string code;
        private static bool read;

        public static bool Have
        {
            get
            {
                if (read) return code != null;
                read = true;
                string[] args = Environment.GetCommandLineArgs();
                int at = Array.IndexOf(args, Argument);
                if (at >= 0 && at + 1 < args.Length) code = FromFile(args[at + 1]);
                code ??= Right(PlayerPrefs.GetString(Pref, ""));
                return code != null;
            }
        }

        private static string FromFile(string path)
        {
            try
            {
                return Right(File.ReadAllText(path));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Debug.LogWarning("Team menu: the file with the code cannot be read");
                return null;
            }
        }

        // True when a line of that text is the team code. Then it is remembered on this computer.
        public static bool Take(string text)
        {
            string found = Right(text);
            if (found == null) return false;
            code = found;
            read = true;
            PlayerPrefs.SetString(Pref, code);
            PlayerPrefs.Save();
            return true;
        }

        // What a member with that client id answers to the question of the host.
        public static string Answer(ulong question, ulong clientId)
        {
            if (!Have) return "";
            using var mac = new HMACSHA256(Encoding.UTF8.GetBytes(code));
            return Hex(mac.ComputeHash(Encoding.UTF8.GetBytes(question + ":" + clientId)));
        }

        // Never 0, which means that the host is not on the team.
        public static ulong NewQuestion()
        {
            var bytes = new byte[8];
            using var random = RandomNumberGenerator.Create();
            random.GetBytes(bytes);
            return Math.Max(1UL, BitConverter.ToUInt64(bytes, 0));
        }

        private static string Right(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > Longest) return null;
            using var sha = SHA256.Create();
            foreach (string part in text.Split('\n'))
            {
                string line = part.Trim().ToUpperInvariant();
                if (line.Length > 0 && Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(line))) == Hash) return line;
            }
            return null;
        }

        private static string Hex(byte[] bytes)
        {
            var text = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes) text.Append(b.ToString("x2"));
            return text.ToString();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            code = null;
            read = false;
        }
    }
}
