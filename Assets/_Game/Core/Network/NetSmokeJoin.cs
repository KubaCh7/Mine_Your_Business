using System.Collections;
using System.Linq;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // -join: two windows, -netsmoke host|client -join -nomonster [-shots <folder>]. Stacks of cash put together, and the map.
    // The client takes $500, joins $200 from the floor and then $130 from the other hand. Then both reach for the same $100
    // with cash in their hands: only one of them gets it. After every step both machines count the same money.
    // Both open the map of the lobby and see the cash that lies there.
    public sealed partial class NetSmoke
    {
        private bool joinRun;
        private const int JoinFrom = -12;

        private OreItem LayCash(int dollars, Vector3 at)
        {
            var stack = Instantiate(OrePrefab(), at, Quaternion.identity).GetComponent<OreItem>();
            stack.ServerSetupCash(dollars);
            stack.NetworkObject.Spawn(true);
            return stack;
        }

        // Free floor on the square, seven places side by side.
        private static Vector3 JoinPlace(float side) => new(JoinFrom - 4f, .05f, side);
        private static OreItem Lying(int dollars) => Cash.FirstOrDefault(c => c.Amount == dollars && !c.IsCarried);
        private static int HeldCash => Hands(Self).Held ? Hands(Self).Held.Amount : 0;

        private IEnumerator Point(int dollars)
        {
            yield return Until(() => Lying(dollars) && Lying(dollars).CanGrab, 8f, "join: $" + dollars + " lies there");
            if (failed) yield break;
            LookAt(Lying(dollars).transform.position);
            yield return Wait(.5f);
        }

        private IEnumerator Grab(int dollars)
        {
            yield return Point(dollars);
            if (failed) yield break;
            Self.GetComponent<PlayerInteractor>().GripLocked = true;
            HandDoes(new HandInput { Grab = true, Grip = true });
            yield return Until(() => HeldCash == dollars, 3f, "join: $" + dollars + " is in the hand");
        }

        private IEnumerator LobbyMapShows(string who)
        {
            yield return Tap(Key.M);
            yield return Wait(.3f);
            var game = FindFirstObjectByType<CaveTest.Game>();
            Check(game.map && game.Plan != null && game.Plan.Level == 0, "map: M opens the map of the lobby on the square");
            if (game.Plan == null) yield break;
            string[] names = { "square", "upstairs", "boss" };
            for (int i = 0; i < names.Length; i++)
            {
                yield return Until(() => game.Plan.Level == i && game.Plan.Ready, 10f, "map: " + names[i] + " is measured");
                if (failed) yield break;
                int floor = game.Plan.Picture.GetPixels32().Count(p => p.a > 0);
                Check(floor > game.Plan.Picture.width * game.Plan.Picture.height / 8, "map: " + names[i] + " has " + floor + " pixels");
                yield return Snap("join_map_" + names[i] + "_" + who);
                yield return Tap(Key.Q);
                yield return Wait(.2f);
            }
            int there = CashMarks.All.Where(m => m.Shown).Sum(m => m.Dollars), lies = Cash.Where(c => !c.IsCarried).Sum(c => c.Amount);
            Check(there == lies && there > 0, "map: $" + there + " is marked, $" + lies + " lies around");
            yield return Tap(Key.M);
            yield return Wait(.2f);
            Check(!game.map, "map: M closes it");
        }

        private IEnumerator JoinHost()
        {
            Devices();
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Bill != null, 90f, "the host sees 2 players");
            if (failed) yield break;
            yield return Wait(3f);
            LayCash(500, JoinPlace(0f) + Vector3.up * .3f);
            LayCash(200, JoinPlace(.7f) + Vector3.up * .3f);
            LayCash(130, JoinPlace(1.4f) + Vector3.up * .3f);
            yield return Wait(1f);
            int all = CashNow;
            Write("CASH " + all);
            Mark("laid");
            yield return Until(() => Marked("client", "joined"), 60f, "join: the client has joined three stacks");
            if (failed) yield break;
            Check(CashNow == all && Cash.Any(c => c.Amount == 830 && c.IsCarried), "join: the host sees $830 in one stack, all money is $" + CashNow + " of $" + all);
            Check(((DayManager)GameServices.Day).ServerTake().cash == all, "join: the saved game has the same money");

            // ---------- both reach for the same stack ----------
            Stand(JoinPlace(.7f) + Vector3.left * 1.1f, JoinPlace(.7f));
            LayCash(60, JoinPlace(.7f) + Vector3.up * .3f);
            yield return Wait(1f);
            yield return Grab(60);
            if (failed) yield break;
            LayCash(100, JoinPlace(.7f) + Vector3.up * .3f);
            yield return Point(100);
            if (failed) yield break;
            all = CashNow;
            Write("RACE " + all);
            Mark("race");
            yield return Until(() => Marked("client", "ready"), 30f, "race: the client is ready");
            HandDoes(new HandInput { Use = true, Grip = true });
            yield return Until(() => Marked("client", "raced"), 20f, "race: the client has reached for it too");
            yield return Wait(.5f);
            Check(CashNow == all && !Lying(100) && Cash.Count(c => c.Amount is 160 or 930) == 1, "race: one of them has it, all money is $" + CashNow + " of $" + all);
            Self.GetComponent<PlayerInteractor>().GripLocked = false;
            yield return Until(() => HeldCash == 0, 3f, "race: the host lets go");
            yield return Wait(1f);
            yield return LobbyMapShows("host");
            yield return Until(() => Marked("client", "done"), 60f, "the client is done");
            connection.Leave();
        }

        private IEnumerator JoinClient()
        {
            Devices();
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Bill != null, 30f, "the client stands in the lobby");
            if (failed) yield break;
            yield return Until(() => Marked("host", "laid"), 60f, "join: the host laid the cash");
            if (failed) yield break;
            int all = int.Parse(Read("host", "CASH"), Plain);
            Stand(JoinPlace(.7f) + Vector3.right * 1.1f, JoinPlace(.7f));
            yield return Wait(.5f);
            yield return Grab(500);
            if (failed) yield break;
            yield return Point(200);
            if (failed) yield break;
            string says = HandDoes(new HandInput { Grip = true });
            Check(says == "Join cash  $500 + $200 = $700", "join: the prompt says \"" + says + "\"");
            yield return Snap("join_prompt");
            HandDoes(new HandInput { Use = true, Grip = true });
            yield return Until(() => HeldCash == 700 && !Lying(200), 3f, "join: $700 in one stack");
            Check(CashNow == all, "join: all money is $" + CashNow + " of $" + all);
            yield return Snap("join_700");

            // The one in the left hand, with nothing under the crosshair.
            HandDoes(new HandInput { Other = true, Grip = true });
            yield return Until(() => Hands(Self).Left is OreItem { Amount: 700 }, 3f, "join: $700 in the left hand");
            yield return Grab(130);
            if (failed) yield break;
            LookAt(GameServices.LocalBody.Eyes.transform.position + new Vector3(1f, .6f, 0f));
            yield return Wait(.5f);
            says = HandDoes(new HandInput { Grip = true });
            Check(says.StartsWith("Join cash  $130 + $700 = $830"), "join: with both hands full the prompt says \"" + says + "\"");
            HandDoes(new HandInput { Use = true, Grip = true });
            yield return Until(() => HeldCash == 830 && Hands(Self).Left == null, 3f, "join: $830 in the right hand, the left one is free");
            Check(CashNow == all, "join: all money is $" + CashNow + " of $" + all);
            yield return Snap("join_830");
            Mark("joined");

            yield return Until(() => Marked("host", "race"), 60f, "race: the host has laid one for both");
            if (failed) yield break;
            all = int.Parse(Read("host", "RACE"), Plain);
            yield return Point(100);
            if (failed) yield break;
            Mark("ready");
            HandDoes(new HandInput { Use = true, Grip = true });
            yield return Wait(1f);
            Mark("raced");
            Check(CashNow == all && HeldCash is 830 or 930, "race: $" + HeldCash + " in the hand, all money is $" + CashNow + " of $" + all);
            Self.GetComponent<PlayerInteractor>().GripLocked = false;
            yield return Until(() => HeldCash == 0, 3f, "race: the client lets go");
            yield return Wait(1f);
            yield return LobbyMapShows("client");
            Mark("done");
        }
    }
}
