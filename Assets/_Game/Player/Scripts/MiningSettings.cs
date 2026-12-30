using UnityEngine;

namespace MineYourBusiness.Player
{
    [CreateAssetMenu(menuName = "Mine Your Business/Mining settings")]
    public sealed class MiningSettings : ScriptableObject
    {
        [Min(.25f)] public float swingSeconds = .66f;
        [Min(.5f)] public float reach = 2.25f;
        // One hit breaks off a piece this big. The ore falls out once this part of the stone around it is left.
        [Range(.08f, .5f)] public float biteRadius = .21f;
        [Range(0f, .9f)] public float releaseAt = .25f;
        // What one hit does to a bare cave wall: how wide and how deep it presses the stone in. The wall itself says when it is deep enough.
        [Range(.2f, .8f)] public float dentRadius = .42f;
        [Range(.02f, .3f)] public float dentDepth = .13f;
        // The switch for digging bare cave walls. Only the host's value counts. Ores come out of the walls either way.
        // "-nodig" on the host's command line does the same for a test.
        public bool digWalls = true;
        [Min(0f)] public float noiseRadius = 14f;
        // Shared by the editor and the existing Poligon player build.
        [System.NonSerialized] public float glassCrackSpeed = 4.1f;
        [System.NonSerialized] public float snapRadius = 13f;
        [System.NonSerialized] public float snapDelay = .38f;
        [System.NonSerialized] public float returnSeconds = 1.25f;

        [Header("Ore damage (impact speed in m/s, a fall of h metres hits at sqrt(19.6 h))")]
        [Min(1f)] public float safeImpact = 6f;
        [Min(2f)] public float shatterImpact = 13.6f;
        [Range(0f, .9f)] public float maxLoss = .4f;

        [Header("Ore backpack: how many ores it holds")]
        [Range(1, 30)] public int packRoom = 10;

        [Header("Ceramic decoy")]
        [Min(1)] public float throwSpeed = 13f;
        [Min(0)] public float throwLift = 1.65f;
        [Min(1)] public float breakRadius = 24f;
    }
}
