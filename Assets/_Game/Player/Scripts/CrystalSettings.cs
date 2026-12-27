using UnityEngine;

namespace MineYourBusiness.Player
{
    [CreateAssetMenu(menuName = "Mine Your Business/Crystal settings")]
    public sealed class CrystalSettings : ScriptableObject
    {
        [Range(.05f, .5f)] public float dragSpeed = .2f;
        [Min(2f)] public float maxSeparation = 3.2f;
        [Min(0f)] public float noiseRadius = 7f;
    }
}
