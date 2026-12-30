using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Core
{
    // The film of the joint game: shop, train, cave, monster and storage rack in one working day.
    //     -netsmoke host|client -shop -film <folder> [-shots <folder>] -shift 70
    // The client buys a beer, the host tries to leave without paying, the beer rides along in the train, the monster
    // waits in the cave, the client misses the train, and at home the goods of both lie on the rack. The host directs,
    // as in the day film. The players walk and press E through the simulated keyboard; between takes they are placed
    // by hand.
    public sealed partial class NetSmoke
    {
        private static Vector3 AtShop(float x, float z) => TheShop.transform.TransformPoint(new Vector3(x, 0f, z));

        // Walks up to a point of the shop or the rack and looks at it.
        private IEnumerator StepUp(Vector3 point, Transform front, float seconds = 1f)
        {
            var stand = point - front.forward * 1.25f;
            stand.y = front.position.y;
            yield return WalkTo(stand);
            yield return Gaze(() => point, () => false, seconds);
        }

        // Presses the button of the hint as soon as the game offers something, and writes down what it offered. A thing
        // taken with the right button stays in the hand until LetGo.
        private IEnumerator PressE(float after = .7f)
        {
            var interactor = Self.GetComponent<PlayerInteractor>();
            for (float end = Time.realtimeSinceStartup + 2f; Time.realtimeSinceStartup < end && Part<string>(interactor, "prompt") == null;) yield return null;
            interactor.GripLocked = true;
            string button = Part<string>(interactor, "key");
            Step("film: " + button + " on \"" + (Part<string>(interactor, "prompt") ?? "nothing") + "\"" + (GameServices.LocalBody.UseTaken ? ", the world wants E here" : ""));
            if (button == "RMB") yield return RightClick();
            else yield return Tap(Key.E);
            yield return Wait(after);
        }

        private IEnumerator RightClick()
        {
            Pressed("RMB");
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer }.WithButton(MouseButton.Right));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer });
            yield return null;
            yield return null;
        }

        private IEnumerator LetGo(float after)
        {
            Self.GetComponent<PlayerInteractor>().GripLocked = false;
            yield return Wait(after);
        }

        // The nearest cave spot with nothing at all between it and the monster, not even a shed or a barrel.
        private static bool Clear(NetworkObject monster, out Vector3 place)
        {
            place = default;
            float best = float.MaxValue;
            var target = monster.transform.position + Vector3.up * .3f;
            foreach (var spot in GameServices.World.CaveSpots)
            {
                var eye = spot.Position + Vector3.up * 1.6f;
                float away = Vector3.Distance(eye, target);
                if (away < 7f || away > 20f || away >= best) continue;
                if (Physics.SphereCastAll(eye, .5f, target - eye, away, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Any(h => h.distance > 0f && h.distance < away - 1.2f && h.collider.GetComponentInParent<NetworkObject>() != monster)) continue;
                best = away;
                place = spot.Position;
            }
            return best < float.MaxValue;
        }

        private IEnumerator ShopFilmHost()
        {
            GameEvents.PlayerDied += info => deaths.Add(info);
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Until(() => Players == 2 && Day != null && Line != null && TheShop && TheRack && AllGoods.Count == ShelfGoods, 90f, "film: two players, the shop and its goods");
            if (failed) yield break;
            menu = FindFirstObjectByType<CaveTest.NetMenu>();
            if (menu) menu.SampleAddress = SampleAddress;
            var world = GameServices.World;
            var shop = TheShop.transform;
            var middle = AtShop(0f, .6f) + Vector3.up * 1.4f;
            yield return Wait(1.5f);

            // ---------- the lobby ----------
            Stand(AtShop(-4.4f, -5.6f), middle);
            Mark("film_open");
            yield return Wait(1.2f);
            yield return Say("One game now: shop, storage rack, train, cave and monster");
            Roll();
            yield return Gaze(() => middle, () => false, 2.2f);
            yield return Snap("onegame_01_shop_in_lobby");
            yield return Gaze(() => TheRack.transform.position + Vector3.up * 1.1f, () => false, 2.2f);
            Cut();

            // ---------- shopping ----------
            Stand(AtShop(3.4f, -3.4f), middle);
            yield return Wait(.8f);
            yield return Say("Take it from the shelf, put it on the counter, pay the cashier");
            Mark("film_buy");
            Roll();
            Func<Vector3> buyer = () => Other() != null ? (Other().Body.position + Vector3.up * 1.2f + Cashier) * .5f : middle;
            yield return Gaze(buyer, () => Marked("client", "film_counter"), 14f);
            yield return Gaze(() => Cashier, () => false, 1f);
            Fund(40);
            yield return Gaze(() => Cashier, () => Marked("client", "film_paid"), 8f);
            yield return Gaze(() => Cashier, () => false, .6f);
            yield return Snap("onegame_02_client_paid");
            yield return Gaze(buyer, () => Marked("client", "film_bought"), 8f);
            Cut();
            Check(Till == "Total $0 / Paid in $0", "film: the client paid for its beer, the till says " + Till);

            // ---------- the thief ----------
            var strange = OnShelf(Unknown);
            yield return StepUp(strange.transform.position, shop, .4f);
            yield return Say("Walk off without paying and it goes back to the shelf");
            Roll();
            yield return Gaze(() => strange.transform.position, () => false, .5f);
            yield return PressE();
            Check(InHand == strange, "film: the host holds the unpaid ???");
            yield return WalkTo(AtShop(-1f, -7.9f));
            yield return Gaze(() => Cashier + Vector3.up * .4f, () => false, 1.6f);
            yield return Snap("onegame_03_pay_first");
            yield return Gaze(() => Cashier + Vector3.up * .4f, () => false, .9f);
            Cut();
            Check(!InHand && Bubble.StartsWith(ThiefLine), "film: it is back on its shelf, the cashier says " + Bubble);

            // Off camera: the host buys a vodka and brings it along.
            var vodka = OnShelf(Vodka);
            yield return StepUp(vodka.transform.position, shop);
            yield return PressE();
            yield return StepUp(Cashier, shop);
            yield return PressE(1f);
            Fund(60);
            yield return Wait(1f);
            var paid = OnCounter(Vodka, true);
            if (paid) yield return StepUp(paid.transform.position, shop);
            yield return PressE();
            Check(InHand == vodka && vodka.IsPaid, "film: the host holds a paid vodka");

            // ---------- the train ----------
            if (Lairs) Lairs.AtOnce = true;
            Line.Order(0);
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 8f, "film: the train stands at the platform");
            if (failed) yield break;
            yield return Wait(1f);
            Check(Seat(new Vector3(ClientSeat.x + 2.2f, ClientSeat.y, ClientSeat.z)), "film: the host stands beside the client in the car");
            yield return Until(() => Stage(TrainStage.Leaving, true) && Age > .8f, 20f, "film: the train leaves");
            caption = "";
            yield return Say("Bought goods come along. Put one down and it rides on the floor");
            Mark("film_putdown");
            Roll();
            Func<Vector3> floor = () => Other() != null ? Other().Body.position + (Self.position - Other().Body.position) * .3f + Vector3.up * .5f : middle;
            yield return Gaze(floor, () => false, 3f);
            yield return Snap("onegame_04_beer_in_the_train");
            yield return Gaze(floor, () => !Stage(TrainStage.Leaving, true), 1.2f);
            Cut();

            // ---------- the cave ----------
            yield return Until(() => Stage(TrainStage.Arriving, true) && Age >= world.TrainSeconds(TrainStage.Arriving) - 2.4f || Stage(TrainStage.Waiting, true), 90f, "film: the train rolls into the cave");
            if (failed) yield break;
            yield return Say("The cave is built where the lobby stood. The shop stays at home");
            Roll();
            yield return Watch(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && Age >= 1.2f, 8f);
            if (Beside(HostSeat.x, out var platform))
            {
                yield return WalkTo(Aisle(HostSeat.x));
                yield return WalkTo(platform);
            }
            yield return Snap("onegame_05_cave");
            Cut();
            CheckGone("film");

            // ---------- the monster ----------
            var monster = Lairs.Current;
            Check(monster, "film: a monster waits in the cave");
            if (monster)
            {
                Func<Vector3> beast = () => monster ? monster.transform.position + Vector3.up * .2f : Vector3.zero;
                if (!Clear(monster, out var place) && !Watchpoint(beast(), new List<Vector3>(), out place)) Step("film: no free line to the monster");
                StandAt(place, beast());
                yield return Wait(1f);
                yield return Say("The monster waits far from the train. It hunts by sound");
                // Something falls halfway: the monster comes out to look.
                var crash = Vector3.Lerp(place, beast(), .45f);
                Roll();
                for (int i = 0; i < 2; i++)
                {
                    GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.ItemDrop, Radius = 30f, Position = crash, SourceClientId = NetworkManager.Singleton.LocalClientId });
                    yield return Gaze(beast, () => false, 2f);
                }
                yield return Snap("onegame_06_monster");
                yield return Gaze(beast, () => false, 1f);
                Cut();
            }
            Check(Seat(HostSeat), "film: the host is back in the first car");
            yield return Until(() => Day.SecondsLeft <= 1.4f || !Stage(TrainStage.Waiting, true), 120f, "film: the shift is over");
            yield return Say("The client misses the train and dies, with the beer in its hands");
            Roll();
            yield return Watch(() => Stage(TrainStage.Leaving, false) && Age >= 3.6f, 14f);
            Cut();
            Check(deaths.Count == 1, "film: the client was left behind");

            // ---------- home ----------
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !world.CaveReady, 90f, "film: the train is home");
            if (failed) yield break;
            yield return Wait(1.5f);
            var rack = TheRack.transform;
            var shelf = rack.position + Vector3.up * 1.1f;
            Stand(rack.TransformPoint(new Vector3(-2f, 0f, -4f)), shelf);
            yield return Wait(.8f);
            yield return Say("At home the crew's goods wait on the storage rack");
            Roll();
            yield return WalkTo(rack.TransformPoint(new Vector3(-.6f, 0f, -1.9f)));
            var middleOfGoods = RackGoods.Count > 0 ? RackGoods.Aggregate(Vector3.zero, (sum, g) => sum + g.transform.position) / RackGoods.Count : shelf;
            yield return Gaze(() => middleOfGoods, () => false, 2.4f);
            yield return Snap("onegame_07_rack");
            yield return Gaze(() => middleOfGoods, () => false, .8f);
            Cut();
            Check(RackGoods.Count == 2, "film: beer and vodka lie on the rack (" + RackGoods.Count + ")");

            // Sleep first, so that the night does not take the host away from the rack.
            ((DayManager)Day).ServerSleepNow();
            yield return Until(() => Day.Phase == DayPhase.Lobby && GameServices.Night.Part == NightPart.None, NightOver, "film: the crew has slept");
            yield return Wait(.5f);
            Stand(rack.TransformPoint(new Vector3(2.6f, 0f, -3.4f)), shelf);
            Line.Order(0);
            yield return Until(() => Other() != null && Other().IsAlive, 5f, "film: the client lives again");
            yield return Wait(.6f);
            yield return Say("The next order brings the dead back, and the beer is still there");
            Mark("film_again");
            Roll();
            yield return Gaze(() => Other() != null ? Other().Body.position + Vector3.up * 1.2f : shelf, () => Marked("client", "film_back"), 12f);
            yield return Gaze(() => Other() != null ? Other().Body.position + Vector3.up * 1.2f : shelf, () => false, 1.2f);
            yield return Snap("onegame_08_beer_again");
            Cut();
            Mark("film_end");
            yield return Wait(1.5f);
        }

        private IEnumerator ShopFilmClient()
        {
            yield return Wait(3f);
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null && TheShop && TheRack && AllGoods.Count == ShelfGoods, 30f, "film: the client sees the shop");
            if (failed) yield break;
            menu = FindFirstObjectByType<CaveTest.NetMenu>();
            if (menu) menu.SampleAddress = SampleAddress;
            StartCoroutine(FollowCaptions());
            var shop = TheShop.transform;
            var middle = AtShop(0f, .6f) + Vector3.up * 1.4f;

            // ---------- the lobby and shopping ----------
            Stand(AtShop(.6f, -4.6f), middle);
            yield return Gaze(() => middle, () => Marked("host", "film_buy"), 60f);
            var beer = OnShelf(Beer);
            yield return StepUp(beer.transform.position, shop, .8f);
            yield return PressE();
            Check(InHand == beer, "film: the client holds the beer");
            yield return StepUp(Cashier, shop, .6f);
            yield return PressE(1.1f);
            Mark("film_counter");
            yield return Snap("onegame_02b_on_the_counter_client");
            yield return Until(() => beer.IsPaid, 6f, "film: the beer is paid");
            Mark("film_paid");
            var bubble = Part<GameObject>(TheShop, "speechBubble").transform;
            yield return Gaze(() => bubble.position, () => false, 1f);
            yield return Snap("onegame_02c_cashier_client");
            yield return Gaze(() => beer.transform.position, () => false, 1.2f);
            yield return PressE(.9f);
            Mark("film_bought");
            Check(InHand == beer && beer.IsPaid, "film: the client holds its paid beer");
            // Aside, with a view of the cashier.
            yield return WalkTo(AtShop(3f, -3.2f));
            yield return Gaze(() => Cashier + Vector3.up * .4f, () => Stage(TrainStage.Boarding, true), 60f);

            // ---------- the train ----------
            yield return Wait(1f);
            Check(Seat(ClientSeat), "film: the client stands in the car");
            var car = TrainFloor;
            yield return Until(() => Marked("host", "film_putdown"), 40f, "film: the train is moving");
            Func<Vector3> ground = () => Self.position + car.right * 1.8f + Vector3.up * .5f;
            yield return Gaze(ground, () => false, .9f);
            yield return LetGo(.3f);
            yield return Gaze(() => beer.transform.position, () => Stage(TrainStage.Waiting, true) && Age > 1f, 60f);
            yield return Until(() => beer.Available, 5f, "film: the beer can be taken again");
            // Every gaze starts level, and the beer stands close to the feet.
            yield return Gaze(() => beer.transform.position, () => false, 1.3f);
            yield return PressE();
            Check(InHand == beer, "film: the client took its beer from the floor of the train");
            Check(Beside(ClientSeat.x, out var outside), "film: found the cave platform beside the train");
            yield return WalkTo(Aisle(ClientSeat.x));
            yield return WalkTo(outside);
            yield return Watch(() => Stage(TrainStage.Leaving, false) && Age > 1.5f, 120f);
            yield return Snap("onegame_06b_left_behind_client");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !GameServices.World.CaveReady, 90f, "film: the client's machine came home");

            // ---------- the next day ----------
            yield return Until(() => SelfAlive, 60f, "film: the client lives again");
            var rack = TheRack.transform;
            Stand(rack.TransformPoint(new Vector3(-1.4f, 0f, -4.4f)), rack.position);
            yield return Until(() => Marked("host", "film_again"), 10f, "film: the last take");
            beer = RackGoods.FirstOrDefault(g => g.ItemId == Beer);
            Check(beer, "film: the beer lies on the rack");
            if (beer)
            {
                yield return StepUp(beer.transform.position, rack, .7f);
                yield return PressE();
                Check(InHand == beer, "film: the client holds its beer again");
            }
            Mark("film_back");
            yield return Until(() => Marked("host", "film_end") || InMenu(), 20f, "film: the host finished");
            yield return Wait(.8f);
        }
    }
}
