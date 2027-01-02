using UnityEngine;

namespace MineYourBusiness.Monsters
{
    public sealed class BriarSettings : ScriptableObject
    {
        [Range(4,7)] public int minCount = 4, maxCount = 7;
        public float stationRadius = 14;
        [Min(.2f)] public float minWait = 3, maxWait = 9;
        [Min(.1f)] public float unseenSeconds = .45f;
        [Min(.5f)] public float riseSeconds = 2.25f, huntSeconds = 16, shrinkSeconds = 1.65f;
        [Min(.1f)] public float leaveSeconds = .6f;
        [Min(.4f)] public float swingSeconds = 1.35f;
        [Range(.4f,.8f)] public float contact = .58f;
        [Min(1)] public int damage = 38;
        [Min(1)] public float reach = 2.35f, speed = 5.2f;
        [Min(.2f)] public float minWhim = .75f, maxWhim = 2.6f;
        [Min(1)] public float stepRate = 20;
        public MonsterSettings sounds;
        [Header("One helper roll per encounter")]
        [Range(0,1)] public float helperChance = .2f;
        [Min(2)] public float rescueRange = 3.4f;
        [Min(1)] public float lureSeconds = 3.6f;
        [Min(.5f)] public float feastSeconds = 1.8f;
    }
}
