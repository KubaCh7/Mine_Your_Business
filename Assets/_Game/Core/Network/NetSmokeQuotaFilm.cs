using System;
using System.Collections;
using System.Linq;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // The film of one quota, cut down to about a minute.
    //     -netsmoke host|client -quota -film <folder> [-shots <folder>] -shift 60     (host with -nomonster)
    // Ore lies in the lobby and the board counts it. After three trips off camera the client puts a diamond into the
    // intake and pays with E, the change falls out of the pipe, and the client takes a stack of it to the shop.
    // The host directs, as in the day film. Between takes the players are put in place by hand.
    public sealed partial class NetSmoke
    {
        // Looks at a thing on the floor and takes it. It stays in the hands until LetGo.
        private IEnumerator TakeUp(NetworkObject thing, string what)
        {
            yield return Gaze(() => thing.transform.position, () => false, 1.1f);
            yield return PressE();
            Check(HasInHand(thing), "film: the client holds " + what);
        }

        // The other player from the chest up, or a fixed point while there is none.
        private Vector3 Mate(Vector3 otherwise) => Other() != null ? Other().Body.position + Vector3.up * 1.1f : otherwise;

        private IEnumerator QuotaFilmHost()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Bill != null && TheShop, 90f, "film: two players and the quota");
            if (failed) yield break;
            menu = FindFirstObjectByType<CaveTest.NetMenu>();
            if (menu) menu.SampleAddress = SampleAddress;
            var world = GameServices.World;
            world.GetLobbyPlace(LobbyPlaces.QuotaBoard, out var board, out float yaw);
            Vector3 screen = BoardMiddle(board), ahead = BoardFloor(board, yaw, 11f, -3f);

            // ---------- the ore and the board ----------
            var gold = PutOre(GoldType, 10f, OreOnSquare);
            PutOre(GoldType, 5f, OreOnSquare + new Vector3(-1.1f, 0f, .7f));
            yield return Wait(1.5f);
            Stand(ahead, board);
            Mark("film_ore");
            yield return Wait(1f);
            yield return Say("The ore the crew brings home counts towards the quota");
            Roll();
            yield return Gaze(() => screen, () => false, 2.5f);
            var gem = PutOre(DiamondType, 1830f / 620f, OreOnSquare + new Vector3(1.2f, .4f, .2f));
            yield return Gaze(() => screen, () => false, 4f);
            yield return Snap("film_01_board");
            Cut();

            for (int trip = 1; trip <= 3; trip++)
            {
                yield return QuickTrip(trip);
                if (failed) yield break;
            }

            // ---------- the intake ----------
            foreach (var ore in Spawned<OreItem>().Where(o => o.NetworkObject != gem && o != gold.GetComponent<OreItem>())) ore.ServerTeleport(world.Intake + Vector3.up);
            yield return Until(() => Bill.Open && Bill.Earned == 300, 6f, "film: the first ore is in");
            // The lift comes down by itself for whoever is in the room without it.
            Below(new Vector3(-2.7f, 0f, 24.4f), new Vector3(0f, 1f, 27.5f));
            yield return Until(() => Mathf.Abs(world.LiftLevel - LiftBottom) < .02f, 40f, "film: the lift is at the bottom");
            gem.GetComponent<ICargo>().ServerTeleport(Room + new Vector3(-.6f, .5f, 22.2f));
            yield return Wait(1f);
            Step("film: the diamond is at " + Text(gem.transform.position) + ", it can be picked up " + gem.GetComponent<OreItem>().CanPickUp);
            Write("FILM gem " + gem.NetworkObjectId);
            Mark("film_gem");
            yield return Until(() => Marked("client", "film_ready"), 15f, "film: the client holds the diamond");
            yield return Say("After the third trip the boss takes the ore");
            Mark("film_drop");
            Roll();
            yield return Gaze(() => Mate(world.Intake), () => Bill.Earned == 2130, 5f);
            // The client did not get hold of the diamond: it goes in without the hand, so that the rest of the film can be played.
            if (Bill.Earned != 2130)
            {
                Step("film: the diamond is put in by the host, it was at " + Text(gem.transform.position));
                gem.GetComponent<ICargo>().ServerTeleport(world.Intake + Vector3.up);
                yield return Gaze(() => Mate(world.Intake), () => Bill.Earned == 2130, 4f);
            }
            Check(Bill.Earned == 2130, "film: the diamond fell into the intake (" + BillText + ")");
            yield return Gaze(() => world.Intake, () => false, 1.6f);
            yield return Snap("film_02_intake");
            Cut();

            // ---------- paying, and the change ----------
            Below(new Vector3(2.6f, .25f, 4.2f), new Vector3(1.2f, 4.2f, -5f));
            yield return Wait(.6f);
            yield return Say("Enough is in: press E to pay. The change comes out of the pipe");
            Mark("film_pay");
            Roll();
            yield return Gaze(() => Room + new Vector3(1f, 4.2f, -5f), () => Cash.Count > 0, 8f);
            yield return Gaze(() => Room + new Vector3(.6f, 2.6f, -3f), () => Bill.Change == 0, 6f);
            yield return Snap("film_03_pipe");
            yield return Gaze(() => Cash.Count > 0 ? Cash[0].transform.position : Room, () => false, 2.4f);
            Cut();
            Check(Bill.Paid && string.Join(" ", Cash.Select(c => c.Amount)) == "500 500 130", "film: paid, the stacks are " + string.Join(" ", Cash.Select(c => c.Amount)));
            if (Cash.Count == 0) yield break;

            // ---------- a stack in the hands ----------
            var stack = Cash[0].NetworkObject;
            Write("FILM cash " + stack.NetworkObjectId);
            Mark("film_cash");
            yield return Until(() => Marked("client", "film_beside"), 15f, "film: the client stands beside the cash");
            yield return Say("Full stacks hold $500. They are carried by hand");
            Mark("film_take");
            Roll();
            yield return Gaze(() => Mate(stack.transform.position), () => Marked("client", "film_has"), 8f);
            yield return Gaze(() => Mate(stack.transform.position), () => false, 1.6f);
            yield return Snap("film_04_cash");
            Cut();

            // ---------- the lift ----------
            yield return Say("The lift takes the crew and the cash back up");
            Roll();
            GameServices.Lift.Send(0f);
            Vector3 Rider() => Mate(world.Intake);
            yield return Gaze(Rider, () => false, 4.5f);
            yield return Snap("film_05_lift");
            Cut();
            yield return Until(() => world.LiftLevel > -7f, 40f, "film: the lift is nearly up");
            Roll();
            yield return Gaze(Rider, () => Mathf.Abs(world.LiftLevel) < .01f, 10f);
            yield return Gaze(Rider, () => false, 1.2f);
            Cut();
            Check(Hands(Other().Body).Holding, "film: the client still holds the cash on the square");

            // ---------- the shop ----------
            int stacks = Cash.Count;
            TheShop.ServerHandover(OnShelf(Whisky));
            Stand(AtShop(2.8f, -2.6f), AtShop(0f, 0f));
            Mark("film_shop");
            yield return Until(() => Marked("client", "film_atshop"), 15f, "film: the client is at the shop with the cash");
            yield return Say("The cashier takes the stack and gives change");
            Mark("film_spend");
            Roll();
            yield return Gaze(() => (Mate(Cashier) + Cashier) * .5f, () => Cash.Any(c => c.Amount == 410), 10f);
            Check(Cash.Any(c => c.Amount == 410) && Cash.Count == stacks, "film: $500 for a whisky, $410 change");
            yield return Gaze(() => Cashier, () => false, 2f);
            yield return Snap("film_06_shop");
            Cut();

            // ---------- the next quota ----------
            Stand(ahead, board);
            yield return Wait(.5f);
            yield return Say("The next quota is higher");
            Mark("film_next");
            Roll();
            yield return Gaze(() => screen, () => false, 4.5f);
            yield return Snap("film_07_next");
            Cut();
            Mark("film_end");
            yield return Wait(1.5f);
        }

        private IEnumerator QuotaFilmClient()
        {
            yield return Wait(3f);
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Bill != null && TheShop, 30f, "film: the client stands in the lobby");
            if (failed) yield break;
            menu = FindFirstObjectByType<CaveTest.NetMenu>();
            if (menu) menu.SampleAddress = SampleAddress;
            StartCoroutine(FollowCaptions());

            // ---------- the ore ----------
            yield return Until(() => Marked("host", "film_ore"), 60f, "film: the ore lies on the square");
            Stand(OreOnSquare + new Vector3(.2f, 0f, 3f), OreOnSquare);
            yield return Gaze(() => OreOnSquare + Vector3.down * .4f, () => Marked("host", "film_gem"), 400f);

            // ---------- the intake ----------
            yield return Until(() => Marked("host", "film_gem"), 5f, "film: the diamond waits in the boss's room");
            var gem = Thing(Read("host", "FILM gem"));
            Check(gem, "film: the client sees the diamond");
            if (!gem) yield break;
            Below(gem.transform.position - Room + new Vector3(0f, -(gem.transform.position.y - Room.y), -1.2f), new Vector3(0f, 1f, 28f));
            yield return Wait(.5f);
            Step("film: the client sees the diamond at " + Text(gem.transform.position) + ", it can be picked up " + gem.GetComponent<OreItem>().CanPickUp + ", the client is at " + Text(Self.position));
            for (int i = 0; i < 3 && !HasInHand(gem); i++) yield return TakeUp(gem, "the diamond");
            Mark("film_ready");
            yield return Until(() => Marked("host", "film_drop"), 15f, "film: the take with the intake");
            yield return WalkTo(Room + new Vector3(0f, 0f, 27.3f));
            yield return Gaze(() => Room + new Vector3(0f, .9f, 28.5f), () => false, .9f);
            yield return LetGo(.2f);
            Vector3 Sign() => Room + new Vector3(0f, .6f, 28.1f);
            yield return Gaze(Sign, () => Marked("host", "film_pay"), 20f);
            yield return Gaze(Sign, () => false, .8f);
            yield return Until(() => GameServices.LocalBody.UseTaken, 3f, "film: the intake offers E");
            yield return Tap(Key.E);
            yield return Until(() => Bill.Paid, 4f, "film: paid with E");
            yield return Gaze(Sign, () => Marked("host", "film_cash"), 30f);

            // ---------- the cash ----------
            yield return Until(() => Marked("host", "film_cash"), 5f, "film: the cash lies on the lift");
            var stack = Thing(Read("host", "FILM cash"));
            Check(stack, "film: the client sees the cash");
            if (!stack) yield break;
            var at = Vector3.ProjectOnPlane(stack.transform.position - Room, Vector3.up);
            Below(at + new Vector3(0f, .25f, 2.6f), at);
            yield return Wait(.6f);
            Mark("film_beside");
            yield return Until(() => Marked("host", "film_take"), 15f, "film: the take with the cash");
            yield return WalkTo(Room + at + new Vector3(0f, 0f, 1.1f));
            yield return TakeUp(stack, "the cash");
            Mark("film_has");
            yield return Gaze(() => Room + new Vector3(0f, 1.2f, 12f), () => Marked("host", "film_shop"), 70f);

            // ---------- the shop ----------
            var shop = TheShop.transform;
            var counter = Part<Transform[]>(TheShop, "counterSpots")[1].position;
            Stand(counter - shop.forward * 6f, counter);
            yield return Wait(.6f);
            Check(HasInHand(stack), "film: the cash came along to the shop");
            Mark("film_atshop");
            yield return Until(() => Marked("host", "film_spend"), 15f, "film: the take at the shop");
            var close = counter - shop.forward * .9f;
            close.y = shop.position.y;
            yield return WalkTo(close);
            yield return Gaze(() => counter, () => false, 1f);
            Check(Prompt == "Put on the counter", "film: at the counter the hint says \"" + Prompt + "\"");
            yield return LetGo(.6f);
            yield return Gaze(() => Cashier, () => Marked("host", "film_next"), 15f);
            GameServices.World.GetLobbyPlace(LobbyPlaces.QuotaBoard, out var board, out _);
            yield return Gaze(() => BoardMiddle(board), () => Marked("host", "film_end") || InMenu(), 20f);
            yield return Wait(.8f);
        }
    }
}
