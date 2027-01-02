using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MineYourBusiness.Player;
using Unity.Collections;
using Unity.Netcode;
using Unity.Services.Vivox;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // Talking to the crew. Vivox carries the sound and makes it quieter with the distance; this script says who talks
    // from where, opens and closes the microphone, and tells the host how loud the player is, so the monster hears it.
    //   Who talks to whom: the host makes up the name of a secret channel and hands it to everybody in its game. It
    //   works in internet games and in local ones, as long as there is a way to the internet for the voice itself.
    //   When: from the second player on. Alone the microphone stays closed and nothing is sent anywhere.
    //   The dead: they hear the living where they watch, but only the other dead hear them.
    // ConnectionManager puts it on its own object. A game without voice is a normal game: errors end up on the small
    // panel (VoicePanel) and the script tries again later.
    [DisallowMultipleComponent]
    public sealed class VoiceChat : MonoBehaviour
    {
        public enum Status { Idle, Connecting, On, Failed }

        private const string AskRoom = "voice?", TellRoom = "voice!";
        private const float HeadHeight = 1.55f;

        public static VoiceChat Instance { get; private set; }

        public Status State { get; private set; }
        // V switched the open microphone off.
        public bool Muted { get; private set; }
        // The microphone is open right now.
        public bool Talking { get; private set; }
        // 0-1: how loud the own voice is, as the monster counts it.
        public float Level { get; private set; }
        // Tests only: moves the own voice away without moving the player. ForceSilence keeps the real microphone out.
        public Vector3 TestOffset { get; set; }
        public static bool ForceSilence { get; set; }
        // Tests only: a loudness to use in place of Vivox's, which stays at 0 while the microphone is kept out.
        public float? TestEnergy { get; set; }
        public string Channel => joined != null ? channel : null;

        private ConnectionManager connection;
        private NetworkManager manager;
        private CustomMessagingManager post;
        private string room;             // the name the host gave out
        private string joined, channel;  // which stay in which game the channel belongs to, and its name
        private bool ghost;              // transmitting to the dead
        private bool working, initialized;
        private int failures;
        private float nextTry, nextAsk, nextPlace, nextRock, nextReport, peak;
        private bool? micClosed;
        private int hearSet = int.MinValue, speakSet = int.MinValue;
        private string deviceSet = "";
        private readonly Dictionary<VivoxParticipant, int> volumes = new();
        private VoicePanel panel;

        private void Awake()
        {
            Instance = this;
            connection = GetComponent<ConnectionManager>();
            manager = GetComponent<NetworkManager>();
            panel = new VoicePanel(this);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            panel.Free();
            if (joined != null) Leave();
        }

        private async void Leave()
        {
            try
            {
                await VivoxService.Instance.LogoutAsync();
            }
            catch (Exception)
            {
                // The game is closing. Vivox drops the player by itself.
            }
        }

        private static bool Alive => GameServices.LocalBody?.Root is { } root && root &&
            (!root.TryGetComponent<IPlayer>(out var me) || me.IsAlive);

        // Changes with every stay in a game, so a player who comes back gets a fresh session.
        private string Wanted
        {
            get
            {
                if (connection.DirectOnly || VoiceOptions.Mode == TalkMode.Off || room == null) return null;
                if (connection.State != ConnectionManager.Phase.Playing || !manager.IsConnectedClient) return null;
                return joined == null && PlayerRegistry.All.Count < 2 ? null : room + "#" + manager.LocalClientId;
            }
        }

        private void Update()
        {
            Room();
            // The voice line broke for good (no internet for a while): start over.
            if (joined != null && !working && !VivoxService.Instance.IsLoggedIn) joined = null;
            string want = Wanted;
            if (want == null && joined == null && !working)
            {
                State = Status.Idle;
                failures = 0;
                nextTry = 0f;
                if (connection.State != ConnectionManager.Phase.Playing) Muted = false;
            }
            else if (!working && Time.unscaledTime >= nextTry && (want != joined || joined != null && ghost == Alive)) Work(want);
            Microphone();
            if (State == Status.On)
            {
                Volumes();
                Places();
                Report();
            }
            else Level = 0f;
        }

        private void LateUpdate() => panel.Tick();
        private void OnGUI() => panel.Draw();

        // ---------- the name of the channel ----------

        private void Room()
        {
            if (connection.State != ConnectionManager.Phase.Playing || manager.CustomMessagingManager == null)
            {
                room = null;
                post = null;
                return;
            }
            if (post != manager.CustomMessagingManager)
            {
                post = manager.CustomMessagingManager;
                room = manager.IsServer ? "myb-" + Guid.NewGuid().ToString("N") : null;
                nextAsk = 0f;
                if (manager.IsServer) post.RegisterNamedMessageHandler(AskRoom, Asked);
                else post.RegisterNamedMessageHandler(TellRoom, Told);
            }
            if (room != null || manager.IsServer || Time.unscaledTime < nextAsk) return;
            nextAsk = Time.unscaledTime + 2f;
            using var letter = new FastBufferWriter(1, Allocator.Temp);
            letter.WriteValueSafe((byte)1);
            post.SendNamedMessage(AskRoom, NetworkManager.ServerClientId, letter);
        }

        private void Asked(ulong sender, FastBufferReader letter)
        {
            if (room == null || !manager.IsServer) return;
            using var answer = new FastBufferWriter(128, Allocator.Temp);
            answer.WriteValueSafe(room, true);
            post.SendNamedMessage(TellRoom, sender, answer);
        }

        private void Told(ulong sender, FastBufferReader letter)
        {
            if (sender != NetworkManager.ServerClientId) return;
            letter.ReadValueSafe(out string name, true);
            if (name.StartsWith("myb-", StringComparison.Ordinal) && name.Length == 36) room = name;
        }

        // ---------- the way to Vivox, one step at a time ----------

        // Brings the session to what is wanted now. Only one of these runs at a time; what changes meanwhile is
        // picked up by the next one.
        private async void Work(string want)
        {
            working = true;
            try
            {
                if (want != joined)
                {
                    if (joined != null) await SignOut();
                    if (want != null) await Join(want);
                }
                else await Cross(!Alive);
                failures = 0;
            }
            catch (Exception e)
            {
                failures++;
                State = Status.Failed;
                nextTry = Time.unscaledTime + Mathf.Min(120f, 10f * failures * failures);
                Debug.LogWarning("Voice: " + e.GetType().Name + ": " + e.Message);
                try
                {
                    await SignOut();
                }
                catch (Exception)
                {
                    // The next try signs out first.
                }
                State = Status.Failed;
            }
            finally
            {
                working = false;
            }
        }

        private async Task Join(string want)
        {
            State = Status.Connecting;
            string name = room;
            string number = manager.LocalClientId.ToString();
            await AskForMicrophone();
            await OnlineServices.SignIn();
            var vivox = VivoxService.Instance;
            if (!initialized)
            {
                await OnlineServices.InTime(vivox.InitializeAsync(new VivoxConfigurationOptions
                {
                    // Windows would turn the sounds of the game down while somebody talks.
                    DisableAudioDucking = true, ForceCaptureSilence = ForceSilence
                }));
                initialized = true;
            }
            if (vivox.IsLoggedIn) await OnlineServices.InTime(vivox.LogoutAsync());
            // The display name carries the player's number in this game, so everybody knows whose voice it is.
            await OnlineServices.InTime(vivox.LoginAsync(new LoginOptions
            {
                DisplayName = number, ParticipantUpdateFrequency = ParticipantPropertyUpdateFrequency.FivePerSecond
            }));
            if (!vivox.IsLoggedIn) throw new InvalidOperationException("Vivox did not log in");
            // Players without headphones would send the others their own voices back.
            vivox.EnableAcousticEchoCancellation();
            vivox.MuteInputDevice();
            micClosed = true;
            var rules = VoiceSettings.Current;
            await OnlineServices.InTime(vivox.JoinPositionalChannelAsync(name, ChatCapability.AudioOnly,
                new Channel3DProperties(rules.audibleDistance, rules.fullDistance, rules.fade, AudioFadeModel.ExponentialByDistance),
                new ChannelOptions { MakeActiveChannelUponJoining = true }));
            if (!this) return;
            channel = name;
            joined = want;
            ghost = false;
            hearSet = speakSet = int.MinValue;
            deviceSet = "";
            nextPlace = 0f;
            volumes.Clear();
            State = Status.On;
        }

        // Over to the dead, or back to the living.
        private async Task Cross(bool dead)
        {
            var vivox = VivoxService.Instance;
            string below = channel + "-dead";
            if (dead)
            {
                if (!vivox.ActiveChannels.ContainsKey(below))
                    await OnlineServices.InTime(vivox.JoinGroupChannelAsync(below, ChatCapability.AudioOnly));
                await OnlineServices.InTime(vivox.SetChannelTransmissionModeAsync(TransmissionMode.Single, below));
            }
            else
            {
                await OnlineServices.InTime(vivox.SetChannelTransmissionModeAsync(TransmissionMode.Single, channel));
                if (vivox.ActiveChannels.ContainsKey(below)) await OnlineServices.InTime(vivox.LeaveChannelAsync(below));
            }
            ghost = dead;
        }

        private async Task SignOut()
        {
            joined = null;
            ghost = false;
            State = Status.Idle;
            if (initialized && VivoxService.Instance.IsLoggedIn) await OnlineServices.InTime(VivoxService.Instance.LogoutAsync());
        }

        // ---------- the microphone ----------

        // A Mac asks the player once, and a microphone opened before the answer stays silent. Without the permission, or
        // without an answer for a minute, the voice goes on: the others are still heard.
        private static async Task AskForMicrophone()
        {
            if (Application.platform != RuntimePlatform.OSXPlayer || Application.HasUserAuthorization(UserAuthorization.Microphone)) return;
            var asked = Application.RequestUserAuthorization(UserAuthorization.Microphone);
            float end = Time.realtimeSinceStartup + 60f;
            while (!asked.isDone && Time.realtimeSinceStartup < end) await Task.Yield();
            Debug.Log("Voice: microphone allowed: " + Application.HasUserAuthorization(UserAuthorization.Microphone));
        }

        private void Microphone()
        {
            var keys = Keyboard.current;
            var key = keys?[CaveTest.Binds.Of(Key.V)];
            var body = GameServices.LocalBody;
            bool typing = Hud.Hidden || CaveTest.Inp.typing;
            if (key != null && key.wasPressedThisFrame && VoiceOptions.Mode == TalkMode.Open && State != Status.Idle && !typing &&
                body is { InputLocked: false }) Muted = !Muted;
            bool open = VoiceOptions.Mode == TalkMode.Push ? key != null && key.isPressed && !typing : !Muted;
            // Between dying and reaching the channel of the dead nobody is heard, so a scream does not give away much.
            Talking = State == Status.On && open && ghost != Alive;
            if (State != Status.On || micClosed == !Talking) return;
            micClosed = !Talking;
            if (Talking) VivoxService.Instance.UnmuteInputDevice();
            else VivoxService.Instance.MuteInputDevice();
        }

        // The microphones Vivox knows. Empty until the voice has been on once.
        public string[] Devices =>
            initialized ? VivoxService.Instance.AvailableInputDevices.Select(d => d.DeviceName).Distinct().ToArray() : Array.Empty<string>();

        // Vivox counts from -50 to 50 around the normal loudness.
        private static int Volume(float k) => k <= .01f ? -50 : Mathf.Clamp(Mathf.RoundToInt(20f * Mathf.Log10(k)), -50, 50);

        private void Volumes()
        {
            var vivox = VivoxService.Instance;
            int hear = Volume(VoiceOptions.Hear * (CaveTest.Options.Live ? CaveTest.Options.Master : 1f)), speak = Volume(VoiceOptions.Speak);
            if (hear != hearSet)
            {
                hearSet = hear;
                vivox.SetOutputDeviceVolume(hear);
                if (hear <= -50) vivox.MuteOutputDevice();
                else vivox.UnmuteOutputDevice();
            }
            if (speak != speakSet) vivox.SetInputDeviceVolume(speakSet = speak);
            if (deviceSet == VoiceOptions.Device) return;
            deviceSet = VoiceOptions.Device;
            var device = vivox.AvailableInputDevices.FirstOrDefault(d => d.DeviceName == deviceSet);
            if (device == null && deviceSet == "") device = vivox.AvailableInputDevices.FirstOrDefault(d => d.DeviceID == "Default System Device");
            if (device != null) Use(device);
        }

        private static async void Use(VivoxInputDevice device)
        {
            try
            {
                await VivoxService.Instance.SetActiveInputDeviceAsync(device);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Voice: could not use the microphone " + device.DeviceName + ": " + e.Message);
            }
        }

        // ---------- where the voices are ----------

        private void Places()
        {
            var body = GameServices.LocalBody;
            var eye = Camera.main ? Camera.main.transform : body?.Root;
            if (body == null || !body.Root || !eye) return;
            float now = Time.unscaledTime;
            if (now >= nextPlace)
            {
                nextPlace = now + .1f;
                VivoxService.Instance.Set3DPosition(body.Root.position + Vector3.up * HeadHeight + TestOffset, eye.position, eye.forward, eye.up, channel);
            }
            if (now < nextRock) return;
            nextRock = now + .4f;
            if (!VivoxService.Instance.ActiveChannels.TryGetValue(channel, out var crew)) return;
            var rules = VoiceSettings.Current;
            // Whoever walked out of earshot and back is a new participant and starts at the normal loudness again.
            foreach (var gone in volumes.Keys.Where(v => !crew.Contains(v)).ToArray()) volumes.Remove(gone);
            foreach (var voice in crew)
            {
                if (voice.IsSelf) continue;
                var speaker = Speaker(voice);
                float wall = speaker ? VoiceWalls.Between(eye.position, speaker.position + Vector3.up * HeadHeight) : 0f;
                // In steps of 4, so a small move does not send Vivox a new number every time.
                int volume = wall <= 0f ? 0 : Mathf.RoundToInt(Mathf.Lerp(rules.behindWall, rules.behindRock, wall / rules.rockMetres) / 4f) * 4;
                if (volumes.TryGetValue(voice, out int was) && was == volume) continue;
                volumes[voice] = volume;
                voice.SetLocalVolume(volume);
            }
        }

        private static Transform Speaker(VivoxParticipant voice)
        {
            if (!ulong.TryParse(voice.DisplayName, out ulong id)) return null;
            foreach (var player in PlayerRegistry.All)
                if (player.ClientId == id) return player.Body;
            return null;
        }

        // Every other voice in the channel of the living. Tests read it.
        public IEnumerable<VivoxParticipant> Voices =>
            State == Status.On && VivoxService.Instance.ActiveChannels.TryGetValue(channel, out var crew)
                ? crew.Where(v => !v.IsSelf) : Enumerable.Empty<VivoxParticipant>();

        // 0-1: how loud another player talks now, whatever the distance does to it. For the mouths of the miners.
        public float LoudnessOf(ulong clientId)
        {
            if (State != Status.On || !VivoxService.Instance.ActiveChannels.TryGetValue(channel, out var crew)) return 0f;
            var rules = VoiceSettings.Current;
            foreach (var voice in crew)
                if (!voice.IsSelf && voice.SpeechDetected && ulong.TryParse(voice.DisplayName, out ulong id) && id == clientId)
                    return Mathf.Max(.15f, Mathf.InverseLerp(rules.quiet, rules.loud, (float)voice.AudioEnergy));
            return 0f;
        }

        // ---------- what the monster hears ----------

        private void Report()
        {
            float level = 0f;
            if (Talking && !ghost && VivoxService.Instance.ActiveChannels.TryGetValue(channel, out var crew))
                foreach (var voice in crew)
                    if (voice.IsSelf && (voice.SpeechDetected || TestEnergy.HasValue))
                        level = Mathf.InverseLerp(VoiceSettings.Current.quiet, VoiceSettings.Current.loud, TestEnergy ?? (float)voice.AudioEnergy);
            Level = Mathf.Max(level, Mathf.MoveTowards(Level, 0f, Time.unscaledDeltaTime * 2.5f));
            peak = Mathf.Max(peak, level);
            if (Time.unscaledTime < nextReport || peak <= 0f) return;
            nextReport = Time.unscaledTime + .2f;
            var player = manager.LocalClient?.PlayerObject;
            // The host decides what comes of it: PlayerVoice turns the loudness into metres.
            if (player && player.TryGetComponent<PlayerVoice>(out var mouth)) mouth.Report((byte)Mathf.RoundToInt(peak * 255f));
            peak = 0f;
        }
    }
}
