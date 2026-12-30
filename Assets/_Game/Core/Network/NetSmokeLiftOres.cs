using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Part of the lift test of NetSmoke (-netsmoke host|client -day): ore that is let go or thrown while the platform moves,
    // small ore on the grating of its rim, and ore that got under the platform. The host checks its own world.
    public sealed partial class NetSmoke
    {
        private readonly List<NetworkObject> liftDrops = new();
        private readonly List<int> liftValues = new();

        private NetworkObject LiftOre(Vector3 onDeck, float kg, int seed)
        {
            var ore = Instantiate(OrePrefab(), Platforms.Get(Platforms.Lift).TransformPoint(onDeck), Quaternion.identity);
            ore.GetComponent<Player.OreItem>().ServerSetup(1, kg, seed);
            var thing = ore.GetComponent<NetworkObject>();
            thing.Spawn();
            return thing;
        }

        // Host, while the platform goes down: two pieces are let go at one spot, one is thrown towards the rail.
        private IEnumerator DropOnLift()
        {
            var deck = Platforms.Get(Platforms.Lift);
            var hands = Self ? Self.GetComponent<Player.PlayerCarry>() : null;
            liftDrops.Clear();
            liftValues.Clear();
            for (int i = 0; i < 3 && deck && hands; i++)
            {
                var hand = new Vector3(1.2f, 1.3f, -1.4f);
                var thing = LiftOre(hand, 6f, 90 + i);
                var ore = thing.GetComponent<Player.OreItem>();
                ore.SetCarrier(hands);
                yield return null;
                yield return null;
                ore.ServerRelease(deck.TransformPoint(hand), Quaternion.identity, false);
                if (i == 2) ore.Throw(new Vector3(4f, 2f, -1f));
                liftDrops.Add(thing);
                liftValues.Add(ore.Value);
                yield return Wait(.3f);
            }
            Check(liftDrops.Count == 3 && GameServices.World.LiftLevel > LiftBottom + 5f, "lift: three ores were let go while the platform was moving");
        }

        // Host, the platform stands at the bottom.
        private IEnumerator CheckLiftDrops()
        {
            var world = GameServices.World;
            var deck = Platforms.Get(Platforms.Lift);
            for (int i = 0; i < liftDrops.Count; i++)
            {
                var thing = liftDrops[i];
                bool there = thing && thing.IsSpawned;
                int value = there ? thing.GetComponent<Player.OreItem>().Value : 0;
                Check(there && LiesOnDeck(thing), "lift: ore " + i + " let go during the ride lies on the platform" +
                                                  (there ? " at " + Text(deck.InverseTransformPoint(thing.transform.position)) : ", it is gone"));
                Check(value == liftValues[i], "lift: ore " + i + " lost nothing of its value on the ride (" + liftValues[i] + " $ before, " + value + " $ now)");
                if (there) thing.Despawn();
            }

            // The holes of the grating are up to 28 cm wide, the smallest ores are smaller than that.
            var small = new List<NetworkObject>();
            for (int i = 0; i < 16; i++)
            {
                var at = Quaternion.Euler(0f, i * 22.5f + 7f, 0f) * new Vector3(0f, .5f, 3.7f + .4f * (i % 4));
                small.Add(LiftOre(at, 1f, 200 + i));
            }
            yield return Wait(2.5f);
            int lying = 0;
            foreach (var thing in small)
            {
                if (thing && thing.IsSpawned && LiesOnDeck(thing)) lying++;
                if (thing && thing.IsSpawned) thing.Despawn();
            }
            Check(lying == small.Count, "lift: small ores stay on the grating of the platform (" + lying + " of " + small.Count + ")");

            var lost = LiftOre(new Vector3(5.2f, -2f, .4f), 6f, 300);
            yield return Wait(1.5f);
            Check(lost && lost.IsSpawned && LiesOnDeck(lost), "lift: ore that got under the platform is put back on it" +
                (lost && lost.IsSpawned ? ", it is at " + Text(deck.InverseTransformPoint(lost.transform.position)) : ", it is gone"));
            if (lost && lost.IsSpawned) lost.Despawn();
        }

        private static bool LiesOnDeck(NetworkObject thing)
        {
            var at = Platforms.Get(Platforms.Lift).InverseTransformPoint(thing.transform.position);
            return at.y > 0f && at.y < 1f && new Vector2(at.x, at.z).magnitude < 5.7f;
        }
    }
}
