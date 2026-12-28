using System;
using System.Collections;
using System.Linq;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // The film of the ores and of the new look of the players: one working day of two miners.
    //     -netsmoke host|client -model -ores -film <folder> [-shots <folder>] -shift 180     (host with -nomonster)
    // Order, ride, dig an ore out, its price, carry it home, put it down beside the shop, a beer. The host directs, as
    // in the day film, and stays close to the client, so its half of the film shows the miner at work and the other
    // half shows the same through the client's eyes.
    public sealed partial class NetSmoke
    {
        // Where the camera sees a player who stands at a point, from the side it looks at if there is room.
        private static bool CameraSpot(Vector3 actor, Vector3 looksAt, out Vector3 place)
        {
            var ahead = Vector3.ProjectOnPlane(looksAt - actor, Vector3.up).normalized;
            foreach (float away in new[] { 2.3f, 2f, 2.7f, 1.7f, 3.2f })
                foreach (float turn in new[] { 65f, -65f, 45f, -45f, 90f, -90f, 115f, -115f, 140f, -140f, 165f })
                {
                    var from = actor + Quaternion.AngleAxis(turn, Vector3.up) * ahead * away;
                    if (!Physics.Raycast(from + Vector3.up * 1.4f, Vector3.down, out var floor, 2.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                        Physics.CheckCapsule(floor.point + Vector3.up * .62f, floor.point + Vector3.up * 1.5f, .36f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    var eye = floor.point + Vector3.up * 1.65f;
                    var chest = actor + Vector3.up * 1.2f;
                    if (Physics.SphereCastAll(eye, .12f, chest - eye, Vector3.Distance(eye, chest) - .45f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        .Any(h => h.distance > 0f && !(h.collider is CharacterController))) continue;
                    place = floor.point + Vector3.up * .08f;
                    return true;
                }
            place = default;
            return false;
        }

        private IEnumerator ModelFilmHost()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null && TheShop && OtherMiner && OtherMiner.Body, 90f, "film: two players");
            if (failed) yield break;
            menu = FindFirstObjectByType<CaveTest.NetMenu>();
            if (menu) menu.SampleAddress = SampleAddress;
            Func<Vector3> client = () => Other() != null ? Other().Body.position + Vector3.up * 1.15f : Self.position + Self.forward;
            yield return Wait(1.5f);

            // ---------- the new look ----------
            Stand(AtShop(-3.1f, -5.6f), AtShop(-.6f, -4.2f));
            Mark("film_look");
            yield return Wait(1.5f);
            yield return Say("The crew wears the miners from the wardrobe");
            Roll();
            Mark("film_look_go");
            yield return Gaze(client, () => false, 4.6f);
            yield return Snap("crew_01_new_look");
            Cut();

            // ---------- other clothes ----------
            yield return Say("Other clothes from the wardrobe: everybody sees them, the arms change too");
            Roll();
            yield return Gaze(client, () => false, .8f);
            Mark("film_clothes");
            yield return Gaze(client, () => false, 3.4f);
            yield return Snap("crew_07_clothes");
            Cut();

            // ---------- a fall ----------
            yield return Say("A big fall: the body goes limp on both screens");
            Stand(AtShop(-5.4f, -7.4f), AtShop(-2.6f, -6.4f));
            Mark("film_fall");
            yield return Until(() => Marked("client", "film_falls"), 8f, "film: the client falls");
            Roll();
            yield return Gaze(client, () => false, 1.7f);
            yield return Snap("crew_08_ragdoll");
            yield return Gaze(client, () => Marked("client", "film_up"), 12f);
            yield return Gaze(client, () => false, .8f);
            Cut();

            // ---------- the order ----------
            Stand(HostAtTerminal, Terminal);
            Mark("film_order");
            yield return Wait(1.4f);
            yield return Say("Order the train at the terminal");
            Roll();
            yield return Face(Terminal);
            yield return Wait(.4f);
            yield return Tap(Key.E);
            yield return Wait(1.6f);
            yield return Tap(Key.E);
            yield return Until(() => Stage(TrainStage.Coming, true), 4f, "film: the order put the train on its way");
            if (failed) yield break;
            yield return Wait(1.6f);
            Cut();

            // ---------- the ride ----------
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 8f, "film: the train stands at the platform");
            if (failed) yield break;
            yield return Wait(1f);
            Check(Seat(new Vector3(ClientSeat.x + 2.3f, ClientSeat.y, .25f)), "film: the host stands beside the client in the car");
            Mark("film_seat");
            yield return Until(() => Stage(TrainStage.Leaving, true) && Age > .6f, 20f, "film: the train leaves");
            yield return Say("The ride to Rusty Vein");
            Roll();
            yield return Gaze(client, () => false, 4.2f);
            Cut();
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady && Veins.Placed, 150f, "film: the shift has begun");
            if (failed) yield break;

            // ---------- an ore ----------
            // A rock near the train that the camera sees well.
            var camera = Vector3.zero;
            var chosen = Veins.Places.Take(14).FirstOrDefault(p => CameraSpot(p.Stand, p.Spot.Position, out camera));
            Check(chosen.Stand != Vector3.zero, "film: found a rock with room for the camera");
            if (chosen.Stand == Vector3.zero) yield break;
            CameraSpot(chosen.Stand, chosen.Spot.Position, out camera);
            StandAt(camera, chosen.Stand);
            Write("FILMROCK " + Numbers(chosen.Stand) + " " + Numbers(chosen.Spot.Position));
            Mark("film_rock");
            yield return Until(() => Marked("client", "film_at_rock"), 10f, "film: the client stands before the rock");
            yield return Wait(1f);
            yield return Say("Dig the ore out of the rock");
            Roll();
            Mark("film_dig");
            yield return Gaze(client, () => Marked("client", "film_third"), 12f);
            yield return Snap("crew_02_digging");
            yield return Gaze(client, () => Marked("client", "film_dug"), 16f);
            yield return Gaze(client, () => false, .8f);
            Cut();
            yield return Say("Look at an ore: its name, weight and price");
            Mark("film_price");
            Roll();
            Func<Vector3> ore = () => Thing(Read("client", "FILMORE")) ? Thing(Read("client", "FILMORE")).transform.position : client();
            yield return Gaze(ore, () => false, 3.4f);
            yield return Snap("crew_03_price");
            Cut();
            yield return Say("Carry it in both hands");
            Mark("film_carry");
            Roll();
            yield return Gaze(client, () => Marked("client", "film_carried"), 9f);
            yield return Gaze(client, () => false, 1.4f);
            yield return Snap("crew_04_carrying");
            Cut();

            // ---------- home ----------
            Check(Seat(new Vector3(ClientSeat.x + 2.3f, ClientSeat.y, .25f)), "film: the host is back in the car");
            Mark("film_back");
            yield return Until(() => Stage(TrainStage.Leaving, false) && Age > .6f, Day.SecondsLeft + 25f, "film: the train leaves the cave");
            yield return Say("What rides in the train comes home");
            Roll();
            yield return Gaze(client, () => false, 3.4f);
            Cut();
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !GameServices.World.CaveReady, 90f, "film: the train is home");
            if (failed) yield break;
            yield return Wait(1.5f);
            Stand(AtShop(-5.2f, -4.4f), AtShop(-2.8f, -3.2f));
            Mark("film_home");
            yield return Until(() => Marked("client", "film_at_home"), 10f, "film: the client stands before the shop");
            yield return Wait(.6f);
            yield return Say("The ore waits in the lobby next to the shop");
            Mark("film_put");
            Roll();
            yield return Gaze(client, () => Marked("client", "film_down"), 9f);
            yield return Gaze(ore, () => false, 2.4f);
            yield return Snap("crew_05_ore_at_home");
            Cut();

            // ---------- a beer ----------
            var beer = OnShelf(Beer);
            Write("SHELF " + Numbers(beer.transform.position));
            Mark("film_beer");
            // The host gives it only to somebody who could reach it.
            yield return Until(() => Marked("client", "film_at_shelf"), 8f, "film: the client stands at the shelf");
            yield return Wait(.4f);
            beer.ServerMarkPaid();
            beer.ServerInteract(Other().ClientId);
            yield return Until(() => Marked("client", "film_has_beer"), 8f, "film: the client holds a beer");
            Stand(AtShop(-2.4f, -5.7f), AtShop(-.8f, -4.4f));
            yield return Wait(1.2f);
            yield return Say("A beer after the shift");
            Roll();
            Mark("film_sip");
            yield return Gaze(client, () => Marked("client", "film_sipping"), 5f);
            yield return Snap("crew_06_beer");
            yield return Gaze(client, () => false, 2.6f);
            Cut();
            Mark("film_end");
            yield return Wait(1.5f);
        }

        private IEnumerator ModelFilmClient()
        {
            yield return Wait(3f);
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null && TheShop && MinerOf(Self) && MinerOf(Self).Body, 30f, "film: the client stands in the lobby");
            if (failed) yield break;
            menu = FindFirstObjectByType<CaveTest.NetMenu>();
            if (menu) menu.SampleAddress = SampleAddress;
            StartCoroutine(FollowCaptions());
            Func<Vector3> host = () => Other() != null ? Other().Body.position + Vector3.up * 1.15f : Self.position + Self.forward;

            yield return Until(() => Marked("host", "film_look"), 60f, "film: the first take");
            Stand(AtShop(-.6f, -4.2f), AtShop(-3.1f, -5.6f));
            yield return Gaze(host, () => Marked("host", "film_look_go"), 10f);
            yield return Gaze(host, () => false, 1.6f);
            yield return Tap(Key.Space);
            yield return Gaze(host, () => Marked("host", "film_clothes"), 20f);
            CaveTest.MinerLook.Try(CaveTest.MinerLook.Preset(2));
            yield return Gaze(host, () => Marked("host", "film_fall"), 20f);
            Stand(AtShop(-2.6f, -6.4f), AtShop(-5.4f, -7.4f));
            yield return Wait(1f);
            Mark("film_falls");
            GameServices.LocalBody.Teleport(Self.position + Vector3.up * 6.5f, Self.eulerAngles.y);
            yield return Until(() => MinerOf(Self).Tumbling, 8f, "film: the client lies down");
            yield return Until(() => !MinerOf(Self).Tumbling, 14f, "film: the client stands up");
            Mark("film_up");
            yield return Gaze(host, () => Marked("host", "film_order"), 20f);
            Stand(ClientAtTerminal, HostAtTerminal);
            yield return Gaze(host, () => Marked("host", "film_seat"), 90f);
            Seat(ClientSeat);
            yield return Gaze(host, () => Marked("host", "film_rock"), 240f);
            if (!Marked("host", "film_rock")) yield break;

            // ---------- an ore ----------
            var part = Read("host", "FILMROCK").Split(' ');
            var stand = Parse(string.Join(" ", part.Take(3)));
            var rock = Parse(string.Join(" ", part.Skip(3)));
            var deposit = Spawned<IOreDeposit>().OrderBy(d => Vector3.Distance(((Component)d).transform.position, rock)).First();
            StandAt(stand, rock);
            yield return Wait(.4f);
            yield return Grab();
            LookAtOre(deposit);
            Mark("film_at_rock");
            yield return Until(() => Marked("host", "film_dig"), 15f, "film: the digging");
            var before = Spawned<ICargo>();
            for (int hits = 0; hits < 25 && !deposit.Released; hits++)
            {
                LookAtOre(deposit);
                yield return Click();
                yield return Wait(.8f);
                if (hits == 1) Mark("film_third");
            }
            yield return Wait(.9f);
            var ore = Spawned<ICargo>().FirstOrDefault(c => !before.Contains(c));
            Check(ore != null, "film: the ore fell out");
            if (ore == null) yield break;
            var thing = (Component)ore;
            Write("FILMORE " + ((Unity.Netcode.NetworkBehaviour)ore).NetworkObjectId);
            Mark("film_dug");
            yield return Gaze(() => thing.transform.position, () => Marked("host", "film_carry"), 12f);
            Self.GetComponent<PlayerInteractor>().GripLocked = true;
            for (int i = 0; i < 6 && !ore.IsCarried; i++)
            {
                if (i == 3 && Beside(thing.transform.position, out var place)) GameServices.LocalBody.Teleport(place, 0f);
                LookAt(thing.transform.position);
                yield return Wait(.3f);
                yield return RightClick();
                yield return Wait(.6f);
            }
            Check(ore.IsCarried, "film: the client carries the ore");
            float free = Open(Self.position);
            var ahead = Quaternion.Euler(0f, free, 0f) * Vector3.forward;
            var start = Self.position;
            yield return Gaze(() => start + ahead * 5f + Vector3.up * 1.3f, () => false, 1.2f);
            Walk(true);
            for (float end = Time.realtimeSinceStartup + 1.3f; Time.realtimeSinceStartup < end && Flat(Self.position, start) < 2.6f;) yield return null;
            Walk(false);
            yield return Gaze(host, () => false, 1.4f);
            Mark("film_carried");
            yield return Until(() => Marked("host", "film_back"), 20f, "film: back to the train");
            Seat(ClientSeat);
            yield return Gaze(host, () => Marked("host", "film_home"), Day.SecondsLeft + 120f);
            Check(ore.IsCarried, "film: the ore is still in the hands at home");

            // ---------- home ----------
            Stand(AtShop(-2.6f, -6.4f), AtShop(-3f, -2.4f));
            yield return Wait(.5f);
            Mark("film_at_home");
            yield return Until(() => Marked("host", "film_put"), 15f, "film: the ore goes down");
            yield return Wait(.3f);
            yield return WalkTo(AtShop(-3.4f, -2.9f));
            var spot = AtShop(-3.9f, -1.6f) + Vector3.up * .4f;
            yield return Gaze(() => spot, () => false, 1f);
            yield return LetGo(.7f);
            Check(!ore.IsCarried, "film: the ore lies in the lobby");
            Mark("film_down");
            yield return Gaze(() => thing.transform.position, () => Marked("host", "film_beer"), 15f);
            var shelf = Parse(Read("host", "SHELF"));
            Stand(shelf + Vector3.back * 1.1f, shelf);
            Self.GetComponent<PlayerInteractor>().GripLocked = true;
            Mark("film_at_shelf");
            yield return Until(() => Hands(Self).HasDrink, 5f, "film: a beer in the hand");
            Stand(AtShop(-.8f, -4.4f), AtShop(-2.4f, -5.7f));
            Mark("film_has_beer");
            yield return Gaze(host, () => Marked("host", "film_sip"), 15f);
            yield return Gaze(host, () => false, .8f);
            yield return Click();
            var health = Self.GetComponent<PlayerHealth>();
            yield return Until(() => health.Drinking && health.SipProgress > .4f, 4f, "film: the client drinks");
            Mark("film_sipping");
            yield return Gaze(host, () => Marked("host", "film_end") || InMenu(), 20f);
            yield return Wait(.8f);
        }
    }
}
