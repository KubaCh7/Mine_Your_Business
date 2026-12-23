using UnityEngine;

namespace MineYourBusiness.Player
{
    [CreateAssetMenu(menuName = "Mine Your Business/Mining settings")]
    public sealed class MiningSettings : ScriptableObject
    {
        [Min(.25f)] public float swingSeconds = 1.04f;
        [Min(.5f)] public float reach = 2.25f;
        [Min(1)] public int hitsToBreak = 3;
        [Min(0f)] public float noiseRadius = 14f;
    }
}
