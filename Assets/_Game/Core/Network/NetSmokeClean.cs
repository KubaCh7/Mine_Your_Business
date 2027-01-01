using System;
using System.Collections;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace MineYourBusiness.Core
{
    // Clean pictures for a trailer, added to any run of NetSmoke that has -film <folder>:
    //     -clean      30 pictures a second instead of 20, without the caption, the role, the drawn keys, the FPS counter,
    //                 the list of keys and the line about skipping the intro. The game's own hints and slots stay.
    //     -unfilmed   this window plays its part but saves nothing, so a small window is enough for it.
    // Start both windows with -clean, or the numbers of the TAKE lines and of the pictures do not fit together.
    // The first picture is also saved the slow way as clean_check.png: a picture f_<number>.jpg of the same moment has to
    // look the same (colours, not upside down).
    public sealed partial class NetSmoke
    {
        public const int CleanFps = 30;
        private const int Quality = 95, Ahead = 12;

        private bool clean, unfilmed;
        private int waiting, lost;

        private static int filmRate = FilmFps;

        private void CleanOptions(string[] args)
        {
            clean = film != null && Array.IndexOf(args, "-clean") >= 0;
            unfilmed = film != null && Array.IndexOf(args, "-unfilmed") >= 0;
            if (!clean) return;
            filmRate = CleanFps;
            CaveTest.Options.Film = true;
        }

        // The picture is read back from the graphics card a few frames later and packed by other threads, so the game
        // does not stand still for every picture as it does in Record.
        private IEnumerator RecordClean()
        {
            string frames = Path.Combine(film, mode);
            Directory.CreateDirectory(frames);
            var jobs = new BlockingCollection<(string file, byte[] raw, int width, int height)>();
            var packers = new Thread[Mathf.Clamp(SystemInfo.processorCount / 4, 1, 4)];
            for (int i = 0; i < packers.Length; i++)
            {
                packers[i] = new Thread(() => { foreach (var job in jobs.GetConsumingEnumerable()) Pack(job.file, job.raw, job.width, job.height); }) { IsBackground = true };
                packers[i].Start();
            }
            var endOfFrame = new WaitForEndOfFrame();
            RenderTexture screen = null;
            bool flip = SystemInfo.graphicsUVStartsAtTop, check = true;
            long last = -1;
            int saved = 0;
            while (recording)
            {
                yield return endOfFrame;
                long index = FrameNow;
                if (index == last) continue;
                last = index;
                if (!screen || screen.width != Screen.width || screen.height != Screen.height)
                {
                    if (screen)
                    {
                        AsyncGPUReadback.WaitAllRequests();
                        Destroy(screen);
                    }
                    screen = new RenderTexture(Screen.width, Screen.height, 0);
                }
                if (check)
                {
                    check = false;
                    var slow = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(film, "clean_check_" + mode + "_" + index + ".png"), slow.EncodeToPNG());
                    Destroy(slow);
                }
                // A slow disk or processor costs pictures, never memory.
                if (waiting >= Ahead || jobs.Count >= Ahead)
                {
                    lost++;
                    continue;
                }
                ScreenCapture.CaptureScreenshotIntoRenderTexture(screen);
                int width = screen.width, height = screen.height;
                string file = Path.Combine(frames, "f_" + index + ".jpg");
                waiting++;
                AsyncGPUReadback.Request(screen, 0, TextureFormat.RGBA32, done =>
                {
                    waiting--;
                    if (done.hasError)
                    {
                        lost++;
                        return;
                    }
                    var data = done.GetData<byte>();
                    var raw = new byte[data.Length];
                    if (flip)
                    {
                        int row = width * 4;
                        for (int y = 0; y < height; y++) NativeArray<byte>.Copy(data, y * row, raw, (height - 1 - y) * row, row);
                    }
                    else data.CopyTo(raw);
                    saved++;
                    jobs.Add((file, raw, width, height));
                });
            }
            AsyncGPUReadback.WaitAllRequests();
            jobs.CompleteAdding();
            foreach (var packer in packers) packer.Join();
            if (screen) Destroy(screen);
            Write("CLEAN saved " + saved + " lost " + lost + " size " + Screen.width + " x " + Screen.height);
        }

        private static void Pack(string file, byte[] raw, int width, int height)
        {
            try
            {
                File.WriteAllBytes(file, ImageConversion.EncodeArrayToJPG(raw, GraphicsFormat.R8G8B8A8_SRGB, (uint)width, (uint)height, 0, Quality));
            }
            catch (Exception e)
            {
                Debug.LogError("NetSmoke: the picture " + file + " was not saved. " + e.Message);
            }
        }
    }
}
