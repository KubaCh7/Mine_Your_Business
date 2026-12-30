using UnityEngine;

namespace MineYourBusiness.Monsters
{
    public sealed class SkinwalkerSettings : ScriptableObject
    {
        [Header("Observation")]
        public float sight = 22, hearing = 24, studySeconds = 5, memorySeconds = 28;
        public float samplePeriod = .14f, planPeriod = .85f, startDelay = 4;
        [Header("Cover")]
        public float peekTime = 4.8f, perchTime = 6.4f, blindWait = 2.95f, hideRest = 4;
        public float ascend = 1.54f, descend = 2.85f, maxRise = 2.3f, glimpse = .58f;
        [Header("Deception")]
        public float appearanceSeconds = 1.15f, waitInReach = 5, pursuitSpeed = 6.8f;
        public float slamSeconds = 2.45f;
        public float isolation = 12, heardMemory = 2.4f, faceTime = .7f, passFor = 3.2f;
        public float approachSpeed = 1.65f, speechGap = 4.1f, sampleGap = 2.5f;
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
