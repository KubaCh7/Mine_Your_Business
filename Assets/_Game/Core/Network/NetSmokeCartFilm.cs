using System;
using System.Collections;
using System.Linq;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // The film of the cart: a working day of two miners, from the shop to the quota board.
    //     -netsmoke host|client -cart -ores -film <folder> [-shots <folder>] -shift 100     (host with -nomonster)
    // The client buys the cart with one big stack and gets change, pushes it over the square, takes it to the cave,
    // digs an ore out and loads it, and brings the load home, where the board counts it. The host directs, as in the
    // day film, and stays near the client. The ores that join the load between two takes come from the host.
    public sealed partial class NetSmoke
    {
        private const int CartMoney = 1500;
        // In the train the client looks towards the second car over the cart, and the host looks back at both.
        private static readonly Vector3 CartSeat = new Vector3(-2.2f, 1.13f, 0f), CartWatch = new Vector3(-6.4f, 1.13f, .45f);

        // Free floor for a cart near a point of the cave, not where the camera stands.
        private static bool CartSpot(Vector3 actor, Vector3 rock, Vector3 camera, out Vector3 place)
        {
            foreach (float away in new[] { 1.7f, 2f, 2.4f, 2.9f })
                for (int i = 0; i < 16; i++)
                {
                    var from = actor + Quaternion.AngleAxis(i * 22.5f, Vector3.up) * Vector3.forward * away;
                    if (!Physics.Raycast(from + Vector3.up * 1.4f, Vector3.down, out var floor, 2.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                        floor.normal.y < .85f || Flat(floor.point, camera) < 1.5f || Flat(floor.point, rock) < 1.3f ||
                        Physics.CheckSphere(floor.point + Vector3.up * .85f, .62f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                        Physics.Linecast(actor + Vector3.up * 1.5f, floor.point + Vector3.up * .9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    place = floor.point;
                    return true;
                }
            place = default;
            return false;
        }

        // Where the camera sees both a miner and the cart in front of him, from the side.
        private static bool SideSpot(Vector3 actor, Vector3 cart, out Vector3 place)
        {
            var middle = (actor + cart) * .5f;
            var ahead = Vector3.ProjectOnPlane(cart - actor, Vector3.up).normalized;
            foreach (float away in new[] { 2.5f, 2.9f, 2.2f, 3.3f })
                foreach (float turn in new[] { 80f, -80f, 60f, -60f, 100f, -100f, 40f, -40f, 120f, -120f })
                {
                    var from = middle + Quaternion.AngleAxis(turn, Vector3.up) * ahead * away;
                    if (!Physics.Raycast(from + Vector3.up * 1.4f, Vector3.down, out var floor, 2.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                        Physics.CheckCapsule(floor.point + Vector3.up * .62f, floor.point + Vector3.up * 1.5f, .36f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    var eye = floor.point + Vector3.up * 1.65f;
                    bool Sees(Vector3 at) => !Physics.SphereCastAll(eye, .12f, at - eye, Vector3.Distance(eye, at) - .3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        .Any(h => h.distance > 0f && !(h.collider is CharacterController) && !h.collider.GetComponentInParent<Cart>());
                    if (!Sees(actor + Vector3.up * 1.2f) || !Sees(cart + Vector3.up * .95f)) continue;
                    place = floor.point + Vector3.up * .08f;
                    return true;
                }
            place = default;
            return false;
        }

        // Where the miner stands to load a cart: beside it, on his side.
        private static Vector3 LoadFrom(Vector3 cart, Vector3 miner) => cart + Vector3.ProjectOnPlane(miner - cart, Vector3.up).normalized * 1.25f;

        // The direction with the longest free way ahead of a cart, with room for its pusher behind it.
        private static float WayOut(Vector3 place, out float free)
        {
            float best = -1f, yaw = 0f;
            for (int i = 0; i < 24; i++)
            {
                float Free(float turn) => Physics.SphereCast(place + Vector3.up * 1.1f, .4f, Quaternion.Euler(0f, turn, 0f) * Vector3.forward, out var hit, 9f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.distance : 9f;
                float ahead = Free(i * 15f);
                if (Free(i * 15f + 180f) < 1.8f || ahead <= best) continue;
                best = ahead;
                yaw = i * 15f;
            }
            free = best;
            return yaw;
        }

        // Stands behind the cart and takes the handle.
        private IEnumerator TakeHandle(Cart cart)
        {
            StandAt(cart.transform.position - cart.transform.forward * (Cart.Ahead + .1f), cart.transform.position);
            yield return Gaze(() => HandleOf(cart), () => false, .8f);
            yield return PressE();
            Check(Hands(Self).Cart == cart, "film: the client has the cart in the hands");
        }

        private IEnumerator CartFilmHost()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Bill != null && Line != null && TheShop && AllGoods.Count == ShelfGoods, 90f, "film: two players and the shop");
            if (failed) yield break;
            menu = FindFirstObjectByType<CaveTest.NetMenu>();
            if (menu) menu.SampleAddress = SampleAddress;
            FindRange();
            var world = GameServices.World;
            Vector3 Client() => Mate(Self.position + Self.forward);
            Vector3 CartOrClient() => TheCart ? BasinOf(TheCart) : Client();
            yield return Wait(1.5f);

            // ---------- buying ----------
            // The money that a game starts with would lie on the change.
            yield return Until(() => Cash.Count > 0, 5f, "film: the starting money is there");
            foreach (var stack in Cash) stack.NetworkObject.Despawn(true);
            var money = Instantiate(OrePrefab(), Floor(AtShop(-.6f, -2.6f)) + Vector3.up * .3f, Quaternion.identity).GetComponent<OreItem>();
            money.ServerSetupCash(CartMoney);
            money.NetworkObject.Spawn(true);
            yield return Wait(1f);
            Write("MONEY " + money.NetworkObjectId);
            var shelf = TheShop.GetComponentInChildren<CartOffer>().transform.position;
            Stand(shelf - TheShop.transform.forward * 3f + TheShop.transform.right * 2.3f, shelf);
            Mark("film_order");
            yield return Until(() => Marked("client", "film_at_offer"), 10f, "film: the client stands at the shelf");
            yield return Say("A cart for the ore: $1370, cash only");
            Roll();
            Mark("film_order_go");
            yield return Gaze(Client, () => Marked("client", "film_ordered"), 12f);
            Cut();
            Stand(AtShop(3.2f, -3.8f), AtShop(-.4f, -.4f));
            yield return Until(() => Marked("client", "film_money"), 15f, "film: the client holds the money");
            if (failed) yield break;
            yield return Say("Give the cashier the stack, get the change back");
            Roll();
            Mark("film_pay");
            yield return Gaze(Client, () => TheCart, 10f);
            yield return Gaze(() => Cashier, () => false, 2.8f);
            yield return Snap("cartfilm_01_change");
            yield return Gaze(CartOrClient, () => false, 2.4f);
            yield return Snap("cartfilm_02_delivered");
            Cut();
            Check(TheCart && CashText == "130", "film: the cart is there and the change is $130 (" + CashText + ")");
            var cart = TheCart;
            if (!cart) yield break;

            // ---------- pushing ----------
            cart.NetworkObject.transform.rotation = Quaternion.LookRotation(throwWay);
            cart.ServerTeleport(Floor(throwFrom + throwWay * 1.6f));
            var side = Vector3.Cross(Vector3.up, throwWay);
            Stand(throwFrom + side * 2.8f + throwWay * 6.5f, throwFrom + throwWay * 1.5f);
            yield return Wait(1f);
            Mark("film_push");
            yield return Until(() => Marked("client", "film_has_cart"), 12f, "film: the client is at the cart");
            yield return Say("Hold the right button on the handle and push");
            Roll();
            Mark("film_push_go");
            yield return Gaze(CartOrClient, () => TheCart && Flat(TheCart.transform.position, throwFrom) > 6f, 9f);
            yield return Snap("cartfilm_03_pushing");
            yield return Gaze(CartOrClient, () => Marked("client", "film_pushed"), 6f);
            yield return Gaze(CartOrClient, () => false, .6f);
            Cut();

            // ---------- the ride ----------
            Line.Order(0);
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 10f, "film: the train stands at the platform");
            if (failed) yield break;
            yield return Wait(.6f);
            Seat(CartWatch);
            Mark("film_seat");
            yield return Gaze(CartOrClient, () => Stage(TrainStage.Leaving, true) && Age > .6f, 25f);
            Check(Stage(TrainStage.Leaving, true), "film: the train leaves");
            Check(world.InTrain(cart.transform.position), "film: the cart stands in the train");
            yield return Say("It rides along in the train");
            Roll();
            yield return Gaze(CartOrClient, () => false, 2.4f);
            yield return Snap("cartfilm_04_train");
            yield return Gaze(CartOrClient, () => false, 1.6f);
            Cut();
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && world.CaveReady && Veins.Placed, 150f, "film: the shift has begun");
            if (failed) yield break;

            // ---------- digging and loading ----------
            Vector3 camera = default, park = default, beside = default;
            float free = 0f;
            // The best rock has a long way out for the cart as well.
            var good = Veins.Places.Take(60).Where(p => CameraSpot(p.Stand, p.Spot.Position, out camera) && CartSpot(p.Stand, p.Spot.Position, camera, out park) &&
                                                       SideSpot(LoadFrom(park, p.Stand), park, out beside)).ToArray();
            var chosen = good.FirstOrDefault(p =>
            {
                CameraSpot(p.Stand, p.Spot.Position, out camera);
                CartSpot(p.Stand, p.Spot.Position, camera, out park);
                WayOut(park, out free);
                return free > 6.5f;
            });
            if (chosen.Stand == Vector3.zero) chosen = good.FirstOrDefault();
            Check(chosen.Stand != Vector3.zero, "film: found a rock with room for the cart and the camera");
            if (chosen.Stand == Vector3.zero) yield break;
            CameraSpot(chosen.Stand, chosen.Spot.Position, out camera);
            CartSpot(chosen.Stand, chosen.Spot.Position, camera, out park);
            cart.NetworkObject.transform.rotation = Quaternion.Euler(0f, WayOut(park, out free), 0f);
            SideSpot(LoadFrom(park, chosen.Stand), park, out beside);
            Write("FILMWAY " + Mathf.Clamp(free - 1.2f, 1.5f, 6.5f).ToString("0.0", Plain));
            cart.ServerTeleport(park + Vector3.up * .15f);
            StandAt(camera, chosen.Stand);
            Write("FILMROCK " + Numbers(chosen.Stand) + " " + Numbers(chosen.Spot.Position));
            Mark("film_rock");
            yield return Until(() => Marked("client", "film_at_rock"), 10f, "film: the client stands before the rock");
            yield return Wait(1f);
            yield return Say("Dig the ore out of the rock");
            Roll();
            Mark("film_dig");
            yield return Gaze(Client, () => Marked("client", "film_dug"), 20f);
            yield return Snap("cartfilm_05_dug");
            yield return Gaze(Client, () => false, .6f);
            Cut();
            yield return Until(() => Marked("client", "film_has_ore"), 15f, "film: the client holds the ore");
            if (failed) yield break;
            StandAt(beside, cart.transform.position);
            yield return Gaze(CartOrClient, () => false, .5f);
            yield return Say("Let go over the cart to load it. It holds six");
            Roll();
            Mark("film_load");
            yield return Gaze(CartOrClient, () => cart.Count > 0, 9f);
            yield return Gaze(CartOrClient, () => false, 3f);
            Cut();
            Check(cart.Count == 1, "film: the ore lies in the cart");
            // The rest of the shift.
            foreach (var (type, kg) in new[] { (GoldType, 8f), (DiamondType, 1.6f), (GoldType, 5f) })
                cart.ServerLoad(PutOre(type, kg, cart.transform.position + Vector3.up * 3f).GetComponent<OreItem>());
            yield return Wait(.6f);
            yield return Say("A few rocks later: the way back to the train");
            Mark("film_back");
            yield return Until(() => Marked("client", "film_cave_cart"), 12f, "film: the client has the cart");
            Roll();
            Mark("film_back_go");
            yield return Gaze(CartOrClient, () => false, 2.8f);
            yield return Snap("cartfilm_06_cave");
            yield return Gaze(CartOrClient, () => Marked("client", "film_cave_pushed"), 7f);
            yield return Gaze(CartOrClient, () => false, .4f);
            Cut();
            Seat(CartWatch);
            Mark("film_home");
            yield return Until(() => Marked("client", "film_parked"), 15f, "film: the cart is back in the train");
            yield return Gaze(CartOrClient, () => Stage(TrainStage.Leaving, false) && Age > .6f, Day.SecondsLeft + 60f);
            Check(Stage(TrainStage.Leaving, false) && world.InTrain(cart.transform.position), "film: the train goes home with the cart");
            yield return Say("Four ores ride home");
            Roll();
            yield return Gaze(CartOrClient, () => false, 2.2f);
            yield return Snap("cartfilm_07_home");
            yield return Gaze(CartOrClient, () => false, 1.6f);
            Cut();
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !world.CaveReady, Day.SecondsLeft + 120f, "film: the train is home");
            if (failed) yield break;
            yield return Wait(1.5f);
            Check(cart && cart.Count == 4, "film: the load is home (" + (cart ? cart.Load : "no cart") + ")");
            if (!cart) yield break;

            // ---------- the board ----------
            world.GetLobbyPlace(LobbyPlaces.QuotaBoard, out var board, out float yaw);
            var turn = Quaternion.Euler(0f, yaw, 0f);
            var front = Floor(board + turn * new Vector3(.4f, 0f, -5.6f));
            // The client pushes it the last metres, as far as the square is free behind it.
            float back = Physics.SphereCast(front + Vector3.up * 1.1f, .45f, turn * Vector3.back, out var wall, 7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? wall.distance : 7f;
            back = Mathf.Clamp(back - 2.4f, 0f, 3.4f);
            Write("FILMBOARD " + back.ToString("0.0", Plain));
            cart.NetworkObject.transform.rotation = turn;
            cart.ServerTeleport(Floor(front - turn * Vector3.forward * back));
            Stand(board + turn * new Vector3(-2.6f, 0f, -8.2f), front);
            yield return Wait(1f);
            Mark("film_board");
            yield return Until(() => Marked("client", "film_at_board"), 12f, "film: the client has the cart before the board");
            yield return Say("Home: the quota board counts what lies in the cart");
            Roll();
            Mark("film_board_go");
            yield return Gaze(CartOrClient, () => Marked("client", "film_before_board"), 7f);
            yield return Gaze(CartOrClient, () => false, .8f);
            yield return Gaze(() => board + Vector3.up * 3.2f, () => false, 2.4f);
            yield return Snap("cartfilm_08_board");
            yield return Gaze(() => board + Vector3.up * 3.2f, () => false, 1.6f);
            Cut();
            Check(Bill.Stash >= cart.Value && cart.Value > 0, "film: the board shows $" + Bill.Stash + ", the cart holds $" + cart.Value);
            Mark("film_end");
            yield return Wait(1.5f);
        }

        private IEnumerator CartFilmClient()
        {
            yield return Wait(3f);
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Bill != null && Line != null && TheShop, 30f, "film: the client stands in the lobby");
            if (failed) yield break;
            menu = FindFirstObjectByType<CaveTest.NetMenu>();
            if (menu) menu.SampleAddress = SampleAddress;
            FindRange();
            StartCoroutine(FollowCaptions());
            var shop = TheShop.transform;
            var hand = Self.GetComponent<PlayerInteractor>();

            // ---------- buying ----------
            yield return Until(() => Marked("host", "film_order"), 60f, "film: the first take");
            var offer = TheShop.GetComponentInChildren<CartOffer>().transform.position + Vector3.up * .18f;
            var near = offer - shop.forward * 3.3f;
            near.y = shop.position.y;
            Stand(near, offer);
            yield return Wait(.5f);
            Mark("film_at_offer");
            yield return Until(() => Marked("host", "film_order_go"), 10f, "film: the take at the shelf");
            yield return WalkTo(near + shop.forward * 2f);
            yield return Gaze(() => offer, () => false, 1.6f);
            yield return PressE(.8f);
            Check(Till.StartsWith("Total $1370"), "film: the cart is on the bill, the till says " + Till);
            yield return Gaze(() => Part<PixelPlate>(TheShop, "register").transform.position, () => false, 1.8f);
            Mark("film_ordered");
            hand.GripLocked = false;
            var money = Thing(Read("host", "MONEY"));
            Check(money, "film: the client sees the stack");
            if (!money) yield break;
            var beside = money.transform.position - shop.forward * 1.1f;
            Stand(beside, money.transform.position);
            yield return TakeUp(money, "the stack");
            var counter = Cashier - shop.forward * 2.6f;
            Stand(counter, Cashier);
            yield return Wait(.5f);
            Mark("film_money");
            yield return Until(() => Marked("host", "film_pay"), 10f, "film: the take at the counter");
            var close = Cashier - shop.forward * 1.5f;
            close.y = shop.position.y;
            yield return WalkTo(close);
            yield return Gaze(() => Cashier, () => false, .8f);
            yield return PressE();
            hand.GripLocked = false;
            yield return Until(() => TheCart, 4f, "film: the cart is delivered");
            if (failed) yield break;
            yield return Gaze(() => Part<Transform>(TheShop, "changeSpot").position, () => Cash.Count > 0, 2f);
            yield return Gaze(() => Cash.Count > 0 ? Cash[0].transform.position + Vector3.up * .04f : Cashier, () => false, 2.4f);
            var cart = TheCart;
            yield return Gaze(() => BasinOf(cart), () => Marked("host", "film_push"), 20f);

            // ---------- pushing ----------
            yield return Wait(.3f);
            StandAt(cart.transform.position - cart.transform.forward * (Cart.Ahead + .1f), cart.transform.position);
            yield return Grab();
            Mark("film_has_cart");
            yield return Until(() => Marked("host", "film_push_go"), 10f, "film: the take with the cart");
            yield return TakeHandle(cart);
            var from = Self.position;
            var way = cart.transform.forward;
            yield return Gaze(() => from + way * 9f + Vector3.up * .5f, () => false, .7f);
            Walk(true);
            for (float end = Time.realtimeSinceStartup + 8f; Time.realtimeSinceStartup < end && Flat(Self.position, from) < 15f;) yield return null;
            Walk(false);
            Mark("film_pushed");

            // ---------- the ride ----------
            yield return Until(() => Marked("host", "film_seat"), 60f, "film: the train is here");
            if (failed) yield break;
            Seat(CartSeat);
            yield return Wait(.8f);
            yield return LetGo(.5f);
            yield return Gaze(() => BasinOf(cart), () => Marked("host", "film_rock"), 240f);
            if (!Marked("host", "film_rock")) yield break;

            // ---------- digging and loading ----------
            var part = Read("host", "FILMROCK").Split(' ');
            var stand = Parse(string.Join(" ", part.Take(3)));
            var rock = Parse(string.Join(" ", part.Skip(3)));
            var deposit = Spawned<IOreDeposit>().OrderBy(d => Vector3.Distance(((Component)d).transform.position, rock)).First();
            StandAt(stand, rock);
            yield return Wait(.4f);
            yield return Tap(Key.Digit1);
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
            }
            yield return Wait(.9f);
            var ore = Spawned<ICargo>().FirstOrDefault(c => !before.Contains(c));
            Check(ore != null, "film: the ore fell out");
            if (ore == null) yield break;
            var thing = (Component)ore;
            yield return Gaze(() => thing.transform.position, () => false, 1.8f);
            Mark("film_dug");
            hand.GripLocked = true;
            for (int i = 0; i < 6 && !ore.IsCarried; i++)
            {
                if (i == 3 && Beside(thing.transform.position, out var place)) GameServices.LocalBody.Teleport(place, 0f);
                LookAt(thing.transform.position);
                yield return Wait(.3f);
                yield return RightClick();
                yield return Wait(.6f);
            }
            Check(ore.IsCarried, "film: the client carries the ore");
            Mark("film_has_ore");
            yield return Until(() => Marked("host", "film_load"), 15f, "film: the loading");
            if (Flat(Self.position, cart.transform.position) > 1.5f) yield return WalkTo(LoadFrom(cart.transform.position, Self.position));
            yield return Gaze(() => BasinOf(cart) + Vector3.up * .1f, () => false, 1.2f);
            yield return LetGo(.8f);
            yield return Gaze(() => BasinOf(cart), () => Marked("host", "film_back"), 15f);

            // ---------- back ----------
            yield return TakeHandle(cart);
            var start = Self.position;
            var ahead = cart.transform.forward;
            float far = float.Parse(Read("host", "FILMWAY"), Plain);
            yield return Gaze(() => BasinOf(cart), () => false, .8f);
            Mark("film_cave_cart");
            yield return Until(() => Marked("host", "film_back_go"), 10f, "film: the way back");
            yield return Gaze(() => BasinOf(cart), () => false, .9f);
            yield return Gaze(() => start + ahead * 6f + Vector3.up * .6f, () => false, .6f);
            Walk(true);
            for (float end = Time.realtimeSinceStartup + 5f; Time.realtimeSinceStartup < end && Flat(Self.position, start) < far;) yield return null;
            Walk(false);
            Mark("film_cave_pushed");
            yield return Until(() => Marked("host", "film_home"), 15f, "film: back to the train");
            Seat(CartSeat);
            yield return Wait(.8f);
            yield return LetGo(.5f);
            Mark("film_parked");
            yield return Gaze(() => BasinOf(cart), () => Marked("host", "film_board"), Day.SecondsLeft + 150f);
            if (!Marked("host", "film_board")) yield break;

            // ---------- the board ----------
            yield return Wait(.3f);
            yield return TakeHandle(cart);
            Mark("film_at_board");
            GameServices.World.GetLobbyPlace(LobbyPlaces.QuotaBoard, out var board, out _);
            yield return Until(() => Marked("host", "film_board_go"), 10f, "film: the take before the board");
            var square = Self.position;
            var there = cart.transform.forward;
            float rest = float.Parse(Read("host", "FILMBOARD"), Plain);
            yield return Gaze(() => square + there * 8f + Vector3.up * .9f, () => false, .6f);
            Walk(true);
            for (float end = Time.realtimeSinceStartup + 5f; Time.realtimeSinceStartup < end && Flat(Self.position, square) < rest;) yield return null;
            Walk(false);
            Mark("film_before_board");
            yield return Gaze(() => BasinOf(cart), () => false, 1.2f);
            yield return Gaze(() => board + Vector3.up * 3.2f, () => Marked("host", "film_end") || InMenu(), 20f);
            yield return Wait(.8f);
        }
    }
}
