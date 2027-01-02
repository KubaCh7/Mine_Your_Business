using System;
using System.Collections.Generic;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using Unity.Collections;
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
    // What comes back: the day, the quota, the upgrades, money left at the desks, and every ore, crystal, cart, backpack,
    // stack of cash, pickaxe and paid thing where it was: on the floor, on the lift, on its rack, or with whoever had it in
    // a hand, a slot, a pocket or on the back (HandOver). What lay in the train comes back beside the old trolley, because the train
    // is away. Not: who stood where, mugs and stools that were moved, a train that was only ordered.
    //
    // A save of an older version: SaveFiles.Keep puts a copy aside first. What this version does not know or cannot put
    // back stays in the save (strange) until a version comes that can. What would lie in a new wall or over no floor comes back
    // beside the old trolley. If the day, the money or the racks cannot be put back, the file is not written at all.
    public sealed partial class DayManager
    {
        private SaveGame save;
        private bool restored, resumed;
        private string written = "";
        // A new game gets its first cash and pickaxes a moment after it begins. Before that there is nothing to write down.
        private float saveAt, readyAt;
        private int savedDay;

        // A thing somebody had when the game was saved. It lies on the floor until its owner is here and gets it back, or
        // until somebody else takes it.
        private sealed class Owned
        {
            public NetworkObject Thing;
            public string Owner;
            public SavedHold Hold;
            public bool Drawn;
            public Vector3 At;
            public float Since;
            public int Tries;
        }

        private const float HandEvery = .5f, LiesStill = 2f, AwayFromThere = 2.5f;
        private const int HandTries = 20;
        private const string KeySetting = "MineYourBusiness.SaveKey";
        private readonly List<Owned> waiting = new();
        private readonly Dictionary<ulong, string> keys = new();   // who the friends are, by client id
        private float handAt;
        private string tell = "";       // said as soon as the lobby is open
        private readonly List<SavedThing> strange = new();
        private GameObject putting;     // the thing PutBack is making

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
            waiting.Clear();
            keys.Clear();
            handAt = 0f;
            tell = "";
            strange.Clear();
            if (save == null) return;
            if (!SaveFiles.Keep(save)) tell = "NO BACKUP OF YOUR OLD SAVE. IS THE DISK FULL?";
            Application.wantsToQuit += Quitting;
        }

        private void CloseSave()
        {
            Application.wantsToQuit -= Quitting;
            save = null;
            waiting.Clear();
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
            if (tell != "" && restored && !room.Value.Open)
            {
                Say(tell, save == null, save == null ? 15f : 6f);
                tell = "";
            }
            if (save == null) return;
            if (!restored)
            {
                if (!LobbyStands) return;
                restored = true;
                if (!save.fresh && !ServerRestore(save))
                {
                    // Half a game must not be written over a whole one.
                    tell = "THIS SAVE DID NOT LOAD WELL. THE FILE IS SAFE, BUT NOTHING NEW IS SAVED";
                    CloseSave();
                    return;
                }
                savedDay = day.Value.Number;
                saveAt = Time.unscaledTime + settings.autosaveSeconds;
            }
            HandOver();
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
            strange.Clear();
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
            // What everybody has on them, and the floor beside them for it.
            var had = new Dictionary<NetworkObject, SavedThing>();
            var holds = new Dictionary<NetworkObject, SavedHold>();
            foreach (var player in PlayerRegistry.All)
            {
                if (player is not PlayerHealth health || !health.TryGetComponent<PlayerCarry>(out var carry)) continue;
                string owner = OwnerOf(player.ClientId);
                int nth = 0;
                SavedThing Beside(SavedHold hold) => new()
                {
                    owner = owner, hold = hold, drawn = hold == SavedHold.Slot1 + carry.ActiveSlot, at = carry.FloorBeside(nth++), turn = Quaternion.Euler(0f, carry.transform.eulerAngles.y, 0f)
                };
                holds.Clear();
                carry.ServerHolds(holds);
                foreach (var pair in holds) had[pair.Key] = Beside(pair.Value);
                for (int i = health.Bandages; i > 0; i--)
                {
                    var bandage = Beside(SavedHold.Pocket);
                    bandage.kind = SavedKind.Goods;
                    bandage.item = NoiseLure.IdOf(NoiseLure.Kind.Bandage);
                    bandage.at += Vector3.up * .1f;
                    Measure(bandage);
                    game.things.Add(bandage);
                }
            }
            foreach (var thing in spawned)
            {
                thing.TryGetComponent<ICargo>(out var cargo);
                thing.TryGetComponent<IGoods>(out var goods);
                if (goods != null)
                {
                    // A glass of the bar never leaves it. Its price is part of the tab.
                    if (!goods.IsPaid || goods.IsUsedUp || bar && goods.ItemId != Goods.Pickaxe && bar.Serves(goods)) continue;
                    if (goods.IsStored && !goods.IsCarried)
                    {
                        if (goods.ItemId == Goods.Pickaxe) game.pickaxes++;
                        else game.goods.Add(goods.ItemId);
                        continue;
                    }
                }
                else if (cargo == null) continue;
                if (had.TryGetValue(thing, out var kept)) kept.at += Vector3.up * (thing.TryGetComponent<OreItem>(out var inHand) ? OreCatalog.RadiusOf(inHand.WeightKg) + .03f : goods != null ? .1f : .02f);
                else
                {
                    kept = new SavedThing { at = thing.transform.position, turn = thing.transform.rotation };
                    foreach (var other in waiting)
                    {
                        if (other.Thing != thing || !Lies(other)) continue;
                        kept.owner = other.Owner;
                        kept.hold = other.Hold;
                        kept.drawn = other.Drawn;
                    }
                }
                Measure(kept);
                if (goods != null)
                {
                    kept.kind = SavedKind.Goods;
                    kept.item = goods.ItemId;
                    game.things.Add(kept);
                    continue;
                }
                switch (cargo)
                {
                    case OreItem { Broken: true }: continue;
                    case OreItem ore:
                        kept.kind = ore.Heavy ? SavedKind.Crystal : SavedKind.Ore;
                        kept.loads.Add(ore.Pack().Saved);
                        // Nobody carries it alone: it stays beside them.
                        if (ore.Heavy) kept.hold = SavedHold.Floor;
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
            game.goods.Sort();
            // Not counted in cash and ore: the crew cannot get at it in this version.
            game.things.AddRange(strange);
            game.cash += game.tab + game.chips + game.workshop + game.till + game.change;
            return game;
        }

        // The lift stands at the top and the train is away when the game goes on.
        private static void Measure(SavedThing kept)
        {
            var world = GameServices.World;
            kept.moved = world.InTrain(kept.at);
            if (kept.moved) return;
            kept.lift = world.OnLift(kept.at);
            if (kept.lift) kept.at.y -= world.LiftLevel;
            else if (world.UnderLift(kept.at))
            {
                // Nobody reaches it down there, so it is put on the platform, the same as CargoKeeper does.
                kept.lift = true;
                var flat = Vector3.ClampMagnitude(new Vector3(kept.at.x, 0f, kept.at.z), 3f);
                kept.at = flat + Vector3.up * .6f;
            }
        }

        // ---------- who is who ----------

        // A random name for this computer, the same in every game. It says nothing about the player.
        private static string MyKey
        {
            get
            {
                string key = PlayerPrefs.GetString(KeySetting, "");
                if (key.Length == 16) return key;
                key = Guid.NewGuid().ToString("N").Substring(0, 16);
                PlayerPrefs.SetString(KeySetting, key);
                PlayerPrefs.Save();
                return key;
            }
        }

        // Every machine but the host's, as soon as it is in the game.
        private void SendKey() => KeyRpc(new FixedString32Bytes(MyKey));

        [Rpc(SendTo.Server)]
        private void KeyRpc(FixedString32Bytes key, RpcParams rpc = default)
        {
            string name = key.ToString();
            if (name.Length == 0) return;
            foreach (ulong id in new List<ulong>(keys.Keys))
                if (!NetworkManager.ConnectedClients.ContainsKey(id)) keys.Remove(id);
            // Two windows on one computer: the second one is somebody else.
            string mine = name;
            for (int i = 2; keys.ContainsValue(mine); i++) mine = name + "#" + i;
            keys[rpc.Receive.SenderClientId] = mine;
        }

        private string OwnerOf(ulong clientId) => clientId == NetworkManager.ServerClientId ? SaveGame.Host : keys.TryGetValue(clientId, out string key) ? key : "";

        // ---------- and back ----------

        // Still where the game put it, and nobody has taken it.
        private static bool Lies(Owned one)
        {
            if (!one.Thing || !one.Thing.IsSpawned) return false;
            if (one.Thing.TryGetComponent<ICargo>(out var cargo) && cargo.IsCarried || one.Thing.TryGetComponent<IGoods>(out var goods) && goods.IsCarried) return false;
            return Time.unscaledTime < one.Since + LiesStill || Vector3.Distance(one.Thing.transform.position, one.At) < AwayFromThere;
        }

        // Everybody gets back what they had, the host at once and a friend as soon as they are in the game.
        private void HandOver()
        {
            if (waiting.Count == 0 || Time.unscaledTime < handAt || !LobbyStands || night.Value.Part != NightPart.None) return;
            handAt = Time.unscaledTime + HandEvery;
            for (int i = 0; i < waiting.Count; i++)
            {
                var one = waiting[i];
                bool done = !Lies(one);
                if (!done)
                {
                    if (Time.unscaledTime < one.Since + LiesStill) one.At = one.Thing.transform.position;
                    foreach (var player in PlayerRegistry.All)
                    {
                        if (!player.IsAlive || OwnerOf(player.ClientId) != one.Owner || player is not PlayerHealth health || !health.TryGetComponent<PlayerCarry>(out var carry)) continue;
                        done = carry.ServerTakeBack(one.Thing, one.Hold, one.Drawn) || ++one.Tries >= HandTries;
                        break;
                    }
                }
                if (done) waiting.RemoveAt(i--);
            }
        }

        // From here on it waits for the one who had it.
        private void Await(SavedThing kept, NetworkObject thing)
        {
            if (kept.hold == SavedHold.Floor || string.IsNullOrEmpty(kept.owner)) return;
            waiting.Add(new Owned { Thing = thing, Owner = kept.owner, Hold = kept.hold, Drawn = kept.drawn, At = thing.transform.position, Since = Time.unscaledTime });
        }

        // False: something the whole game hangs on failed, so this must not be saved.
        private bool ServerRestore(SaveGame game)
        {
            try
            {
                RestoreAll(game);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return false;
            }
        }

        private void RestoreAll(SaveGame game)
        {
            day.Value = new Day { Phase = game.home ? DayPhase.Settlement : DayPhase.Lobby, Number = game.day, InQuota = Mathf.Min(game.inQuota, settings.daysPerQuota) };
            TryGetComponent<QuotaManager>(out var quota);
            StorageRack rack = null;
            bool bar = false, casino = false, workshop = false, store = false;
            foreach (var thing in new List<NetworkObject>(NetworkManager.SpawnManager.SpawnedObjectsList))
            {
                if (thing.TryGetComponent<StorageRack>(out var found)) rack = found;
                if (thing.TryGetComponent<Shop>(out var shop))
                {
                    shop.ServerRestore(game.till);
                    store = true;
                }
                if (!thing.TryGetComponent<CashDesk>(out var desk)) continue;
                desk.ServerRestore(desk is Bar ? game.tab : desk is UpgradeDesk ? game.workshop : game.chips);
                if (desk is UpgradeDesk upgrades) upgrades.Levels = (uint)game.upgrades;
                if (desk is Bar) bar = true;
                else if (desk is UpgradeDesk) workshop = true;
                else casino = true;
            }
            if (!rack || !quota || !workshop && game.upgrades != 0) throw new InvalidOperationException("DayManager: the lobby has no rack, no quota or no workshop");
            // Money at a desk this version does not have comes out of the cash pipe.
            game.change += (bar ? 0 : game.tab) + (casino ? 0 : game.chips) + (workshop ? 0 : game.workshop) + (store ? 0 : game.till);
            quota.ServerRestore(game);
            var known = game.goods.FindAll(NoiseLure.Knows);
            foreach (int item in game.goods)
                if (!NoiseLure.Knows(item)) strange.Add(new SavedThing { kind = SavedKind.Goods, item = item, moved = true });
            rack.ServerRestore(known);
            if (TryGetComponent<LooseKeeper>(out var keeper))
                foreach (var pickaxe in keeper.ServerRestore(game.pickaxes))
                    rack.ServerHandover(0, pickaxe);
            bool updated = game.version != Application.version, train = false, blocked = false;
            foreach (var kept in game.things)
            {
                bool nobodys = string.IsNullOrEmpty(kept.owner) || kept.hold == SavedHold.Floor, was = kept.moved;
                SetAside(kept);
                if (updated && !kept.moved && !kept.lift && !HasRoom(kept.at)) kept.moved = true;
                bool back = false;
                putting = null;
                try
                {
                    back = PutBack(kept, quota, rack);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    // It must not be in the lobby and in the save.
                    if (putting && putting.TryGetComponent<NetworkObject>(out var half) && half.IsSpawned) half.Despawn();
                    else if (putting) Destroy(putting);
                }
                if (!back)
                {
                    kept.moved = was;
                    strange.Add(kept);
                }
                else if (kept.moved && nobodys)
                {
                    train |= was;
                    blocked |= !was;
                }
            }
            putting = null;
            if (blocked) tell = "SOME THINGS LIE BESIDE THE TROLLEY NOW";
            else if (train) tell = "THINGS FROM THE TRAIN LIE BESIDE THE TROLLEY";
            Debug.Log("DayManager: the saved game goes on, day " + game.day + ", quota " + (game.round + 1) + ", " + game.things.Count + " things, " +
                      game.goods.Count + " goods, " + game.pickaxes + " pickaxes on the rack, " + waiting.Count + " of the things were with somebody, $" + game.cash + " in cash, ore worth $" + game.ore);
            if (strange.Count > 0) Debug.LogWarning("DayManager: " + strange.Count + " saved things could not be put back. They stay in the save");
        }

        private static bool Knows(SavedLoad load) => load.dollars > 0 || load.kind >= 1 && load.kind <= OreCatalog.Main.types.Length;

        // Ores this version does not know stay in the save, each on its own. The cart or the backpack comes back without them.
        private void SetAside(SavedThing kept)
        {
            if (kept.kind is SavedKind.Ore or SavedKind.Crystal) return;
            foreach (var load in kept.loads)
                if (!Knows(load)) strange.Add(new SavedThing { kind = SavedKind.Ore, moved = true, loads = { load } });
            kept.loads.RemoveAll(load => !Knows(load));
        }

        // An update may have built something where a thing lay, or taken the floor away. Other loose things do not count.
        private static bool HasRoom(Vector3 at)
        {
            var point = at + Vector3.up * .12f;
            foreach (var hit in Physics.OverlapSphere(point, .03f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var thing = hit.GetComponentInParent<NetworkObject>();
                if (!hit.attachedRigidbody && !(thing && (thing.IsPlayerObject || thing.TryGetComponent<ICargo>(out _) || thing.TryGetComponent<IGoods>(out _)))) return false;
            }
            return Physics.Raycast(point, Vector3.down, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        private T Making<T>(T thing) where T : Component
        {
            putting = thing.gameObject;
            return thing;
        }

        private bool PutBack(SavedThing kept, QuotaManager quota, StorageRack rack)
        {
            var at = kept.moved ? BesideTheTrolley() : kept.lift ? kept.at + Vector3.up * GameServices.World.LiftLevel : kept.at;
            var turn = kept.moved ? Quaternion.identity : kept.turn;
            switch (kept.kind)
            {
                case SavedKind.Ore:
                case SavedKind.Crystal:
                {
                    NetworkObject prefab = null;
                    if (kept.kind == SavedKind.Ore) prefab = quota && quota.CashPrefab ? quota.CashPrefab.GetComponent<NetworkObject>() : null;
                    else if (TryGetComponent<CaveOres>(out var ores)) prefab = ores.CrystalPrefab;
                    if (!prefab || kept.loads.Count == 0 || !Knows(kept.loads[0])) return false;
                    var ore = Making(Instantiate(prefab, kept.moved ? at + Vector3.up * .6f : at, turn)).GetComponent<OreItem>();
                    ore.ServerUnpack(new CartLoad(kept.loads[0]));
                    ore.NetworkObject.Spawn(true);
                    ore.ServerSettle();
                    if (kept.moved) ServerRescue(ore);
                    Await(kept, ore.NetworkObject);
                    return true;
                }
                case SavedKind.Cart:
                {
                    var prefab = PrefabOf<Cart>();
                    if (!prefab) return false;
                    var cart = Making(Instantiate(prefab, at, turn));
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
                    var pack = Making(Instantiate(prefab, at, turn));
                    pack.NetworkObject.Spawn(true);
                    pack.ServerFill(kept.loads);
                    Await(kept, pack.NetworkObject);
                    return true;
                }
                case SavedKind.Goods:
                {
                    float yaw = turn.eulerAngles.y;
                    if (kept.item == Goods.Pickaxe)
                    {
                        if (!TryGetComponent<LooseKeeper>(out var keeper)) return false;
                        // One out of a hand or out of the train has no pose of its own: it lies flat.
                        bool flat = kept.moved || kept.hold != SavedHold.Floor;
                        Await(kept, keeper.ServerSpawnPickaxe(at + Vector3.up * (flat ? .1f : 0f), flat ? Quaternion.Euler(0f, yaw, 90f) : turn).NetworkObject);
                        return true;
                    }
                    if (!rack || !NoiseLure.Knows(kept.item)) return false;
                    var surface = Physics.Raycast(at + Vector3.up * .15f, Vector3.down, out var ground, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? ground.point : at;
                    if (rack.ServerSpawn(kept.item, surface, Quaternion.identity) is not NoiseLure lure) return false;
                    lure.ServerStand(surface, yaw);
                    Await(kept, lure.NetworkObject);
                    return true;
                }
            }
            return false;
        }

        // Free floor by the way from the train, for each thing another place.
        private static Vector3 BesideTheTrolley()
        {
            var world = GameServices.World;
            if (InFront(world, LobbyPlaces.LostOre, 1.5f, out var feet, out _)) return feet;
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
