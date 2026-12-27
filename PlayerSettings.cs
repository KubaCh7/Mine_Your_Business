using UnityEngine;

namespace MineYourBusiness.Player
{
    [CreateAssetMenu(menuName = "Mine Your Business/Player settings")]
    public sealed class PlayerSettings : ScriptableObject
    {
        [Header("Locomotion (m/s, m/s²)")]
        [Min(0.1f)] public float walkSpeed = 4.2f;
        [Min(0.1f)] public float sprintSpeed = 7f;
        [Min(0.1f)] public float acceleration = 32f;
        [Min(0.1f)] public float braking = 42f;
        [Min(0f)] public float airControl = 9f;

        [Header("Footsteps (metres)")]
        [Min(.1f)] public float stepDistance = 1.55f;
        [Min(0f)] public float walkNoiseRadius = 6f;
        [Min(0f)] public float sprintNoiseRadius = 11f;
        [Min(0f)] public float crouchNoiseRadius = .72f;
        [Min(0f)] public float landingNoiseRadius = 12f;
        [Min(1f)] public float voiceNoiseRadius = 17f;
        [Min(1)] public int maxHealth = 100;
        [Min(.1f)] public float testRespawnSeconds = 4;
        [System.NonSerialized] public int testMiningSeconds = 300;
        [System.NonSerialized] public float beerSeconds = 45f;
        public AudioClip stone, metal, wood, dust;

        [Header("Whisky")]
        [System.NonSerialized] public float whiskySeconds = 20f;
        [System.NonSerialized] public float whiskyPulseSeconds = 4f;
        [System.NonSerialized] public float whiskySpeedBonus = .65f;
        [System.NonSerialized] public float whiskyNoiseBonus = .75f;
        [System.NonSerialized] public float whiskyZoom = .8f;

        [Header("Endurance and crouch")]
        [Min(.1f)] public float sprintSeconds = 6f;
        [Min(.1f)] public float recoverySeconds = 4f;
        [Min(0f)] public float recoveryDelay = .9f;
        [Min(.1f)] public float crouchSpeed = 1.85f;
        [Range(.2f, .8f)] public float crouchDepth = .62f;

        [Header("Jump (metres, seconds)")]
        [Min(0.1f)] public float jumpHeight = 1.15f;
        [Min(0.1f)] public float gravity = 22f;
        [Min(1f)] public float terminalSpeed = 35f;
        [Range(0, .25f)] public float coyoteTime = .10f;
        [Range(0, .25f)] public float jumpBuffer = .12f;

        [Header("Carrying ore")]
        [Range(.1f, 1f)] public float oreSpeedMultiplier = .75f;
        [Range(.1f, 1f)] public float oreJumpHeightMultiplier = .65f;

        [Header("First person")]
        [Range(.01f, .5f)] public float degreesPerPixel = .115f;
        [Range(45f, 89f)] public float pitchLimit = 85f;
        [Range(0f, 1.5f)] public float cameraMotion = 1.18f;
        [Range(0f, .25f)] public float turnBlur = .17f;
    }
}
