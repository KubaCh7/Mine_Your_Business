using System.Collections;
using System.Linq;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // -lever: two windows, -netsmoke host -lever -nomonster and -netsmoke client -lever -nomonster. The way home before
    // the shift is over (DayManager.Lever.cs).
    // Trip 1: with the client on the platform nobody can send the train, neither the host from the train nor the client
    // from outside. With both aboard the client pulls the lever and steps out: the train waits. The lever is pulled and
    // pulled back: the train waits. Pulled once more, the train goes home with both, long before the end of the shift.
    // Trip 2: the client dies in the cave. The dead do not hold the train: the host goes home alone, the client wakes up
    // in its quarter.
    public sealed partial class NetSmoke
    {
        // Beside the lever, in the train's own space.
        private static readonly Vector3 LeverSeat = new Vector3(.3f, 1.13f, -.2f);
        private bool leverRun;

        private static bool Pulled => Line != null && Line.LeverLeft >= 0f;
        private static bool Shifting => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition;
        private static bool Notes(string start) => Day is DayManager manager && manager.Notice.StartsWith(start) && Time.unscaledTime - manager.NoticeAt < 4f;

        private IEnumerator LeverTrip(int trip)
        {
            if (Host) Line.Order(CaveWanted);
            yield return Until(() => Shifting && GameServices.World.CaveReady, 180f, "lever " + trip + ": in the cave");
            if (failed) yield break;
            yield return Wait(2f);
            Check(PlayerRegistry.All.All(p => p.IsAlive), "lever " + trip + ": the whole crew is there alive");
        }

        private IEnumerator LeverHost()
        {
            int dead = 0;
            GameEvents.PlayerDied += _ => dead++;
            GameEvents.DayEnded += _ => ended++;
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 90f, "the host sees 2 players");
            if (failed) yield break;
            Line.PullLever();
            yield return Wait(.5f);
            Check(!Pulled && Stage(TrainStage.Away, false), "lever: without a train it does nothing");

            // ---------- trip 1 ----------
            yield return LeverTrip(1);
            if (failed) yield break;
            Check(Day.SecondsLeft > 200f, "lever 1: the shift is long enough for the test, " + Day.SecondsLeft.ToString("0", Plain) + " s left");
            Check(Seat(LeverSeat), "lever 1: the host stands beside the lever");
            yield return Until(() => Marked("client", "outside1") && Line.Outside == 1, 20f, "lever 1: the host counts one outside");
            LookTo(FindFirstObjectByType<CaveTest.Train>().LeverAt);
            yield return Wait(.5f);
            Check(!GameServices.LocalBody.UseTaken, "lever 1: with somebody outside the lever does not offer E");
            Line.PullLever();
            yield return Until(() => Notes("SOMEBODY IS OUTSIDE"), 2f, "lever 1: the host is told that somebody is outside");
            Check(!Pulled, "lever 1: the host alone cannot send the train");
            Mark("tryoutside");
            yield return Until(() => Marked("client", "tried"), 20f, "lever 1: the client pulled from outside");
            Check(!Pulled && Shifting, "lever 1: from outside the lever cannot be pulled");

            // The client pulls it and steps out.
            yield return Until(() => Marked("client", "inside1") && Line.Outside == 0, 20f, "lever 1: both are aboard");
            var lever = FindFirstObjectByType<CaveTest.Train>().LeverAt;
            LookTo(lever);
            yield return Wait(.5f);
            Check(GameServices.LocalBody.UseTaken, "lever 1: with everybody aboard the lever offers E");
            var eyes = GameServices.LocalBody.Eyes.transform.position;
            LookTo(eyes + Vector3.ProjectOnPlane(eyes - lever, Vector3.up));
            yield return Wait(.5f);
            Check(!GameServices.LocalBody.UseTaken, "lever 1: looking away from it, the lever does not offer E");
            LookTo(lever);
            yield return Wait(.3f);
            Mark("pull");
            yield return Until(() => Pulled, 10f, "lever 1: the client's pull reached the host");
            Check(Mathf.Abs(Line.LeverLeft - Line.LeverSeconds) < 1f, "lever 1: the countdown began, " + Line.LeverLeft.ToString("0.0", Plain) + " s");
            Check(Day.SecondsLeft > 180f, "lever 1: the shift clock goes on by itself, " + Day.SecondsLeft.ToString("0", Plain) + " s left");
            yield return Until(() => !Pulled, Line.LeverSeconds, "lever 1: the client stepped out and the countdown stopped");
            Check(Shifting && Line.Outside == 1, "lever 1: the train waits");
            yield return Wait(Line.LeverSeconds + 1f);
            Check(Shifting && dead == 0, "lever 1: it still waits when the countdown would be over");

            // Pulled and pulled back.
            Mark("comeback");
            yield return Until(() => Marked("client", "inside2") && Line.Outside == 0, 20f, "lever 1: both are aboard again");
            Line.PullLever();
            yield return Until(() => Pulled, 2f, "lever 1: the host pulled the lever");
            Line.PullLever();
            yield return Wait(.3f);
            Check(Pulled, "lever 1: a double press does not take it back");
            yield return Wait(1.5f);
            Line.PullLever();
            yield return Until(() => !Pulled, 2f, "lever 1: the second pull took the first one back");
            yield return Wait(Line.LeverSeconds + 1f);
            Check(Shifting, "lever 1: the train waits");

            // And now home.
            float left = Day.SecondsLeft, pulledAt = Time.realtimeSinceStartup;
            Line.PullLever();
            yield return Until(() => Stage(TrainStage.Closing, false), Line.LeverSeconds + 3f, "lever 1: the doors close");
            float took = Time.realtimeSinceStartup - pulledAt;
            Check(float.IsNegativeInfinity(Line.CaveInAge), "lever 1: who leaves early leaves a mine that still stands");
            Check(Mathf.Abs(took - Line.LeverSeconds) < 1.5f, "lever 1: " + took.ToString("0.0", Plain) + " s after the pull, with " + left.ToString("0", Plain) + " s of the shift left");
            yield return Until(() => AtHome, 90f, "lever 1: the train is home, settlement");
            if (failed) yield break;
            Check(dead == 0 && PlayerRegistry.All.All(p => p.IsAlive), "lever 1: nobody was left behind");
            Check(Day.DayNumber == 1 && ended == 0 && !Pulled, "lever 1: it is still day 1, the crew has to sleep:" + DayText);
            yield return Until(() => Marked("client", "home1"), 30f, "lever 1: the client says so too");

            // ---------- trip 2 ----------
            yield return LeverTrip(2);
            if (failed) yield break;
            Check(!Pulled && Day.SecondsLeft > 200f, "lever 2: a new shift with a full clock, " + Day.SecondsLeft.ToString("0", Plain) + " s left");
            Check(Seat(LeverSeat), "lever 2: the host stands beside the lever");
            yield return Until(() => Marked("client", "alive2"), 20f, "lever 2: the client has counted the living crew too");
            Other().ServerKill(DeathCause.Other);
            yield return Until(() => Other() is { IsAlive: false } && Line.Outside == 0, 5f, "lever 2: the client is dead and not counted as outside");
            yield return Wait(.5f);
            Line.PullLever();
            yield return Until(() => Stage(TrainStage.Closing, false), Line.LeverSeconds + 3f, "lever 2: the last one alive sends the train");
            yield return Until(() => AtHome, 90f, "lever 2: the train is home");
            if (failed) yield break;
            yield return Until(() => Other() is { IsAlive: true } && Flat(OtherPosition(), Quarter(1)) < 1f, 10f, "lever 2: the client woke up in its quarter");
            Check(dead == 1 && SelfAlive, "lever 2: nobody else died");
            Mark("leverdone");
            yield return Wait(3f);
        }

        private IEnumerator LeverClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 90f, "the client sees 2 players");
            if (failed) yield break;

            yield return LeverTrip(1);
            if (failed) yield break;
            Check(Platform(out var place), "lever 1: found free floor on the platform");
            GameServices.LocalBody.Teleport(place, 0f);
            yield return Until(() => Platforms.Riding == Platforms.None, 3f, "lever 1: the client stands outside");
            Mark("outside1");
            yield return Until(() => Marked("host", "tryoutside"), 30f, "lever 1: the host has tried");
            Line.PullLever();
            yield return Wait(1f);
            Check(!Pulled, "lever 1: the client cannot pull it from outside");
            Mark("tried");

            Check(Seat(ClientSeat), "lever 1: the client is back in the train");
            yield return Until(() => Platforms.Riding == Platforms.Train, 3f, "lever 1: and counted as aboard");
            Mark("inside1");
            yield return Until(() => Marked("host", "pull"), 30f, "lever 1: the host waits for the pull");
            Line.PullLever();
            yield return Until(() => Pulled && Notes("LEVER PULLED."), 3f, "lever 1: the client sees the countdown");
            yield return Wait(3f);
            GameServices.LocalBody.Teleport(place, 0f);
            yield return Until(() => !Pulled && Notes("SOMEBODY IS OUTSIDE"), 3f, "lever 1: stepping out stopped it, and the line says so");

            yield return Until(() => Marked("host", "comeback"), 40f, "lever 1: the train is still there");
            Check(SelfAlive && Seat(ClientSeat), "lever 1: the client gets in again");
            yield return Until(() => Platforms.Riding == Platforms.Train, 3f, "lever 1: aboard");
            Mark("inside2");
            yield return Until(() => Notes("LEVER PULLED BACK"), 20f, "lever 1: the client reads that the lever was pulled back");
            yield return Until(() => Stage(TrainStage.Closing, false), 60f, "lever 1: the doors close");
            yield return Until(() => AtHome, 90f, "lever 1: the train is home");
            if (failed) yield break;
            Check(SelfAlive && Platforms.Riding == Platforms.Train, "lever 1: the client rode home alive");
            Mark("home1");

            yield return LeverTrip(2);
            if (failed) yield break;
            Mark("alive2");
            yield return Until(() => !SelfAlive, 20f, "lever 2: the client died in the cave");
            yield return Until(() => AtHome && SelfAlive, 120f, "lever 2: it lives again at home");
            yield return Until(() => Marked("host", "leverdone"), 40f, "lever 2: the host is done");
        }
    }
}
