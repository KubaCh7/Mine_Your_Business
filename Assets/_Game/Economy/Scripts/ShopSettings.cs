using System;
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
        [Min(0)] public int startingCash = 60;
        [Min(0)] public float restockSeconds = 4f;
        [Min(1)] public float leaveDistance = 7f;   // unpaid goods go back to the shelf past this
        public Offer[] offers;

        public int PriceOf(int itemId)
        {
            foreach (var offer in offers)
                if (offer.itemId == itemId) return offer.price;
            return 0;
        }
    }
}
