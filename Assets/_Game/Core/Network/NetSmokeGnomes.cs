using System.Collections;
using System.Linq;
using MineYourBusiness.Monsters;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // The ring of mushroom gnomes in the network game: one trip to Fungal Hollow.
    //     -netsmoke host|client -day -gnomes -cave 1 [-shift <seconds>] [-port <n>] [-out <folder>] [-shots <folder>] [-film <folder>]
    // Nothing comes near the train, and who goes into it is left alone at once. Away from it both see the same gnomes. The client hits one with the pickaxe: the
    // whole ring turns against it, grows behind its back and hurts it, on both screens. Then the train goes home and
    // the ring stays behind.
    public sealed partial class NetSmoke
    {
        private bool gnomeRun;
        private static readonly Vector3 RearSeat = new Vector3(-18f, 1.13f, 0f);   // farther from the platform than stationRadius

        private static BriarRing Ring => Spawned<BriarRing>().FirstOrDefault();

        private static string Moods(BriarRing ring) =>
            ring ? string.Join(" ", Enumerable.Range(0, ring.Count).Select(i => ring.At(i).phase.ToString())) : "none";

        private static bool Large(BriarRing ring) =>
            ring && Enumerable.Range(0, ring.Count).Any(i => ring.At(i).phase is BriarRing.Phase.Rise or BriarRing.Phase.Hunt or BriarRing.Phase.Slash);

        // An open place far from the train, where a ring has room.
        private static Vector3 Clearing()
        {
            var spots = GameServices.World.CaveSpots.Where(s => s.Distance > 25f).OrderBy(s => s.Distance).ToArray();
            Vector3 best = spots.Length > 0 ? spots[0].Position : GameServices.World.CaveSpots.Last().Position;
            int most = -1;
            foreach (var spot in spots.Take(40))
            {
                int free = 0;
                for (int i = 0; i < 16; i++)
                    if (Ground(spot.Position + Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward * (i % 2 == 0 ? 2.6f : 4.2f), spot.Position.y, .7f, out _)) free++;
                if (free <= most) continue;
                most = free;
                best = spot.Position;
            }
            return best;
        }

        private IEnumerator GnomeHost()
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
            yield return Until(() => Ring, 12f, "gnomes: the ring moved into the cave");
            if (failed) yield break;
            Check(!Colony && MonstersAlive() == 0, "gnomes: nothing else lives in the cave");
            yield return Wait(4f);
            Check(Ring.Count == 0, "gnomes: none comes to the train (" + Ring.Count + ")");

            var place = Clearing();
            yield return GnomesLeave(place);
            if (failed) yield break;
            Write("CLEARING " + Numbers(place));
            StandAt(place + Vector3.right * .01f, place + Vector3.forward);
            yield return Until(() => Ring.Count >= Ring.rules.minCount, 40f, "gnomes: they came to the crew");
            if (failed) yield break;
            Write("RING " + Ring.NetworkObjectId + " " + Ring.Count);
            yield return Wait(1f);
            yield return Snap("gnomes_01_host");
            int before = HealthOf(Other().Body);
            Mark("ring");
            yield return Until(() => Enumerable.Range(0, Ring.Count).Any(i => Ring.At(i).phase != BriarRing.Phase.Tease), 40f, "gnomes: the client hit one, " + Moods(Ring));
            if (failed) yield break;
            // Out of the way, so that only the client is hunted.
            StandAt(GameServices.World.CaveSpots.OrderBy(s => Mathf.Abs(Vector3.Distance(s.Position, place) - 9f)).First().Position, place);
            yield return Until(() => Large(Ring), 60f, "gnomes: they grew into wolves");
            if (failed) yield break;
            Step("gnomes: " + Moods(Ring));
            LookAt(Other().Body.position + Vector3.up);
            yield return Wait(2.6f);
            LookAt(Other().Body.position + Vector3.up);
            yield return Snap("gnomes_02_wolves_host");
            yield return Until(() => !Other().IsAlive || HealthOf(Other().Body) < before, 30f, "gnomes: they hurt the client");
            Step("gnomes: health of the client " + before + " to " + (Other().IsAlive ? HealthOf(Other().Body) : 0) + ", " + deaths.Count + " deaths");
            yield return Until(() => !Large(Ring), 40f, "gnomes: the hunt ends");
            Check(SelfAlive, "gnomes: the host was left alone");

            Check(Seat(HostSeat), "gnomes: the host is in the train");
            EndShiftIn(2.5f);
            yield return Until(() => Stage(TrainStage.Leaving, false), 20f, "gnomes: the train leaves");
            yield return Wait(.5f);
            Check(!Ring && FindObjectsByType<BriarRing>(FindObjectsSortMode.None).Length == 0, "gnomes: the ring stayed in the cave");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby(), 90f, "gnomes: the train is home");
            yield return Until(() => Marked("client", "end"), 25f, "gnomes: the client is home too");
            Step("the host quits now");
        }

        // The client is still in the train. The host meets them and goes back in: they go too, at both ends of the train.
        private IEnumerator GnomesLeave(Vector3 place)
        {
            foreach (var seat in new[] { HostSeat, RearSeat })
            {
                StandAt(place + Vector3.right * .01f, place + Vector3.forward);
                yield return Until(() => Ring.Count >= Ring.rules.minCount, 40f, "gnomes: they came before the host went into the train");
                if (failed) yield break;
                Check(Seat(seat), "gnomes: the host is in the train, " + seat.x.ToString("0", Plain) + " m");
                yield return Wait(.3f);
                Check(GameServices.World.InTrain(Self.position), "gnomes: the world knows that the host is in the train");
                yield return Until(() => Ring.Count == 0, 5f, "gnomes: all of them disappeared");
                if (failed) yield break;
                yield return Wait(4f);
                Check(Ring.Count == 0, "gnomes: none waits at the train (" + Ring.Count + ")");
            }
        }

        private IEnumerator GnomeClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 30f, "the client stands in the lobby and sees 2 players");
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 200f, "the client rode to the cave");
            if (failed) yield break;
            yield return Until(() => Read("host", "CLEARING") != null, 130f, "gnomes: the host says where");
            if (failed) yield break;
            var place = Parse(Read("host", "CLEARING"));
            Vector3 stand = place;
            for (int i = 0; i < 12; i++)
                if (Ground(place + Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * 1.6f, place.y, .5f, out stand)) break;
            StandAt(stand, place);
            yield return Until(() => Marked("host", "ring"), 60f, "gnomes: the ring is complete");
            if (failed) yield break;
            yield return Wait(.5f);
            string[] told = Read("host", "RING").Split(' ');
            Check(Ring && Ring.NetworkObjectId.ToString(Plain) == told[0] && Ring.Count >= int.Parse(told[1], Plain), "gnomes: the same ring on the client, " + (Ring ? Ring.Count : 0) + " of " + told[1]);
            if (!Ring) yield break;
            yield return Grab();
            yield return Snap("gnomes_01_client");

            // Walks up to one and hits it. They skip about, so it aims anew before every blow.
            bool Angry() => Enumerable.Range(0, Ring.Count).Any(i => Ring.At(i).phase != BriarRing.Phase.Tease);
            for (float end = Time.realtimeSinceStartup + 35f; Time.realtimeSinceStartup < end && SelfAlive && !Angry();)
            {
                var gnome = Enumerable.Range(0, Ring.Count).Select(i => Ring.At(i).feet).OrderBy(f => Vector3.Distance(f, Self.position)).First();
                var beside = gnome + Vector3.ProjectOnPlane(Self.position - gnome, Vector3.up).normalized * 1.1f;
                if (Vector3.Distance(gnome, Self.position) > 1.5f && Ground(beside, gnome.y, .5f, out var floor))
                {
                    StandAt(floor, gnome);
                    yield return Wait(.15f);
                }
                for (float swing = Time.realtimeSinceStartup + .7f; Time.realtimeSinceStartup < swing && !Angry();)
                {
                    gnome = Enumerable.Range(0, Ring.Count).Select(i => Ring.At(i).feet).OrderBy(f => Vector3.Distance(f, Self.position)).First();
                    LookAt(gnome + Vector3.up * .3f);
                    Buttons(false, true);
                    yield return null;
                }
                Buttons(false);
                yield return null;
            }
            Check(Angry(), "gnomes: one was hit, now they mind: " + Moods(Ring));
            if (!Angry()) yield break;
            // Stands still and looks away: they come from behind.
            float yaw = Self.eulerAngles.y;
            int health = Health();
            yield return Until(() => Large(Ring), 60f, "gnomes: they grew, seen on the client too");
            if (failed) yield break;
            yield return Wait(1.2f);
            GameServices.LocalBody.LookAt(yaw + 180f, 5f);
            yield return Wait(1f);
            yield return Snap("gnomes_02_wolves_client");
            yield return Until(() => !SelfAlive || Health() < health, 30f, "gnomes: they bite, health " + health);
            Step("gnomes: health now " + (SelfAlive ? Health() : 0));
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !GameServices.World.CaveReady, 200f, "gnomes: the client's machine is home");
            Check(!Ring && FindObjectsByType<BriarRing>(FindObjectsSortMode.None).Length == 0, "gnomes: none came along to the lobby");
            Mark("end");
        }
    }
}
