using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // One solid rock with a gem set in its surface. The rock is a grid of distances (above 0 = stone),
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
        private readonly float thick;
        private readonly int firstProbes, firstPoints;

        internal OreBoulder(int seed, float gemRadius, bool wall = false)
        {
            this.seed = seed;
            GemRadius = gemRadius;
            var random = new System.Random(seed);
            // Bigger ores sit in bigger rocks.
            Radius = Mathf.Max(.56f, gemRadius * 1.5f + .34f) * OreShapes.Range(random, .95f, 1.12f);
            Center = Vector3.up * (Radius * (wall ? .1f : .52f));
            // In a wall it is a flat swelling of the rock, only as thick as the ore needs, that runs out into the wall all round.
            thick = wall ? Mathf.Max(.27f, gemRadius * 1.25f + .06f) : 0f;
            if (wall)
            {
                Radius = Mathf.Max(.84f, gemRadius * 1.5f + .6f) * OreShapes.Range(random, .95f, 1.1f);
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

            if (wall)
            {
                // Broad faces that run up to one crooked ridge, folded the same way as the wall around (CaveCrust).
                planes = new Vector3[6];
                heights = new float[planes.Length];
                for (int i = 0; i < planes.Length; i++)
                {
                    float a = turn + (i + OreShapes.Range(random, -.34f, .34f)) * 6.2832f / planes.Length;
                    float peak = thick + OreShapes.Range(random, -.05f, .05f), foot = Radius * OreShapes.Range(random, .5f, .78f);
                    planes[i] = new Vector3(Mathf.Cos(a) * peak, foot, Mathf.Sin(a) * peak).normalized;
                    heights[i] = planes[i].y * peak;
                }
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
            float side = OreShapes.Range(random, -.7f, .7f), lift = wall ? OreShapes.Range(random, 1.1f, 1.45f) : OreShapes.Range(random, .35f, .85f);
            GemWay = new Vector3(Mathf.Sin(side) * Mathf.Cos(lift), Mathf.Sin(lift), Mathf.Cos(side) * Mathf.Cos(lift));
            float depth = 0f;
            while (depth < Radius * 1.2f && Shape(Center + GemWay * depth) > 0f) depth += .01f;
            Gem = Center + GemWay * (depth - gemRadius * (wall ? .25f : .12f));
            // Half of the ore at most is in the wall behind, or it could not fall out.
            if (wall) Gem.y = Mathf.Max(Gem.y, gemRadius * .75f);
            if (wall)
            {
                Crumbs = new Vector4[random.Next(4, 8)];
                float seam = OreShapes.Range(random, 0f, 3.14f);   // they lie along a seam through the ore
                for (int i = 0; i < Crumbs.Length; i++)
                {
                    float along = (i % 2 == 0 ? 1f : -1f) * (gemRadius + .1f + .11f * i * OreShapes.Range(random, .8f, 1.1f)), off = OreShapes.Range(random, -.09f, .09f);
                    var at = new Vector3(Gem.x + Mathf.Cos(seam) * along - Mathf.Sin(seam) * off, thick + .1f, Gem.z + Mathf.Sin(seam) * along + Mathf.Cos(seam) * off);
                    while (at.y > -.1f && Shape(at) <= .02f) at.y -= .01f;
                    Crumbs[i] = new Vector4(at.x, at.y, at.z, at.y < .05f ? 0f : OreShapes.Range(random, .035f, .075f));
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
            if (thick > 0f)
            {
                float front = Mathf.Min(p.y + .42f, Radius * 1.05f - p.magnitude);
                for (int i = 0; i < planes.Length; i++) front = Mathf.Min(front, heights[i] - Vector3.Dot(p, planes[i]));
                return front;
            }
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
        internal Vector4 Aim(Vector3 hit, bool onGem, float bite)
        {
            if (onGem || (hit - Gem).magnitude < GemRadius + bite)
            {
                hit = onGem ? BesideGem(hit) : Vector3.Lerp(hit, BesideGem(hit), .6f);
                bite = Mathf.Min(bite, Mathf.Max(.13f, GemRadius * .85f));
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
                        if (stone[i] > 0f && corner.y + y * Cell > .02f) count++;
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
                        if (stone[i] > 0f && corner.y + y * Cell < .02f)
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
