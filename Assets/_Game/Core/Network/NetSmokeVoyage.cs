using System;
using System.Collections;
using System.Linq;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // Two trips to one of the caves, ordered at the terminal of the platform the way players do it.
    //     -netsmoke host|client -voyage [-cave <0 to 2>] [-shift <seconds>]     (host with -nomonster)
    // Trip 1: both build the same cave. The client falls out under the map and is brought back. Then it drowns (in a cave
    // without deep water a danger kills it), and the train brings the crew home by its timetable. Trip 2: the client is
    // alive again and the cave is another one. A danger kills the client, then the host dies too: the train still comes home.
    public sealed partial class NetSmoke
    {
        private bool voyageRun;

        private static CaveTest.World TheCave => FindAnyObjectByType<CaveTest.World>();

        private IEnumerator OrderAtTerminal(int cave, string label)
        {
            Stand(HostAtTerminal, Terminal);
            yield return Wait(1.2f);
            yield return Face(Terminal);
            yield return Wait(.6f);
            yield return Tap(Key.E);
            yield return Wait(1.9f);
            yield return Tap(Key.Digit1 + cave);
            yield return Wait(.6f);
            yield return Snap("voyage_terminal_" + cave);
            yield return Tap(Key.E);
            yield return Until(() => Stage(TrainStage.Coming, true) || Stage(TrainStage.Boarding, true), 5f, label + ": the terminal sold a ticket");
            if (!failed) Check(Line.CaveType == cave, label + ": the ticket is for cave " + cave + " (" + Line.CaveType + ")");
        }

        // From the order to open doors in the cave. Whoever is not on board is pulled in.
        private IEnumerator Voyage(int day, int cave)
        {
            yield return Until(() => Stage(TrainStage.Closing, true), 60f, "trip " + day + ": the doors close");
            if (failed) yield break;
            yield return Until(InCave, 150f, "trip " + day + ": this machine stands in the cave");
            if (failed) yield break;
            Check(Line.CaveType == cave && Caves == 1, "trip " + day + ": cave " + cave + " (" + Line.CaveType + "), seed " + Line.Seed);
            string mine = Read(mode, "CHECKSUM " + day), theirs = null;
            for (float t = 0; t < 20f && theirs == null; t += .25f)
            {
                theirs = Read(OtherRole, "CHECKSUM " + day);
                if (theirs == null) yield return Wait(.25f);
            }
            Check(mine != null && mine == theirs, "trip " + day + ": both machines built the same cave, checksum " + mine + " and " + theirs);
        }

        // A place under water, deep enough for a whole player.
        private static bool Deep(out Vector3 place)
        {
            place = default;
            var world = GameServices.World;
            foreach (var spot in world.CaveSpots.OrderBy(s => s.Distance))
                for (int i = 0; i < 48; i++)
                {
                    var at = spot.Position + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * (1 + i / 8) * 1.5f;
                    float top = world.WaterAt(at);
                    if (top < at.y - 12f || !Physics.Raycast(new Vector3(at.x, top + .1f, at.z), Vector3.down, out var ground, 12f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || top - ground.point.y < 2.6f) continue;
                    if (Physics.CheckCapsule(ground.point + Vector3.up * .6f, ground.point + Vector3.up * 1.6f, .35f, Physics.DefaultRaycastLayers,
                            QueryTriggerInteraction.Ignore)) continue;
                    place = ground.point + Vector3.up * .1f;
                    return true;
                }
            return false;
        }

        private static float OwnHealth => Self.GetComponent<PlayerHealth>().Health;

        private IEnumerator VoyageHost()
        {
            Devices();
            int cave = Number("-cave", 0);
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 90f, "the host sees 2 players");
            if (failed) yield break;
            yield return Wait(2f);
            for (int trip = 1; trip <= 2; trip++)
            {
                if (trip > 1)
                {
                    // One ride a day: the terminal sells nothing before the crew has slept.
                    ((DayManager)Day).ServerSleepNow();
                    yield return Until(() => Day.Phase == DayPhase.Lobby && GameServices.Night.Part == NightPart.None, NightOver, "trip " + trip + ": the crew has slept");
                    yield return Wait(.5f);
                }
                yield return OrderAtTerminal(cave, "trip " + trip);
                if (failed) yield break;
                yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 8f, "trip " + trip + ": the train stands at the platform");
                if (failed) yield break;
                yield return Until(() => Other() != null && Other().IsAlive, 5f, "trip " + trip + ": the client is alive");
                yield return Wait(1f);
                Check(Seat(HostSeat), "trip " + trip + ": the host stands in the first car");
                yield return Voyage(trip, cave);
                if (failed) yield break;
                yield return Wait(1f);
                yield return Snap("voyage_cave" + cave + "_trip" + trip);
                if (trip == 1 && cave == 2) yield return WorldTest("pier");
                if (trip == 1)
                {
                    yield return Until(() => Marked("client", "dead"), Day.SecondsLeft, "trip 1: the client is done");
                    yield return Until(() => Other() != null && !Other().IsAlive, 4f, "trip 1: the host sees it dead too");
                    // Home by the timetable: the host waits in the train.
                    Check(Seat(HostSeat), "trip 1: the host is back in the train, " + Day.SecondsLeft.ToString("0", Plain) + " s before it leaves");
                    yield return Until(() => Stage(TrainStage.Closing, false), Day.SecondsLeft + 10f, "trip 1: the train leaves by its timetable");
                }
                else
                {
                    yield return Until(() => Marked("client", "again"), 60f, "trip 2: a danger killed the client");
                    Self.GetComponent<PlayerHealth>().ServerKill(DeathCause.Other);
                }
                yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby(), 120f, "trip " + trip + ": the train is home");
                if (failed) yield break;
                Check(Caves == 0, "trip " + trip + ": the cave is gone (" + Caves + ")");
                if (trip == 1) Check(SelfAlive, "trip 1: the host is home alive");
                yield return Wait(2f);
            }
            yield return Until(() => Marked("client", "home"), 30f, "the client is home too");
            Step("the host quits now");
        }

        // What a cave-in, a gas blast or a falling rock does, until the player is dead.
        private IEnumerator ByDanger(string label)
        {
            var game = FindAnyObjectByType<CaveTest.Game>();
            for (int i = 0; i < 12 && SelfAlive; i++)
            {
                game.Hit(Vector3.up * 3f, 60, true, null);
                yield return Wait(1.5f);
            }
            yield return Until(() => !SelfAlive, 6f, label + ": a danger of the cave killed it");
        }

        private IEnumerator VoyageClient()
        {
            Devices();
            int cave = Number("-cave", 0);
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 30f, "the client stands in the lobby");
            if (failed) yield break;
            yield return Voyage(1, cave);
            if (failed) yield break;
            yield return Wait(3f);

            // ---------- out of the map ----------
            var fall = TheCave.spawn;
            fall.y = TheCave.cave.Lowest - 8f;
            GameServices.LocalBody.Teleport(fall, 0f);
            yield return Until(() => Self.position.y > fall.y + 4f, 8f, "trip 1: under the map it is brought back");
            yield return Wait(2f);
            Check(SelfAlive && Self.position.y > TheCave.cave.Lowest - 2f && Flat(Self.position, TheCave.spawn) < 12f,
                "trip 1: it stands in the cave again, " + Text(Self.position) + ", health " + OwnHealth.ToString("0", Plain));

            // ---------- no air ----------
            if (Deep(out var place))
            {
                float began = Time.realtimeSinceStartup;
                Step("trip 1: under water at " + Text(place) + ", " + (GameServices.World.WaterAt(place) - place.y).ToString("0.0", Plain) + " m deep");
                bool shot = false;
                while (Time.realtimeSinceStartup - began < 60f && SelfAlive)
                {
                    // It floats up by itself, so it is held down.
                    if (Self.position.y > place.y + .5f || Flat(Self.position, place) > 2f) GameServices.LocalBody.Teleport(place, Self.eulerAngles.y);
                    if (!shot && Time.realtimeSinceStartup - began > 6f) { shot = true; yield return Snap("voyage_under_water"); }
                    yield return null;
                }
                float lasted = Time.realtimeSinceStartup - began;
                Check(!SelfAlive && lasted > 15f, "trip 1: it drowned after " + lasted.ToString("0.0", Plain) + " s without air");
            }
            else
            {
                Check(cave != 2, "trip 1: this cave has no deep water");
                yield return ByDanger("trip 1");
            }
            if (failed) yield break;
            Mark("dead");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !GameServices.World.CaveReady, Day.SecondsLeft + 120f,
                "trip 1: the dead client came home with the crew");
            if (failed) yield break;

            // ---------- trip 2 ----------
            yield return Until(() => SelfAlive, 60f, "trip 2: alive again");
            if (failed) yield break;
            string first = Read(mode, "CHECKSUM 1");
            yield return Voyage(2, cave);
            if (failed) yield break;
            Check(Read(mode, "CHECKSUM 2") != first, "trip 2: the cave is another one");
            yield return Wait(2f);
            yield return ByDanger("trip 2");
            if (failed) yield break;
            Mark("again");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !GameServices.World.CaveReady && SelfAlive, 120f, "trip 2: home and alive");
            Mark("home");
            yield return Wait(2f);
        }
    }
}
