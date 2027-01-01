using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The day test of NetSmoke: two instances on one computer play working days together.
    //     -netsmoke host|client -day [-shift <seconds>] [-days 1] [-port <n>] [-out <folder>]
    //     -netsmoke probe -day [-port <n>] [-out <folder>]      a third instance that tries to join during the shift
    // Day 1: the host orders the train and walks in, the client is pulled in, both ride to the same cave and back.
    // Day 2: the client orders, stays on the cave platform, is left behind and wakes up in its quarter when the host
    // is home. Day 3: the host orders, then both die and the day ends at once. Day 4: the client quits in the tunnel and the
    // host still arrives. With -days 1 both stop after day 1, for a run with a long shift.
    // Before day 1 both ride the lift and watch each other on the platform, with a piece of ore on it. Two pieces of
    // ore travel through the days: one lies on the square of the lobby, one in the train. The storage rack stands for
    // the lobby fixtures; the shop, the rack and the goods on the shelves are counted along (Furniture).
    // What must not stop a day is tried on purpose: on day 2 the client reports a cave the host did not build, and
    // on the way home of day 3 it stands still for longer than the host waits for slow machines.
    // Each side measures where it sees the other one inside the moving train, against the place that player wrote
    // into its own result file. Lines that start with "measure" carry numbers for the report.
    public sealed partial class NetSmoke
    {
        // Places inside the train, in the train's own space: in the aisle, level with the two doors of the
        // first car, so that a player can walk straight out.
        private static readonly Vector3 HostSeat = new Vector3(-2.24f, 1.13f, 0f), ClientSeat = new Vector3(-6f, 1.13f, 0f);
        // The level of the world's management floor, where the lift goes down to. Only this test needs the number.
        private const float LiftBottom = -52f;
        // Where the two pieces of ore of the test start: on the square, and in the aisle of the first car.
        private static readonly Vector3 OreOnSquare = new Vector3(-15f, .6f, -3f), OreInTrain = new Vector3(-.4f, 1.5f, 0f);

        // The slow machine of day 3: the host's patience in the tunnel is cut to the first number of seconds, and the
        // client stands still for the second.
        private const float SlowPatience = 2.5f, SlowStall = 4.5f;

        private bool dayRun, failQuota, warningsOnTime;
        private int started, ended, runs, days, otherCaves, slowLoads, liftRefusals;
        private DayInfo lastStarted, lastEnded;
        private readonly List<PlayerDiedInfo> deaths = new List<PlayerDiedInfo>();
        private readonly List<string> warnings = new List<string>();

        private static IDayState Day => GameServices.Day;

        // A test may also ride to caves that sell no tickets; nothing of this is saved.
        private static void AllCaves() => Part<DaySettings>(Day, "settings").openCaves = new[] { 0, 1, 2 };
        private static ITrain Line => GameServices.Train;
        private static Transform TrainFloor => Platforms.Get(Platforms.Train);
        // Seconds a run gives the short night of an order after a trip (DayManager.SleepOnOrder).
        private const float NightOver = 8f;
        private static DaySettings Settings => Resources.FindObjectsOfTypeAll<DaySettings>().FirstOrDefault();
        // The cave that the days of a run go to.
        private static int CaveWanted => Number("-cave", 0);
        private string OtherRole => Host ? "client" : "host";

        private static bool Stage(TrainStage stage, bool toCave) => Line != null && Line.Stage == stage && Line.ToCave == toCave;
        private static bool Alive(Transform body) => PlayerRegistry.All.Any(p => p.Body == body && p.IsAlive);
        private static bool SelfAlive => Self && Alive(Self);

        private string DayText => Day == null ? " day none" :
            " day " + Day.Phase + " " + Day.DayNumber + "/" + Day.DayInQuota + " left " + Day.SecondsLeft.ToString("0", Plain) +
            (Line == null ? "" : " train " + Line.Stage + (Line.ToCave ? " out" : " home")) + " riding " + Platforms.Riding;

        // Unity log lines the day test reads: the checksum each machine prints after building its cave, and the
        // host's complaints about a client that built another one or that loads too slowly.
        private void DayLog(string message)
        {
            if (message.StartsWith("CaveTest: ") && message.Contains(" suma "))
            {
                string rest = message.Substring(message.IndexOf(" suma ", StringComparison.Ordinal) + 6);
                int end = rest.IndexOf(',');
                Write("CHECKSUM " + (Day != null ? Day.DayNumber : 0) + " " + (end > 0 ? rest.Substring(0, end) : rest));
            }
            else if (message.Contains("built a different cave")) otherCaves++;
            else if (message.Contains("is still loading after")) slowLoads++;
            else if (message.Contains("which is not a stop of the shaft")) liftRefusals++;
        }

        // A line "KEY name value" from the other instance's result file, null while it is not there.
        private string Read(string role, string key)
        {
            try
            {
                using (var stream = new FileStream(Path.Combine(folder, role + ".txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream))
                {
                    string found = null, line;
                    while ((line = reader.ReadLine()) != null)
                        if (line.StartsWith(key + " ")) found = line.Substring(key.Length + 1);
                    return found;
                }
            }
            catch (IOException)
            {
                return null;
            }
        }

        // ---------- the host ----------

        private IEnumerator DayHost()
        {
            GameEvents.RunStarted += () => runs++;
            GameEvents.DayStarted += info => { started++; lastStarted = info; };
            GameEvents.DayEnded += info =>
            {
                ended++;
                lastEnded = info;
                // Stands in for the quota manager, which answers DayEnded at once when the quota was missed.
                if (failQuota) GameEvents.RaiseRunFailed(new QuotaResultInfo { Earned = 0, Target = 1 });
            };
            GameEvents.PlayerDied += info => deaths.Add(info);

            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Until(() => Players == 2, 90f, "the host sees 2 players");
            if (failed) yield break;
            yield return Until(() => Day != null && Line != null && GameServices.Lift != null, 5f, "the day manager has spawned");
            if (failed) yield break;
            Check(Day.Phase == DayPhase.Lobby && Day.DayNumber == 1 && Day.DayInQuota == 1 && Line.Stage == TrainStage.Away,
                "a new game starts in the lobby on day 1/1 with no train:" + DayText);
            // Which caves sell tickets is a setting (DaySettings.openCaves). A sealed one, or one that does not exist, sells none.
            int shut = Enumerable.Range(0, 4).First(c => !Line.CanOrder(c));
            Check(Line.CanOrder(CaveWanted), "cave " + CaveWanted + " sells tickets, open are " + string.Join(", ", Enumerable.Range(0, 4).Where(c => Line.CanOrder(c))));
            Line.Order(shut);
            yield return Wait(.7f);
            Check(Line.Stage == TrainStage.Away, "an order for the sealed cave " + shut + " is ignored");
            CheckPlaces();
            FindFixture();
            yield return HostLift();
            if (failed) yield break;
            yield return SpawnOre("square", OreOnSquare);
            yield return Wait(2.5f);
            yield return Cargo("lobby", 1);

            BuyForDays();

            // ---------- day 1: both ride out and back ----------
            float ordered = Time.realtimeSinceStartup;
            Line.Order(CaveWanted);
            yield return Until(() => Stage(TrainStage.Coming, true), 3f, "day 1: the host's order put the train on its way");
            if (failed) yield break;
            Check(Line.CaveType == CaveWanted && Line.Seed > 0 && runs == 1, "day 1: cave " + CaveWanted + ", seed " + Line.Seed + ", RunStarted raised " + runs + " time(s)");
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 6f, "day 1: the train stands at the platform with open doors");
            if (failed) yield break;
            float came = Time.realtimeSinceStartup - ordered;
            Check(Mathf.Abs(came - Line.WaitSeconds) < 1.5f, "day 1: it came " + came.ToString("0.0", Plain) + " s after the order (timetable " + Line.WaitSeconds.ToString("0", Plain) + " s)");
            yield return Wait(1.5f);
            Check(Seat(HostSeat), "day 1: the host walks into the first car");
            yield return Until(() => Platforms.Riding == Platforms.Train, 3f, "day 1: the world counts the host as aboard");
            yield return SpawnOre("train", TrainFloor.TransformPoint(OreInTrain));
            yield return RideOut(1);
            if (failed) yield break;
            Check(started == 1 && lastStarted.DayNumber == 1 && lastStarted.DayInQuota == 1 && !lastStarted.IsQuotaDay,
                "day 1: DayStarted raised once for day 1/1, not a quota day (raised " + started + ")");
            yield return InCave(1);
            yield return Owned("day 1, in the cave", 1);
            yield return RideHome(1, true);
            if (failed) yield break;
            Check(deaths.Count == 0, "day 1: nobody died (" + deaths.Count + ")");
            Check(Players == 2 && SelfAlive && Other() != null && Other().IsAlive, "day 1: both are back and alive");
            if (days == 1)
            {
                yield return Until(() => Read("client", "END") != null, 30f, "one day was asked for: the client has finished");
                Step("the host quits now");
                yield break;
            }

            // ---------- day 2: the client orders and is left behind ----------
            // The client may still be measuring the last metres of the ride.
            yield return Wait(1.5f);
            GameServices.LocalBody.Teleport(Place(0), -90f);
            yield return Until(() => Platforms.Riding == Platforms.None, 3f, "day 2: the host stands on the square again");
            Mark("square2");
            yield return Until(() => Stage(TrainStage.Boarding, true), 30f, "day 2: the client's order reached the host, the doors count down");
            if (failed) yield break;
            Check(ended == 1 && lastEnded.DayNumber == 1 && lastEnded.DayInQuota == 1, "day 2: DayEnded raised for day 1/1 (raised " + ended + ")");
            Check(Day.Phase == DayPhase.Lobby && Day.DayNumber == 2 && Day.DayInQuota == 2 && runs == 1, "day 2: the next day is 2/2:" + DayText);
            yield return Owned("day 2", 1);
            yield return Until(() => Stage(TrainStage.Closing, true), Line.BoardSeconds + 4f, "day 2: the doors close");
            yield return Until(() => Platforms.Riding == Platforms.Train, 2f, "day 2: the host was late and was pulled into the train");
            yield return RideOut(2);
            if (failed) yield break;
            Check(started == 2 && lastStarted.DayNumber == 2 && lastStarted.DayInQuota == 2, "day 2: DayStarted raised for day 2/2");
            Check(otherCaves == 0, "day 2: the host has not complained about a different cave so far");
            Mark("wrongcave");
            yield return WorldTest("ladder");
            Check(Seat(HostSeat), "day 2: the host is back in the first car");
            yield return Until(() => otherCaves == 1, 10f, "day 2: the host wrote down the wrong cave that the client reported on purpose");
            Check(!(Day is DayManager told && told.Notice.Contains("CAVE DIFFERS")), "day 2: the line about it went to the client alone, not to the host's screen");
            yield return Until(() => Stage(TrainStage.Leaving, false), Day.SecondsLeft + 12f, "day 2: the shift is over, the train leaves the cave");
            if (failed) yield break;
            yield return Wait(.5f);
            var other = Other();
            Check(deaths.Count == 1 && other != null && deaths[0].ClientId == other.ClientId && deaths[0].Cause == DeathCause.LeftBehind,
                "day 2: the client stayed on the platform and died of LeftBehind (deaths " + deaths.Count +
                (deaths.Count > 0 ? ", cause " + deaths[0].Cause + ", player " + deaths[0].ClientId : "") + ")");
            Check(other != null && !other.IsAlive && SelfAlive, "day 2: the host is alive, the client is not");
            Check(Line.CaveInWarning <= 0f || Line.CaveInAge > 0f && Line.CaveInAge < 10f, "day 2: the mine came down behind the train " + Line.CaveInAge.ToString("0.0", Plain) + " s ago");
            yield return Until(() => Stage(TrainStage.Waiting, false) && Day.Phase == DayPhase.Settlement, 60f, "day 2: the train is home, settlement");
            if (failed) yield break;
            yield return Wait(2f);
            Check(Other() != null && Other().IsAlive && Flat(OtherPosition(), Quarter(1)) < 1f,
                "day 2: the host came home, so the client woke up in its quarter, seen at " + Text(OtherPosition()));

            // ---------- day 3: everybody dies ----------
            Line.Order(CaveWanted);
            yield return Until(() => Stage(TrainStage.Boarding, true), NightOver, "day 3: the host ordered the next train");
            if (failed) yield break;
            Check(ended == 2 && lastEnded.DayNumber == 2, "day 3: DayEnded raised for day 2");
            Check(Day.DayNumber == 3 && Day.DayInQuota == 3, "day 3: the next day is 3/3:" + DayText);
            yield return Wait(1f);
            Check(Other() != null && Other().IsAlive && Flat(OtherPosition(), Quarter(1)) < 1f, "day 3: the client slept in its quarter, seen at " + Text(OtherPosition()));
            yield return RideOut(3);
            if (failed) yield break;
            Check(started == 3 && lastStarted.DayNumber == 3 && lastStarted.IsQuotaDay, "day 3: DayStarted raised for day 3/3, a quota day");
            yield return Wait(3f);
            // On the way home the client plays a slow machine. The host's patience is cut for this one trip.
            var settings = Settings;
            float patience = settings ? settings.loadTimeoutSeconds : 0f;
            Check(settings, "day 3: the test found the day settings");
            if (settings) settings.loadTimeoutSeconds = SlowPatience;
            Mark("slowload");
            float left = Day.SecondsLeft;
            foreach (var player in PlayerRegistry.All.ToArray()) player.ServerKill(DeathCause.Other);
            Step("day 3: the host killed both players with " + left.ToString("0", Plain) + " s of the shift left");
            yield return Until(() => Stage(TrainStage.Closing, false) || Stage(TrainStage.Leaving, false), 2f, "day 3: with nobody alive the day ends at once");
            yield return Until(() => Stage(TrainStage.Loading, false), 30f, "day 3: the empty train is in the tunnel");
            float held = Time.realtimeSinceStartup;
            yield return Until(() => Stage(TrainStage.Arriving, false) || Stage(TrainStage.Waiting, false), 20f, "day 3: the train went on");
            held = Time.realtimeSinceStartup - held;
            if (settings) settings.loadTimeoutSeconds = patience;
            Step("measure day 3: the host held the train for " + held.ToString("0.0", Plain) + " s while the client stood still (patience " +
                 SlowPatience.ToString("0.0", Plain) + " s for this trip, " + patience.ToString("0", Plain) + " s otherwise)");
            Check(slowLoads == 1 && held > SlowPatience - .5f && held < SlowPatience + 1.5f,
                "day 3: the host waited its patience for the slow machine, wrote it down once (" + slowLoads + ") and went on");
            yield return Until(() => Stage(TrainStage.Waiting, false), 60f, "day 3: the empty train is home");
            if (failed) yield break;
            yield return Until(() => SelfAlive && Other() != null && Other().IsAlive, 4f, "day 3: with nobody alive at home both were revived at once");
            yield return Wait(1.5f);
            Check(Self && Flat(Self.position, Place(0)) < 1f && Flat(OtherPosition(), Place(1)) < 1f,
                "day 3: both stand on their lobby places, host " + Text(Self.position) + ", client " + Text(OtherPosition()));
            Check(Day.Phase == DayPhase.Settlement, "day 3: settlement:" + DayText);

            if (billRun) yield return PayTheBill();
            if (failed) yield break;

            // ---------- day 4: the client quits in the tunnel ----------
            yield return Wait(1f);   // the order puts both to bed: the client checks its lobby place first
            Line.Order(CaveWanted);
            yield return Until(() => Stage(TrainStage.Boarding, true), NightOver, "day 4: the host ordered the next train");
            if (failed) yield break;
            Check(ended == 3 && lastEnded.DayNumber == 3 && lastEnded.IsQuotaDay, "day 4: DayEnded raised for day 3, the quota day");
            Check(Day.DayNumber == 4 && Day.DayInQuota == 1, "day 4: a new quota starts, day 4/1:" + DayText);
            yield return Until(() => Stage(TrainStage.Loading, true), 60f, "day 4: the train is in the tunnel");
            yield return Until(() => Players == 1, 30f, "day 4: the client quit during the trip");
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition, 60f, "day 4: the host still arrived and the shift began");
            if (failed) yield break;
            Check(started == 4 && lastStarted.DayNumber == 4 && lastStarted.DayInQuota == 1, "day 4: DayStarted raised for day 4/1");
            Check(GameServices.World.CaveReady && SelfAlive, "day 4: the host stands in the cave alone");
            Check(otherCaves == 1 && slowLoads == 1, "the host complained about a different cave and about slow loading only when the test asked for it (" +
                                                     otherCaves + ", " + slowLoads + ")");
            Check(liftRefusals == 5, "the host wrote down the client's requests for lift levels that are no stop, five lines and then quiet (" + liftRefusals + ")");

            // ---------- the quota is missed: game over and a new game ----------
            yield return Until(() => Stage(TrainStage.Waiting, false) && Day.Phase == DayPhase.Settlement, Day.SecondsLeft + 60f, "day 4: the host rode home alone");
            if (failed) yield break;
            failQuota = true;
            Line.Order(CaveWanted);
            yield return Until(() => Day.Phase == DayPhase.GameOver, NightOver, "game over: RunFailed came with DayEnded, in the night");
            Check(ended == 4 && GameServices.Night.Part == NightPart.Loss && Stage(TrainStage.Waiting, false), "game over: the cutscene runs and no train left:" + DayText);
            failQuota = false;
            yield return Until(() => Day.Phase == DayPhase.Lobby && GameServices.Night.Part == NightPart.None, 8f, "game over: a new game started by itself");
            Check(Stage(TrainStage.Waiting, false), "game over: the order of the lost crew is forgotten");
            Line.Order(CaveWanted);
            yield return Until(() => Stage(TrainStage.Boarding, true), 3f, "game over: the train can be ordered again");
            Check(Day.Phase == DayPhase.Lobby && Day.DayNumber == 1 && Day.DayInQuota == 1 && runs == 2 && ended == 4,
                "game over: day 1/1 again, RunStarted raised a second time (" + runs + "), no DayEnded for it (" + ended + ")");
            yield return Owned("after the lost run", 0);
            if (billRun) Check(Bill.Target == 1000 && Bill.Earned == 0 && Bill.Stash == 0 && Bill.DaysLeft == 3, "bill: the new game asks for the first quota again (" + BillText + ")");
            yield return Wait(2f);
            Step("the host quits now");
        }

        // Day 3 was the last day of the quota: ore into the intake, and the host pays beside it.
        private IEnumerator PayTheBill()
        {
            Check(Bill.Open && !Bill.Paid && Bill.DaysLeft == 0 && Bill.Target == 1000, "bill: due after day 3 (" + BillText + ")");
            PutOre(GoldType, 20f, GameServices.World.Intake + Vector3.up * .5f);
            yield return Until(() => Bill.Earned >= Bill.Target, 6f, "bill: the intake took the ore");
            if (failed) yield break;
            Below(new Vector3(-1f, 0f, 26.6f), new Vector3(0f, .8f, 28.5f));
            yield return Wait(.6f);
            GameServices.Quota.Settle();
            yield return Until(() => Bill.Paid && Bill.Target == 2000, 5f, "bill: paid, the next one is up");
            Step("bill after paying: " + BillText);
            GameServices.LocalBody.Teleport(Place(0), 0f);
            yield return Wait(1f);
        }

        // ---------- the client ----------

        private IEnumerator DayClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2, 30f, "the client stands in the lobby and sees 2 players");
            yield return Until(() => Day != null && Line != null && GameServices.Lift != null, 5f, "the day manager has arrived on the client");
            if (failed) yield break;
            Check(Day.Phase == DayPhase.Lobby && Day.DayNumber == 1 && Day.DayInQuota == 1, "the client reads day 1/1 in the lobby:" + DayText);
            CheckPlaces();
            yield return ClientLift();
            if (failed) yield break;
            yield return Until(() => Stage(TrainStage.Coming, true), 60f, "day 1: the client sees that a train was ordered");
            yield return Cargo("lobby", 1);

            // ---------- day 1 ----------
            yield return Until(() => Stage(TrainStage.Boarding, true), 60f, "day 1: the client sees the train at the platform");
            if (failed) yield break;
            Check(Line.CaveType == CaveWanted && Line.Seed > 0, "day 1: the client reads cave " + CaveWanted + " and seed " + Line.Seed);
            yield return Until(() => Stage(TrainStage.Closing, true), Line.BoardSeconds + 4f, "day 1: the doors close while the client still stands on the square");
            yield return Until(() => Platforms.Riding == Platforms.Train, 2f, "day 1: the client was pulled into the train");
            yield return RideOut(1);
            if (failed) yield break;
            yield return InCave(1);
            yield return Owned("day 1, in the cave", 1);
            yield return RideHome(1, true);
            if (failed) yield break;
            Check(SelfAlive, "day 1: the client is back and alive");
            if (days == 1) yield break;

            // ---------- day 2: this side orders and stays behind ----------
            yield return Until(() => Marked("host", "square2"), 20f, "day 2: the host left the train");
            yield return Wait(1f);
            Line.Order(CaveWanted);
            yield return Until(() => Stage(TrainStage.Boarding, true), NightOver, "day 2: the client's order sent the crew to bed and then started the countdown");
            if (failed) yield break;
            Check(Day.Phase == DayPhase.Lobby && Day.DayNumber == 2 && Day.DayInQuota == 2, "day 2: the client reads day 2/2:" + DayText);
            yield return Owned("day 2", 1);
            Check(Platforms.Riding == Platforms.None && Flat(Self.position, Quarter(1)) < 1.2f && Self.position.y > 4f, "day 2: the client woke up in its quarter, " + Text(Self.position));
            yield return RideOut(2);
            if (failed) yield break;
            Check(Platform(out var place), "day 2: found free floor on the cave platform beside the train");
            GameServices.LocalBody.Teleport(place, Self.eulerAngles.y);
            yield return Until(() => Platforms.Riding == Platforms.None, 3f, "day 2: the client stands on the platform, " + Text(place));
            yield return WrongCave();
            yield return Until(() => Stage(TrainStage.Closing, false), Day.SecondsLeft + 8f, "day 2: the doors close in the cave");
            yield return Wait(1f);
            Check(Platforms.Riding == Platforms.None, "day 2: nobody pulled the client in");
            yield return Until(() => !SelfAlive, 6f, "day 2: the client was left behind and died");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !GameServices.World.CaveReady, 60f,
                "day 2: the dead client's machine travelled home with the crew");
            if (failed) yield break;
            yield return Wait(1.5f);
            Check(SelfAlive && Day.Phase == DayPhase.Settlement, "day 2: alive again during settlement:" + DayText);
            Check(Flat(Self.position, Quarter(1)) < 1f && Self.position.y > 4f, "day 2: the client woke up in its quarter, " + Text(Self.position));

            // ---------- day 3 ----------
            yield return Until(() => Stage(TrainStage.Boarding, true), 30f, "day 3: the host ordered the next train");
            if (failed) yield break;
            Check(Day.DayNumber == 3 && Day.DayInQuota == 3, "day 3: the client reads day 3/3:" + DayText);
            yield return Wait(.8f);
            Check(SelfAlive && Flat(Self.position, Quarter(1)) < 1f, "day 3: the client slept in its quarter, " + Text(Self.position));
            yield return RideOut(3);
            if (failed) yield break;
            yield return Until(() => !SelfAlive, 20f, "day 3: the client died in the cave");
            yield return SlowLoad();
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !GameServices.World.CaveReady, 60f, "day 3: home again");
            yield return Until(() => SelfAlive, 4f, "day 3: revived at once, because nobody was alive");
            if (failed) yield break;
            yield return Wait(1.5f);
            Check(Flat(Self.position, Place(1)) < 1f, "day 3: the client stands on its lobby place, " + Text(Self.position));

            // ---------- day 4 ----------
            yield return Until(() => Stage(TrainStage.Boarding, true), 30f, "day 4: the host ordered");
            if (failed) yield break;
            Check(Day.DayNumber == 4 && Day.DayInQuota == 1, "day 4: the client reads day 4/1:" + DayText);
            yield return Until(() => Stage(TrainStage.Loading, true), 60f, "day 4: the train is in the tunnel");
            yield return Wait(.5f);
            Step("the client quits in the middle of the trip");
        }

        // The client reports a cave the host did not build, after its true report. The host has to tell this player,
        // and only this player, and the day goes on.
        private IEnumerator WrongCave()
        {
            yield return Until(() => Marked("host", "wrongcave"), 10f, "day 2: the host is ready for a wrong report");
            if (failed) yield break;
            var manager = Day as DayManager;
            Line.WorldReady(1);
            yield return Until(() => manager && manager.NoticeBad && manager.Notice.Contains("CAVE DIFFERS") && Time.unscaledTime - manager.NoticeAt < 4f, 4f,
                "day 2: after a wrong cave reported on purpose the host's line reached this player");
            if (manager) Step("  the line says: " + manager.Notice);
        }

        // A machine that loads slowly: when the trip home reaches the tunnel, this one stands still for longer than the
        // host waits. The host has to go on and say so to this player, and this machine has to catch up by itself.
        private IEnumerator SlowLoad()
        {
            yield return Until(() => Marked("host", "slowload") && Stage(TrainStage.Loading, false), 40f, "day 3: the train home is in the tunnel");
            if (failed) yield break;
            var manager = Day as DayManager;
            System.Threading.Thread.Sleep(Mathf.RoundToInt(SlowStall * 1000f));
            Step("day 3: this machine stood still for " + SlowStall.ToString("0.0", Plain) + " s in the tunnel");
            yield return Until(() => manager && manager.NoticeBad && manager.Notice.StartsWith("SLOW LOADING"), 5f,
                "day 3: the host's line about slow loading reached this player");
            if (manager) Step("  the line says: " + manager.Notice);
            // The line and the stage of the train leave the host together but travel apart: the stage may be a tick later.
            for (float end = Time.realtimeSinceStartup + .5f; Stage(TrainStage.Loading, false) && Time.realtimeSinceStartup < end;) yield return null;
            Check(!Stage(TrainStage.Loading, false), "day 3: the train did not wait for this machine, it is " + (Line != null ? Line.Stage.ToString() : "gone"));
        }

        // A third instance: it must not get into a game whose crew is away.
        private IEnumerator ProbeScript()
        {
            yield return Until(() => Marked("host", "expedition1"), 240f, "the host's crew is in the cave");
            if (failed) yield break;
            // Netcode writes its own error about the refused connection.
            expected = "Shift in progress";
            var joining = connection.JoinAsync(Address);
            yield return new WaitUntil(() => joining.IsCompleted);
            Check(!joining.Result, "joining during the shift was refused");
            yield return Wait(1f);
            Check(connection.Message == "Shift in progress", "the menu says why: \"" + connection.Message + "\"");
            Check(InMenu() && Players == 0, "the refused instance is back in its menu");
            expected = null;
        }

        // ---------- pieces both sides play ----------

        // From closed doors in the lobby to open doors in the cave.
        private IEnumerator RideOut(int day)
        {
            yield return Until(() => Stage(TrainStage.Leaving, true), Line.BoardSeconds + 12f, "day " + day + ": the train leaves the lobby");
            if (failed) yield break;
            Check(Platforms.Riding == Platforms.Train && SelfAlive, "day " + day + ": this player rides it");
            SaySeat(day + "out");
            if (day == 1) StartCoroutine(Cargo("leaving", 2 + Furniture()));
            if (day == 1) StartCoroutine(Cabin());
            yield return WatchSeat(TrainStage.Leaving, day + "out", "day " + day + " out of the lobby");
            float loading = Time.realtimeSinceStartup;
            yield return Until(() => Stage(TrainStage.Arriving, true) || Stage(TrainStage.Waiting, true), 90f, "day " + day + ": every machine built the cave");
            if (failed) yield break;
            Step("measure day " + day + ": the loading screen stayed for " + (Time.realtimeSinceStartup - loading).ToString("0.0", Plain) + " s");
            yield return Until(() => GameServices.World.CaveReady, 20f, "day " + day + ": this machine stands in the cave");
            yield return WatchSeat(TrainStage.Arriving, day + "out", "day " + day + " into the cave");
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition, 30f, "day " + day + ": doors open, the shift runs");
            if (failed) yield break;
            if (Host) Mark("expedition" + day);
            string mine = Read(mode, "CHECKSUM " + day), theirs = null;
            for (float t = 0; t < 5f && theirs == null; t += .25f)
            {
                theirs = Read(OtherRole, "CHECKSUM " + day);
                if (theirs == null) yield return Wait(.25f);
            }
            Check(mine != null && mine == theirs, "day " + day + ": both machines built the same cave, checksum " + mine + " and " + theirs);
            if (day != 1) yield break;
            yield return Wait(1.5f);
            yield return Cargo("cave", 1 + Furniture());
            CheckSpots();
        }

        // The inside of the train on the move, as a rider meets it: the cars must not rock against the floor he is placed on,
        // nobody fits onto a bench with the head in the luggage rack, the aisle is free, and the dust outside is not drawn inside.
        private IEnumerator Cabin()
        {
            var floor = TrainFloor;
            if (!floor) { Check(false, "cabin: found the train"); yield break; }
            var car = floor.Find("Wagony/Wagon 1");
            if (!car) { Check(false, "cabin: found the first car"); yield break; }
            yield return Wait(4f);
            float tilt = 0f, slip = 0f;
            for (float t = 0f; t < 3f && Stage(TrainStage.Leaving, true); t += Time.deltaTime)
            {
                tilt = Mathf.Max(tilt, Quaternion.Angle(floor.rotation, car.rotation));
                slip = Mathf.Max(slip, Mathf.Abs(floor.InverseTransformPoint(car.position).y));
                yield return null;
            }
            Check(tilt < .1f && slip < .003f, "cabin: the car keeps still around its riders, tilt " + tilt.ToString("0.00", Plain) + " degrees, slip " +
                (slip * 1000f).ToString("0.0", Plain) + " mm");
            // The eyes of somebody who stands on the bench between the doors, on either side of the car.
            foreach (float side in new[] { -1f, 1f })
                Check(Blocked(floor, new Vector3(-3.8f, 3.23f, side * 1.85f), .1f), "cabin: nobody stands on a bench with the head in the rack, side " + side.ToString("0", Plain));
            Check(Blocked(floor, new Vector3(1.15f, 1.84f, -1.33f), .05f), "cabin: nobody walks through the lever");
            foreach (float x in new[] { -4f, .4f, -12f, -18f, -24f, -30f })
                Check(!Blocked(floor, new Vector3(x, 2.1f, 0f), .8f),
                    "cabin: the aisle is free at " + x.ToString("0.0", Plain));
            var dry = Shader.GetGlobalVector("_CaveCarD");
            Check(dry.w - dry.z > 30f, "cabin: dust and mist are kept out of all three cars (" + dry.z.ToString("0.0", Plain) + " to " + dry.w.ToString("0.0", Plain) + ")");
        }

        // Is there anything solid of the train itself around a point given in the train's space.
        private static bool Blocked(Transform floor, Vector3 at, float radius) =>
            Physics.OverlapSphere(floor.TransformPoint(at), radius, ~0, QueryTriggerInteraction.Ignore).Any(c => c is BoxCollider && c.transform.IsChildOf(floor));

        private IEnumerator InCave(int day)
        {
            StartCoroutine(Warnings());
            CheckPanel("SHIFT ");
            if (!Host && day == 1) yield return Fall();
            var other = Other();
            float apart = other != null && Self ? Vector3.Distance(other.Body.position, Self.position) : -1f;
            Check(apart >= 0f && apart < 40f, "day " + day + ": both stand at the same train stop, " + apart.ToString("0.0", Plain) + " m apart");
            yield return Frames(6f, "day " + day + " in the cave");
            yield return Shoot(mode + "_day" + day + "_cave");
            while (Stage(TrainStage.Waiting, true)) yield return null;
            var due = WarningsDue();
            Check(due.Count > 0 && warnings.Count == due.Count && warningsOnTime, "day " + day + ": " + due.Count +
                " warning(s) due before departure for this shift, each came at its time: " + string.Join(", ", warnings));
        }

        // The warnings the settings promise for a shift of this length, longest first.
        private static List<float> WarningsDue()
        {
            var settings = Settings;
            return settings && Day is DayManager manager ? settings.warningSeconds.Where(s => s < manager.ShiftSeconds).ToList() : new List<float>();
        }

        // Collects the departure warnings of one shift: what each said and how much of the shift was left then.
        private IEnumerator Warnings()
        {
            warnings.Clear();
            warningsOnTime = true;
            var manager = Day as DayManager;
            var due = WarningsDue();
            float stamp = manager ? manager.NoticeAt : 0f;
            while (Stage(TrainStage.Waiting, true))
            {
                if (manager && manager.NoticeAt != stamp)
                {
                    stamp = manager.NoticeAt;
                    if (manager.Notice.StartsWith("TRAIN LEAVES IN"))
                    {
                        float left = Day.SecondsLeft;
                        if (warnings.Count >= due.Count || Mathf.Abs(left - due[warnings.Count]) > 1.5f) warningsOnTime = false;
                        warnings.Add("\"" + manager.Notice + "\" with " + left.ToString("0.0", Plain) + " s left");
                    }
                }
                yield return null;
            }
        }

        // From closing doors in the cave to open doors in the lobby.
        private IEnumerator RideHome(int day, bool aboard)
        {
            yield return Until(() => Stage(TrainStage.Leaving, false), 30f, "day " + day + ": the train leaves the cave");
            if (failed) yield break;
            if (aboard)
            {
                Check(Platforms.Riding == Platforms.Train && SelfAlive, "day " + day + ": this player rides home");
                SaySeat(day + "home");
                yield return WatchSeat(TrainStage.Leaving, day + "home", "day " + day + " out of the cave");
            }
            yield return Until(() => Stage(TrainStage.Arriving, false) || Stage(TrainStage.Waiting, false), 60f, "day " + day + ": every machine is back in the lobby");
            if (failed) yield break;
            if (aboard) yield return WatchSeat(TrainStage.Arriving, day + "home", "day " + day + " into the lobby");
            yield return Until(() => Stage(TrainStage.Waiting, false) && Day.Phase == DayPhase.Settlement, 30f, "day " + day + ": doors open at home, settlement");
            Check(InLobby() && !GameServices.World.CaveReady, "day " + day + ": this machine stands in the lobby");
            CheckPanel("SETTLEMENT");
            if (day != 1) yield break;
            yield return Wait(1.5f);
            yield return Cargo("home", 0);
        }

        // ---------- the lift ----------

        private IEnumerator HostLift()
        {
            var lift = GameServices.Lift;
            var world = GameServices.World;
            Check(Mathf.Abs(world.LiftLevel) < .01f && Mathf.Abs(lift.Goal) < .01f, "lift: the platform waits at the square");
            Check(Deck(2.2f), "lift: the host stands on the platform");
            // A piece of ore lies on the platform beside the host and has to come down with it.
            var deck = Platforms.Get(Platforms.Lift);
            bool room = Physics.Raycast(new Vector3(2.2f, 2.5f, 1.4f), Vector3.down, out var floor, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Check(room && deck, "lift: there is platform floor beside the host for a piece of ore");
            if (room) yield return SpawnOre("deck", floor.point + Vector3.up * .4f);
            yield return Wait(1.5f);
            var piece = Ore("deck");
            var lay = piece && deck ? deck.InverseTransformPoint(piece.transform.position) : default;
            if (piece) Write("OREAT deck " + Numbers(lay));
            lift.Send(float.NaN);
            lift.Send(-20f);
            yield return Wait(.4f);
            Check(Mathf.Abs(world.LiftLevel) < .01f && Mathf.Abs(lift.Goal) < .01f, "lift: the host takes no goal that is not a number or not a stop, the platform stands");
            Check(Keeper && Keeper.Stowed == 0, "lift: the keeper holds nothing while the platform stands");
            SayDeck("down1");
            lift.Send(LiftBottom);
            yield return Until(() => world.LiftLevel < -.5f, 3f, "lift: the host's request started the ride down");
            Check(Platforms.Riding == Platforms.Lift, "lift: the world counts the host as riding the platform");
            // The pickaxes of the crew hang on their rack, beside the lift.
            int free = Spawned<ILoose>().Count(l => !l.IsCarried && world.OnLift(((Component)l).transform.position));
            Check(free == 0, "lift: no pickaxe and no other loose thing lies on the platform, " + free);
            Check(Keeper && Keeper.Stowed == 1 + free, "lift: the keeper holds the piece of ore and nothing else on the moving platform (" + (Keeper ? Keeper.Stowed : -1) + ", loose things " + free + ")");
            yield return DropOnLift();
            yield return Until(() => Mathf.Abs(world.LiftLevel - LiftBottom) < .01f, 25f, "lift: the platform reached the bottom");
            if (failed) yield break;
            Write("LIFTDONE down1 " + Line.Now.ToString("0.000", Plain));
            yield return Wait(.5f);
            Check(Self.position.y < LiftBottom + 2f, "lift: the host rode down with it, now at height " + Self.position.y.ToString("0.0", Plain));
            yield return Wait(1.5f);
            if (piece && deck)
            {
                // It has to lie still before the host says where: the client compares what it sees with that.
                var body = piece.GetComponent<Rigidbody>();
                for (float t = 0f; t < 3f && body && body.linearVelocity.sqrMagnitude > .0004f; t += .1f) yield return Wait(.1f);
                yield return Wait(.3f);
                var lies = deck.InverseTransformPoint(piece.transform.position);
                Step("measure lift: the piece of ore on the platform came down with it and lies " + (lies - lay).magnitude.ToString("0.000", Plain) +
                     " m from where it lay before the ride, " + Text(lay) + " then and " + Text(lies) + " now on the platform");
                Check((lies - lay).magnitude < .05f && piece.transform.position.y < LiftBottom + 2f,
                    "lift: the ore on the platform rode down pinned to it and lies where it lay");
                Check(Keeper.Stowed == 0 && body && !body.isKinematic, "lift: after the ride the keeper let the ore go and it is a loose thing again (holds " + Keeper.Stowed + ")");
                Write("OREAT deckdown " + Numbers(lies));
            }
            yield return Until(() => Marked("client", "liftsaw1"), 12f, "lift: the client finished watching the host's ride");
            if (piece) piece.Despawn();
            yield return CheckLiftDrops();
            // Nobody is left below, so the host's rules bring the empty platform back.
            GameServices.LocalBody.Teleport(Place(0), -90f);
            yield return Until(() => Mathf.Abs(world.LiftLevel) < .01f, 30f, "lift: with nobody below, the empty platform came back up by itself");
            if (failed) yield break;
            Mark("liftup1");
            yield return WatchDeck("down2", "lift: the client's ride down");
            yield return Until(() => Mathf.Abs(world.LiftLevel) < .01f && Marked("client", "liftup2"), 40f, "lift: the client rode back up");
            GameServices.LocalBody.Teleport(Place(0), -90f);
            yield return Wait(1f);
        }

        private IEnumerator ClientLift()
        {
            var lift = GameServices.Lift;
            var world = GameServices.World;
            yield return WatchDeck("down1", "lift: the host's ride down");
            if (failed) yield break;
            yield return Until(() => Mathf.Abs(world.LiftLevel - LiftBottom) < .01f, 25f, "lift: the platform is at the bottom on the client too");
            yield return Until(() => Read("host", "OREAT deckdown") != null, 8f, "lift: the host says where the ore lies after the ride");
            yield return Wait(.5f);
            var piece = Ore("deck");
            var deck = Platforms.Get(Platforms.Lift);
            string down = Read("host", "OREAT deckdown");
            float off = piece && deck && down != null ? (deck.InverseTransformPoint(piece.transform.position) - Parse(down)).magnitude : -1f;
            Check(off >= 0f && off < .05f, "lift: after the ride the client sees the ore on the platform where the host has it (" + off.ToString("0.000", Plain) + " m apart)");
            Mark("liftsaw1");
            yield return Until(() => Marked("host", "liftup1"), 40f, "lift: the platform is back at the square");
            Check(Mathf.Abs(world.LiftLevel) < .05f, "lift: the client sees it at the square, level " + world.LiftLevel.ToString("0.00", Plain));
            Check(Deck(-2.2f), "lift: the client stands on the platform");
            yield return Wait(1f);
            // Requests the host must not take: no number, endless, between the stops, outside the shaft.
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -20f, 500f, -1e9f }) lift.Send(bad);
            yield return Wait(.8f);
            Check(Mathf.Abs(world.LiftLevel) < .01f && Mathf.Abs(lift.Goal) < .01f,
                "lift: the host ignored six requests of the client for levels that are no stop (not a number, endless, -20, 500, -1e9), the platform stands");
            SayDeck("down2");
            lift.Send(LiftBottom);
            yield return Until(() => world.LiftLevel < -.5f, 3f, "lift: the client's request reached the host and started the ride");
            Check(Platforms.Riding == Platforms.Lift, "lift: the world counts the client as riding the platform");
            yield return Until(() => Mathf.Abs(world.LiftLevel - LiftBottom) < .01f, 25f, "lift: the platform reached the bottom");
            if (failed) yield break;
            Write("LIFTDONE down2 " + Line.Now.ToString("0.000", Plain));
            yield return Wait(1f);
            Check(Self.position.y < LiftBottom + 2f, "lift: the client rode down with it, now at height " + Self.position.y.ToString("0.0", Plain));
            lift.Send(0f);
            yield return Until(() => Mathf.Abs(world.LiftLevel) < .01f, 25f, "lift: the client rode back up");
            yield return Wait(.5f);
            Check(Self.position.y > -1f, "lift: the client is at the square again, height " + Self.position.y.ToString("0.0", Plain));
            GameServices.LocalBody.Teleport(Place(1), -90f);
            Mark("liftup2");
        }

        // Puts the local player on the lift platform, to one side of its middle.
        private bool Deck(float x)
        {
            var body = GameServices.LocalBody;
            if (body == null || !Physics.Raycast(new Vector3(x, 2.5f, 0f), Vector3.down, out var hit, 4f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            body.Teleport(hit.point + Vector3.up * .06f, x > 0f ? -90f : 90f);
            return true;
        }

        private void SayDeck(string ride)
        {
            var deck = Platforms.Get(Platforms.Lift);
            if (!deck || !Self) return;
            var at = deck.InverseTransformPoint(Self.position);
            Write("SEAT lift" + ride + " " + at.x.ToString("0.000", Plain) + " " + at.y.ToString("0.000", Plain) + " " + at.z.ToString("0.000", Plain));
        }

        // Watches the other player ride the lift: where this machine draws that body on its own platform, against
        // the place the rider wrote down, and when the platform arrives here and there.
        private IEnumerator WatchDeck(string ride, string label)
        {
            var world = GameServices.World;
            var deck = Platforms.Get(Platforms.Lift);
            var other = Other();
            if (!deck || other == null)
            {
                Fail(label + ": no platform or no other player to watch");
                yield break;
            }
            yield return Until(() => world.LiftLevel < -.5f && Read(OtherRole, "SEAT lift" + ride) != null, 60f, label + " has begun");
            if (failed) yield break;
            string[] part = Read(OtherRole, "SEAT lift" + ride).Split(' ');
            var truth = new Vector3(float.Parse(part[0], Plain), float.Parse(part[1], Plain), float.Parse(part[2], Plain));
            var rider = other.Body.GetComponent<PlatformRider>();
            // On the host's ride a piece of ore lies on the platform. Nothing holds it there but the host's physics.
            var piece = ride == "down1" ? Ore("deck") : null;
            string lay = piece ? Read("host", "OREAT deck") : null;
            var pieceTruth = lay != null ? Parse(lay) : default;
            float worst = 0f, raw = 0f, sunk = 0f, stopped = -1f, pieceOff = 0f, pieceLevel = 0f;
            double arrived = 0d;
            int frames = 0;
            var end = new WaitForEndOfFrame();
            // The whole ride and a second after the platform has stopped: the stop must not throw the rider about.
            while (other.Body && (stopped < 0f || Time.realtimeSinceStartup - stopped < 1f))
            {
                yield return end;
                if (stopped < 0f && Mathf.Abs(world.LiftLevel - LiftBottom) <= .01f)
                {
                    stopped = Time.realtimeSinceStartup;
                    arrived = Line.Now;
                }
                var seen = deck.InverseTransformPoint(other.Body.position);
                worst = Mathf.Max(worst, (seen - truth).magnitude);
                sunk = Mathf.Max(sunk, truth.y - seen.y);
                if (rider) raw = Mathf.Max(raw, rider.Drift);
                if (piece && lay != null)
                {
                    float off = (deck.InverseTransformPoint(piece.transform.position) - pieceTruth).magnitude;
                    if (off > pieceOff)
                    {
                        pieceOff = off;
                        pieceLevel = world.LiftLevel;
                    }
                }
                frames++;
            }
            if (ride == "down1")
            {
                Step(lay != null ? "measure " + label + ": the piece of ore on the platform is drawn up to " + pieceOff.ToString("0.000", Plain) +
                                   " m from where it lay during the ride and the second after it (largest with the platform at level " +
                                   pieceLevel.ToString("0.00", Plain) + ")" : "measure " + label + ": no piece of ore on the platform to watch");
                Check(lay != null && pieceOff < .05f, label + ": the ore on the platform stays at its place for the watcher");
            }
            Step("measure " + label + ": the rider is drawn at most " + worst.ToString("0.000", Plain) + " m from its place over " + frames +
                 " frames, at most " + sunk.ToString("0.000", Plain) + " m into the floor, NetworkTransform alone was up to " +
                 raw.ToString("0.00", Plain) + " m off");
            Check(frames > 30 && worst < .15f, label + ": the rider stays on the platform for the watcher");
            string theirs = null;
            for (float t = 0f; t < 3f && theirs == null; t += .2f)
            {
                theirs = Read(OtherRole, "LIFTDONE " + ride);
                if (theirs == null) yield return Wait(.2f);
            }
            float apart = theirs != null ? Mathf.Abs((float)(arrived - double.Parse(theirs, Plain))) : -1f;
            Check(apart >= 0f && apart < .25f, label + ": the platform arrived at the same server time on both machines (" +
                                               apart.ToString("0.000", Plain) + " s apart)");
        }

        // ---------- things left behind ----------

        private static CargoKeeper Keeper => Day is DayManager manager ? manager.GetComponent<CargoKeeper>() : null;

        // The existing piece of ore, from the list of network prefabs.
        private static GameObject OrePrefab()
        {
            GameObject prefab = null;
            foreach (var entry in NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs)
                if (entry.Prefab && entry.Prefab.name == "OreItem" && entry.Prefab.GetComponent<ICargo>() != null) prefab = entry.Prefab;
            return prefab;
        }

        // How many network objects stand in the lobby by themselves: the shop, the bar, the roulette table, the rack, the ore bay, the goods, the crew's first cash
        // and the pickaxes on the rack by the lift.
        private static int Furniture()
        {
            int count = 0;
            foreach (var thing in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
                if (thing.GetComponent<ILoose>() == null && (thing.GetComponent<IGoods>() != null ||
                    thing.GetComponentInChildren<IGoodsReceiver>(true) != null || thing.GetComponent<ICashReceiver>() != null ||
                    thing.GetComponent<IOreBay>() != null || thing.GetComponent<Player.Cart>() is { Old: true } ||
                    thing.GetComponent<ICash>() is { Amount: > 0 })) count++;
            return count + Tools();
        }

        // The pickaxes and other loose things of the lobby that nobody holds.
        private static int Tools() =>
            NetworkManager.Singleton.SpawnManager.SpawnedObjectsList.Count(t => t.TryGetComponent<ILoose>(out var loose) && !loose.IsCarried);

        // Host, in the lobby: the rack that LobbyFixtures stood there when the game started.
        private void FindFixture()
        {
            GameServices.World.GetLobbyPlace(LobbyPlaces.StorageRack, out var place, out _);
            NetworkObject found = null;
            int count = 0;
            foreach (var thing in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
                if (thing.GetComponent<IGoodsReceiver>() != null)
                {
                    found = thing;
                    count++;
                }
            Check(count == 1 && Flat(found.transform.position, place) < .1f && found.transform.position.y > place.y - .5f,
                "fixture: the host stood the storage rack at its place " + Text(place) + ": " + count + " thing(s)" +
                (found ? ", at " + Text(found.transform.position) : ""));
            if (found) Write("ORE fixture " + found.NetworkObjectId);
        }

        // Host: one more piece of that ore.
        private IEnumerator SpawnOre(string label, Vector3 at)
        {
            var prefab = OrePrefab();
            Check(prefab, "ore: the OreItem prefab is on the network prefab list");
            if (!prefab) yield break;
            var ore = Instantiate(prefab, at, Quaternion.identity).GetComponent<NetworkObject>();
            ore.Spawn();
            Write("ORE " + label + " " + ore.NetworkObjectId);
            yield return null;
        }

        private NetworkObject Ore(string label)
        {
            string id = Read("host", "ORE " + label);
            if (id == null || !NetworkManager.Singleton || !NetworkManager.Singleton.IsListening) return null;
            return NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(ulong.Parse(id, Plain), out var ore) ? ore : null;
        }

        private static bool Shown(NetworkObject thing) => thing && thing.GetComponentsInChildren<Renderer>().Any(r => r.enabled);

        // The pieces of ore at four moments of day 1: the one on the square, the one in the train and the one that
        // came from the list of lobby fixtures. stowed = how many of them the keeper must hold just then.
        private IEnumerator Cargo(string when, int stowed)
        {
            var keeper = Keeper;
            var world = GameServices.World;
            var train = TrainFloor;
            NetworkObject square = null, inTrain = null, fixture = null;
            for (float t = 0f; t < 4f && (!square || !fixture || when != "lobby" && !inTrain); t += .2f)
            {
                square = Ore("square");
                inTrain = Ore("train");
                fixture = Ore("fixture");
                if (!square || !fixture || when != "lobby" && !inTrain) yield return Wait(.2f);
            }
            Check(keeper && square && fixture && (when == "lobby" || inTrain), "ore " + when + ": this machine knows the ore of the test");
            if (!keeper || !square || !fixture || when != "lobby" && !inTrain) yield break;
            switch (when)
            {
                case "lobby":
                    Check(Shown(square) && Flat(square.transform.position, OreOnSquare) < 1.5f && square.transform.position.y < .6f,
                        "ore lobby: a piece lies on the square, " + Text(square.transform.position));
                    world.GetLobbyPlace(LobbyPlaces.StorageRack, out var rack, out _);
                    Check(Shown(fixture) && Flat(fixture.transform.position, rack) < 1.5f, "fixture lobby: the thing from the list of lobby fixtures is to be seen at the storage rack's place, " +
                        Text(fixture.transform.position));
                    if (Host)
                    {
                        Write("OREAT square " + Numbers(square.transform.position));
                        Write("OREAT fixture " + Numbers(fixture.transform.position));
                    }
                    break;
                case "leaving":
                {
                    // Give the keeper's list a moment to arrive on the client.
                    yield return Wait(.6f);
                    var first = train.InverseTransformPoint(inTrain.transform.position);
                    float moved = 0f;
                    var end = new WaitForEndOfFrame();
                    for (float until = Time.realtimeSinceStartup + 4f; Time.realtimeSinceStartup < until && Stage(TrainStage.Leaving, true);)
                    {
                        yield return end;
                        moved = Mathf.Max(moved, (train.InverseTransformPoint(inTrain.transform.position) - first).magnitude);
                    }
                    Step("measure ore leaving: the piece in the train moved at most " + moved.ToString("0.000", Plain) + " m in the car during 4 s of the ride");
                    Check(moved < .05f && Shown(inTrain) && world.InTrain(inTrain.transform.position), "ore leaving: the piece in the train rides along, at " +
                        Text(first) + " in the car");
                    Check(keeper.Stowed == stowed, "ore leaving: the keeper holds " + keeper.Stowed + " things (expected " + stowed + ")");
                    Check(Shown(square) && Shown(fixture), "ore leaving: the piece on the square and the lobby fixture are still to be seen from the lobby");
                    break;
                }
                case "cave":
                    Check(!Shown(square) && !Shown(fixture) && keeper.Hidden == stowed, "ore cave: the piece left on the square and the lobby fixture are hidden in the cave (hidden here " + keeper.Hidden + ")");
                    Check(Shown(inTrain) && world.InTrain(inTrain.transform.position), "ore cave: the other piece lies in the train at the cave stop, " +
                        Text(train.InverseTransformPoint(inTrain.transform.position)) + " in the car");
                    Check(keeper.Stowed == stowed, "ore cave: the keeper holds " + keeper.Stowed + " thing(s) (expected " + stowed + ")");
                    break;
                case "home":
                {
                    string was = Read("host", "OREAT square");
                    float off = was != null ? Vector3.Distance(square.transform.position, Parse(was)) : -1f;
                    Check(Shown(square) && off >= 0f && off < .05f, "ore home: the piece on the square is back where it was, " +
                        Text(square.transform.position) + ", " + off.ToString("0.000", Plain) + " m from its place before the trip");
                    Check(Shown(inTrain) && world.InTrain(inTrain.transform.position), "ore home: the other piece came home in the train, " +
                        Text(train.InverseTransformPoint(inTrain.transform.position)) + " in the car");
                    string stood = Read("host", "OREAT fixture");
                    float gap = stood != null ? Vector3.Distance(fixture.transform.position, Parse(stood)) : -1f;
                    Check(Shown(fixture) && gap >= 0f && gap < .05f, "fixture home: the lobby fixture stands in the lobby again, " +
                        gap.ToString("0.000", Plain) + " m from its place before the trip");
                    Check(keeper.Stowed == stowed && keeper.Hidden == 0, "ore home: the keeper holds nothing any more (holds " + keeper.Stowed +
                                                                        ", hidden here " + keeper.Hidden + ")");
                    break;
                }
            }
        }

        // ---------- places for other systems ----------

        private void CheckPlaces()
        {
            var world = GameServices.World;
            bool shop = world.GetLobbyPlace(LobbyPlaces.Shop, out var shopAt, out float shopYaw);
            bool rack = world.GetLobbyPlace(LobbyPlaces.StorageRack, out var rackAt, out float rackYaw);
            Check(shop && rack && !world.GetLobbyPlace("Nothing", out _, out _), "places: the lobby knows the shop at " + Text(shopAt) + " facing " +
                shopYaw.ToString("0", Plain) + " and the storage rack at " + Text(rackAt) + " facing " + rackYaw.ToString("0", Plain) + ", and no other name");
            Check(world.CaveSpots.Count == 0 && !world.CaveReady, "places: no cave spots while the crew is in the lobby");
        }

        // In the cave: the free spots for ore. Both machines must come to the same list.
        private void CheckSpots()
        {
            var world = GameServices.World;
            var all = world.CaveSpots;
            float farthest = all.Count > 0 ? all[all.Count - 1].Distance : 0f;
            var picked = new List<CaveSpot>();
            int found = world.PickCaveSpots(20f, farthest, 8, 6f, picked);
            var again = new List<CaveSpot>();
            world.PickCaveSpots(20f, farthest, 8, 6f, again);
            string bad = "";
            bool same = picked.Count == again.Count, apart = true, inBand = true, floor = true;
            for (int i = 0; i < picked.Count; i++)
            {
                if (same && picked[i].Position != again[i].Position) same = false;
                if (picked[i].Distance < 20f || picked[i].Distance > farthest) inBand = false;
                for (int k = 0; k < i; k++)
                    if (Vector3.Distance(picked[i].Position, picked[k].Position) < 6f) apart = false;
                bool ground = Physics.Raycast(picked[i].Position + Vector3.up * .6f, Vector3.down, out var hit, 1.2f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);
                var inWay = ground ? Physics.OverlapCapsule(hit.point + Vector3.up * .45f, hit.point + Vector3.up * 1.4f, .3f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) : new Collider[0];
                if (ground && inWay.Length == 0) continue;
                floor = false;
                bad += " " + Text(picked[i].Position) + (ground ? " blocked by " + string.Join(", ", inWay.Select(c => c.name + " of " + c.transform.root.name)) : " without floor");
            }
            int sum = 17;
            foreach (var spot in all)
                unchecked { sum = sum * 31 + Mathf.RoundToInt(spot.Position.x * 10f) + Mathf.RoundToInt(spot.Position.z * 10f) * 7 + spot.Room * 131; }
            if (Host) Write("SPOTS " + all.Count + " " + sum);
            Step("measure spots: " + all.Count + " free spots, the farthest " + farthest.ToString("0", Plain) + " m of walking from the train stop");
            Check(all.Count >= 10, "spots: the cave offers free floor spots (" + all.Count + ")");
            Check(found == picked.Count && found >= 4 && same && apart && inBand, "spots: asked for 8 between 20 m and the far end, 6 m apart: got " + found +
                ", the same ones when asked again " + same + ", spacing kept " + apart + ", inside the band " + inBand);
            Check(floor, "spots: every picked spot has floor under it and room to stand" + bad);
            if (!Host) StartCoroutine(SameSpots(all.Count + " " + sum));
        }

        private IEnumerator SameSpots(string mine)
        {
            string theirs = null;
            for (float t = 0f; t < 5f && theirs == null; t += .25f)
            {
                theirs = Read("host", "SPOTS");
                if (theirs == null) yield return Wait(.25f);
            }
            Check(theirs == mine, "spots: the client's list is the host's list (" + mine + " against " + theirs + ")");
        }

        private static string Numbers(Vector3 v) =>
            v.x.ToString("0.000", Plain) + " " + v.y.ToString("0.000", Plain) + " " + v.z.ToString("0.000", Plain);

        private static Vector3 Parse(string numbers)
        {
            string[] part = numbers.Split(' ');
            return new Vector3(float.Parse(part[0], Plain), float.Parse(part[1], Plain), float.Parse(part[2], Plain));
        }

        // The shift box of the local player: what it says. It is only drawn while the game has the mouse, and a test
        // window in the background does not, so whether it is open is noted and not required.
        private void CheckPanel(string clock)
        {
            var panel = Day is DayManager manager ? manager.GetComponent<ShiftPanel>() : null;
            bool there = panel && panel.Box != null && panel.Page != null;
            Check(there && panel.Page.Clock.StartsWith(clock) && panel.Page.Days == "DAY " + Day.DayInQuota + "/3",
                "panel: the shift box says \"" + (there ? panel.Page.Clock + "\" and \"" + panel.Page.Days + "\", open " + panel.Box.Open +
                                                           ", mouse " + Cursor.lockState : "nothing\""));
        }

        // The client slips out under the cave, away from any chasm. The crew pulls it back and the host takes health for it.
        private IEnumerator Fall()
        {
            int before = Health();
            var from = Self.position;
            float yaw = Self.eulerAngles.y;
            GameServices.LocalBody.Teleport(from + Vector3.down * 400f, yaw);
            yield return Until(() => Self.position.y > from.y - 40f, 5f, "under the cave: the crew pulled the client back up");
            yield return Wait(1f);
            int after = Health();
            Check(before > 0 && after == before - 30 && SelfAlive, "under the cave: it cost 30 health through the host (" + before + " to " + after + ")");
            GameServices.LocalBody.Teleport(from, yaw);
            yield return Until(() => Platforms.Riding == Platforms.Train, 3f, "under the cave: the client stands in the train again");
        }

        // Health is the player system's own number. The test reads it without knowing that system's classes.
        private static int Health()
        {
            var health = Self ? Self.GetComponent("PlayerHealth") : null;
            var number = health ? health.GetType().GetProperty("Health") : null;
            return number != null ? (int)number.GetValue(health) : -1;
        }

        // Lets the world run one of its own self-tests in the middle of the day and reads the verdict.
        private IEnumerator WorldTest(string name)
        {
            var world = GameObject.Find("World");
            string file = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/CaveTest/net_" + name + ".txt");
            if (File.Exists(file)) File.Delete(file);
            world.SendMessage("SelfTest", name, SendMessageOptions.RequireReceiver);
            yield return Until(() => Shared(file).Contains("END errors"), 15f, "world: the self-test \"" + name + "\" finished");
            string text = Shared(file);
            Check(text.Contains("END errors 0"), "world: the self-test \"" + name + "\" ended with no errors");
            foreach (string line in text.Split('\n'))
                if (line.Contains("OK ") || line.Contains("FAIL") || line.Contains("no ladder")) Step("  world: " + line.Trim());
        }

        // Puts the local player on a place inside the train.
        private bool Seat(Vector3 seat)
        {
            var train = TrainFloor;
            var body = GameServices.LocalBody;
            if (!train || body == null) return false;
            body.Teleport(train.TransformPoint(seat), train.eulerAngles.y - 90f);
            return true;
        }

        // Writes where this player really stands in its own train, for the other side to compare with what it sees.
        private void SaySeat(string ride)
        {
            var train = TrainFloor;
            if (!train || !Self) return;
            var at = train.InverseTransformPoint(Self.position);
            Write("SEAT " + ride + " " + at.x.ToString("0.000", Plain) + " " + at.y.ToString("0.000", Plain) + " " + at.z.ToString("0.000", Plain));
        }

        // While the train is in one stage: where this machine draws the other player in its own train, frame by
        // frame after everything has moved, against the place the other player wrote down.
        private IEnumerator WatchSeat(TrainStage stage, string ride, string label)
        {
            var train = TrainFloor;
            var other = Other();
            if (!train || other == null)
            {
                Fail(label + ": no train or no other player to watch");
                yield break;
            }
            Vector3 truth = default;
            bool known = false;
            float worst = 0f, raw = 0f, fastest = 0f;
            int frames = 0, wrong = 0;
            var before = train.position;
            var rider = other.Body.GetComponent<PlatformRider>();
            var end = new WaitForEndOfFrame();
            while (Line != null && Line.Stage == stage)
            {
                yield return end;
                // The doors can open during this frame, and the other player may leave the train at once: no longer the ride.
                if (Line == null || Line.Stage != stage) break;
                if (!other.Body || !train) break;
                if (!known)
                {
                    string text = Read(OtherRole, "SEAT " + ride);
                    if (text == null) continue;
                    string[] part = text.Split(' ');
                    truth = new Vector3(float.Parse(part[0], Plain), float.Parse(part[1], Plain), float.Parse(part[2], Plain));
                    known = true;
                }
                float speed = (train.position - before).magnitude / Mathf.Max(Time.deltaTime, .0001f);
                before = train.position;
                float off = (train.InverseTransformPoint(other.Body.position) - truth).magnitude;
                worst = Mathf.Max(worst, off);
                frames++;
                // The first frames that are wrong say what the network knew and how long the frame took.
                if (off > .15f && wrong++ < 12)
                    Step("  " + label + ": frame " + frames + ", " + (Line.Now - Line.StageStart).ToString("0.000", Plain) + " s into the stage, " +
                         (Time.unscaledDeltaTime * 1000f).ToString("0", Plain) + " ms: " + off.ToString("0.00", Plain) + " m off, floor " +
                         (rider ? rider.Platform + " place " + Text(rider.Place) + " drift " + rider.Drift.ToString("0.00", Plain) : "?") +
                         ", drawn at " + Text(train.InverseTransformPoint(other.Body.position)) + ", should be " + Text(truth) + ", train at " + Text(train.position));
                // A frame in which this machine swapped its world moves the train to another rail: not a ride.
                if (speed > 30f) continue;
                fastest = Mathf.Max(fastest, speed);
                if (rider && speed > 1f) raw = Mathf.Max(raw, rider.Drift);
            }
            if (!other.Body || !Alive(other.Body)) yield break;
            Step("measure " + label + ": the other player is drawn at most " + worst.ToString("0.000", Plain) + " m from its place over " +
                 frames + " frames, train up to " + fastest.ToString("0.0", Plain) + " m/s, NetworkTransform alone was up to " +
                 raw.ToString("0.00", Plain) + " m off");
            Check(frames > 10 && worst < .15f, label + ": the other player stays at its place in the moving train");
        }

        private IEnumerator Frames(float seconds, string label)
        {
            float end = Time.realtimeSinceStartup + seconds, worst = 0f, sum = 0f;
            int count = 0;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                sum += Time.unscaledDeltaTime;
                count++;
            }
            Step("measure " + label + ": " + count + " frames in " + seconds.ToString("0", Plain) + " s, average " +
                 (sum / Mathf.Max(1, count) * 1000f).ToString("0.0", Plain) + " ms, worst " + (worst * 1000f).ToString("0.0", Plain) + " ms");
        }

        // Free floor on the platform beside the train: the side that has a floor at door height.
        private static bool Platform(out Vector3 place)
        {
            place = default;
            var train = TrainFloor;
            if (!train) return false;
            foreach (float side in new[] { 3.4f, -3.4f })
                foreach (float along in new[] { -7.07f, -2.24f, -11.56f })
                {
                    var from = train.TransformPoint(new Vector3(along, 2.6f, side));
                    if (!Physics.Raycast(from, Vector3.down, out var hit, 2.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                        hit.normal.y < .8f) continue;
                    if (Physics.CheckCapsule(hit.point + Vector3.up * .5f, hit.point + Vector3.up * 1.5f, .3f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    place = hit.point + Vector3.up * .08f;
                    return true;
                }
            return false;
        }
    }
}
