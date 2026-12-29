using System.Collections;
using System.Linq;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // -quarters: four windows. The host waits in the fourth crew quarter while two players leave, and one of them comes
    // back. A quarter that is open for one is open for everybody, also for the one who has just joined.
    // The host runs -netsmoke host -quarters, the others -netsmoke client -quarters -seat 1, 2 and 3.
    public sealed partial class NetSmoke
    {
        private static readonly Vector3 FourthQuarter = new(15.2f, 4.4f, -20.86f);
        private bool quartersRun;
        private int seat;

        private static string OpenQuarters => Rooms ? string.Concat(Enumerable.Range(0, CaveTest.Quarters.Count).Select(i => Rooms.IsOpen(i) ? "1" : "0")) : "-";

        private IEnumerator Quarters(string step, int players, string open)
        {
            yield return Until(() => Players == players && OpenQuarters == open, 10f, "quarters " + step + ": " + players + " players, open " + open);
            // It has to stay like that, not only to pass by.
            yield return Wait(2f);
            Check(OpenQuarters == open, "quarters " + step + ": still " + OpenQuarters);
            Mark(step);
        }

        private IEnumerator All(string step, params int[] seats) =>
            Until(() => seats.All(s => Marked("client" + s, step)), 40f, "quarters " + step + ": the others see the same");

        private IEnumerator QuartersHost()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Until(() => Players == 4, 90f, "the host sees 4 players");
            if (failed) yield break;
            yield return Quarters("four", 4, "1111");
            yield return All("four", 1, 2, 3);
            GameServices.LocalBody.Teleport(FourthQuarter, 45f);
            yield return Wait(1.5f);
            yield return Snap("host_fourth_quarter");
            Mark("inside");
            yield return Quarters("two", 2, "1101");
            yield return All("two", 1);
            Mark("come back");
            yield return Quarters("three", 3, "1111");
            yield return All("three", 1, 2);
            if (failed) yield break;

            // A thing somebody left there keeps it open as well.
            var ore = PutOre(GoldType, 2f, FourthQuarter + Vector3.up * .4f);
            yield return Wait(1f);
            GameServices.LocalBody.Teleport(Place(0), -90f);
            yield return Quarters("ore", 3, "1111");
            yield return All("ore", 1, 2);
            if (ore) ore.Despawn();
            yield return Quarters("shut", 3, "1110");
            yield return All("shut", 1, 2);

            // Leaning on the shutter from outside does not open it.
            var shutter = Rooms.transform.Cast<Transform>().Where(t => t.gameObject.activeSelf && t.name == "Shutter")
                .OrderBy(t => Flat(t.position, FourthQuarter)).First();
            var away = -new Vector3(shutter.position.x, 0f, shutter.position.z).normalized;
            GameServices.LocalBody.Teleport(shutter.position + away * .45f, 135f);
            yield return Wait(2f);
            Check(Flat(Self.position, shutter.position) < .8f && OpenQuarters == "1110", "quarters: the shutter stays down for the one in front of it (" +
                Flat(Self.position, shutter.position).ToString("0.00", Plain) + " m, " + OpenQuarters + ")");
            yield return Snap("host_shutter");
            Mark("done");
            yield return Wait(4f);
        }

        private IEnumerator QuartersClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 4, 90f, "the client sees 4 players");
            if (failed) yield break;
            yield return Quarters("four", 4, "1111");
            yield return Until(() => Marked("host", "inside"), 60f, "the host went into the fourth quarter");
            if (seat > 1)
            {
                yield return Wait(1f);
                connection.Leave();
                yield return Until(InMenu, 15f, "the client left");
                if (seat == 3) yield break;
                yield return Until(() => Marked("host", "come back"), 60f, "it may come back");
                yield return Join("rejoin");
                if (failed) yield break;
            }
            else yield return Quarters("two", 2, "1101");
            yield return Quarters("three", 3, "1111");
            yield return Until(() => Marked("host", "ore"), 60f, "the host left an ore there");
            yield return Quarters("ore", 3, "1111");
            yield return Quarters("shut", 3, "1110");
            yield return Until(() => Marked("host", "done"), 60f, "the host is done");
            Check(OpenQuarters == "1110", "quarters end: " + OpenQuarters);
        }
    }
}
