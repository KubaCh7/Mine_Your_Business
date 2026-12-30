using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // How an ore is put together: only ore, ore on a piece of the rock it was dug out of, or a rock with a vein of ore in it.
    internal enum OreLook { Old, InRock, Vein, Clean }

    // Ores cut out of solid blocks with flat planes, like broken stone and real crystals.
    internal static partial class OreShapes
    {
        internal const OreLook Look = OreLook.InRock;   // of every ore in the game
        private static readonly Color RockColor = new(.40f, .34f, .31f);
        internal const int RockPart = 3;   // submesh with the colour of the rock

        // A block with flat sides: the space behind all of its planes.
        private sealed class Block
        {
            public readonly List<(Vector3 way, float far, int part)> Sides = new();

            public Block Side(Vector3 way, float far, int part)
            {
                Sides.Add((way.normalized, far, part));
                return this;
            }

            public void Cut(Draft draft, Vector3 place, Quaternion turn, Vector3 size)
            {
                Vector3 At(Vector3 p) => place + turn * Vector3.Scale(p, size);
                var ring = new List<Vector3>();
                var next = new List<Vector3>();
                var center = At(Middle());
                for (int i = 0; i < Sides.Count; i++)
                {
                    // A huge square on the plane, cut by all the other planes.
                    var way = Sides[i].way;
                    var x = Vector3.Cross(way, Mathf.Abs(way.y) < .9f ? Vector3.up : Vector3.right).normalized * 9f;
                    var y = Vector3.Cross(way, x);
                    var foot = way * Sides[i].far;
                    ring.Clear();
                    ring.Add(foot + x + y);
                    ring.Add(foot + x - y);
                    ring.Add(foot - x - y);
                    ring.Add(foot - x + y);
                    for (int k = 0; k < Sides.Count && ring.Count > 2; k++)
                    {
                        if (k == i) continue;
                        next.Clear();
                        for (int j = 0; j < ring.Count; j++)
                        {
                            Vector3 a = ring[j], b = ring[(j + 1) % ring.Count];
                            float over = Vector3.Dot(a, Sides[k].way) - Sides[k].far, after = Vector3.Dot(b, Sides[k].way) - Sides[k].far;
                            if (over <= 0f) next.Add(a);
                            if (over > 0f != after > 0f) next.Add(Vector3.Lerp(a, b, over / (over - after)));
                        }
                        (ring, next) = (next, ring);
                    }
                    for (int j = 2; j < ring.Count; j++)
                        if (Vector3.Cross(ring[j - 1] - ring[0], ring[j] - ring[0]).sqrMagnitude > 1e-9f)
                            draft.Out(At(ring[0]), At(ring[j - 1]), At(ring[j]), center, Sides[i].part);
                }
            }

            // A point inside, good enough to tell the outside from the inside.
            private Vector3 Middle()
            {
                var p = Vector3.zero;
                for (int step = 0; step < 24; step++)
                    foreach (var side in Sides)
                    {
                        float over = Vector3.Dot(p, side.way) - side.far + .02f;
                        if (over > 0f) p -= side.way * over;
                    }
                return p;
            }
        }

        // Sides of a broken stone, about 1 m in radius. Few sides = angular, many = worn round.
        private static Block Stone(System.Random random, int sides, float low, float high, int part, float accent = 0f)
        {
            var block = new Block();
            float turn = Range(random, 0f, 6.28f);
            for (int i = 0; i < sides; i++)
            {
                float y = 1f - 2f * (i + .5f) / sides, a = turn + i * 2.39996f, r = Mathf.Sqrt(1f - y * y);
                var way = new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a)) + Direction(random) * .3f;
                block.Side(way, Range(random, low, high), random.NextDouble() < accent ? 1 : part);
            }
            return block;
        }

        // A crystal with six uneven sides and a crooked tip, standing on "foot".
        private static void Prism(Draft draft, System.Random random, Vector3 foot, Vector3 way, float length, float thick, int sides, float blunt, int part, int tip)
        {
            var block = new Block().Side(Vector3.down, 0f, part);
            float turn = Range(random, 0f, 6.28f);
            for (int i = 0; i < sides; i++)
            {
                float a = turn + (i + Range(random, -.12f, .12f)) * Mathf.PI * 2f / sides;
                var side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                block.Side(side, thick * Range(random, .78f, 1.08f), part);
                var slope = (side + Vector3.up * Range(random, .38f, .62f)).normalized;
                block.Side(slope, slope.y * length - thick * Range(random, 0f, blunt), i % 3 == 0 ? tip : part);
            }
            block.Cut(draft, foot, Quaternion.FromToRotation(Vector3.up, way), Vector3.one);
        }

        private static Vector3 Lean(float around, float tilt) =>
            new(Mathf.Cos(around) * Mathf.Sin(tilt), Mathf.Cos(tilt), Mathf.Sin(around) * Mathf.Sin(tilt));

        private static Draft Sketch(OreShape shape, int seed, float radius, OreLook look)
        {
            // A geode is a stone with crystals in it already.
            if (look == OreLook.Old || shape == OreShape.Geode) return Sketch(shape, seed, radius);
            var random = new System.Random(seed);
            var draft = new Draft();
            if (look == OreLook.Clean) Grow(draft, random, shape, 0f);
            else if (look == OreLook.InRock) InRock(draft, random, shape);
            else Vein(draft, random, shape);
            draft.Fit(radius);
            return draft;
        }

        // Ore standing on the piece of rock that came off with it.
        private static void InRock(Draft draft, System.Random random, OreShape shape)
        {
            var size = new Vector3(Range(random, .82f, .95f), .46f, Range(random, .7f, .86f));
            var turn = Quaternion.Euler(Range(random, -8f, 8f), Range(random, 0f, 360f), Range(random, -8f, 8f));
            Stone(random, 15, .72f, 1f, RockPart).Cut(draft, Vector3.down * .42f, turn, size);
            Grow(draft, random, shape, 1f);
            // Splinters of rock that still hold on to the ore, and crumbs of ore in the rock.
            float first = Range(random, 0f, 6.28f);
            for (int i = 0; i < 3; i++)
            {
                float a = first + i * 2.1f + Range(random, -.3f, .3f);
                Stone(random, 9, .6f, 1f, RockPart).Cut(draft, new Vector3(Mathf.Cos(a) * .62f, -.02f, Mathf.Sin(a) * .56f),
                    Quaternion.Euler(Range(random, 0f, 360f), Range(random, 0f, 360f), 0f), Vector3.one * Range(random, .2f, .3f));
            }
            for (int i = 0; i < 6; i++)
            {
                float a = first + 1f + i * 1.05f;
                Stone(random, 8, .6f, 1f, i % 2).Cut(draft, turn * Vector3.Scale(new Vector3(Mathf.Cos(a), Range(random, -.35f, .3f), Mathf.Sin(a)) * .82f, size) + Vector3.down * .42f,
                    Quaternion.Euler(Range(random, 0f, 360f), Range(random, 0f, 360f), 0f), Vector3.one * Range(random, .09f, .17f));
            }
        }

        // A broken rock with one or two seams of ore through it. The ore is harder, so it stands out a bit.
        private static void Vein(Draft draft, System.Random random, OreShape shape)
        {
            var body = Stone(random, 16, .74f, .98f, 0);
            var way = Lean(Range(random, 0f, 6.28f), Range(random, .35f, .8f));
            bool two = (int)shape % 2 == 0;
            float[] at = two ? new[] { -1.2f, -.42f, -.08f, .22f, .56f, 1.2f } : new[] { -1.2f, -.3f, .32f, 1.2f };
            var turn = Quaternion.identity;
            for (int i = 0; i + 1 < at.Length; i++)
            {
                bool ore = i % 2 == 1;
                var layer = new Block();
                float grow = ore ? 1.07f : Range(random, .9f, .97f);
                foreach (var side in body.Sides)
                    layer.Side(side.way, side.far * grow, ore ? random.NextDouble() < .22 ? 1 : 0 : RockPart);
                var bent = (way + Direction(random) * .05f).normalized;
                layer.Side(way, at[i + 1] + (ore ? .03f : 0f), ore ? 0 : RockPart).Side(-way, -at[i] + (ore ? .03f : 0f), ore ? 0 : RockPart);
                layer.Cut(draft, Vector3.zero, turn, new Vector3(1f, .86f, .94f));
                if (!ore) continue;
                // Knobs or crystals along the seam.
                var x = Vector3.Cross(way, Vector3.right).normalized;
                var y = Vector3.Cross(way, x);
                float first = Range(random, 0f, 6.28f), middle = (at[i] + at[i + 1]) * .5f;
                bool crystal = shape is OreShape.Cluster or OreShape.Cut or OreShape.Shard or OreShape.Needles or OreShape.Star;
                for (int k = 0; k < 6; k++)
                {
                    float a = first + k * 1.05f + Range(random, -.25f, .25f);
                    var side = x * Mathf.Cos(a) + y * Mathf.Sin(a);
                    if (crystal)
                        Prism(draft, random, way * middle + side * .62f, (side + bent * Range(random, -.5f, .5f)).normalized, Range(random, .36f, .56f), Range(random, .09f, .15f), 6, .5f, k % 2, 1);
                    else
                        Stone(random, shape == OreShape.Cubes ? 8 : 12, .7f, 1f, k % 3 == 0 ? 1 : 0).Cut(draft, way * middle + side * .8f,
                            Quaternion.Euler(Range(random, 0f, 360f), a * 57f, 0f), Vector3.one * Range(random, .14f, .24f));
                }
            }
        }

        // The ore itself. rock = 1: it grows out of a stone under it, 0: it lies there alone.
        private static void Grow(Draft draft, System.Random random, OreShape shape, float rock)
        {
            float a0 = Range(random, 0f, 6.28f);
            var root = Vector3.down * (rock > 0f ? .2f : .55f);
            switch (shape)
            {
                case OreShape.Lump:
                    Chunks(draft, random, 5, 11, .62f, 1f, rock, 1f);
                    break;
                case OreShape.Nugget:
                    Chunks(draft, random, 4, 24, .84f, 1f, rock, .85f);
                    break;
                case OreShape.Slab:
                    // Layers broken off one over another.
                    for (int i = 0; i < 4; i++)
                    {
                        float wide = (1f - i * .17f) * (rock > 0f ? .8f : 1f);
                        var block = Stone(random, 11, .7f, 1f, i == 2 ? 1 : 0).Side(Vector3.up, .13f, i == 2 ? 1 : 0).Side(Vector3.down, .13f, 0);
                        block.Cut(draft, new Vector3(Mathf.Cos(a0 + i) * .13f, root.y + .24f + i * .23f - (rock > 0f ? .1f : .05f), Mathf.Sin(a0 + i) * .13f),
                            Quaternion.Euler(Range(random, -7f, 7f), Range(random, 0f, 360f), Range(random, -7f, 7f)), new Vector3(wide, 1f, wide * .85f));
                    }
                    break;
                case OreShape.Cubes:
                    var turn = Quaternion.Euler(Range(random, -16f, 16f), Range(random, 0f, 90f), Range(random, -16f, 16f));
                    for (int i = 0; i < 7; i++)
                    {
                        float half = i == 0 ? .5f : Range(random, .22f, .38f);
                        // On one of the faces of the big one, off its middle.
                        var spot = Vector3.zero;
                        if (i > 0)
                        {
                            for (int k = 0; k < 3; k++) spot[k] = Range(random, -.4f, .4f);
                            spot[(i + 1) % 3] = i > 3 && i % 3 != 0 ? -.55f : .55f;
                        }
                        Box(i % 3 == 2 ? 1 : 0).Cut(draft, Vector3.up * (rock > 0f ? .15f : 0f) + turn * spot,
                            turn * Quaternion.Euler(0f, Range(random, -6f, 6f), 0f), Vector3.one * half);
                    }
                    break;
                case OreShape.Plates:
                    for (int i = 0; i < 8; i++)
                    {
                        var way = Lean(a0 + i * 2.39996f, i == 0 ? .25f : Range(random, .5f, 1.3f));
                        var block = new Block().Side(Vector3.up, .07f, i % 3 == 0 ? 1 : 0).Side(Vector3.down, .07f, 0);
                        for (int k = 0; k < 7; k++) block.Side(Lean(k * .9f + Range(random, -.15f, .15f), 1.35f), Range(random, .74f, 1f), k % 2);
                        block.Cut(draft, new Vector3(Mathf.Cos(a0 + i * 2.4f), .3f, Mathf.Sin(a0 + i * 2.4f)) * (i == 0 ? 0f : .22f) + Vector3.up * (rock * .12f),
                            Quaternion.FromToRotation(Vector3.up, way), new Vector3(1f, 1f, 1f) * (i == 0 ? .85f : Range(random, .5f, .74f)));
                    }
                    break;
                case OreShape.Grapes:
                    for (int i = 0; i < 13; i++)
                    {
                        float y = Mathf.Lerp(-.3f, .96f, (i + .5f) / 13f), r = Mathf.Sqrt(1f - y * y), a = a0 + i * 2.39996f;
                        Stone(random, 26, .92f, 1f, i % 5 == 4 ? 1 : 0).Cut(draft, new Vector3(r * Mathf.Cos(a), y * .7f + rock * .1f, r * Mathf.Sin(a)) * .6f,
                            Quaternion.identity, Vector3.one * Range(random, .24f, .4f));
                    }
                    Stone(random, 14, .8f, 1f, 1).Cut(draft, Vector3.zero, Quaternion.identity, Vector3.one * .56f);
                    break;
                case OreShape.Star:
                    Sphere();
                    var spin = Quaternion.Euler(Range(random, 0f, 360f), Range(random, 0f, 360f), 0f);
                    for (int i = 0; i < 12; i++)
                        Prism(draft, random, Vector3.up * (rock * .15f), spin * corners[i], Range(random, .7f, 1f), Range(random, .15f, .21f), 5, .3f, i % 3 == 0 ? 1 : 0, 1);
                    break;
                case OreShape.Needles:
                    for (int i = 0; i < 16; i++)
                        Prism(draft, random, root, Lean(a0 + i * 2.39996f, .95f * Mathf.Sqrt(i / 16f) * Range(random, .85f, 1.1f)),
                            Range(random, .95f, 1.5f), Range(random, .06f, .11f), 5, .4f, i % 3 == 0 ? 1 : 0, 1);
                    break;
                case OreShape.Cut: Crystals(draft, random, root, 6, .29f, .85f, a0); break;
                case OreShape.Shard: Crystals(draft, random, root, 4, .23f, .5f, a0); break;
                default: Crystals(draft, random, root, 9, .2f, .95f, a0); break;
            }
        }

        // Broken pieces of ore grown together, a big one and smaller ones round it.
        private static void Chunks(Draft draft, System.Random random, int count, int sides, float low, float high, float rock, float flat)
        {
            float a0 = Range(random, 0f, 6.28f);
            for (int i = 0; i < count; i++)
            {
                float a = a0 + (i + Range(random, -.2f, .2f)) * Mathf.PI * 2f / (count - 1), size = i == 0 ? .74f : Range(random, .38f, .54f);
                var spot = i == 0 ? Vector3.up * (rock * .16f) : new Vector3(Mathf.Cos(a) * .54f, Range(random, -.12f, .3f) * flat, Mathf.Sin(a) * .54f);
                Stone(random, sides, low, high, 0, .2f).Cut(draft, spot, Quaternion.Euler(Range(random, -20f, 20f), Range(random, 0f, 360f), 0f), new Vector3(1f, flat, 1f) * size);
            }
        }

        private static void Crystals(Draft draft, System.Random random, Vector3 root, int count, float thick, float lean, float a0)
        {
            for (int i = 0; i < count; i++)
            {
                float a = a0 + i * Mathf.PI * 2f / (count - 1) + Range(random, -.25f, .25f), tilt = i == 0 ? Range(random, .05f, .2f) : lean * Range(random, .55f, 1.1f);
                float length = i == 0 ? 1.5f : Range(random, .7f, 1.15f), wide = thick * (i == 0 ? 1.1f : Range(random, .6f, .95f));
                var way = Lean(a, tilt);
                Prism(draft, random, root + new Vector3(way.x, 0f, way.z) * (thick * .7f), way, length, wide, 6, .45f, i % 4 == 3 ? 1 : 0, 1);
            }
        }

        // A cube with worn edges, 1 m from the middle to a side.
        private static Block Box(int part)
        {
            var block = new Block();
            for (int i = 0; i < 6; i++)
            {
                var way = Vector3.zero;
                way[i % 3] = i < 3 ? 1f : -1f;
                block.Side(way, 1f, part);
                for (int k = -1; k <= 1; k += 2)
                {
                    if (i >= 3) break;
                    var edge = Vector3.zero;
                    edge[i] = 1f;
                    edge[(i + 1) % 3] = k;
                    block.Side(edge, 1.33f, 1).Side(-edge, 1.33f, 1);
                }
            }
            return block;
        }
    }
}
