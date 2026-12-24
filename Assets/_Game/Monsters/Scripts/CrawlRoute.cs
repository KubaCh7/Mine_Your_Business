using System.Collections.Generic;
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
            public bool closed;
        }

        private const float Step = .25f, Clearance = .46f;
        private readonly Collider[] hits = new Collider[32];
        private readonly Dictionary<Vector3Int, Node> nodes = new();
        private readonly SortedSet<(float score, int x, int y, int z)> queue = new();
        private readonly List<Pose> path = new();
        private int index;
        public bool Done => index >= path.Count;
        public Pose Current => path[index];
        public Pose Ahead => path[Mathf.Min(index + 1, path.Count - 1)];
        public void Advance() => index++;
        public void Clear() { path.Clear(); index = 0; }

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
                if (c is CharacterController || c.attachedRigidbody) continue;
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

        public bool Plan(Vector3 start, Vector3 target)
        {
            nodes.Clear();
            queue.Clear();
            Vector3Int origin = Vector3Int.RoundToInt(start / Step);
            var first = Sample(origin);
            first.cost = 0;
            first.closed = false;
            nodes[origin] = first;
            queue.Add((0, origin.x, origin.y, origin.z));
            var best = origin;
            float error = float.MaxValue;
            // Bound work for disconnected or suspended noise sources.
            for (int visited = 0; queue.Count > 0 && visited < 2800; visited++)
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
                if (miss <= .54f || (error < 2 && pop.score > nodes[best].cost + error + .9f)) break;
                for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                {
                    var next = key + new Vector3Int(x, y, z);
                    var n = Sample(next);
                    if (n.closed || Vector3.Dot(n.pose.Normal, pose.Normal) < -.1f) continue;
                    var delta = n.pose.Point - pose.Point;
                    float cost = current.cost + Mathf.Max(.06f, Distance(delta));
                    if (cost >= n.cost) continue;
                    n.cost = cost;
                    n.parent = key;
                    nodes[next] = n;
                    queue.Add((cost + 1.14f * Distance(target - n.pose.Point), next.x, next.y, next.z));
                }
            }
            if (error > 2.2f) return false;
            Clear();
            for (var key = best; key != origin; key = nodes[key].parent)
                path.Add(nodes[key].pose);
            path.Reverse();
            return true;
        }
    }
}
