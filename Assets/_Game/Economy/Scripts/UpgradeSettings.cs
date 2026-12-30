using System;
using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    [CreateAssetMenu(menuName = "Mine Your Business/Upgrade settings")]
    public sealed class UpgradeSettings : ScriptableObject
    {
        [Serializable]
        public struct Offer
        {
            public string name;      // at most 15 letters, like the effect
            public string effect;    // what one level does
            public float step;       // added to CrewUpgrades.Of for every level
            public int[] prices;     // one for every level
        }

        // In the order of Upgrade. A trip is worth at most 2000 $, the first quota is 1000 $ for three trips.
        public Offer[] offers =
        {
            new() { name = "Stamina", effect = "SPRINT +35%", step = .35f, prices = new[] { 250, 500, 900 } },
            new() { name = "Second Wind", effect = "RECOVERY +30%", step = .3f, prices = new[] { 200, 400, 750 } },
            new() { name = "Fast Boots", effect = "SPEED +5%", step = .05f, prices = new[] { 300, 600, 1000 } },
            new() { name = "Tough Hide", effect = "HEALTH +20", step = 20f, prices = new[] { 300, 600, 1000 } },
            new() { name = "Sharp Pick", effect = "BITE +15%", step = .15f, prices = new[] { 350, 700, 1200 } },
            new() { name = "Strong Back", effect = "LOADS -20%", step = .2f, prices = new[] { 250, 500, 900 } },
            new() { name = "Soft Soles", effect = "STEP NOISE -20%", step = .2f, prices = new[] { 200, 400, 750 } },
            new() { name = "Big Lungs", effect = "AIR +40%", step = .4f, prices = new[] { 150, 300, 550 } }
        };

        public Offer Of(Upgrade kind) => offers[(int)kind];
    }
}
