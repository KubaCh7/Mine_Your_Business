using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The dents in the walls of this shift's cave. The host adds them, everybody shows them in the same order, also a
    // player whose cave is ready later than the first blow.
    public sealed partial class CaveOres : IWallDigger
    {
        private const int MostDents = 6000;     // a crew of four that only digs makes about 3600 in one shift
        private const int DentsPerFrame = 6;

        private NetworkList<WallDent> dents;

        public bool ServerDig(Vector3 point, Vector3 normal, float radius, float depth, bool sure = false)
        {
            var world = GameServices.World;
            if (!IsSpawned || !IsServer || world == null || !world.CaveReady || dents.Count >= MostDents) return false;
            if (!sure && !world.CanDent(point, normal)) return false;
            dents.Add(new WallDent { Point = point, Normal = normal.normalized, Radius = radius, Depth = depth });
            return true;
        }

        // Every new cave starts at 0 dents, so this needs no message about when to begin.
        private void ShowDents()
        {
            var world = GameServices.World;
            if (world == null || !world.CaveReady) return;
            for (int i = 0; i < DentsPerFrame && world.WallDents < dents.Count; i++) world.DentWall(dents[world.WallDents]);
        }

        private void ForgetDents()
        {
            if (IsSpawned && IsServer && NetworkManager && NetworkManager.IsListening && !NetworkManager.ShutdownInProgress && dents.Count > 0) dents.Clear();
        }
    }
}
