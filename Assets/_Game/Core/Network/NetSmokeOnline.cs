using System;
using System.Collections;
using System.IO;
using System.Linq;
using Unity.Services.Vivox;
using Unity.Services.Vivox.AudioTaps;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // -online: two windows play through the internet, although they stand on one desk.
    //   The host opens a line and writes the code down, the client first tries a code that does not exist and then the
    //   real one. Then voice: the client's microphone is a sound file, and the host measures how loud it arrives while
    //   the client seems to walk away, whether the monster would hear it, and that the dead are not heard.
    // The real microphones are never opened (VoiceChat.ForceSilence) and nothing comes out of the loudspeakers.
    public sealed partial class NetSmoke
    {
        private static readonly float[] Distances = { 1f, 4f, 10f, 25f };
        private bool onlineRun;

        // Measures what a Vivox audio tap delivers, and passes on silence.
        private sealed class VoiceMeter : MonoBehaviour
        {
            private readonly object gate = new();
            private double power;
            private long samples;

            private void OnAudioFilterRead(float[] data, int channels)
            {
                double sum = 0;
                for (int i = 0; i < data.Length; i++)
                {
                    sum += data[i] * data[i];
                    data[i] = 0f;
                }
                lock (gate)
                {
                    power += sum;
                    samples += data.Length;
                }
            }

            // Root mean square since the last call.
            public float Take()
            {
                lock (gate)
                {
                    float level = samples == 0 ? 0f : Mathf.Sqrt((float)(power / samples));
                    power = 0;
                    samples = 0;
                    return level;
                }
            }
        }

        // The sound of the whole channel as Vivox would play it, so after the fading with the distance. (The tap of a
        // single participant gives the sound as it came from the network, always at full strength.)
        private static VoiceMeter Listen(string channel)
        {
            var ear = new GameObject("Voice test");
            ear.SetActive(false);
            var tap = ear.AddComponent<VivoxChannelAudioTap>();
            tap.ChannelName = channel;
            // The tests turn the whole game down, and Unity then skips what nobody can hear. The meter swallows the sound itself.
            ear.GetComponent<AudioSource>().ignoreListenerVolume = true;
            var meter = ear.AddComponent<VoiceMeter>();
            ear.SetActive(true);
            return meter;
        }

        private static string At(float distance) => "at" + distance.ToString("0", Plain);

        // What VoiceWalls makes of the lobby: free sight across the square, a wall between two halls, the floor of the
        // gallery. The square is an octagon around the lift, the fronts of the houses stand 22 m from its middle.
        private void LobbyWalls()
        {
            const float ear = 1.6f;
            var world = GameServices.World;
            var ring = new Vector3[8];
            for (int i = 0; i < 8; i++) ring[i] = Quaternion.Euler(0f, 22.5f + 45f * i, 0f) * Vector3.forward * 12f + Vector3.up * ear;
            int free = 0, asked = 0;
            void Open(string what, Vector3 a, Vector3 b)
            {
                float wall = VoiceWalls.Between(a, b);
                asked++;
                if (wall <= 0f) free++;
                else Step("walls: " + what + " " + Text(a) + " to " + Text(b) + " has " + wall.ToString("0.00", Plain) + " m in the way");
            }
            for (int i = 0; i < 8; i++) Open("around the square,", ring[i], ring[(i + 1) % 8]);
            for (int slot = 0; slot < 4; slot++)
            {
                world.GetLobbySpawn(slot, out var stand, out _);
                stand.y += ear;
                Open("start place " + slot + ",", stand, ring.OrderBy(p => (p - stand).sqrMagnitude).First());
            }
            Check(free == asked, "walls: the open square is open, " + free + " of " + asked + " lines");
            // Straight over the lift. Its frame may stand there, so this is only written down.
            for (int i = 0; i < 4; i++)
                Step("walls: over the lift " + VoiceWalls.Between(ring[i], ring[i + 4]).ToString("0.00", Plain) + " m");

            // Above the furniture, where nothing but the wall of the hall is in the way.
            if (world.GetLobbyPlace(LobbyPlaces.Bar, out var bar, out _) && world.GetLobbyPlace(LobbyPlaces.Casino, out var casino, out _))
            {
                float wall = VoiceWalls.Between(bar + Vector3.up * 3.3f, casino + Vector3.up * 3.3f);
                Check(wall > 0f, "walls: the bar and the casino have a wall between them, " + wall.ToString("0.00", Plain) + " m");
            }
            else Check(false, "walls: the lobby knows the bar and the casino");
            var below = new Vector3(15f, ear, -15f);
            float floor = VoiceWalls.Between(below, below + Vector3.up * 4.24f);
            Check(floor > 0f, "walls: the gallery has a floor, " + floor.ToString("0.00", Plain) + " m");
        }

        private IEnumerator VoiceOn()
        {
            var voice = VoiceChat.Instance;
            yield return Until(() => voice.State is VoiceChat.Status.On or VoiceChat.Status.Failed, 90f, "voice: Vivox answered");
            Check(voice.State == VoiceChat.Status.On, "voice: in the channel, state " + voice.State);
            if (voice.State != VoiceChat.Status.On) failed = true;
        }

        private IEnumerator OnlineHost()
        {
            VoiceChat.ForceSilence = true;
            float start = Time.realtimeSinceStartup;
            var opening = connection.OpenLineAsync();
            Check(connection.Opening, "online: the line is being opened");
            yield return new WaitUntil(() => opening.IsCompleted);
            Step("online: answer after " + (Time.realtimeSinceStartup - start).ToString("0.0", Plain) + " s, message \"" + connection.Message + "\"");
            Check(opening.Result, "online: Relay gave the host a line");
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "online: the host started");
            if (!hosting.Result) yield break;
            // Without a line the rest still runs over the local address, so one broken service does not hide the other.
            if (opening.Result)
            {
                Check(connection.Online && ConnectionManager.LooksLikeCode(connection.JoinCode), "online: the host has a code");
                Write("CODE " + connection.JoinCode);
            }
            else Write("CODE " + Address);
            string firstCode = connection.JoinCode;
            var voice = VoiceChat.Instance;
            yield return Until(InLobby, 60f, "online: the host stands in the lobby");
            if (failed) yield break;
            yield return Wait(1f);
            Check(voice.State == VoiceChat.Status.Idle, "voice: alone the microphone stays closed, state " + voice.State);
            LobbyWalls();
            yield return Until(() => Players == 2, 120f, "online: the client is in the lobby");
            if (failed) yield break;

            // ---------- voice ----------
            voice.TestOffset = Vector3.zero;
            int heard = 0;
            float widest = 0f;
            Action<NoiseInfo> ear = noise =>
            {
                if (noise.Kind != NoiseKind.Voice) return;
                heard++;
                widest = Mathf.Max(widest, noise.Radius);
            };
            GameEvents.NoiseMade += ear;
            yield return VoiceOn();
            if (failed) yield break;
            yield return Until(() => voice.Voices.Any(), 30f, "voice: the client is in the same channel");
            if (failed) yield break;
            string number = voice.Voices.First().DisplayName;
            Check(number == Other().ClientId.ToString(), "voice: it knows whose voice it is, number " + number);
            // Nothing may come out of the loudspeakers: Vivox plays to a device that does not exist, or, if the sound then
            // stops altogether, to a muted one.
            var vivox = VivoxService.Instance;
            var real = vivox.ActiveOutputDevice;
            var nowhere = vivox.AvailableOutputDevices.FirstOrDefault(d => d.DeviceName == "No Device" || d.DeviceID == "No Device");
            vivox.MuteOutputDevice();
            if (nowhere != null)
            {
                var switching = vivox.SetActiveOutputDeviceAsync(nowhere);
                yield return new WaitUntil(() => switching.IsCompleted);
                if (switching.IsFaulted) nowhere = null;
                else vivox.UnmuteOutputDevice();
            }
            Step("voice: the test plays to " + (nowhere != null ? "no device" : "a muted device"));
            var meter = Listen(voice.Channel);
            var levels = new float[Distances.Length];
            Mark("listening");
            for (int i = 0; i < Distances.Length; i++)
            {
                string at = At(Distances[i]);
                yield return Until(() => Marked("client", at), 60f, "voice: the client talks " + at);
                if (failed) yield break;
                yield return Wait(1.5f);
                meter.Take();
                yield return Wait(3f);
                levels[i] = meter.Take();
                if (i == 0 && levels[0] <= .003f && nowhere != null)
                {
                    vivox.MuteOutputDevice();
                    var switching = vivox.SetActiveOutputDeviceAsync(real);
                    yield return new WaitUntil(() => switching.IsCompleted);
                    Step("voice: nothing arrives without a device, now to a muted one");
                    yield return Wait(1.5f);
                    meter.Take();
                    yield return Wait(3f);
                    levels[0] = meter.Take();
                }
                // Out of earshot Vivox takes the participant out of the channel, and the old object throws.
                var now = voice.Voices.FirstOrDefault();
                Step("voice: " + at + " m loudness " + levels[i].ToString("0.0000", Plain) + (now == null ? ", out of earshot" : ", in the channel"));
                Mark("heard_" + at);
            }
            Check(levels[0] > .003f, "voice: close by the client is heard");
            Check(levels[1] < levels[0] * .6f && levels[2] < levels[0] * .15f, "voice: it gets quieter with the distance");
            Check(levels[3] < levels[0] * .05f, "voice: far away there is silence");
            yield return Until(() => Marked("client", "near"), 30f, "voice: the client is close by again");
            yield return Until(() => voice.Voices.Any(), 30f, "voice: and in the channel");
            if (failed) yield break;
            yield return Wait(1.5f);
            meter.Take();
            heard = 0;
            widest = 0f;
            yield return Wait(3f);
            float near = meter.Take();
            Check(near > levels[0] * .5f, "voice: it is as loud as before, loudness " + near.ToString("0.0000", Plain));
            // The loudness is made up here (TestEnergy). That Vivox measures a real microphone, only a person can check.
            Check(heard > 3 && widest > 1f, "voice: the monster hears it, " + heard + " noises, up to " + widest.ToString("0.0", Plain) + " m");

            // ---------- a wall between the two ----------
            var mouth = Other().Body.position + Vector3.up * 1.55f;
            var eye = Camera.main.transform.position;
            Step("voice: between the two " + VoiceWalls.Between(eye, mouth).ToString("0.00", Plain) + " m of wall");
            Check(VoiceWalls.Between(eye, mouth) <= 0f, "voice: nothing stands between the two");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetPositionAndRotation((eye + mouth) / 2f, Quaternion.LookRotation(mouth - eye));
            wall.transform.localScale = new Vector3(6f, 6f, .2f);
            yield return Wait(2f);
            meter.Take();
            yield return Wait(3f);
            float behind = meter.Take();
            Check(behind < near * .4f, "voice: a wall muffles it, loudness " + behind.ToString("0.0000", Plain));
            Destroy(wall);
            yield return Wait(2f);
            meter.Take();
            yield return Wait(3f);
            float open = meter.Take();
            Check(open > near * .5f, "voice: without the wall it is loud again, loudness " + open.ToString("0.0000", Plain));

            // ---------- the dead ----------
            var spot = Other().Body.position;
            Other().ServerKill(DeathCause.Other);
            yield return Until(() => Marked("client", "ghost"), 40f, "voice: the dead client talks to the dead");
            if (failed) yield break;
            yield return Wait(1.5f);
            meter.Take();
            heard = 0;
            yield return Wait(3f);
            float dead = meter.Take();
            Check(dead < levels[0] * .05f, "voice: the living do not hear the dead, loudness " + dead.ToString("0.0000", Plain));
            Check(heard == 0, "voice: neither does the monster, " + heard + " noises");
            Other().ServerRevive(spot);
            yield return Until(() => Marked("client", "back"), 40f, "voice: the client is alive and talks to the living again");
            yield return Wait(1.5f);
            meter.Take();
            yield return Wait(3f);
            float again = meter.Take();
            Check(again > .003f, "voice: the client is heard again, loudness " + again.ToString("0.0000", Plain));
            GameEvents.NoiseMade -= ear;
            Mark("voice_done");

            // ---------- away and back with the same code ----------
            yield return Until(() => Players == 1, 60f, "online: the client left");
            yield return Until(() => Players == 2, 90f, "online: the client came back with the same code");
            yield return Until(() => Marked("client", "voice_again"), 90f, "voice: the client has its voice back");
            yield return Until(() => voice.Voices.Any(), 30f, "voice: the host has the client in the channel again");
            yield return Wait(1f);
            connection.Leave();
            yield return Until(() => voice.State == VoiceChat.Status.Idle, 30f, "voice: off after the game");
            if (opening.Result) yield return NewCodes(firstCode);
            yield return Wait(3f);
        }

        // Through the menu: a save hosted over the internet, left and opened again from PLAY, has a new code every time.
        private IEnumerator NewCodes(string last)
        {
            Devices();
            SaveFiles.Folder = Path.Combine(folder, "Saves");
            if (Directory.Exists(SaveFiles.Folder)) foreach (string old in Directory.GetFiles(SaveFiles.Folder)) File.Delete(old);
            SaveFiles.Off = false;
            var save = SaveFiles.New();
            save.lost = 1;
            Check(SaveFiles.Write(save), "codes: a save to play");
            for (int round = 0; round < 2; round++)
            {
                string step = round == 0 ? "codes, HOST GAME: " : "codes, PLAY: ";
                yield return MenuReady();
                if (failed) yield break;
                var front = menu.Front;
                front.Find(round == 0 ? "HOST GAME" : "PLAY");
                front.Do(CaveTest.MainMenu.Cmd.Enter);
                yield return Wait(.5f);
                Check(front.Picked == save.id, step + "the save is chosen, on " + front.Picked);
                front.Do(CaveTest.MainMenu.Cmd.Enter);
                yield return Wait(.5f);
                Check(front.page == CaveTest.MainMenu.Page.Host, step + "the page of the line, page " + front.page);
                if (round == 0)
                {
                    front.Find("INTERNET");
                    front.Do(CaveTest.MainMenu.Cmd.Enter);
                }
                yield return Until(() => connection.Hosting && front.page == CaveTest.MainMenu.Page.Room, 60f, step + "the waiting room is open");
                if (failed) yield break;
                string code = connection.JoinCode;
                Check(connection.Online && ConnectionManager.LooksLikeCode(code) && code != last, step + "a new code, no address");
                yield return Snap("codes_" + round);
                last = code;
                Write("CODE" + round + " " + code);
                yield return Until(() => Players == 2, 150f, step + "the client came in with it");
                if (failed) yield break;
                yield return Wait(2f);
                connection.Leave();
                yield return Until(InMenu, 20f, step + "back in the menu");
            }
        }

        private IEnumerator OnlineClient()
        {
            VoiceChat.ForceSilence = true;
            float wait = Time.realtimeSinceStartup + 90f;
            while (Read("host", "CODE") == null && Time.realtimeSinceStartup < wait) yield return Wait(.5f);
            string code = Read("host", "CODE")?.Trim();
            Check(!string.IsNullOrEmpty(code), "online: the host wrote down its code");
            if (string.IsNullOrEmpty(code)) yield break;
            if (code != Address)
            {
                var wrong = connection.JoinAsync("BBBBBB");
                Check(connection.State == ConnectionManager.Phase.Connecting, "online: calling a wrong code");
                yield return new WaitUntil(() => wrong.IsCompleted);
                Check(!wrong.Result && connection.Message == OnlineServices.NoGame, "online: a wrong code says so, message \"" + connection.Message + "\"");
            }
            // Before the game: making the sound takes a while, and the window stands still meanwhile.
            string sound = Path.Combine(folder, "talk.wav");
            WriteTalk(sound, 40);
            yield return OnlineJoin(code.ToLowerInvariant());
            if (failed) yield break;

            // ---------- voice ----------
            var voice = VoiceChat.Instance;
            float since = Time.realtimeSinceStartup;
            yield return VoiceOn();
            if (failed) yield break;
            Step("voice: on " + (Time.realtimeSinceStartup - since).ToString("0.0", Plain) + " s after both stood in the lobby");
            yield return Until(() => Marked("host", "listening"), 60f, "voice: the host listens");
            if (failed) yield break;
            var vivox = VivoxService.Instance;
            Check(voice.Talking, "voice: the microphone is open");
            vivox.StartAudioInjection(sound);
            foreach (float distance in Distances)
            {
                var ear = Other().Body.position + Vector3.right * distance;
                voice.TestOffset = ear - Self.position;
                yield return Wait(.5f);
                string at = At(distance);
                Mark(at);
                yield return Until(() => Marked("host", "heard_" + at), 60f, "voice: the host has measured " + at);
                Step("voice: own level " + voice.Level.ToString("0.00", Plain));
                if (failed) yield break;
            }
            voice.TestOffset = Other().Body.position + Vector3.right - Self.position;
            voice.TestEnergy = .6f;
            Mark("near");

            yield return Until(() => !MyHealth.IsAlive, 60f, "voice: the client is dead");
            yield return Until(() => voice.Talking, 30f, "voice: the dead can talk");
            Mark("ghost");
            yield return Until(() => MyHealth.IsAlive, 60f, "voice: the client lives again");
            yield return Wait(.2f);
            yield return Until(() => voice.Talking, 30f, "voice: back among the living");
            voice.TestOffset = Other().Body.position + Vector3.right - Self.position;
            Mark("back");
            yield return Until(() => Marked("host", "voice_done"), 60f, "voice: the host is done");
            vivox.StopAudioInjection();
            voice.TestOffset = Vector3.zero;
            voice.TestEnergy = null;

            // ---------- away and back ----------
            connection.Leave();
            yield return Until(() => InMenu() && !connection.Busy, 20f, "online: the client is in the menu");
            yield return Wait(4f);
            yield return OnlineJoin(code);
            if (failed) yield break;
            yield return VoiceOn();
            if (failed) yield break;
            Mark("voice_again");
            yield return Until(InMenu, 60f, "online: the host left, back to the menu");
            Check(connection.Message == ConnectionManager.Lost, "online: the menu says why, message \"" + connection.Message + "\"");

            // ---------- a new code every time the host starts ----------
            for (int round = 0; round < 2 && code != Address; round++)
            {
                string key = "CODE" + round;
                yield return Until(() => Read("host", key) != null && InMenu() && !connection.Busy, 120f, "codes: the host has code " + (round + 1));
                if (failed) yield break;
                var before = connection.JoinAsync(code);
                yield return new WaitUntil(() => before.IsCompleted);
                Check(!before.Result, "codes: the code of the last game is dead, message \"" + connection.Message + "\"");
                yield return Until(() => InMenu() && !connection.Busy, 20f, "codes: ready for the new one");
                code = Read("host", key).Trim();
                var joining = connection.JoinAsync(code);
                yield return new WaitUntil(() => joining.IsCompleted);
                Check(joining.Result && connection.Online, "codes: joined with the new code, message \"" + connection.Message + "\"");
                if (!joining.Result) { failed = true; yield break; }
                yield return Until(() => InMenu() && !connection.Busy, 60f, "codes: the host left again");
            }
            yield return Wait(2f);
        }

        private IEnumerator OnlineJoin(string code)
        {
            float start = Time.realtimeSinceStartup;
            var joining = connection.JoinAsync(code);
            yield return new WaitUntil(() => joining.IsCompleted);
            Check(joining.Result, "online: joined after " + (Time.realtimeSinceStartup - start).ToString("0.0", Plain) + " s, message \"" + connection.Message + "\"");
            if (!joining.Result)
            {
                failed = true;
                yield break;
            }
            Check(connection.Online == (code != Address), "online: the call went through the relay");
            yield return Until(() => InLobby() && Players == 2, 60f, "online: the client stands in the lobby and sees 2 players");
        }

        // Something like speech: a humming voice cut into syllables. 48 kHz, one channel, 16 bits, as Vivox wants it.
        private static void WriteTalk(string file, int rounds)
        {
            const int rate = 48000;
            // Ten seconds of it, over and over.
            var round = new short[rate * 10];
            int count = round.Length * rounds;
            using var writer = new BinaryWriter(File.Create(file));
            writer.Write(new[] { 'R', 'I', 'F', 'F' });
            writer.Write(36 + count * 2);
            writer.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(rate);
            writer.Write(rate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(new[] { 'd', 'a', 't', 'a' });
            writer.Write(count * 2);
            double phase = 0;
            for (int i = 0; i < round.Length; i++)
            {
                double t = i / (double)rate, beat = Math.Max(0, Math.Sin(t * 2 * Math.PI * 3.3));
                phase += 2 * Math.PI * (135 + 25 * Math.Sin(t * 2.1)) / rate;
                // Two resonances that wander, as the mouth opens and closes.
                double low = 550 + 200 * Math.Sin(t * 5.3), high = 1500 + 500 * Math.Sin(t * 3.7), sum = 0;
                for (int n = 1; n <= 24; n++)
                {
                    double f = 135 * n;
                    sum += Math.Sin(phase * n) * (Math.Exp(-Math.Pow((f - low) / 180, 2)) + .5 * Math.Exp(-Math.Pow((f - high) / 260, 2)) + .04);
                }
                round[i] = (short)(Math.Max(-1, Math.Min(1, sum * beat * .35)) * 30000);
            }
            for (int n = 0; n < rounds; n++)
                foreach (short sample in round) writer.Write(sample);
        }
    }
}
