using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    // A way over the floor of the cave for something that walks upright. The search looks at the ground as it goes and is
    // spread over many frames (Step), so a long way costs no hitch. Host only.
    internal sealed class FloorRoute
    {
        private struct Node
        {
            public Vector3 feet;
            public float cost;
            public (int, int, int) parent;
            public bool closed;
        }

        private const float Cell = .6f, Storey = 1.2f;
        private const float StepUp = .62f, StepDown = .8f, Radius = .3f, Height = 1.8f, Slope = .64f;
        private const int Layers = Physics.DefaultRaycastLayers, Most = 5000;
        private const QueryTriggerInteraction Ignore = QueryTriggerInteraction.Ignore;
        private readonly Dictionary<(int, int, int), Node> nodes = new();
        private readonly SortedSet<(float score, int x, int y, int z)> queue = new();
        private readonly List<Vector3> path = new();
        private readonly Collider[] near = new Collider[16];
        private readonly RaycastHit[] ways = new RaycastHit[12];
        private (int, int, int) first;
        private int index, visited;

        internal bool Searching { get; private set; }
        internal bool Failed { get; private set; }
        internal Vector3 Goal { get; private set; }
        internal bool Done => index >= path.Count;
        internal Vector3 Next => path[index];
        internal void Advance() => index++;

        // Whoever walked on while the search ran does not go back to where it began.
        internal void Catch(Vector3 feet)
        {
            float best = float.MaxValue;
            int found = 0;
            for (int i = 0; i < path.Count && i < 8; i++)
            {
                float gap = (path[i] - feet).sqrMagnitude;
                if (gap >= best) continue;
                best = gap;
                found = i;
            }
            index = found;
        }

        internal void Clear()
        {
            path.Clear();
            nodes.Clear();
            queue.Clear();
            index = visited = 0;
            Searching = Failed = false;
        }

        private static (int, int, int) Key(Vector3 p) =>
            (Mathf.RoundToInt(p.x / Cell), Mathf.RoundToInt(p.y / Storey), Mathf.RoundToInt(p.z / Cell));

        // The old way stays walkable until the new one is found.
        internal void Begin(Vector3 from, Vector3 to)
        {
            nodes.Clear();
            queue.Clear();
            visited = 0;
            Goal = to;
            first = Key(from);
            nodes[first] = new Node { feet = from };
            queue.Add((0, first.Item1, first.Item2, first.Item3));
            Searching = true;
            Failed = false;
        }

        internal void Step(int budget)
        {
            while (Searching && budget-- > 0)
            {
                if (queue.Count == 0 || ++visited > Most)
                {
                    Searching = false;
                    Failed = true;
                    path.Clear();
                    index = 0;
                    return;
                }
                var pop = queue.Min;
                queue.Remove(pop);
                var key = (pop.x, pop.y, pop.z);
                var here = nodes[key];
                if (here.closed) continue;
                here.closed = true;
                nodes[key] = here;
                var left = Goal - here.feet;
                if (new Vector2(left.x, left.z).sqrMagnitude < .9f * .9f && Mathf.Abs(left.y) < 1.2f)
                {
                    Finish(key);
                    return;
                }
                for (int i = 0; i < 9; i++)
                {
                    if (i == 4) continue;
                    var place = new Vector3((key.x + i % 3 - 1) * Cell, here.feet.y, (key.z + i / 3 - 1) * Cell);
                    if (!Walk(here.feet, place, out var feet)) continue;
                    var next = Key(feet);
                    float cost = here.cost + Vector3.Distance(here.feet, feet);
                    if (next == key || nodes.TryGetValue(next, out var known) && (known.closed || known.cost <= cost)) continue;
                    nodes[next] = new Node { feet = feet, cost = cost, parent = key };
                    queue.Add((cost + 1.2f * Vector3.Distance(feet, Goal), next.Item1, next.Item2, next.Item3));
                }
            }
        }

        private void Finish((int, int, int) key)
        {
            path.Clear();
            index = 0;
            for (; key != first; key = nodes[key].parent) path.Add(nodes[key].feet);
            path.Reverse();
            Searching = false;
        }

        // Rock and what stands fast. Players and loose things get out of the way.
        private static bool Solid(Collider c) => c is not CharacterController && !c.attachedRigidbody;

        // Free, dry floor for a man of stone.
        internal static bool Floor(Vector3 point, float up, float down, out Vector3 feet, Collider[] near)
        {
            feet = point;
            if (!Physics.Raycast(point + Vector3.up * up, Vector3.down, out var hit, up + down, Layers, Ignore) ||
                hit.normal.y < Slope || !Solid(hit.collider)) return false;
            feet = hit.point;
            var world = Core.GameServices.World;
            if (world != null && feet.y < world.WaterAt(feet) + .05f) return false;
            // On a slope the round foot of the capsule needs a little more room.
            int count = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * (Radius + .3f), feet + Vector3.up * (Height - Radius), Radius, near, Layers, Ignore);
            for (int i = 0; i < count; i++)
                if (Solid(near[i])) return false;
            return count < near.Length;
        }

        private bool Walk(Vector3 from, Vector3 to, out Vector3 feet)
        {
            if (!Floor(to, StepUp, StepDown, out feet, near)) return false;
            var start = from + Vector3.up * .8f;
            var way = feet + Vector3.up * .8f - start;
            int count = Physics.RaycastNonAlloc(start, way.normalized, ways, way.magnitude, Layers, Ignore);
            for (int i = 0; i < count; i++)
                if (Solid(ways[i].collider)) return false;
            return count < ways.Length;
        }
    }
}
