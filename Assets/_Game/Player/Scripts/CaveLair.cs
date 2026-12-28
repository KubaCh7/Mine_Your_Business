using System.Collections.Generic;
using CaveTest;
using UnityEngine;

namespace MineYourBusiness.Player
{
    internal static class CaveLair
    {
        private const int Layers = Physics.DefaultRaycastLayers;
        private const QueryTriggerInteraction IgnoreTriggers = QueryTriggerInteraction.Ignore;

        // Dist() charges extra for obstacles. Count actual passages instead, excluding locked routes.
        private static int[] Depths(Cave cave)
        {
            var depths = new int[cave.rooms.Count];
            System.Array.Fill(depths, -1);
            var pending = new Queue<Room>();
            pending.Enqueue(cave.station);
            depths[cave.station.id] = 0;
            while (pending.Count > 0)
            {
                var room = pending.Dequeue();
                foreach (var tunnel in cave.tunnels)
                {
                    if (tunnel.blocked || tunnel.shut) continue;
                    var next = tunnel.a == room ? tunnel.b : tunnel.b == room ? tunnel.a : null;
                    if (next == null || depths[next.id] >= 0) continue;
                    depths[next.id] = depths[room.id] + 1;
                    pending.Enqueue(next);
                }
            }
            return depths;
        }

        internal static bool Choose(CaveTest.World world, Vector3 player, CaveEncounterSettings settings,
            int previousRoom, out Pose pose, out int roomId)
        {
            var cave = world.cave;
            var depths = Depths(cave);
            var minSquared = settings.safeDistance * settings.safeDistance;
            float best = -1;
            pose = default;
            roomId = -1;
            foreach (var room in cave.rooms)
            {
                if (depths[room.id] < settings.minTunnels || room.pocket ||
                    room == cave.exit || room == cave.vault) continue;

                // One vote per chamber, so a large room doesn't win by having more floor.
                float score = Random.value;
                if (cave.lairs.Contains(room)) score += 4;
                if (!room.open) score += 1;
                if (room.id != previousRoom) score += 8;
                if (score + 2 <= best) continue;
                float angle = Random.value * Mathf.PI * 2;
                for (int i = 0; i < 24; i++)
                {
                    var sample = room.At(angle + i * 2.4f, i < 12 ? .62f : .32f);
                    if (!TryFloor(world, room, sample, out var point, out var forward)) continue;
                    if ((point - world.spawn).sqrMagnitude < minSquared ||
                        (point - cave.station.pos).sqrMagnitude < minSquared ||
                        (point - player).sqrMagnitude < minSquared) continue;
                    bool hidden = Physics.Linecast(world.spawn + Vector3.up * 1.6f,
                        point + Vector3.up * .5f, Layers, IgnoreTriggers);
                    float rank = score + (hidden ? 2 : 0);
                    if (rank > best)
                    {
                        best = rank;
                        pose = new Pose(point, Quaternion.LookRotation(forward));
                        roomId = room.id;
                    }
                    if (hidden) break;
                }
            }
            return roomId >= 0;
        }

        private static bool TryFloor(CaveTest.World world, Room room, Vector3 sample,
            out Vector3 point, out Vector3 forward)
        {
            point = forward = default;
            if (!world.cave.Ground(sample + Vector3.up * 2.5f, out var floor) ||
                Mathf.Abs(floor.y - room.pos.y) > 2.5f ||
                !Physics.Raycast(floor + Vector3.up * 1.2f, Vector3.down, out var hit, 2, Layers, IgnoreTriggers) ||
                hit.rigidbody || hit.normal.y < .86f || hit.point.y < world.water + .15f ||
                Mathf.Abs(hit.point.y - floor.y) > .45f) return false;

            point = hit.point + hit.normal * .46f;
            if (world.cave.Sample(point + Vector3.up * .7f) < .8f ||
                Physics.CheckCapsule(point + Vector3.up * .45f, point + Vector3.up * 1.1f,
                    .78f, Layers, IgnoreTriggers)) return false;
            forward = Vector3.ProjectOnPlane(room.pos - point, Vector3.up).normalized;
            if (forward == Vector3.zero ||
                Physics.SphereCast(point + Vector3.up * .35f, .4f, forward, out _, 2, Layers, IgnoreTriggers))
                return false;
            return Physics.Raycast(point + forward * 2 + Vector3.up, Vector3.down, out var next,
                2.2f, Layers, IgnoreTriggers) && next.normal.y > .7f && next.point.y > world.water;
        }
    }
}
