using System.Collections;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The host quits in the cave.
    //     -netsmoke host|client -leave     (host with -nomonster)
    // The client must come back to the menu, and nothing of the cave may stay behind there. An exception in any frame
    // after that is an error of this run, as in all the others.
    public sealed partial class NetSmoke
    {
        private bool leaveRun;

        private static int Caves => FindObjectsByType<CaveTest.World>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;

        private bool InCave() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady;

        private IEnumerator LeaveHost()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 90f, "the host sees 2 players");
            if (failed) yield break;
            yield return Wait(1f);
            Line.Order(0);
            yield return Until(InCave, 180f, "leave: the host stands in the cave");
            yield return Until(() => Marked("client", "incave"), 30f, "leave: the client stands there too");
            yield return Wait(2f);
            Step("the host quits now");
        }

        private IEnumerator LeaveClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 30f, "the client stands in the lobby");
            yield return Until(InCave, 200f, "leave: the client stands in the cave");
            if (failed) yield break;
            Check(Caves == 1, "leave: there is one cave (" + Caves + ")");
            Mark("incave");
            yield return Until(InMenu, 60f, "leave: the host quit in the cave and the client is back in the menu");
            yield return Wait(5f);
            Check(InMenu() && Caves == 0, "leave: nothing of the cave is left behind the menu (" + Caves + ")");
        }
    }
}
