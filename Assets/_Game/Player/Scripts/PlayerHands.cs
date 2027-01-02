using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // What the tutorial asks about this player (ILocalHands).
    public sealed partial class PlayerCarry : ILocalHands
    {
        private static readonly Collider[] around = new Collider[128];
        private static Cart trolley;

        bool ILocalHands.HasPickaxe => HasPickaxe;
        bool ILocalHands.HasPack => Pack || HeldPack;
        int ILocalHands.PackedOres => Pack ? Pack.Count : HeldPack ? HeldPack.Count : 0;
        bool ILocalHands.PackFull => (Pack ? Pack : HeldPack) is { } pack && pack && pack.Count >= pack.Room;
        bool ILocalHands.LeftBusy => Left != null;
        bool ILocalHands.HoldsOre => IsOre(Right) || IsOre(Left);

        int ILocalHands.OresInPackNear(float within)
        {
            int ores = -1;
            float nearest = within;
            int count = Physics.OverlapSphereNonAlloc(transform.position, within, around, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var pack = around[i].GetComponentInParent<Backpack>();
                if (!pack || pack.IsCarried) continue;
                float distance = Vector3.Distance(transform.position, pack.transform.position);
                if (distance >= nearest) continue;
                nearest = distance;
                ores = pack.Count;
            }
            return ores;
        }

        bool ILocalHands.Trolley(out Vector3 at, out int ores, out bool pushed)
        {
            at = default;
            ores = 0;
            pushed = false;
            if (!trolley)
                foreach (var cart in FindObjectsByType<Cart>(FindObjectsSortMode.None))
                    if (cart.Old) trolley = cart;
            if (!trolley) return false;
            at = trolley.transform.position;
            ores = trolley.Count;
            pushed = Cart == trolley;
            return true;
        }

        private static bool IsOre(IHandItem item) => item is OreItem ore && ore && ore.Amount == 0;

        bool ILocalHands.OreInWall(float within, out Vector3 point) => OreDeposit.Nearest(transform.position, within, out point);

        bool ILocalHands.OreOnFloor(float within, out Vector3 point)
        {
            point = default;
            float nearest = within;
            int count = Physics.OverlapSphereNonAlloc(transform.position, within, around, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var ore = around[i].GetComponentInParent<OreItem>();
                if (!ore || !ore.CanPickUp || ore.Amount > 0) continue;
                float distance = Vector3.Distance(transform.position, ore.transform.position);
                if (distance > nearest) continue;
                nearest = distance;
                point = ore.transform.position;
            }
            return nearest < within;
        }
    }
}
