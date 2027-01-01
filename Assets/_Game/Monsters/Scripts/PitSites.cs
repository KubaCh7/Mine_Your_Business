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
        private const int Around = 20;          // places looked at round a pit, to see whether a miner gets past it
        private const float Body = .36f;        // radius of a miner
        private const float HighestStep = .6f;  // metres up or down between two of those places
        private const float FromRail = 6f, FromCarts = 2.6f, FromWall = 1.8f;
        private const float Away = 9f, Sight = 30f;  // metres: no pit opens nearer to a player, nor in view up to this far
        private readonly float around;
        private const int Layers = Physics.DefaultRaycastLayers;
        private const QueryTriggerInteraction Ignore = QueryTriggerInteraction.Ignore;

        internal PitSites(CaveTest.World cave, float grabRadius)
        {
            world = cave;
            around = grabRadius + .45f;
            if (!world) return;
            var map = world.cave;
            var depth = map.Dist(map.station);
            var targets = new[] { map.landmark, map.vault, map.exit };
            var busy = new HashSet<CaveTest.Tunnel>();
            foreach (var destination in targets)
                if (destination != null) busy.UnionWith(map.Route(map.station, destination));
            foreach (var t in map.tunnels)
            {
                if (t.shut || t.blocked || t.pts.Count < 2 || depth[t.a.id] >= 999) continue;
                // Without this tunnel, is there still a way to every place worth going to?
                bool required = false;
                if (busy.Contains(t))
                {
                    var without = map.Dist(map.station, t);
                    foreach (var destination in targets)
                        if (destination != null && depth[destination.id] < 999 && without[destination.id] >= 999) required = true;
                }
                var list = required ? bottlenecks : busy.Contains(t) || t.tight ? routes : entrances;
                int first = Mathf.Clamp(t.from, 1, t.pts.Count - 1);
                int last = Mathf.Clamp(t.to, first, t.pts.Count - 1);
                // The ends are met from solid ground. Never the middle of a bridge or a chasm.
                list.Add(t.pts[first - 1]);
                list.Add(t.pts[Mathf.Min(last + 1, t.pts.Count - 1)]);
                if (t.way == CaveTest.Way.Bridge || t.way == CaveTest.Way.Gorge) continue;
                for (int j = first; j <= last; j++)
                    if (Vector3.Distance(t.pts[j - 1], t.pts[j]) <= 4) list.Add(Vector3.Lerp(t.pts[j - 1], t.pts[j], .5f));
            }
            // Rather a crossing that miners reach early on their way.
            float Far(Vector3 v) => (v - world.spawn).sqrMagnitude;
            bottlenecks.Sort((a, b) => Far(a).CompareTo(Far(b)));
            routes.Sort((a, b) => Far(a).CompareTo(Far(b)));
        }

        // On the way of the miners. TrySite still wants free floor beside the pit, so it never closes a passage.
        private bool OnPath(List<Vector3> points, List<Vector3> occupied, out Vector3 site)
        {
            site = default;
            int start = Random.Range(0, Mathf.Min(points.Count, occupied.Count == 0 ? 4 : points.Count));
            for (int i = 0; i < points.Count; i++)
            {
                var point = points[(i + start) % points.Count];
                Vector2 offset = Random.insideUnitCircle * .65f;
                if (TrySite(point + new Vector3(offset.x, 0, offset.y), occupied, out site) && Mathf.Abs(point.y - site.y) < 1.15f) return true;
            }
            return false;
        }

        // The rocks a pit likes to be near: the ores that still stand.
        internal static List<Vector3> Rocks()
        {
            var rocks = new List<Vector3>();
            foreach (var deposit in Object.FindObjectsByType<OreDeposit>(FindObjectsSortMode.None))
                if (!deposit.Depleted) rocks.Add(Before(deposit.transform.position, deposit.transform.up));
            return rocks;
        }

        // An ore can sit in a wall. Then a pit is looked for round a place on the open side of it, not inside the rock.
        internal static Vector3 Before(Vector3 ore, Vector3 normal) =>
            normal.y < .7f ? ore + Vector3.ProjectOnPlane(normal, Vector3.up).normalized * FromWall : ore;

        internal bool Choose(List<Vector3> occupied, List<Vector3> rocks, out Vector3 site)
        {
            site = default;
            if (world && (OnPath(bottlenecks, occupied, out site) || OnPath(routes, occupied, out site))) return true;
            int start = Random.Range(0, rocks.Count);
            for (int i = 0; i < rocks.Count; i++)
            {
                var rock = rocks[(start + i) % rocks.Count];
                float angle = Random.value * 360;
                for (int j = 0; j < 12; j++)
                {
                    var offset = Quaternion.Euler(0, angle + j * 137, 0) * Vector3.forward * Random.Range(1.6f, 3.2f);
                    if (TrySite(rock + offset, occupied, out site)) return true;
                }
            }

            if (world && OnPath(entrances, occupied, out site)) return true;

            // The test arena has no procedural tunnel graph.
            if (!world)
                for (int i = 0; i < 80; i++)
                    if (TrySite(new Vector3(Random.Range(-9f, 9f), 0, Random.Range(-2f, 11f)), occupied, out site))
                        return true;
            return false;
        }

        // The admin wants one before their eyes: only the rules about seeing players fall away, and it stays out of the reach of its hand.
        internal bool Called(Vector3 sample, out Vector3 point) => TrySite(sample, new List<Vector3>(), out point, true);

        private bool TrySite(Vector3 sample, List<Vector3> occupied, out Vector3 point, bool called = false)
        {
            point = default;
            if (world && !world.cave.Ground(sample + Vector3.up * 2, out sample)) return false;
            if (!Physics.Raycast(sample + Vector3.up * 1.25f, Vector3.down, out var hit, 3.6f, Layers, Ignore)
                || hit.rigidbody || hit.normal.y < .94f || hit.collider.GetComponentInParent<OreDeposit>()) return false;
            point = hit.point;
            if (world && (point.y < world.water + .32f || Vector3.Distance(world.spawn, point) < 14)) return false;
            if (world && !Allowed(point)) return false;
            if (!world && (point.z < -4 || Mathf.Abs(point.y) > .3f)) return false;
            foreach (var player in PlayerRegistry.All)
            {
                if (!player.Body || !player.IsAlive) continue;
                float apart = Vector3.Distance(player.Body.position, point);
                if (apart < (world && !called ? Away : 4f)) return false;
                // it opens while players walk about, so never before their eyes
                if (world && !called && apart < Sight && !Physics.Linecast(player.Body.position + Vector3.up * 1.6f, point + Vector3.up * .3f, Layers, Ignore)) return false;
            }
            foreach (var pit in occupied)
                if (Vector3.Distance(pit, point) < (world ? 8 : 3.8f)) return false;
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
            return !world || WayRound(point);
        }

        // Never at the train stop, at the train's rails or on the rails of the mine carts.
        private bool Allowed(Vector3 point)
        {
            var map = world.cave;
            if (map.RoomAt(point) == map.station || map.NearRail(point, FromRail)) return false;
            foreach (var sleeper in world.track)
                if ((sleeper - point).sqrMagnitude < FromCarts * FromCarts) return false;
            return true;
        }

        // A pit may lie in the open or at a wall, but never so that nobody gets past it: free floor on two sides with
        // no way between them outside the reach of the hand is a passage it would close, and it may be the only way back.
        private bool WayRound(Vector3 middle)
        {
            int stretches = 0, free = 0;
            bool standing = Standing(middle, 0, out float height);
            for (int i = 1; i <= Around; i++)
            {
                bool next = Standing(middle, i % Around, out float other);
                if (next) free++;
                if (standing && !(next && Mathf.Abs(other - height) <= HighestStep)) stretches++;
                standing = next;
                height = other;
            }
            return free > 0 && stretches <= 1;
        }

        private bool Standing(Vector3 middle, int side, out float height)
        {
            var at = middle + Quaternion.AngleAxis(side * (360f / Around), Vector3.up) * Vector3.forward * around;
            bool ground = Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out var floor, 2.6f, Layers, Ignore);
            height = floor.point.y;
            return ground && height > world.water && !Physics.CheckCapsule(floor.point + Vector3.up * (Body + .25f),
                floor.point + Vector3.up * (1.8f - Body), Body, Layers, Ignore);
        }

        internal static bool Clear(Vector3 from, Vector3 to, Transform target, Transform source = null)
        {
            if (!Physics.Linecast(from, to, out var hit, Layers, Ignore)) return true;
            return hit.transform.IsChildOf(target) || (source && hit.transform.IsChildOf(source));
        }
    }
}
