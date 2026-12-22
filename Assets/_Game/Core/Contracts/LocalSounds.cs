using System;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Prosi kod danego systemu, odtwarza SoundPlayer (Audio).
    // Żeby usłyszeli wszyscy, wywołaj to u każdego w RPC od hosta.
    public static class LocalSounds
    {
        public static event Action<SoundId, Vector3> Requested;

        public static void Play(SoundId id, Vector3 position) => Requested?.Invoke(id, position);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Requested = null;
    }
}
