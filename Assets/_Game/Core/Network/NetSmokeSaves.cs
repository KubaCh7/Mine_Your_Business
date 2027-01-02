using System.Collections;
using System.IO;
using System.Linq;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // -saves: one window, -netsmoke host -saves -nomonster -shift 60. The saved game.
    // A new game writes nothing until the crew orders a train. Then the host leaves and goes on with it from the
    // list under PLAY: day, quota, money, ore, crystal, upgrades, goods and pickaxes have to be the same, and so has
    // everything the player has on them and what lies on the lift. After a missed
    // quota the same save is a new game. Delete removes it. The files lie in the folder of the test, never in the player's.
    public sealed partial class NetSmoke
    {
        private bool savesRun;

        private static DayManager Saver => (DayManager)GameServices.Day;

        private static string Belongings(SaveGame s) => "day " + s.day + " (" + s.inQuota + ") home " + s.home + ", quota " + s.round + " $" + s.earned + "/" + s.target + " paid " + s.paid + ", cash $" + s.cash + ", ore $" + s.ore +
            ", upgrades " + s.upgrades + ", pickaxes " + s.pickaxes + ", goods " + string.Join(",", s.goods) + ", things " + string.Join(",", s.things.GroupBy(t => t.kind).OrderBy(g => g.Key).Select(g => g.Key + " " + g.Count()));

        private void Lay(Unity.Netcode.NetworkObject prefab, CartLoad load, Vector3 at)
        {
            var ore = Instantiate(prefab, at, Quaternion.identity).GetComponent<OreItem>();
            ore.ServerUnpack(load);
            ore.NetworkObject.Spawn(true);
            ore.ServerSettle();
        }

        // From the menu into the newest save.
        private IEnumerator LoadNewest(string step)
        {
            yield return MenuReady();
            if (failed) yield break;
            var front = menu.Front;
            front.Find("PLAY");
            front.Do(CaveTest.MainMenu.Cmd.Enter);
            yield return Wait(.5f);
            var saves = SaveFiles.All();
            Check(front.page == CaveTest.MainMenu.Page.Saves && saves.Count > 0 && front.Picked == saves[0].id && front.Names.Length == saves.Count + 2, step + ": PLAY shows " + saves.Count + " save(s), the newest is chosen, page " + front.page + ", on " + front.Picked);
            yield return Snap("saves_list_" + step);
            front.Do(CaveTest.MainMenu.Cmd.Enter);
            yield return Until(() => InLobby() && Players == 1 && Day != null && Line != null, 60f, step + ": the save opens the lobby");
            yield return Wait(4f);
            Check(!GameServices.LocalBody.InputLocked, step + ": no intro, the player can walk");
        }

        private static byte CashKind(QuotaManager quota) => FindObjectsByType<OreItem>(FindObjectsSortMode.None).Where(o => o.Amount > 0).Select(o => o.Pack().Kind).DefaultIfEmpty(byte.MaxValue).First();

        private static string OnMe(PlayerCarry me)
        {
            var holds = new System.Collections.Generic.Dictionary<Unity.Netcode.NetworkObject, SavedHold>();
            me.ServerHolds(holds);
            return string.Join(", ", holds.OrderBy(h => h.Value).Select(h => h.Value + " " + (h.Key.TryGetComponent<OreItem>(out var ore) ? "$" + ore.Amount : h.Key.TryGetComponent<Backpack>(out var pack) ? "backpack " + pack.Count : "goods " + h.Key.GetComponent<IGoods>().ItemId))) +
                ", bandages " + me.GetComponent<PlayerHealth>().Bandages;
        }

        // Cash in the right hand, a rattle in the left, a pickaxe and a beer in the slots, a full backpack on the back and
        // a bandage in the pocket, the way a saved game gives them back.
        private IEnumerator PutOnMe(PlayerCarry me)
        {
            me.ServerReleaseCargo(true);
            yield return Wait(.5f);
            me.TryGetComponent<PlayerHealth>(out var health);
            health.ServerEmptyPockets(new System.Collections.Generic.List<int>());
            var at = me.transform.position + Vector3.up * 1.5f;
            Saver.TryGetComponent<QuotaManager>(out var quota);
            Saver.TryGetComponent<LooseKeeper>(out var keeper);
            bool Give(Component thing, SavedHold hold) => me.ServerTakeBack(thing.GetComponent<Unity.Netcode.NetworkObject>(), hold, hold == SavedHold.Slot2);
            bool all = Give(keeper.ServerSpawnPickaxe(at, Quaternion.identity), SavedHold.Slot1);
            all &= Give((Component)TheRack.ServerSpawn(NoiseLure.IdOf(NoiseLure.Kind.Beer), at, Quaternion.identity), SavedHold.Slot2);
            all &= Give((Component)TheRack.ServerSpawn(NoiseLure.IdOf(NoiseLure.Kind.Lure), at, Quaternion.identity), SavedHold.Left);
            all &= Give((Component)TheRack.ServerSpawn(NoiseLure.IdOf(NoiseLure.Kind.Bandage), at, Quaternion.identity), SavedHold.Pocket);
            Backpack prefab = null;
            foreach (var entry in Unity.Netcode.NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs)
                if (entry.Prefab && entry.Prefab.TryGetComponent<Backpack>(out var found)) prefab = found;
            var pack = Instantiate(prefab, at, Quaternion.identity);
            pack.NetworkObject.Spawn(true);
            pack.ServerFill(new System.Collections.Generic.List<SavedLoad> { new() { kind = GoldType, seed = 5, kg = 3f, condition = 1f } });
            all &= Give(pack, SavedHold.Back);
            var cash = Instantiate(quota.CashPrefab, at, Quaternion.identity).GetComponent<OreItem>();
            cash.ServerUnpack(new CartLoad { Kind = CashKind(quota), Seed = 3, Kg = 1f, Condition = 1f, Dollars = 500 });
            cash.NetworkObject.Spawn(true);
            all &= Give(cash, SavedHold.Right);
            Check(all, "the player has something everywhere: " + OnMe(me));
        }

        private IEnumerator LeaveGame(string step)
        {
            connection.Leave();
            yield return Until(InMenu, 20f, step + ": back in the menu");
        }

        // -saves -oldsave <file>: a copy of a save of an older version is opened from the menu. Nothing may be lost.
        private IEnumerator OldSave(string file)
        {
            Directory.CreateDirectory(SaveFiles.Folder);
            File.Copy(file, Path.Combine(SaveFiles.Folder, Path.GetFileName(file)), true);
            var saves = SaveFiles.All();
            Check(saves.Count == 1, "the old save can be read");
            if (saves.Count != 1) yield break;
            string before = Belongings(saves[0]);
            Step("version " + saves[0].version + ": " + before);
            yield return LoadNewest("old");
            if (failed) yield break;
            string after = Belongings(Saver.ServerTake());
            // The trolley of the shop is newer than the save. It stands in every lobby.
            if (!before.Contains("Trolley")) after = after.Replace(",Trolley 1", "");
            Check(after == before, "everything of the old save is there: " + after);
            int packs = FindObjectsByType<Backpack>(FindObjectsSortMode.None).Length;
            Step("backpacks in the game: " + packs + ", on the player: " + OnMe(PlayerRegistry.All[0].Body.GetComponent<PlayerCarry>()));
            yield return Snap("saves_old");
        }

        private const int OldTrolley = 18, NotKnown = 200;
        private const float NoFloor = 900f;

        // The save the way 0.13 wrote it: a heap of ore where the ore bay stood, and the trolley full with its 18.
        private static SaveGame Older(Vector3 bay)
        {
            var old = SaveFiles.All()[0];
            SavedLoad Gold(int seed) => new() { kind = GoldType, seed = seed, kg = 2f, condition = 1f };
            int each = OreCatalog.Main.ValueOf(GoldType, 2f);
            for (int i = 0; i < 12; i++)
            {
                old.things.Add(new SavedThing { kind = SavedKind.Ore, at = bay + new Vector3((i % 4 - 1.5f) * .3f, .2f + i / 8 * .28f, (i / 4 % 2) * .3f), turn = Quaternion.identity, loads = { Gold(100 + i) } });
                old.ore += each;
            }
            var trolley = old.things.First(t => t.kind == SavedKind.Trolley);
            while (trolley.loads.Count < OldTrolley)
            {
                trolley.loads.Add(Gold(200 + trolley.loads.Count));
                old.ore += each;
            }
            // What only another version knows: an ore, goods and a kind of thing. And an ore where no floor is any more.
            old.things.Add(new SavedThing { kind = SavedKind.Ore, moved = true, loads = { new SavedLoad { kind = NotKnown, seed = 1, kg = 1f, condition = 1f } } });
            old.things.Add(new SavedThing { kind = SavedKind.Goods, moved = true, item = NotKnown });
            old.things.Add(new SavedThing { kind = (SavedKind)NotKnown, moved = true });
            old.things.Add(new SavedThing { kind = SavedKind.Ore, at = new Vector3(NoFloor, 50f, 0f), turn = Quaternion.identity, loads = { Gold(300) } });
            old.ore += each;
            SaveFiles.Write(old);
            string file = Path.Combine(SaveFiles.Folder, old.id + ".json"), version = "\"version\":\"";
            File.WriteAllText(file, File.ReadAllText(file).Replace(version + Application.version + "\"", version + "0.0.1\""));
            return old;
        }

        private IEnumerator SavesHost()
        {
            Devices();
            SaveFiles.Folder = Path.Combine(folder, "Saves");
            if (Directory.Exists(SaveFiles.Folder)) foreach (string old in Directory.GetFiles(SaveFiles.Folder)) File.Delete(old);
            SaveFiles.Off = false;
            string oldSave = Arg(System.Environment.GetCommandLineArgs(), "-oldsave");
            if (oldSave != null) { yield return OldSave(oldSave); yield break; }
            yield return MenuReady();
            if (failed) yield break;

            // ---------- a new game ----------
            connection.Save = SaveFiles.New();
            var hosting = connection.HostAsync();
            yield return Until(() => hosting.IsCompleted && InLobby() && Players == 1 && Day != null && Line != null, 60f, "a new game runs");
            if (failed) yield break;
            yield return Wait(5f);
            var start = Saver.ServerTake();
            Saver.ServerSave();
            Check(Saver.Saves && SaveFiles.All().Count == 0, "a new game that has not begun writes no file: " + Belongings(start));

            // ---------- something of everything ----------
            var desk = FindFirstObjectByType<UpgradeDesk>();
            desk.Levels = 1u | 1u << 4;
            TheRack.ServerRestore(new System.Collections.Generic.List<int> { 1, 2, 6 });
            Saver.TryGetComponent<QuotaManager>(out var quota);
            Saver.TryGetComponent<CaveOres>(out var caveOres);
            Lay(quota.CashPrefab.GetComponent<Unity.Netcode.NetworkObject>(), new CartLoad { Kind = 3, Seed = 77, Kg = 5f, Condition = .8f }, Place(1) + Vector3.up * .4f);
            Lay(caveOres.CrystalPrefab, new CartLoad { Kind = 5, Seed = 78, Kg = 40f, Condition = 1f }, Place(2) + Vector3.up * .8f);
            Check(Trolley && Trolley.ServerLoad(PutOre(GoldType, 2f, Trolley.transform.position + Vector3.up * 1.4f).GetComponent<OreItem>()), "an ore lies in the old trolley");
            var fallen = PutOre(GoldType, 2f, new Vector3(-31f, LiftBottom - 20f, 30f)).GetComponent<OreItem>();
            GameServices.World.GetLobbyPlace(LobbyPlaces.LostOre, out var lostPlace, out _);
            yield return Wait(3f);
            Check(fallen && fallen.IsSpawned && !fallen.Broken && Flat(fallen.transform.position, lostPlace) < 4f, "an ore that fell out of the lobby lies beside the trolley, whole");

            // ---------- a trip, then home ----------
            yield return SleepTrip(1);
            if (failed) yield break;
            yield return Until(() => SaveFiles.All().Count == 1 && SaveFiles.All()[0].home, 6f, "home again the game saves itself");
            if (failed) yield break;
            // What was lost in 0.11: everything on the player and on the lift.
            var me = FindFirstObjectByType<PlayerCarry>();
            yield return PutOnMe(me);
            var cashOnLift = new Vector3(1.5f, .3f, 1.5f);
            Lay(quota.CashPrefab.GetComponent<Unity.Netcode.NetworkObject>(), new CartLoad { Kind = CashKind(quota), Seed = 1, Kg = 1f, Condition = 1f, Dollars = 84 }, cashOnLift);
            Lay(quota.CashPrefab.GetComponent<Unity.Netcode.NetworkObject>(), new CartLoad { Kind = CashKind(quota), Seed = 2, Kg = 1f, Condition = 1f, Dollars = 61 }, GameServices.World.Intake + new Vector3(0f, .6f, -2f));
            yield return Wait(1.5f);
            var before = Saver.ServerTake();
            string mine = OnMe(me);
            Check(before.things.Count(t => t.owner == SaveGame.Host) == 6, "in the save the player has six things on them: " + string.Join(", ", before.things.Where(t => t.owner != "").Select(t => t.hold + " " + t.kind)));
            Check(before.things.Any(t => t.lift && t.loads.Any(l => l.dollars == 84)), "$84 lies on the lift in the save");
            Check(before.home && before.goods.Count >= 3 && before.upgrades == 17 && before.things.Any(t => t.kind == SavedKind.Crystal), "before: " + Belongings(before));
            string gameId = Day.GameId;
            yield return LeaveGame("evening");
            before = Older(lostPlace);
            yield return LoadNewest("evening");
            if (failed) yield break;
            Check(gameId.Length > 0 && Day.GameId == gameId, "it is still the same game for the tutorial: " + Day.GameId);
            var after = Saver.ServerTake();
            Check(Belongings(after) == Belongings(before), "after:  " + Belongings(after));
            Check(after.things.Count(t => t.item == NotKnown || t.kind == (SavedKind)NotKnown || t.loads.Any(l => l.kind == NotKnown)) == 3, "what this version does not know stays in the save");
            Check(after.things.All(t => t.at.x < NoFloor - 100f), "nothing is left where there is no floor");
            string copy = Path.Combine(SaveFiles.Folder, before.id + ".json.0.0.1.old");
            Check(File.Exists(copy) && File.ReadAllText(copy).Contains("\"version\":\"0.0.1\""), "the save from before the update is kept beside the new one");
            me = FindFirstObjectByType<PlayerCarry>();
            Check(OnMe(me) == mine, "the player has on them what they had: " + OnMe(me) + ", before " + mine);
            // With nothing in the hands it goes on to bed.
            me.ServerReleaseCargo(true);
            float far = 0f;
            foreach (var thing in before.things.Where(t => !t.moved && t.hold == SavedHold.Floor && t.at.x < NoFloor)) far = Mathf.Max(far, after.things.Where(t => t.kind == thing.kind).Min(t => Vector3.Distance(t.at, thing.at)));
            Check(far < .5f, "everything lies where it lay, at most " + far.ToString("0.00", Plain) + " m away");
            Check(Night.Tired, "the crew still has to sleep");
            Check(Trolley && TrolleyCount == 1 && Trolley.Count == OldTrolley, "there is one old trolley, with its ores in it (" + TrolleyCount + ")");
            yield return Snap("saves_loaded");

            // ---------- the night, then away in the middle of a trip ----------
            yield return GoToBed(0, "night");
            yield return Morning(2, 0);
            if (failed) yield break;
            yield return Until(() => SaveFiles.All()[0].day == 2, 5f, "the morning is saved");
            Line.Order(0);
            yield return Until(() => Day.Phase == DayPhase.Expedition, 180f, "on the second trip");
            if (failed) yield break;
            Check(!Saver.SavesNow, "on a trip nothing is saved");
            yield return LeaveGame("trip");
            yield return LoadNewest("trip");
            if (failed) yield break;
            Check(Day.DayNumber == 2 && Day.Phase == DayPhase.Lobby && Line.Stage == TrainStage.Away, "whoever leaves on a trip goes on before it:" + DayText);

            // ---------- lost ----------
            GameEvents.RaiseRunFailed(new QuotaResultInfo { Earned = 0, Target = 1000 });
            var lost = SaveFiles.All()[0];
            Check(lost.fresh && lost.day == 1 && lost.lost == 1, "a missed quota is written down at once");
            yield return LeaveGame("lost");
            yield return LoadNewest("lost");
            if (failed) yield break;
            var again = Saver.ServerTake();
            Check(Day.GameId.Length > 0 && Day.GameId != gameId, "after the loss it is another game for the tutorial: " + Day.GameId);
            Check(Belongings(again) == Belongings(start), "the lost save starts over: " + Belongings(again));
            yield return LeaveGame("again");

            // ---------- delete ----------
            yield return MenuReady();
            var front = menu.Front;
            front.Find("PLAY");
            front.Do(CaveTest.MainMenu.Cmd.Enter);
            yield return Wait(.5f);
            yield return Tap(Key.Delete);
            yield return Wait(.3f);
            Check(SaveFiles.All().Count == 1, "the first Delete only asks");
            yield return Snap("saves_delete");
            yield return Tap(Key.Delete);
            yield return Wait(.3f);
            Check(SaveFiles.All().Count == 0 && front.page == CaveTest.MainMenu.Page.Title, "the second one deletes, no save is left, page " + front.page);
            Check(Directory.GetFiles(SaveFiles.Folder).Length == 0, "nor a copy of it");
        }
    }
}
