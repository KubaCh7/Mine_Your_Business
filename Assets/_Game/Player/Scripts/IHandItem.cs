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
        // Where an open palm lies on a carried thing, seen from its middle: outside, below and a little behind.
        internal static Vector3 PalmSide(int hand) => new Vector3(hand == 0 ? .45f : -.45f, -.72f, -.52f).normalized;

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
