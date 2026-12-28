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
        private GUIStyle label;

        private void Awake() => manager = GetComponent<NetworkManager>();
        private void OnDisable() => Close();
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
            if (devices.Length == 0) { error = "Brak mikrofonu • M ponów"; return; }
            if (System.Array.IndexOf(devices, device) < 0) device = null;
            Microphone.GetDeviceCaps(device, out int min, out int max);
            int hz = max > 0 ? Mathf.Clamp(24000, min, max) : 24000;
            ring = Microphone.Start(device, true, 1, hz);
            if (!ring) { error = "Sprawdź dostęp do mikrofonu • M ponów"; return; }
            samples = new float[ring.frequency / 20 * ring.channels];
            lastPosition = 0;
            nextPoll = Time.unscaledTime + .06f;
            timeout = nextPoll + 2;
        }

        private void Update()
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
                if (now > timeout) Close("Brak sygnału • M ponów");
                return;
            }
            timeout = now + 1;
            // Keep the entire utterance contiguous even on a slow rendering frame.
            int frames = samples.Length / ring.channels;
            int available = (pos + ring.samples - lastPosition) % ring.samples;
            while (available >= frames)
            {
                if (!ring.GetData(samples, lastPosition)) { Close("Błąd odczytu • M ponów"); return; }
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

        private void OnGUI()
        {
            if (!player || !player.CanReport || Event.current.type != EventType.Repaint) return;
            label ??= new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold,
                clipping = TextClipping.Clip };
            Color old = GUI.color;
            float w = Mathf.Min(Screen.width - 44, ring || error != null ? 302 : 206);
            float x = Screen.width - w - 22, y = Screen.height - (ring ? 97 : 55);
            GUI.color = new Color(.035f, .06f, .09f, .88f);
            GUI.DrawTexture(new Rect(x, y, w, ring ? 76 : 34), Texture2D.whiteTexture);
            GUI.color = Color.white;
            string title = !ring ? error ?? "[M]  Włącz mikrofon" : meter.Calibrating ?
                "Pomiar tła • zachowaj ciszę" : "[M]  Wycisz     [−/+]  Czułość " + meter.Gain + " dB";
            GUI.Label(new Rect(x + 10, y + 6, w - 20, 22), title, label);
            if (ring)
            {
                GUI.Label(new Rect(x + 10, y + 28, w - 20, 22), "[N]  " + (device ?? "Domyślny mikrofon"), label);
                GUI.color = new Color(.21f, .25f, .28f);
                GUI.DrawTexture(new Rect(x + 12, y + 56, w - 24, 7), Texture2D.whiteTexture);
                GUI.color = Color.Lerp(new Color(.26f,.89f,.75f), new Color(1,.27f,.13f), meter.Level);
                GUI.DrawTexture(new Rect(x + 12, y + 56, (w - 24) * meter.Level, 7), Texture2D.whiteTexture);
            }
            GUI.color = old;
        }
    }
}
