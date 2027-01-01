using System;
using System.Collections.Generic;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The saved game, host only (SaveGame, SaveFiles). ConnectionManager.Save names the one this game belongs to.
    //
    // The game saves itself while the crew is at home and awake: when it wakes up, when it comes back from a trip, just
    // before the train takes it away, every DaySettings.autosaveSeconds in between, and when the host leaves. Never on a
    // trip or in the night: who quits there goes on from the lobby before it. A lost game is written down as lost at
    // once, so quitting during the cutscene does not bring the crew back.
    //
    // What comes back: the day, the quota, the upgrades, every ore, crystal, cart, the old trolley, backpack and stack of cash where it lay,
    // money left at the desks, paid goods (all on the storage rack) and pickaxes (on their rack, more of them in the
    // storage). Not: who stood where, mugs and stools that were moved, a train that was only ordered.
    public sealed partial class DayManager
    {
        private SaveGame save;
        private bool restored, resumed;
        private string written = "";
        // A new game gets its first cash and pickaxes a moment after it begins. Before that there is nothing to write down.
        private float saveAt, readyAt;
        private int savedDay;

        // This game is kept on this computer, and when that was done last ("" = not yet).
        public bool Saves => save != null;
        // Whoever leaves now loses nothing.
        public bool SavesNow => CanSave;
        public string SavedAt { get; private set; } = "";

        private void OpenSave()
        {
            save = (GameServices.Connection as ConnectionManager)?.Save;
            restored = false;
            resumed = save != null && !save.IsNew;
            written = "";
            SavedAt = "";
            saveAt = 0f;
            if (save != null) Application.wantsToQuit += Quitting;
        }

        private void CloseSave()
        {
            Application.wantsToQuit -= Quitting;
            save = null;
        }

        private bool Quitting()
        {
            ServerSave();
            return true;
        }

        private bool LobbyStands => GameServices.World is { Ready: true, CaveReady: false } && CrewInLobby;
        private bool CanSave => save != null && restored && Time.time >= readyAt && IsSpawned && IsServer && !lost && night.Value.Part == NightPart.None &&
                                day.Value.Phase is DayPhase.Lobby or DayPhase.Settlement && LobbyStands;

        // Every frame, after the start of the run: that one clears the lobby.
        private void TickSave()
        {
            if (save == null) return;
            if (!restored)
            {
                if (!LobbyStands) return;
                restored = true;
                if (!save.fresh) ServerRestore(save);
                savedDay = day.Value.Number;
                saveAt = Time.unscaledTime + settings.autosaveSeconds;
            }
            if (!CanSave)
            {
                saveAt = 0f;
                return;
            }
            if (Time.unscaledTime < saveAt) return;
            saveAt = Time.unscaledTime + settings.autosaveSeconds;
            bool morning = day.Value.Number != savedDay;
            if (ServerSave() && morning) Say("GAME SAVED", false);
            savedDay = day.Value.Number;
        }

        // False: not now, or it did not work. A new game gets its file when the crew orders its first train (begun).
        internal bool ServerSave(bool begun = false)
        {
            if (!CanSave) return false;
            var now = ServerTake();
            if (!begun && now.day == 1 && !now.home && now.round == 0 && !SaveFiles.Exists(save.id)) return false;
            string text = JsonUtility.ToJson(now);
            if (text == written) return true;
            if (!SaveFiles.Write(now)) return false;
            written = text;
            SavedAt = now.Time.ToString("HH:mm");
            return true;
        }

        // The quota was not paid: from here on this save is a new game.
        private void SaveLoss()
        {
            if (save == null || !SaveFiles.Exists(save.id)) return;
            save.lost++;
            written = "";
            SaveFiles.Write(new SaveGame { id = save.id, lost = save.lost, target = GameServices.Quota is QuotaManager quota ? quota.FirstTarget : 0, daysLeft = settings.daysPerQuota });
        }

        // ---------- what the crew owns ----------

        internal SaveGame ServerTake()
        {
            var d = day.Value;
            var world = GameServices.World;
            var game = new SaveGame
            {
                id = save?.id ?? "", lost = save?.lost ?? 0, fresh = false, day = d.Number, inQuota = d.InQuota, home = d.Phase == DayPhase.Settlement
            };
            if (TryGetComponent<QuotaManager>(out var quota)) quota.ServerTake(game);
            // The train that was paid for is not in the save, so the fare comes back out of the cash pipe.
            game.change += fare;
            var spawned = NetworkManager.SpawnManager.SpawnedObjectsList;
            Bar bar = null;
            foreach (var thing in spawned)
            {
                if (thing.TryGetComponent<Shop>(out var shop)) game.till = shop.PaidIn;
                if (!thing.TryGetComponent<CashDesk>(out var desk)) continue;
                if (desk is Bar place)
                {
                    bar = place;
                    game.tab = place.Owes;
                }
                else if (desk is UpgradeDesk upgrades)
                {
                    game.workshop = desk.Holds;
                    game.upgrades = upgrades.Levels;
                }
                else game.chips = desk.Holds;
            }
            foreach (var thing in spawned)
            {
                if (thing.TryGetComponent<IGoods>(out var goods))
                {
                    if (!goods.IsPaid || goods.IsUsedUp) continue;
                    if (goods.ItemId == Goods.Pickaxe) game.pickaxes++;
                    // A glass of the bar never leaves it. Its price is part of the tab.
                    else if (!bar || !bar.Serves(goods)) game.goods.Add(goods.ItemId);
                    continue;
                }
                if (!thing.TryGetComponent<ICargo>(out var cargo)) continue;
                var kept = new SavedThing { at = thing.transform.position, turn = thing.transform.rotation };
                kept.moved = cargo.IsCarried || world.InTrain(kept.at) || world.OnLift(kept.at) || world.UnderLift(kept.at);
                switch (cargo)
                {
                    case OreItem { Broken: true }: continue;
                    case OreItem ore:
                        kept.kind = ore.Heavy ? SavedKind.Crystal : SavedKind.Ore;
                        kept.loads.Add(ore.Pack().Saved);
                        break;
                    case Cart cart:
                        kept.kind = cart.Old ? SavedKind.Trolley : SavedKind.Cart;
                        cart.ServerTake(kept.loads);
                        break;
                    case Backpack pack:
                        kept.kind = SavedKind.Backpack;
                        pack.ServerTake(kept.loads);
                        break;
                    default: continue;
                }
                game.things.Add(kept);
                game.ore += cargo.Value;
                foreach (var load in kept.loads) game.cash += load.dollars;
            }
            foreach (var player in PlayerRegistry.All)
                if (player is PlayerHealth health)
                    for (int i = health.Bandages; i > 0; i--) game.goods.Add(NoiseLure.IdOf(NoiseLure.Kind.Bandage));
            game.goods.Sort();
            game.cash += game.tab + game.chips + game.workshop + game.till + game.change;
            return game;
        }

        // ---------- and back ----------

        private void ServerRestore(SaveGame game)
        {
            day.Value = new Day { Phase = game.home ? DayPhase.Settlement : DayPhase.Lobby, Number = game.day, InQuota = Mathf.Min(game.inQuota, settings.daysPerQuota) };
            TryGetComponent<QuotaManager>(out var quota);
            if (quota) quota.ServerRestore(game);
            StorageRack rack = null;
            foreach (var thing in new List<NetworkObject>(NetworkManager.SpawnManager.SpawnedObjectsList))
            {
                if (thing.TryGetComponent<StorageRack>(out var found)) rack = found;
                if (thing.TryGetComponent<Shop>(out var shop)) shop.ServerRestore(game.till);
                if (!thing.TryGetComponent<CashDesk>(out var desk)) continue;
                desk.ServerRestore(desk is Bar ? game.tab : desk is UpgradeDesk ? game.workshop : game.chips);
                if (desk is UpgradeDesk upgrades) upgrades.Levels = (uint)game.upgrades;
            }
            if (rack) rack.ServerRestore(game.goods);
            if (TryGetComponent<LooseKeeper>(out var keeper))
                foreach (var pickaxe in keeper.ServerRestore(game.pickaxes))
                    if (rack) rack.ServerHandover(0, pickaxe);
            int missing = 0;
            foreach (var kept in game.things)
                if (!PutBack(kept, quota)) missing++;
            Debug.Log("DayManager: the saved game goes on, day " + game.day + ", quota " + (game.round + 1) + ", " + game.things.Count + " things, " +
                      game.goods.Count + " goods, " + game.pickaxes + " pickaxes, $" + game.cash + " in cash, ore worth $" + game.ore);
            if (missing > 0) Debug.LogWarning("DayManager: " + missing + " saved things could not be put back");
        }

        private bool PutBack(SavedThing kept, QuotaManager quota)
        {
            var catalog = OreCatalog.Main;
            // An ore this version does not know any more.
            kept.loads.RemoveAll(load => load.dollars <= 0 && (load.kind < 1 || load.kind > catalog.types.Length));
            var at = kept.moved ? BeforeTheBay() : kept.at;
            var turn = kept.moved ? Quaternion.identity : kept.turn;
            switch (kept.kind)
            {
                case SavedKind.Ore:
                case SavedKind.Crystal:
                {
                    NetworkObject prefab = null;
                    if (kept.kind == SavedKind.Ore) prefab = quota && quota.CashPrefab ? quota.CashPrefab.GetComponent<NetworkObject>() : null;
                    else if (TryGetComponent<CaveOres>(out var ores)) prefab = ores.CrystalPrefab;
                    if (!prefab || kept.loads.Count == 0) return false;
                    var ore = Instantiate(prefab, kept.moved ? at + Vector3.up * .6f : at, turn).GetComponent<OreItem>();
                    ore.ServerUnpack(new CartLoad(kept.loads[0]));
                    ore.NetworkObject.Spawn(true);
                    ore.ServerSettle();
                    if (kept.moved) GameServices.OreBay?.ServerRescue(ore);
                    return true;
                }
                case SavedKind.Cart:
                {
                    var prefab = PrefabOf<Cart>();
                    if (!prefab) return false;
                    var cart = Instantiate(prefab, at, turn);
                    cart.NetworkObject.Spawn(true);
                    cart.ServerFill(kept.loads);
                    return true;
                }
                case SavedKind.Trolley:
                {
                    var trolley = ServerTrolley();
                    if (!trolley) return false;
                    if (!kept.moved) trolley.transform.SetPositionAndRotation(at, turn);
                    trolley.ServerFill(kept.loads);
                    return true;
                }
                case SavedKind.Backpack:
                {
                    var prefab = PrefabOf<Backpack>();
                    if (!prefab) return false;
                    var pack = Instantiate(prefab, at, turn);
                    pack.NetworkObject.Spawn(true);
                    pack.ServerFill(kept.loads);
                    return true;
                }
            }
            return false;
        }

        // Free floor on the open side of the ore bay, for each thing another place.
        private static Vector3 BeforeTheBay()
        {
            var world = GameServices.World;
            if (InFront(world, LobbyPlaces.OreBay, 1.5f, out var feet, out _)) return feet;
            world.GetLobbySpawn(3, out feet, out _);
            return feet;
        }

        private T PrefabOf<T>() where T : Component
        {
            foreach (var entry in NetworkManager.NetworkConfig.Prefabs.Prefabs)
                if (entry.Prefab && entry.Prefab.TryGetComponent<T>(out var found)) return found;
            Debug.LogError("DayManager: there is no network prefab with " + typeof(T).Name);
            return null;
        }
    }
}
