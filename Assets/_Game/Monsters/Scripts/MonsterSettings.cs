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
        [Header("Climbing")]
        [Min(.1f)] public float startSpeed = 1.3f;
        [Min(.1f)] public float topSpeed = 5.2f;
        [Min(.1f)] public float acceleration = 7f;
        [Min(1)] public float turnDegreesPerSecond = 310f;
    }
}
