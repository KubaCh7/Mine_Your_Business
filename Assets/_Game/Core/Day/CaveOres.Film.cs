using System;
using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Film only, never in a release: the ores as version 0.7 set them, for "-oldcave" (CaveTest.Cave.Old). The old trailer was
    // shot with them, so a shot can be taken again at the same rock.
    public sealed partial class CaveOres
    {
        private const float OldSpacing = 3.4f, OldMixing = .45f;
        private const int OldPatience = 40;

        private static void OldPrices()
        {
            var catalog = OreCatalog.Main;
            catalog.worstPool = 1650f;
            catalog.bestPool = 2000f;
            catalog.types[catalog.HeavyTypeId - 1].pricePerKg = 24f;
        }

        private static void OldPlan(OreCatalog catalog, CaveOreSettings settings, IReadOnlyList<CaveSpot> spots, float multiplier,
            System.Random random, Vector3? monster, List<Place> into, float taken = 0f)
        {
            var ores = OldRoll(catalog, multiplier, settings.tolerance, random, taken);
            OldChoose(settings, spots, random, monster, ores.Count,
                Mathf.Lerp(220f, 420f, catalog.QualityOf(multiplier)), into);
            if (into.Count == 0) return;
            Merge(catalog, ores, into.Count, catalog.PoolFor(multiplier) - taken);
            into.Sort((a, b) => a.Spot.Distance.CompareTo(b.Spot.Distance));

            // The value says how deep an ore lies, mixed up a little so nobody can read the cave from the train.
            ores.Sort((a, b) => a.Value.CompareTo(b.Value));
            var order = new List<(float depth, Ore ore)>(ores.Count);
            for (int i = 0; i < ores.Count; i++)
                order.Add((Mathf.Lerp((i + .5f) / ores.Count, (float)random.NextDouble(), OldMixing), ores[i]));
            order.Sort((a, b) => a.depth.CompareTo(b.depth));
            if (into.Count > order.Count) into.RemoveRange(order.Count, into.Count - order.Count);
            for (int i = 0; i < into.Count; i++)
            {
                var place = into[i];
                place.Ore = order[i].ore;
                into[i] = place;
            }
        }

        private static List<Ore> OldRoll(OreCatalog catalog, float multiplier, float tolerance, System.Random random, float taken = 0f)
        {
            var ores = new List<Ore>();
            float left = catalog.PoolFor(multiplier) - taken, slack = left * tolerance;
            int misses = 0;
            while (left > slack)
            {
                Ore ore;
                if (misses < OldPatience)
                {
                    catalog.Roll(random, multiplier, out int typeId, out float kg);
                    ore = Of(catalog, typeId, kg);
                }
                else if (!Worth(catalog, left, random, out ore)) break;
                if (ore.Value > left)
                {
                    misses++;
                    continue;
                }
                ores.Add(ore);
                left -= ore.Value;
            }
            return ores;
        }

        private static void Merge(OreCatalog catalog, List<Ore> ores, int most, float pool)
        {
            var random = new System.Random(most);
            foreach (var ore in ores) pool -= ore.Value;
            while (ores.Count > most && ores.Count > 1)
            {
                ores.Sort((a, b) => b.Value.CompareTo(a.Value));
                int last = ores.Count - 1;
                int value = ores[last].Value + ores[last - 1].Value;
                if (!Worth(catalog, value + pool * .5f, random, out var both) && !Worth(catalog, value, random, out both)) return;
                pool -= both.Value - value;
                ores.RemoveRange(last - 1, 2);
                ores.Add(both);
            }
        }

        private static void OldChoose(CaveOreSettings settings, IReadOnlyList<CaveSpot> spots, System.Random random, Vector3? monster,
            int count, float farthest, List<Place> into)
        {
            var middles = new Dictionary<int, (Vector3 sum, int count)>();
            var pick = new List<int>(spots.Count);
            for (int i = 0; i < spots.Count; i++)
            {
                middles.TryGetValue(spots[i].Room, out var room);
                middles[spots[i].Room] = (room.sum + spots[i].Position, room.count + 1);
                if (spots[i].Distance >= settings.nearestWalk && spots[i].Distance <= farthest) pick.Add(i);
            }
            for (int i = pick.Count - 1; i > 0; i--)
            {
                int other = random.Next(i + 1);
                (pick[i], pick[other]) = (pick[other], pick[i]);
            }
            foreach (int index in pick)
            {
                if (into.Count >= count) return;
                var spot = spots[index];
                if (monster.HasValue && Vector3.Distance(monster.Value, spot.Position) < MonsterRoom || !Apart(into, spot, OldSpacing)) continue;
                if (spot.Normal.y < .7f)
                {
                    if (!BeforeWall(spot, out var before)) continue;
                    into.Add(new Place
                    {
                        Spot = spot, Stand = before, Rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.up, spot.Normal), spot.Normal)
                    });
                    continue;
                }
                var room = middles[spot.Room];
                if (InTheWay(spot.Position) || !Facing(spot, room.sum / room.count, out var way, out var stand)) continue;
                var up = Vector3.Slerp(Vector3.up, spot.Normal, .5f);
                into.Add(new Place
                {
                    Spot = spot, Stand = stand, Rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(way, up), up)
                });
            }
        }
    }
}
