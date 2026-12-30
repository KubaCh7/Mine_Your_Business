using UnityEngine;

namespace MineYourBusiness.Core
{
    // How far voices carry. Core/Resources/VoiceSettings.asset; without that file the numbers below count.
    [CreateAssetMenu(menuName = "Mine Your Business/Voice settings")]
    public sealed class VoiceSettings : ScriptableObject
    {
        [Header("Heard by the other players")]
        [Min(2)] public int audibleDistance = 18;      // metres; farther away there is silence
        [Min(1)] public int fullDistance = 2;          // metres; closer than this a voice has its full strength
        [Min(.1f)] public float fade = 1.6f;           // 1 = half as loud at twice the distance, 1.6 = a third, 2 = a quarter
        [Range(-50, 0)] public int behindWall = -16;   // how much quieter a voice is behind a wall or a floor
        [Range(-50, 0)] public int behindRock = -28;   // and behind this much rock:
        [Min(.5f)] public float rockMetres = 3f;

        [Header("Heard by the monster")]
        [Range(0f, 1f)] public float quiet = .25f;     // Vivox energy of the own voice that counts as a whisper
        [Range(0f, 1f)] public float loud = .8f;       // and as a shout. PlayerSettings has the radius in metres

        private static VoiceSettings current;

        public static VoiceSettings Current
        {
            get
            {
                if (!current) current = Resources.Load<VoiceSettings>("VoiceSettings");
                if (!current) current = CreateInstance<VoiceSettings>();
                return current;
            }
        }
    }
}
