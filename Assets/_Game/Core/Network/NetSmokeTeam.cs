using System;
using System.Collections;
using System.Linq;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // The team menu test of NetSmoke:
    //     -netsmoke host|client -team [-teamcodefile <text file with the code>] [-shots <folder>]
    // The host needs the code. Run it once with the code on both sides, once with a client that has none: that client
    // must stay outside. The code never belongs on the command line or in a file of this repository.
    public sealed partial class NetSmoke
    {
        private bool teamRun;

        private static DayManager Boss => Day as DayManager;
        private static TeamMenu TheTeamMenu => FindFirstObjectByType<TeamMenu>();

        // Asks for one thing and checks what the host answered.
        private IEnumerator Wish(string what, TeamAct act, int number = 0, bool good = true, ulong player = 0)
        {
            float asked = Time.unscaledTime;
            Boss.TeamAsk(act, number, player);
            yield return Until(() => Boss.TeamLineAt >= asked, 5f, "team: the host answered to \"" + what + "\"");
            if (failed) yield break;
            Check(Boss.TeamLineBad != good, "team: " + what + ": " + Boss.TeamLine);
            yield return Wait(.6f);
        }

        // Real key presses, so this part needs a window.
        private IEnumerator TeamPages()
        {
            if (Application.isBatchMode) yield break;
            Devices();
            yield return Tap(Key.F7);
            Check(TheTeamMenu && TheTeamMenu.Open && TheTeamMenu.Count == (Boss.IsAdmin ? 6 : 5), "team: F7 opens the menu with 5 rows");
            yield return Snap("team_0_main");
            for (int i = 0; i < 5; i++)
            {
                yield return Tap(Key.Enter);
                Check(TheTeamMenu.Current == TeamMenu.Page.Player + i && TheTeamMenu.Count > 0, "team: Enter opens page " + TheTeamMenu.Current + ", rows " + TheTeamMenu.Count);
                yield return Snap("team_" + (i + 1) + "_" + TheTeamMenu.Current);
                yield return Tap(Key.Backspace);
                yield return Tap(Key.DownArrow);
            }
            yield return Tap(Key.F7);
            Check(!TheTeamMenu.Open, "team: F7 closes it");
        }

        private IEnumerator TeamHost()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 90f, "the host sees 2 players");
            if (failed) yield break;
            Check(TeamKey.Have, "team: the host was started with the right code");
            yield return Until(() => Boss.TeamHost && Boss.TeamMember, 5f, "team: the host is on the team");
            if (failed) yield break;
            yield return TeamPages();

            // ---------- the lobby ----------
            foreach (var place in new[] { TeamPlace.Square, TeamPlace.Quarters, TeamPlace.Shop, TeamPlace.Workshop, TeamPlace.Bar, TeamPlace.Casino, TeamPlace.OreBay, TeamPlace.Boss })
            {
                yield return Wish("go to " + place, TeamAct.Go, (int)place);
                if (failed) yield break;
                Step("  stands at " + Text(Self.position));
                yield return Snap("team_go_" + place);
            }
            yield return Wish("the deep end from the lobby", TeamAct.Go, (int)TeamPlace.DeepEnd, false);
            yield return Wish("go to the square", TeamAct.Go, (int)TeamPlace.Square);
            int money = Spawned<OreItem>().Count;
            yield return Wish("$1000", TeamAct.Cash, 1000);
            Check(Spawned<OreItem>().Count == money + 2, "team: $1000 are two stacks");
            yield return Wish("gold", TeamAct.Ore, GoldType);
            yield return Wish("a random ore", TeamAct.Ore);
            for (int item = 1; item <= Goods.Pickaxe; item++) yield return Wish("thing " + item, TeamAct.Item, item);
            yield return Wish("a big crystal", TeamAct.Crystal);
            yield return Wish("a cart", TeamAct.Cart);
            yield return Wish("a backpack", TeamAct.Backpack);
            yield return Wish("all upgrades", TeamAct.Upgrades);
            Check(CrewUpgrades.Of(Upgrade.Speed) > 0f, "team: the upgrades count");
            yield return Snap("team_things");
            yield return Wish("pay the quota", TeamAct.PayQuota);
            yield return Wish("bring everybody", TeamAct.BringAll);
            yield return Until(() => Flat(Other().Body.position, Self.position) < 3f, 3f, "team: the other player is here");
            if (failed) yield break;

            // ---------- god mode ----------
            var me = PlayerRegistry.All.First(p => p.ClientId != Other().ClientId);
            yield return Wish("god mode on", TeamAct.Perk, (int)TeamPerk.God);
            me.ServerKill(DeathCause.Monster);
            yield return Wait(.5f);
            Check(me.IsAlive, "team: god mode survives a kill");
            yield return Wish("god mode off", TeamAct.Perk, (int)TeamPerk.God);

            // ---------- the cave ----------
            yield return Wish("order the train", TeamAct.Order);
            yield return Until(() => Boss.Stage == TrainStage.Coming, 5f, "team: the train is coming");
            yield return Wish("skip the waiting", TeamAct.SkipWait);
            yield return Until(() => Shifting && GameServices.World.CaveReady, 180f, "team: in the cave");
            if (failed) yield break;
            yield return Wait(2f);
            yield return Wish("stop the clock", TeamAct.Freeze);
            float left = Day.SecondsLeft;
            yield return Wait(3f);
            Check(Mathf.Abs(Day.SecondsLeft - left) < .5f, "team: the shift clock stands still");
            yield return Wish("the clock again", TeamAct.Freeze);
            left = Day.SecondsLeft;
            yield return Wish("a minute more", TeamAct.Time, 60);
            Check(Day.SecondsLeft > left + 55f, "team: the shift is a minute longer");
            yield return Wish("the deep end", TeamAct.Go, (int)TeamPlace.DeepEnd);
            Step("  stands at " + Text(Self.position));
            yield return Snap("team_deep_end");
            yield return Wish("no monsters", TeamAct.MonstersOff);
            yield return Wish("monsters again", TeamAct.MonstersOff);
            yield return Wish("call Vesper", TeamAct.Monster, (int)CaveMonster.Encounter.Vesper);
            Mark("flight");
            yield return Until(() => Marked("client", "flown"), 90f, "team: the client is done with flying and the chasm");
            if (failed) yield break;

            Other().ServerKill(DeathCause.Other);
            yield return Wait(1f);
            yield return Wish("revive everybody", TeamAct.ReviveAll);
            yield return Until(() => Other().IsAlive, 3f, "team: the other player lives again");
            yield return Wish("all home now", TeamAct.TrainHome);
            yield return Until(() => AtHome, 90f, "team: the train is home");
            if (failed) yield break;
            Check(PlayerRegistry.All.All(p => p.IsAlive), "team: nobody was left behind");
            yield return Wait(2f);
            yield return Wish("sleep now", TeamAct.Sleep);
            yield return Until(() => Day.DayNumber == 2, 60f, "team: it is day 2");
            Mark("over");
            yield return Until(() => Marked("client", "over"), 30f, "team: the client is done");
        }

        private IEnumerator TeamClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null && Boss.TeamHost, 30f, "the client stands in the lobby, the host is on the team");
            if (failed) yield break;
            bool mine = TeamKey.Have;
            if (mine) yield return Until(() => Boss.TeamMember, 15f, "team: the host let the client in");
            else
            {
                yield return Wait(10f);
                Check(!Boss.TeamMember, "team: a client without the code is not on the team");
            }
            if (failed) yield break;
            yield return Until(() => Marked("host", "flight"), 400f, "team: the host is in the cave");
            if (failed) yield break;
            if (mine)
            {
                yield return Wish("flying on", TeamAct.Perk, (int)TeamPerk.Fly);
                var from = Self.position;
                yield return Wait(2f);
                Check(Vector3.Distance(Self.position, from) < .3f, "team: who flies does not fall or drift");
                yield return Wish("flying off", TeamAct.Perk, (int)TeamPerk.Fly);
                yield return Wish("god mode on", TeamAct.Perk, (int)TeamPerk.God);
                yield return WorldTest("abyss");
                yield return Wish("god mode off", TeamAct.Perk, (int)TeamPerk.God);
            }
            Mark("flown");
            yield return Until(() => Marked("host", "over"), 240f, "team: the host is done");
            Check(Boss.TeamMember == mine, "team: the client is " + (mine ? "still" : "still not") + " on the team");
            Mark("over");
        }
    }
}
