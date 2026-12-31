using System.Collections;
using System.Linq;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // -home: three windows. Who died on a trip wakes up in the crew quarters when somebody came home by train.
    // The host runs -netsmoke host -home, the others -netsmoke client -home -seat 1 and 2, started one after the other.
    // Trip 1: both clients die, the first one by a fall into the chasm when the cave has one, the host comes home. The second client's machine loads the lobby slower than the train
    // waits, so it has to wake up later than the first one, and in the lobby, not in the cave it still shows.
    // Then the host dies on the square and comes back there. Trip 2: the host dies and the clients come home.
    // Trip 3: the first client dies and leaves before the train is home, then the host dies too, so the last client
    // comes home with one dead player.
    public sealed partial class NetSmoke
    {
        private bool homeRun;

        private static IPlayer Numbered(ulong id) => PlayerRegistry.All.FirstOrDefault(p => p.ClientId == id);
        private static bool Lives(ulong id) => Numbered(id) is { IsAlive: true };

        private static bool Sleeps(ulong id, int room) =>
            Numbered(id) is { IsAlive: true } player && Flat(player.Body.position, Quarter(room)) < 1f && player.Body.position.y > 4f;

        private static bool AtHome => Stage(TrainStage.Waiting, false) && Day.Phase == DayPhase.Settlement && InLobby() && !GameServices.World.CaveReady;

        private IEnumerator HomeTrip(int trip)
        {
            Line.Order(CaveWanted);
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 180f, "home " + trip + ": in the cave");
            if (failed) yield break;
            yield return Wait(2f);
            Check(PlayerRegistry.All.All(p => p.IsAlive), "home " + trip + ": the whole crew is there alive");
        }

        private IEnumerator HomeHost()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 3 && Day != null && Line != null, 90f, "the host sees 3 players");
            if (failed) yield break;
            var ids = PlayerRegistry.All.Select(p => p.ClientId).OrderBy(connection.SlotOf).ToArray();

            // ---------- trip 1: the host comes home alone ----------
            yield return HomeTrip(1);
            if (failed) yield break;
            var settings = Settings;
            float patience = settings.loadTimeoutSeconds;
            settings.loadTimeoutSeconds = SlowPatience;
            Mark("slowhome");
            Numbered(ids[2]).ServerKill(DeathCause.Other);
            // The first client drops into the chasm by itself. A cave without one: it is killed like the other.
            yield return Until(() => Marked("client1", "fell1"), 25f, "home 1: the first client tried the chasm");
            Step("home 1: the first client " + (Lives(ids[1]) ? "found no chasm in this cave" : "died in the chasm"));
            Numbered(ids[1]).ServerKill(DeathCause.Other);
            Check(Seat(HostSeat), "home 1: the host stands in the train");
            yield return Until(() => Stage(TrainStage.Loading, false), Day.SecondsLeft + 40f, "home 1: the train is in the tunnel");
            Check(!Lives(ids[1]) && !Lives(ids[2]), "home 1: on the way home they are still dead");
            yield return Until(() => Stage(TrainStage.Waiting, false) && Day.Phase == DayPhase.Settlement, 60f, "home 1: the train is home");
            settings.loadTimeoutSeconds = patience;
            if (failed) yield break;
            yield return Until(() => Sleeps(ids[1], 1), 3f, "home 1: the first client woke up in quarter 1");
            Check(!Lives(ids[2]), "home 1: the second one still loads and is not woken up in a cave");
            yield return Until(() => Sleeps(ids[2], 2), 40f, "home 1: the second one woke up in quarter 2 once its lobby stood");
            Check(OpenQuarters == "1110", "home 1: three quarters are open (" + OpenQuarters + ")");
            yield return Until(() => Marked("client1", "woke1") && Marked("client2", "woke1"), 20f, "home 1: both say so themselves");

            // ---------- a death at home ----------
            Numbered(ids[0]).ServerKill(DeathCause.Other);
            yield return Wait(3f);
            Check(!SelfAlive, "square: the host lies on the floor for a moment");
            yield return Until(() => SelfAlive, 6f, "square: it is back without an order");
            yield return Wait(.5f);
            Check(Flat(Self.position, Place(0)) < 1f, "square: on its lobby place, " + Text(Self.position));

            // ---------- trip 2: the clients come home without the host ----------
            yield return HomeTrip(2);
            if (failed) yield break;
            Mark("aboard2");
            yield return Until(() => Marked("client1", "aboard2") && Marked("client2", "aboard2"), 20f, "home 2: the clients stand in the train");
            Numbered(ids[0]).ServerKill(DeathCause.Other);
            yield return Until(() => AtHome, Day.SecondsLeft + 100f, "home 2: the train is home");
            if (failed) yield break;
            yield return Until(() => Sleeps(ids[0], 0), 3f, "home 2: the host woke up in quarter 0");
            Check(Lives(ids[1]) && Lives(ids[2]), "home 2: the clients are alive");

            // ---------- trip 3: a dead player leaves on the way ----------
            yield return HomeTrip(3);
            if (failed) yield break;
            Mark("aboard3");
            yield return Until(() => Marked("client2", "aboard3"), 20f, "home 3: the second client stands in the train");
            Numbered(ids[1]).ServerKill(DeathCause.Other);
            yield return Until(() => Players == 2, 20f, "home 3: the dead client left the game");
            Numbered(ids[0]).ServerKill(DeathCause.Other);
            yield return Until(() => AtHome, Day.SecondsLeft + 100f, "home 3: the train is home");
            if (failed) yield break;
            yield return Until(() => Sleeps(ids[0], 0), 3f, "home 3: the host woke up, nobody waited for the one that left");
            Check(Players == 2 && Lives(ids[2]), "home 3: two are left, both alive");
            Mark("homedone");
            yield return Wait(3f);
        }

        private IEnumerator HomeClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 3 && Day != null && Line != null, 90f, "the client sees 3 players");
            if (failed) yield break;

            if (seat == 1)
            {
                yield return Until(() => Marked("host", "slowhome"), 240f, "home 1: in the cave");
                if (failed) yield break;
                yield return WorldTest("abyss");
                Mark("fell1");
            }
            yield return Until(() => Marked("host", "slowhome") && !SelfAlive, 240f, "home 1: this client died in the cave");
            yield return Until(() => Stage(TrainStage.Loading, false), Day.SecondsLeft + 60f, "home 1: the train is in the tunnel");
            // Longer than the host waits and the train rolls in.
            if (seat == 2) System.Threading.Thread.Sleep(Mathf.RoundToInt((SlowPatience + GameServices.World.TrainSeconds(TrainStage.Arriving) + 5f) * 1000f));
            yield return Until(() => SelfAlive, 60f, "home 1: it lives again without an order");
            yield return Wait(1f);
            Check(AtHome, "home 1: in the lobby, during the settlement");
            Check(Flat(Self.position, Quarter(seat)) < 1f && Self.position.y > 4f, "home 1: in quarter " + seat + ", " + Text(Self.position));
            Check(Self.GetComponent<CharacterController>().enabled && Platforms.Riding == Platforms.None, "home 1: it can walk and does not ride the train");
            yield return Snap("home_quarter" + seat);
            Mark("woke1");

            yield return Until(() => Marked("host", "aboard2"), 240f, "home 2: in the cave");
            if (failed) yield break;
            Check(Seat(seat == 1 ? HostSeat : ClientSeat), "home 2: this client stands in the train");
            Mark("aboard2");
            yield return Until(() => AtHome, Day.SecondsLeft + 100f, "home 2: the train is home");
            Check(SelfAlive, "home 2: this client came home alive");

            yield return Until(() => Marked("host", "aboard3"), 240f, "home 3: in the cave");
            if (failed) yield break;
            if (seat == 1)
            {
                yield return Until(() => !SelfAlive, 30f, "home 3: this client died");
                yield return Wait(1f);
                connection.Leave();
                yield return Until(InMenu, 15f, "home 3: and left the game");
                yield break;
            }
            Check(Seat(HostSeat), "home 3: this client stands in the train");
            Mark("aboard3");
            yield return Until(() => Marked("host", "homedone"), Day.SecondsLeft + 120f, "home 3: the host is done");
            Check(SelfAlive && Players == 2, "home 3: this client came home alive");
        }
    }
}
