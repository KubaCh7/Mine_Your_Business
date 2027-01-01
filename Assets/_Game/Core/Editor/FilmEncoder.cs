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
    //               [-filmRate <bits per second>] [-filmFps <n>] [-filmSide host|client] [-filmSound <file.wav>]
    // Clean pictures (NetSmoke -clean) have 30 frames a second: -filmFps 30. With -filmSide only that side fills the picture.
    // -filmSound is a recording of -soundrec. The same stretches of it are written next to the film as <film>.wav,
    // exactly as long as the film, ready to be joined with it.
    // <folder> has the subfolders host and client with files f_<number>.jpg. The number is the same clock on both
    // sides, so equal numbers show the same moment. A side that has no frame for a moment keeps its last picture.
    // When <folder>/host.txt has lines "TAKE <first> <last>", only those stretches go into the film, one after
    // another: the host of a long run says there which parts are worth showing.
    // Five frames of the finished film are also saved as PNG in <folder>/samples, for a look without a video player.
    public static class FilmEncoder
    {
        // Bits per second the encoder aims at. A film of 45 seconds then stays under 20 MB.
        private const int DefaultRate = 3500000;

        private static int fps = NetSmoke.FilmFps;

        public static void Encode()
        {
            try
            {
                fps = int.TryParse(Arg("-filmFps"), out int wanted) && wanted > 0 ? wanted : NetSmoke.FilmFps;
                Run(Arg("-filmIn"), Arg("-filmOut"), int.TryParse(Arg("-filmRate"), out int rate) && rate > 0 ? rate : DefaultRate);
            }
            catch (Exception e)
            {
                Debug.LogError("Film: failed. " + e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        // The trailer (NetSmoke -trailer): one film for every shot, with its sound beside it.
        //     -executeMethod MineYourBusiness.Core.EditorTools.FilmEncoder.Shots -filmIn <folder> -filmOut <folder> -filmFps 60 -filmSide host -filmRate 40000000
        public static void Shots()
        {
            try
            {
                fps = int.TryParse(Arg("-filmFps"), out int wanted) && wanted > 0 ? wanted : 60;
                int rate = int.TryParse(Arg("-filmRate"), out int asked) && asked > 0 ? asked : 40000000;
                string to = Arg("-filmOut");
                Directory.CreateDirectory(to);
                foreach (string shot in Directory.GetDirectories(Arg("-filmIn")))
                {
                    string name = Path.GetFileName(shot), sound = Path.Combine(shot, "sound.wav");
                    if (Frames(Path.Combine(shot, "host")).Count == 0) continue;
                    Run(shot, Path.Combine(to, name + ".mp4"), rate);
                    if (File.Exists(sound)) File.Copy(sound, Path.Combine(to, name + ".wav"), true);
                }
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
            string only = Arg("-filmSide");
            bool pair = only == null;
            if (!pair)
            {
                if (only == "client") left = right;
                right = left;
            }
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
            int width = side.width, height = side.height, sides = pair ? 2 : 1;
            if (width % 2 != 0 || height % 2 != 0) throw new InvalidOperationException("frame size must be even, it is " + width + " x " + height);

            var picture = new Texture2D(width * sides, height, TextureFormat.RGBA32, false);
            var pixels = new Color32[width * sides * height];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(0, 0, 0, 255);

            string samples = Path.Combine(input, "samples");
            Directory.CreateDirectory(samples);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            if (File.Exists(output)) File.Delete(output);

            var codec = new H264EncoderAttributes
            {
                gopSize = (uint)fps * 2,
                numConsecutiveBFrames = 0,
                profile = VideoEncodingProfile.H264High
            };
            var video = new VideoTrackEncoderAttributes(codec)
            {
                frameRate = new MediaRational(fps),
                width = (uint)(width * sides),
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
                        if (hostAt != null) changed |= Paste(side, hostAt, pixels, width, height, 0, width * sides, ref skipped);
                        if (pair && clientAt != null) changed |= Paste(side, clientAt, pixels, width, height, width, width * sides, ref skipped);
                    }
                    if (left.TryGetValue(index, out string hostFrame)) changed |= Paste(side, hostFrame, pixels, width, height, 0, width * sides, ref skipped);
                    if (pair && right.TryGetValue(index, out string clientFrame)) changed |= Paste(side, clientFrame, pixels, width, height, width, width * sides, ref skipped);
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
            if (Arg("-filmSound") is { } sound) CutSound(sound, moments, Path.ChangeExtension(output, ".wav"));
            UnityEngine.Object.DestroyImmediate(side);
            UnityEngine.Object.DestroyImmediate(picture);
            Debug.Log("Film: done. takes " + takes.Count + ", frames " + count + ", seconds " + (count / (float)fps).ToString("0.0") +
                      ", size " + (width * sides) + " x " + height + ", host frames " + left.Count + ", client frames " + right.Count +
                      ", unreadable frames " + skipped + ", target " + rate + " bit/s, file " + output);
        }

        // Copies one saved frame into its half of the film picture.
        private static bool Paste(Texture2D side, string file, Color32[] pixels, int width, int height, int offset, int whole, ref int skipped)
        {
            if (!side.LoadImage(File.ReadAllBytes(file)) || side.width != width || side.height != height)
            {
                skipped++;
                return false;
            }
            var source = side.GetPixels32();
            for (int y = 0; y < height; y++)
                Array.Copy(source, y * width, pixels, y * whole + offset, width);
            return true;
        }

        // The frame of one side that is closest to a moment, within a quarter of a second after it.
        private static void Nearest(SortedList<long, string> frames, long index, ref string file)
        {
            for (long k = index; k <= index + fps / 4; k++)
                if (frames.TryGetValue(k, out string found))
                {
                    file = found;
                    return;
                }
        }

        // The sound of the same moments. The recording says in <file>.start when it began, on the clock of the frames.
        private static void CutSound(string file, List<long> moments, string output)
        {
            byte[] wave = File.ReadAllBytes(file);
            double began = double.Parse(File.ReadAllText(file + ".start"), System.Globalization.CultureInfo.InvariantCulture);
            const int head = 44;
            int channels = BitConverter.ToInt16(wave, 22), rate = BitConverter.ToInt32(wave, 24), step = channels * 2;
            var cut = new byte[head + (long)moments.Count * rate / fps * step];
            Array.Copy(wave, cut, head);
            BitConverter.GetBytes(cut.Length - 8).CopyTo(cut, 4);
            BitConverter.GetBytes(cut.Length - head).CopyTo(cut, 40);
            // Whole stretches at once: a copy frame by frame would round differently every time and crackle.
            for (int from = 0; from < moments.Count;)
            {
                int to = from + 1;
                while (to < moments.Count && moments[to] == moments[to - 1] + 1) to++;
                long source = (long)Math.Round((moments[from] / (double)fps - began) * rate) * step + head;
                long target = (long)from * rate / fps * step + head, length = (long)to * rate / fps * step + head - target;
                long late = Math.Max(0, head - source);
                length = Math.Min(length - late, wave.Length - source - late);
                if (length > 0) Array.Copy(wave, source + late, cut, target + late, length);
                from = to;
            }
            File.WriteAllBytes(output, cut);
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
