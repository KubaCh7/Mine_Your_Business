using System.Collections;
using System.Linq;
using MineYourBusiness.Monsters;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The petrified miner in the network game, one trip:
    //     -netsmoke host|client -day -petrified -shift 600 [-cave <0 to 2>] [-port <n>] [-out <folder>] [-shots <folder>] [-film <folder>]
    // It leaves the crew at the train alone and turns up unseen. While the host looks at it, it does not move, on both
    // screens. When nobody looks it comes, and whoever turns round in time stops the blow. Left alone it hits. The
    // client breaks it with the pickaxe. Then the second encounter of the shift comes, and nothing rides home.
    public sealed partial class NetSmoke
    {
        private bool petrifiedRun;

        private static Petrified Stones => Spawned<Petrified>().FirstOrDefault();
        private static Petrified.Statue Stone => Stones.At(0);

        // Free floor this far from a place, in plain sight of it.
        private static bool InFront(Vector3 place, float metres, float turn, out Vector3 floor)
        {
            for (int i = 0; i < 24; i++)
                if (Ground(place + Quaternion.Euler(0f, turn + i * 15f, 0f) * Vector3.forward * metres, place.y, .8f, out floor) &&
                    !Physics.Linecast(place + Vector3.up * 1.6f, floor + Vector3.up * .5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return true;
            floor = default;
            return false;
        }

        // Turns the host's back to the statue and waits for what it does.
        private static void TurnAway(Vector3 from) => LookAt(Self.position + Vector3.up * 1.6f + (Self.position - from).normalized * 5f);

        private IEnumerator PetrifiedHost()
        {
            GameEvents.PlayerDied += info => deaths.Add(info);
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 90f, "the host sees 2 players and the day manager");
            if (failed) yield break;
            Lairs.AtOnce = true;
            yield return MonsterTrip(1);
            if (failed) yield break;
            yield return Until(() => Stones && Stones.Count == 1, 12f, "petrified: one statue for two players");
            if (failed) yield break;
            yield return Wait(4f);
            Check(Stone.phase == Petrified.Phase.Away, "petrified: it leaves the crew at the train alone (" + Stone.phase + ")");

            var place = Clearing();
            if (!InFront(place, 6f, 0f, out var stand))
            {
                Fail("petrified: the clearing has no room for the test");
                yield break;
            }
            Write("CLEARING " + Numbers(place));
            StandAt(place, stand);
            yield return Until(() => Marked("client", "there"), 40f, "petrified: the client stands beside the host");
            yield return Until(() => Stone.phase != Petrified.Phase.Away, 60f, "petrified: it turned up by itself");
            if (failed) yield break;
            Step("measure petrified: it turned up " + Vector3.Distance(Stone.feet, place).ToString("0", Plain) + " m from the host");

            // Looked at.
            Stones.Place(stand, Quaternion.LookRotation(place - stand).eulerAngles.y);
            StandAt(place, stand);
            yield return Wait(.6f);
            LookAt(stand + Vector3.up * 1.2f);
            var before = Stone.feet;
            yield return Wait(3f);
            Check(Stone.phase == Petrified.Phase.Still && Vector3.Distance(before, Stone.feet) < .001f, "petrified: it stands still while the host looks");
            Write("STONE " + Numbers(Stone.feet));
            Mark("stone");
            yield return Snap("petrified_01_far");

            // Turned away, and back in time.
            int health = HealthOf(Self);
            TurnAway(stand);
            float gone = Time.realtimeSinceStartup;
            yield return Until(() => Stone.phase == Petrified.Phase.Strike, 25f, "petrified: it came while nobody looked, " + Stone.phase);
            if (failed) yield break;
            Step("measure petrified: 6 m in " + (Time.realtimeSinceStartup - gone).ToString("0.0", Plain) + " s");
            LookAt(Stone.feet + Vector3.up * 1.5f);
            yield return Wait(1.5f);
            Check(Stone.phase == Petrified.Phase.Still && Stone.stance == Petrified.Stance.Raise && HealthOf(Self) == health,
                "petrified: a look stops the blow (" + Stone.phase + " " + Stone.stance + ", health " + HealthOf(Self) + ")");
            yield return Snap("petrified_02_raised");

            // Turned away for good.
            TurnAway(Stone.feet);
            yield return Until(() => HealthOf(Self) < health || !SelfAlive, 15f, "petrified: it strikes who does not look");
            Step("petrified: health " + health + " to " + HealthOf(Self));
            yield return Wait(.4f);
            LookAt(Stone.feet + Vector3.up * 1.2f);
            yield return Wait(.5f);
            yield return Snap("petrified_03_struck");

            // The host holds it with its eyes, the client breaks it.
            Write("BREAK " + Numbers(Stone.feet));
            Mark("break");
            for (float end = Time.realtimeSinceStartup + 45f; Time.realtimeSinceStartup < end && Stone.phase != Petrified.Phase.Broken;)
            {
                LookAt(Stone.feet + Vector3.up);
                yield return null;
            }
            Check(Stone.phase == Petrified.Phase.Broken, "petrified: the client broke it, " + Stone.cracks + " of " + Stones.rules.blows + " blows");
            yield return Wait(1.5f);
            yield return Snap("petrified_04_broken");

            // The second one of the shift.
            Check(!Lairs.Follower, "petrified: the second encounter is not there yet");
            Check(Seat(HostSeat), "petrified: the host is in the train");
            EndShiftIn(((DayManager)Day).ShiftSeconds * .4f);
            yield return Until(() => Lairs.Follower && Colony, 25f, "petrified: a colony of spiders followed in the same shift");
            Check(Stones, "petrified: the first one is still in the cave");
            yield return Wait(1f);
            EndShiftIn(2.5f);
            yield return Until(() => Stage(TrainStage.Leaving, false), 20f, "petrified: the train leaves");
            yield return Wait(.5f);
            Check(!Stones && !Colony && !Lairs.Current && !Lairs.Follower, "petrified: both stayed in the cave");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby(), 90f, "petrified: the train is home");
            yield return Until(() => Marked("client", "end"), 25f, "petrified: the client is home too");
            Step("the host quits now");
        }

        private IEnumerator PetrifiedClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 30f, "the client stands in the lobby and sees 2 players");
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 200f, "the client rode to the cave");
            if (failed) yield break;
            yield return Until(() => Read("host", "CLEARING") != null, 40f, "petrified: the host says where");
            if (failed) yield break;
            var place = Parse(Read("host", "CLEARING"));
            // Behind the host's back and looking away from the statue, so that only the host's eyes count.
            InFront(place, 6f, 0f, out var stone);
            var back = Vector3.ProjectOnPlane(place - stone, Vector3.up).normalized;
            Vector3 stand = place;
            foreach (float turn in new[] { 0f, 40f, -40f, 75f, -75f })
                if (Ground(place + Quaternion.Euler(0f, turn, 0f) * back * 2.4f, place.y, .8f, out stand)) break;
            StandAt(stand, stand + back);
            yield return Wait(.5f);
            Mark("there");

            yield return Until(() => Marked("host", "stone"), 120f, "petrified: the host looked at it");
            if (failed) yield break;
            var told = Parse(Read("host", "STONE"));
            Check(Stones && Stones.Count == 1 && Vector3.Distance(Stone.feet, told) < .01f, "petrified: the same statue on the client");

            yield return Until(() => Marked("host", "break"), 120f, "petrified: the client's turn");
            if (failed) yield break;
            yield return Grab();
            var at = Stone.feet;
            for (int i = 0; i < 16; i++)
                if (Ground(at + Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward * 1.3f, at.y, .5f, out stand) && Vector3.Distance(stand, Other().Body.position) > .9f) break;
            StandAt(stand, at);
            yield return Wait(.3f);
            for (float end = Time.realtimeSinceStartup + 40f; Time.realtimeSinceStartup < end && SelfAlive && Stone.phase != Petrified.Phase.Broken;)
            {
                LookAt(Stone.feet + Vector3.up * 1.2f);
                Buttons(false, true);
                yield return null;
            }
            Buttons(false);
            Check(Stone.phase == Petrified.Phase.Broken, "petrified: it fell apart on the client too");
            yield return Wait(1f);
            yield return Snap("petrified_04_client");
            Seat(ClientSeat);
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !GameServices.World.CaveReady, 200f, "petrified: the client's machine is home");
            Check(!Stones && FindObjectsByType<Petrified>(FindObjectsSortMode.None).Length == 0, "petrified: nothing came along to the lobby");
            Mark("end");
        }
    }
}
