using System.Collections;
using System.Linq;
using System.Reflection;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The bar and the roulette table, used by two instances.
    //     -netsmoke host|client -casino [-port <n>] [-out <folder>] [-shots <folder>]
    // The client pays for a beer with a stack of $200, drinks it, walks off with a vodka and gets its price back, takes
    // the rest of the money to the table, bets all it has on red and 14, wins, loses on black (the host spins, the
    // numbers are fixed), puts an ore on the table beside the wheel, wins with it, keeps it and then loses it, and cashes
    // out more than fits on the tray. After every step both machines must read the same sums.
    // The players aim and press like real ones, see NetSmokeShop.cs. Works with -batchmode, not with -nographics.
    public sealed partial class NetSmoke
    {
        private bool casinoRun;

        private static Bar TheBar => FindFirstObjectByType<Bar>();
        private static RouletteTable TheTable => FindFirstObjectByType<RouletteTable>();
        private static T DeskPart<T>(CashDesk desk, string field) => (T)typeof(CashDesk).GetField(field, Inside).GetValue(desk);
        private static bool Says(CashDesk desk, string line) => DeskPart<GameObject>(desk, "speechBubble").activeInHierarchy &&
                                                               Shows(DeskPart<PixelPlate>(desk, "speech"), line, 1);
        private static OreItem CashAt(CashDesk desk) => Cash.OrderByDescending(c => c.transform.position.y).FirstOrDefault(c => !c.IsCarried && Vector3.Distance(c.transform.position, DeskPart<Transform>(desk, "changeSpot").position) < .8f);
        private static int AllMoney => Cash.Sum(c => c.Amount) + TheBar.Holds + TheTable.Holds;

        // Stands at the front of the desk and looks at a point of it. All in the desk's own space.
        private IEnumerator StandAt(CashDesk desk, float x, Vector3 point)
        {
            var at = desk.transform;
            // The roulette table is deeper than the counter.
            GameServices.LocalBody.Teleport(at.TransformPoint(new Vector3(x, .05f, desk is RouletteTable ? -1.4f : -1.05f)), at.eulerAngles.y);
            yield return Wait(.15f);
            LookTo(at.TransformPoint(point));
            // The host aims from where it sees the player, and right after joining it sees a teleport up to a second late.
            yield return Wait(1.5f);
        }

        private IEnumerator Offered(CashDesk desk, float x, Vector3 point, string offer)
        {
            yield return StandAt(desk, x, point);
            string says = Press(true);
            Check(says == offer, "casino: the hint says \"" + says + "\" (expected \"" + offer + "\")");
        }

        private IEnumerator OnFelt(int field, string offer)
        {
            var middle = RouletteLayout.Place(field).center;
            yield return Offered(TheTable, middle.x, new Vector3(middle.x, RouletteLayout.Felt, middle.y), offer);
        }

        private static Vector3 Card(int drink) => TheBar.transform.InverseTransformPoint(TheBar.GetComponentsInChildren<DrinkCard>()[drink].transform.position + Vector3.up * .22f);

        private IEnumerator TakeCash(CashDesk desk, int dollars)
        {
            yield return Until(() => CashAt(desk) is { } stack && stack && stack.Amount == dollars, 5f, "casino: $" + dollars + " lie on the " + desk.name);
            if (failed) yield break;
            var cash = CashAt(desk);
            var point = desk.transform.InverseTransformPoint(cash.transform.position);
            yield return Offered(desk, point.x - .45f, point, "Pick up cash");
            yield return Until(() => Hands(Self).Held == cash, 3f, "casino: the client holds the stack");
        }

        // Both machines read the same sums at the same point of the script.
        private IEnumerator Sums(string point, int tab, int chips, int onTable, int money)
        {
            yield return Meet(point);
            if (failed) yield break;
            string Now() => "tab " + TheBar.Credit + " chips " + TheTable.Credit + " bets " + TheTable.OnTable + " money " + AllMoney;
            string wanted = "tab " + tab + " chips " + chips + " bets " + onTable + " money " + money;
            for (float t = 0f; t < 3f && Now() != wanted; t += .1f) yield return Wait(.1f);
            Check(Now() == wanted, "casino " + point + ": this machine reads \"" + Now() + "\"" + (Now() == wanted ? "" : " (expected \"" + wanted + "\")"));
        }

        // Every bet gives back 36 of 37 on average, every field is found by a look at its middle.
        private void CheckLayout()
        {
            int unfair = 0, lost = 0;
            for (int field = 0; field < RouletteLayout.Fields; field++)
                if (Enumerable.Range(0, 37).Count(n => RouletteLayout.Covers(field, n)) * RouletteLayout.Pays(field) != 36) unfair++;
            for (int field = 0; field <= RouletteLayout.Spin; field++)
            {
                var middle = RouletteLayout.Place(field).center;
                if (RouletteLayout.At(middle.x, middle.y) != field) lost++;
            }
            Check(unfair == 0 && lost == 0, "casino: every field pays 36 of 37 on average (" + unfair + " do not) and lies apart from the others (" + lost + " do not)");
            Check(Enumerable.Range(0, 37).Count(RouletteLayout.IsRed) == 18, "casino: 18 numbers are red");
        }

        private IEnumerator CasinoOpens()
        {
            yield return Until(() => TheBar && TheTable && TheBar.IsSpawned && TheTable.IsSpawned, 20f, "casino: the bar and the roulette table stand in the lobby");
            if (failed) yield break;
            CheckLayout();
            foreach (var (desk, place) in new (CashDesk, string)[] { (TheBar, LobbyPlaces.Bar), (TheTable, LobbyPlaces.Casino) })
            {
                GameServices.World.GetLobbyPlace(place, out var at, out float yaw);
                Check(Flat(desk.transform.position, at) < 2.5f && Mathf.Abs(Mathf.DeltaAngle(desk.transform.eulerAngles.y, yaw)) < 1f && Shown(desk.NetworkObject) && Solid(desk.NetworkObject),
                    "casino: the " + desk.name + " stands at " + Text(desk.transform.position) + " and is to be seen and touched");
            }
        }

        private IEnumerator View(CashDesk desk, string picture, float x, float back, float height)
        {
            var at = desk.transform;
            GameServices.LocalBody.Teleport(at.TransformPoint(new Vector3(x, .05f, back)), at.eulerAngles.y);
            yield return Wait(.2f);
            LookTo(at.TransformPoint(new Vector3(0f, height, 0f)));
            yield return Wait(.8f);
            yield return Snap(picture);
        }

        private IEnumerator CasinoHost()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Until(() => Players == 2 && Day != null && Line != null, 90f, "the host sees 2 players and the day manager");
            if (failed) yield break;
            yield return CasinoOpens();
            if (failed) yield break;
            yield return Until(() => Cash.Count == 1, 20f, "casino: the first $200 of the game lie in the shop");
            if (failed) yield break;
            int start = AllMoney, all = start + 200;
            var spot = DeskPart<Transform>(TheBar, "changeSpot");
            var stack = Instantiate(OrePrefab(), spot.position + Vector3.up * .12f, spot.rotation).GetComponent<OreItem>();
            stack.ServerSetupCash(200);
            stack.NetworkObject.Spawn(true);
            yield return View(TheBar, "bar_1_front", 0f, -5.8f, 1.2f);

            yield return Sums("beer served", 175, 0, 0, all - 25);
            yield return View(TheBar, "bar_2_served", -2.6f, -1.9f, 1.15f);
            yield return Sums("beer drunk", 175, 0, 0, all - 25);
            yield return Sums("vodka ordered", 135, 0, 0, all - 65);
            yield return Sums("vodka came back", 175, 0, 0, all - 25);
            yield return Sums("tab paid out", 0, 0, 0, all - 25);

            yield return View(TheTable, "casino_1_front", 0f, -4.6f, 1f);
            yield return Sums("bets placed", 0, 75, 100, all - 25);
            yield return Sums("all in", 0, 0, 175, all - 25);
            RouletteTable.Forced = 14;
            yield return View(TheTable, "casino_2_bets", .3f, -1.45f, .86f);
            yield return OnFelt(RouletteLayout.Spin, "Spin the wheel");
            yield return Spun("casino_3_spin");
            yield return Sums("14 won", 0, 2900, 0, all + 2700);
            yield return Sums("black placed", 0, 2850, 50, all + 2700);
            yield return OnFelt(RouletteLayout.Spin, "Spin the wheel");
            yield return Spun(null);
            yield return Sums("black lost", 0, 2850, 0, all + 2650);

            // An ore as the stake: 14 is red, so red wins and black loses.
            var at = TheTable.transform;
            var ore = Instantiate(OrePrefab(), at.TransformPoint(new Vector3(-2.95f, .5f, -1.9f)), Quaternion.identity).GetComponent<OreItem>();
            ore.ServerSetup(1, 3f, 7);
            ore.NetworkObject.Spawn(true);
            int worth = StakeWorth;
            yield return Sums("ore on red", 0, 2850, 0, all + 2650);
            GameServices.LocalBody.Teleport(at.TransformPoint(new Vector3(-1.9f, .05f, -3.2f)), at.eulerAngles.y);
            yield return Wait(.2f);
            LookTo(TheTable.StandTop);
            yield return Wait(.8f);
            yield return Snap("casino_5_ore");
            yield return OnFelt(RouletteLayout.Spin, "Spin the wheel");
            yield return Spun(null);
            yield return Sums("ore won", 0, 2850 + worth, 0, all + 2650 + worth);
            yield return Sums("ore on black", 0, 2850 + worth, 0, all + 2650 + worth);
            yield return OnFelt(RouletteLayout.Spin, "Spin the wheel");
            yield return Spun(null);
            yield return Sums("ore lost", 0, 2850 + worth, 0, all + 2650 + worth);
            Check(!ore || !ore.IsSpawned, "casino: the house took the ore");

            yield return View(TheTable, "casino_4_after", -.5f, -2.2f, 1.1f);
            yield return Sums("tray full", 0, 850 + worth, 0, all + 2650 + worth);
            RouletteTable.Forced = -1;
            yield return Meet("casino done");
            yield return Until(() => Players == 1, 20f, "the client left");
            connection.Leave();
        }

        private IEnumerator CasinoClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 30f, "the client stands in the lobby and sees 2 players");
            if (failed) yield break;
            yield return CasinoOpens();
            if (failed) yield break;
            int start = -1;
            yield return Until(() => CashAt(TheBar), 30f, "casino: the host put a stack on the bar");
            if (failed) yield break;
            start = AllMoney;

            // A beer with the cash in the hand.
            yield return TakeCash(TheBar, 200);
            if (failed) yield break;
            yield return Offered(TheBar, Card(0).x, Card(0), "Pay and order beer  $25");
            yield return Until(() => !Hands(Self).Holding, 3f, "bar: the barmaid took the cash");
            yield return Until(() => Served(Beer), 5f, "bar: the beer stands on the counter");
            if (failed) yield break;
            Check(Says(TheBar, "Cheers!"), "bar: the barmaid says cheers");
            yield return Sums("beer served", 175, 0, 0, start - 25);
            var beer = Served(Beer);
            yield return TakeGlass(beer, "Pick up beer");
            string says = Press(false, true);
            Check(says.StartsWith("Drink"), "bar: the hint says \"" + says + "\"");
            yield return Until(() => beer.Empty, 4f, "bar: the client drinks");
            yield return Until(() => !Self.GetComponent<PlayerHealth>().Drinking, 8f, "bar: the beer is finished");
            Drop();
            yield return Until(() => !InHand, 3f, "bar: the glass left the hand");
            yield return Sums("beer drunk", 175, 0, 0, start - 25);

            // A vodka from the tab, carried off.
            yield return Offered(TheBar, Card(1).x, Card(1), "Order vodka  $40");
            yield return Until(() => Served(Vodka), 5f, "bar: the vodka stands on the counter");
            if (failed) yield break;
            yield return Sums("vodka ordered", 135, 0, 0, start - 65);
            var vodka = Served(Vodka);
            yield return TakeGlass(vodka, "Pick up vodka");
            GameServices.LocalBody.Teleport(Place(1), 0f);
            yield return Until(() => !vodka && !InHand, 4f, "bar: a full glass does not leave the bar");
            yield return Sums("vodka came back", 175, 0, 0, start - 25);
            yield return Offered(TheBar, .8f, new Vector3(.8f, 1.4f, .85f), "Take $175 back");
            yield return Until(() => TheBar.Credit == 0 && CashAt(TheBar), 4f, "bar: the rest came back");
            yield return Sums("tab paid out", 0, 0, 0, start - 25);

            // To the table with it.
            yield return TakeCash(TheBar, 175);
            if (failed) yield break;
            yield return Offered(TheTable, .6f, Croupier, "Buy chips");
            yield return Until(() => !Hands(Self).Holding && TheTable.Credit == 175, 3f, "casino: the cash became chips");
            yield return OnFelt(RouletteLayout.Chip, "Chips of $10  (change)");
            yield return Until(() => TheTable.ChipSize == 50, 3f, "casino: the next chips are worth $50");
            for (int i = 1; i <= 2; i++)
            {
                yield return OnFelt(RouletteLayout.Red, "$50 on red  (pays x2)");
                int sum = 50 * i;
                yield return Until(() => TheTable.BetOn(RouletteLayout.Red) == sum, 3f, "casino: $" + sum + " lie on red");
            }
            yield return Snap("casino_client_bets");
            yield return Sums("bets placed", 0, 75, 100, start - 25);
            // The rest on one number: no limit stops it.
            yield return OnFelt(RouletteLayout.Chip, "Chips of $50  (change)");
            yield return Until(() => TheTable.ChipSize == 100, 3f, "casino: the next chips are worth $100");
            yield return OnFelt(RouletteLayout.Chip, "Chips of $100  (change)");
            yield return Until(() => TheTable.ChipSize == 75, 3f, "casino: the next bet is everything");
            yield return OnFelt(14, "All $75 on 14 red  (pays x36)");
            yield return Until(() => TheTable.BetOn(14) == 75, 3f, "casino: $75 lie on 14");
            yield return Sums("all in", 0, 0, 175, start - 25);
            yield return Spun("casino_client_spin");
            Check(TheTable.Number == 14 && TheTable.LastWin == 2900, "casino: 14 red, the crew gets $" + TheTable.LastWin);
            yield return Until(() => MinerOf(Self).Mood == FaceMood.Happy, 1.5f, "casino: the winner is happy");
            yield return Until(() => Says(TheTable, "14 red."), 2f, "casino: the croupier calls the number");
            yield return Sums("14 won", 0, 2900, 0, start + 2700);
            yield return OnFelt(RouletteLayout.Chip, "Bet everything  (change)");
            yield return Until(() => TheTable.ChipSize == 10, 3f, "casino: back to chips of $10");
            yield return OnFelt(RouletteLayout.Chip, "Chips of $10  (change)");
            yield return Until(() => TheTable.ChipSize == 50, 3f, "casino: chips of $50 again");
            yield return OnFelt(RouletteLayout.Black, "$50 on black  (pays x2)");
            yield return Until(() => TheTable.OnTable == 50, 3f, "casino: $50 lie on black");
            yield return Sums("black placed", 0, 2850, 50, start + 2700);
            yield return Spun(null);
            yield return Sums("black lost", 0, 2850, 0, start + 2650);

            // The ore is picked up from the carpet and let go of over the ore table.
            int worth = StakeWorth;
            yield return Until(() => Stake(), 10f, "casino: an ore lies in front of the ore table");
            if (failed) yield break;
            var ore = Stake();
            yield return Wait(1f);
            var place = TheTable.transform.InverseTransformPoint(ore.transform.position);
            GameServices.LocalBody.Teleport(TheTable.transform.TransformPoint(new Vector3(place.x, .05f, place.z - 1f)), TheTable.transform.eulerAngles.y);
            yield return Wait(.2f);
            LookTo(ore.transform.position);
            yield return Wait(1.5f);
            string hint = Press(true);
            Check(hint == "Pick up ore", "casino: the hint says \"" + hint + "\" (expected \"Pick up ore\")");
            yield return Until(() => Hands(Self).Held == ore, 3f, "casino: the client holds the ore");
            if (failed) yield break;
            yield return AtStand();
            hint = Press(false);
            Check(hint == "Let go to put it on the ore table", "casino: the hint says \"" + hint + "\"");
            Drop();
            yield return Until(() => !ore.IsCarried && TheTable.OreWorth == worth, 4f, "casino: the ore on the table is worth $" + worth + " (reads $" + TheTable.OreWorth + ")");
            yield return OnFelt(RouletteLayout.Red, "Ore worth $" + worth + " on red  (pays x2)");
            yield return Until(() => TheTable.OreField == RouletteLayout.Red, 3f, "casino: the ore is on red");
            yield return Sums("ore on red", 0, 2850, 0, start + 2650);
            yield return Until(() => TheTable.Spinning, 40f, "casino: the wheel spins for the ore");
            yield return Until(() => ore.Pledged && !ore.CanGrab, 2f, "casino: nobody can take the ore while the wheel spins");
            yield return Spun("casino_client_ore");
            yield return Until(() => ore && ore.IsSpawned && !ore.Pledged && ore.CanGrab, 3f, "casino: the winner keeps the ore");
            yield return Sums("ore won", 0, 2850 + worth, 0, start + 2650 + worth);
            yield return OnFelt(RouletteLayout.Black, "Ore worth $" + worth + " on black  (pays x2)");
            yield return Until(() => TheTable.OreField == RouletteLayout.Black, 3f, "casino: the ore is on black");
            yield return Sums("ore on black", 0, 2850 + worth, 0, start + 2650 + worth);
            yield return Spun(null);
            yield return Until(() => !Stake() && TheTable.OreWorth == 0 && TheTable.OreField < 0, 3f, "casino: the ore is gone");
            yield return Sums("ore lost", 0, 2850 + worth, 0, start + 2650 + worth);

            yield return Offered(TheTable, .6f, Croupier, "Cash out  $" + (2850 + worth));
            yield return Until(() => TheTable.Credit == 850 + worth && CashAt(TheTable), 4f, "casino: $2000 lie on the tray, the rest stays in chips");
            yield return Wait(1f);
            yield return Offered(TheTable, .6f, Croupier, "Cash out  $" + (850 + worth));
            yield return Until(() => Says(TheTable, "off the tray first."), 3f, "casino: no more fits on the tray");
            yield return Sums("tray full", 0, 850 + worth, 0, start + 2650 + worth);
            yield return Snap("casino_client_tray");
            // One stack taken, room for one more.
            yield return TakeCash(TheTable, 500);
            yield return Meet("casino done");
            connection.Leave();
            yield return Wait(1f);
        }

        // The ore of this test: 3 kg of the first ore of the catalog.
        private static int StakeWorth => OreCatalog.Main.ValueOf(1, 3f);
        private static OreItem Stake() => OreItem.All.FirstOrDefault(o => o && o.Amount == 0 && o.OreTypeId == 1 && Mathf.Approximately(o.WeightKg, 3f) &&
                                                                          Vector3.Distance(o.transform.position, TheTable.StandTop) < 4f);

        private IEnumerator AtStand()
        {
            var at = TheTable.transform;
            var top = TheTable.StandTop;
            GameServices.LocalBody.Teleport(top - at.up * .45f - at.forward * 1.25f, at.eulerAngles.y);
            yield return Wait(.15f);
            LookTo(top);
            yield return Wait(1.5f);
        }

        // The wooden front of the table: the croupier himself is out of reach.
        private static readonly Vector3 Croupier = new Vector3(.6f, .5f, -1f);

        private static NoiseLure Served(int kind) => AllGoods.FirstOrDefault(g => g.ItemId == kind && g.IsPaid && !g.IsCarried && !g.IsUsedUp &&
            Vector3.Distance(g.transform.position, TheBar.transform.position) < 7f);

        private IEnumerator TakeGlass(NoiseLure glass, string offer)
        {
            var point = TheBar.transform.InverseTransformPoint(glass.transform.position);
            yield return Offered(TheBar, point.x, point, offer);
            yield return Until(() => InHand == glass, 3f, "bar: the client holds the glass");
        }

        private IEnumerator Spun(string picture)
        {
            yield return Until(() => TheTable.Spinning, 40f, "casino: the wheel spins");
            if (failed) yield break;
            var ball = Part<Transform>(TheTable, "ball");
            var from = ball.localPosition;
            yield return Wait(1.7f);
            Check(Vector3.Distance(from, ball.localPosition) > .01f, "casino: the ball runs");
            if (picture != null) yield return Snap(picture);
            yield return Until(() => !TheTable.Spinning, 15f, "casino: the ball lies still");
            yield return Wait(.3f);
            float angle = RouletteLayout.PocketAngle(TheTable.Number) * Mathf.Deg2Rad;
            var pocket = new Vector2(RouletteLayout.Wheel.x + Mathf.Cos(angle) * RouletteTable.PocketRadius, RouletteLayout.Wheel.y + Mathf.Sin(angle) * RouletteTable.PocketRadius);
            Check(Vector2.Distance(pocket, new Vector2(ball.localPosition.x, ball.localPosition.z)) < .01f, "casino: the ball lies in the pocket of " + TheTable.Number);
        }
    }
}
