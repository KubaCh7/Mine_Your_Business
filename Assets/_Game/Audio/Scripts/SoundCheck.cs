using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace MineYourBusiness.Audio
{
    // For checks without ears. Two options of the command line, off in a normal game:
    //   -soundlog file.txt   one line for every sound: time, name, loudness, place
    //   -soundrec file.wav   records everything this computer would play (the other systems too) and keeps the speakers silent
    internal static class SoundCheck
    {
        private static StreamWriter log;
        private static SoundRecorder recorder;
        private static string recordTo;

        internal static void Begin(GameObject holder)
        {
            string file = Option("-soundlog");
            recordTo = Option("-soundrec");
            if (file == null && recordTo == null) return;
            if (file != null) log = new StreamWriter(file, false, Encoding.UTF8) { AutoFlush = true };
            holder.AddComponent<SoundCheckEnd>();
        }

        private static string Option(string name)
        {
            var words = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(words, name);
            return i >= 0 && i + 1 < words.Length ? words[i + 1] : null;
        }

        internal static void Write(string sound, Vector3 at, float volume, bool own)
        {
            if (log == null) return;
            log.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0,8:0.00}  {1,-24} {2:0.00}  {3}", Time.realtimeSinceStartup,
                sound, volume, own ? "own" : string.Format(CultureInfo.InvariantCulture, "{0:0.0} {1:0.0} {2:0.0}", at.x, at.y, at.z)));
        }

        // The recorder has to sit next to the listener, and the listener changes between the menu and the game.
        internal static void Listen(AudioListener listener)
        {
            if (recordTo == null || !listener || recorder && recorder.gameObject == listener.gameObject) return;
            if (recorder) UnityEngine.Object.Destroy(recorder);
            recorder = listener.gameObject.AddComponent<SoundRecorder>();
        }

        // A window in the background is muted by the settings, so the recording asks for full loudness itself.
        internal static void Loud() { if (recordTo != null) AudioListener.volume = 1; }

        internal static void End()
        {
            log?.Dispose();
            log = null;
            if (recordTo != null) SoundRecorder.Save(recordTo);
            recordTo = null;
        }
    }

    [DefaultExecutionOrder(1000)]
    internal sealed class SoundCheckEnd : MonoBehaviour
    {
        private void LateUpdate() => SoundCheck.Loud();
        private void OnDestroy() => SoundCheck.End();
        private void OnApplicationQuit() => SoundCheck.End();
    }

    internal sealed class SoundRecorder : MonoBehaviour
    {
        private const int Longest = 600;   // seconds
        private static readonly object gate = new object();
        private static MemoryStream wave;
        private static int channels = 2, rate = 48000;
        private static readonly DateTime Epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private static DateTime began;

        private void Awake()
        {
            lock (gate)
            {
                rate = AudioSettings.outputSampleRate;
                wave ??= new MemoryStream();
            }
        }

        // Called by the sound thread.
        private void OnAudioFilterRead(float[] data, int count)
        {
            lock (gate)
            {
                channels = count;
                Fill(data.Length);
                if (wave != null && wave.Length < (long)Longest * rate * count * 2)
                    foreach (float x in data)
                    {
                        short s = (short)(Mathf.Clamp(x, -1, 1) * 32767);
                        wave.WriteByte((byte)s);
                        wave.WriteByte((byte)(s >> 8));
                    }
            }
            Array.Clear(data, 0, data.Length);
        }

        // The listener changes between the menu and the game, and nothing is heard in between. Silence takes that place,
        // so a sound stays at the moment it was played and the recording fits a film of the same run.
        private static void Fill(int coming)
        {
            if (wave == null) return;
            var now = DateTime.UtcNow;
            if (wave.Length == 0) began = now.AddSeconds(-(double)coming / (rate * channels));
            long due = (long)((now - began).TotalSeconds * rate) * channels * 2 - coming * 2;
            if (due - wave.Length > rate / 10 * channels * 2 && due < (long)Longest * rate * channels * 2) wave.Write(new byte[due - wave.Length], 0, (int)(due - wave.Length));
        }

        internal static void Save(string file)
        {
            lock (gate)
            {
                if (wave == null) return;
                using (var w = new BinaryWriter(File.Create(file)))
                {
                    int size = (int)wave.Length;
                    w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + size);
                    w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
                    w.Write((short)1); w.Write((short)channels); w.Write(rate); w.Write(rate * channels * 2);
                    w.Write((short)(channels * 2)); w.Write((short)16);
                    w.Write(Encoding.ASCII.GetBytes("data")); w.Write(size);
                    wave.WriteTo(w.BaseStream);
                }
                wave = null;
                // Seconds since the start of 2026 (UTC) at the first sample, the clock of the pictures of NetSmoke.
                File.WriteAllText(file + ".start", (began - Epoch).TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture));
            }
        }
    }
}
