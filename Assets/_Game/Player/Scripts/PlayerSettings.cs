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
        [Min(0f)] public float walkNoiseRadius = 3f;
        [Min(0f)] public float sprintNoiseRadius = 7f;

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
