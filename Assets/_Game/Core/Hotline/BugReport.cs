using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // A bug report: what the player wrote, a few facts about the game and the computer, and the last errors of the game.
    // Prepare() collects it when the page opens, the page shows all of it, and exactly that is sent.
    // Errors lose paths, names, addresses, join codes and keys before anybody sees them.
    public static class BugReport
    {
        public enum Phase { Writing, Sending, Sent, Failed }

        public const int Longest = 600, Shortest = 3;
        private const int Kept = 5, Wide = 96;

        [Serializable]
        private class Paper
        {
            public string text, version, system, graphics, processor, memory, screen, place, crew, played;
            public string[] log;
            public bool test;
        }

        private static readonly object gate = new();
        private static readonly List<string[]> errors = new();
        private static Paper paper;
        private static string[] log = new string[0];

        // What the player has written so far. Stays when the page is closed or the sending fails.
        public static string Text { get; private set; } = "";
        public static bool WithErrors { get; set; } = true;
        public static Phase State { get; private set; }
        public static string Trouble { get; private set; } = "";
        public static bool Ready => State != Phase.Sending && Text.Trim().Length >= Shortest;
        // For the page: the facts line by line, and the errors.
        public static string[] Facts { get; private set; } = new string[0];
        public static string[] Errors => log;

        internal static void Reset()
        {
            lock (gate) errors.Clear();
            paper = null;
            log = Facts = new string[0];
            Text = Trouble = "";
            WithErrors = true;
            State = Phase.Writing;
        }

        // ---------- writing ----------
        public static void Put(string s)
        {
            if (State == Phase.Sending || string.IsNullOrEmpty(s)) return;
            s = s.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\t', ' ');
            foreach (char c in s)
                if (Text.Length < Longest && (c == '\n' || !char.IsControl(c))) Text += c;
            // Half of an emoji is not valid text.
            if (Text.Length > 0 && char.IsHighSurrogate(Text[Text.Length - 1]) && Text.Length == Longest) Text = Text.Substring(0, Longest - 1);
            State = Phase.Writing;
        }

        public static void Erase()
        {
            if (State == Phase.Sending || Text.Length == 0) return;
            int by = Text.Length > 1 && char.IsLowSurrogate(Text[Text.Length - 1]) ? 2 : 1;
            Text = Text.Substring(0, Text.Length - by);
            State = Phase.Writing;
        }

        // ---------- errors of the game ----------
        internal static void Listen()
        {
            Application.logMessageReceivedThreaded -= Hear;
            Application.logMessageReceivedThreaded += Hear;
        }

        internal static void Deafen() => Application.logMessageReceivedThreaded -= Hear;

        // Can come from any thread, and every frame: the same error again costs only a comparison.
        private static void Hear(string message, string trace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            message ??= "";
            lock (gate)
            {
                foreach (var old in errors)
                    if (old[0] == message) return;
                if (errors.Count == Kept) errors.RemoveAt(0);
                errors.Add(new[] { message, trace ?? "" });
            }
        }

        // ---------- what goes along ----------
        public static void Prepare()
        {
            if (State == Phase.Sending) return;
            if (State != Phase.Failed) State = Phase.Writing;
            var connection = GameServices.Connection as ConnectionManager;
            bool playing = connection && connection.State == ConnectionManager.Phase.Playing;
            paper = new Paper
            {
                version = Application.version,
                system = SystemInfo.operatingSystem,
                graphics = SystemInfo.graphicsDeviceName + ", " + SystemInfo.graphicsDeviceType,
                processor = SystemInfo.processorType.Trim(),
                memory = Mathf.RoundToInt(SystemInfo.systemMemorySize / 1024f) + " GB",
                screen = Screen.width + " x " + Screen.height + ", " + CaveTest.Gfx.Level,
                place = playing ? DiscordStatus.Place() : "In the main menu",
                crew = !playing ? "" : PlayerRegistry.All.Count + " of " + ConnectionManager.MaxPlayers + (connection.Hosting ? ", host" : ", guest") + (connection.Online ? ", internet" : ", local"),
                played = "open for " + Mathf.FloorToInt(Time.realtimeSinceStartup / 60f) + " min",
                test = Hotline.Test
            };
            Facts = new[]
            {
                "Version " + paper.version + ", " + paper.played, paper.place + (paper.crew == "" ? "" : ", " + paper.crew), paper.system,
                paper.graphics, paper.processor + ", " + paper.memory, paper.screen
            };
            string[][] now;
            lock (gate) now = errors.ToArray();
            var lines = new List<string>();
            var secrets = Secrets(connection);
            foreach (var error in now)
            {
                lines.Add(Line(error[0].Split('\n')[0], secrets));
                string where = Where(error[1]);
                if (where != "") lines.Add(Line("  at " + where, secrets));
            }
            log = lines.ToArray();
        }

        private static string Line(string s, string[] secrets)
        {
            s = Clean(s.Length > 400 ? s.Substring(0, 400) : s, secrets);
            return s.Length > Wide ? s.Substring(0, Wide - 3) + "..." : s;
        }

        // The two innermost places in our own code.
        private static string Where(string trace)
        {
            var found = new List<string>();
            foreach (string row in trace.Split('\n'))
            {
                string name = row.Trim();
                if (!name.StartsWith("MineYourBusiness.", StringComparison.Ordinal) && !name.StartsWith("CaveTest.", StringComparison.Ordinal)) continue;
                int end = name.IndexOf('(');
                if (end > 0) name = name.Substring(0, end);
                found.Add(name.Trim().Replace("MineYourBusiness.", ""));
                if (found.Count == 2) break;
            }
            return string.Join(" < ", found);
        }

        private static string[] Secrets(ConnectionManager connection)
        {
            var all = new List<string> { PlayerPrefs.GetString("CaveTest.name", ""), PlayerPrefs.GetString("CaveTest.join", ""), connection ? connection.JoinCode : "" };
            try { all.Add(Environment.UserName); all.Add(Environment.MachineName); }
            catch (Exception) { }
            all.RemoveAll(s => string.IsNullOrEmpty(s) || s.Length < 3);
            return all.ToArray();
        }

        private static readonly Regex
            Link = new(@"\b[a-z]{2,8}://\S+", RegexOptions.IgnoreCase),
            Folder = new(@"(?:\b[A-Za-z]:[\\/]|\\\\|(?<![\w.])/(?:Users|home|Volumes|private|tmp|var|mnt)/)[^\r\n""'<>|:*?]*"),
            Mail = new(@"\S+@\S+\.\S+"),
            Four = new(@"\b\d{1,3}(?:\.\d{1,3}){3}(?::\d+)?\b"),
            Six = new(@"(?<![\w:])(?:[0-9A-Fa-f]{0,4}:){3,7}[0-9A-Fa-f]{0,4}(?![\w:])"),
            Code = new(@"\b(?:[A-Z0-9]{6}|(?=[A-Z]*\d)[A-Z0-9]{6,12})\b"),
            Key = new(@"[A-Za-z0-9+/_=-]*(?=[A-Za-z+/_=-]*\d)[A-Za-z0-9+/_=-]{20,}");

        // Public for the test.
        public static string Clean(string s, string[] secrets)
        {
            s = Link.Replace(s, "<link>");
            s = Folder.Replace(s, "<path>");
            s = Mail.Replace(s, "<mail>");
            s = Six.Replace(Four.Replace(s, "<address>"), "<address>");
            foreach (string secret in secrets) s = Regex.Replace(s, Regex.Escape(secret), "<hidden>", RegexOptions.IgnoreCase);
            return Code.Replace(Key.Replace(s, "<key>"), "<code>").Trim('\r');
        }

        // ---------- sending ----------
        public static void Send()
        {
            if (!Ready || paper == null) return;
            if (!Hotline.Instance) { Fail("This game has no line to us."); return; }
            paper.text = Text.Trim();
            paper.log = WithErrors ? log : new string[0];
            State = Phase.Sending;
            Trouble = "";
            Hotline.Instance.StartCoroutine(Hotline.Post("report", JsonUtility.ToJson(paper), 15, (code, text) =>
            {
                if (code == 200) { State = Phase.Sent; Text = ""; }
                else Fail(code == 429 ? "Too many reports for now. Try again later." : code == 0 ? "No connection. Check your internet." : "Our side is down. Try again later.");
            }));
        }

        private static void Fail(string why)
        {
            Trouble = why;
            State = Phase.Failed;
        }
    }
}
