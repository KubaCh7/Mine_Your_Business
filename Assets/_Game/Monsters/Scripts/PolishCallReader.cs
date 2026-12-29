using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    // Optional Windows test adapter. A single utterance stays on this device unless
    // a whole, high-confidence invitation is recognized. No files or transcript logs.
    public sealed class PolishCallReader : IDisposable
    {
        private const int Rate = 16000, Frame = 800;
        private readonly short[] phrase = new short[Rate * 3];
        private int count, silence;
        private bool overflow;
        private Task<IntPtr> loading;
        private Task<byte[]> result;
        private bool disposed;
        internal bool Available => loading != null && loading.Status == TaskStatus.RanToCompletion &&
            loading.Result != IntPtr.Zero;
        internal bool Loading => loading != null && !loading.IsCompleted;

        internal PolishCallReader()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MineYourBusiness", "SpeechPL");
            loading = Task.Run(() => Native.Open(root));
#endif
        }

        internal void Push(float[] input, int channels, bool loud)
        {
            if (disposed || !Available || result != null) return;
            if (loud) silence = 0;
            else if (++silence >= 8)
            {
                if (!overflow && count >= Frame * 12)
                {
                    var copy = new short[count];
                    Array.Copy(phrase, copy, count);
                    var handle = loading.Result;
                    result = Task.Run(() => Native.Recognize(handle, copy));
                }
                count = silence = 0;
                overflow = false;
                return;
            }
            if (!loud && count == 0) return;
            if (count + Frame > phrase.Length) { overflow = true; return; }
            int frames = input.Length / channels;
            for (int i = 0; i < Frame; i++)
            {
                int a = i * frames / Frame, b = Math.Max(a + 1, (i + 1) * frames / Frame);
                float sum = 0;
                for (int k = a; k < b; k++) sum += input[k * channels];
                phrase[count++] = (short)(Mathf.Clamp(sum / (b - a), -1, 1) * 32767);
            }
        }

        internal byte[] Poll()
        {
            if (result == null || !result.IsCompleted) return null;
            var bytes = result.Status == TaskStatus.RanToCompletion ? result.Result : null;
            result = null;
            return bytes;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Array.Clear(phrase, 0, phrase.Length);
            if (loading == null) return;
            Task pending = (Task)result ?? loading;
            pending.ContinueWith(_ =>
            {
                if (Available) Native.FreeModel(loading.Result);
            }, TaskScheduler.Default);
        }

#if UNITY_EDITOR
        public static bool CheckVoice(string directory)
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MineYourBusiness", "SpeechPL");
            var model = Native.Open(root);
            if (model == IntPtr.Zero) throw new InvalidOperationException("Vosk PL missing");
            try
            {
                for (int i = 0; i < 6; i++)
                {
                    byte[] data = File.ReadAllBytes(Path.Combine(directory, "polski"+i+".wav"));
                    int start = Encoding.ASCII.GetString(data).IndexOf("data", StringComparison.Ordinal) + 8;
                    var pcm = new short[(data.Length - start)/2];
                    Buffer.BlockCopy(data,start,pcm,0,pcm.Length * 2);
                    bool accepted = Native.Recognize(model,pcm) != null;
                    Debug.Log("SKINWALKER VOICE "+i+" "+accepted);
                    if (accepted != (i != 1 && i != 4)) return false;
                }
                return true;
            }
            finally { Native.FreeModel(model); }
        }
#endif
        private static class Native
        {
            [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern IntPtr LoadLibraryExW(string path, IntPtr reserved, uint flags);
            [DllImport("libvosk", CallingConvention = CallingConvention.Cdecl)]
            private static extern IntPtr vosk_model_new([MarshalAs(UnmanagedType.LPUTF8Str)] string path);
            [DllImport("libvosk", CallingConvention = CallingConvention.Cdecl, EntryPoint = "vosk_model_free")]
            internal static extern void FreeModel(IntPtr model);
            [DllImport("libvosk", CallingConvention = CallingConvention.Cdecl)]
            private static extern IntPtr vosk_recognizer_new(IntPtr model, float rate);
            [DllImport("libvosk", CallingConvention = CallingConvention.Cdecl)]
            private static extern void vosk_recognizer_set_words(IntPtr rec, int enabled);
            [DllImport("libvosk", CallingConvention = CallingConvention.Cdecl)]
            private static extern int vosk_recognizer_accept_waveform_s(IntPtr rec, short[] samples, int length);
            [DllImport("libvosk", CallingConvention = CallingConvention.Cdecl)]
            private static extern IntPtr vosk_recognizer_final_result(IntPtr rec);
            [DllImport("libvosk", CallingConvention = CallingConvention.Cdecl)]
            private static extern void vosk_recognizer_free(IntPtr rec);

            private static IntPtr module;
            internal static IntPtr Open(string root)
            {
                try
                {
                    string library = Path.Combine(root, "vosk", "libvosk.dll");
                    string model = Path.Combine(root, "vosk-model-small-pl-0.22");
                    if (!File.Exists(library) || !Directory.Exists(model)) return IntPtr.Zero;
                    lock (typeof(Native))
                    {
                        if (module == IntPtr.Zero) module = LoadLibraryExW(library, IntPtr.Zero, 0x900);
                        if (module == IntPtr.Zero) return IntPtr.Zero;
                    }
                    return vosk_model_new(model);
                }
                catch (Exception) { return IntPtr.Zero; }
            }

            internal static byte[] Recognize(IntPtr model, short[] samples)
            {
                IntPtr rec = vosk_recognizer_new(model, Rate);
                if (rec == IntPtr.Zero) return null;
                try
                {
                    vosk_recognizer_set_words(rec, 1);
                    if (vosk_recognizer_accept_waveform_s(rec, samples, samples.Length) < 0) return null;
                    IntPtr ptr = vosk_recognizer_final_result(rec);
                    if (ptr == IntPtr.Zero) return null;
                    int size = 0;
                    while (size < 16384 && Marshal.ReadByte(ptr, size) != 0) ++size;
                    var utf8 = new byte[size];
                    Marshal.Copy(ptr, utf8, 0, size);
                    var data = JsonUtility.FromJson<Transcript>(Encoding.UTF8.GetString(utf8));
                    if (data?.result == null || data.result.Length == 0 || !SkinwalkerTrust.Invitation(data.text))
                        return null;
                    foreach (var word in data.result) if (word.conf < .8f) return null;
                    // The clip must start and finish with the accepted words.
                    int start = Math.Max(0, (int)(data.result[0].start * Rate) - 800);
                    int end = Math.Min(samples.Length, (int)(data.result[data.result.Length-1].end * Rate) + 960);
                    if (end <= start + 3200) return null;
                    var clip = new byte[end - start + 1];
                    clip[0] = (byte)SkinwalkerTrust.Intent(data.text);
                    for (int i = start; i < end; i++)
                    {
                        double s = samples[i] / 32768.0;
                        clip[i-start+1] = (byte)(128 + 127 * Math.Sign(s) * Math.Sqrt(Math.Abs(s)));
                    }
                    return clip;
                }
                finally
                {
                    vosk_recognizer_free(rec);
                    Array.Clear(samples, 0, samples.Length);
                }
            }

#pragma warning disable CS0649
            [Serializable] private class Word { public float start, end, conf; }
            [Serializable] private class Transcript { public string text; public Word[] result; }
#pragma warning restore CS0649
        }
    }
}
