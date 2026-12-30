using UnityEngine;

namespace MineYourBusiness.Monsters
{
    // The numbers of the petrified miners. One asset, Monsters/Data/PetrifiedSettings.asset, made by PetrifiedSetup.
    public sealed class PetrifiedSettings : ScriptableObject
    {
        [Header("How many")]
        [Range(1, 4)] public int most = 2;               // never more than this in one cave
        [Min(1)] public int playersEach = 2;             // one statue for every so many players: 1-2 = one, 3-4 = two

        [Header("Where it turns up, metres from the players")]
        [Min(5)] public float nearest = 14;
        [Min(8)] public float farthest = 30;
        [Min(10)] public float forget = 40;              // farther away and unseen it turns up somewhere else
        [Min(5)] public float trainRadius = 18;          // nobody this close to the train is hunted

        [Header("Being looked at")]
        [Range(20, 90)] public float halfView = 58;      // degrees to each side of a player's nose that count as looking, wider than any screen shows
        [Min(5)] public float sight = 26;                // metres
        [Min(0)] public float reaction = .4f;            // seconds unseen before it stirs

        [Header("What it does")]
        [Min(.5f)] public float speed = 3.6f;            // a player walks at 4.2 and runs at 7
        [Min(.5f)] public float reach = 1.5f;
        [Min(.1f)] public float windup = .6f;            // whoever turns round in this time stops the blow
        [Min(1)] public int damage = 45;
        [Min(0)] public float push = 2.2f;
        [Min(0)] public float rest = 12;                 // seconds it stands still after a blow
        [Min(1)] public int blows = 8;                   // of a pickaxe, until it falls apart
        [Min(1)] public float stepRate = 20;             // decisions a second, host only
        public MonsterSettings sounds;
    }
}
