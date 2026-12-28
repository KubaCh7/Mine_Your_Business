using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;

namespace MineYourBusiness.Core.EditorTools
{
    // Turns the frames saved by NetSmoke (game started with -film) into one film:
    // the host's view on the left, the client's view on the right, H.264 in an MP4 file.
    // Command line: -executeMethod MineYourBusiness.Core.EditorTools.FilmEncoder.Encode -filmIn <folder> -filmOut <file.mp4>
    //               [-filmRate <bits per second>]
    // <folder> has the subfolders host and client with files f_<number>.jpg. The number is the same clock on both
    // sides, so equal numbers show the same moment. A side that has no frame for a moment keeps its last picture.
    // When <folder>/host.txt has lines "TAKE <first> <last>", only those stretches go into the film, one after
    // another: the host of a long run says there which parts are worth showing.
    // Five frames of the finished film are also saved as PNG in <folder>/samples, for a look without a video player.
    public static class FilmEncoder
    {
        // Bits per second the encoder aims at. A film of 45 seconds then stays under 20 MB.
        private const int DefaultRate = 3500000;

        public static void Encode()
        {
            try
            {
                Run(Arg("-filmIn"), Arg("-filmOut"), int.TryParse(Arg("-filmRate"), out int rate) && rate > 0 ? rate : DefaultRate);
            }
            catch (Exception e)
            {
                Debug.LogError("Film: failed. " + e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        private static void Run(string input, string output, int rate)
        {
            if (input == null || output == null) throw new ArgumentException("needs -filmIn <folder> and -filmOut <file.mp4>");
            var left = Frames(Path.Combine(input, "host"));
            var right = Frames(Path.Combine(input, "client"));
            if (left.Count == 0 || right.Count == 0)
                throw new InvalidOperationException("no frames: host " + left.Count + ", client " + right.Count + " in " + input);
            long first = Math.Min(left.Keys[0], right.Keys[0]);
            long last = Math.Max(left.Keys[left.Count - 1], right.Keys[right.Count - 1]);
            // Every moment from the first frame to the last, or only the takes the host wrote down.
            var moments = new List<long>();
            var takes = Takes(Path.Combine(input, "host.txt"));
            // The middle of every take is saved as a picture too.
            var looks = new Dictionary<int, string>();
            foreach (var take in takes)
            {
                int before = moments.Count;
                for (long index = Math.Max(first, take.Key); index <= Math.Min(last, take.Value); index++) moments.Add(index);
                if (moments.Count > before) looks[(before + moments.Count) / 2] = "take_" + (looks.Count + 1);
            }
            if (takes.Count == 0)
                for (long index = first; index <= last; index++) moments.Add(index);
            int count = moments.Count;
            if (count == 0) throw new InvalidOperationException("the takes in host.txt hold no frames");

            var side = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            side.LoadImage(File.ReadAllBytes(left.Values[0]));
            int width = side.width, height = side.height;
            if (width % 2 != 0 || height % 2 != 0) throw new InvalidOperationException("frame size must be even, it is " + width + " x " + height);

            var picture = new Texture2D(width * 2, height, TextureFormat.RGBA32, false);
            var pixels = new Color32[width * 2 * height];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(0, 0, 0, 255);

            string samples = Path.Combine(input, "samples");
            Directory.CreateDirectory(samples);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            if (File.Exists(output)) File.Delete(output);

            var codec = new H264EncoderAttributes
            {
                gopSize = NetSmoke.FilmFps * 2,
                numConsecutiveBFrames = 0,
                profile = VideoEncodingProfile.H264High
            };
            var video = new VideoTrackEncoderAttributes(codec)
            {
                frameRate = new MediaRational(NetSmoke.FilmFps),
                width = (uint)(width * 2),
                height = (uint)height,
                includeAlpha = false,
                bitRateMode = VideoBitrateMode.High,
                targetBitRate = (uint)rate
            };

            int skipped = 0;
            string hostAt = null, clientAt = null;
            using (var encoder = new MediaEncoder(output, video))
            {
                for (int n = 0; n < count; n++)
                {
                    long index = moments[n];
                    bool changed = n == 0;
                    // After a cut both sides start from the frames of the new take, not from what was before it.
                    if (n == 0 || index != moments[n - 1] + 1)
                    {
                        Nearest(left, index, ref hostAt);
                        Nearest(right, index, ref clientAt);
                        if (hostAt != null) changed |= Paste(side, hostAt, pixels, width, height, 0, ref skipped);
                        if (clientAt != null) changed |= Paste(side, clientAt, pixels, width, height, width, ref skipped);
                    }
                    if (left.TryGetValue(index, out string hostFrame)) changed |= Paste(side, hostFrame, pixels, width, height, 0, ref skipped);
                    if (right.TryGetValue(index, out string clientFrame)) changed |= Paste(side, clientFrame, pixels, width, height, width, ref skipped);
                    if (changed)
                    {
                        picture.SetPixels32(pixels);
                        picture.Apply(false);
                    }
                    encoder.AddFrame(picture);
                    if (looks.TryGetValue(n, out string look)) File.WriteAllBytes(Path.Combine(samples, look + ".png"), picture.EncodeToPNG());
                    // Five looks at the film, spread from start to end.
                    for (int k = 0; k < 5; k++)
                        if (n == (int)((count - 1) * (.08f + .21f * k)))
                            File.WriteAllBytes(Path.Combine(samples, "sample_" + (k + 1) + ".png"), picture.EncodeToPNG());
                }
            }
            UnityEngine.Object.DestroyImmediate(side);
            UnityEngine.Object.DestroyImmediate(picture);
            Debug.Log("Film: done. takes " + takes.Count + ", frames " + count + ", seconds " + (count / (float)NetSmoke.FilmFps).ToString("0.0") +
                      ", size " + (width * 2) + " x " + height + ", host frames " + left.Count + ", client frames " + right.Count +
                      ", unreadable frames " + skipped + ", target " + rate + " bit/s, file " + output);
        }

        // Copies one saved frame into its half of the film picture.
        private static bool Paste(Texture2D side, string file, Color32[] pixels, int width, int height, int offset, ref int skipped)
        {
            if (!side.LoadImage(File.ReadAllBytes(file)) || side.width != width || side.height != height)
            {
                skipped++;
                return false;
            }
            var source = side.GetPixels32();
            for (int y = 0; y < height; y++)
                Array.Copy(source, y * width, pixels, y * width * 2 + offset, width);
            return true;
        }

        // The frame of one side that is closest to a moment, within a quarter of a second after it.
        private static void Nearest(SortedList<long, string> frames, long index, ref string file)
        {
            for (long k = index; k <= index + NetSmoke.FilmFps / 4; k++)
                if (frames.TryGetValue(k, out string found))
                {
                    file = found;
                    return;
                }
        }

        private static List<KeyValuePair<long, long>> Takes(string hostLog)
        {
            var takes = new List<KeyValuePair<long, long>>();
            if (!File.Exists(hostLog)) return takes;
            foreach (string line in File.ReadAllLines(hostLog))
            {
                string[] part = line.Split(' ');
                if (part.Length == 3 && part[0] == "TAKE" && long.TryParse(part[1], out long from) && long.TryParse(part[2], out long to) && to >= from)
                    takes.Add(new KeyValuePair<long, long>(from, to));
            }
            return takes;
        }

        private static SortedList<long, string> Frames(string folder)
        {
            var frames = new SortedList<long, string>();
            if (!Directory.Exists(folder)) return frames;
            foreach (string file in Directory.GetFiles(folder, "f_*.jpg"))
                if (long.TryParse(Path.GetFileNameWithoutExtension(file).Substring(2), out long index))
                    frames[index] = file;
            return frames;
        }

        private static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, name);
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        }
    }
}
