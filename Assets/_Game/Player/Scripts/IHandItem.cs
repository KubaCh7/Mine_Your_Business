using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Anything a player can hold: ore and cash (OreItem), goods of the shop (NoiseLure), pickaxes and the loose things of
    // the world (LooseItem). The thing itself knows its carrier, PlayerCarry knows in which hand or slot it is.
    internal interface IHandItem
    {
        NetworkObject NetworkObject { get; }
        Transform Visual { get; }       // what the arms move around while it is carried
        string ShortName { get; }
        bool IsTool { get; }            // may go into a tool slot
        bool OneHanded { get; }         // may go into the left hand
        Vector3 Size { get; }           // the box around Visual, in its own space, at scale 1
        Vector3 Middle { get; }
        void ShowInHand(bool on);       // false: in a slot that is not drawn
    }

    internal static class HandItems
    {
        // Where the palm lies on a wider thing, seen from its middle: outside, a little below and behind.
        internal static Vector3 PalmSide(int hand) => new Vector3(hand == 0 ? .88f : -.88f, -.42f, -.20f).normalized;

        // Mugs, bottles and lanterns stand in the fist. The hands of the miner are never quite open.
        internal static bool InFist(IHandItem item) => Mathf.Max(item.Size.x, item.Size.z) < .17f;

        // How far under the middle of such a thing the fist is, so that most of it stays in sight above the fingers.
        internal static float FistDrop(float height) => Mathf.Max(height * .3f, .085f - height * .5f);

        // Too heavy or too big for one hand. It takes both when the left one is free.
        internal const float BothKg = 12f, BothSize = .6f;
        internal static bool Big(IHandItem item) => item is Backpack || item is LooseItem { IsPickaxe: false } thing &&
            (thing.Kg >= BothKg || Mathf.Max(thing.Size.x, thing.Size.y, thing.Size.z) > BothSize);

        // Metres from the middle of a thing, turned like this, to its surface. A thing counts as an egg in its box.
        internal static float Surface(IHandItem item, Quaternion turn, Vector3 direction)
        {
            var way = Quaternion.Inverse(turn) * direction;
            var half = item.Size * .5f;
            float sum = 0f;
            for (int i = 0; i < 3; i++)
            {
                float part = way[i] / Mathf.Max(.01f, half[i]);
                sum += part * part;
            }
            return 1f / Mathf.Sqrt(Mathf.Max(1e-4f, sum));
        }
    }
}
