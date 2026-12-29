using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Player.Fakes
{
    // Test_Antek only. Level only unless Skinwalker imitation is explicitly enabled. The capture buffer loops in memory.
    public sealed class FakeMicrophone : MonoBehaviour
    {
        internal sealed class Meter
        {
            private readonly float[] ambient = new float[20];
            private int count;
            private float gate, peak, next;
            internal bool Calibrating => count < ambient.Length;
            internal float Level { get; private set; }
            internal int Gain;

            internal void Reset()
            {
                count = 0;
                Level = peak = next = 0;
            }

            internal byte Sample(float db, float now)
            {
                if (!float.IsFinite(db)) return 0;
                if (Calibrating)
                {
                    ambient[count++] = db;
                    if (!Calibrating)
                    {
                        System.Array.Sort(ambient);
                        // Ignore a cough or click during calibration. Keep a minimum noise floor.
                        gate = Mathf.Clamp(ambient[6] + 8, -56, -32);
                    }
                    return 0;
                }
                float value = Mathf.InverseLerp(gate, -12, db + Gain);
                Level = Mathf.Max(value, Level * .74f);
                if (value > .035f) peak = Mathf.Max(peak, value);
                if (now < next || peak <= 0) return 0;
                next = now + .2f;
                byte report = (byte)Mathf.RoundToInt(255 * peak);
                peak = 0;
                return report;
            }
        }

        private readonly Meter meter = new();
        private NetworkManager manager;
        private PlayerVoice player;
        private AudioClip ring;
        private float[] samples;
        private int lastPosition;
        private float nextPoll, timeout;
        private string device, error;
        // Three sizes of the same small panel: the hint, an error, and the open microphone with its meter.
        private MicPage hint, alert, panel;
        private TermScreen hintScreen, alertScreen, panelScreen;

        private void Awake()
        {
            manager = GetComponent<NetworkManager>();
            hint = new MicPage(96, 17) { Line = "M - MICROPHONE" };
            alert = new MicPage(152, 17);
            panel = new MicPage(152, 40);
            hintScreen = new TermScreen(hint, TextAnchor.LowerRight, 11);
            alertScreen = new TermScreen(alert, TextAnchor.LowerRight, 11);
            panelScreen = new TermScreen(panel, TextAnchor.LowerRight, 11);
        }

        private void OnDisable() => Close();

        private void OnDestroy()
        {
            hintScreen?.Free();
            alertScreen?.Free();
            panelScreen?.Free();
        }

        private void OnApplicationFocus(bool focused) { if (!focused) Close(); }
        private void OnApplicationPause(bool paused) { if (paused) Close(); }

        private void Close(string message = null)
        {
            if (ring)
            {
                Monsters.Skinwalker.Active?.Withdraw();
                Microphone.End(device);
                Destroy(ring);
                ring = null;
            }
            samples = null;
            meter.Reset();
            error = message;
        }

        private void Open()
        {
            Close();
            var devices = Microphone.devices;
            if (devices.Length == 0) { error = "No microphone - M retry"; return; }
            if (System.Array.IndexOf(devices, device) < 0) device = null;
            Microphone.GetDeviceCaps(device, out int min, out int max);
            int hz = max > 0 ? Mathf.Clamp(24000, min, max) : 24000;
            ring = Microphone.Start(device, true, 1, hz);
            if (!ring) { error = "No mic access - M retry"; return; }
            samples = new float[ring.frequency / 20 * ring.channels];
            lastPosition = 0;
            nextPoll = Time.unscaledTime + .06f;
            timeout = nextPoll + 2;
        }

        private void Update()
        {
            Listen();
            Show();
        }

        private void Listen()
        {
            var local = manager.IsListening ? manager.LocalClient?.PlayerObject : null;
            if (!local || !player || player.NetworkObject != local)
            {
                Close();
                player = local ? local.GetComponent<PlayerVoice>() : null;
            }
            if (!player || !player.CanReport || !Application.isFocused)
            {
                if (ring) Close();
                return;
            }
            var keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.mKey.wasPressedThisFrame) { if (ring) Close(); else Open(); }
                if (keys.nKey.wasPressedThisFrame && ring)
                {
                    var devices = Microphone.devices;
                    int index = System.Array.IndexOf(devices, device) + 1;
                    Close();
                    device = index < devices.Length ? devices[index] : null;
                    Open();
                }
                if (keys.equalsKey.wasPressedThisFrame || keys.numpadPlusKey.wasPressedThisFrame)
                    meter.Gain = Mathf.Min(18, meter.Gain + 3);
                if (keys.minusKey.wasPressedThisFrame || keys.numpadMinusKey.wasPressedThisFrame)
                    meter.Gain = Mathf.Max(-18, meter.Gain - 3);
            }
            float now = Time.unscaledTime;
            if (!ring || now < nextPoll) return;
            nextPoll = now + .02f;
            int pos = Microphone.GetPosition(device);
            if (pos < 0 || pos == lastPosition)
            {
                if (now > timeout) Close("No signal - M retry");
                return;
            }
            timeout = now + 1;
            // Keep the entire utterance contiguous even on a slow rendering frame.
            int frames = samples.Length / ring.channels;
            int available = (pos + ring.samples - lastPosition) % ring.samples;
            while (available >= frames)
            {
                if (!ring.GetData(samples, lastPosition)) { Close("Read error - M retry"); return; }
                lastPosition = (lastPosition + frames) % ring.samples;
                available -= frames;
                player.Report(meter.Sample(Decibels(samples), now));
                if (!meter.Calibrating)
                    Monsters.Skinwalker.Active?.MicrophoneFrame(samples, ring.channels, meter.Level > .12f);
            }
        }

        internal static float Decibels(float[] samples)
        {
            float sum = 0, power = 0;
            foreach (float sample in samples) { sum += sample; power += sample * sample; }
            float mean = sum / samples.Length;
            return 10 * Mathf.Log10(Mathf.Max(1e-10f, power / samples.Length - mean * mean));
        }

        // Which of the three panels shows, and what it says.
        private void Show()
        {
            bool on = player && player.CanReport;
            alert.Line = error ?? "";
            panel.Line = meter.Calibrating ? "MEASURING. STAY QUIET." : "M MUTE  -/+ GAIN " + meter.Gain + " DB";
            panel.Second = "N " + DeviceName();
            panel.Level = meter.Level;
            panelScreen.Open = on && ring;
            alertScreen.Open = on && !ring && error != null;
            hintScreen.Open = on && !ring && error == null;
            hintScreen.Tick();
            alertScreen.Tick();
            panelScreen.Tick();
        }

        // Short enough for the panel. Windows names look like "Microphone (Some Device)": the part in brackets says more.
        private string DeviceName()
        {
            string name = device ?? "Default microphone";
            int open = name.IndexOf('('), close = name.LastIndexOf(')');
            if (name.Length > 21 && open >= 0 && close > open + 1) name = name.Substring(open + 1, close - open - 1);
            return name.Length > 21 ? name.Substring(0, 21) : name;
        }

        private void OnGUI()
        {
            hintScreen.Draw();
            alertScreen.Draw();
            panelScreen.Draw();
        }
    }
}
