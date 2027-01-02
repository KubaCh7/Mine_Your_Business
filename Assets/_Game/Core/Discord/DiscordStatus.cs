using System;
using System.Globalization;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // "Playing Mine Your Business" under the player's name on Discord, with the place, the day and the size of the crew.
    // The name and the picture come from the application on discord.com/developers that AppId belongs to.
    // Only in the built Windows game, and not in tests without -discord. The join code is never sent.
    public sealed class DiscordStatus : MonoBehaviour
    {
        // The Application ID from the developer page. It is public, not a key. Empty = no status.
        private const string AppId = "1588637968678265077";
        private const float Look = 1f;

        private DiscordPipe pipe;
        private ConnectionManager connection;
        private string party, shown;
        private long since;
        private bool played;
        private float next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (AppId.Length == 0 || Application.platform != RuntimePlatform.WindowsPlayer) return;
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-netsmoke") >= 0 && Array.IndexOf(args, "-discord") < 0) return;
            DontDestroyOnLoad(new GameObject("Discord status").AddComponent<DiscordStatus>().gameObject);
        }

        private void Awake()
        {
            since = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            party = Guid.NewGuid().ToString();
            pipe = new DiscordPipe(AppId);
        }

        private void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + Look;
            string note = pipe.TakeNote();
            if (note != null) Debug.Log("Discord: " + note);
            if (!connection) connection = FindFirstObjectByType<ConnectionManager>();
            bool playing = connection && connection.State == ConnectionManager.Phase.Playing;
            // The clock on Discord starts again with every game.
            if (playing && !played) since = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            played = playing;
            string now = Activity(playing ? Place() : "In the main menu", playing ? Mathf.Clamp(PlayerRegistry.All.Count, 1, ConnectionManager.MaxPlayers) : 0);
            if (now == shown) return;
            shown = now;
            pipe.Show(now);
        }

        internal static string Place()
        {
            if (GameServices.Room != null && GameServices.Room.Waiting) return "Waiting for the crew";
            var day = GameServices.Day;
            if (day == null) return "In the lobby";
            string number = ", day " + day.DayNumber.ToString(CultureInfo.InvariantCulture);
            if (day.Phase == DayPhase.GameOver) return "Could not pay the quota";
            if (day.Phase != DayPhase.Expedition) return "In the lobby" + number;
            int cave = GameServices.Train == null ? -1 : GameServices.Train.CaveType;
            if (cave < 0 || cave >= TeamMenu.Caves.Length) return "In the mine" + number;
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(TeamMenu.Caves[cave].ToLowerInvariant()) + number;
        }

        // All texts are our own, so nothing in them has to be escaped.
        private string Activity(string place, int crew) =>
            "{\"details\":\"" + place + "\"," +
            (crew == 0 ? "" : "\"state\":\"" + (crew == 1 ? "Solo" : "In a crew") + "\",\"party\":{\"id\":\"" + party + "\",\"size\":[" + crew + "," + ConnectionManager.MaxPlayers + "]},") +
            "\"timestamps\":{\"start\":" + since.ToString(CultureInfo.InvariantCulture) + "}}";

        private void OnDestroy() => pipe?.Stop();
    }
}
