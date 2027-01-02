using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Low poly meshes of ores and rocks, built from a seed, so nothing but the seed goes over the
    // network. Submeshes: 0 main colour, 1 accent, 2 fresh cracks left by damage,
    // 3 rock the ore is still stuck to.
    internal static partial class OreShapes
    {
        private static readonly Dictionary<int, Material[]> Cache = new();
        private static readonly float[] GlowByRarity = { 0f, .07f, .12f, .18f, .26f };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Cache.Clear();

        internal static Material[] Materials(int typeId, Material template)
        {
            if (Cache.TryGetValue(typeId, out var ready) && ready[0]) return ready;
            var type = OreCatalog.Main.Get(typeId);
            // The rarer, the stronger the ore glows by itself in a dark cave. Metals only shimmer.
            float glow = GlowByRarity[Mathf.Clamp((int)type.rarity, 0, GlowByRarity.Length - 1)] * Mathf.Lerp(1f, .3f, type.metallic * 2f);
            ready = Parts(template, type.main, type.accent, type.metallic, type.smoothness, glow);
            Cache[typeId] = ready;
            return ready;
        }

        private static Material[] Parts(Material template, Color main, Color accent, float metallic, float smoothness, float glow)
        {
            var parts = new[]
            {
                Paint(template, main, metallic, smoothness),
                Paint(template, accent, metallic, smoothness),
                Paint(template, Color.Lerp(main, Color.black, .62f), 0f, .08f),
                Paint(template, RockColor, 0f, .1f)
            };
            parts[0].SetFloat("_Glow", glow);
            parts[1].SetFloat("_Glow", glow);
            return parts;
        }

        internal static Material Paint(Material template, Color color, float metallic, float smoothness)
        {
            // The shader of the caves (Gem.shader): crystals flash, metal is worn, paper is matt. The template is only the way out without it.
            var gem = Resources.Load<Shader>("CaveTest/Gem");
            if (gem) CaveTest.Grain.Load();
            var material = gem ? new Material(gem) { enableInstancing = true } : new Material(template);
            material.SetColor("_BaseColor", color);
            // A mine has no reflections, so a full metal would look almost black instead of its colour.
            material.SetFloat("_Metallic", metallic * .4f);
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        private sealed class Draft
        {
            public readonly List<Vector3> Points = new();
            public readonly List<int> Parts = new();   // submesh of each triangle

            public void Add(Vector3 a, Vector3 b, Vector3 c, int part)
            {
                Points.Add(a);
                Points.Add(b);
                Points.Add(c);
                Parts.Add(part);
            }

            // Winds the triangle so that it faces away from "inside".
            public void Out(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, int part)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - inside) < 0f) Add(a, c, b, part);
                else Add(a, b, c, part);
            }

            // The same, facing "inside".
            public void In(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, int part)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - inside) > 0f) Add(a, c, b, part);
                else Add(a, b, c, part);
            }

            public void Fit(float radius)
            {
                float far = .001f;
                foreach (var p in Points) far = Mathf.Max(far, p.magnitude);
                for (int i = 0; i < Points.Count; i++) Points[i] *= radius / far;
            }

            // Slices corners off. Points beyond a random plane are pressed onto it.
            public void Chip(System.Random random, float damage, float radius)
            {
                int cuts = Mathf.CeilToInt(damage * 9f);
                for (int k = 0; k < cuts; k++)
                {
                    var normal = Direction(random);
                    float top = 0;
                    foreach (var p in Points) top = Mathf.Max(top, Vector3.Dot(p, normal));
                    float limit = top - radius * Range(random, .10f, .16f + .22f * damage);
                    for (int t = 0; t < Parts.Count; t++)
                    {
                        int inside = 0;
                        for (int j = 0; j < 3; j++)
                        {
                            float over = Vector3.Dot(Points[t * 3 + j], normal) - limit;
                            if (over <= 0f) continue;
                            Points[t * 3 + j] -= normal * over;
                            inside++;
                        }
                        if (inside >= 2) Parts[t] = 2;
                    }
                }
            }

            public Mesh Finish(string name, bool split)
            {
                var mesh = new Mesh { name = name };
                if (Points.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(Points);
                mesh.subMeshCount = split ? 4 : 1;
                for (int part = 0; part < mesh.subMeshCount; part++)
                {
                    var triangles = new List<int>();
                    for (int t = 0; t < Parts.Count; t++)
                        if (!split || Parts[t] == part)
                            for (int j = 0; j < 3; j++) triangles.Add(t * 3 + j);
                    mesh.SetTriangles(triangles, part);
                }
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        internal static Mesh Build(OreShape shape, int seed, float radius, float damage, OreLook look = Look)
        {
            var draft = Sketch(shape, seed, radius, look);
            if (damage > .001f) draft.Chip(new System.Random(seed ^ 0x5bd1e995), damage, radius);
            return draft.Finish("Ore " + shape, true);
        }

        // The small pieces round an ore in a wall as one mesh: a mesh of its own for each made a cave of a hundred ores
        // cost almost a thousand things to draw.
        internal sealed class Pieces
        {
            internal readonly Mesh Mesh;
            private readonly List<int> parts = new();   // submesh of each triangle
            private readonly List<int> owners = new();  // piece of each triangle

            internal Pieces(OreShape shape, List<(int seed, float radius, Vector3 at, Quaternion turn)> pieces)
            {
                var all = new Draft();
                for (int i = 0; i < pieces.Count; i++)
                {
                    var (seed, radius, at, turn) = pieces[i];
                    var one = Sketch(shape, seed, radius, Look);
                    foreach (var point in one.Points) all.Points.Add(at + turn * point);
                    all.Parts.AddRange(one.Parts);
                    for (int t = 0; t < one.Parts.Count; t++) owners.Add(i);
                }
                parts.AddRange(all.Parts);
                Mesh = all.Finish("Ore crumbs", true);
            }

            // Draws only the pieces that are still there.
            internal void Show(bool[] there)
            {
                for (int part = 0; part < Mesh.subMeshCount; part++)
                {
                    var triangles = new List<int>();
                    for (int t = 0; t < parts.Count; t++)
                        if (parts[t] == part && there[owners[t]])
                            for (int j = 0; j < 3; j++) triangles.Add(t * 3 + j);
                    Mesh.SetTriangles(triangles, part, false);
                }
            }
        }

        private static readonly Dictionary<(OreShape, int, int), Mesh> Hulls = new();

        // Simple convex shape for physics. It does not change with damage.
        internal static Mesh Hull(OreShape shape, int seed, float radius)
        {
            var key = (shape, seed, Mathf.RoundToInt(radius * 1000f));
            if (Hulls.TryGetValue(key, out var hull) && hull) return hull;
            if (Hulls.Count > 400) Hulls.Clear();
            hull = Sketch(shape, seed, radius, Look).Finish("Ore hull", false);
            Hulls[key] = hull;
            return hull;
        }

        // A rough stone for the shell and for rubble.
        internal static Mesh Rock(int seed, float radius)
        {
            var random = new System.Random(seed);
            var draft = new Draft();
            Ball(draft, random, new Vector3(1f, Range(random, .75f, .95f), Range(random, .8f, 1f)), .72f, 1.12f, 0f);
            draft.Fit(radius);
            return draft.Finish("Rock", false);
        }

        private static Draft Sketch(OreShape shape, int seed, float radius)
        {
            var random = new System.Random(seed);
            var draft = new Draft();
            switch (shape)
            {
                case OreShape.Lump: Heap(draft, random, 6, 1f, .16f); break;
                case OreShape.Nugget: Heap(draft, random, 4, .92f, .12f); break;
                case OreShape.Slab: Heap(draft, random, 5, .5f, .14f); break;
                case OreShape.Cut: Fan(draft, random, 5, 1.7f, .8f); break;
                case OreShape.Shard: Fan(draft, random, 3, 1.15f, .55f); break;
                case OreShape.Cubes: Cubes(draft, random, 7); break;
                case OreShape.Needles: Needles(draft, random, 13); break;
                case OreShape.Plates: Plates(draft, random, 7); break;
                case OreShape.Grapes: Grapes(draft, random, 12); break;
                case OreShape.Geode: Geode(draft, random, 8); break;
                case OreShape.Star: Star(draft, random); break;
                default: Fan(draft, random, 8, 1f, .95f); break;
            }
            draft.Fit(radius);
            return draft;
        }

        // ---------- shapes, about 1 m in radius before Fit ----------

        private static Vector3[] corners;
        private static int[] faces;

        // Icosahedron split once: 42 corners, 80 faces.
        private static void Sphere()
        {
            if (corners != null) return;
            float g = (1f + Mathf.Sqrt(5f)) / 2f;
            var points = new List<Vector3>
            {
                new(-1, g, 0), new(1, g, 0), new(-1, -g, 0), new(1, -g, 0), new(0, -1, g), new(0, 1, g),
                new(0, -1, -g), new(0, 1, -g), new(g, 0, -1), new(g, 0, 1), new(-g, 0, -1), new(-g, 0, 1)
            };
            for (int i = 0; i < points.Count; i++) points[i] = points[i].normalized;
            int[] basic =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
            };
            var middle = new Dictionary<(int, int), int>();
            int Half(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                if (middle.TryGetValue(key, out int index)) return index;
                points.Add(((points[a] + points[b]) / 2f).normalized);
                return middle[key] = points.Count - 1;
            }
            var list = new List<int>();
            for (int i = 0; i < basic.Length; i += 3)
            {
                int a = basic[i], b = basic[i + 1], c = basic[i + 2], ab = Half(a, b), bc = Half(b, c), ca = Half(c, a);
                list.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            faces = list.ToArray();
            corners = points.ToArray();
        }

        private static void Ball(Draft draft, System.Random random, Vector3 stretch, float low, float high, float accent)
        {
            Sphere();
            var points = new Vector3[corners.Length];
            for (int i = 0; i < points.Length; i++)
                points[i] = Vector3.Scale(corners[i], stretch) * Range(random, low, high);
            for (int i = 0; i < faces.Length; i += 3)
                draft.Out(points[faces[i]], points[faces[i + 1]], points[faces[i + 2]], Vector3.zero,
                    random.NextDouble() < accent ? 1 : 0);
        }

        // One of the nuggets or crystals of the team's models, see OreModels.
        private static void Piece(Draft draft, (float[] at, int[] of) model, Vector3 place, Quaternion turn, Vector3 size,
            System.Random random, float accent)
        {
            Vector3 At(int i) => place + turn * Vector3.Scale(new Vector3(model.at[i * 3], model.at[i * 3 + 1], model.at[i * 3 + 2]), size);
            var inside = Vector3.zero;
            for (int i = 0; i < model.at.Length / 3; i++) inside += At(i);
            inside /= model.at.Length / 3;
            for (int i = 0; i < model.of.Length; i += 3)
                draft.Out(At(model.of[i]), At(model.of[i + 1]), At(model.of[i + 2]), inside, random.NextDouble() < accent ? 1 : 0);
        }

        // Nuggets grown together: a big one in the middle and smaller ones half sunk in it.
        private static void Heap(Draft draft, System.Random random, int count, float flat, float accent)
        {
            var size = new Vector3(1f, flat, 1f);
            for (int i = 0; i < count; i++)
            {
                float a = (i + Range(random, -.25f, .25f)) * Mathf.PI * 2f / (count - 1);
                float r = i == 0 ? .78f : Range(random, .36f, .56f);
                var place = i == 0 ? Vector3.zero : new Vector3(Mathf.Cos(a) * .66f, Range(random, -.1f, .5f) * flat, Mathf.Sin(a) * .66f);
                Piece(draft, OreModels.NuggetOf(random.Next(OreModels.Nuggets)), place,
                    Quaternion.Euler(0f, Range(random, 0f, 360f), 0f), size * r, random, accent);
            }
        }

        // Crystals that grow out of one point: the longest upright, the others lean away from it.
        private static void Fan(Draft draft, System.Random random, int count, float thick, float lean)
        {
            var root = Vector3.down * .55f;
            for (int i = 0; i < count; i++)
            {
                float a = (i + Range(random, -.25f, .25f)) * Mathf.PI * 2f / (count - 1);
                float tilt = i == 0 ? Range(random, 0f, .12f) : lean * Range(random, .6f, 1.1f);
                float length = i == 0 ? 1.5f : Range(random, .8f, 1.2f);
                var way = new Vector3(Mathf.Cos(a) * Mathf.Sin(tilt), Mathf.Cos(tilt), Mathf.Sin(a) * Mathf.Sin(tilt));
                Piece(draft, OreModels.CrystalOf(random.Next(OreModels.Crystals)), root - way * .08f,
                    Quaternion.FromToRotation(Vector3.up, way) * Quaternion.Euler(0f, Range(random, 0f, 360f), 0f),
                    new Vector3(thick, 1f, thick) * length, random, .3f);
            }
        }

        // A pillar from a to b with flat sides. The end can be wider or narrower than the start, 0 = a tip.
        private static void Pillar(Draft draft, Vector3 a, Vector3 b, float start, float end, int sides, float turn, int part, int caps)
        {
            var way = (b - a).normalized;
            var x = Vector3.Cross(way, Mathf.Abs(way.y) < .9f ? Vector3.up : Vector3.right).normalized;
            var y = Vector3.Cross(way, x);
            var middle = (a + b) * .5f;
            Vector3 At(Vector3 end, float r, int i)
            {
                float angle = turn + i * Mathf.PI * 2f / sides;
                return end + (x * Mathf.Cos(angle) + y * Mathf.Sin(angle)) * r;
            }
            for (int i = 0; i < sides; i++)
            {
                Vector3 a0 = At(a, start, i), a1 = At(a, start, i + 1), b0 = At(b, end, i), b1 = At(b, end, i + 1);
                draft.Out(a0, a1, b0, middle, part);
                if (end > 0f)
                {
                    draft.Out(a1, b1, b0, middle, part);
                    draft.Out(b, b0, b1, middle, caps);
                }
                draft.Out(a, a0, a1, middle, caps);
            }
        }

        // Cubes grown into each other, all turned nearly the same way, like pyrite or salt.
        private static void Cubes(Draft draft, System.Random random, int count)
        {
            var turn = Quaternion.Euler(Range(random, -14f, 14f), Range(random, 0f, 90f), Range(random, -14f, 14f));
            for (int i = 0; i < count; i++)
            {
                float half = i == 0 ? .56f : Range(random, .22f, .4f);
                var place = Vector3.zero;
                if (i > 0)
                {
                    // On one of the faces of the big one, off its middle.
                    float side = random.Next(2) * 2 - 1, u = Range(random, -.45f, .45f), v = Range(random, -.45f, .45f);
                    place = (i % 3) switch { 0 => new Vector3(side * .55f, u, v), 1 => new Vector3(u, Mathf.Abs(side) * .55f, v), _ => new Vector3(u, v, side * .55f) };
                }
                var own = turn * Quaternion.Euler(0f, i == 0 ? 0f : Range(random, -9f, 9f), 0f);
                for (int face = 0; face < 6; face++)
                {
                    // Two triangles for each side of the box.
                    var way = Vector3.zero;
                    way[face % 3] = face < 3 ? 1f : -1f;
                    var u = Vector3.zero;
                    u[(face + 1) % 3] = 1f;
                    var v = Vector3.zero;
                    v[(face + 2) % 3] = 1f;
                    Vector3 At(float x, float y) => turn * place + own * ((way + u * x + v * y) * half);
                    int part = i % 3 == 2 ? 1 : 0;
                    draft.Out(At(-1f, -1f), At(1f, -1f), At(1f, 1f), turn * place, part);
                    draft.Out(At(-1f, -1f), At(1f, 1f), At(-1f, 1f), turn * place, part);
                }
            }
        }

        // A tuft of thin needles.
        private static void Needles(Draft draft, System.Random random, int count)
        {
            var root = Vector3.down * .6f;
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.39996f + Range(random, -.3f, .3f), tilt = .95f * Mathf.Sqrt(i / (float)count) * Range(random, .85f, 1.1f);
                var way = new Vector3(Mathf.Cos(a) * Mathf.Sin(tilt), Mathf.Cos(tilt), Mathf.Sin(a) * Mathf.Sin(tilt));
                float length = Range(random, 1.05f, 1.6f), thick = Range(random, .075f, .13f);
                var neck = root + way * (length * .82f);
                int part = random.NextDouble() < .3 ? 1 : 0;
                Pillar(draft, root + way * .05f, neck, thick, thick * .9f, 4, a, part, part);
                Pillar(draft, neck, root + way * length, thick * .9f, 0f, 4, a, 1, 1);
            }
        }

        // Thin discs that cut through each other, like a desert rose.
        private static void Plates(Draft draft, System.Random random, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.39996f, lean = Range(random, .35f, 1.35f), wide = i == 0 ? .95f : Range(random, .55f, .85f);
                var way = new Vector3(Mathf.Cos(a) * Mathf.Sin(lean), Mathf.Cos(lean), Mathf.Sin(a) * Mathf.Sin(lean));
                var middle = i == 0 ? Vector3.zero : new Vector3(Mathf.Cos(a + 1f), Range(random, -.3f, .6f), Mathf.Sin(a + 1f)) * .28f;
                Pillar(draft, middle - way * .075f, middle + way * .075f, wide * .92f, wide, 6, Range(random, 0f, 1f), 0, i % 3 == 0 ? 1 : 0);
            }
        }

        // A bunch of round beads.
        private static void Grapes(Draft draft, System.Random random, int count)
        {
            for (int i = 0; i < count; i++)
            {
                // Spread evenly over a flat dome, the last ones on its top.
                float y = Mathf.Lerp(-.25f, .95f, (i + .5f) / count), a = i * 2.39996f + Range(random, -.2f, .2f), r = Mathf.Sqrt(1f - y * y);
                var place = new Vector3(r * Mathf.Cos(a), y * .75f, r * Mathf.Sin(a)) * .62f;
                Piece(draft, OreModels.NuggetOf(random.Next(OreModels.Nuggets)), place, Quaternion.Euler(Range(random, 0f, 360f), Range(random, 0f, 360f), 0f),
                    Vector3.one * Range(random, .3f, .46f), random, .1f);
            }
        }

        // Half of a hollow stone with crystals inside. The rind has the second colour, the hollow side is up.
        private static void Geode(Draft draft, System.Random random, int crystals)
        {
            const int Sides = 9, Rings = 3;
            var rough = new float[Sides * (Rings + 1)];
            for (int i = 0; i < rough.Length; i++) rough[i] = Range(random, .9f, 1.06f);
            Vector3 Wall(int ring, int side, float r)
            {
                float down = ring * Mathf.PI * .5f / Rings - .12f, a = (side % Sides) * Mathf.PI * 2f / Sides;
                return new Vector3(Mathf.Cos(down) * Mathf.Cos(a), -Mathf.Sin(down) * .85f, Mathf.Cos(down) * Mathf.Sin(a)) * (r * rough[ring * Sides + side % Sides]);
            }
            var above = Vector3.up * 9f;
            for (int side = 0; side < Sides; side++)
            {
                for (int ring = 0; ring < Rings; ring++)
                    foreach (float r in new[] { 1f, .8f })
                    {
                        Vector3 a = Wall(ring, side, r), b = Wall(ring, side + 1, r), c = Wall(ring + 1, side, r), d = Wall(ring + 1, side + 1, r);
                        // The inner side looks to the middle.
                        if (r == 1f)
                        {
                            draft.Out(a, b, c, Vector3.zero, 1);
                            draft.Out(b, d, c, Vector3.zero, 1);
                        }
                        else
                        {
                            draft.In(a, b, c, Vector3.zero, 0);
                            draft.In(b, d, c, Vector3.zero, 0);
                        }
                    }
                draft.In(Wall(0, side, 1f), Wall(0, side + 1, 1f), Wall(0, side, .8f), above, 1);
                draft.In(Wall(0, side + 1, 1f), Wall(0, side + 1, .8f), Wall(0, side, .8f), above, 1);
            }
            for (int i = 0; i < crystals; i++)
            {
                float a = i * 2.39996f, far = .6f * Mathf.Sqrt(i / (float)crystals);
                var foot = new Vector3(Mathf.Cos(a) * far, -.62f + far * far * .7f, Mathf.Sin(a) * far);
                var way = (Vector3.up * .75f - new Vector3(foot.x, 0f, foot.z) * .8f).normalized;
                float length = Range(random, .5f, .8f), thick = Range(random, .13f, .2f);
                Pillar(draft, foot, foot + way * (length * .6f), thick, thick, 5, a, 0, 0);
                Pillar(draft, foot + way * (length * .6f), foot + way * length, thick, 0f, 5, a, 0, 0);
            }
        }

        // Spikes to all sides.
        private static void Star(Draft draft, System.Random random)
        {
            Sphere();
            var turn = Quaternion.Euler(Range(random, 0f, 360f), Range(random, 0f, 360f), 0f);
            for (int i = 0; i < 12; i++)
            {
                var way = turn * corners[i];
                float length = Range(random, .72f, 1f), thick = Range(random, .17f, .24f);
                Pillar(draft, way * .05f, way * (length * .45f), thick * .6f, thick, 4, i, i % 3 == 0 ? 1 : 0, 0);
                Pillar(draft, way * (length * .45f), way * length, thick, 0f, 4, i, i % 3 == 0 ? 1 : 0, 0);
            }
        }

        internal static float Range(System.Random random, float min, float max) =>
            min + (max - min) * (float)random.NextDouble();

        internal static Vector3 Direction(System.Random random)
        {
            float y = Range(random, -1f, 1f), a = Range(random, 0f, Mathf.PI * 2f), r = Mathf.Sqrt(1f - y * y);
            return new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a));
        }
    }
}
