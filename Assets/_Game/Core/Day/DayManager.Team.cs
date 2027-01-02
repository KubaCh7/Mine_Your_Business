using System;
using System.Collections.Generic;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // What the team menu (TeamMenu, F7) can ask for. The number and the player that go with it are written behind.
    public enum TeamAct : byte
    {
        Perk,          // TeamPerk to switch on or off
        Heal,
        ReviveAll,
        Cash,          // dollars
        Ore,           // OreTypeId, 0 = a random one
        Crystal,
        Item,          // IGoods.ItemId
        Cart,
        Backpack,
        Upgrades,
        Go,            // TeamPlace
        GoTo,          // the player
        BringAll,
        Time,          // seconds, also negative
        Freeze,
        TrainHome,
        Order,         // cave type
        SkipWait,
        Sleep,
        PayQuota,
        Monster,       // CaveMonster.Encounter
        MonstersOff
    }

    public enum TeamPlace : byte { Train, Square, Quarters, Shop, Workshop, Bar, Casino, OreBay, Boss, DeepEnd, Crystal, Lift }

    // The team menu's work: tools for the developers, so that they can test the game quickly.
    //
    // Everything is done by the host. It takes a wish only from a player who has shown that they know the team code
    // (TeamKey), and only when the host has the code too: in a game hosted by somebody else the menu does nothing.
    // Without the code there is nothing to see and nothing to press.
    public sealed partial class DayManager
    {
        private const float AskEvery = 4f;
        private const int CashStackOf = 500, MostCash = 5000;
        private const float ShortestShift = 5f, LongestShift = 3600f;

        private struct Team : INetworkSerializeByMemcpy
        {
            public ulong Question;                 // 0 = the host is not on the team
            public ulong Id0, Id1, Id2, Id3;       // client id + 1, 0 = empty
            public TeamPerk Perk0, Perk1, Perk2, Perk3;
            public bool Frozen, NoMonsters;

            public ulong Id(int i) => i switch { 0 => Id0, 1 => Id1, 2 => Id2, _ => Id3 };
            public TeamPerk Perk(int i) => i switch { 0 => Perk0, 1 => Perk1, 2 => Perk2, _ => Perk3 };

            public void Set(int i, ulong id, TeamPerk perk)
            {
                if (i == 0) { Id0 = id; Perk0 = perk; }
                else if (i == 1) { Id1 = id; Perk1 = perk; }
                else if (i == 2) { Id2 = id; Perk2 = perk; }
                else { Id3 = id; Perk3 = perk; }
            }

            public int Find(ulong clientId)
            {
                for (int i = 0; i < ConnectionManager.MaxPlayers; i++)
                    if (Id(i) == clientId + 1) return i;
                return -1;
            }
        }

        private readonly NetworkVariable<Team> team = new();
        private float askAt;

        // ---------- read by the menu, on every machine ----------

        public bool TeamHost => IsSpawned && team.Value.Question != 0;
        public bool TeamMember => IsSpawned && TeamPerks.Has(NetworkManager.LocalClientId, TeamPerk.Member);
        public bool ShiftFrozen => team.Value.Frozen;
        public bool MonstersOff => team.Value.NoMonsters;
        // What the host answered last, and when (Time.unscaledTime).
        public string TeamLine { get; private set; } = "";
        public bool TeamLineBad { get; private set; }
        public float TeamLineAt { get; private set; } = float.NegativeInfinity;

        public void TeamAsk(TeamAct act, int number = 0, ulong player = 0)
        {
            if (TeamMember) TeamRpc(act, number, player);
        }

        // ---------- who is on the team ----------

        private void SpawnTeam()
        {
            TeamPerks.Clear();
            team.OnValueChanged += TeamChanged;
            admin.OnValueChanged += AdminChanged;
            AdminChanged(default, admin.Value);
            TeamChanged(default, team.Value);
            askAt = 0f;
            if (!TryGetComponent<TeamMenu>(out _)) gameObject.AddComponent<TeamMenu>();
        }

        private void DespawnTeam()
        {
            team.OnValueChanged -= TeamChanged;
            admin.OnValueChanged -= AdminChanged;
            TeamPerks.Clear();
        }

        private static void TeamChanged(Team before, Team now)
        {
            for (int i = 0; i < ConnectionManager.MaxPlayers; i++) TeamPerks.Set(i, now.Id(i), now.Perk(i));
        }

        // Every frame, on every machine.
        private void TickTeam()
        {
            if (IsServer)
            {
                var now = team.Value;
                if (now.Question == 0)
                {
                    if (!TeamKey.Have) return;
                    now.Question = TeamKey.NewQuestion();
                    now.Set(0, NetworkManager.LocalClientId + 1, TeamPerk.Member);
                    team.Value = now;
                }
                else DropLeavers(now);
                // The clock stands still: the end of the shift moves along with the time.
                if (team.Value.Frozen && InShift)
                {
                    var d = day.Value;
                    d.ShiftEnd += Time.deltaTime;
                    day.Value = d;
                }
                return;
            }
            if (!TeamHost || TeamMember || !TeamKey.Have || Time.unscaledTime < askAt) return;
            askAt = Time.unscaledTime + AskEvery;
            JoinTeamRpc(new FixedString128Bytes(TeamKey.Answer(team.Value.Question, NetworkManager.LocalClientId)));
        }

        private void DropLeavers(Team now)
        {
            bool gone = false;
            for (int i = 0; i < ConnectionManager.MaxPlayers; i++)
            {
                if (now.Id(i) == 0 || NetworkManager.ConnectedClients.ContainsKey(now.Id(i) - 1)) continue;
                now.Set(i, 0, TeamPerk.None);
                gone = true;
            }
            if (gone) team.Value = now;
        }

        [Rpc(SendTo.Server)]
        private void JoinTeamRpc(FixedString128Bytes answer, RpcParams rpc = default)
        {
            ulong client = rpc.Receive.SenderClientId;
            var now = team.Value;
            if (now.Question == 0 || now.Find(client) >= 0 || answer.ToString() != TeamKey.Answer(now.Question, client)) return;
            for (int i = 0; i < ConnectionManager.MaxPlayers; i++)
            {
                if (now.Id(i) != 0) continue;
                now.Set(i, client + 1, TeamPerk.Member);
                team.Value = now;
                return;
            }
        }

        // ---------- the host does it ----------

        [Rpc(SendTo.Server)]
        private void TeamRpc(TeamAct act, int number, ulong player, RpcParams rpc = default)
        {
            ulong client = rpc.Receive.SenderClientId;
            var me = PlayerOf(client);
            if (team.Value.Find(client) < 0 || me == null || !me.Body) return;
            bool good = TeamDo(act, number, player, client, me, out string line);
            Debug.Log("Team menu: player " + client + ", " + act + " " + number + ": " + line);
            TeamLineRpc(new FixedString64Bytes(line), !good, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void TeamLineRpc(FixedString64Bytes line, bool bad, RpcParams target)
        {
            TeamLine = line.ToString();
            TeamLineBad = bad;
            TeamLineAt = Time.unscaledTime;
        }

        private bool InShift => rail.Value.Stage == TrainStage.Waiting && rail.Value.ToCave && day.Value.Phase == DayPhase.Expedition;
        // The crew stands in a place that is built, and nobody is on the way to the other one or asleep.
        private bool Calm => night.Value.Part == NightPart.None && day.Value.Phase != DayPhase.GameOver &&
            (InShift || CrewInLobby || rail.Value.Stage == TrainStage.Boarding);

        // line: what the player reads, at most 61 signs.
        private bool TeamDo(TeamAct act, int number, ulong who, ulong client, IPlayer me, out string line)
        {
            var world = GameServices.World;
            switch (act)
            {
                case TeamAct.Perk: return SwitchPerk((TeamPerk)number, client, out line);
                case TeamAct.Freeze:
                {
                    var now = team.Value;
                    now.Frozen = !now.Frozen;
                    team.Value = now;
                    line = now.Frozen ? "THE SHIFT CLOCK STANDS STILL" : "THE SHIFT CLOCK RUNS AGAIN";
                    return true;
                }
                case TeamAct.MonstersOff:
                {
                    var now = team.Value;
                    now.NoMonsters = !now.NoMonsters;
                    team.Value = now;
                    if (TryGetComponent<CaveMonster>(out var cave)) cave.ServerSwitch(!now.NoMonsters);
                    line = now.NoMonsters ? "NO MONSTERS FROM NOW ON" : "MONSTERS COME AGAIN FROM THE NEXT SHIFT";
                    return true;
                }
                case TeamAct.PayQuota:
                    bool paid = TryGetComponent<QuotaManager>(out var quota) && quota.ServerForgive();
                    line = paid ? "THIS QUOTA IS PAID" : "THE QUOTA IS PAID ALREADY";
                    return paid;
                case TeamAct.Upgrades:
                    var desk = FindFirstObjectByType<UpgradeDesk>();
                    if (desk) desk.ServerFill();
                    line = desk ? "ALL UPGRADES BOUGHT" : "THERE IS NO WORKSHOP";
                    return desk;
            }
            line = "WAIT UNTIL THE TRAIN STOPS";
            if (!Calm || world == null || InShift && !world.CaveReady) return false;
            switch (act)
            {
                case TeamAct.ReviveAll:
                    if (Everyone())
                    {
                        line = "NOBODY IS DEAD";
                        return false;
                    }
                    if (InShift) ReviveInCave();
                    else ReviveAll();
                    line = "EVERYBODY LIVES";
                    return true;
                case TeamAct.Time: return MoveClock(number, out line);
                case TeamAct.TrainHome: return SendHome(out line);
                case TeamAct.Order:
                    line = "THE TRAIN IS NOT FREE";
                    if (rail.Value.Stage != TrainStage.Away && !(rail.Value.Stage == TrainStage.Waiting && !rail.Value.ToCave)) return false;
                    line = "SLEEP FIRST: ONE TRIP A DAY";
                    if (day.Value.Phase != DayPhase.Lobby || OpensOn(number) == 0) return false;
                    ServerOrder(number, me, true);
                    line = "THE TRAIN IS ORDERED";
                    return true;
                case TeamAct.SkipWait:
                {
                    var r = rail.Value;
                    line = "THERE IS NOTHING TO WAIT FOR";
                    if (r.Stage != TrainStage.Coming && r.Stage != TrainStage.Boarding) return false;
                    r.Start = Now - (r.Stage == TrainStage.Coming ? settings.trainWaitSeconds : settings.boardingSeconds);
                    rail.Value = r;
                    line = r.Stage == TrainStage.Coming ? "THE TRAIN IS HERE" : "THE DOORS CLOSE";
                    return true;
                }
                case TeamAct.Sleep:
                    line = "THE CREW SLEEPS ONLY AFTER A TRIP";
                    if (!Tired) return false;
                    SleepThenOrder(-1);
                    line = "GOOD NIGHT";
                    return true;
                case TeamAct.Monster:
                {
                    line = "MONSTERS COME ONLY IN THE CAVE";
                    if (!InShift || !TryGetComponent<CaveMonster>(out var cave)) return false;
                    bool lives = cave.ServerSummon((CaveMonster.Encounter)number);
                    line = lives ? "IT IS IN THE CAVE NOW" : "IT DOES NOT LIVE IN THIS CAVE";
                    return lives;
                }
            }
            // The rest needs a player who stands somewhere.
            line = "YOU ARE DEAD. REVIVE FIRST";
            if (!me.IsAlive) return false;
            line = "GET UP FIRST";
            if (BedOf(client) >= 0) return false;
            switch (act)
            {
                case TeamAct.Heal:
                    if (me is PlayerHealth health) health.ServerHeal();
                    line = "HEALED";
                    return true;
                case TeamAct.Cash: return DropCash(me, number, out line);
                case TeamAct.Ore: return DropOre(me, number, out line);
                case TeamAct.Crystal:
                    line = "THERE IS NO CRYSTAL PREFAB";
                    if (!TryGetComponent<CaveOres>(out var ores) || !ores.CrystalPrefab) return false;
                    var crystal = Instantiate(ores.CrystalPrefab, Ahead(me, 1.6f), Facing(me));
                    crystal.GetComponent<ICrystal>().ServerSetup(30f);
                    crystal.Spawn(true);
                    line = "HERE IS THE BIG CRYSTAL";
                    return true;
                case TeamAct.Item: return DropItem(me, number, out line);
                case TeamAct.Cart:
                    return Drop<Cart>(me, 1.7f, "CART", out line);
                case TeamAct.Backpack:
                    return Drop<Backpack>(me, 1f, "BACKPACK", out line);
                case TeamAct.Go: return GoPlace(me, (TeamPlace)number, out line);
                case TeamAct.GoTo:
                {
                    line = "THAT PLAYER IS NOT THERE";
                    var other = PlayerOf(who);
                    if (other == null || ReferenceEquals(other, me) || !other.IsAlive || !other.Body) return false;
                    line = "THERE IS NO ROOM BESIDE THEM";
                    if (!Stand(other.Body.position - other.Body.forward * 1.2f, 2.4f, out var beside)) return false;
                    Put(me, beside, other.Body.eulerAngles.y);
                    line = "THERE YOU ARE";
                    return true;
                }
                case TeamAct.BringAll:
                {
                    int count = 0;
                    foreach (var other in new List<IPlayer>(PlayerRegistry.All))
                    {
                        if (ReferenceEquals(other, me) || !other.IsAlive || BedOf(other.ClientId) >= 0) continue;
                        var side = Quaternion.Euler(0f, me.Body.eulerAngles.y + 90f * count, 0f) * Vector3.forward;
                        if (!Stand(me.Body.position + side * 1.4f, 1.8f, out var place)) continue;
                        Put(other, place, me.Body.eulerAngles.y + 90f * count + 180f);
                        count++;
                    }
                    line = count > 0 ? "THE CREW IS HERE: " + count : "THERE IS NOBODY TO BRING";
                    return count > 0;
                }
            }
            line = "UNKNOWN WISH";
            return false;
        }

        private bool SwitchPerk(TeamPerk perk, ulong client, out string line)
        {
            line = "UNKNOWN PERK";
            if (perk != TeamPerk.God && perk != TeamPerk.Stamina && perk != TeamPerk.Fast && perk != TeamPerk.Fly) return false;
            var now = team.Value;
            int at = now.Find(client);
            var next = now.Perk(at) ^ perk;
            // The admin page may have let this player fly: then this switches it off.
            if (perk == TeamPerk.Fly && AdminFlies(client, false)) next &= ~perk;
            now.Set(at, client + 1, next);
            team.Value = now;
            string name = perk switch
            {
                TeamPerk.God => "GOD MODE", TeamPerk.Stamina => "ENDLESS STAMINA", TeamPerk.Fast => "DOUBLE SPEED", _ => "FLYING"
            };
            line = name + ((next & perk) != 0 ? " IS ON" : " IS OFF");
            return true;
        }

        // ---------- the shift and the train ----------

        // The seconds are added to the whole shift as well, so monsters and events that wait for a share of it do not come
        // sooner or go back.
        private bool MoveClock(int seconds, out string line)
        {
            line = "THE CLOCK RUNS ONLY IN THE CAVE";
            if (!InShift) return false;
            var d = day.Value;
            float left = (float)(d.ShiftEnd - Now);
            float change = Mathf.Clamp(left + seconds, ShortestShift, LongestShift) - left;
            d.ShiftEnd += change;
            if (change > 0f) d.Shift += change;
            day.Value = d;
            // Warnings that lie ahead again are given again.
            left += change;
            warned = 0;
            while (warned < settings.warningSeconds.Length && settings.warningSeconds[warned] >= left) warned++;
            line = "THE TRAIN LEAVES IN " + Mathf.RoundToInt(left) + " S";
            return true;
        }

        // The whole living crew is put into the train, then its doors close.
        private bool SendHome(out string line)
        {
            line = "THE CREW IS NOT IN THE CAVE";
            if (!InShift) return false;
            foreach (var player in new List<IPlayer>(PlayerRegistry.All))
            {
                if (!player.IsAlive || Aboard(player)) continue;
                line = "THERE IS NO ROOM IN THE TRAIN";
                if (!InTheTrain(out var seat)) return false;
                Put(player, seat, 0f);
            }
            var d = day.Value;
            d.ShiftEnd = Now;
            day.Value = d;
            sentHome = true;
            line = "THE TRAIN GOES HOME";
            return true;
        }

        private void ReviveInCave()
        {
            foreach (var player in new List<IPlayer>(PlayerRegistry.All))
                if (!player.IsAlive && InTheTrain(out var seat)) Revive(player, seat, 0f);
        }

        // ---------- things ----------

        private static Quaternion Facing(IPlayer player) => Quaternion.Euler(0f, player.Body.eulerAngles.y, 0f);

        // At the height of the chest in front of the player, on this side of a wall.
        private static Vector3 Ahead(IPlayer player, float metres)
        {
            var chest = player.Body.position + Vector3.up * 1.1f;
            var way = Facing(player) * Vector3.forward;
            if (Physics.SphereCast(chest, .2f, way, out var wall, metres, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                metres = Mathf.Max(.45f, wall.distance - .3f);
            return chest + way * metres;
        }

        private bool DropCash(IPlayer me, int dollars, out string line)
        {
            line = "THERE IS NO CASH PREFAB";
            if (!TryGetComponent<QuotaManager>(out var quota) || !quota.CashPrefab) return false;
            dollars = Mathf.Clamp(dollars, 1, MostCash);
            line = "HERE IS $" + dollars;
            var at = Ahead(me, 1f);
            for (int i = 0; dollars > 0; dollars -= CashStackOf, i++)
            {
                var stack = Instantiate(quota.CashPrefab, at + Vector3.up * (.22f * i), Facing(me));
                stack.ServerSetupCash(Mathf.Min(dollars, CashStackOf));
                stack.NetworkObject.Spawn(true);
            }
            return true;
        }

        // Cash and ore are the same prefab (OreItem).
        private bool DropOre(IPlayer me, int type, out string line)
        {
            line = "THERE IS NO SUCH ORE";
            var catalog = OreCatalog.Main;
            if (!TryGetComponent<QuotaManager>(out var quota) || !quota.CashPrefab || type < 0 || type > catalog.types.Length) return false;
            var random = new System.Random(UnityEngine.Random.Range(1, int.MaxValue));
            float kg;
            if (type == 0) catalog.Roll(random, catalog.bestMultiplier, out type, out kg);
            else kg = catalog.RollWeight(random, type, catalog.bestMultiplier);
            var ore = Instantiate(quota.CashPrefab, Ahead(me, 1f), Facing(me));
            ore.ServerSetup(type, kg, random.Next(1, int.MaxValue));
            ore.NetworkObject.Spawn(true);
            line = catalog.Get(type).name.ToUpperInvariant() + ", $" + catalog.ValueOf(type, kg);
            if (line.Length > 60) line = line.Substring(0, 60);
            return true;
        }

        private bool DropItem(IPlayer me, int item, out string line)
        {
            line = "THERE IS NO SUCH ITEM";
            if (item < 1 || item > Goods.Pickaxe) return false;
            NetworkObject prefab = null;
            foreach (var entry in NetworkManager.NetworkConfig.Prefabs.Prefabs)
            {
                if (!entry.Prefab) continue;
                bool fits = item == Goods.Pickaxe ? entry.Prefab.TryGetComponent<LooseItem>(out _) : entry.Prefab.TryGetComponent<NoiseLure>(out _);
                if (fits && entry.Prefab.TryGetComponent(out prefab)) break;
            }
            if (!prefab) return false;
            var thing = Instantiate(prefab, Ahead(me, 1f), Facing(me));
            thing.GetComponent<IGoods>().ServerSetup(item, true);
            thing.Spawn(true);
            line = "HERE YOU GO";
            return true;
        }

        private bool Drop<T>(IPlayer me, float metres, string name, out string line) where T : Component
        {
            line = "THERE IS NO " + name + " PREFAB";
            foreach (var entry in NetworkManager.NetworkConfig.Prefabs.Prefabs)
            {
                if (!entry.Prefab || !entry.Prefab.TryGetComponent<T>(out _) || !entry.Prefab.TryGetComponent<NetworkObject>(out var prefab)) continue;
                Instantiate(prefab, Ahead(me, metres), Facing(me)).Spawn(true);
                line = "HERE IS A " + name;
                return true;
            }
            return false;
        }

        // ---------- places ----------

        private bool GoPlace(IPlayer me, TeamPlace place, out string line)
        {
            var world = GameServices.World;
            bool cave = InShift, found = false;
            Vector3 feet = default;
            float yaw = me.Body.eulerAngles.y;
            line = cave ? "THAT PLACE IS IN THE LOBBY" : "THAT PLACE IS IN THE CAVE";
            bool below = place == TeamPlace.DeepEnd || place == TeamPlace.Crystal;
            if (place != TeamPlace.Train && below != cave) return false;
            line = "THERE IS NO ROOM TO STAND THERE";
            var connection = GameServices.Connection as ConnectionManager;
            int slot = connection ? connection.SlotOf(me.ClientId) : 0;
            switch (place)
            {
                case TeamPlace.Train:
                    line = "THE TRAIN IS NOT HERE";
                    var stage = rail.Value.Stage;
                    if (stage != TrainStage.Waiting && stage != TrainStage.Boarding) return false;
                    found = InTheTrain(out feet);
                    break;
                case TeamPlace.Square:
                    world.GetLobbySpawn(slot, out feet, out yaw);
                    found = true;
                    break;
                case TeamPlace.Quarters:
                    int room = 0;
                    if (connection)
                        foreach (var other in PlayerRegistry.All)
                            if (connection.SlotOf(other.ClientId) < slot) room++;
                    world.GetQuarters(room, out feet, out yaw);
                    found = true;
                    break;
                case TeamPlace.Shop: found = InFront(world, LobbyPlaces.Shop, .95f, out feet, out yaw); break;
                case TeamPlace.Workshop: found = InFront(world, LobbyPlaces.Upgrades, .55f, out feet, out yaw); break;
                case TeamPlace.Bar: found = InFront(world, LobbyPlaces.Bar, 3.8f, out feet, out yaw); break;
                case TeamPlace.Casino: found = InFront(world, LobbyPlaces.Casino, 2.7f, out feet, out yaw); break;
                case TeamPlace.OreBay: found = InFront(world, LobbyPlaces.OreBay, 1.5f, out feet, out yaw); break;
                case TeamPlace.Lift:
                    line = "THE LIFT IS MOVING";
                    var deck = Platforms.Get(Platforms.Lift);
                    if (!deck || Mathf.Abs(world.LiftLevel - Goal) > .05f) return false;
                    line = "THERE IS NO ROOM TO STAND THERE";
                    found = Stand(new Vector3(deck.position.x, world.LiftLevel, deck.position.z), 3f, out feet) && world.OnLift(feet);
                    break;
                case TeamPlace.Boss: found = Stand(world.Intake, 3.6f, out feet); break;
                case TeamPlace.DeepEnd:
                    // The spots are sorted by the way from the train. The last one that has room.
                    var spots = world.CaveSpots;
                    for (int i = spots.Count - 1; i >= 0 && !found; i--) found = Stand(spots[i].Position, 0f, out feet);
                    break;
                case TeamPlace.Crystal:
                    line = "THERE IS NO CRYSTAL IN THIS CAVE";
                    if (!TryGetComponent<CaveOres>(out var ores) || !ores.Crystal) return false;
                    found = Stand(ores.Crystal.transform.position, 3f, out feet);
                    break;
            }
            if (!found) return false;
            Put(me, feet, yaw);
            line = "THERE YOU ARE";
            return true;
        }

        // Things in the lobby look along their local -Z. The player stands before one and looks at it.
        private static bool InFront(IWorldService world, string name, float halfDepth, out Vector3 feet, out float yaw)
        {
            feet = default;
            if (!world.GetLobbyPlace(name, out var middle, out yaw)) return false;
            return Stand(middle - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (halfDepth + 1f), 2.4f, out feet);
        }

        private static bool InTheTrain(out Vector3 feet)
        {
            feet = default;
            var train = Platforms.Get(Platforms.Train);
            return train && Stand(train.position, 3f, out feet) && GameServices.World.InTrain(feet + Vector3.up * .5f);
        }

        // Free floor for a player at that point or in rings round it, with no wall in between.
        private static bool Stand(Vector3 around, float reach, out Vector3 feet)
        {
            const int layers = Physics.DefaultRaycastLayers;
            const int ways = 10;
            Physics.SyncTransforms();
            for (float ring = 0f; ring <= reach + .01f; ring += .6f)
                for (int i = 0; i < (ring > 0f ? ways : 1); i++)
                {
                    var from = around + Quaternion.Euler(0f, i * 360f / ways, 0f) * Vector3.forward * ring + Vector3.up * 1.4f;
                    if (ring > 0f && Physics.Linecast(around + Vector3.up * 1.4f, from, layers, QueryTriggerInteraction.Ignore)) continue;
                    if (!Physics.Raycast(from, Vector3.down, out var floor, 3.4f, layers, QueryTriggerInteraction.Ignore) || floor.normal.y < .7f ||
                        floor.collider is CharacterController || floor.rigidbody && !floor.rigidbody.isKinematic) continue;
                    feet = floor.point + Vector3.up * .06f;
                    if (!Physics.CheckCapsule(feet + Vector3.up * .42f, feet + Vector3.up * 1.4f, .34f, layers, QueryTriggerInteraction.Ignore)) return true;
                }
            feet = default;
            return false;
        }

        // The owner lets go of a rope, the cart or the water first.
        private void Put(IPlayer player, Vector3 feet, float yaw)
        {
            player.ServerTeleport(feet, Quaternion.Euler(0f, yaw, 0f));
            PutRpc(feet, yaw, RpcTarget.Single(player.ClientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void PutRpc(Vector3 feet, float yaw, RpcParams target) => GameServices.LocalBody?.Teleport(feet, yaw);
    }
}
