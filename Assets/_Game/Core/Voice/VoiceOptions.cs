using UnityEngine;

namespace MineYourBusiness.Core
{
    public enum TalkMode { Open, Push, Off }

    // The player's own voice settings, kept on this computer. The settings menu changes them, VoiceChat obeys them.
    public static class VoiceOptions
    {
        private const string Key = "MineYourBusiness.voice.";
        private static bool loaded;
        private static TalkMode mode;
        private static float hear, speak;
        private static string device = "";

        // Open: the microphone listens until V mutes it. Push: only while V is held. Off: no voice at all.
        public static TalkMode Mode { get { Load(); return mode; } set { Load(); mode = value; Save(); } }
        // 1 = as it comes, up to 2.
        public static float Hear { get { Load(); return hear; } set { Load(); hear = value; Save(); } }
        public static float Speak { get { Load(); return speak; } set { Load(); speak = value; Save(); } }
        // Name of the chosen microphone. Empty: whatever the system uses.
        public static string Device { get { Load(); return device; } set { Load(); device = value ?? ""; Save(); } }

        public static void Reset()
        {
            loaded = true;
            mode = TalkMode.Open;
            hear = speak = 1f;
            device = "";
            Save();
        }

        private static void Load()
        {
            if (loaded) return;
            loaded = true;
            mode = (TalkMode)Mathf.Clamp(PlayerPrefs.GetInt(Key + "mode", 0), 0, 2);
            hear = Mathf.Clamp(PlayerPrefs.GetFloat(Key + "hear", 1f), 0f, 2f);
            speak = Mathf.Clamp(PlayerPrefs.GetFloat(Key + "speak", 1f), 0f, 2f);
            device = PlayerPrefs.GetString(Key + "device", "");
        }

        private static void Save()
        {
            PlayerPrefs.SetInt(Key + "mode", (int)mode);
            PlayerPrefs.SetFloat(Key + "hear", hear);
            PlayerPrefs.SetFloat(Key + "speak", speak);
            PlayerPrefs.SetString(Key + "device", device);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget() => loaded = false;
    }
}
