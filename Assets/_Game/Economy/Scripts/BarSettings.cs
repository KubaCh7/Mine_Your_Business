using System;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    [CreateAssetMenu(menuName = "Mine Your Business/Bar settings")]
    public sealed class BarSettings : ScriptableObject
    {
        [Serializable]
        public struct Drink
        {
            public string name;
            public int itemId;       // see IGoods.ItemId
            [Min(0)] public int price;
        }

        public GameObject goodsPrefab;
        // Cheaper than in the shop, because these are drunk here.
        public Drink[] drinks =
        {
            new() { name = "Beer", itemId = 2, price = 25 },
            new() { name = "Vodka", itemId = 3, price = 40 },
            new() { name = "Whisky", itemId = 5, price = 60 },
            new() { name = "???", itemId = 4, price = 35 }
        };
        [Min(0)] public float pourSeconds = 1.2f;
        [Min(3)] public float leaveDistance = 16f;    // a full glass carried further than this goes back
        [Min(1)] public float clearSeconds = 45f;     // an empty glass that nobody holds is cleared away after this
    }
}
