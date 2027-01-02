using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Frames per second in a cave, one window and no recording:
    //     -netsmoke frames [-probe] -seed <n> [-cave <0 to 2>] [-encounter vesper|spiders] [-nomonster] [-fps 1000] [-out <folder>]
    // The host rides alone into the cave of that seed, stands at the same places every time, turns once round at each
    // and writes the frame times down. The last place is a few metres from the monster or from a pit.
    // Without -fps the automatic render scale works as for a player; "-load 2" gives the card four times the pixels, like a weak computer.
    // With "-arrival" any run, on the host and on a client, also writes down every frame from the moment the train rolls
    // into the cave until 20 s after its doors have opened: the ride in, the first 3 s with open doors and the rest.
    // It uses nothing newer than the ores, so the same file measures an older version of the game too.
    public sealed partial class NetSmoke
    {
        private const float TurnSeconds = 5f;
        private const int Views = 5;
        // From the place where a player appears, on the square.
        private static readonly Vector3[] LobbySteps = { Vector3.zero, new Vector3(-3f, 0f, 0f), new Vector3(0f, 0f, 3f) };

        private IEnumerator FramesScript()
        {
            string[] args = Environment.GetCommandLineArgs();
            int seed = int.TryParse(Arg(args, "-seed"), out int s) ? s : 7, cave = int.TryParse(Arg(args, "-cave"), out int c) ? c : 0;
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Day != null && Line != null, 30f, "the host stands in the lobby");
            if (failed) yield break;
            yield return Wait(4f);
            var home = new List<float>();
            var middle = Self.position;
            foreach (var step in LobbySteps)
            {
                GameServices.LocalBody.Teleport(middle + step, 0f);
                yield return Wait(1f);
                yield return Round("lobby " + (middle + step).ToString("0"), home, true);
            }
            Report("LOBBY", home);
            bool probe = Array.IndexOf(args, "-probe") >= 0;
            if (probe) yield return Probe("lobby");
            // The day manager draws the seed of the cave from this generator, right now.
            // "-caveseed 52416" asks for exactly this cave: look for a start of the generator that draws it.
            if (int.TryParse(Arg(args, "-caveseed"), out int wanted) && wanted > 0 && wanted < 99999)
                for (seed = 1; seed < 5000000; seed++)
                {
                    UnityEngine.Random.InitState(seed);
                    if (UnityEngine.Random.Range(1, 99999) == wanted) break;
                }
            UnityEngine.Random.InitState(seed);
            Lairs.AtOnce = true;
            AllCaves();
            Line.Order(cave);
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 8f, "the train stands at the platform");
            if (failed) yield break;
            yield return Wait(1f);
            Check(Seat(HostSeat), "the host stands in the first car");
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 150f, "the shift has begun");
            if (failed) yield break;
            Step("cave type " + Line.CaveType + " seed " + Line.Seed + ", window " + Screen.width + " x " + Screen.height + ", quality " +
                 QualitySettings.names[QualitySettings.GetQualityLevel()] + ", " + SystemInfo.graphicsDeviceName);
            yield return Wait(4f);
            var all = new List<float>();
            yield return Round("train", all, true);
            // Just outside its doors, where everybody gets off.
            var place = FindAnyObjectByType<CaveTest.Game>();
            if (place && place.world)
            {
                GameServices.LocalBody.Teleport(place.world.spawn, place.world.spawnYaw);
                yield return Wait(1f);
                yield return Round("platform", all, true);
            }
            if (film != null) StartFilm();
            var spots = GameServices.World.CaveSpots.OrderBy(p => p.Distance).ThenBy(p => p.Position.x).ToList();
            for (int i = 1; i <= Views && SelfAlive; i++)
            {
                var spot = spots[Mathf.Min(spots.Count - 1, i * spots.Count / (Views + 1))];
                GameServices.LocalBody.Teleport(spot.Position + Vector3.up * .08f, 0f);
                yield return Wait(1f);
                yield return Round("view " + i, all, true);
            }
            Report("ALL", all);
            if (probe) yield return Probe("cave");
            var near = NearEncounter();
            if (near.HasValue && SelfAlive)
            {
                var from = spots.Where(p => Vector3.Distance(p.Position, near.Value) > 4f).OrderBy(p => Vector3.Distance(p.Position, near.Value)).First().Position;
                var d = near.Value - from;
                GameServices.LocalBody.Teleport(from + Vector3.up * .08f, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
                yield return Wait(1f);
                yield return Round("near the monster, " + d.magnitude.ToString("0.0", Plain) + " m", null, false);
            }
        }

        // What each part of the picture costs: the same slow turn with one part switched off at a time, "all on" before and after.
        // Run it with -fps 1000, otherwise VSync hides the differences.
        private static readonly string[] Trials = { "all on", "as before", "full window", "lowest scale", "no shadows", "no lamp shadows", "cheap soft shadows", "no corner shade", "half corner shade",
            "no edges", "no smoothing", "no effects", "depth first", "all on" };

        private IEnumerator Probe(string place)
        {
            var timing = new FrameTiming[1];
            foreach (string trial in Trials)
            {
                CaveTest.Gfx.Try(trial);
                yield return Wait(1f);
                // With -shots: the new picture and the one without any saving, from the same place.
                if (shots != null && (trial == "all on" || trial == "as before"))
                {
                    Directory.CreateDirectory(shots);
                    ScreenCapture.CaptureScreenshot(Path.Combine(shots, place + "_" + CaveTest.Gfx.Level + "_" + trial.Replace(' ', '_') + ".png"));
                    yield return Wait(1f);
                }
                var times = new List<float>();
                double card = 0;
                int cards = 0;
                float yaw = Self.eulerAngles.y;
                for (float began = Time.realtimeSinceStartup, t = 0f; t < 3f && Self; t = Time.realtimeSinceStartup - began)
                {
                    GameServices.LocalBody.LookAt(yaw + 120f * t, 0f);
                    yield return null;
                    times.Add(Time.unscaledDeltaTime * 1000f);
                    FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0) { card += timing[0].gpuFrameTime; cards++; }
                }
                Report("PROBE " + place + ", " + trial + ", card " + (cards > 0 ? (card / cards).ToString("0.00", Plain) + " ms" : "unknown"), times);
            }
            CaveTest.Gfx.Try("");
            CaveTest.Gfx.hold = false;
        }

        // Where the monster stands or the first pit lies. The colony is read by name.
        private static Vector3? NearEncounter()
        {
            foreach (var thing in Unity.Netcode.NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
            {
                if (!thing) continue;
                if (thing.GetComponent("MonsterAI")) return thing.transform.position;
                var colony = thing.GetComponent("SpiderColony");
                if (!colony) continue;
                object pit = colony.GetType().GetMethod("At").Invoke(colony, new object[] { 0 });
                return (Vector3)pit.GetType().GetField("Point").GetValue(pit);
            }
            return null;
        }

        private IEnumerator Round(string name, List<float> all, bool turning)
        {
            var times = new List<float>();
            float yaw = Self.eulerAngles.y;
            for (float began = Time.realtimeSinceStartup, t = 0f; t < TurnSeconds && Self; t = Time.realtimeSinceStartup - began)
            {
                GameServices.LocalBody.LookAt(turning ? yaw + 360f * t / TurnSeconds : yaw, turning ? 0f : 12f);
                yield return null;
                times.Add(Time.unscaledDeltaTime * 1000f);
            }
            all?.AddRange(times);
            Report(name, times);
        }

        private IEnumerator ArrivalFrames()
        {
            const float Doors = 3f, After = 20f;
            for (int trip = 1; ; trip++)
            {
                while (Line == null || !Stage(TrainStage.Arriving, true)) yield return null;
                var all = new List<(float at, float ms, int rocks)>();
                float began = Time.realtimeSinceStartup, open = -1f;
                while (Line != null && Line.ToCave && (open < 0f || Time.realtimeSinceStartup - open < After))
                {
                    yield return null;
                    if (open < 0f && Stage(TrainStage.Waiting, true)) open = Time.realtimeSinceStartup;
                    all.Add((Time.realtimeSinceStartup, Time.unscaledDeltaTime * 1000f, Spawned<IOreDeposit>().Count));
                }
                // The time a frame took is known in the next one, so a slow frame is written down one frame late.
                if (open < 0f) continue;
                string name = "arrival " + trip + (Host ? " host" : " client");
                Part(name + ", the train rolls in", all.Where(f => f.at < open).ToList());
                Part(name + ", first 3 s with open doors", all.Where(f => f.at >= open && f.at < open + Doors).ToList());
                Part(name + ", 3 to 20 s", all.Where(f => f.at >= open + Doors).ToList());
                Step("measure " + name + " longest frames: " + string.Join(", ", all.OrderByDescending(f => f.ms).Take(12).Select(f =>
                    f.ms.ToString("0", Plain) + " ms at " + (f.at - open).ToString("+0.00;-0.00", Plain) + " s with " + f.rocks + " rocks")));
                Step("measure " + name + ": all rocks stood " + (all.First(f => f.rocks == all.Max(g => g.rocks)).at - open).ToString("+0.00;-0.00", Plain) +
                     " s from the doors, " + (open - began).ToString("0.0", Plain) + " s of rolling in");
            }
        }

        private void Part(string name, List<(float at, float ms, int rocks)> frames)
        {
            Report(name, frames.Select(f => f.ms).ToList());
            Step("measure " + name + ": worst " + frames.Select(f => f.ms).DefaultIfEmpty(0f).Max().ToString("0", Plain) + " ms, over 25 ms: " +
                 frames.Count(f => f.ms > 25f) + ", over 50 ms: " + frames.Count(f => f.ms > 50f));
        }

        private void Report(string name, List<float> times)
        {
            var sorted = times.OrderBy(t => t).ToList();
            if (sorted.Count == 0) return;
            float average = times.Average();
            Step("measure frames " + name + ", scale " + CaveTest.Gfx.Sharpness.ToString("0.00", Plain) + ": " + (1000f / average).ToString("0.0", Plain) + " FPS, average " + average.ToString("0.00", Plain) + " ms, median " +
                 sorted[sorted.Count / 2].ToString("0.00", Plain) + " ms, slowest 1 % " + sorted[(int)(sorted.Count * .99f)].ToString("0.00", Plain) + " ms, " + sorted.Count + " frames");
        }
    }
}
