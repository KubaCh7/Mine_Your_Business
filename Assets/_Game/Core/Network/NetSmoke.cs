using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Core
{
    // Automated runs of the built game. Does nothing unless the game was started with -netsmoke:
    //     -netsmoke host|client [-port <n>] [-out <folder>]
    //         Two instances on one computer test each other: both stand in the lobby, both go to known points and
    //         watch the other one do the same, the client leaves and comes back, the host quits.
    //     -netsmoke host|client -film <folder> [-shots <folder>]
    //         The same two instances play a short show instead and save what they see, frame by frame:
    //         menu, hosting, joining, both walk around (real walking, through a simulated keyboard and mouse),
    //         the client leaves and joins again, the host quits and the client is back in the menu.
    //         FilmEncoder (editor) turns the frames into a film.
    //     -netsmoke photo -shots <folder> [-places <file>]
    //         One instance hosts alone and saves screenshots: the menu, then each place listed in the file
    //         (one per line: name|x|y|z|yaw|pitch).
    // Each run writes <folder>/<role>.txt. The last line is "END errors <n>".
    public sealed class NetSmoke : MonoBehaviour
    {
        // Frames per second of the saved film frames. FilmEncoder reads it too.
        public const int FilmFps = 20;

        private const string Address = "127.0.0.1";
        // Metres. How closely a player seen over the network must match the point it was sent to.
        private const float Near = .3f;
        // Steps away from the own lobby place in the test. The host steps to one side and the client to the other.
        private static readonly Vector3[] Moves = { new Vector3(0f, 0f, .9f), new Vector3(-.9f, 0f, .9f) };
        // Walks of the show, as steps away from lobby place 0. The host waits a few steps away from the place where
        // the second player appears, goes round it, then the client goes round, then both walk off side by side.
        private static readonly Vector2 HostWait = new Vector2(-3.6f, .8f);
        private static readonly Vector2[] HostRound = { new Vector2(-2.2f, -1.4f), new Vector2(.4f, -2f), new Vector2(2.4f, .2f), new Vector2(.6f, 4.4f) };
        private static readonly Vector2[] ClientRound = { new Vector2(2.2f, -.6f), new Vector2(.2f, -2.8f), new Vector2(-2.6f, -2.2f), new Vector2(-2.6f, 2f) };
        private static readonly Vector2 HostEnd = new Vector2(-5f, 2.6f), ClientEnd = new Vector2(-5f, -.6f);
        // The lines shown on top of the film, the same on both sides.
        private const string Starts = "Host starts a game", Joins = "Second player joins", Walks = "Both walk around the lobby",
            Leaves = "Client leaves, host keeps playing", Returns = "Client joins again", Quits = "Host quits, client returns to the menu";
        private const float TurnSpeed = 150f;        // degrees per second the simulated mouse turns the player
        private const float DegreesPerPixel = .115f; // only sets how fast the turn is; the turn itself is measured
        private static readonly CultureInfo Plain = CultureInfo.InvariantCulture;
        private static readonly DateTime Epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private string mode = "host";
        private bool failed, walking, recording;
        private ushort port = 7791;
        private string folder, path, film, shots, places, caption = "";
        private int errors;
        private float began;
        private ConnectionManager connection;
        private Keyboard keys;
        private Mouse mouse;
        private GUIStyle roleStyle, captionStyle;
        private Texture2D shade;

        private bool Host => mode != "client";
        private static int Players => PlayerRegistry.All.Count;
        private static Transform Self => GameServices.LocalBody?.Root;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            string[] args = Environment.GetCommandLineArgs();
            string role = Arg(args, "-netsmoke");
            if (role == null) return;
            var smoke = new GameObject("NetSmoke").AddComponent<NetSmoke>();
            DontDestroyOnLoad(smoke.gameObject);
            smoke.mode = role;
            if (ushort.TryParse(Arg(args, "-port"), out ushort wanted)) smoke.port = wanted;
            smoke.film = Arg(args, "-film");
            smoke.shots = Arg(args, "-shots");
            smoke.places = Arg(args, "-places");
            smoke.folder = Arg(args, "-out") ?? smoke.film ?? smoke.shots ?? Path.Combine(Application.persistentDataPath, "NetSmoke");
        }

        private static string Arg(string[] args, string name)
        {
            int at = Array.IndexOf(args, name);
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        }

        private IEnumerator Start()
        {
            Application.logMessageReceived += OnLog;
            Directory.CreateDirectory(folder);
            path = Path.Combine(folder, mode + ".txt");
            File.WriteAllText(path, "START " + mode + " port " + port + " Unity " + Application.unityVersion + "\n");
            began = Time.realtimeSinceStartup;
            yield return Until(() => (connection = GameServices.Connection as ConnectionManager) != null, 20f,
                "the connection manager exists");
            if (!failed)
            {
                connection.Port = port;
                connection.ListenAddress = Address;
                StartCoroutine(Ticker());
                if (mode == "photo") yield return PhotoScript();
                else if (film != null)
                {
                    StartFilm();
                    yield return Host ? HostShow() : ClientShow();
                    recording = false;
                }
                else yield return Host ? HostScript() : ClientScript();
            }
            yield return Wait(.5f);
            Write("END errors " + errors);
            yield return null;
            Application.Quit(errors == 0 ? 0 : 1);
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            if (shade) Destroy(shade);
        }

        // ---------- the test: two instances check each other ----------

        private IEnumerator HostScript()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Until(() => Players == 2, 90f, "the host sees 2 players");
            if (failed) yield break;
            yield return Duel(0, 1);
            if (failed) yield break;

            yield return Until(() => Players == 1, 60f, "the client left and the host sees 1 player");
            if (failed) yield break;
            int before = errors;
            yield return Wait(3f);
            Check(Players == 1 && InLobby() && errors == before, "the host keeps running alone, players " + Players);

            yield return Until(() => Players == 2, 60f, "the client is back and the host sees 2 players");
            if (failed) yield break;
            yield return Wait(2f);
            Check(Flat(OtherPosition(), Place(1)) < Near, "the returning client stands on lobby place 1, seen at " + Text(OtherPosition()));
            yield return Shoot("host_2_rejoined");
            // The client finishes its own checks before the host goes away.
            yield return Wait(5f);
            Step("the host quits now");
        }

        private IEnumerator ClientScript()
        {
            yield return Join("first join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2, 30f, "the client stands in the lobby and sees 2 players");
            if (failed) yield break;
            yield return Duel(1, 0);
            if (failed) yield break;
            // The host takes its own screenshot of this player first.
            yield return Wait(3f);

            Step("the client leaves");
            connection.Leave();
            yield return Until(InMenu, 15f, "the client is back in the menu after leaving");
            Check(Players == 0, "no players are registered in the menu, players " + Players);
            Check(string.IsNullOrEmpty(connection.Message), "leaving on purpose shows no error, message \"" + connection.Message + "\"");
            yield return Wait(4f);

            yield return Join("second join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2, 30f, "the client is in the lobby again and sees 2 players");
            if (failed) yield break;
            yield return Wait(1.5f);
            Check(Self && Flat(Self.position, Place(1)) < Near, "the client got lobby place 1 again");
            yield return Shoot("client_2_rejoined");

            yield return Until(InMenu, 60f, "the host quit and the client is back in the menu");
            Check(connection.Message == ConnectionManager.Lost, "the menu says the connection was lost, message \"" + connection.Message + "\"");
            Check(Players == 0, "no players are registered after the host quit, players " + Players);
            // A late exception from the lost connection would still be counted.
            yield return Wait(1.5f);
        }

        private IEnumerator Join(string label)
        {
            for (int attempt = 1; attempt <= 6 && !failed; attempt++)
            {
                yield return Until(() => connection.State == ConnectionManager.Phase.Menu && !connection.Busy, 15f,
                    label + ": the menu is ready, attempt " + attempt);
                if (failed) yield break;
                var joining = connection.JoinAsync(Address);
                yield return new WaitUntil(() => joining.IsCompleted);
                if (joining.Result)
                {
                    Step("ok: " + label + " connected");
                    yield break;
                }
                Step(label + ": attempt " + attempt + " did not connect, message \"" + connection.Message + "\"");
                yield return Wait(2f);
            }
            if (!failed) Fail(label + " did not connect");
            failed = true;
        }

        // Both sides run this at the same time: go to two known points and watch the other one reach its points.
        // Nobody leaves a point before it has seen the other side arrive and has waited a moment, so the two
        // instances stay in step without a shared clock.
        private IEnumerator Duel(int mine, int theirs)
        {
            for (int i = 0; i < Moves.Length; i++)
            {
                yield return Wait(1.5f);
                var target = Place(mine) + Offset(mine, i);
                GameServices.LocalBody?.Teleport(target, -90f);
                Step("moved to point " + (i + 1) + " " + Text(target));
                var expected = Place(theirs) + Offset(theirs, i);
                yield return Until(() => Flat(OtherPosition(), expected) < Near, 30f,
                    "the other player is seen at its point " + (i + 1) + " " + Text(expected));
                if (failed) yield break;
            }
            yield return Wait(1f);
            var last = Place(mine) + Offset(mine, Moves.Length - 1);
            Check(Self && Flat(Self.position, last) < Near, "this player stands on its own last point " + Text(last));
            yield return Shoot(mode + "_1_other");
        }

        // Turns to the other player and saves what the camera sees.
        private IEnumerator Shoot(string name)
        {
            var body = GameServices.LocalBody;
            var other = Other();
            if (body == null || other == null || !body.Eyes)
            {
                Fail("nobody to look at for screenshot " + name);
                yield break;
            }
            Vector3 d = other.Body.position + Vector3.up - body.Eyes.transform.position;
            body.LookAt(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg);
            yield return Wait(.6f);
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return Wait(.6f);
            Step("screenshot " + name + ", the other player is " + d.magnitude.ToString("0.0", Plain) + " m away at " + Text(other.Body.position));
        }

        // ---------- the show: the same two instances, walking for real, saved frame by frame ----------

        private void StartFilm()
        {
            // The window of one of the two instances is always in the background. Input must still reach it.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            keys = InputSystem.AddDevice<Keyboard>("NetSmoke keyboard");
            mouse = InputSystem.AddDevice<Mouse>("NetSmoke mouse");
            recording = true;
            StartCoroutine(Record());
        }

        private IEnumerator HostShow()
        {
            caption = Starts;
            yield return Wait(2.5f);
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Wait(1.2f);
            // Steps aside and looks at the place where the second player will appear.
            yield return WalkTo(At(HostWait));
            yield return Face(Place(1));
            yield return Until(() => Players == 2, 90f, "the host sees 2 players");
            if (failed) yield break;

            caption = Joins;
            yield return Watch(() => false, 3f);
            caption = Walks;
            foreach (var step in HostRound)
            {
                yield return WalkTo(At(step));
                yield return Watch(() => false, .4f);
            }
            // Now the client walks its round and the host turns after it.
            var clientDone = At(ClientRound[ClientRound.Length - 1]);
            yield return Watch(() => Flat(OtherPosition(), clientDone) < 1f, 40f);
            Check(Flat(OtherPosition(), clientDone) < 1f, "the host saw the client finish its round, client at " + Text(OtherPosition()));
            yield return Watch(() => false, .8f);
            yield return Snap("02_host_sees_client");
            yield return WalkTo(At(HostEnd));
            yield return Watch(() => Players < 2, 40f);
            Check(Players == 1, "the client left and the host sees 1 player");

            caption = Leaves;
            yield return Wait(.8f);
            yield return WalkTo(At(HostWait));
            yield return Face(Place(1));
            Check(InLobby() && Players == 1, "the host keeps playing alone, players " + Players);
            yield return Until(() => Players == 2, 60f, "the client is back and the host sees 2 players");
            if (failed) yield break;

            caption = Returns;
            yield return Watch(() => false, 3.5f);
            Check(Flat(OtherPosition(), Place(1)) < Near, "the returning client stands on lobby place 1, seen at " + Text(OtherPosition()));
            caption = Quits;
            yield return Wait(1.2f);
            connection.Leave();
            yield return Until(InMenu, 15f, "the host is back in the menu");
            yield return Wait(4f);
        }

        private IEnumerator ClientShow()
        {
            caption = Starts;
            // The menu stays on screen while the host starts its game and walks to its waiting place.
            yield return Wait(8.5f);
            caption = Joins;
            yield return Join("first join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2, 30f, "the client stands in the lobby and sees 2 players");
            if (failed) yield break;
            yield return Watch(() => false, 3f);

            caption = Walks;
            // The host walks first and the client turns after it.
            var hostDone = At(HostRound[HostRound.Length - 1]);
            yield return Watch(() => Flat(OtherPosition(), hostDone) < 1f, 40f);
            Check(Flat(OtherPosition(), hostDone) < 1f, "the client saw the host finish its round, host at " + Text(OtherPosition()));
            yield return Watch(() => false, .6f);
            foreach (var step in ClientRound)
            {
                yield return WalkTo(At(step));
                yield return Watch(() => false, .4f);
            }
            yield return Watch(() => false, .8f);
            yield return Snap("03_client_sees_host");
            yield return WalkTo(At(ClientEnd));
            var hostEnd = At(HostEnd);
            yield return Watch(() => Flat(OtherPosition(), hostEnd) < 1.2f, 20f);
            yield return Watch(() => false, 2.5f);

            caption = Leaves;
            yield return Wait(1f);
            connection.Leave();
            yield return Until(InMenu, 15f, "the client is back in the menu after leaving");
            Check(string.IsNullOrEmpty(connection.Message), "leaving on purpose shows no error, message \"" + connection.Message + "\"");
            // The menu stays on screen while the host walks on alone.
            yield return Wait(5.5f);

            caption = Returns;
            yield return Join("second join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2, 30f, "the client is in the lobby again and sees 2 players");
            if (failed) yield break;
            // Looks at the host until the host quits.
            yield return Watch(InMenu, 40f);
            caption = Quits;
            Check(InMenu(), "the host quit and the client is back in the menu");
            Check(connection.Message == ConnectionManager.Lost, "the menu says the connection was lost, message \"" + connection.Message + "\"");
            yield return Wait(4.5f);
        }

        // Walks to a point the way a player does: the mouse turns, W walks. Antek's movement code does the rest.
        private IEnumerator WalkTo(Vector3 point)
        {
            yield return Grab();
            float end = Time.realtimeSinceStartup + 10f;
            while (Self && Flat(Self.position, point) > .35f && Time.realtimeSinceStartup < end)
            {
                Vector3 d = point - Self.position;
                float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                Turn(yaw);
                Walk(Mathf.Abs(Mathf.DeltaAngle(Self.eulerAngles.y, yaw)) < 25f);
                yield return null;
            }
            Walk(false);
            Check(Self && Flat(Self.position, point) <= .7f, "walked to " + Text(point) + ", now at " + (Self ? Text(Self.position) : "nowhere"));
        }

        // Turns on the spot until the player looks towards a point.
        private IEnumerator Face(Vector3 point)
        {
            yield return Grab();
            float end = Time.realtimeSinceStartup + 4f;
            while (Self && Time.realtimeSinceStartup < end)
            {
                Vector3 d = point - Self.position;
                float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(Self.eulerAngles.y, yaw)) < 1.5f) break;
                Turn(yaw);
                yield return null;
            }
        }

        // Stands and keeps turning towards the other player.
        private IEnumerator Watch(Func<bool> until, float seconds)
        {
            yield return Grab();
            float end = Time.realtimeSinceStartup + seconds;
            while (!until() && Time.realtimeSinceStartup < end)
            {
                var other = Other();
                if (other != null && Self)
                {
                    Vector3 d = other.Body.position - Self.position;
                    if (d.sqrMagnitude > .04f) Turn(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
                }
                yield return null;
            }
        }

        // One frame of turning, through the simulated mouse.
        private void Turn(float yaw)
        {
            float step = Mathf.MoveTowardsAngle(0f, Mathf.DeltaAngle(Self.eulerAngles.y, yaw), TurnSpeed * Time.deltaTime);
            InputSystem.QueueDeltaStateEvent(mouse.delta, new Vector2(step / DegreesPerPixel, 0f));
        }

        private void Walk(bool on)
        {
            if (on == walking) return;
            walking = on;
            InputSystem.QueueStateEvent(keys, on ? new KeyboardState(Key.W) : new KeyboardState());
        }

        // A player clicks into the window before the game takes the mouse. Needed again whenever the window lost focus.
        private IEnumerator Grab()
        {
            if (Cursor.lockState == CursorLockMode.Locked) yield break;
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
        }

        // Saves the picture of this window many times a second. The frame number comes from the clock of the
        // computer, so the frames of the two instances can be put side by side later.
        private IEnumerator Record()
        {
            string frames = Path.Combine(film, mode);
            Directory.CreateDirectory(frames);
            var endOfFrame = new WaitForEndOfFrame();
            long last = -1;
            while (recording)
            {
                yield return endOfFrame;
                long index = (long)((DateTime.UtcNow - Epoch).TotalSeconds * FilmFps);
                if (index == last) continue;
                last = index;
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(frames, "f_" + index + ".jpg"), shot.EncodeToJPG(88));
                Destroy(shot);
            }
        }

        // Role in a corner and one line about the current step, so the film explains itself.
        private void OnGUI()
        {
            if (film == null || Event.current.type != EventType.Repaint) return;
            if (roleStyle == null)
            {
                shade = new Texture2D(1, 1);
                shade.SetPixel(0, 0, new Color(0f, 0f, 0f, .72f));
                shade.Apply();
                roleStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                roleStyle.normal.textColor = new Color(1f, .8f, .35f);
                captionStyle = new GUIStyle(roleStyle) { fontSize = 22 };
                captionStyle.normal.textColor = Color.white;
            }
            float scale = Screen.height / 540f;
            var saved = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            var corner = new Rect(width - 132f, 10f, 122f, 34f);
            GUI.DrawTexture(corner, shade);
            GUI.Label(corner, Host ? "HOST" : "CLIENT", roleStyle);
            if (caption.Length > 0)
            {
                float wide = Mathf.Min(width - 300f, captionStyle.CalcSize(new GUIContent(caption)).x + 40f);
                var bar = new Rect(width / 2f - wide / 2f, 54f, wide, 38f);
                GUI.DrawTexture(bar, shade);
                GUI.Label(bar, caption, captionStyle);
            }
            GUI.matrix = saved;
        }

        // ---------- photos: one instance, the menu and a list of places ----------

        private IEnumerator PhotoScript()
        {
            yield return Wait(2f);
            yield return Snap("01_menu");
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Wait(2f);
            if (places == null || !File.Exists(places)) yield break;
            foreach (string row in File.ReadAllLines(places))
            {
                string[] part = row.Split('|');
                if (part.Length != 6) continue;
                float Number(int i) => float.Parse(part[i], Plain);
                var from = new Vector3(Number(1), Number(2) + 1.5f, Number(3));
                bool floor = Physics.Raycast(from, Vector3.down, out var hit, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                GameServices.LocalBody.Teleport(floor ? hit.point + Vector3.up * .05f : from, Number(4));
                yield return Wait(.4f);
                GameServices.LocalBody.LookAt(Number(4), Number(5));
                yield return Wait(1.4f);
                yield return Snap(part[0]);
                Step("photo " + part[0] + " from " + Text(Self.position) + (floor ? "" : " (no floor found below the place)"));
            }
            connection.Leave();
        }

        // Saves a named screenshot next to the others, if a folder for them was given.
        private IEnumerator Snap(string name)
        {
            if (shots == null) yield break;
            Directory.CreateDirectory(shots);
            ScreenCapture.CaptureScreenshot(Path.Combine(shots, name + ".png"));
            yield return Wait(.4f);
            Step("screenshot " + name);
        }

        // ---------- helpers ----------

        // Once per second: how many players this side knows and where it sees each of them.
        private IEnumerator Ticker()
        {
            while (true)
            {
                var self = Self;
                Write("t " + (Time.realtimeSinceStartup - began).ToString("0.0", Plain) + " players " + Players + " " +
                      string.Join(" ", PlayerRegistry.All.Where(p => p.Body).Select(p =>
                          "[" + p.ClientId + (p.Body == self ? " me " : " ") + Text(p.Body.position) + "]")));
                yield return new WaitForSecondsRealtime(1f);
            }
        }

        private static bool InLobby() =>
            GameServices.LocalBody != null && GameServices.World != null && GameServices.World.Ready;

        private bool InMenu() =>
            GameServices.LocalBody == null && connection.State == ConnectionManager.Phase.Menu &&
            (GameServices.World == null || !GameServices.World.Ready);

        private static IPlayer Other()
        {
            var self = Self;
            return PlayerRegistry.All.FirstOrDefault(p => p.Body && p.Body != self);
        }

        private static Vector3 OtherPosition()
        {
            var other = Other();
            return other != null ? other.Body.position : new Vector3(0f, -9999f, 0f);
        }

        private static Vector3 Place(int slot)
        {
            var position = Vector3.zero;
            GameServices.World?.GetLobbySpawn(slot, out position, out _);
            return position;
        }

        private static Vector3 Offset(int slot, int move) =>
            new Vector3(Moves[move].x, 0f, slot == 0 ? -Moves[move].z : Moves[move].z);

        // A point of the show: steps away from lobby place 0.
        private static Vector3 At(Vector2 step) => Place(0) + new Vector3(step.x, 0f, step.y);

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private static string Text(Vector3 v) =>
            "(" + v.x.ToString("0.00", Plain) + ", " + v.y.ToString("0.00", Plain) + ", " + v.z.ToString("0.00", Plain) + ")";

        private static IEnumerator Wait(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
        }

        private IEnumerator Until(Func<bool> condition, float timeout, string what)
        {
            float end = Time.realtimeSinceStartup + timeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end)
                {
                    Fail("timed out after " + timeout.ToString("0", Plain) + " s waiting until " + what);
                    failed = true;
                    yield break;
                }
                yield return null;
            }
            Step("ok: " + what);
        }

        private void Check(bool ok, string what)
        {
            if (ok) Step("ok: " + what);
            else Fail(what);
        }

        private void Fail(string what)
        {
            errors++;
            Step("FAIL " + what);
        }

        private void Step(string line) =>
            Write((Time.realtimeSinceStartup - began).ToString("0.0", Plain) + " " + line);

        private void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            errors++;
            Write("ERROR " + type + ": " + message + "\n" + stack);
        }

        private void Write(string line)
        {
            if (path != null) File.AppendAllText(path, line + "\n");
        }
    }
}
