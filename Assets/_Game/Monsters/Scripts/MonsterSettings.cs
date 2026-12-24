using UnityEngine;

namespace MineYourBusiness.Monsters
{
    [CreateAssetMenu(menuName = "Mine Your Business/Monster settings")]
    public sealed class MonsterSettings : ScriptableObject
    {
        [Header("Patrol (metres, seconds)")]
        [Min(.1f)] public float patrolSpeed = 1.65f;
        [Min(2)] public float patrolRadius = 13f;
        [Min(0)] public float patrolPause = 1.35f;
        [Min(.1f)] public float stuckTimeout = 2f;
        [Header("Hearing and investigation")]
        [Min(.1f)] public float investigateSpeed = 3.65f;
        [Min(1)] public float turnDegreesPerSecond = 285f;
        [Min(0)] public float listenTime = .42f;
        [Min(.1f)] public float searchTime = 3.8f;
        [Min(.1f)] public float attentionTime = 1.4f;
        [Min(.1f)] public float arrivalDistance = .72f;
        [Min(.1f)] public float noiseProjection = 2.4f;
    }
}
