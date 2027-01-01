using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Everything that lives in a cave comes in one shift, one trip:
    //     -netsmoke host|client -day -allmonsters -shift 240 [-cave <0 to 2>] [-port <n>] [-out <folder>]
    // Both stand in the train. The calm part is empty, then one after the other comes, each kind once. The client sees
    // the same ones, nobody in the train is hurt, and none of them rides home.
    public sealed partial class NetSmoke
    {
        private bool allMonstersRun;

        private static string Kind(NetworkObject thing) => thing.GetComponent<ICaveColony>()?.Encounter ?? (thing.GetComponent("MonsterAI") ? "Vesper" : null);

        // The names of all monsters and colonies on this machine.
        private static List<string> KindsHere() =>
            NetworkManager.Singleton.SpawnManager.SpawnedObjectsList.Where(t => t).Select(Kind).Where(k => k != null).OrderBy(k => k).ToList();

        private IEnumerator AllMonstersHost()
        {
            GameEvents.PlayerDied += info => deaths.Add(info);
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 90f, "the host sees 2 players and the day manager");
            if (failed) yield break;
            yield return MonsterTrip(1);
            if (failed) yield break;

            var settings = Resources.FindObjectsOfTypeAll<CaveMonsterSettings>().First();
            float shift = ((DayManager)Day).ShiftSeconds;
            int expected = Lairs.Expected;
            Check(expected == Lairs.Prefabs.Distinct().Count(), "all: every kind is expected in this cave (" + expected + ")");
            Check(KindsHere().Count == 0, "all: the shift starts calm");
            var came = new List<string>();
            while (came.Count < expected && Day.SecondsLeft > 8f && Stage(TrainStage.Waiting, true))
            {
                var here = KindsHere();
                foreach (string kind in here.Except(came).ToList())
                {
                    came.Add(kind);
                    float share = 1f - Day.SecondsLeft / shift;
                    Step("measure all: " + kind + " came as number " + came.Count + " after " + share.ToString("0.00", Plain) + " of the shift");
                    // Vesper may wait for a place out of sight, a colony for the ores: half a minute at most.
                    float at = Mathf.Lerp(settings.arriveAt, settings.lastAt, (came.Count - 1f) / (expected - 1f));
                    Check(share >= settings.arriveAt - .01f && share >= at - settings.spread - .01f && share <= at + settings.spread + 30f / shift, "all: " + kind + " came in its time");
                }
                yield return null;
            }
            Check(came.Count == expected && KindsHere().Count == expected, "all: everything is in the cave at once, each kind once (" + string.Join(", ", KindsHere()) + ")");
            Write("KINDS " + string.Join(",", KindsHere()));
            yield return Until(() => Marked("client", "seen"), 20f, "all: the client compared");
            yield return Wait(3f);
            Check(deaths.Count == 0, "all: nobody in the train was hurt");
            EndShiftIn(2.5f);
            yield return Until(() => Stage(TrainStage.Leaving, false), 20f, "all: the train leaves");
            yield return Wait(.5f);
            Check(KindsHere().Count == 0, "all: they stayed in the cave");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby(), 90f, "all: the train is home");
            yield return Until(() => Marked("client", "end"), 25f, "all: the client is home too");
            Step("the host quits now");
        }

        private IEnumerator AllMonstersClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 30f, "the client stands in the lobby and sees 2 players");
            // As in the other runs: the client takes its seat as soon as the doors are open.
            yield return Until(() => Stage(TrainStage.Boarding, true), 90f, "the train stands at the platform");
            if (failed) yield break;
            yield return Wait(1f);
            Check(Seat(ClientSeat), "the client stands in the train");
            yield return Until(() => Read("host", "KINDS") != null, 400f, "all: the host has everything in the cave");
            if (failed) yield break;
            string told = Read("host", "KINDS").Trim();
            yield return Until(() => string.Join(",", KindsHere()) == told, 5f, "all: the same ones on the client (" + told + ")");
            Mark("seen");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !GameServices.World.CaveReady, 200f, "all: the client's machine is home");
            Check(KindsHere().Count == 0, "all: nothing came along to the lobby");
            Mark("end");
        }
    }
}
