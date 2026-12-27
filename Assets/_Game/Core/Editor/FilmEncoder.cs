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
            int count = (int)(last - first + 1);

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
            using (var encoder = new MediaEncoder(output, video))
            {
                for (int n = 0; n < count; n++)
                {
                    long index = first + n;
                    bool changed = n == 0;
                    if (left.TryGetValue(index, out string hostFrame)) changed |= Paste(side, hostFrame, pixels, width, height, 0, ref skipped);
                    if (right.TryGetValue(index, out string clientFrame)) changed |= Paste(side, clientFrame, pixels, width, height, width, ref skipped);
                    if (changed)
                    {
                        picture.SetPixels32(pixels);
                        picture.Apply(false);
                    }
                    encoder.AddFrame(picture);
                    // Five looks at the film, spread from start to end.
                    for (int k = 0; k < 5; k++)
                        if (n == (int)((count - 1) * (.08f + .21f * k)))
                            File.WriteAllBytes(Path.Combine(samples, "sample_" + (k + 1) + ".png"), picture.EncodeToPNG());
                }
            }
            UnityEngine.Object.DestroyImmediate(side);
            UnityEngine.Object.DestroyImmediate(picture);
            Debug.Log("Film: done. frames " + count + ", seconds " + (count / (float)NetSmoke.FilmFps).ToString("0.0") +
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
