using System;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Właściciel wpisuje się tu przy starcie. Wartość może być null, zawsze sprawdź.
    public static class GameServices
    {
        public static IDayState Day { get; set; }
        public static IQuotaState Quota { get; set; }
        public static IConnectionService Connection { get; set; }
        public static IWorldService World { get; set; }
        // The train timetable and the lift, kept by the host (DayManager). Null until that object has spawned.
        public static ITrain Train { get; set; }
        public static ILift Lift { get; set; }
        // Beds, sleep and the end of the day (DayManager). Null until that object has spawned, and in the solo scene.
        public static INight Night { get; set; }
        // The waiting room before a hosted game starts (DayManager). Null until that object has spawned, and in the solo scene.
        public static ICrewRoom Room { get; set; }
        // The table of the casino where ore is put down to bet it. Null while there is none.
        public static IOreStand OreStand { get; set; }
        // Breaks stone off the cave walls. Null while no DayManager has spawned.
        public static IWallDigger Digger { get; set; }

        // The local player's body. Player sets it when the owner spawns and clears it when the owner despawns.
        public static ILocalBody LocalBody
        {
            get => localBody;
            set
            {
                if (ReferenceEquals(localBody, value)) return;
                localBody = value;
                LocalBodyChanged?.Invoke();
            }
        }

        // Fires after LocalBody changes, also when it becomes null.
        public static event Action LocalBodyChanged;

        private static ILocalBody localBody;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Day = null;
            Quota = null;
            Connection = null;
            World = null;
            Train = null;
            Lift = null;
            Night = null;
            Room = null;
            Digger = null;
            OreStand = null;
            localBody = null;
            LocalBodyChanged = null;
        }
    }
}
