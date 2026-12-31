using System;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    [CreateAssetMenu(menuName = "Mine Your Business/Shop settings")]
    public sealed class ShopSettings : ScriptableObject
    {
        [Serializable]
        public struct Offer
        {
            public string name;
            public int itemId;       // see IGoods.ItemId
            [Min(0)] public int price;
        }

        public GameObject goodsPrefab;
        public LooseItem pickaxePrefab;               // the same pickaxe that hangs on the rack by the lift
        public OreItem cashPrefab;
        public Cart cartPrefab;
        [Min(0)] public int startingCash = 200;       // one stack on the counter when a game starts
        [Min(1)] public int stack = 500;              // the largest stack of the change
        [Min(0)] public int pickaxePrice = 150;
        [Min(0)] public int cartPrice = 1370;
        [Min(0)] public float restockSeconds = 4f;
        [Min(1)] public float leaveDistance = 7f;   // unpaid goods go back to the shelf past this
        public Offer[] offers;                        // the shelves; the pickaxe and the cart have their own places

        public GameObject PrefabOf(int itemId) => itemId == Goods.Pickaxe ? pickaxePrefab.gameObject : goodsPrefab;

        public int PriceOf(int itemId)
        {
            if (itemId == Goods.Pickaxe) return pickaxePrice;
            foreach (var offer in offers)
                if (offer.itemId == itemId) return offer.price;
            return 0;
        }
    }
}
