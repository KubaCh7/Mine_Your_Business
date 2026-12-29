using UnityEngine;

namespace MineYourBusiness.Monsters
{
    public sealed class SkinwalkerSettings : ScriptableObject
    {
        [Header("Observation")]
        public float sight = 22, hearing = 24, studySeconds = 5, memorySeconds = 28;
        public float samplePeriod = .14f, planPeriod = .85f, startDelay = 4;
        [Header("Deception")]
        public float separation = 8, witnessRange = 7, voiceRange = 13;
        public float aloneSeconds = 3, plausibleSpeed = 5.6f, quietSeconds = 2.8f;
        public float changeSeconds = 2.2f, lureSeconds = 14, retrySeconds = 12;
        public float questionWindow = 8, impactWindow = 6;
        public float callAfter = 1.6f, callAge = 9, forgetClip = 85;
        [Header("Hunt")]
        public float walk = 2.35f, flee = 5.4f, touch = 1.65f;
        public float revealSeconds = .72f, breakSeconds = 1.16f, escapeSeconds = 4;
    }
}
