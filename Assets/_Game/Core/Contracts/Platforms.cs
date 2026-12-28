using UnityEngine;

namespace MineYourBusiness.Core
{
    // Moving floors that carry players: the train and the lift platform. Every machine builds its own copy of them,
    // so a player on one is described as "which floor, and where on it" (see PlatformRider).
    // The world registers its floors here and says which one the local player rides.
    public static class Platforms
    {
        public const int None = 0, Train = 1, Lift = 2;

        private static readonly Transform[] Floors = new Transform[3];

        // The floor the local player stands on right now. Set by the world, None when the player walks free.
        public static int Riding { get; set; }

        public static Transform Get(int id) => id > None && id < Floors.Length ? Floors[id] : null;

        public static void Set(int id, Transform floor)
        {
            if (id > None && id < Floors.Length) Floors[id] = floor;
        }

        public static int Find(Transform floor)
        {
            if (!floor) return None;
            for (int id = 1; id < Floors.Length; id++)
                if (Floors[id] == floor) return id;
            return None;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            for (int id = 0; id < Floors.Length; id++) Floors[id] = null;
            Riding = None;
        }
    }
}
