using System;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // What the team menu (DayManager.Team.cs) has switched on for one player. For the developers only.
    [Flags]
    public enum TeamPerk : byte { None = 0, Member = 1, God = 2, Stamina = 4, Fast = 8, Fly = 16 }

    // The perks of every player, on every machine. DayManager keeps them up to date, whoever has to act on one reads Has.
    // Nobody has any in a normal game.
    public static class TeamPerks
    {
        public const float FastTimes = 2f, FlySpeed = 7f, FlySprint = 20f;   // speed x2, and m/s while flying
        public const float FlyMost = 40f;                                   // m/s, however fast the admin wants to be

        private const int Places = 4;
        private static readonly ulong[] Ids = new ulong[Places];      // client id + 1, 0 = nobody
        private static readonly TeamPerk[] Owned = new TeamPerk[Places];

        // The same for the admins (DayManager.Admin.cs), who need not be on the team.
        private static readonly ulong[] AdminIds = new ulong[Places];
        private static readonly bool[] AdminFly = new bool[Places];
        private static readonly float[] AdminSpeed = new float[Places];

        // How many times faster than normal this player moves.
        public static float Speed(ulong clientId)
        {
            float speed = Has(clientId, TeamPerk.Fast) ? FastTimes : 1f;
            int at = Array.IndexOf(AdminIds, clientId + 1);
            return at < 0 ? speed : Mathf.Max(speed, AdminSpeed[at]);
        }

        public static void SetAdmin(int place, ulong idPlusOne, bool fly, float speed)
        {
            AdminIds[place] = idPlusOne;
            AdminFly[place] = fly;
            AdminSpeed[place] = speed;
        }

        public static bool Has(ulong clientId, TeamPerk perk)
        {
            if ((perk & TeamPerk.Fly) != 0 && Array.IndexOf(AdminIds, clientId + 1) is >= 0 and var at && AdminFly[at]) return true;
            for (int i = 0; i < Places; i++)
                if (Ids[i] == clientId + 1) return (Owned[i] & perk) != 0;
            return false;
        }

        // For the player at this computer.
        public static bool Mine(TeamPerk perk)
        {
            var net = Unity.Netcode.NetworkManager.Singleton;
            return net && Has(net.LocalClientId, perk);
        }

        public static void Set(int place, ulong idPlusOne, TeamPerk perks)
        {
            Ids[place] = idPlusOne;
            Owned[place] = perks;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear()
        {
            Array.Clear(Ids, 0, Places);
            Array.Clear(Owned, 0, Places);
            Array.Clear(AdminIds, 0, Places);
            Array.Clear(AdminFly, 0, Places);
            Array.Clear(AdminSpeed, 0, Places);
        }
    }
}
