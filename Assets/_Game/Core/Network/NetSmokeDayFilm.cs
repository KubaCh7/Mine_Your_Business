using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // The day film of NetSmoke: the same two instances play one working day for the camera.
    //     -netsmoke host|client -day -film <folder> [-shots <folder>] -shift 30
    // Both sides save every frame. The host directs: it sets the captions and writes down which stretches of time
    // belong in the film (TAKE lines in its result file), and FilmEncoder leaves out everything between them, so a
    // day of two minutes becomes a film of about one. The client follows the captions and plays its part from the
    // state of the game: it rides the lift, boards the train, steps out in the cave and stays behind.
    // The players walk for real, through the simulated keyboard and mouse; between takes they are placed by hand.
    public sealed partial class NetSmoke
    {
        // The world's train terminal on the lobby platform, and the two places on that platform in front of the
        // doors the players use. Only this film needs the numbers.
        private static readonly Vector3 Terminal = new Vector3(-35.9f, 0f, 3.8f);
        private static readonly Vector3 HostAtTerminal = new Vector3(-34.5f, 0f, 2.7f), ClientAtTerminal = new Vector3(-33.1f, 0f, .9f);
        private static readonly Vector3 HostDoor = new Vector3(-36.7f, 0f, 11.73f), ClientDoor = new Vector3(-36.7f, 0f, 6.9f);
        private const float AisleX = -40f;

        private long takeFrom = -1;

        private float Age => Line != null ? (float)(Line.Now - Line.StageStart) : 0f;
        private static long FrameNow => (long)((System.DateTime.UtcNow - Epoch).TotalSeconds * filmRate);

        // ---------- the director's tools, host only ----------

        // The caption comes a moment before the take that it belongs to, so the client has it in time.
        private IEnumerator Say(string line)
        {
            caption = line;
            Write("CAPTION " + line);
            yield return Wait(.35f);
        }

        private void Roll() => takeFrom = FrameNow;

        private void Cut()
        {
            if (takeFrom < 0) return;
            Write("TAKE " + takeFrom + " " + FrameNow);
            takeFrom = -1;
        }

        // Client: shows the caption the host set last.
        private IEnumerator FollowCaptions()
        {
            while (true)
            {
                string line = Read("host", "CAPTION");
                if (line != null) caption = line;
                yield return new WaitForSecondsRealtime(.1f);
            }
        }

        // ---------- places ----------

        // The floor under a point of the lobby, a little above it.
        private static Vector3 Floor(Vector3 at)
        {
            // Not the head of a player who already stands there, and not the cart.
            var under = Physics.RaycastAll(new Vector3(at.x, 3f, at.z), Vector3.down, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(h => !h.collider.GetComponentInParent<MineYourBusiness.Player.PlayerMovement>() && !h.collider.GetComponentInParent<MineYourBusiness.Player.Cart>()).OrderBy(h => h.distance).ToArray();
            return under.Length > 0 ? under[0].point + Vector3.up * .06f : new Vector3(at.x, .1f, at.z);
        }

        private static void Stand(Vector3 at, Vector3 lookAt)
        {
            var place = Floor(at);
            Vector3 d = lookAt - place;
            GameServices.LocalBody.Teleport(place, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
        }

        // A place inside the standing train, in the aisle by a door, as a point of the world.
        private static Vector3 Aisle(float along) => TrainFloor.TransformPoint(new Vector3(along, 1.13f, 0f));

        // Free floor on the platform beside the standing train, level with a door.
        private static bool Beside(float along, out Vector3 place)
        {
            place = default;
            var train = TrainFloor;
            if (!train) return false;
            foreach (float side in new[] { -3.3f, 3.3f })
            {
                var from = train.TransformPoint(new Vector3(along, 2.6f, side));
                if (!Physics.Raycast(from, Vector3.down, out var hit, 2.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    hit.normal.y < .8f) continue;
                place = hit.point + Vector3.up * .06f;
                return true;
            }
            return false;
        }

        // ---------- the host: director and first miner ----------

        private IEnumerator FilmHost()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Until(() => Players == 2 && Day != null && Line != null && GameServices.Lift != null, 90f, "the host sees 2 players and the day manager");
            if (failed) yield break;
            menu = FindFirstObjectByType<CaveTest.NetMenu>();
            if (menu) menu.SampleAddress = SampleAddress;
            var world = GameServices.World;
            var lift = GameServices.Lift;
            yield return Wait(1.5f);

            // ---------- the lift ----------
            Check(Deck(2.2f, -.6f), "film: the host stands on the lift platform");
            Mark("film_lift");
            yield return Wait(1.2f);
            yield return Say("One lift for the whole crew: both ride the same platform");
            Roll();
            yield return Watch(() => false, 1.6f);
            lift.Send(LiftBottom);
            yield return Watch(() => world.LiftLevel < -7f, 8f);
            yield return Snap("etap2_01_lift_ride");
            yield return Watch(() => world.LiftLevel < -15f, 6f);
            Cut();
            yield return Until(() => Mathf.Abs(world.LiftLevel - LiftBottom) < .01f, 25f, "film: the platform reached the bottom");
            yield return Wait(.5f);
            lift.Send(0f);
            yield return Until(() => Mathf.Abs(world.LiftLevel) < .01f, 25f, "film: the platform is back at the square");

            // ---------- the order ----------
            Stand(HostAtTerminal, Terminal);
            Mark("film_terminal");
            yield return Wait(1.2f);
            yield return Say("Day 1. The host orders the train at the platform terminal");
            Roll();
            yield return Face(Terminal);
            yield return Wait(.8f);
            yield return Tap(Key.E);
            yield return Wait(1.9f);
            yield return Snap("etap2_02_terminal");
            yield return Tap(Key.S);
            yield return Wait(1.5f);
            yield return Snap("etap2_03_sealed_cave");
            yield return Tap(Key.W);
            yield return Wait(.9f);
            yield return Tap(Key.E);
            yield return Until(() => Stage(TrainStage.Coming, true), 4f, "film: the order through the terminal put the train on its way");
            if (failed) yield break;
            yield return Wait(2.4f);
            Cut();

            // ---------- the train arrives, both board ----------
            yield return Until(() => Age >= Line.WaitSeconds - 7f, 20f, "film: the train is close");
            Stand(HostDoor, HostDoor + Vector3.back * 10f);
            yield return Say("The train arrives. The doors stay open for ten seconds");
            yield return Until(() => Age >= Line.WaitSeconds - 5.6f || !Stage(TrainStage.Coming, true), 10f, "film: the train rolls in");
            Roll();
            yield return Face(new Vector3(AisleX, 0f, HostDoor.z - 14f));
            yield return Until(() => Stage(TrainStage.Boarding, true) && Age >= 1.3f, 12f, "film: the doors are open");
            yield return WalkTo(Aisle(HostSeat.x));
            yield return Watch(() => false, 2.2f);
            yield return Snap("etap2_04_aboard");
            yield return Watch(() => false, .8f);
            Cut();

            // ---------- departure ----------
            yield return Until(() => Stage(TrainStage.Boarding, true) && Line.BoardSeconds - Age < .6f || Stage(TrainStage.Closing, true), 15f, "film: the doors are about to close");
            yield return Say("Doors close and the train leaves for Rusty Vein");
            Roll();
            yield return Watch(() => Stage(TrainStage.Leaving, true) && Age >= 4.4f, 12f);
            Cut();

            // ---------- the cave ----------
            yield return Until(() => Stage(TrainStage.Arriving, true) && Age >= world.TrainSeconds(TrainStage.Arriving) - 3.2f || Stage(TrainStage.Waiting, true), 60f,
                "film: the train rolls into the cave");
            if (failed) yield break;
            yield return Say("Both machines built the same cave. The shift clock starts");
            Roll();
            yield return Watch(() => Stage(TrainStage.Waiting, true) && Age >= 1.3f, 8f);
            Check(Beside(HostSeat.x, out var out1) && Beside(HostSeat.x - 2.3f, out var out2), "film: found the cave platform beside the train");
            Beside(HostSeat.x, out out1);
            Beside(HostSeat.x - 2.3f, out out2);
            yield return WalkTo(out1);
            yield return WalkTo(out2);
            yield return Watch(() => false, 2.6f);
            yield return Snap("etap2_05_cave_shift");
            yield return Watch(() => false, 1.2f);
            Cut();

            // ---------- the warning ----------
            yield return Until(() => Day.SecondsLeft <= 11.6f, 60f, "film: ten seconds of the shift are left");
            yield return Say("Ten seconds left: horn and warning. The host goes back, the client stays");
            Roll();
            yield return Watch(() => Day.SecondsLeft <= 8.8f, 5f);
            yield return Snap("etap2_06_warning");
            yield return WalkTo(out1);
            yield return WalkTo(Aisle(HostSeat.x));
            yield return Watch(() => Day.SecondsLeft <= 4.6f, 6f);
            Cut();

            // ---------- left behind ----------
            yield return Until(() => Day.SecondsLeft <= .9f || !Stage(TrainStage.Waiting, true), 12f, "film: the shift is over");
            yield return Say("Doors close. Who is not aboard is left behind and dies");
            Roll();
            yield return Watch(() => Stage(TrainStage.Leaving, false) && Age >= 4.6f, 14f);
            Cut();

            // ---------- home ----------
            yield return Until(() => Stage(TrainStage.Arriving, false) && Age >= world.TrainSeconds(TrainStage.Arriving) - 2.6f || Stage(TrainStage.Waiting, false), 60f,
                "film: the train rolls into the lobby");
            if (failed) yield break;
            yield return Say("Home: settlement. The dead crewmate wakes up in the quarters");
            Roll();
            yield return Until(() => Stage(TrainStage.Waiting, false) && Age >= 1.6f, 12f, "film: the doors are open at home");
            yield return Snap("etap2_07_settlement");
            yield return Wait(.6f);
            Cut();

            // The terminal sells nothing before the crew has slept.
            ((DayManager)Day).ServerSleepNow();
            yield return Until(() => Day.Phase == DayPhase.Lobby && GameServices.Night.Part == NightPart.None, NightOver, "film: the crew has slept");
            yield return Wait(.5f);
            Stand(HostAtTerminal, Terminal);
            yield return Wait(.6f);
            yield return Say("The crew has slept. The next order is for day 2");
            Roll();
            yield return Face(Terminal);
            yield return Wait(.6f);
            yield return Tap(Key.E);
            yield return Wait(1.9f);
            yield return Tap(Key.E);
            yield return Until(() => Stage(TrainStage.Boarding, true), 4f + NightOver, "film: the second order started day 2");
            yield return Wait(2.2f);
            yield return Watch(() => false, 2.4f);
            yield return Snap("etap2_08_day_two");
            yield return Wait(.6f);
            Cut();
            Check(Day.DayNumber == 2 && Other() != null && Other().IsAlive, "film: day 2 has begun and the client is alive again");
            Mark("film_end");
            yield return Wait(1.5f);
        }

        // ---------- the client: second miner ----------

        private IEnumerator FilmClient()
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

            // ---------- the lift ----------
            yield return Until(() => Marked("host", "film_lift"), 60f, "film: the host stands on the lift");
            Check(Deck(-1.4f, 1.6f), "film: the client stands on the lift platform");
            yield return Watch(() => world.LiftLevel < -8.5f, 20f);
            yield return Snap("etap2_01b_lift_ride_client");
            yield return Watch(() => Marked("host", "film_terminal"), 60f);

            // ---------- the order ----------
            Stand(ClientAtTerminal, HostAtTerminal);
            yield return Watch(() => Stage(TrainStage.Coming, true) && Age >= Line.WaitSeconds - 7f, 40f);

            // ---------- the train arrives, both board ----------
            Stand(ClientDoor, ClientDoor + Vector3.back * 10f);
            yield return Wait(1.4f);
            yield return Face(new Vector3(AisleX, 0f, ClientDoor.z - 14f));
            yield return Until(() => Stage(TrainStage.Boarding, true) && Age >= 1.9f, 20f, "film: the doors are open");
            yield return WalkTo(Aisle(ClientSeat.x));
            yield return Watch(() => Stage(TrainStage.Waiting, true) && Age >= 1.7f, 90f);

            // ---------- the cave: out on the platform, and staying there ----------
            Check(Beside(ClientSeat.x, out var out1), "film: found the cave platform beside the train");
            yield return WalkTo(out1);
            yield return Watch(() => Day.SecondsLeft <= 20f, 30f);
            yield return Snap("etap2_05b_cave_client");
            yield return Watch(() => Stage(TrainStage.Leaving, false) && Age >= 1.2f, 60f);
            yield return Snap("etap2_07b_left_behind");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !world.CaveReady, 60f, "film: the dead client's machine came home too");
            yield return Until(() => SelfAlive, 40f, "film: the host's order brought the client back");
            yield return Wait(2.5f);
            yield return Snap("etap2_08b_day_two_client");
            yield return Until(() => Marked("host", "film_end") || InMenu(), 20f, "film: the host finished");
            yield return Wait(.8f);
        }

        // Puts the local player on the lift platform at a place given from its middle.
        private bool Deck(float x, float z)
        {
            var body = GameServices.LocalBody;
            if (body == null || !Physics.Raycast(new Vector3(x, 2.5f, z), Vector3.down, out var hit, 4f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            body.Teleport(hit.point + Vector3.up * .06f, Mathf.Atan2(-x, -z) * Mathf.Rad2Deg);
            return true;
        }
    }
}
