using System.Collections.Generic;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    internal sealed class PitSites
    {
        private readonly CaveTest.World world;
        private readonly List<Vector3> entrances = new();
        private readonly List<Vector3> mainRoutes = new();
        private const int Layers = Physics.DefaultRaycastLayers;
        private const QueryTriggerInteraction Ignore = QueryTriggerInteraction.Ignore;

        internal PitSites(CaveTest.World cave)
        {
            world = cave;
            if (!world) return;
            var map = world.cave;
            var depth = map.Dist(map.station);
            var busy = new HashSet<CaveTest.Tunnel>();
            foreach (var destination in new[] { map.landmark, map.vault, map.exit })
                if (destination != null) busy.UnionWith(map.Route(map.station, destination));
            foreach (var t in map.tunnels)
            {
                if (t.shut || t.blocked || t.pts.Count < 2) continue;
                var candidates = busy.Contains(t) || t.tight || t.way == CaveTest.Way.Bridge ? mainRoutes : entrances;
                AddEnd(t.a, t.b, candidates);
                AddEnd(t.b, t.a, candidates);
            }

            void AddEnd(CaveTest.Room room, CaveTest.Room other, List<Vector3> candidates)
            {
                if (room == map.station || room.pocket || depth[room.id] >= 999) return;
                Vector3 dir = Vector3.ProjectOnPlane(other.pos - room.pos, Vector3.up).normalized;
                candidates.Add(room.pos + dir * (room.Ext(dir) * .74f));
            }
        }

        internal bool Choose(Unity.Netcode.NetworkList<SpiderColony.Pit> occupied, out Vector3 site)
        {
            site = default;
            var deposits = Object.FindObjectsByType<OreDeposit>(FindObjectsSortMode.None);
            int start = Random.Range(0, deposits.Length);
            for (int i = 0; i < deposits.Length; i++)
            {
                var deposit = deposits[(start + i) % deposits.Length];
                if (deposit.Depleted) continue;
                float angle = Random.value * 360;
                for (int j = 0; j < 12; j++)
                {
                    var offset = Quaternion.Euler(0, angle + j * 137, 0) * Vector3.forward * Random.Range(1.6f, 3.2f);
                    if (TrySite(deposit.transform.position + offset, occupied, out site)) return true;
                }
            }

            foreach (var entries in new[] { mainRoutes, entrances })
            {
                start = Random.Range(0, entries.Count);
                for (int i = 0; i < entries.Count; i++)
                {
                    Vector3 entry = entries[(start + i) % entries.Count];
                    for (int j = 0; j < 5; j++)
                    {
                        Vector2 offset = Random.insideUnitCircle * 2;
                        if (TrySite(entry + new Vector3(offset.x, 0, offset.y), occupied, out site)) return true;
                    }
                }
            }

            // The test arena has no procedural tunnel graph.
            if (!world)
                for (int i = 0; i < 80; i++)
                    if (TrySite(new Vector3(Random.Range(-9f, 9f), 0, Random.Range(-2f, 11f)), occupied, out site))
                        return true;
            return false;
        }

        private bool TrySite(Vector3 sample, Unity.Netcode.NetworkList<SpiderColony.Pit> occupied, out Vector3 point)
        {
            point = default;
            if (world && !world.cave.Ground(sample + Vector3.up * 2, out sample)) return false;
            if (!Physics.Raycast(sample + Vector3.up * 1.25f, Vector3.down, out var hit, 3.6f, Layers, Ignore)
                || hit.rigidbody || hit.normal.y < .94f || hit.collider.GetComponentInParent<OreDeposit>()) return false;
            point = hit.point;
            if (world && (point.y < world.water + .32f || Vector3.Distance(world.spawn, point) < 14)) return false;
            if (!world && (point.z < -4 || Mathf.Abs(point.y) > .3f)) return false;
            foreach (var player in PlayerRegistry.All)
                if (player.Body && Vector3.Distance(player.Body.position, point) < 4) return false;
            foreach (var pit in occupied)
                if (Vector3.Distance(pit.Point, point) < (world ? 8 : 3.8f)) return false;
            if (Physics.CheckCapsule(point + Vector3.up * 1.12f, point + Vector3.up * 1.4f, .94f, Layers, Ignore))
                return false;
            // The dark centre sits lower than the teeth. A ledge inside the lip can
            // otherwise poke through even when the eight outer samples are clear.
            if (Physics.CheckBox(point + Vector3.up * .21f, new Vector3(.465f,.154f,.465f),
                Quaternion.identity, Layers, Ignore)) return false;
            for (int i = 0; i < 8; i++)
            {
                var edge = point + Quaternion.Euler(0, i * 45, 0) * Vector3.forward * .9f;
                if (!Physics.Raycast(edge + Vector3.up * .32f, Vector3.down, out var floor, .64f, Layers, Ignore)
                    || floor.rigidbody || Mathf.Abs(floor.point.y - point.y) > .135f) return false;
            }
            return true;
        }

        internal static bool Clear(Vector3 from, Vector3 to, Transform target, Transform source = null)
        {
            if (!Physics.Linecast(from, to, out var hit, Layers, Ignore)) return true;
            return hit.transform.IsChildOf(target) || (source && hit.transform.IsChildOf(source));
        }
    }
}
