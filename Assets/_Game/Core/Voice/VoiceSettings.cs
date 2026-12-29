using UnityEngine;

namespace MineYourBusiness.Core
{
    // How far voices carry. Core/Resources/VoiceSettings.asset; without that file the numbers below count.
    [CreateAssetMenu(menuName = "Mine Your Business/Voice settings")]
    public sealed class VoiceSettings : ScriptableObject
    {
        [Header("Heard by the other players")]
        [Min(2)] public int audibleDistance = 32;      // metres; farther away there is silence
        [Min(1)] public int fullDistance = 2;          // metres; closer than this a voice has its full strength
        [Min(.1f)] public float fade = 1f;             // 1 = half as loud at twice the distance, more = fades faster
        [Min(.5f)] public float rockMetres = 3f;       // rock on the straight line that muffles a voice
        [Range(-50, 0)] public int behindRock = -14;   // how much quieter it then is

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
