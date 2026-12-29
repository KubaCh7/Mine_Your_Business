using System.Collections.Generic;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    // Lazy 3D A*: only the thin layer of free space next to a solid surface is traversable.
    // Nodes represent the centre of the body, so inside and outside corners both have clearance.
    internal sealed class CrawlRoute
    {
        internal readonly struct Pose
        {
            public readonly Vector3 Point, Normal;
            public Pose(Vector3 point, Vector3 normal) { Point = point; Normal = normal; }
        }

        private struct Node
        {
            public Pose pose;
            public float cost;
            public Vector3Int parent;
            public bool closed, squeezed;
        }

        private const float Step = .25f, Clearance = .46f;
        private readonly Collider[] hits = new Collider[32];
        private readonly RaycastHit[] casts = new RaycastHit[24];
        private readonly Dictionary<Vector3Int, Node> nodes = new();
        private readonly SortedSet<(float score, int x, int y, int z)> queue = new();
        private readonly List<Pose> path = new();
        private int index;
        public bool Done => index >= path.Count;
        public Pose Current => path[index];
        public Pose Ahead => path[Mathf.Min(index + 1, path.Count - 1)];
        public void Advance() => index++;
        public void Clear() { path.Clear(); index = 0; }

        internal static bool Surface(Collider c)
        {
            if (c is CharacterController) return false;
            var body = c.attachedRigidbody;
            return !body || (body.TryGetComponent<OreItem>(out var ore) && !ore.IsCarried);
        }

        // Snap a search waypoint onto the top of a low obstacle, without snapping onto ceilings.
        public Vector3 SurfacePoint(Vector3 point, Vector3 up)
        {
            int count = Physics.RaycastNonAlloc(point + up * 2.25f, -up, casts, 5,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float first = float.MaxValue;
            Vector3 result = point;
            for (int i = 0; i < count; i++)
            {
                var hit = casts[i];
                if (hit.distance >= first || Vector3.Dot(hit.normal, up) < .25f || !Surface(hit.collider)) continue;
                first = hit.distance;
                result = hit.point + hit.normal * Clearance;
            }
            return result;
        }

        // Test the segment too. A thin or slanted triangle can pass between adjacent free nodes.
        public bool ClearStep(Vector3 from, Vector3 to)
        {
            var delta = to - from;
            float distance = delta.magnitude;
            if (distance < .001f) return true;
            int count = Physics.SphereCastNonAlloc(from, .285f, delta / distance, casts, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool leaning = false;
            for (int i = 0; i < count; i++)
            {
                if (!Surface(casts[i].collider)) continue;
                // A body that already leans on a rock may still step away from it, or it would never get off. Only a step: no leap.
                if (casts[i].distance > 0f || distance > 1.2f) return false;
                leaning = true;
            }
            return count < casts.Length && (!leaning || ClearBehind(from, delta, distance));
        }

        // The same way seen from its far end, up to the rock the body leans on.
        private bool ClearBehind(Vector3 from, Vector3 delta, float distance)
        {
            // From behind, a wall is invisible to the physics. So first a look from this side, or the step could lead out of the cave.
            int walls = Physics.RaycastNonAlloc(from, delta / distance, casts, distance + .1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < walls; i++)
                if (Surface(casts[i].collider)) return false;
            if (walls == casts.Length) return false;
            int count = Physics.SphereCastNonAlloc(from + delta, .285f, -delta / distance, casts, Mathf.Max(.01f, distance - .3f),
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (Surface(casts[i].collider)) return false;
            return count < casts.Length;
        }

        private static readonly Vector3[] Axes = { Vector3.up, Vector3.down, Vector3.forward,
            Vector3.back, Vector3.left, Vector3.right };

        private static Vector3 Nearest(Collider collider, Vector3 p)
        {
            if (collider is not MeshCollider mesh || mesh.convex) return collider.ClosestPoint(p);
            // ClosestPoint does not support non-convex rock meshes.
            Vector3 nearest = p + Vector3.up * 2;
            foreach (var axis in Axes)
                if (mesh.Raycast(new Ray(p, axis), out var hit, .85f) &&
                    (nearest - p).sqrMagnitude > hit.distance * hit.distance)
                    nearest = hit.point;
            return nearest;
        }

        private Node Sample(Vector3Int key)
        {
            if (nodes.TryGetValue(key, out var cached)) return cached;
            Vector3 p = (Vector3)key * Step;
            int count = Physics.OverlapSphereNonAlloc(p, .64f, hits, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            Vector3 normal = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                var c = hits[i];
                if (!Surface(c)) continue;
                Vector3 gap = p - Nearest(c, p);
                float d = gap.magnitude;
                nearest = Mathf.Min(nearest, d);
                if (d < .31f) break;
                normal += gap.normalized * Mathf.Max(0, .66f - d);
            }
            normal.Normalize();
            bool blocked = nearest < .31f || nearest > .62f || normal == Vector3.zero;
            var n = new Node { closed = blocked, cost = float.PositiveInfinity,
                pose = new Pose(blocked ? p : p + normal * (Clearance - nearest), normal) };
            nodes.Add(key, n);
            return n;
        }

        // A shorter effective vertical distance favours scrambling over a box over circling it.
        private static float Distance(Vector3 d)
        {
            d.y *= .68f;
            return d.magnitude;
        }

        // A straight, supported line avoids the staircase of a grid path when cutting
        // across a runner. Keep the 3D pathfinder for lips, slopes, climbs and obstacles.
        public bool PlanApproach(Vector3 start, Vector3 target)
        {
            var delta = Vector3.ProjectOnPlane(target - start, Vector3.up);
            var end = start + delta;
            float length = delta.magnitude;
            if (Mathf.Abs(start.y - target.y) > .6f || length < .55f || length > 14 ||
                !ClearStep(start, end)) return Plan(start, target);
            int steps = Mathf.CeilToInt(length / Step);
            for (int i = 0; i <= steps; i++)
            {
                var point = Vector3.Lerp(start, end, (float)i / steps);
                if (!Physics.Raycast(point, Vector3.down, out var hit, Clearance + .055f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    hit.normal.y < .99f || hit.distance < Clearance - .055f || !Surface(hit.collider))
                    return Plan(start, target);
            }
            Clear();
            path.Add(new Pose(end, Vector3.up));
            return true;
        }

        public bool Plan(Vector3 start, Vector3 target, bool orbit = false)
        {
            Clear();
            nodes.Clear();
            queue.Clear();
            Vector3Int origin = Vector3Int.RoundToInt(start / Step);
            var first = Sample(origin);
            int near = Physics.OverlapSphereNonAlloc(start, .285f, hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < near; i++) first.squeezed |= Surface(hits[i]);
            // Rounding near a corner can put the first grid point inside solid rock.
            first.pose = new Pose(start, first.closed || first.squeezed ? Vector3.zero : first.pose.Normal);
            first.cost = 0;
            first.closed = false;
            nodes[origin] = first;
            queue.Add((0, origin.x, origin.y, origin.z));
            var best = origin;
            float error = float.MaxValue;
            // Bound work for disconnected or suspended noise sources.
            bool climbing = target.y > start.y + .65f;
            int limit = orbit ? (climbing ? 520 : 210) : 2800;
            for (int visited = 0; queue.Count > 0 && visited < limit; visited++)
            {
                var pop = queue.Min;
                queue.Remove(pop);
                var key = new Vector3Int(pop.x, pop.y, pop.z);
                var current = nodes[key];
                if (current.closed) continue;
                current.closed = true;
                nodes[key] = current;
                var pose = current.pose;
                float miss = (pose.Point - target).magnitude;
                if (miss < error) { best = key; error = miss; }
                if (miss <= (orbit ? .23f : .54f) || (error < (orbit ? .85f : 2f)
                    && pop.score > nodes[best].cost + error + .9f)) break;
                // Squeezed in between rocks, the nearest free place can be one cell farther away.
                int span = key == origin && first.squeezed ? 2 : 1;
                for (int x = -span; x <= span; x++)
                for (int y = -span; y <= span; y++)
                for (int z = -span; z <= span; z++)
                {
                    var next = key + new Vector3Int(x, y, z);
                    var n = Sample(next);
                    if (n.closed || Vector3.Dot(n.pose.Normal, pose.Normal) < -.1f) continue;
                    var delta = n.pose.Point - pose.Point;
                    float cost = current.cost + Mathf.Max(.06f, Distance(delta));
                    if (cost >= n.cost || !ClearStep(pose.Point, n.pose.Point)) continue;
                    n.cost = cost;
                    n.parent = key;
                    nodes[next] = n;
                    var gap = target - n.pose.Point;
                    float estimate = climbing ? gap.magnitude : Distance(gap);
                    queue.Add((cost + 1.14f * estimate, next.x, next.y, next.z));
                }
            }
            if (best == origin || (orbit && error > .85f)) return false;
            for (var key = best; key != origin; key = nodes[key].parent)
                path.Add(nodes[key].pose);
            path.Reverse();
            return true;
        }
    }
}
