using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The monster test of NetSmoke: two instances play two working days in a cave that has a monster.
    //     -netsmoke host|client -day -monster [-shift <seconds>] [-port <n>] [-out <folder>]
    // Day 1: where the host put the monster and whether the client sees it there; nobody is attacked while the crew
    // stands still in the train; a loud noise makes it cross the cave (how far it gets, whether it stands stuck or
    // falls out of the cave, whether both machines see it at the same places); how far it hears through rock; then
    // the client swings its pickaxe and walks near it with a real keyboard and mouse, the host counts those noises,
    // and the monster catches the client. The dead client watches the host and the train goes home without the
    // monster. Day 2: the client lives again and a new monster waits somewhere else.
    // The test knows the monster only as a network object and reads its mood by name, the way it reads health.
    // A shift of 180 seconds gives every part its time.
    public sealed partial class NetSmoke
    {
        private bool monsterRun;
        private int stepsHeard, hitsHeard;
        private ulong baitId = ulong.MaxValue;
        private readonly RaycastHit[] rays = new RaycastHit[24];
        private readonly List<(double time, Vector3 at)> track = new List<(double, Vector3)>();

        private static CaveMonster Lairs => Day is DayManager manager ? manager.GetComponent<CaveMonster>() : null;

        // ---------- the monster, read from outside ----------

        private static Component Brain(NetworkObject monster) => monster ? monster.GetComponent("MonsterAI") : null;

        private static float Anger(NetworkObject monster)
        {
            var brain = Brain(monster);
            var number = brain ? brain.GetType().GetProperty("Anger") : null;
            return number != null ? (float)number.GetValue(brain) : 0f;
        }

        private static string Mood(NetworkObject monster)
        {
            var brain = Brain(monster);
            var state = brain ? brain.GetType().GetProperty("State") : null;
            return state != null ? state.GetValue(brain).ToString() : "none";
        }

        private static bool Quiet(NetworkObject monster)
        {
            string mood = Mood(monster);
            return (mood == "Idle" || mood == "Roam") && Anger(monster) < .05f;
        }

        // How many times farther than its radius a noise is heard, from the monster's own settings.
        private static float HearingMultiplier(NetworkObject monster)
        {
            var brain = Brain(monster);
            var field = brain ? brain.GetType().GetField("settings", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) : null;
            var settings = field != null ? field.GetValue(brain) : null;
            var number = settings != null ? settings.GetType().GetField("hearingMultiplier") : null;
            return number != null ? (float)number.GetValue(settings) : 1.65f;
        }

        private static int HealthOf(Transform body)
        {
            var health = body ? body.GetComponent("PlayerHealth") : null;
            var number = health ? health.GetType().GetProperty("Health") : null;
            return number != null ? (int)number.GetValue(health) : -1;
        }

        // The monster of a day on this machine, from the id the host wrote down.
        private NetworkObject Beast(int day)
        {
            string line = Read("host", "MONSTER " + day);
            var network = NetworkManager.Singleton;
            if (line == null || !network || !network.IsListening) return null;
            return network.SpawnManager.SpawnedObjects.TryGetValue(ulong.Parse(line.Split(' ')[0], Plain), out var monster) ? monster : null;
        }

        private static int MonstersAlive()
        {
            int count = 0;
            foreach (var thing in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
                if (thing && thing.GetComponent("MonsterAI")) count++;
            return count;
        }

        // The first solid thing on a ray that is no body and no moving floor: metres to it, or -1.
        private float FirstRock(Vector3 from, Vector3 direction, float length)
        {
            int count = Physics.RaycastNonAlloc(from, direction, rays, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = -1f;
            for (int i = 0; i < count; i++)
            {
                var collider = rays[i].collider;
                if (collider is CharacterController || collider.attachedRigidbody) continue;
                if (nearest < 0f || rays[i].distance < nearest) nearest = rays[i].distance;
            }
            return nearest;
        }

        // Is there rock on the straight line between two points, and about how many metres of it. The world says.
        private static bool Rock(Vector3 from, Vector3 to, out float metres)
        {
            metres = GameServices.World.RockBetween(from, to);
            return metres > .3f;
        }

        // The cave is a shell that only shows its inside. Whoever has the back of it nearest stands outside, in the rock.
        private bool InRock(Vector3 at)
        {
            bool rock = false;
            float closest = float.MaxValue;
            bool was = Physics.queriesHitBackfaces;
            foreach (var way in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                Physics.queriesHitBackfaces = false;
                float front = FirstFace(at, way);
                Physics.queriesHitBackfaces = true;
                float any = FirstFace(at, way);
                if (any < 0f || any >= closest) continue;
                closest = any;
                rock = front < 0f || any < front - .02f;
            }
            Physics.queriesHitBackfaces = was;
            return rock;
        }

        private readonly RaycastHit[] faces = new RaycastHit[96];

        private float FirstFace(Vector3 at, Vector3 way)
        {
            int count = Physics.RaycastNonAlloc(at, way, faces, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = -1f;
            for (int i = 0; i < count; i++)
                if (!(faces[i].collider is CharacterController) && !faces[i].collider.attachedRigidbody && (nearest < 0f || faces[i].distance < nearest))
                    nearest = faces[i].distance;
            return nearest;
        }

        // Follows the monster through the whole shift: it may never get through the rock.
        private IEnumerator OutOfRock(NetworkObject monster, int day)
        {
            var spots = GameServices.World.CaveSpots;
            // Does the check notice rock at all: a metre above a cave spot is air, a metre below it is not.
            int air = 0, below = 0, tried = Mathf.Min(20, spots.Count);
            for (int i = 0; i < tried; i++)
            {
                var spot = spots[i * spots.Count / tried].Position;
                if (!InRock(spot + Vector3.up)) air++;
                if (InRock(spot + Vector3.down)) below++;
            }
            Check(tried > 0 && air >= tried * .9f && below >= tried * .7f, "day " + day + ": the check tells air (" + air + ") from rock (" + below + ") at " + tried + " spots");
            float farthest = 0f, rock = 0f, seconds = 0f;
            int told = 0;
            Vector3 worst = default;
            while (monster)
            {
                var at = monster.transform.position;
                float near = float.MaxValue;
                foreach (var spot in spots) near = Mathf.Min(near, Vector3.Distance(spot.Position, at));
                if (near < 1000f && near > farthest) { farthest = near; worst = at; }
                seconds += .25f;
                if (InRock(at))
                {
                    rock += .25f;
                    if (told++ < 6) Step("  day " + day + ": the monster is in the rock at " + Text(at) + ", mood " + Mood(monster) + ", " + near.ToString("0.0", Plain) + " m from a cave spot");
                }
                yield return Wait(.25f);
            }
            Step("measure monster day " + day + ": watched for " + seconds.ToString("0", Plain) + " s, " + rock.ToString("0.0", Plain) +
                 " s in the rock, at most " + farthest.ToString("0.0", Plain) + " m from the nearest cave spot, at " + Text(worst));
            Check(seconds > 5f && rock < .5f, "day " + day + ": the monster never got into the rock");
        }

        // ---------- the host ----------

        private IEnumerator MonsterHost()
        {
            GameEvents.DayStarted += info => { started++; lastStarted = info; };
            GameEvents.PlayerDied += info => deaths.Add(info);
            GameEvents.NoiseMade += noise =>
            {
                if (noise.SourceClientId != baitId) return;
                if (noise.Kind == NoiseKind.Footstep) stepsHeard++;
                else if (noise.Kind == NoiseKind.Mining) hitsHeard++;
            };

            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Until(() => Players == 2, 90f, "the host sees 2 players");
            if (failed) yield break;
            yield return Until(() => Day != null && Line != null, 5f, "the day manager has spawned");
            if (failed) yield break;
            baitId = Other() != null ? Other().ClientId : ulong.MaxValue;
            var lairs = Lairs;
            Check(lairs && lairs.Prefab, "the day manager carries the monster's prefab");
            Check(lairs && !lairs.Current && MonstersAlive() == 0, "there is no monster in the lobby");
            if (!lairs) yield break;
            lairs.AtOnce = true;    // this test is about the monster itself, not about when it comes

            // ---------- day 1 ----------
            yield return MonsterTrip(1);
            if (failed) yield break;
            var monster = lairs.Current;
            ulong firstId = monster ? monster.NetworkObjectId : ulong.MaxValue;
            var first = lairs.Lair;
            Lair(1, monster);
            if (!monster) yield break;
            StartCoroutine(OutOfRock(monster, 1));
            yield return Still(monster);
            Mark("roaming");
            yield return Frames(5f, "monster day 1 on the host, the monster roams");
            yield return Lure(monster, true);
            yield return Lure(monster, false);
            Mark("luredone");
            yield return Hearing(monster);
            yield return Noise();
            yield return Bait(monster);
            if (failed) yield break;

            yield return Until(() => Stage(TrainStage.Leaving, false), Day.SecondsLeft + 20f, "day 1: the shift is over, the train leaves the cave");
            if (failed) yield break;
            yield return Wait(.3f);
            Check(!lairs.Current && !monster && MonstersAlive() == 0, "day 1: the monster was taken out of the cave when the doors had closed");
            yield return Until(() => Stage(TrainStage.Waiting, false) && Day.Phase == DayPhase.Settlement && InLobby(), 90f, "day 1: the train is home, settlement");
            if (failed) yield break;
            yield return Wait(1.5f);
            Check(MonstersAlive() == 0 && Keeper && Keeper.Stowed == 0, "day 1: no monster came to the lobby and nothing of it is kept (monsters " + MonstersAlive() +
                                                                       ", kept " + (Keeper ? Keeper.Stowed : -1) + ")");
            Check(SelfAlive && Other() != null && !Other().IsAlive, "day 1: the host is home alive, the caught client stays dead during settlement");
            yield return Until(() => Marked("client", "settled1"), 20f, "day 1: the client has looked at the settlement too");

            // ---------- day 2 ----------
            yield return MonsterTrip(2);
            if (failed) yield break;
            Check(Other() != null && Other().IsAlive, "day 2: the client lives again");
            var second = lairs.Current;
            Lair(2, second);
            if (!second) yield break;
            float apart = Vector3.Distance(first.Position, lairs.Lair.Position);
            Check(second.NetworkObjectId != firstId, "day 2: a new monster, not yesterday's (network id " + second.NetworkObjectId + ", yesterday " + firstId + ")");
            Step("measure monster day 2: yesterday's lair was room " + first.Room + " of yesterday's cave, today's is room " + lairs.Lair.Room +
                 " of a new cave, " + apart.ToString("0", Plain) + " m from yesterday's coordinates");
            yield return Until(() => Marked("client", "saw2"), 30f, "day 2: the client has seen the new monster");
            yield return Frames(4f, "monster day 2 on the host, the monster roams");
            foreach (var player in PlayerRegistry.All.ToArray()) player.ServerKill(DeathCause.Other);
            Step("day 2: the host killed both players to end the day");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby(), 120f, "day 2: the empty train is home");
            if (failed) yield break;
            yield return Wait(1f);
            Check(!lairs.Current && MonstersAlive() == 0, "day 2: no monster after the return");
            yield return Wait(1.5f);
            Step("the host quits now");
        }

        // The host orders the train and sits down in it, both ride to the cave, the shift begins.
        private IEnumerator MonsterTrip(int day)
        {
            Line.Order(CaveWanted);
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 8f, "day " + day + ": the train stands at the platform with open doors");
            if (failed) yield break;
            yield return Wait(1f);
            Check(Seat(HostSeat), "day " + day + ": the host stands in the first car");
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 150f,
                "day " + day + ": the shift has begun in the cave");
        }

        // Where the host put the monster of this shift.
        private void Lair(int day, NetworkObject monster)
        {
            var lairs = Lairs;
            Check(monster && monster.IsSpawned, "day " + day + ": the host put a monster into the cave when the shift started");
            if (!monster) return;
            var lair = lairs.Lair;
            var settings = Resources.FindObjectsOfTypeAll<CaveMonsterSettings>().FirstOrDefault();
            var world = GameServices.World;
            Write("MONSTER " + day + " " + monster.NetworkObjectId + " " + Numbers(lair.Position));
            Step("measure monster day " + day + ": lair in room " + lair.Room + ", " + lair.Walk.ToString("0", Plain) + " m of walking from the train stop, " +
                 lair.Straight.ToString("0.0", Plain) + " m in a straight line from the crew, " + (lair.Hidden ? "out of sight" : "in sight") + ", chosen from " +
                 world.CaveSpots.Count + " spots");
            Check(settings, "day " + day + ": the test found the monster's settings");
            if (!settings) return;
            Check(lair.Straight >= settings.straightDistance - .01f, "day " + day + ": the lair is at least " + settings.straightDistance.ToString("0", Plain) +
                                                                     " m in a straight line from the train and from every player");
            Check(lair.Walk >= settings.nearestWalk && lair.Walk <= settings.farthestWalk, "day " + day + ": the lair is at least " +
                settings.nearestWalk.ToString("0", Plain) + " m of walking from the train stop");
            Check(Vector3.Distance(monster.transform.position, lair.Position) < 3f && Mood(monster) != "none",
                "day " + day + ": the monster stands at its lair with its brain on, mood " + Mood(monster) + ", anger " + Anger(monster).ToString("0.00", Plain));
        }

        // Nobody leaves the train and nobody makes a sound. The start of the shift must not be a trap.
        private IEnumerator Still(NetworkObject monster)
        {
            int mine = Health(), theirs = Other() != null ? HealthOf(Other().Body) : -1;
            float nearest = float.MaxValue, angriest = 0f;
            for (float end = Time.realtimeSinceStartup + 10f; Time.realtimeSinceStartup < end && monster;)
            {
                nearest = Mathf.Min(nearest, Vector3.Distance(monster.transform.position, TrainFloor.position));
                angriest = Mathf.Max(angriest, Anger(monster));
                yield return null;
            }
            Step("measure monster: ten quiet seconds in the train: the monster stayed at least " + nearest.ToString("0.0", Plain) +
                 " m from the train, anger at most " + angriest.ToString("0.00", Plain) + ", mood " + Mood(monster));
            Check(deaths.Count == 0 && Health() == mine && Other() != null && Other().IsAlive && HealthOf(Other().Body) == theirs && nearest > 12f,
                "the start of the shift is no trap: nobody was hurt while the crew stood still in the train (health " + Health() + " and " +
                (Other() != null ? HealthOf(Other().Body) : -1) + ")");
        }

        // The noise radii the hearing part tries, and the share of the distance each is heard at in the open.
        private static readonly (string name, NoiseKind kind, float radius, float low, float high)[] Probes =
        {
            ("a walking step", NoiseKind.Footstep, 6f, .5f, .95f), ("a running step", NoiseKind.Footstep, 11f, .5f, .95f),
            ("a pickaxe hit", NoiseKind.Mining, 14f, .5f, .95f), ("a pickaxe hit far out of range", NoiseKind.Mining, 14f, 2.5f, 8f)
        };

        // How many of the hearing probes would find a cave spot behind at least two metres of rock, heard from here.
        private int ProbesFrom(Vector3 ear, float multiplier)
        {
            int found = 0;
            foreach (var probe in Probes)
            {
                float range = probe.radius * multiplier;
                foreach (var spot in GameServices.World.CaveSpots)
                {
                    var at = spot.Position + Vector3.up;
                    float away = Vector3.Distance(at, ear);
                    if (away < range * probe.low || away > range * probe.high || !Rock(ear, at, out float metres) || metres < 2f) continue;
                    found++;
                    break;
                }
            }
            return found;
        }

        // A loud noise some way off: the monster has to get there over the rock, without standing stuck and without
        // leaving the cave. First across open ground, where the way is short; then into another room, which shows
        // how it copes with tunnels (reported, not required) and brings it to a place the hearing part can use.
        // The host writes down where the monster is twice a second, for the client to compare.
        private IEnumerator Lure(NetworkObject monster, bool ownRoom)
        {
            var world = GameServices.World;
            var from = monster.transform.position;
            string name = ownRoom ? "lure across open ground" : "lure into another room";
            float multiplier = HearingMultiplier(monster);
            // The room it is in is the room of the nearest spot.
            int room = -1;
            float nearest = float.MaxValue, lowest = float.MaxValue;
            foreach (var spot in world.CaveSpots)
            {
                lowest = Mathf.Min(lowest, spot.Position.y);
                float away = Vector3.Distance(spot.Position, from);
                if (away >= nearest) continue;
                nearest = away;
                room = spot.Room;
            }
            CaveSpot goal = default;
            float chosen = -1f;
            int useful = -1;
            foreach (var spot in world.CaveSpots)
            {
                float away = Vector3.Distance(spot.Position, from);
                if (ownRoom)
                {
                    // In the open: the farthest spot within 20 m that it has a free line to.
                    if (away < 6f || away > 20f || away <= chosen || Rock(from + Vector3.up * .4f, spot.Position + Vector3.up, out _)) continue;
                }
                else
                {
                    // Another room, 20 to 40 m off: the one the hearing part gets most out of, then the nearest.
                    if (spot.Room == room || away < 20f || away > 40f) continue;
                    int probes = ProbesFrom(spot.Position + Vector3.up * .5f, multiplier);
                    if (probes < useful || probes == useful && away >= chosen) continue;
                    useful = probes;
                }
                chosen = away;
                goal = spot;
            }
            if (chosen < 0f)
            {
                Step("measure monster " + name + ": no such spot near the monster (it stands in room " + room + ")");
                yield break;
            }
            var noise = goal.Position + Vector3.up * .2f;
            float start = Vector3.Distance(from, noise), closest = start, travelled = 0f, stood = 0f, longest = 0f, floorless = 0f;
            float seconds = ownRoom ? 18f : 24f;
            var last = from;
            var moods = new List<string> { Mood(monster) };
            float nextNote = 0f, nextNoise = 0f;
            int noises = 0;
            for (float began = Time.realtimeSinceStartup, t = 0f; t < seconds && monster; t = Time.realtimeSinceStartup - began)
            {
                if (noises < 4 && t >= nextNoise)
                {
                    GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.ItemDrop, Radius = 24f, Position = noise, SourceClientId = NetworkManager.Singleton.LocalClientId });
                    noises++;
                    nextNoise = t + 2.5f;
                }
                var at = monster.transform.position;
                float moved = Vector3.Distance(at, last);
                travelled += moved;
                last = at;
                closest = Mathf.Min(closest, Vector3.Distance(at, noise));
                string mood = Mood(monster);
                if (moods[moods.Count - 1] != mood && moods.Count < 40) moods.Add(mood);
                // standing still counts only while it means to move
                bool going = mood == "Crawl" || mood == "Stalk" || mood == "Roam" || mood == "Creep";
                stood = going && moved < .002f ? stood + Time.unscaledDeltaTime : 0f;
                longest = Mathf.Max(longest, stood);
                // rock somewhere below it: it has not left the cave
                if (FirstRock(at + Vector3.up * .3f, Vector3.down, 60f) < 0f) floorless += Time.unscaledDeltaTime;
                if (t >= nextNote)
                {
                    nextNote = t + .5f;
                    Write("TRACK " + Line.Now.ToString("0.000", Plain) + " " + Numbers(at));
                }
                yield return null;
            }
            if (!monster) yield break;
            var end = monster.transform.position;
            Rock(from, noise, out float between);
            Step("measure monster " + name + ": a crash " + start.ToString("0.0", Plain) + " m away (about " + between.ToString("0.0", Plain) +
                 " m of rock on the straight line): it travelled " + travelled.ToString("0.0", Plain) + " m in " + seconds.ToString("0", Plain) +
                 " s and came within " + closest.ToString("0.0", Plain) + " m of the noise, longest stand-still while under way " +
                 longest.ToString("0.0", Plain) + " s, " + floorless.ToString("0.0", Plain) + " s without rock below it, it ended at height " +
                 end.y.ToString("0", Plain) + " (lowest spot of the cave " + lowest.ToString("0", Plain) + "), moods " + string.Join(" ", moods));
            Check(floorless < .5f && end.y > lowest - 6f, name + ": the monster stayed inside the cave, with rock below it");
            if (!ownRoom) yield break;
            Check(closest < start - 5f || closest < 4f, name + ": the monster came to the noise over the cave's rock (from " + start.ToString("0.0", Plain) +
                                                       " m to " + closest.ToString("0.0", Plain) + " m)");
            Check(longest < 8f, name + ": it did not stand stuck on its way (longest stand-still " + longest.ToString("0.0", Plain) + " s)");
        }

        // How far a noise carries to the monster when solid rock lies in between. For each kind of noise the cave
        // spot with the most rock on the straight line is taken, at 50 to 95 % of the distance the noise is heard
        // in the open, and for the last one far beyond that distance.
        private IEnumerator Hearing(NetworkObject monster)
        {
            var world = GameServices.World;
            float multiplier = HearingMultiplier(monster);
            // What the monster's own ear makes of rock: every spot of the cave with rock on the straight line to the
            // monster, asked the way MonsterHearing asks (AcousticWall.Trace, read by name).
            var trace = Type.GetType("MineYourBusiness.Player.AcousticWall")?.GetMethod("Trace",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (trace != null && monster)
            {
                int thin = 0, thinFree = 0, thick = 0, thickFree = 0;
                float thickest = 0f;
                var here = monster.transform.position;
                foreach (var spot in world.CaveSpots)
                {
                    var at = spot.Position + Vector3.up;
                    if (!Rock(here, at, out float metres) || metres < .5f) continue;
                    bool free = (bool)trace.Invoke(null, new object[] { at, here, 48f, null, null });
                    thickest = Mathf.Max(thickest, metres);
                    if (metres < 3f)
                    {
                        thin++;
                        if (free) thinFree++;
                    }
                    else
                    {
                        thick++;
                        if (free) thickFree++;
                    }
                }
                Step("measure hearing: the monster's hearing counts as a free path for sound " + thinFree + " of " + thin +
                     " cave spots behind less than 3 m of rock and " + thickFree + " of " + thick + " spots behind 3 m or more (the thickest about " +
                     thickest.ToString("0", Plain) + " m)");
            }
            foreach (var probe in Probes)
            {
                for (float end = Time.realtimeSinceStartup + 7f; Time.realtimeSinceStartup < end && monster && !Quiet(monster);) yield return null;
                if (!monster) yield break;
                float range = probe.radius * multiplier, most = -1f, far = 0f;
                var ear = monster.transform.position;
                Vector3 source = default;
                foreach (var spot in world.CaveSpots)
                {
                    var at = spot.Position + Vector3.up;
                    float away = Vector3.Distance(at, ear);
                    if (away < range * probe.low || away > range * probe.high || !Rock(ear, at, out float metres) || metres <= most) continue;
                    most = metres;
                    far = away;
                    source = at;
                }
                string head = "measure hearing: " + probe.name + " (noise radius " + probe.radius.ToString("0", Plain) + " m, heard up to " +
                              range.ToString("0.0", Plain) + " m in the open)";
                bool spotFound = most >= 3f;
                if (!spotFound)
                {
                    // Nobody can stand behind rock that near: then a point in the rock itself, where it is thickest.
                    most = -1f;
                    for (int i = 0; i < 36; i++)
                    {
                        var way = Quaternion.Euler(i % 3 == 0 ? 0f : i % 3 == 1 ? -18f : 18f, i * 10f, 0f) * Vector3.forward;
                        var at = ear + way * range * .8f;
                        float metres = world.RockBetween(ear, at);
                        if (metres <= most) continue;
                        most = metres;
                        far = range * .8f;
                        source = at;
                    }
                }
                if (most < 3f)
                {
                    Step(head + ": no 3 m of rock within that distance of the monster");
                    continue;
                }
                head += spotFound ? " made at a cave spot " : " made at a point in the rock ";
                float before = Anger(monster), top = before;
                string mood = Mood(monster), moods = mood;
                for (float began = Time.realtimeSinceStartup, t = 0f, next = 0f; t < 2.6f && monster; t = Time.realtimeSinceStartup - began)
                {
                    if (t >= next && next < 1.3f)
                    {
                        GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = probe.kind, Radius = probe.radius, Position = source, SourceClientId = NetworkManager.Singleton.LocalClientId });
                        next += .45f;
                    }
                    top = Mathf.Max(top, Anger(monster));
                    string now = Mood(monster);
                    if (!moods.EndsWith(now)) moods += " " + now;
                    yield return null;
                }
                bool heard = top > before + .02f || moods != mood;
                Step(head + far.ToString("0.0", Plain) + " m away behind about " + most.ToString("0.0", Plain) + " m of rock: " +
                     (top > before + .02f ? "heard clearly" : heard ? "heard faintly" : "not heard") + ", anger " + before.ToString("0.00", Plain) + " to " +
                     top.ToString("0.00", Plain) + ", moods " + moods);
            }
        }

        // The client steps out of the train and makes noise with its own keyboard and mouse. The host counts what of
        // it arrives as noise for the monster.
        private IEnumerator Noise()
        {
            stepsHeard = hitsHeard = 0;
            Mark("noisenow");
            yield return Until(() => Marked("client", "noisedone"), 40f, "noise: the client has swung its pickaxe and walked beside the train");
            yield return Wait(.5f);
            Step("measure monster noise: the host heard " + stepsHeard + " steps and " + hitsHeard + " pickaxe hits of the client");
            Check(hitsHeard >= 1, "noise: a pickaxe hit the client made with its mouse arrived on the host as noise (" + hitsHeard + ")");
            Check(stepsHeard >= 4, "noise: steps the client walked with its keyboard arrived on the host as noise (" + stepsHeard + ")");
        }

        // The client is put near the monster and goes on making noise. The host waits for the monster to catch it.
        private IEnumerator Bait(NetworkObject monster)
        {
            for (float end = Time.realtimeSinceStartup + 9f; Time.realtimeSinceStartup < end && monster && !Quiet(monster);) yield return null;
            if (!monster) yield break;
            var world = GameServices.World;
            var beast = monster.transform.position;
            CaveSpot place = default;
            float chosen = float.MaxValue;
            foreach (var spot in world.CaveSpots)
            {
                var at = spot.Position + Vector3.up;
                float away = Vector3.Distance(at, beast);
                if (away < 6.5f) continue;
                // Nearest first. A free line to the monster counts for ten metres, and more than 3 m up or down costs extra:
                // the monster may be where no spot lies at its height, and across the cave it would hear nothing.
                float cost = away + (Rock(beast, at, out _) ? 10f : 0f) + Mathf.Max(0f, Mathf.Abs(spot.Position.y - beast.y) - 3f) * 3f;
                if (cost >= chosen) continue;
                chosen = cost;
                place = spot;
            }
            Check(chosen < float.MaxValue, "bait: there is a cave spot near the monster for the client");
            if (chosen == float.MaxValue) yield break;
            float distance = Vector3.Distance(place.Position, beast);
            Write("BAIT " + Numbers(place.Position));
            Step("bait: the client is sent to " + Text(place.Position) + ", " + distance.ToString("0.0", Plain) + " m from the monster");
            StartCoroutine(Frames(25f, "monster day 1 on the host, the monster hunts"));
            int before = deaths.Count;
            float angriest = 0f, nextCrash = 3f;
            var moods = new List<string> { Mood(monster) };
            for (float began = Time.realtimeSinceStartup, t = 0f; t < 80f && deaths.Count == before && monster; t = Time.realtimeSinceStartup - began)
            {
                angriest = Mathf.Max(angriest, Anger(monster));
                string mood = Mood(monster);
                if (moods[moods.Count - 1] != mood && moods.Count < 60) moods.Add(mood);
                // Out of earshot of steps: a crash at the client's feet brings it nearer.
                if (t >= nextCrash && Vector3.Distance(monster.transform.position, place.Position) > 9f)
                {
                    GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.ItemDrop, Radius = 24f, Position = place.Position + Vector3.up * .2f, SourceClientId = NetworkManager.Singleton.LocalClientId });
                    nextCrash = t + 4f;
                }
                yield return null;
            }
            Step("measure monster bait: the monster's anger rose to " + angriest.ToString("0.00", Plain) + ", moods " + string.Join(" ", moods));
            Check(angriest > .2f, "bait: the monster got angry at the noise (" + angriest.ToString("0.00", Plain) + ")");
            bool caught = deaths.Count > before;
            Check(caught && deaths[deaths.Count - 1].ClientId == baitId && deaths[deaths.Count - 1].Cause == DeathCause.Monster,
                "bait: the monster caught the client, who died of " + (caught ? deaths[deaths.Count - 1].Cause.ToString() : "nothing"));
            Check(SelfAlive && Platforms.Riding == Platforms.Train, "bait: the host stood in the train all the time and is alive");
        }

        // ---------- the client ----------

        private IEnumerator MonsterClient()
        {
            Devices();
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2, 30f, "the client stands in the lobby and sees 2 players");
            yield return Until(() => Day != null && Line != null, 5f, "the day manager has arrived on the client");
            if (failed) yield break;
            Check(MonstersAlive() == 0, "the client sees no monster in the lobby");

            // ---------- day 1 ----------
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 200f,
                "day 1: the client rode to the cave, the shift has begun");
            if (failed) yield break;
            Check(Platforms.Riding == Platforms.Train && SelfAlive, "day 1: the client stands in the train");
            yield return SeeMonster(1);
            var monster = Beast(1);
            StartCoroutine(Tracker(monster));
            yield return Until(() => Marked("host", "roaming"), 40f, "day 1: the quiet seconds in the train are over");
            Check(SelfAlive && Health() == 100, "day 1: nothing touched the client in the train (health " + Health() + ")");
            yield return Frames(5f, "monster day 1 on the client, the monster roams");
            yield return Until(() => Marked("host", "luredone"), 90f, "day 1: the host has lured the monster across the cave");
            CompareTrack();
            yield return Until(() => Marked("host", "noisenow"), 120f, "day 1: the host is ready to count the client's noise");
            yield return MakeNoise();
            yield return Until(() => Read("host", "BAIT") != null, 60f, "day 1: the host says where the client should make noise next");
            if (failed) yield break;
            yield return BeBait(monster);
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !GameServices.World.CaveReady, Day.SecondsLeft + 120f,
                "day 1: the dead client's machine travelled home with the crew");
            if (failed) yield break;
            yield return Wait(1f);
            Check(!Beast(1) && MonstersAlive() == 0, "day 1: no monster came to the lobby on the client");
            Check(!SelfAlive && Day.Phase == DayPhase.Settlement, "day 1: the client is still dead during settlement");
            Mark("settled1");

            // ---------- day 2 ----------
            yield return Until(() => SelfAlive, 60f, "day 2: the host's order brought the client back to life");
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 200f,
                "day 2: the client rode to the cave, the shift has begun");
            if (failed) yield break;
            yield return SeeMonster(2);
            Mark("saw2");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !GameServices.World.CaveReady, 150f, "day 2: home again");
            yield return Wait(1f);
            Check(MonstersAlive() == 0, "day 2: no monster in the lobby on the client");
        }

        // The client finds the monster the host wrote down and compares the place.
        private IEnumerator SeeMonster(int day)
        {
            yield return Until(() => Read("host", "MONSTER " + day) != null, 20f, "day " + day + ": the host says where it put the monster");
            if (failed) yield break;
            yield return Until(() => Beast(day), 5f, "day " + day + ": the monster exists on the client");
            if (failed) yield break;
            var monster = Beast(day);
            string[] part = Read("host", "MONSTER " + day).Split(' ');
            var lair = new Vector3(float.Parse(part[1], Plain), float.Parse(part[2], Plain), float.Parse(part[3], Plain));
            float off = Vector3.Distance(monster.transform.position, lair);
            // It may have taken its first steps by now.
            Check(off < 5f && Mood(monster) != "none", "day " + day + ": the client sees the monster at its lair, " + off.ToString("0.00", Plain) +
                                                       " m from the place the host wrote down, mood " + Mood(monster));
            Check(MonstersAlive() == 1, "day " + day + ": one monster on the client (" + MonstersAlive() + ")");
        }

        // Where this machine draws the monster, with the server's time, for the comparison with the host's notes.
        private IEnumerator Tracker(NetworkObject monster)
        {
            track.Clear();
            var end = new WaitForEndOfFrame();
            while (monster && !Marked("host", "luredone") && track.Count < 60000)
            {
                yield return end;
                if (monster && Line != null) track.Add((Line.Now, monster.transform.position));
            }
        }

        // Every place the host wrote down against the nearest place this machine drew within the next half second
        // (what this machine shows is a little older than what the host has).
        private void CompareTrack()
        {
            float worst = 0f, moved = 0f;
            int compared = 0;
            Vector3 last = default;
            try
            {
                foreach (string line in File.ReadAllLines(Path.Combine(folder, "host.txt")))
                {
                    if (!line.StartsWith("TRACK ")) continue;
                    string[] part = line.Split(' ');
                    double time = double.Parse(part[1], Plain);
                    var there = new Vector3(float.Parse(part[2], Plain), float.Parse(part[3], Plain), float.Parse(part[4], Plain));
                    float best = float.MaxValue;
                    foreach (var mine in track)
                        if (mine.time >= time - .05 && mine.time <= time + .5) best = Mathf.Min(best, Vector3.Distance(mine.at, there));
                    if (best == float.MaxValue) continue;
                    if (compared > 0) moved += Vector3.Distance(there, last);
                    last = there;
                    worst = Mathf.Max(worst, best);
                    compared++;
                }
            }
            catch (IOException)
            {
            }
            Step("measure monster: " + compared + " places of the moving monster compared, this machine draws it at most " + worst.ToString("0.00", Plain) +
                 " m from where the host has it, while it moved " + moved.ToString("0.0", Plain) + " m");
            Check(compared >= 20 && worst < .6f, "the monster is at the same place on both machines while it moves");
        }

        // Beside the train, far from the monster: two swings of the pickaxe at the floor and some steps in a circle.
        private IEnumerator MakeNoise()
        {
            var body = GameServices.LocalBody;
            Check(Beside(ClientSeat.x, out var place), "noise: found the cave platform beside the train");
            body.Teleport(place, Self.eulerAngles.y);
            yield return Until(() => Platforms.Riding == Platforms.None, 3f, "noise: the client stands on the platform beside the train");
            yield return Grab();
            float yaw = Self.eulerAngles.y;
            body.LookAt(yaw, 70f);
            yield return Wait(.4f);
            for (int i = 0; i < 2; i++)
            {
                yield return Grab();
                yield return Click();
                yield return Wait(1.2f);
            }
            body.LookAt(yaw, 0f);
            float walked = 0f;
            var last = Self.position;
            for (float end = Time.realtimeSinceStartup + 6f; Time.realtimeSinceStartup < end && SelfAlive;)
            {
                if (Cursor.lockState != CursorLockMode.Locked) yield return Grab();
                Walk(true);
                Turn(Self.eulerAngles.y + 70f);
                walked += Flat(Self.position, last);
                last = Self.position;
                yield return null;
            }
            Walk(false);
            Step("noise: the client swung its pickaxe twice and walked " + walked.ToString("0", Plain) + " m in circles on the platform");
            yield return Wait(.5f);
            Mark("noisedone");
        }

        // The client as bait: a pickaxe swung at the floor, then steps round and round until the monster has come.
        // The film plays the same part for a shorter time and asks for nothing.
        private IEnumerator BeBait(NetworkObject monster, float seconds = 85f, bool test = true)
        {
            var place = Parse(Read("host", "BAIT"));
            var body = GameServices.LocalBody;
            Vector3 d = monster ? monster.transform.position - place : Vector3.forward;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            body.Teleport(place + Vector3.up * .08f, yaw);
            yield return Until(() => Platforms.Riding == Platforms.None, 3f, "bait: the client stands in the cave, " + d.magnitude.ToString("0.0", Plain) + " m from the monster");
            yield return Grab();
            body.LookAt(yaw, 70f);
            yield return Wait(.4f);
            for (int i = 0; i < 3 && SelfAlive; i++)
            {
                yield return Grab();
                yield return Click();
                yield return Wait(1.2f);
            }
            body.LookAt(yaw, 0f);
            float walked = 0f, began = Time.realtimeSinceStartup;
            var last = Self.position;
            int health = Health(), lowest = health;
            while (SelfAlive && Time.realtimeSinceStartup - began < seconds && (test || !Marked("host", "film_baitend")))
            {
                if (Cursor.lockState != CursorLockMode.Locked) yield return Grab();
                Walk(true);
                Turn(Self.eulerAngles.y + 70f);
                walked += Flat(Self.position, last);
                last = Self.position;
                lowest = Mathf.Min(lowest, Health());
                yield return null;
            }
            Walk(false);
            float took = Time.realtimeSinceStartup - began;
            Step("measure monster bait: the client walked " + walked.ToString("0", Plain) + " m in circles for " + took.ToString("0", Plain) +
                 " s, its health went from " + health + " to " + lowest + (monster ? ", the monster is " +
                 Vector3.Distance(monster.transform.position, Self.position).ToString("0.0", Plain) + " m away, mood " + Mood(monster) : ""));
            if (!test) yield break;
            Check(!SelfAlive, "bait: the monster caught the client");
            if (SelfAlive) yield break;
            // The eyes stay in the falling body for 3.1 s, until they close.
            yield return Wait(4.5f);
            var other = Other();
            var eyes = body.Eyes;
            float watching = eyes && other != null ? Vector3.Distance(eyes.transform.position, other.Body.position) : -1f;
            Check(watching >= 0f && watching < 12f && other.IsAlive, "bait: the dead client watches the living host, its camera is " + watching.ToString("0.0", Plain) + " m from the host");
        }

        // ---------- the film ----------
        //     -netsmoke host|client -day -monster -film <folder> [-shots <folder>] -shift 115
        // Two days for the camera, cut down to about a minute: the shift starts, the host and the client look at the
        // monster from a quiet place, a crash makes it cross its room, the client makes noise and is hunted, the
        // train leaves without the monster, and the next day another one waits somewhere else. The host directs, as
        // in the day film. Players are put in place by hand, because every step would be heard.

        // Stands and keeps looking at a point that may move, for the camera.
        private IEnumerator Gaze(Func<Vector3> at, Func<bool> until, float seconds)
        {
            var body = GameServices.LocalBody;
            float end = Time.realtimeSinceStartup + seconds;
            float yaw = Self ? Self.eulerAngles.y : 0f, pitch = 0f;
            while (!until() && Time.realtimeSinceStartup < end)
            {
                if (body != null && body.Eyes && SelfAlive)
                {
                    Vector3 d = at() - body.Eyes.transform.position;
                    yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 140f * Time.unscaledDeltaTime);
                    pitch = Mathf.MoveTowards(pitch, -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, 90f * Time.unscaledDeltaTime);
                    body.LookAt(yaw, pitch);
                }
                yield return null;
            }
        }

        // A cave spot to watch a point from: a free line to it, between nearest and farthest metres away, and away
        // from the places already taken.
        private bool Lookout(Vector3 target, float nearest, float farthest, List<Vector3> taken, out Vector3 place)
        {
            place = default;
            float best = float.MaxValue;
            foreach (var spot in GameServices.World.CaveSpots)
            {
                var eye = spot.Position + Vector3.up * 1.6f;
                float away = Vector3.Distance(eye, target);
                if (away < nearest || away > farthest || Rock(eye, target, out _)) continue;
                bool crowded = false;
                foreach (var other in taken)
                    if (Vector3.Distance(other, spot.Position) < 2.5f) crowded = true;
                if (crowded || away >= best) continue;
                best = away;
                place = spot.Position;
            }
            return best < float.MaxValue;
        }

        // The best place to watch a point from: near and with a free line first, then farther, then any spot near it.
        private bool Watchpoint(Vector3 target, List<Vector3> taken, out Vector3 place)
        {
            if (Lookout(target, 9f, 16f, taken, out place) || Lookout(target, 6f, 24f, taken, out place) || Lookout(target, 5f, 34f, taken, out place)) return true;
            float best = float.MaxValue;
            foreach (var spot in GameServices.World.CaveSpots)
            {
                float away = Vector3.Distance(spot.Position, target);
                if (away < 7f || away >= best) continue;
                best = away;
                place = spot.Position;
            }
            return false;
        }

        // Floor a step to the side of a place, seen from there towards a point: for a second player at the same lookout.
        private static Vector3 NextTo(Vector3 place, Vector3 lookAt)
        {
            var side = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(lookAt - place, Vector3.up).normalized) * 1.7f;
            return Physics.Raycast(place + side + Vector3.up * 1.5f, Vector3.down, out var hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? hit.point : place;
        }

        private void StandAt(Vector3 place, Vector3 lookAt)
        {
            Vector3 d = lookAt - place;
            GameServices.LocalBody.Teleport(place + Vector3.up * .08f, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
        }

        private IEnumerator MonsterFilmHost()
        {
            GameEvents.PlayerDied += info => deaths.Add(info);
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Until(() => Players == 2 && Day != null && Line != null, 90f, "the host sees 2 players and the day manager");
            if (failed) yield break;
            menu = FindFirstObjectByType<CaveTest.NetMenu>();
            if (menu) menu.SampleAddress = SampleAddress;
            var world = GameServices.World;
            var lairs = Lairs;
            if (lairs) lairs.AtOnce = true;
            var taken = new List<Vector3>();
            yield return Wait(1.5f);

            // ---------- day 1: the shift starts ----------
            Line.Order(0);
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 8f, "film: the train stands at the platform");
            if (failed) yield break;
            yield return Wait(1f);
            Check(Seat(HostSeat), "film: the host stands in the first car");
            yield return Until(() => Stage(TrainStage.Arriving, true) && Age >= world.TrainSeconds(TrainStage.Arriving) - 3.2f || Stage(TrainStage.Waiting, true), 150f,
                "film: the train rolls into the cave");
            if (failed) yield break;
            yield return Say("A new shift in Rusty Vein. Somewhere in this cave the host has put a monster");
            Roll();
            yield return Watch(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && Age >= 2.6f, 10f);
            yield return Snap("etap3_01_shift_starts");
            yield return Watch(() => false, 1.2f);
            Cut();
            var monster = lairs.Current;
            Lair(1, monster);
            if (!monster) yield break;
            Func<Vector3> beast = () => monster ? monster.transform.position + Vector3.up * .2f : Vector3.zero;

            // ---------- it waits ----------
            if (!Watchpoint(beast(), taken, out var mine)) Step("film: no place with a free line to the monster, the host stands at the nearest spot");
            taken.Add(mine);
            if (!Lookout(beast(), 9f, 18f, taken, out var theirs) && !Lookout(beast(), 6f, 26f, taken, out theirs)) theirs = NextTo(mine, beast());
            taken.Add(theirs);
            StandAt(mine, beast());
            Write("LOOKOUT 1 " + Numbers(theirs));
            yield return Wait(1.2f);
            yield return Say("It starts " + lairs.Lair.Walk.ToString("0", Plain) + " m of walking from the train, out of sight, and waits");
            Roll();
            yield return Gaze(beast, () => false, 5.5f);
            yield return Snap("etap3_02_it_waits");
            yield return Gaze(beast, () => false, 1.5f);
            Cut();

            // ---------- a crash across its room ----------
            int room = -1;
            float near = float.MaxValue, far = -1f;
            Vector3 crash = default;
            foreach (var spot in world.CaveSpots)
            {
                float away = Vector3.Distance(spot.Position, beast());
                if (away >= near) continue;
                near = away;
                room = spot.Room;
            }
            foreach (var spot in world.CaveSpots)
            {
                float away = Vector3.Distance(spot.Position, beast());
                if (spot.Room != room || away <= far || Vector3.Distance(spot.Position, mine) < 6f || Vector3.Distance(spot.Position, theirs) < 6f) continue;
                far = away;
                crash = spot.Position + Vector3.up * .2f;
            }
            yield return Say("It hunts by sound. A crash across the room, and it goes to look");
            Roll();
            if (far > 0f)
                for (int i = 0; i < 3; i++)
                {
                    GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.ItemDrop, Radius = 24f, Position = crash, SourceClientId = NetworkManager.Singleton.LocalClientId });
                    yield return Gaze(beast, () => false, 2.6f);
                    if (i == 1) yield return Snap("etap3_03_follows_the_crash");
                }
            yield return Gaze(beast, () => false, 2f);
            Cut();

            // ---------- the client is the noise ----------
            for (float end = Time.realtimeSinceStartup + 6f; Time.realtimeSinceStartup < end && monster && !Quiet(monster);) yield return Gaze(beast, () => true, .1f);
            Vector3 bait = default;
            float cost = float.MaxValue;
            foreach (var spot in world.CaveSpots)
            {
                var at = spot.Position + Vector3.up;
                float away = Vector3.Distance(at, beast());
                if (away < 6.5f || Mathf.Abs(spot.Position.y - beast().y) > 3f || Vector3.Distance(spot.Position, mine) < 7f) continue;
                float price = away + (Rock(beast(), at, out _) ? 30f : 0f);
                if (price >= cost) continue;
                cost = price;
                bait = spot.Position;
            }
            Check(cost < float.MaxValue, "film: found a place near the monster for the client");
            Write("BAIT " + Numbers(bait));
            yield return Say("The client swings its pickaxe and walks. The monster hears every step");
            yield return Wait(.8f);
            Roll();
            int before = deaths.Count;
            var other = Other();
            Func<Vector3> scene = () => other != null && other.Body && other.IsAlive ? (other.Body.position + beast()) * .5f + Vector3.up * .5f : beast();
            float nextCrash = 4f;
            bool shot = false;
            for (float began = Time.realtimeSinceStartup, t = 0f; t < 30f && deaths.Count == before && Day.SecondsLeft > 22f; t = Time.realtimeSinceStartup - began)
            {
                yield return Gaze(scene, () => true, .05f);
                if (!shot && t > 7f)
                {
                    shot = true;
                    yield return Snap("etap3_04_the_hunt");
                }
                if (t >= nextCrash && monster && Vector3.Distance(monster.transform.position, bait) > 9f)
                {
                    GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.ItemDrop, Radius = 24f, Position = bait + Vector3.up * .2f, SourceClientId = NetworkManager.Singleton.LocalClientId });
                    nextCrash = t + 4f;
                }
            }
            bool caught = deaths.Count > before;
            yield return Gaze(scene, () => false, caught ? 1.6f : .4f);
            Cut();
            Mark("film_baitend");
            Step("film: the client was " + (caught ? "caught, cause " + deaths[deaths.Count - 1].Cause : "not caught in time"));
            if (caught)
            {
                yield return Say("Caught. The dead crewmate watches the living one");
                Roll();
                yield return Gaze(beast, () => false, 3.2f);
                yield return Snap("etap3_05_caught");
                yield return Gaze(beast, () => false, 1.6f);
                Cut();
            }

            // ---------- home without it ----------
            Check(Seat(HostSeat), "film: the host is back in the first car");
            yield return Until(() => Day.SecondsLeft <= 5.5f || !Stage(TrainStage.Waiting, true), 200f, "film: the shift is nearly over");
            yield return Say("The train leaves. The monster stays behind, and is gone");
            Roll();
            yield return Watch(() => Stage(TrainStage.Leaving, false) && Age >= 4.2f, 22f);
            Cut();
            yield return Wait(.5f);
            Check(!lairs.Current && MonstersAlive() == 0, "film: the monster was taken out when the train left");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby(), 90f, "film: the train is home");
            if (failed) yield break;
            yield return Wait(2f);

            // ---------- day 2: another one, somewhere else ----------
            Line.Order(0);
            yield return Until(() => Stage(TrainStage.Boarding, true), 6f, "film: the next order started day 2");
            Check(Seat(HostSeat), "film: the host stands in the first car again");
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && world.CaveReady, 150f, "film: day 2 has begun in a new cave");
            if (failed) yield break;
            var second = lairs.Current;
            Lair(2, second);
            if (second)
            {
                Func<Vector3> next = () => second ? second.transform.position + Vector3.up * .2f : Vector3.zero;
                taken.Clear();
                if (!Watchpoint(next(), taken, out mine)) Step("film: no place with a free line to the second monster, the host stands at the nearest spot");
                taken.Add(mine);
                if (!Lookout(next(), 8f, 20f, taken, out theirs) && !Lookout(next(), 6f, 28f, taken, out theirs)) theirs = NextTo(mine, next());
                StandAt(mine, next());
                Write("LOOKOUT 2 " + Numbers(theirs));
                yield return Wait(1.2f);
                yield return Say("Day 2: a new cave, and a new monster in another place");
                Roll();
                yield return Gaze(next, () => false, 4.5f);
                yield return Snap("etap3_06_next_day");
                yield return Gaze(next, () => false, 1.5f);
                Cut();
            }
            foreach (var player in PlayerRegistry.All.ToArray()) player.ServerKill(DeathCause.Other);
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby(), 120f, "film: the last train is home");
            Mark("film_end");
            yield return Wait(1.5f);
        }

        private IEnumerator MonsterFilmClient()
        {
            yield return Wait(3f);
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 30f, "the client stands in the lobby and sees 2 players");
            if (failed) yield break;
            menu = FindFirstObjectByType<CaveTest.NetMenu>();
            if (menu) menu.SampleAddress = SampleAddress;
            StartCoroutine(FollowCaptions());
            var world = GameServices.World;

            // ---------- day 1 ----------
            yield return Watch(() => Read("host", "LOOKOUT 1") != null && Beast(1), 240f);
            var monster = Beast(1);
            if (!monster)
            {
                Fail("film: the client never saw the first monster");
                yield break;
            }
            Func<Vector3> beast = () => monster ? monster.transform.position + Vector3.up * .2f : Vector3.zero;
            StandAt(Parse(Read("host", "LOOKOUT 1")), beast());
            yield return Gaze(beast, () => false, 6f);
            yield return Snap("etap3_02b_it_waits_client");
            yield return Gaze(beast, () => Read("host", "BAIT") != null, 60f);
            yield return BeBait(monster, 34f, false);
            Walk(false);
            yield return Wait(1.2f);
            if (!SelfAlive)
            {
                // The picture waits for the host's caption about it.
                for (float end = Time.realtimeSinceStartup + 8f; Time.realtimeSinceStartup < end && !caption.StartsWith("Caught");) yield return null;
                yield return Wait(1.4f);
                yield return Snap("etap3_05b_spectating");
            }
            else
            {
                // Not caught: back into the train before it leaves.
                Seat(ClientSeat);
            }
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !world.CaveReady, 300f, "film: the client's machine came home");

            // ---------- day 2 ----------
            yield return Watch(() => Read("host", "LOOKOUT 2") != null && Beast(2), 240f);
            var second = Beast(2);
            if (second)
            {
                Func<Vector3> next = () => second ? second.transform.position + Vector3.up * .2f : Vector3.zero;
                StandAt(Parse(Read("host", "LOOKOUT 2")), next());
                yield return Gaze(next, () => false, 5f);
                yield return Snap("etap3_06b_next_day_client");
                yield return Gaze(next, () => !SelfAlive, 20f);
            }
            yield return Until(() => Marked("host", "film_end") || InMenu(), 150f, "film: the host finished");
            yield return Wait(.8f);
        }
    }
}
