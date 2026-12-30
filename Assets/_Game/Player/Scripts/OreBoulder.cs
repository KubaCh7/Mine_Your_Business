using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // One solid rock with a gem set in its surface, or a flat piece of a cave wall with a gem in it. The rock is a grid of distances (above 0 = stone),
    // so a hit can bite a piece out of any spot. The same seed and bites give the same rock on every
    // machine. All positions are local to the deposit, +Y points away from the surface it stands on.
    internal sealed class OreBoulder
    {
        internal const float Cell = .135f;
        private const int Probes = 64;

        internal readonly float Radius, GemRadius;
        // Small pieces of the same ore round the big one, for a deposit in a wall: where they sit and how big they are.
        internal readonly Vector4[] Crumbs = System.Array.Empty<Vector4>();
        internal readonly Vector3 Center, Gem, GemWay;
        private readonly int size;
        private readonly Vector3 corner;
        private readonly float[] stone;
        private readonly bool[] held;
        private readonly Vector3[] planes;
        private readonly float[] heights;
        private readonly int seed;
        private readonly bool wall;
        private readonly float back;
        private readonly float ground;   // stone below this height never comes loose
        private readonly int firstProbes, firstPoints;

        internal OreBoulder(int seed, float gemRadius, bool wall = false)
        {
            this.wall = wall;
            // In a wall the stone reaches a bit behind the ore, and only its last layer is sure to stay.
            back = gemRadius + .26f;
            ground = wall ? .15f - back : .02f;
            this.seed = seed;
            GemRadius = gemRadius;
            var random = new System.Random(seed);
            // Bigger ores sit in bigger rocks.
            Radius = Mathf.Max(.56f, gemRadius * 1.5f + .34f) * OreShapes.Range(random, .95f, 1.12f);
            Center = Vector3.up * (Radius * (wall ? .1f : .52f));
            if (wall)
            {
                Radius = gemRadius + .5f;
                Center = Vector3.zero;
            }

            // Random flat cuts make it look like broken rock, not like a ball.
            planes = new Vector3[11];
            heights = new float[planes.Length];
            float turn = OreShapes.Range(random, 0f, 6.28f);
            for (int i = 0; i < planes.Length; i++)
            {
                float y = Mathf.Lerp(.95f, -.8f, (i + .5f) / planes.Length), a = turn + i * 2.39996f;
                float r = Mathf.Sqrt(1f - y * y);
                planes[i] = new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a));
                planes[i] = (planes[i] + OreShapes.Direction(random) * .45f).normalized;
                heights[i] = Radius * OreShapes.Range(random, .58f, .95f);
            }

            size = Mathf.CeilToInt(Radius * 2f / Cell) + 4;
            corner = Center - Vector3.one * ((size - 1) * Cell * .5f);
            stone = new float[size * size * size];
            held = new bool[stone.Length];
            for (int z = 0, i = 0; z < size; z++)
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++, i++)
                        stone[i] = Shape(Point(x, y, z));

            // The gem looks to local +Z, up to 40 degrees to a side, so whoever places the rock can turn it to the player.
            float side = OreShapes.Range(random, -.7f, .7f), lift = wall ? OreShapes.Range(random, 1.2f, 1.5f) : OreShapes.Range(random, .35f, .85f);
            GemWay = new Vector3(Mathf.Sin(side) * Mathf.Cos(lift), Mathf.Sin(lift), Mathf.Cos(side) * Mathf.Cos(lift));
            float depth = 0f;
            while (depth < Radius * 1.2f && Shape(Center + GemWay * depth) > 0f) depth += .01f;
            // In a wall more than half of the ore is in the stone, so it looks grown in and not stuck on.
            Gem = wall ? Vector3.down * (gemRadius * .06f) : Center + GemWay * (depth - gemRadius * .12f);
            if (wall)
            {
                // Small ones round it: more along a seam than across, close ones bigger, never in a row.
                Crumbs = new Vector4[random.Next(5, 10)];
                float seam = OreShapes.Range(random, 0f, 3.14f), first = OreShapes.Range(random, 0f, 6.28f);
                for (int i = 0; i < Crumbs.Length; i++)
                {
                    float a = first + i * 2.39996f + OreShapes.Range(random, -.5f, .5f), far = OreShapes.Range(random, .02f, .34f);
                    float along = Mathf.Cos(a) * (gemRadius + far * 1.3f), across = Mathf.Sin(a) * (gemRadius * .95f + far * .6f);
                    Crumbs[i] = new Vector4(Mathf.Cos(seam) * along - Mathf.Sin(seam) * across, 0f, Mathf.Sin(seam) * along + Mathf.Cos(seam) * across,
                        Mathf.Lerp(.12f, .045f, far / .34f) * OreShapes.Range(random, .8f, 1.15f));
                }
            }
            firstProbes = Mathf.Max(1, StoneProbes());
            firstPoints = Mathf.Max(1, PointsAbove());
        }

        // Part of the stone around the gem that is still there, 1 to 0.
        internal float Grip => (float)StoneProbes() / firstProbes;
        // Part of the whole rock that is still there, 1 to 0.
        internal float Left => (float)PointsAbove() / firstPoints;

        private float Shape(Vector3 p)
        {
            p -= Center;
            if (wall) return Mathf.Min(-p.y, Mathf.Min(p.y + back, Radius - new Vector2(p.x, p.z).magnitude));
            // Below the middle the rock keeps most of its width, so it sits in the floor and never stands on a tip.
            float foot = p.y + Radius * .95f;
            if (p.y < 0f) p.y *= .35f;
            float inside = Mathf.Min(foot, Radius - p.magnitude);
            for (int i = 0; i < planes.Length; i++) inside = Mathf.Min(inside, heights[i] - Vector3.Dot(p, planes[i]));
            return inside;
        }

        private Vector3 Point(int x, int y, int z) => corner + new Vector3(x, y, z) * Cell;

        private float Rough(int i)
        {
            uint h = (uint)(i * 73856093) ^ (uint)(seed * 19349663);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 1023) / 1023f;
        }

        // Distance to the rock surface anywhere, above 0 = inside the stone.
        internal float At(Vector3 p)
        {
            p = (p - corner) / Cell;
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            if (x < 0 || y < 0 || z < 0 || x >= size - 1 || y >= size - 1 || z >= size - 1) return -Cell;
            float u = p.x - x, v = p.y - y, w = p.z - z;
            int i = x + size * (y + size * z), up = size, deep = size * size;
            float near = Mathf.Lerp(Mathf.Lerp(stone[i], stone[i + 1], u), Mathf.Lerp(stone[i + up], stone[i + up + 1], u), v);
            i += deep;
            float far = Mathf.Lerp(Mathf.Lerp(stone[i], stone[i + 1], u), Mathf.Lerp(stone[i + up], stone[i + up + 1], u), v);
            return Mathf.Lerp(near, far, w);
        }

        private Vector3 Probe(int k)
        {
            float y = 1f - 2f * (k + .5f) / Probes, a = k * 2.39996f, r = Mathf.Sqrt(1f - y * y);
            return Gem + new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a)) * (GemRadius + .035f);
        }

        private int StoneProbes()
        {
            int count = 0;
            for (int k = 0; k < Probes; k++)
                if (At(Probe(k)) > 0f) count++;
            return count;
        }

        // Where a hit breaks the stone and how much. Close to the gem the pieces are smaller, and they lean
        // towards the stone that still holds it, so digging around the gem always gets it out.
        // "sharp" = how much bigger than normal the bites are (workshop), or the limit here would swallow the upgrade.
        internal Vector4 Aim(Vector3 hit, bool onGem, float bite, float sharp = 1f)
        {
            if (onGem || (hit - Gem).magnitude < GemRadius + bite)
            {
                hit = onGem ? BesideGem(hit) : Vector3.Lerp(hit, BesideGem(hit), .6f);
                bite = Mathf.Min(bite, Mathf.Max(.13f, GemRadius * .85f) * sharp);
            }
            return new Vector4(hit.x, hit.y, hit.z, bite);
        }

        private Vector3 BesideGem(Vector3 hit)
        {
            float best = float.MaxValue;
            var spot = Gem;
            for (int k = 0; k < Probes; k++)
            {
                var p = Probe(k);
                float distance = (p - hit).sqrMagnitude;
                if (distance >= best || At(p) <= 0f) continue;
                best = distance;
                spot = p;
            }
            return spot;
        }

        private int PointsAbove()
        {
            int count = 0;
            for (int z = 0, i = 0; z < size; z++)
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++, i++)
                        if (stone[i] > 0f && corner.y + y * Cell > ground) count++;
            return count;
        }

        // Takes a rough bite out of the rock. Pieces that no longer touch the base are added to "loose".
        internal void Bite(Vector3 center, float radius, List<Vector3> loose)
        {
            for (int z = 0, i = 0; z < size; z++)
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++, i++)
                    {
                        float gap = (Point(x, y, z) - center).magnitude - radius * (.86f + .28f * Rough(i));
                        if (gap < stone[i]) stone[i] = gap;
                    }
            DropLoose(loose);
        }

        internal void Clear()
        {
            for (int i = 0; i < stone.Length; i++) stone[i] = -Cell;
        }

        private readonly Stack<int> open = new();

        private void DropLoose(List<Vector3> loose)
        {
            System.Array.Clear(held, 0, held.Length);
            int deep = size * size;
            for (int z = 0, i = 0; z < size; z++)
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++, i++)
                        if (stone[i] > 0f && corner.y + y * Cell < ground)
                        {
                            held[i] = true;
                            open.Push(i);
                        }
            // The outer layer of the grid is always empty, so neighbours never leave the array.
            while (open.Count > 0)
            {
                int i = open.Pop();
                Reach(i - 1);
                Reach(i + 1);
                Reach(i - size);
                Reach(i + size);
                Reach(i - deep);
                Reach(i + deep);
            }
            for (int i = 0; i < stone.Length; i++)
            {
                if (stone[i] <= 0f || held[i]) continue;
                stone[i] = -.3f * Cell;
                loose?.Add(Point(i % size, i / size % size, i / deep));
            }
        }

        private void Reach(int i)
        {
            if (i < 0 || i >= stone.Length || held[i] || stone[i] <= 0f) return;
            held[i] = true;
            open.Push(i);
        }

        // Faceted surface: one corner in every cell that the surface crosses, one quad on every crossed
        // edge. Submesh 0 is the weathered skin, 1 the fresh stone under it.
        internal bool Fill(Mesh mesh)
        {
            var corners = new Vector3[stone.Length];
            var fresh = new bool[stone.Length];
            int deep = size * size;
            for (int z = 0; z < size - 1; z++)
                for (int y = 0; y < size - 1; y++)
                    for (int x = 0; x < size - 1; x++)
                    {
                        int i = x + size * (y + size * z);
                        var sum = Vector3.zero;
                        int crossings = 0;
                        for (int e = 0; e < 12; e++)
                        {
                            int a = Edges[e, 0], b = Edges[e, 1];
                            float va = stone[i + Offset(a, deep)], vb = stone[i + Offset(b, deep)];
                            if (va > 0f == vb > 0f) continue;
                            sum += Vector3.Lerp(CornerOf(a), CornerOf(b), va / (va - vb));
                            crossings++;
                        }
                        if (crossings == 0) continue;
                        corners[i] = corner + (new Vector3(x, y, z) + sum / crossings) * Cell;
                        fresh[i] = Shape(corners[i]) > Cell * .3f;
                    }

            var points = new List<Vector3>();
            var skin = new List<int>();
            var inner = new List<int>();
            for (int z = 1; z < size - 1; z++)
                for (int y = 1; y < size - 1; y++)
                    for (int x = 1; x < size - 1; x++)
                    {
                        int i = x + size * (y + size * z);
                        Face(i, 1, size, deep);
                        Face(i, size, deep, 1);
                        Face(i, deep, 1, size);
                    }

            void Face(int i, int along, int s, int t)
            {
                bool inside = stone[i] > 0f;
                if (inside == stone[i + along] > 0f) return;
                int a = i - s - t, b = i - t, c = i, d = i - s;
                if (!inside) (b, d) = (d, b);
                Triangle(a, b, c);
                Triangle(a, c, d);
            }

            void Triangle(int a, int b, int c)
            {
                bool cut = (fresh[a] ? 1 : 0) + (fresh[b] ? 1 : 0) + (fresh[c] ? 1 : 0) >= 2;
                var list = cut ? inner : skin;
                list.Add(points.Count);
                list.Add(points.Count + 1);
                list.Add(points.Count + 2);
                points.Add(corners[a]);
                points.Add(corners[b]);
                points.Add(corners[c]);
            }

            mesh.Clear();
            if (points.Count == 0) return false;
            mesh.SetVertices(points);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(skin, 0);
            mesh.SetTriangles(inner, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return true;
        }

        private static readonly int[,] Edges =
        {
            { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 }, { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 }
        };

        private static Vector3 CornerOf(int c) => new(c & 1, c >> 1 & 1, c >> 2);
        private int Offset(int c, int deep) => (c & 1) + (c >> 1 & 1) * size + (c >> 2) * deep;
    }
}
