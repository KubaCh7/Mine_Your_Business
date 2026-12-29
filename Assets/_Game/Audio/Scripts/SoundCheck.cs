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
            }
        }
    }
}
