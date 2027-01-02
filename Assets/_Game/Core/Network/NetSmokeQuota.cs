using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // The quota test of NetSmoke: two quotas with three trips each, the second one is not paid.
    //     -netsmoke host|client -quota [-shift <seconds>] [-shots <folder>]     (host with -nomonster)
    // Quota 1: ore for $2730 lies in the lobby, one piece of it on the closed intake. The trips are short, because the
    // host kills everybody in the cave. After the third one the intake opens. The client is refused while money is
    // short, then the rest goes in and the client pays with E. The pipe has to give 3 stacks of $500 and one of $230,
    // and all of them lie on the lift. The client carries one, one buys credit in the shop, the lift takes the others up.
    // Quota 2: nothing is paid. Ordering a train ends the game, and the next order starts a new one with an empty lobby.
    public sealed partial class NetSmoke
    {
        private const int GoldType = 15, DiamondType = 23;
        private static readonly Vector3 Room = new Vector3(0f, LiftBottom, 0f);
        private bool quotaRun, billRun;
        private int quotaSteps;

        private static IQuotaState Bill => GameServices.Quota;
        private static QuotaManager Purse => Day is DayManager manager ? manager.GetComponent<QuotaManager>() : null;
        private static List<OreItem> Cash => Spawned<OreItem>().Where(o => o.Amount > 0).OrderByDescending(o => o.Amount).ToList();
        private static string BillText => Bill == null ? "none" : "target " + Bill.Target + " earned " + Bill.Earned + " stash " + Bill.Stash +
                                                                  " days " + Bill.DaysLeft + " open " + Bill.Open + " paid " + Bill.Paid + " change " + Bill.Change;

        // The host says what it reads, and the client has to read the same.
        private IEnumerator SameBill(string what, string expected)
        {
            int step = quotaSteps++;
            if (Host)
            {
                yield return Until(() => BillText == expected, 6f, "quota " + what + ": " + expected);
                if (BillText != expected) Step("  it reads " + BillText);
                Write("BILL " + step + " " + BillText);
                yield return Until(() => Marked("client", "bill" + step), 40f, "quota " + what + ": the client has compared");
                yield break;
            }
            yield return Until(() => Read("host", "BILL " + step) != null, 240f, "quota " + what + ": the host has read its bill");
            string theirs = Read("host", "BILL " + step);
            yield return Until(() => BillText == theirs, 5f, "quota " + what + ": the client reads the same, " + theirs);
            if (BillText != theirs) Step("  it reads " + BillText);
            Mark("bill" + step);
        }

        // The quota is tested with round sums, whatever an ore costs a kilogram.
        private static float Weighing(int type, int value) => value / OreCatalog.Main.Get(type).pricePerKg;

        private NetworkObject PutOre(int type, float kg, Vector3 at)
        {
            var ore = Instantiate(OrePrefab(), at, Quaternion.identity).GetComponent<OreItem>();
            ore.ServerSetup(type, kg, 7);
            ore.NetworkObject.Spawn(true);
            return ore.NetworkObject;
        }

        private static void Below(Vector3 at, Vector3 lookAt)
        {
            GameServices.LocalBody.Teleport(Room + at + Vector3.up * .06f, 0f);
            LookAt(Room + lookAt);
        }

        // The board hangs above the balcony of the bar. This is the floor in front of it, and the middle of its screen.
        private static Vector3 BoardFloor(Vector3 board, float yaw, float away, float aside = 0f)
        {
            var spot = board + Quaternion.Euler(0f, yaw, 0f) * new Vector3(aside, 0f, -away);
            spot.y = 0f;
            return spot;
        }

        private static Vector3 BoardMiddle(Vector3 board) => board + Vector3.up * 2.9f;

        // The board from the side it faces, next to the tree in front of it.
        private IEnumerator LookAtBoard(string picture)
        {
            GameServices.World.GetLobbyPlace(LobbyPlaces.QuotaBoard, out var board, out float yaw);
            Stand(BoardFloor(board, yaw, 11f, -3f), board);
            LookAt(BoardMiddle(board));
            yield return Wait(.6f);
            yield return Snap(picture);
        }

        // Out and back at once: with nobody alive the train leaves the cave.
        private IEnumerator QuickTrip(int number)
        {
            Line.Order(0);
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 180f, "trip " + number + ": in the cave");
            if (failed) yield break;
            yield return Wait(1f);
            foreach (var player in PlayerRegistry.All.ToArray()) player.ServerKill(DeathCause.Other);
            yield return Until(() => Stage(TrainStage.Waiting, false) && Day.Phase == DayPhase.Settlement && InLobby(), 120f, "trip " + number + ": home");
            if (failed) yield break;
            yield return Until(() => PlayerRegistry.All.All(p => p.IsAlive), 5f, "trip " + number + ": everybody is alive again");
            yield return Wait(1f);
        }

        // ---------- the host ----------

        private IEnumerator QuotaHost()
        {
            Devices();
            int met = 0, missed = 0, runsNow = 0, won = 0;
            GameEvents.QuotaMet += info => met++;
            GameEvents.RunFailed += info => missed++;
            GameEvents.RunStarted += () => runsNow++;
            GameEvents.RunWon += () => won++;
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Bill != null && TheShop, 90f, "the host sees 2 players and the quota");
            if (failed) yield break;
            Check(Purse && Purse.CashPrefab, "quota: the day manager carries the prefab of the cash");
            GameServices.World.GetLobbyPlace(LobbyPlaces.QuotaBoard, out var board, out _);
            yield return Until(() => Cash.Count == 1 && Cash[0].Amount == 200, 5f, "cash: the crew starts with one stack of $200");
            yield return Wait(1f);
            Check(Cash.Count == 1, "cash: and it is only one (" + Cash.Count + ")");
            // Out of the way of the counting below.
            foreach (var stack in Cash)
            {
                Write("CASH start " + stack.NetworkObjectId);
                stack.ServerConsume();
            }

            // ---------- quota 1 ----------
            Purse.Settings.winAfter = 1;   // the crew wins with this one instead of the fifth
            caption = "The quota board";
            yield return SameBill("at the start", "target 1000 earned 0 stash 0 days 3 open False paid False change 0");
            yield return LookAtBoard("board_empty");
            var gold = PutOre(GoldType, Weighing(GoldType, 600), OreOnSquare);
            yield return Wait(1.5f);
            yield return LookAtBoard("board_part");
            var gem = PutOre(DiamondType, Weighing(DiamondType, 1830), OreOnSquare + Vector3.right * 1.2f);
            var early = PutOre(GoldType, Weighing(GoldType, 300), GameServices.World.Intake + Vector3.up * .5f);
            yield return Wait(1.5f);
            Check(early && early.IsSpawned && early.transform.position.y > LiftBottom + .9f, "quota: the lid of the closed intake holds an ore");
            yield return SameBill("with ore in the lobby", "target 1000 earned 0 stash 2730 days 3 open False paid False change 0");
            yield return Wait(1f);
            yield return Snap("board_full");
            // The two places the crew comes from.
            foreach (var (from, name) in new[] { (new Vector3(-34f, 0f, 1.5f), "board_from_train"), (new Vector3(1f, 0f, 12f), "board_from_shop") })
            {
                Stand(from, board);
                LookAt(BoardMiddle(board));
                yield return Wait(.6f);
                yield return Snap(name);
            }
            Below(BossPlanMark, new Vector3(0f, .6f, 28.3f));
            yield return Wait(2f);
            yield return Snap("intake_closed");
            for (int trip = 1; trip <= 3; trip++)
            {
                yield return QuickTrip(trip);
                if (failed) yield break;
                if (trip == 3) break;
                yield return SameBill("after trip " + trip, "target 1000 earned 0 stash 2730 days " + (3 - trip) + " open False paid False change 0");
            }
            yield return SameBill("after trip 3 the intake opens", "target 1000 earned 300 stash 2430 days 0 open True paid False change 0");
            Check(!early || !early.IsSpawned, "quota: the ore on the lid fell in and was taken");
            yield return LookAtBoard("board_due");
            // The client stands at the intake and tries to pay.
            Mark("tryshort");
            yield return Until(() => Marked("client", "short"), 30f, "quota: the client tried to pay too early");
            Check(!Bill.Paid && Bill.Earned == 300, "quota: nothing was paid with $300");
            caption = "Ore goes into the intake";
            Below(new Vector3(-2.6f, 0f, 24.6f), new Vector3(0f, .8f, 28.5f));
            yield return Wait(1f);
            gold.GetComponent<ICargo>().ServerTeleport(GameServices.World.Intake + Vector3.up * 1.6f);
            yield return Wait(.35f);
            yield return Snap("intake_open");
            yield return SameBill("the gold is in", "target 1000 earned 900 stash 1830 days 0 open True paid False change 0");
            // The strip on the floor in front takes ore too.
            gem.GetComponent<ICargo>().ServerTeleport(Room + new Vector3(.4f, .5f, 27.4f));
            yield return SameBill("the diamond is in", "target 1000 earned 2730 stash 0 days 0 open True paid False change 0");
            yield return Until(() => Mathf.Abs(GameServices.World.LiftLevel - LiftBottom) < .02f, 40f, "quota: the lift has come down for the crew");
            caption = "Paid. The change comes out of the pipe";
            Below(new Vector3(2.6f, .25f, 4.2f), new Vector3(1.2f, 4.2f, -5f));
            Mark("pay");
            yield return Until(() => Bill.Paid, 20f, "quota: the client paid with E");
            if (failed) yield break;
            Check(met == 1 && Bill.Target == 2000 && Bill.Earned == 0 && Bill.DaysLeft == 3 && Bill.Change == 1730, "quota: paid once, the next one asks for $2000, change $1730 (" + BillText + ")");
            yield return Until(() => Cash.Count == 1, 5f, "pipe: the first stack is out");
            yield return Wait(.45f);
            yield return Snap("pipe");
            yield return Until(() => Bill.Change == 0, 10f, "pipe: everything is out");
            yield return Wait(3f);
            Check(string.Join(" ", Cash.Select(c => c.Amount)) == "500 500 500 230", "pipe: the stacks are " + string.Join(" ", Cash.Select(c => c.Amount)));
            Check(Cash.All(c => GameServices.World.OnLift(c.transform.position) && c.CanPickUp), "pipe: all of them lie still on the lift platform: " +
                                                                                                  string.Join(", ", Cash.Select(c => Text(c.transform.position))));
            Check(Bill.Stash == 0, "pipe: cash does not count as ore");
            var first = Cash[0].transform.position - Room;
            Below(new Vector3(first.x * .5f, .25f, 2f), first);
            yield return Wait(.6f);
            yield return Snap("cash_on_lift");

            // ---------- the cash is carried, spent and rides the lift ----------
            // A stack of $500 that no other one lies on: the hand always takes the upper one.
            var free = Cash.Where(c => c.Amount == 500).OrderBy(c => Cash.Count(o => o != c && o.transform.position.y > c.transform.position.y + .04f &&
                                                                                    Flat(o.transform.position, c.transform.position) < .45f)).First();
            Write("CASH take " + free.NetworkObjectId);
            Mark("take");
            yield return Until(() => Marked("client", "took"), 30f, "cash: the client carried a stack");
            var spot = Part<Transform[]>(TheShop, "counterSpots")[1];
            // The shop once took this for its own first stack, because the network had given it the same id.
            var spent = Cash[1];
            Write("CASH spent " + spent.NetworkObjectId);
            spent.ServerTeleport(spot.position + Vector3.up * .35f);
            yield return Wait(1.5f);
            Check(spent && spent.IsSpawned && Cash.Count == 4, "cash: with nothing to pay a stack just lies on the counter (" + Cash.Count + ")");
            var beer = OnShelf(Beer);
            TheShop.ServerHandover(beer);
            yield return Until(() => beer.IsPaid && string.Join(" ", Cash.Select(c => c.Amount)) == "500 500 460 230", 5f, "cash: the cashier takes $500 for a beer and gives $460 back");
            GameServices.LocalBody.Teleport(Room + new Vector3(2.2f, .1f, 2.2f), 0f);
            yield return Wait(.6f);
            var riding = Cash.Where(c => GameServices.World.OnLift(c.transform.position)).ToList();
            Step("cash: before the ride " + string.Join(", ", riding.Select(c => c.Amount + " at " + c.transform.position.ToString("0.00"))));
            GameServices.Lift.Send(0f);
            yield return Until(() => Mathf.Abs(GameServices.World.LiftLevel) < .02f, 40f, "cash: the lift is on the square");
            yield return Wait(1.5f);
            Step("cash: after the ride " + string.Join(", ", riding.Select(c => c ? c.Amount + " at " + c.transform.position.ToString("0.00") + (c.GetComponent<Rigidbody>().isKinematic ? " pinned" : "") : "gone")));
            Check(riding.Count > 0 && riding.All(c => c && c.transform.position.y > -.3f && GameServices.World.OnLift(c.transform.position)), "cash: " + riding.Count + " stack(s) rode up with it");
            yield return LookAtBoard("board_paid");
            caption = "";
            Mark("up");

            // ---------- quota 2: not paid ----------
            int stacksLeft = Cash.Count;
            for (int trip = 1; trip <= 3; trip++)
            {
                yield return QuickTrip(trip + 3);
                if (failed) yield break;
                if (trip == 1)
                {
                    Check(Day.DayInQuota == 1 && missed == 0, "quota 2: a paid quota lets the train go:" + DayText);
                    Check(won == 1 && runsNow == 1, "quota 1: the crew won once and the game goes on (" + won + ", " + runsNow + " runs)");
                    Check(Cash.Count == stacksLeft, "cash: it stayed in the lobby during the trip (" + Cash.Count + ")");
                    yield return SameBill("after trip 1 of the second quota", "target 2000 earned 0 stash 0 days 2 open False paid False change 0");
                }
            }
            PutOre(GoldType, Weighing(GoldType, 600), OreOnSquare);
            yield return SameBill("the second quota is due", "target 2000 earned 0 stash 600 days 0 open True paid False change 0");
            Line.Order(0);
            int before = runsNow;
            yield return Until(() => Day.Phase == DayPhase.GameOver, NightOver, "game over: the crew slept without paying");
            Check(missed == 1 && Stage(TrainStage.Waiting, false), "game over: raised once, and no train left:" + DayText);
            yield return Until(() => Day.Phase == DayPhase.Lobby && GameServices.Night.Part == NightPart.None, 8f, "new game: it started by itself");
            yield return Wait(1f);
            Check(runsNow == before + 1 && Day.Phase == DayPhase.Lobby && Day.DayNumber == 1 && Spawned<ICargo>().Count(c => c is not Cart) == 1 && Cash.Count == 1 && Cash[0].Amount == 200, "new game: day 1, only the first $200 are there (" + Spawned<ICargo>().Count(c => c is not Cart) + " things)");
            yield return SameBill("in the new game", "target 1000 earned 0 stash 0 days 3 open False paid False change 0");
            Step("the host quits now");
        }

        private static readonly Vector3 BossPlanMark = new Vector3(0f, 0f, 25.6f);

        // ---------- the client ----------

        private IEnumerator QuotaClient()
        {
            Devices();
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Bill != null && TheShop, 30f, "the client stands in the lobby");
            if (failed) yield break;
            yield return SameBill("at the start", null);
            yield return SameBill("with ore in the lobby", null);
            yield return SameBill("after trip 1", null);
            yield return SameBill("after trip 2", null);
            yield return SameBill("after trip 3 the intake opens", null);
            yield return Until(() => Marked("host", "tryshort"), 30f, "the host wants the client to pay too early");
            yield return AtIntake();
            Check(GameServices.LocalBody.UseTaken, "intake: E offers to settle with too little");
            yield return Tap(Key.E);
            Check(Day.Phase == DayPhase.Settlement, "intake: the first E only asks");
            Bill.Settle();
            yield return Wait(1f);
            Check(!Bill.Paid, "intake: the host refuses a payment that is too small");
            Mark("short");
            yield return SameBill("the gold is in", null);
            yield return SameBill("the diamond is in", null);
            yield return Until(() => Marked("host", "pay"), 60f, "the host waits for the payment");
            if (failed) yield break;
            // Somebody far away cannot pay.
            Stand(OreOnSquare, OreOnSquare + Vector3.right);
            yield return Wait(.8f);
            Bill.Settle();
            yield return Wait(.8f);
            Check(!Bill.Paid, "intake: nobody pays from the square");
            yield return AtIntake();
            yield return Until(() => GameServices.LocalBody.UseTaken, 3f, "intake: it offers E");
            yield return Tap(Key.E);
            yield return Until(() => Bill.Paid, 4f, "intake: paid with E");
            Below(new Vector3(-3.4f, 0f, 8.6f), new Vector3(0f, 4.6f, -5f));

            yield return Until(() => Marked("host", "take"), 60f, "the host has counted the stacks");
            if (failed) yield break;
            var stack = Thing(Read("host", "CASH take"));
            Check(stack && stack.GetComponent<OreItem>().Amount == 500, "cash: the client sees the stack of $500");
            if (!stack) yield break;
            // From the side of the room, wherever the stack came to rest on the platform.
            var way = Vector3.ProjectOnPlane(stack.transform.position - Room, Vector3.up).normalized;
            var stand = stack.transform.position - (way.sqrMagnitude > .1f ? way : Vector3.forward) * 1.1f;
            GameServices.LocalBody.Teleport(new Vector3(stand.x, LiftBottom + .3f, stand.z), 0f);
            yield return Wait(.6f);
            yield return Grab();
            LookAt(stack.transform.position);
            yield return Wait(.5f);
            Check(Prompt == "Pick up cash", "cash: the hint says \"" + Prompt + "\"");
            yield return Snap("cash_look");
            Buttons(true);
            yield return Until(() => HasInHand(stack), 3f, "cash: it is in the client's hands");
            yield return Wait(.8f);
            yield return Snap("cash_hand");
            Buttons(false);
            yield return Until(() => !HasInHand(stack), 3f, "cash: let go");
            yield return Wait(1f);
            Check(stack && stack.IsSpawned && stack.GetComponent<OreItem>().Amount == 500, "cash: the fall did it no harm");
            Mark("took");
            yield return Until(() => Marked("host", "up"), 90f, "the host has taken the cash up");
            yield return SameBill("after trip 1 of the second quota", null);
            yield return SameBill("the second quota is due", null);
            yield return SameBill("in the new game", null);
        }

        private IEnumerator AtIntake()
        {
            Below(new Vector3(0f, 0f, 26.7f), new Vector3(0f, .9f, 28.5f));
            yield return Wait(.5f);
            yield return Grab();
            LookAt(Room + new Vector3(0f, .9f, 28.5f));
            yield return Wait(.6f);
        }
    }
}
