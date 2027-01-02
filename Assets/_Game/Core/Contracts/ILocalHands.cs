using UnityEngine;

namespace MineYourBusiness.Core
{
    // What the local player carries and which ore lies near it, for the tutorial. Implemented by Player (PlayerCarry),
    // registered only on the owner. Nothing here goes over the network.
    public interface ILocalHands
    {
        bool HasPickaxe { get; }      // on the belt, not only held in the hand
        bool HasPack { get; }         // a backpack, on the back or in the hands
        int PackedOres { get; }       // in that backpack
        bool PackFull { get; }        // that backpack takes no more
        bool LeftBusy { get; }        // something is in the left hand
        bool HoldsOre { get; }        // in one of the hands, cash does not count

        // Ores in the nearest backpack that stands on the floor. -1: none within that distance.
        int OresInPackNear(float within);

        // The old trolley of the lobby, what lies in it, and whether this player pushes it. False: there is none.
        bool Trolley(out Vector3 at, out int ores, out bool pushed);

        // The nearest ore that still sits in a wall, and the nearest one that lies loose. False: none within that distance.
        bool OreInWall(float within, out Vector3 point);
        bool OreOnFloor(float within, out Vector3 point);
    }

    public static class LocalHands
    {
        public static ILocalHands Mine { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Mine = null;
    }
}
