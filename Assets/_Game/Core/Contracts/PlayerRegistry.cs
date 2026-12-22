using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Lista graczy na hoście i u klientów. Potwór szuka przez nią celu.
    public static class PlayerRegistry
    {
        private static readonly List<IPlayer> Players = new List<IPlayer>();

        public static IReadOnlyList<IPlayer> All => Players;

        public static void Register(IPlayer player)
        {
            if (player != null && !Players.Contains(player)) Players.Add(player);
        }

        public static void Unregister(IPlayer player) => Players.Remove(player);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Players.Clear();
    }
}
