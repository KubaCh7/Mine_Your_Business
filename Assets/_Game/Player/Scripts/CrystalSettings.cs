using UnityEngine;

namespace MineYourBusiness.Player
{
    [CreateAssetMenu(menuName = "Mine Your Business/Crystal settings")]
    public sealed class CrystalSettings : ScriptableObject
    {
        [Range(.05f, .5f)] public float dragSpeed = .2f;
        [Min(2f)] public float maxSeparation = 3.2f;
        [Min(0f)] public float noiseRadius = 7f;

        [Header("Digging it out: one blow takes one stone away. An ordinary ore needs 5 to 7 blows")]
        [Range(3, 24)] public int stones = 9;

        [Header("How far it can be seen")]
        [Min(0f)] public float lightPower = 9f;
        [Min(1f)] public float lightRange = 13f;
        [Min(0f)] public float beamPower = 1.1f;      // the red beam over a crystal that is still in the rock
        [Min(1f)] public float beamHeight = 16f;
    }
}
