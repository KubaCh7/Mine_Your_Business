using System;
using System.Collections;
using System.Linq;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // -sleep: two windows, -netsmoke host -sleep and -netsmoke client -sleep. How a day ends.
    // Trip 1: the train takes no second order, both go to bed with E, one gets up again, then the night falls.
    // Trip 2: only the host goes to bed, the client is put there when the clock runs out. Both keep the cash in their hands.
    // Every morning one more cave is open, and in the new game only the first one again. The ride to the second cave
    // and the one to the third are paid out of one stack of cash that is just enough for both.
    // Trip 3: the quota is due, no bed takes anybody. The host settles with nothing in the intake, the boss looks at it,
    // the cutscene runs, a new game starts and everybody lives.
    public sealed partial class NetSmoke
    {
        private const float TestWait = 8f;
        private bool sleepRun, realLoss;
        // -cutscene: the real film runs in the third night instead of a counter.
        private float TestLoss => realLoss ? CaveTest.LossPlan.Seconds : 5f;
        private float TestShort => realLoss ? CaveTest.ShortPlan.Seconds : 3f;

        private static INight Night => GameServices.Night;
        private static ulong OtherId => Other().ClientId;
        private static ulong OwnId => PlayerRegistry.All.First(p => p.Body == Self).ClientId;

        // Beside a bed, looking at it.
        private IEnumerator StandAtBed(int room)
        {
            GameServices.World.GetBed(room, out var bed, out float yaw);
            var along = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            var side = Vector3.ProjectOnPlane(Quarter(room) - bed, Vector3.up);
            side = (side - along * Vector3.Dot(side, along)).normalized;
            var stand = bed + side * 1.35f;
            stand.y = Quarter(room).y;
            GameServices.LocalBody.Teleport(stand, 0f);
            yield return Wait(.4f);
            LookAt(bed);
            yield return Wait(.4f);
        }

        private IEnumerator GoToBed(int room, string step)
        {
            yield return StandAtBed(room);
            Check(GameServices.LocalBody.UseTaken, step + ": the bed offers E");
            yield return Tap(Key.E);
            yield return Until(() => Night.BedOf(OwnId) == room, 3f, step + ": in bed " + room);
            yield return Wait(.5f);
            GameServices.World.GetBed(room, out var bed, out _);
            Check(Flat(Self.position, bed) < .3f && !Self.GetComponent<CharacterController>().enabled, step + ": the body lies there, " + Text(Self.position));
            Check(Vector3.Distance(GameServices.LocalBody.Eyes.transform.position, bed) < .8f, step + ": the eyes look from the pillow");
        }

        // A quota is due: the bed says so and the host refuses too.
        private IEnumerator NoBed(int room)
        {
            yield return StandAtBed(room);
            Check(!GameServices.LocalBody.UseTaken, "day 3: the bed offers no E while the quota is due");
            Night.LieDown(room);
            yield return Wait(.7f);
            Check(Night.Tired && Night.BedOf(OwnId) < 0, "day 3: nobody goes to bed before the boss is settled with");
        }

        // The caves that sell tickets on this machine on that day, and an order for the first one that does not.
        private IEnumerator OpenCaves(int day)
        {
            var caves = Settings.openCaves;
            int open = Mathf.Min(day, caves.Length);
            Check(caves.Select((c, i) => Line.CanOrder(c) == i < open && Line.OpensOn(c) == i + 1).All(x => x),
                "day " + day + ": the first " + open + " cave(s) are open, open are " + string.Join(", ", caves.Where(c => Line.CanOrder(c))));
            if (!Host || open == caves.Length) yield break;
            Line.Order(caves[open]);
            yield return Wait(.7f);
            Check(Line.Stage == TrainStage.Away || Stage(TrainStage.Waiting, false), "day " + day + ": the order for the closed cave " + caves[open] + " is ignored");
        }

        private IEnumerator BuyTicket(int trip, int cave)
        {
            int fare = Line.FareTo(cave), both = Settings.fares.Sum();
            Check(fare == Settings.fares[trip - 1], "ticket " + trip + ": the ride to cave " + cave + " costs $" + fare);
            if (trip == 2)
            {
                Check(Line.CashAtHand == 0, "ticket 2: no cash at hand (" + Line.CashAtHand + ")");
                Line.Order(cave);
                yield return Wait(.7f);
                Check(!Line.ToCave && Stage(TrainStage.Waiting, false), "ticket 2: without cash no train comes");
                var stack = Instantiate(OrePrefab(), Self.position + Vector3.up * .5f + Self.forward * .7f, Quaternion.identity).GetComponent<OreItem>();
                stack.ServerSetupCash(both);
                stack.NetworkObject.Spawn(true);
                yield return Wait(1f);
            }
            int before = Cash.Sum(c => c.Amount), hand = Line.CashAtHand;
            Check(hand >= fare && (fare == 0 || trip == 2 || hand == fare), "ticket " + trip + ": $" + hand + " at hand");
            Line.Order(cave);
            Line.Order(cave);
            yield return Wait(.7f);
            Check(Line.ToCave && Line.Stage is TrainStage.Coming or TrainStage.Boarding, "ticket " + trip + ": the train is ordered");
            int paid = before - Cash.Sum(c => c.Amount);
            Check(paid == fare && Line.CashAtHand == hand - fare, "ticket " + trip + ": paid $" + paid + " once, $" + Line.CashAtHand + " left at hand");
        }

        private IEnumerator SleepTrip(int trip)
        {
            // Each day to the cave that opened on it.
            int cave = Settings.openCaves[Mathf.Min(trip, Settings.openCaves.Length) - 1];
            if (Host) yield return BuyTicket(trip, cave);
            if (failed) yield break;
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 180f, "sleep " + trip + ": in the cave");
            if (failed) yield break;
            Check(Line.CaveType == cave, "sleep " + trip + ": the train went to cave " + cave + " (" + Line.CaveType + ")");
            if (Host)
            {
                yield return Wait(1.5f);
                foreach (var player in PlayerRegistry.All.ToArray()) player.ServerKill(DeathCause.Other);
            }
            yield return Until(() => AtHome && SelfAlive, 120f, "sleep " + trip + ": home");
            yield return Wait(1f);
            Check(Night.Tired && Night.InBed == 0, "sleep " + trip + ": the crew is tired, nobody lies");
        }

        private IEnumerator Morning(int day, int room)
        {
            yield return Until(() => Day.DayNumber == day && Day.Phase == DayPhase.Lobby && Night.Part == NightPart.None, 14f, "morning: day " + day);
            if (failed) yield break;
            yield return Wait(.6f);
            Check(Flat(Self.position, Quarter(room)) < 1.2f && Self.position.y > 4f && SelfAlive, "morning " + day + ": stands in quarter " + room + ", " + Text(Self.position));
            Check(Self.GetComponent<CharacterController>().enabled && !GameServices.LocalBody.InputLocked, "morning " + day + ": it can walk");
            Check(!Night.Tired && Night.BedOf(OwnId) < 0, "morning " + day + ": rested");
            var health = Self.GetComponent<PlayerHealth>();
            Check(health.Health == health.MaxHealth && !health.Injured, "morning " + day + ": healthy, " + health.Health + "/" + health.MaxHealth);
        }

        private IEnumerator SleepHost()
        {
            Devices();
            int runs = 0, ended = 0, missed = 0, films = 0;
            GameEvents.RunStarted += () => runs++;
            GameEvents.DayEnded += _ => ended++;
            GameEvents.RunFailed += _ => missed++;
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Night != null && Line != null, 90f, "the host sees 2 players");
            if (failed) yield break;
            var settings = Settings;
            settings.sleepWaitSeconds = TestWait;
            settings.lossSeconds = TestLoss;
            settings.shortSeconds = TestShort;

            // ---------- before the trip nobody is tired ----------
            yield return OpenCaves(1);
            yield return StandAtBed(0);
            Night.LieDown(0);
            yield return Wait(.5f);
            Check(!Night.Tired && Night.InBed == 0, "day 1: before the trip nobody can go to bed");

            // ---------- trip 1: both go to bed ----------
            yield return SleepTrip(1);
            if (failed) yield break;
            Line.Order(0);
            yield return Wait(1f);
            Check(Stage(TrainStage.Waiting, false) && Day.DayNumber == 1, "night 1: the train takes no second order on the same day:" + DayText);
            Night.LieDown(1);
            yield return Wait(.5f);
            Check(Night.InBed == 0, "night 1: nobody lies down from afar");
            Mark("bed1");
            yield return Until(() => Night.BedOf(OtherId) == 1, 20f, "night 1: the client lies in bed");
            yield return Until(() => Night.Countdown > 0f, 2f, "night 1: the clock for the other one runs");
            yield return Snap("sleep_client_in_bed");
            // How the others see money on a sleeper.
            var shown = TestCash(Hands(Other().Body), SavedHold.Right);
            yield return Wait(.5f);
            yield return Snap("sleep_client_cash");
            shown.NetworkObject.Despawn();
            yield return Until(() => Night.InBed == 0, 10f, "night 1: the client got up again");
            yield return Wait(.3f);
            Check(Night.Countdown < 0f && Night.Part == NightPart.None, "night 1: the clock stopped");
            yield return GoToBed(0, "night 1");
            yield return Snap("sleep_eyes");
            Mark("bed1again");
            yield return Until(() => Night.Part == NightPart.Falling, TestWait - 1f, "night 1: both lie, the night falls before the clock runs out");
            Check(ended == 0, "night 1: the day has not ended before the eyes are shut");
            yield return Morning(2, 0);
            if (failed) yield break;
            Check(ended == 1 && missed == 0 && runs == 1 && Day.DayInQuota == 2, "night 1: DayEnded raised once (" + ended + ")");

            // ---------- trip 2: the client does not come ----------
            yield return OpenCaves(2);
            yield return SleepTrip(2);
            if (failed) yield break;
            // Both go into the night hurt, the client with an open wound. Morning() looks at the health on both machines.
            var own = Self.GetComponent<PlayerHealth>();
            var other = Other().Body.GetComponent<PlayerHealth>();
            own.ServerTakeDamage(40, DeathCause.Other);
            other.Pierce(PlayerHealth.Zone.LeftArm);
            Check(own.Health < own.MaxHealth && other.Health < other.MaxHealth && other.Injured, "night 2: both are hurt, " + own.Health + " and " + other.Health);
            // Money stays in the hands: the host lets go of the button in bed, the client is put to bed by the clock.
            var mine = TestCash(Hands(Self), SavedHold.Right);
            var theirs = TestCash(Hands(Other().Body), SavedHold.Left);
            var grip = Self.GetComponent<PlayerInteractor>();
            grip.GripLocked = true;
            yield return Wait(.5f);
            Hands(Self).Given = 0;
            Check(Hands(Self).Held == mine && ReferenceEquals(Hands(Other().Body).Left, theirs), "night 2: both hold a stack of cash");
            yield return GoToBed(0, "night 2");
            grip.GripLocked = false;
            yield return Wait(1f);
            yield return Snap("sleep_cash_eyes");
            yield return Until(() => Night.Part == NightPart.Falling, TestWait + 3f, "night 2: the clock ran out, the night falls without the client");
            Check(Night.BedOf(OtherId) == 1, "night 2: the client was put to bed");
            yield return Morning(3, 0);
            if (failed) yield break;
            yield return Wait(1f);
            Check(Hands(Self).Held == mine && mine.Amount == 50, "night 2: the cash is still in the right hand in the morning");
            Check(ReferenceEquals(Hands(Other().Body).Left, theirs) && theirs.Amount == 50, "night 2: the client still has its cash in the left hand");
            // The next ticket is paid out of one stack alone.
            mine.NetworkObject.Despawn();
            theirs.NetworkObject.Despawn();
            yield return Wait(.5f);

            // ---------- trip 3: not paid ----------
            yield return OpenCaves(3);
            yield return SleepTrip(3);
            if (failed) yield break;
            Check(GameServices.Quota.Open, "night 3: the quota is due");
            var cutscene = CaveTest.Game.Loss;
            CaveTest.Game.Loss = (game, done) => { films++; if (realLoss) cutscene(game, done); };
            Mark("bed3");
            yield return NoBed(0);
            yield return Until(() => Marked("client", "nobed"), 20f, "day 3: the client found no bed either");
            yield return AtIntake();
            Check(GameServices.LocalBody.UseTaken, "day 3: the intake offers to settle with nothing");
            yield return Tap(Key.E);
            yield return Wait(1f);
            Check(Night.Part == NightPart.None && missed == 0, "day 3: the first E only asks");
            yield return Tap(Key.E);
            yield return Until(() => Night.Part == NightPart.Short, 3f, "day 3: the second E settles, the boss looks at it");
            if (failed) yield break;
            yield return Wait(.2f);
            Check(missed == 1 && ended == 3 && Day.Phase == DayPhase.GameOver && GameServices.LocalBody.InputLocked, "day 3: the game is lost at once and nobody walks (" + missed + "):" + DayText);
            yield return Until(() => Night.Part == NightPart.Loss, TestShort + 3f, "night 3: the crew does not wake up");
            Check(Night.InBed == 2, "night 3: both lie in bed for the cutscene (" + Night.InBed + ")");
            float began = Time.realtimeSinceStartup;
            yield return Wait(.5f);
            Check(missed == 1 && ended == 3 && films == 2 && Day.Phase == DayPhase.GameOver, "night 3: RunFailed once, the boss and the cutscene were called once each (" + missed + ", " + films + "):" + DayText);
            Line.Order(0);
            yield return Wait(.5f);
            Check(Stage(TrainStage.Waiting, false) && runs == 1, "night 3: no order and no new game during the cutscene");
            if (realLoss) yield return WatchLoss("host");
            yield return Until(() => Night.Part == NightPart.Rising, TestLoss + 2f, "night 3: the cutscene ended although nobody said it was done");
            float took = Time.realtimeSinceStartup - began;
            Check(Mathf.Abs(took - TestLoss) < 1f, "night 3: it lasted " + took.ToString("0.0", Plain) + " s");
            yield return Morning(1, 0);
            if (failed) yield break;
            Check(runs == 2 && GameServices.Quota.Target == QuotaTargetAtStart && Day.DayInQuota == 1, "new game: day 1, the first quota again:" + DayText);
            yield return OpenCaves(1);
            Line.Order(0);
            yield return Until(() => Stage(TrainStage.Boarding, true), 5f, "new game: the train can be ordered");
            Mark("sleepdone");
            yield return Wait(2f);
        }

        private OreItem TestCash(PlayerCarry hands, SavedHold hold)
        {
            var stack = Instantiate(OrePrefab(), hands.transform.position + Vector3.up, Quaternion.identity).GetComponent<OreItem>();
            stack.ServerSetupCash(50);
            stack.NetworkObject.Spawn(true);
            Check(hands.ServerTakeBack(stack.NetworkObject, hold, false), "cash: $50 into the hand, " + hold);
            return stack;
        }

        private const int QuotaTargetAtStart = 1000;

        private IEnumerator SleepClient()
        {
            Devices();
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Night != null && Line != null, 60f, "the client sees 2 players");
            if (failed) yield break;

            yield return OpenCaves(1);
            yield return SleepTrip(1);
            yield return Until(() => Marked("host", "bed1"), 20f, "night 1: the host is ready");
            yield return GoToBed(1, "night 1");
            yield return Wait(3.5f);
            yield return Tap(Key.E);
            yield return Until(() => Night.BedOf(OwnId) < 0, 3f, "night 1: up again with E");
            yield return Wait(.5f);
            Check(Flat(Self.position, Quarter(1)) < 1.2f && Self.GetComponent<CharacterController>().enabled, "night 1: it stands beside the bed, " + Text(Self.position));
            yield return Until(() => Marked("host", "bed1again"), 20f, "night 1: the host lies in bed");
            yield return GoToBed(1, "night 1 again");
            yield return Morning(2, 1);
            if (failed) yield break;
            yield return OpenCaves(2);

            yield return SleepTrip(2);
            GameServices.LocalBody.Teleport(Place(1), -90f);
            yield return Until(() => Night.BedOf(OwnId) == 1, TestWait + 15f, "night 2: put to bed by the clock");
            yield return Wait(.3f);
            Check(Hands(Self).Left is OreItem { Amount: 50 }, "night 2: the cash is still in the left hand in bed");
            yield return Snap("sleep_cash_left");
            yield return Morning(3, 1);
            if (failed) yield break;
            yield return OpenCaves(3);

            int films = 0;
            // This machine is done at once and has to wait in the dark for the others.
            var cutscene = CaveTest.Game.Loss;
            CaveTest.Game.Loss = (game, done) => { films++; if (realLoss) cutscene(game, done); else done(); };
            yield return SleepTrip(3);
            yield return Until(() => Marked("host", "bed3"), 20f, "night 3: the host goes to bed");
            yield return NoBed(1);
            Mark("nobed");
            yield return Until(() => Night.Part == NightPart.Loss, 50f, "night 3: the client does not wake up");
            yield return Wait(1f);
            Check(films == 2 && Night.LossAge > .5f && GameServices.LocalBody.InputLocked, "night 3: the boss and the cutscene were called once each here too (" + films + ")");
            if (realLoss) yield return WatchLoss("client");
            yield return Morning(1, 1);
            yield return OpenCaves(1);
            yield return Until(() => Marked("host", "sleepdone"), 20f, "new game: the host is done");
        }
    }
}
