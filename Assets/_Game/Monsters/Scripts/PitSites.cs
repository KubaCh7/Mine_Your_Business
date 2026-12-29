using System.Collections.Generic;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    internal sealed class PitSites
    {
        private readonly CaveTest.World world;
        private readonly List<Vector3> bottlenecks = new(), routes = new(), entrances = new();
        private const int Layers = Physics.DefaultRaycastLayers;
        private const QueryTriggerInteraction Ignore = QueryTriggerInteraction.Ignore;

        internal PitSites(CaveTest.World cave)
        {
            world = cave;
            if (!world) return;
            var map = world.cave;
            var depth = map.Dist(map.station);
            var targets = new[] { map.landmark, map.vault, map.exit };
            var busy = new HashSet<CaveTest.Tunnel>();
            foreach (var destination in targets)
                if (destination != null) busy.UnionWith(map.Route(map.station,destination));
            foreach (var t in map.tunnels)
            {
                if (t.shut || t.blocked || t.pts.Count < 2 || depth[t.a.id] >= 999) continue;
                // Removing a bridge in the graph reveals paths with no alternative.
                bool required = false;
                if (busy.Contains(t))
                {
                    var without = map.Dist(map.station,t);
                    foreach (var destination in targets)
                        if (destination != null && depth[destination.id] < 999 && without[destination.id] >= 999)
                            required = true;
                }
                var list = required ? bottlenecks : busy.Contains(t) || t.tight ? routes : entrances;
                int first = Mathf.Clamp(t.from,1,t.pts.Count-1);
                int last = Mathf.Clamp(t.to,first,t.pts.Count-1);
                // Approach the ends from solid ground. Never use the centre of a bridge or chasm.
                list.Add(t.pts[first-1]);
                list.Add(t.pts[Mathf.Min(last+1,t.pts.Count-1)]);
                if (t.way == CaveTest.Way.Bridge || t.way == CaveTest.Way.Gorge) continue;
                for (int j = first; j <= last; j++)
                {
                    if (Vector3.Distance(t.pts[j-1],t.pts[j]) > 4) continue;
                    list.Add(Vector3.Lerp(t.pts[j-1],t.pts[j],.5f));
                }
            }
            // Prefer a crossing that players reach early on their first trip.
            float Distance(Vector3 v) => (v-world.spawn).sqrMagnitude;
            bottlenecks.Sort((a,b) => Distance(a).CompareTo(Distance(b)));
            routes.Sort((a,b) => Distance(a).CompareTo(Distance(b)));
        }

        private bool OnPath(List<Vector3> points, Unity.Netcode.NetworkList<SpiderColony.Pit> occupied,
            out Vector3 site)
        {
            site = default;
            int start = Random.Range(0,Mathf.Min(points.Count,occupied.Count == 0 ? 4 : points.Count));
            for (int i = 0; i < points.Count; i++)
            {
                var point = points[(i+start)%points.Count];
                Vector2 offset = Random.insideUnitCircle*.65f;
                if (TrySite(point+new Vector3(offset.x,0,offset.y),occupied,out site) &&
                    Mathf.Abs(point.y-site.y)<1.15f) return true;
            }
            return false;
        }

        internal bool Choose(Unity.Netcode.NetworkList<SpiderColony.Pit> occupied, out Vector3 site)
        {
            site = default;
            if (world && (OnPath(bottlenecks,occupied,out site) || OnPath(routes,occupied,out site)))
                return true;

            var deposits = Object.FindObjectsByType<OreDeposit>(FindObjectsSortMode.None);
            int start = Random.Range(0, deposits.Length);
            for (int i = 0; i < deposits.Length; i++)
            {
                var deposit = deposits[(start + i) % deposits.Length];
                if (deposit.Depleted) continue;
                float angle = Random.value * 360;
                for (int j = 0; j < 12; j++)
                {
                    var offset = Quaternion.Euler(0, angle + j * 137, 0) * Vector3.forward * Random.Range(1.6f, 2.45f);
                    if (!world && j < 5)
                    {
                        // Face the miners' approach in Test_Antek instead of hiding behind the ore.
                        var approach = Vector3.ProjectOnPlane(new Vector3(0,0,-10)-deposit.transform.position,Vector3.up);
                        offset = Quaternion.Euler(0,Random.Range(-37f,37f),0)*approach.normalized*2.05f;
                    }
                    if (TrySite(deposit.transform.position + offset, occupied, out site)) return true;
                }
            }

            if (world && OnPath(entrances,occupied,out site)) return true;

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
