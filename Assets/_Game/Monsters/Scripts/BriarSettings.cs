using UnityEngine;

namespace MineYourBusiness.Monsters
{
    public sealed class BriarSettings : ScriptableObject
    {
        [Range(1,4)] public int perPlayer = 2;
        public float stationRadius = 14;
        [Range(.35f,.7f)] public float stompRadius = .52f;
        [Min(.05f)] public float repeatWait = .35f;
        [Min(1)] public float revisitSeconds = 25;
        [Min(.2f)] public float minWait = 3, maxWait = 9;
        [Min(.1f)] public float unseenSeconds = .45f;
        [Min(.5f)] public float riseSeconds = 3.1f, shrinkSeconds = 1.65f;
        [Min(.4f)] public float swingSeconds = 1.35f;
        [Range(.4f,.8f)] public float contact = .58f;
        [Min(1)] public int damage = 24;
        [Min(1)] public float reach = 2.35f, speed = 3.5f;
        [Min(.2f)] public float minWhim = .75f, maxWhim = 2.6f;
        [Min(1)] public float stepRate = 20;
        public MonsterSettings sounds;
        [Header("Combat and perception")]
        [Min(.1f)] public float stunSeconds = 3, memorySeconds = 1.4f, searchSpeed = 1.8f;
        [Min(1)] public float sightRange = 18, closeSense = 2.7f, projectileSpeed = 3;
        [Range(30,180)] public float sightAngle = 110;
        [Min(.2f)] public float biteSeconds = 1.15f, leapSeconds = 1.8f, attackPause = .65f;
        [Min(1)] public float leapRange = 4.8f, leapTravel = 3.2f;
        [Min(1)] public int biteDamage = 30, leapDamage = 26;
        [Min(.1f)] public float throwSeconds = .9f, rockFlight = .3f, killReach = 1.5f;
        public float Duration(BriarRing.Attack attack) => attack switch
        {
            BriarRing.Attack.Bite => biteSeconds, BriarRing.Attack.Leap => leapSeconds, _ => swingSeconds
        };
        public int Damage(BriarRing.Attack attack) => attack switch
        {
            BriarRing.Attack.Bite => biteDamage, BriarRing.Attack.Leap => leapDamage, _ => damage
        };
        [Header("One helper roll per encounter")]
        [Range(0,1)] public float helperChance = .2f;
        [Min(2)] public float rescueRange = 3.4f;
        [Min(1)] public float lureSeconds = 3.6f;
        [Min(.5f)] public float feastSeconds = 1.8f;
    }
}
