using System.Collections;
using System.Linq;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // -crew <2 to 4>: that many windows on one computer, one crew, one saved game.
    //     -netsmoke host -crew 4 -nomonster -shift 60     and     -netsmoke client -crew 4 -nomonster -seat 1, 2, 3
    // Day 1: everybody rides to the mine and home, each machine sees all of them in their seats. In the evening the host
    // leaves and goes on with the save, the friends join it, and all go to bed.
    // Day 2: the first friend orders the second cave: without cash, then with it. The host saves while the train is on
    // its way, leaves, and opens the same save with HOST GAME. The friends join in the waiting room, nobody sees the intro,
    // and the fare comes out of the cash pipe. What the first friend had in the hands, the slots and on the back is there
    // again, on every machine. The friend pays again, the whole crew rides, and the host leaves in the cave:
    // the save knows the crew before it paid.
    public sealed partial class NetSmoke
    {
        private bool crewRun;
        private int crewSize = 4, crewSteps;
        private const int Laid = 80;
        // Seconds between the payment and the doors, enough to save and to leave in between, also with four slow windows.
        private const float SlowTrain = 40f;

        private static Vector3 CrewSeat(int i) => new Vector3(-2.24f - 1.25f * i, 1.13f, 0f);
        private static int CashNow => Cash.Sum(c => c.Amount);
        private static string CrewText => Day == null || Line == null ? "none" : "day " + Day.DayNumber + "/" + Day.DayInQuota + " " + Day.Phase + " tired " + GameServices.Night.Tired +
            ", " + BillText + ", cash " + CashNow + ", ores " + Spawned<OreItem>().Count(o => o.Amount == 0) + " $" + Spawned<OreItem>().Sum(o => o.Value) +
            ", goods " + string.Join(",", Spawned<IGoods>().Where(g => g.IsPaid).Select(g => g.ItemId).OrderBy(i => i));

        private bool AllMarked(string step) => Enumerable.Range(1, crewSize - 1).All(s => Marked("client" + s, step));

        private IEnumerator Together(string step)
        {
            Mark(step);
            if (Host) yield return Until(() => AllMarked(step), 120f, "crew: everybody is through with \"" + step + "\"");
            else yield return Until(() => Marked("host", step), 120f, "crew: the host is through with \"" + step + "\"");
        }

        // The host writes down what it has, the others have to read the same.
        private IEnumerator SameCrew(string what)
        {
            int step = crewSteps++;
            if (Host)
            {
                Write("CREW" + step + " " + CrewText);
                yield return Until(() => AllMarked("crew" + step), 90f, what + ": the others have compared: " + CrewText);
                yield break;
            }
            yield return Until(() => Read("host", "CREW" + step) != null, 120f, what + ": the host has written down what it has");
            if (failed) yield break;
            string theirs = Read("host", "CREW" + step);
            yield return Until(() => CrewText == theirs, 8f, what + ": this machine has the same, " + theirs);
            if (CrewText != theirs) Step("  it has " + CrewText);
            Mark("crew" + step);
        }

        // Everybody stands in an own seat of the train, and this machine sees all of them there.
        private IEnumerator Seated(string what)
        {
            Check(Seat(CrewSeat(seat)), what + ": this player takes seat " + seat);
            yield return Together("seat " + what);
            if (failed) yield break;
            yield return Wait(1f);
            var found = Enumerable.Range(0, crewSize).Select(i => PlayerRegistry.All.Min(p => Flat(p.Body.position, TrainFloor.TransformPoint(CrewSeat(i))))).ToArray();
            Check(found.All(f => f < .4f), what + ": all " + crewSize + " seats are taken, off by " + string.Join(" ", found.Select(f => f.ToString("0.00", Plain))) + " m");
            yield return Together("seen " + what);
        }

        private IEnumerator InCrewLobby(string what)
        {
            yield return Until(() => InLobby() && Players == crewSize && Day != null && Line != null && Bill != null && GameServices.Night != null, 120f, what + ": " + crewSize + " players");
        }

        // One after the other, so everybody gets the same place as before.
        private IEnumerator JoinCrew(string what, bool room)
        {
            yield return Until(() => Marked("host", "open " + what), 120f, what + ": the host is there");
            if (failed) yield break;
            if (seat > 1) yield return Until(() => Marked("client" + (seat - 1), "in " + what), 120f, what + ": the one before this one is in");
            if (failed) yield break;
            if (room)
            {
                yield return MenuReady();
                if (failed) yield break;
                menu.Join(Address);
                yield return Until(() => InLobby() && Crew is { Waiting: true } && menu.Front.page == CaveTest.MainMenu.Page.Room, 60f, what + ": in the waiting room");
                if (failed) yield break;
                // At once: the host starts the game soon after the last friend is in.
                yield return null;
                Check(!CaveTest.IntroFilm.Now && GameServices.LocalBody.InputLocked, "room: nobody walks in the waiting room");
            }
            else
            {
                yield return Join(what);
                if (failed) yield break;
                yield return Until(() => InLobby() && Crew != null, 60f, what + ": in the lobby");
                if (failed) yield break;
            }
            yield return Wait(1f);
            Write("ME " + what + " " + OwnId);
            Mark("in " + what);
        }

        private IEnumerator CanWalk(string what)
        {
            yield return Wait(3f);
            Check(!CaveTest.IntroFilm.Now && !GameServices.LocalBody.InputLocked && SelfAlive, what + ": no intro, this player can walk");
        }

        private IEnumerator CrewTrip(string what, int cave)
        {
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 240f, what + ": in the cave");
            if (failed) yield break;
            yield return Wait(2f);
            Check(Line.CaveType == cave && Players == crewSize && PlayerRegistry.All.All(p => p.IsAlive), what + ": the whole crew is alive in cave " + cave + " (" + Line.CaveType + ", " + Players + " players)");
        }

        private IEnumerator CrewNight(int day)
        {
            Check(Night.Tired, "night: the crew has to sleep");
            yield return GoToBed(seat, "night");
            yield return Until(() => Night.Part != NightPart.None || Day.DayNumber == day, 60f, "night: all " + crewSize + " lie in bed");
            if (failed) yield break;
            yield return Morning(day, seat);
        }

        // The first friend orders a cave that costs something. The host lays the cash at its feet.
        private IEnumerator FriendPays(string what, int cave)
        {
            if (Host)
            {
                yield return Until(() => Read("client1", "PAYER " + what) != null, 60f, what + ": the friend has no money");
                if (failed) yield break;
                Check(Line.Stage == TrainStage.Away && !Line.ToCave, what + ": without cash no train comes");
                var body = Numbered(ulong.Parse(Read("client1", "PAYER " + what), Plain)).Body;
                var stack = Instantiate(OrePrefab(), body.position + Vector3.up * .5f + body.forward * .7f, Quaternion.identity).GetComponent<OreItem>();
                stack.ServerSetupCash(Laid);
                stack.NetworkObject.Spawn(true);
                yield return Wait(1.5f);
                Saver.ServerSave();
                yield break;
            }
            if (seat != 1) yield break;
            GameServices.LocalBody.Teleport(Quarter(seat), 0f);
            yield return Wait(1.5f);
            int fare = Line.FareTo(cave), had = Line.CashAtHand;
            Check(fare == Settings.fares[1] && had < fare && Line.CanOrder(cave), what + ": the ride to cave " + cave + " costs $" + fare + ", at hand $" + had);
            Line.Order(cave);
            yield return Until(() => Notes("NOT ENOUGH CASH"), 3f, what + ": the friend is told that the cash is not enough");
            Write("PAYER " + what + " " + OwnId);
            yield return Until(() => Line.CashAtHand == had + Laid, 20f, what + ": $" + Laid + " more at hand");
            if (failed) yield break;
            yield return Until(() => Marked("host", "go " + what), 20f, what + ": the host has counted the cash");
            int before = CashNow;
            Line.Order(cave);
            Line.Order(cave);
            yield return Until(() => Stage(TrainStage.Coming, true), 4f, what + ": the train is ordered");
            yield return Wait(1f);
            Check(before - CashNow == fare && Line.CashAtHand == had + Laid - fare, what + ": paid $" + (before - CashNow) + " once, $" + Line.CashAtHand + " left at hand");
            Mark("paid " + what);
        }

        // Host: everything the first friend has on them is gone, so the sums of the run are right again.
        private IEnumerator TakeOff(PlayerCarry friend)
        {
            var holds = new System.Collections.Generic.Dictionary<Unity.Netcode.NetworkObject, SavedHold>();
            friend.ServerHolds(holds);
            friend.ServerReleaseCargo(true);
            friend.GetComponent<PlayerHealth>().ServerEmptyPockets(new System.Collections.Generic.List<int>());
            yield return Wait(.5f);
            foreach (var thing in holds.Keys) if (thing && thing.IsSpawned) thing.Despawn();
            yield return Wait(.5f);
        }

        // Host: leaves and opens the newest save with HOST GAME. The friends come into the waiting room.
        private IEnumerator LoadRoom(string what)
        {
            yield return MenuReady();
            if (failed) yield break;
            var front = menu.Front;
            front.Find("HOST GAME");
            front.Do(CaveTest.MainMenu.Cmd.Enter);
            yield return Wait(.5f);
            var saves = SaveFiles.All();
            Check(front.page == CaveTest.MainMenu.Page.Saves && saves.Count == 1 && front.Picked == saves[0].id, what + ": HOST GAME shows the save, page " + front.page + ", on " + front.Picked);
            front.Do(CaveTest.MainMenu.Cmd.Enter);
            yield return InRoom(front, 1, what + ": the save opens the waiting room");
            if (failed) yield break;
            Mark("open " + what);
            yield return Until(() => Crew.Count == crewSize, 180f, what + ": the friends are in the waiting room");
            if (failed) yield break;
            yield return Snap("crew_room_" + what);
            yield return Wait(1f);
            front.Find("START GAME");
            front.Do(CaveTest.MainMenu.Cmd.Enter);
        }

        // ---------- the host ----------

        private IEnumerator CrewHost()
        {
            Devices();
            SaveFiles.Folder = System.IO.Path.Combine(folder, "Saves");
            if (System.IO.Directory.Exists(SaveFiles.Folder)) foreach (string old in System.IO.Directory.GetFiles(SaveFiles.Folder)) System.IO.File.Delete(old);
            SaveFiles.Off = false;
            yield return MenuReady();
            if (failed) yield break;
            connection.Save = SaveFiles.New();
            var hosting = connection.HostAsync();
            yield return Until(() => hosting.IsCompleted && InLobby(), 60f, "a new game runs");
            if (failed) yield break;
            Mark("open start");
            yield return InCrewLobby("start");
            if (failed) yield break;
            yield return Wait(5f);
            TheRack.ServerRestore(new System.Collections.Generic.List<int> { 1, 2 });
            for (int i = 0; i < 2; i++) Lay(OrePrefab().GetComponent<Unity.Netcode.NetworkObject>(), new CartLoad { Kind = GoldType, Seed = 7 + i, Kg = 3f, Condition = 1f }, Place(1) + Vector3.up * (.4f + .5f * i));
            yield return Wait(3f);
            yield return SameCrew("start");

            // ---------- day 1, all together ----------
            int first = Settings.openCaves[0], second = Settings.openCaves[1];
            Line.Order(first);
            yield return CrewTrip("trip 1", first);
            if (failed) yield break;
            yield return Seated("trip 1");
            yield return Snap("crew_train");
            Check(Seat(LeverSeat), "trip 1: the host stands beside the lever");
            yield return Until(() => Line.Outside == 0, 10f, "trip 1: nobody is outside");
            yield return Wait(.5f);
            Line.PullLever();
            yield return Until(() => AtHome, Line.LeverSeconds + 120f, "trip 1: home");
            if (failed) yield break;
            yield return Wait(2f);
            Check(PlayerRegistry.All.All(p => p.IsAlive), "trip 1: everybody came home alive");
            yield return Together("home");

            // ---------- the evening again, from the save ----------
            yield return Until(() => SaveFiles.All().Count == 1 && SaveFiles.All()[0].home, 10f, "evening: saved");
            if (failed) yield break;
            string evening = Belongings(Saver.ServerTake());
            yield return LeaveGame("evening");
            yield return LoadNewest("evening");
            if (failed) yield break;
            Check(Belongings(Saver.ServerTake()) == evening, "evening: loaded " + evening);
            Mark("open evening");
            yield return InCrewLobby("evening");
            if (failed) yield break;
            yield return Together("in evening too");
            yield return SameCrew("evening");
            yield return Snap("crew_loaded");
            yield return CrewNight(2);
            if (failed) yield break;
            yield return Together("day 2");
            yield return SameCrew("day 2");

            // ---------- a friend pays, the host saves before the train is here ----------
            Settings.trainWaitSeconds = SlowTrain;
            yield return FriendPays("ticket 1", second);
            if (failed) yield break;
            var before = Saver.ServerTake();
            int cash = CashNow;
            Mark("go ticket 1");
            yield return Until(() => Marked("client1", "paid ticket 1"), 40f, "ticket 1: the friend paid");
            if (failed) yield break;
            int fare = cash - CashNow;
            Check(fare == Settings.fares[1], "ticket 1: the host lost $" + fare + " of its cash too");
            Check(Line.Stage == TrainStage.Coming && Saver.ServerSave(), "ticket 1: the game saves itself while the train is on its way");
            var between = SaveFiles.All()[0];
            Check(between.day == 2 && !between.home && between.cash == before.cash && between.change == before.change + fare, "ticket 1: the save gives the fare back, cash $" + before.cash + " before and $" + between.cash + " in the save, of it $" + between.change + " in the pipe");
            // What the friend has on them has to be there again, too.
            var friend = Numbered(ulong.Parse(Read("client1", "ME evening"), Plain)).Body.GetComponent<PlayerCarry>();
            yield return PutOnMe(friend);
            yield return Wait(1f);
            string theirs = OnMe(friend);
            Check(Saver.ServerTake().things.Count(t => t.owner != "" && t.owner != SaveGame.Host && t.hold != SavedHold.Floor) >= 6, "ticket 1: the save knows what the friend has: " + theirs);
            Write("FRIEND " + theirs);
            yield return Until(() => Marked("client1", "friend"), 20f, "ticket 1: the friend sees it in its own hands");
            Check(Line.Stage == TrainStage.Coming, "ticket 1: the train was not here yet");
            yield return LeaveGame("ticket 1");

            // ---------- the same save with HOST GAME ----------
            yield return LoadRoom("room");
            if (failed) yield break;
            yield return InCrewLobby("room");
            if (failed) yield break;
            yield return CanWalk("room");
            friend = Numbered(ulong.Parse(Read("client1", "ME room"), Plain)).Body.GetComponent<PlayerCarry>();
            yield return Until(() => OnMe(friend) == theirs, 10f, "room: the friend has everything again: " + theirs);
            if (OnMe(friend) != theirs) Step("  it has " + OnMe(friend));
            yield return Until(() => Marked("client1", "friend again"), 20f, "room: the friend sees it in its own hands again");
            yield return Snap("crew_friend_has");
            yield return TakeOff(friend);
            yield return Together("walks");
            Check(Line.Stage == TrainStage.Away && Day.DayNumber == 2 && Day.Phase == DayPhase.Lobby, "room: day 2, no train is ordered:" + DayText);
            Check(Saver.ServerTake().cash == before.cash, "room: the crew owns as much cash as before the ticket, $" + before.cash);
            yield return SameCrew("room");
            // Somebody stands below, so the platform stays there and the pipe pays.
            Below(new Vector3(-3.4f, 0f, 8.6f), new Vector3(0f, 4.6f, -5f));
            GameServices.Lift.Send(LiftBottom);
            yield return Until(() => Bill.Change == 0, 60f, "room: the pipe pays the fare back");
            yield return Wait(2f);
            Check(CashNow == cash, "room: $" + CashNow + " lie in the lobby, before the ticket it was $" + cash);
            GameServices.LocalBody.Teleport(Place(0), -90f);
            yield return Together("paid back");
            yield return SameCrew("paid back");

            // ---------- paid again, and away in the cave ----------
            yield return FriendPays("ticket 2", second);
            if (failed) yield break;
            before = Saver.ServerTake();
            Mark("go ticket 2");
            yield return Until(() => Marked("client1", "paid ticket 2"), 40f, "ticket 2: the friend paid");
            yield return CrewTrip("trip 2", second);
            if (failed) yield break;
            yield return Seated("trip 2");
            yield return LeaveGame("trip 2");
            yield return LoadNewest("trip 2");
            if (failed) yield break;
            var after = Saver.ServerTake();
            Check(after.day == 2 && !after.home && after.cash == before.cash && after.ore == before.ore, "trip 2: who leaves in the cave has day 2 and the cash of before, $" + after.cash + " and ore worth $" + after.ore);
            Mark("crewdone");
            yield return Wait(1f);
            yield return LeaveGame("end");
        }

        // ---------- the friends ----------

        // The first friend: its own machine shows what the host says it has on it.
        private IEnumerator SameOnMe(string step, string what)
        {
            yield return Until(() => Read("host", "FRIEND") != null, 60f, what + ": the host has given this player something");
            if (failed) yield break;
            string theirs = Read("host", "FRIEND").Trim();
            var me = Numbered(OwnId).Body.GetComponent<PlayerCarry>();
            yield return Until(() => OnMe(me) == theirs, 15f, what + ": this player has " + theirs);
            if (OnMe(me) != theirs) Step("  it has " + OnMe(me));
            yield return Snap("crew_friend_" + what.Replace(" ", ""));
            Mark(step);
        }

        private IEnumerator CrewClient()
        {
            Devices();
            yield return JoinCrew("start", false);
            if (failed) yield break;
            yield return InCrewLobby("start");
            if (failed) yield break;
            yield return SameCrew("start");
            int first = Settings.openCaves[0], second = Settings.openCaves[1];
            yield return CrewTrip("trip 1", first);
            if (failed) yield break;
            yield return Seated("trip 1");
            yield return Until(() => AtHome, 180f, "trip 1: home");
            if (failed) yield break;
            yield return Wait(1f);
            Check(SelfAlive && Platforms.Riding == Platforms.Train, "trip 1: this player rode home alive");
            yield return Together("home");

            yield return Until(InMenu, 60f, "evening: the host left, back in the menu");
            if (failed) yield break;
            yield return JoinCrew("evening", false);
            if (failed) yield break;
            yield return InCrewLobby("evening");
            if (failed) yield break;
            yield return CanWalk("evening");
            yield return Together("in evening too");
            yield return SameCrew("evening");
            yield return CrewNight(2);
            if (failed) yield break;
            yield return Together("day 2");
            yield return SameCrew("day 2");

            Settings.trainWaitSeconds = SlowTrain;
            yield return FriendPays("ticket 1", second);
            if (failed) yield break;
            if (seat == 1) yield return SameOnMe("friend", "ticket 1");
            yield return Until(InMenu, 120f, "ticket 1: the host left, back in the menu");
            if (failed) yield break;
            yield return JoinCrew("room", true);
            if (failed) yield break;
            yield return Until(() => Crew is { Waiting: false }, 180f, "room: the host starts the game");
            if (failed) yield break;
            yield return InCrewLobby("room");
            if (failed) yield break;
            yield return CanWalk("room");
            Check(!menu.Front.On, "room: the waiting room is closed");
            if (seat == 1) yield return SameOnMe("friend again", "room");
            yield return Together("walks");
            yield return SameCrew("room");
            yield return Together("paid back");
            yield return SameCrew("paid back");

            yield return FriendPays("ticket 2", second);
            if (failed) yield break;
            yield return CrewTrip("trip 2", second);
            if (failed) yield break;
            yield return Seated("trip 2");
            yield return Until(InMenu, 60f, "trip 2: the host left in the cave, back in the menu");
            yield return Until(() => Marked("host", "crewdone"), 120f, "the host is done");
        }
    }
}
