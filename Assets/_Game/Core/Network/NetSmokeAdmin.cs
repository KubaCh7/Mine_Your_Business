using System.Collections;
using System.Linq;
using MineYourBusiness.Monsters;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // The admin test of NetSmoke:
    //     -netsmoke host|client -admin -shift 240 [-shots <folder>], the client also with -adminkeyfile <file with the key>
    // The host gets neither the key nor the team code, because the admin has to work in a game of somebody else.
    // The key never belongs on the command line or in a file of this repository.
    public sealed partial class NetSmoke
    {
        private bool adminRun;
        private const string AdminLine = "ZAŻÓŁĆ 123";

        private IEnumerator Order(string what, AdminAct act, int number = 0, bool good = true, ulong player = 0)
        {
            float asked = Time.unscaledTime;
            Boss.AdminAsk(act, number, player);
            yield return Until(() => Boss.TeamLineAt >= asked, 5f, "admin: the host answered to \"" + what + "\"");
            if (failed) yield break;
            Check(Boss.TeamLineBad != good, "admin: " + what + ": " + Boss.TeamLine);
            yield return Wait(.6f);
        }

        private IEnumerator AdminHost()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 60f, "both players stand in the lobby");
            if (failed) yield break;
            Check(!AdminKey.Have, "admin: the host has no key");
            yield return Until(() => Marked("client", "gifts"), 60f, "admin: the client has given its gifts");
            if (failed) yield break;
            Check(!Boss.IsAdmin && !Boss.TeamMember, "admin: the host is neither admin nor on the team");
            Check(Boss.Notice == AdminLine, "admin: the message is on the host's screen: " + Boss.Notice);
            yield return Snap("admin_message_host");
            // Somebody without the key asks the host anyway: nothing may happen.
            int before = Spawned<OreItem>().Count;
            Boss.AdminAsk(AdminAct.Cash, 500, Other().ClientId);
            yield return Wait(1f);
            Check(Spawned<OreItem>().Count == before, "admin: a player who is not the admin gets nothing");
            Mark("refused");
            // The rights, lent and taken back.
            yield return Until(() => Boss.IsAdmin, 15f, "admin: the host has got the rights");
            if (failed) yield break;
            Check(!Boss.IsKeyAdmin && Boss.Notice == "YOU ARE AN ADMIN NOW. PRESS F7", "admin: the host reads it: " + Boss.Notice);
            yield return Order("$500 from the new admin", AdminAct.Cash, 500, true, Other().ClientId);
            Check(Spawned<OreItem>().Count == before + 1, "admin: the new admin can give things");
            Boss.AdminAsk(AdminAct.Rights, 0, Other().ClientId);
            Boss.AdminAsk(AdminAct.Rights, 0, NetworkManager.Singleton.LocalClientId);
            yield return Wait(1f);
            Check(Boss.IsAdmin && Boss.AdminLent(NetworkManager.Singleton.LocalClientId), "admin: only the one with the key changes the rights");
            Mark("lent");
            yield return Until(() => !Boss.IsAdmin, 15f, "admin: the rights are gone again");
            if (failed) yield break;
            Boss.AdminAsk(AdminAct.Cash, 500, Other().ClientId);
            yield return Wait(1f);
            Check(Spawned<OreItem>().Count == before + 1, "admin: without the rights nothing comes");
            Mark("taken");
            yield return Until(() => Marked("client", "days"), 120f, "admin: the client is done with the days");
            if (failed) yield break;
            Check(Day.DayNumber == 2 && Day.DayInQuota == 2, "admin: it is day 2 for the host too");
            Line.Order(0);
            yield return Until(() => Shifting && GameServices.World.CaveReady, 180f, "admin: in the cave");
            if (failed) yield break;
            Mark("cave");
            yield return Until(() => Marked("client", "watching"), 90f, "admin: the client watches the host");
            if (failed) yield break;
            Other().ServerKill(DeathCause.Monster);
            Other().ServerTakeDamage(500, DeathCause.Other);
            yield return Wait(.5f);
            Check(Other().IsAlive, "admin: who watches cannot be killed");
            Mark("hit");
            yield return Until(() => Boss.CaveInAge >= 0f, 180f, "admin: the mine came down");
            yield return Until(() => AtHome, 120f, "admin: the train is home");
            Mark("over");
            yield return Until(() => Marked("client", "over"), 30f, "admin: the client is done");
        }

        private IEnumerator AdminClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 30f, "the client stands in the lobby");
            if (failed) yield break;
            Check(AdminKey.Have, "admin: the client was started with the right key");
            yield return Until(() => Boss.IsAdmin, 15f, "admin: the host knows the admin");
            if (failed) yield break;
            Check(!Boss.TeamHost, "admin: the host has no team code");

            ulong host = Other().ClientId;
            int things = Spawned<OreItem>().Count;
            yield return Order("$1000 for the host", AdminAct.Cash, 1000, true, host);
            yield return Order("gold for the host", AdminAct.Ore, GoldType, true, host);
            Check(Spawned<OreItem>().Count == things + 3, "admin: two stacks and one ore are there");
            Check(Spawned<OreItem>().Count(o => Flat(o.transform.position, Other().Body.position) < 3f) >= 3, "admin: they lie beside the host");
            yield return Order("cash for nobody", AdminAct.Cash, 100, false, 99);
            yield return Order("a monster in the lobby", AdminAct.Monster, (int)CaveMonster.Encounter.Vesper, false);
            yield return Order("a cave-in in the lobby", AdminAct.CaveIn, 1, false);
            Boss.AdminSay("<b>" + AdminLine.ToLowerInvariant() + "\n");
            yield return Until(() => Boss.Notice == "B" + AdminLine, 5f, "admin: marks and line ends are taken out of a message");
            Boss.AdminSay(AdminLine);
            yield return Until(() => Boss.Notice == AdminLine, 5f, "admin: the message is on the own screen");
            if (failed) yield break;
            Mark("gifts");
            yield return Until(() => Marked("host", "refused"), 30f, "admin: the host is done with the gifts");
            if (failed) yield break;
            Check(Boss.IsKeyAdmin, "admin: the client is the one with the key");
            yield return Order("rights for nobody", AdminAct.Rights, 1, false, 99);
            yield return Order("rights for itself", AdminAct.Rights, 1, false, NetworkManager.Singleton.LocalClientId);
            yield return Order("rights for the host", AdminAct.Rights, 1, true, host);
            yield return Until(() => Marked("host", "lent"), 30f, "admin: the host has used the rights");
            if (failed) yield break;
            Check(Boss.AdminLent(host) && Boss.IsKeyAdmin, "admin: the client sees who has the rights");
            yield return Order("no more rights for the host", AdminAct.Rights, 0, true, host);
            yield return Until(() => Marked("host", "taken"), 30f, "admin: the host has lost the rights");
            if (failed) yield break;
            yield return AdminPage();
            yield return AdminMoves(host);

            yield return Order("day 5", AdminAct.Day, 5);
            Check(Day.DayNumber == 5 && Day.DayInQuota == 2 && ((QuotaManager)GameServices.Quota).Round == 1, "admin: day 5 is the second day of the second quota");
            yield return Order("day 0", AdminAct.Day, 0, false);
            yield return Order("day 2", AdminAct.Day, 2);
            Check(((QuotaManager)GameServices.Quota).Round == 0, "admin: day 2 belongs to the first quota");
            // The client watches from the square while the train takes the crew away.
            yield return Order("the square before the ride", AdminAct.Go, (int)TeamPlace.Square);
            TeamPerks.WatchFirst = host;
            yield return Order("watch the host in the lobby", AdminAct.Watch, 1, true, host);
            Mark("days");

            yield return Until(() => Marked("host", "cave"), 200f, "admin: the host is in the cave");
            yield return Until(() => Shifting && GameServices.World.CaveReady, 30f, "admin: in the cave");
            if (failed) yield break;
            yield return Wait(2f);
            Check(TeamPerks.Watching(NetworkManager.Singleton.LocalClientId) && SelfAlive, "admin: the client still watches after the ride");
            Check(Vector3.Distance(GameServices.LocalBody.Eyes.transform.position, Other().Body.position) < 4.5f, "admin: the camera came to the cave with the host");
            Check(GameServices.World.InTrain(Self.position + Vector3.up * .5f), "admin: the body of the client rode along in the train");
            yield return Snap("admin_watch_after_ride");
            yield return Order("stop watching after the ride", AdminAct.Watch);
            yield return Order("a day in the cave", AdminAct.Day, 3, false);
            yield return Order("Vesper", AdminAct.Monster, (int)CaveMonster.Encounter.Vesper);
            yield return Order("the lift from the cave", AdminAct.Go, (int)TeamPlace.Lift, false);
            yield return Order("the deep end", AdminAct.Go, (int)TeamPlace.DeepEnd);
            Check(!GameServices.World.InTrain(Self.position), "admin: the client is deep in the cave");
            yield return WatchTheHost();
            yield return Order("back to the train", AdminAct.Go, (int)TeamPlace.Train);
            yield return Until(() => GameServices.World.InTrain(Self.position + Vector3.up * .5f), 3f, "admin: the client is in the train again");
            yield return InFrontOfMe();
            yield return Order("a cave-in with warning", AdminAct.CaveIn);
            Check(Day.SecondsLeft <= Boss.CaveInWarning + .5f && Boss.CaveInAge < 0f, "admin: the warning runs, " + Day.SecondsLeft.ToString("0") + " s left");
            yield return Order("the same again", AdminAct.CaveIn, 0, false);
            yield return Snap("admin_warning");
            yield return Order("a cave-in at once", AdminAct.CaveIn, 1);
            yield return Until(() => Boss.CaveInAge >= 0f, 5f, "admin: the mine comes down");
            yield return Snap("admin_cave_in");
            yield return Until(() => AtHome, 120f, "admin: the train is home");
            Mark("over");
            yield return Until(() => Marked("host", "over"), 30f, "admin: the host is done");
        }

        // Teleport, flight and speed, in the lobby.
        private IEnumerator AdminMoves(ulong host)
        {
            ulong me = NetworkManager.Singleton.LocalClientId;
            foreach (var place in new[] { TeamPlace.Square, TeamPlace.Lift, TeamPlace.Quarters, TeamPlace.Shop, TeamPlace.Workshop, TeamPlace.Bar, TeamPlace.Casino, TeamPlace.Boss })
            {
                var was = Self.position;
                yield return Order("go to " + place, AdminAct.Go, (int)place);
                if (failed) yield break;
                Check(place == TeamPlace.Square || Vector3.Distance(was, Self.position) > 2f, "admin: the client moved to " + Text(Self.position));
                if (place == TeamPlace.Lift) Check(GameServices.World.OnLift(Self.position), "admin: it stands on the lift");
                yield return Snap("admin_go_" + place);
            }
            yield return Order("the deep end from the lobby", AdminAct.Go, (int)TeamPlace.DeepEnd, false);
            yield return Order("go to myself", AdminAct.GoTo, 0, false, me);
            yield return Order("go to the host", AdminAct.GoTo, 0, true, host);
            Check(Flat(Other().Body.position, Self.position) < 4f, "admin: the client is beside the host");
            yield return Order("go to the square", AdminAct.Go, (int)TeamPlace.Square);
            yield return Order("the shop, away from the host", AdminAct.Go, (int)TeamPlace.Shop);
            yield return Order("bring the host", AdminAct.Bring, 0, true, host);
            yield return Until(() => Flat(Other().Body.position, Self.position) < 4f, 3f, "admin: the host is beside the client");
            if (failed) yield break;

            yield return Order("back to the square", AdminAct.Go, (int)TeamPlace.Square);
            yield return Order("flying on", AdminAct.Fly, 1);
            Check(TeamPerks.Has(me, TeamPerk.Fly) && !TeamPerks.Has(host, TeamPerk.Fly) && !Boss.TeamMember, "admin: only the client flies, without the team code");
            var from = Self.position;
            yield return Wait(1.5f);
            Check(Vector3.Distance(Self.position, from) < .3f, "admin: who flies does not fall or drift");
            yield return Order("flying off", AdminAct.Fly);
            Check(!TeamPerks.Has(me, TeamPerk.Fly), "admin: the client walks again");
            yield return Order("speed x3", AdminAct.Speed, 30);
            Check(Mathf.Approximately(TeamPerks.Speed(me), 3f) && TeamPerks.Speed(host) == 1f, "admin: only the client is three times as fast");
            yield return Order("speed x100", AdminAct.Speed, 1000);
            Check(Mathf.Approximately(TeamPerks.Speed(me), 5f), "admin: five times is the most");
            yield return Order("normal speed", AdminAct.Speed, 10);
            Check(TeamPerks.Speed(me) == 1f, "admin: normal speed again");
        }

        // The client stands at the deep end and looks at the host in the train.
        private IEnumerator WatchTheHost()
        {
            ulong host = Other().ClientId;
            var stood = Self.position;
            yield return Order("watch myself", AdminAct.Watch, 1, false, NetworkManager.Singleton.LocalClientId);
            TeamPerks.WatchFirst = host;
            TeamPerks.WatchAsThem = false;
            yield return Order("watch the host", AdminAct.Watch, 1, true, host);
            var eyes = GameServices.LocalBody.Eyes.transform;
            Check(GameServices.LocalBody.InputLocked, "admin: the own body gets no keys");
            Check(Vector3.Distance(eyes.position, Other().Body.position) < 4.5f, "admin: the camera is behind the host");
            yield return Snap("admin_watch_behind");
            TeamPerks.WatchAsThem = true;
            yield return Wait(.5f);
            var at = Other().Body.position + Vector3.up * 1.6f;
            Check(Vector3.Distance(eyes.position, at) < .5f && Vector3.Angle(Vector3.ProjectOnPlane(eyes.forward, Vector3.up), Other().Body.forward) < 15f, "admin: the camera looks through the eyes of the host");
            yield return Snap("admin_watch_eyes");
            Mark("watching");
            yield return Until(() => Marked("host", "hit"), 20f, "admin: the host has tried to kill the client");
            if (failed) yield break;
            Check(SelfAlive && Vector3.Distance(Self.position, stood) < 1f, "admin: the client lives and its body stands where it was");
            if (Application.isBatchMode) yield return Order("stop watching", AdminAct.Watch);
            else
            {
                yield return Tap(Key.Escape);
                yield return Until(() => !TeamPerks.Watching(NetworkManager.Singleton.LocalClientId), 3f, "admin: Esc ends it");
                yield return Wait(.3f);
                Check(!GameServices.LocalBody.InputLocked && !CaveTest.Inp.shut, "admin: that Esc opens no pause menu");
            }
            TeamPerks.WatchAsThem = false;
            yield return Wait(.5f);
            Check(!GameServices.LocalBody.InputLocked && Vector3.Distance(eyes.position, Self.position) < 2.5f, "admin: the client is back in its own body");
        }

        // Every kind, before the eyes of the client. The harmless ones first, Vesper last and only for a moment.
        private IEnumerator InFrontOfMe()
        {
            yield return Order("a monster in front of somebody in the train", AdminAct.MonsterHere, (int)CaveMonster.Encounter.Petrified, false);
            var place = Clearing();
            if (!InFront(place, 7f, 0f, out var ahead) && !InFront(place, 5f, 0f, out ahead))
            {
                Fail("admin: the clearing has no room for the test");
                yield break;
            }
            StandAt(place, ahead);
            yield return Wait(1f);
            foreach (var wanted in new[] { CaveMonster.Encounter.Petrified, CaveMonster.Encounter.Briars, CaveMonster.Encounter.Spiders, CaveMonster.Encounter.Vesper })
            {
                float asked = Time.unscaledTime;
                Boss.AdminAsk(AdminAct.MonsterHere, (int)wanted);
                yield return Until(() => Boss.TeamLineAt >= asked, 5f, "admin: the host answered to " + wanted + " in front of me");
                if (failed) yield break;
                // A pit needs more flat floor than a clearing may have.
                if (wanted == CaveMonster.Encounter.Spiders && Boss.TeamLineBad)
                {
                    Check(Boss.TeamLine.StartsWith("NO ROOM"), "admin: the pit says why: " + Boss.TeamLine);
                    continue;
                }
                Check(!Boss.TeamLineBad, "admin: " + wanted + " in front of me: " + Boss.TeamLine);
                yield return Wait(.3f);
                Check(KindsHere().Count(k => k == wanted.ToString()) == 1, "admin: there is one " + wanted);
                Vector3? at = wanted switch
                {
                    CaveMonster.Encounter.Petrified => Spawned<Petrified>().Where(s => s.Count > 0).Select(s => (Vector3?)s.At(0).feet).FirstOrDefault(),
                    CaveMonster.Encounter.Briars => Spawned<BriarRing>().Where(s => s.Count > 0).Select(s => (Vector3?)s.At(0).feet).FirstOrDefault(),
                    CaveMonster.Encounter.Spiders => Spawned<SpiderColony>().Where(s => s.Count > 0).Select(s => (Vector3?)s.At(0).Point).FirstOrDefault(),
                    _ => Spawned<MonsterAI>().Select(s => (Vector3?)s.transform.position).FirstOrDefault()
                };
                if (at is not { } there)
                {
                    Fail("admin: " + wanted + " has no place");
                    continue;
                }
                var way = Vector3.ProjectOnPlane(there - Self.position, Vector3.up);
                float angle = Vector3.Angle(way, Vector3.ProjectOnPlane(Self.forward, Vector3.up));
                Check(way.magnitude < 11f && angle < 50f, "admin: " + wanted + " is " + way.magnitude.ToString("0.0") + " m ahead, " + angle.ToString("0") + " degrees aside");
                yield return Snap("admin_ahead_" + wanted);
            }
            yield return Order("remove Vesper", AdminAct.Dismiss, (int)CaveMonster.Encounter.Vesper);
            yield return Until(() => !KindsHere().Contains("Vesper"), 3f, "admin: Vesper is gone");
            Check(KindsHere().Contains("Petrified"), "admin: the others stay");
            yield return Order("Vesper again", AdminAct.Dismiss, (int)CaveMonster.Encounter.Vesper, false);
            yield return Order("remove all", AdminAct.Dismiss);
            yield return Until(() => KindsHere().Count == 0, 3f, "admin: no monster is left");
            yield return Order("a monster after that", AdminAct.MonsterHere, (int)CaveMonster.Encounter.Petrified);
            yield return Order("remove it", AdminAct.Dismiss, (int)CaveMonster.Encounter.Petrified);
            Seat(ClientSeat);
            yield return Wait(1f);
        }

        // Real key presses, so this part needs a window.
        private IEnumerator AdminPage()
        {
            if (Application.isBatchMode) yield break;
            Devices();
            yield return Tap(Key.F7);
            Check(TheTeamMenu.Open && TheTeamMenu.Count == 1, "admin: F7 shows the admin page only, without the team code");
            yield return Tap(Key.Enter);
            Check(TheTeamMenu.Current == TeamMenu.Page.Admin && TheTeamMenu.Count == 16, "admin: the page has 16 rows");
            yield return Snap("admin_page");
            yield return Tap(Key.UpArrow);
            yield return Tap(Key.Enter);
            yield return Wait(.2f);
            Check(TheTeamMenu.Writing && GameServices.LocalBody.InputLocked, "admin: the keyboard writes, the player stands still");
            foreach (char c in "hello") InputSystem.QueueTextEvent(keys, c);
            yield return Wait(.2f);
            yield return Tap(Key.Backspace);
            yield return Snap("admin_writing");
            yield return Tap(Key.Enter);
            yield return Until(() => Boss.Notice == "HELL", 5f, "admin: the written message goes out: " + Boss.Notice);
            Check(!TheTeamMenu.Writing && !GameServices.LocalBody.InputLocked, "admin: the player can walk again");
            yield return Tap(Key.Enter);
            yield return Tap(Key.Escape);
            yield return Wait(.3f);
            Check(!TheTeamMenu.Writing && TheTeamMenu.Open && !GameServices.LocalBody.InputLocked, "admin: Esc ends the writing and opens no pause menu");
            yield return Tap(Key.F7);
        }
    }
}
