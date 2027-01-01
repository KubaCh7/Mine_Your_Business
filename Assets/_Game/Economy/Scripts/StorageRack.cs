using System.Collections.Generic;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // Shared rack in the lobby. A dead player's goods, the pockets of one who leaves the game and everything the crew brings back
    // from a raid end up here. Ore is cargo, not goods, so it never does, and a pickaxe left in the cave is lost. The front is local -Z.
    public sealed class StorageRack : NetworkBehaviour, IInteractable, IInteractPrompt, IGoodsReceiver
    {
        [SerializeField] private GameObject goodsPrefab;
        [SerializeField] private Transform[] spots;

        private readonly List<IGoods> found = new();
        private readonly List<int> pocketed = new();
        private IGoods[] shelf;
        private bool raid;
        private int overflow;

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            shelf = new IGoods[spots.Length];
            raid = false;
            GameEvents.DayStarted += BeginRaid;
            GameEvents.DayEnded += EndRaid;
            GameEvents.PlayerDied += StoreFrom;
            GameEvents.PlayerLeaving += StoreLeaver;
            GameEvents.RunStarted += Clear;
        }

        public override void OnNetworkDespawn()
        {
            GameEvents.DayStarted -= BeginRaid;
            GameEvents.DayEnded -= EndRaid;
            GameEvents.PlayerDied -= StoreFrom;
            GameEvents.PlayerLeaving -= StoreLeaver;
            GameEvents.RunStarted -= Clear;
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer || GameServices.Day == null) return;
            // The train is back as soon as the expedition ends. DayEnded may come only after the settlement.
            if (GameServices.Day.Phase == DayPhase.Expedition) raid = true;
            else if (raid) StoreRaid();
        }

        private void BeginRaid(DayInfo info) => raid = true;

        private void EndRaid(DayInfo info)
        {
            // Goods bought after the return stay with their owners.
            if (raid) StoreRaid();
        }

        private void StoreRaid()
        {
            raid = false;
            foreach (var goods in Owned())
                if (!InRack(goods) && goods.ItemId != Goods.Pickaxe) Store(goods);
            foreach (var player in PlayerRegistry.All)
                if (player is IPockets pockets) StorePockets(pockets);
        }

        private void StoreFrom(PlayerDiedInfo info)
        {
            foreach (var goods in Owned())
                if (!InRack(goods) && goods.ItemId != Goods.Pickaxe && goods.LastCarrierId == info.ClientId) Store(goods);
            foreach (var player in PlayerRegistry.All)
                if (player.ClientId == info.ClientId && player is IPockets pockets) StorePockets(pockets);
        }

        // What it held in its hands falls to the floor by itself, only the pockets would be lost.
        private void StoreLeaver(IPlayer player)
        {
            if (player is IPockets pockets) StorePockets(pockets);
        }

        // Paid goods that somebody has carried and not used up yet.
        private List<IGoods> Owned()
        {
            found.Clear();
            foreach (var item in NetworkManager.SpawnManager.SpawnedObjectsList)
                if (item.TryGetComponent<IGoods>(out var goods) && goods.IsPaid && !goods.IsUsedUp &&
                    goods.LastCarrierId != Goods.Nobody) found.Add(goods);
            return found;
        }

        private void StorePockets(IPockets pockets)
        {
            pocketed.Clear();
            pockets.ServerEmptyPockets(pocketed);
            ServerRestore(pocketed);
        }

        // Host: new paid goods of these kinds, out of pockets or a saved game.
        internal void ServerRestore(List<int> itemIds)
        {
            foreach (int itemId in itemIds) Store(ServerSpawn(itemId, transform.position, transform.rotation));
        }

        // Host: new paid goods of that kind, not on the rack yet.
        internal IGoods ServerSpawn(int itemId, Vector3 position, Quaternion rotation)
        {
            var item = Instantiate(goodsPrefab, position, rotation);
            var goods = item.GetComponent<IGoods>();
            goods.ServerSetup(itemId, true);
            item.GetComponent<NetworkObject>().Spawn(true);
            return goods;
        }

        private bool InRack(IGoods goods) => goods.IsStored && System.Array.IndexOf(shelf, goods) >= 0;

        private void Store(IGoods goods)
        {
            // It may have been taken from another slot earlier.
            int before = System.Array.IndexOf(shelf, goods);
            if (before >= 0) shelf[before] = null;
            for (int i = 0; i < shelf.Length; i++)
            {
                if (shelf[i] is NetworkBehaviour item && item && item.IsSpawned && shelf[i].IsStored) continue;
                shelf[i] = goods;
                // A pickaxe is longer than the board is deep: its head looks out at the front.
                goods.ServerPlace(goods.ItemId == Goods.Pickaxe ? spots[i].position - spots[i].forward * .15f : spots[i].position, spots[i].rotation);
                return;
            }
            // Full rack: line the rest up on the floor in front of it.
            int column = overflow++ % 8;
            goods.ServerPlace(transform.TransformPoint(.4f * (column - 3.5f), 0, -.65f), transform.rotation);
        }

        // A new run starts from zero.
        private void Clear()
        {
            raid = false;
            overflow = 0;
            foreach (var goods in Owned()) goods.ServerRemove();
            for (int i = 0; i < shelf.Length; i++)
            {
                if (shelf[i] is NetworkBehaviour item && item && item.IsSpawned && shelf[i].IsStored) shelf[i].ServerRemove();
                shelf[i] = null;
            }
            foreach (var player in PlayerRegistry.All)
                if (player is IPockets pockets)
                {
                    pocketed.Clear();
                    pockets.ServerEmptyPockets(pocketed);
                }
        }

        // ---------- by hand ----------

        public string InteractPrompt => null;
        public void ServerInteract(ulong clientId) { }
        public string HandoverPrompt(IGoods goods) => goods.IsPaid && !goods.IsUsedUp ? "Put in storage" : null;

        public void ServerHandover(ulong clientId, IGoods goods)
        {
            if (IsServer && IsSpawned) Store(goods);
        }
    }
}
