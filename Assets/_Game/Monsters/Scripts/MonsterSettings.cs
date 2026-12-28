using UnityEngine;

namespace MineYourBusiness.Monsters
{
    [CreateAssetMenu(menuName = "Mine Your Business/Monster settings")]
    public sealed class MonsterSettings : ScriptableObject
    {
        [Header("Hearing")]
        [Min(.01f)] public float loudRadius = 14f;
        [Min(.01f)] public float angerPerHit = .38f;
        [Range(.01f, 1)] public float moveThreshold = .46f;
        [Min(.1f)] public float silenceDelay = 1.32f;
        [Min(.1f)] public float calmSeconds = 4.2f;
        [Min(.05f)] public float listenTime = .35f;
        [Range(0, 90)] public float bearingError = 46f;
        [Min(1)] public float hearingMultiplier = 1.65f;
        [Min(.1f)] public float crouchRange = 3.4f;
        [Min(.1f)] public float approachMemory = 2.6f;
        [Range(1, 25)] public float faintTurn = 9;
        [Min(.1f)] public float faintInterval = .46f;
        [Header("Distant investigation")]
        [Min(2)] public float distantRange = 4.5f;
        [Min(.1f)] public float stalkSpeed = 1.05f;
        [Min(.1f)] public float stalkDelay = .72f;
        [Min(.5f)] public float stalkMemory = 3.8f;
        [Min(0)] public float stalkOffset = 1.65f;
        [Min(0)] public float stalkPause = .48f;
        [Header("Footstep prediction")]
        [Min(.1f)] public float strideMemory = .58f;
        [Min(0)] public float interceptSeconds = .48f;
        [Min(0)] public float interceptDistance = 2.45f;
        [Header("Voice")]
        public AudioClip breath, chargeRoar;
        [Range(0, 1)] public float calmVolume = .076f;
        [Range(0, 1)] public float angryVolume = .504f;
        [Range(.5f, 1.5f)] public float calmRate = .88f;
        [Range(.5f, 1.5f)] public float angryRate = 1.28f;
        [Range(0, 1)] public float roarVolume = .752f;
        [Header("Movement and contact sounds")]
        public AudioClip scuttle, joint, clawStone, clawMetal, clawWood, clawDust;
        [Range(0, 1)] public float movementVolume = .234f;
        [Range(0, 1)] public float touchVolume = .418f;
        [Header("Touch and attack")]
        [Min(.5f)] public float probeReach = 2.15f;
        [Min(.2f)] public float probeSeconds = 8.8f;
        [Min(1)] public float searchRadius = 1.95f;
        [Min(.5f)] public float searchSpeed = 4.65f;
        [Min(1)] public float tentacleReach = 3.65f;
        [Min(.1f)] public float earHold = .72f;
        [Min(.1f)] public float earRelax = 1.65f;
        [Min(.1f)] public float strikeWindup = .42f;
        [Range(.2f, .9f)] public float strikeCommit = .57f;
        [Min(.05f)] public float clawReturn = .46f;
        [Min(.1f)] public float recovery = 1.05f;
        [Min(.05f)] public float chargeRecovery = .32f;
        [Min(.1f)] public float distractionSeconds = 2.1f;
        [Min(1)] public float crashRadius = 18f;
        [Min(.1f)] public float crashMemory = 5.2f;
        [Min(1)] public int strikeDamage = 34;
        [Min(1)] public int chargeDamage = 50;
        [Min(1)] public float chargeRange = 5.8f;
        [Min(.1f)] public float chargeWindup = .36f;
        [Min(1)] public float chargeSpeed = 12.8f;
        [Min(1)] public float chargeDistance = 8.5f;
        [Min(0)] public float chargeCooldown = 3.4f;
        [System.Serializable]
        public sealed class JumpSettings
        {
            [Min(1)] public float range = 6.4f;
            [Min(.1f)] public float rise = 2.15f;
            [Min(.1f)] public float drop = 6f;
            [Min(.1f)] public float windup = .68f;
            [Min(.1f)] public float flight = .64f;
            [Min(.1f)] public float landing = .3f;
            [Min(0)] public float cooldown = .85f;
            [Header("Hunting jump")]
            [Min(.3f)] public float kneelSeconds = .82f;
            [Min(.2f)] public float pounceFlight = .48f;
            [Min(.3f)] public float impactRadius = 1.35f;
            [Min(.5f)] public float huntMemory = 6.5f;
            [Min(1)] public float chaseSpeed = 6.65f;
            [Min(1)] public float runBeforePounce = 2.45f;
            [Min(1)] public float pounceInterval = 13f;
            [Header("Vault past a runner")]
            [Range(0, 1)] public float vaultChance = .35f;
            [Min(.05f)] public float vaultWindup = .13f;
            [Min(.15f)] public float vaultFlight = .36f;
            [Min(1)] public float vaultInterval = 9f;
            [Min(0)] public float vaultPush = 1.5f;
            [Min(.1f)] public float vaultRecoil = .38f;
            [Range(0, 15)] public float vaultPitch = 6f;
            [Header("Quiet roaming")]
            [Min(.1f)] public float patrolSpeed = 1.15f;
            [Min(1)] public float patrolJumpInterval = 18f;
            [Min(.1f)] public float patrolPause = 1.3f;
            [Header("Ceiling ambush")]
            [Min(2)] public float perchInterval = 25f;
            [Min(.2f)] public float creepSpeed = 1.48f;
            [Min(1)] public float creepMemory = 8.5f;
            [Min(.1f)] public float grabRadius = 1.18f;
            [Min(.1f)] public float reachSeconds = 1.28f;
            [Min(.1f)] public float liftSeconds = 1.04f;
            [Min(.1f)] public float biteSeconds = .52f;
        }

#if ANTEK_POLIGON
        // Preserve the serialized layout of the existing standalone arena.
        [System.NonSerialized]
#endif
        public JumpSettings jump = new();

        [Header("Climbing")]
        [Min(.1f)] public float startSpeed = 1.3f;
        [Min(.1f)] public float topSpeed = 5.2f;
        [Min(.1f)] public float acceleration = 7f;
        [Min(1)] public float turnDegreesPerSecond = 310f;
    }
}
