using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Low poly meshes of ores and rocks, built from a seed, so nothing but the seed goes over the
    // network. Submeshes: 0 main colour, 1 accent, 2 fresh cracks left by damage.
    internal static class OreShapes
    {
        private static readonly Dictionary<int, Material[]> Cache = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Cache.Clear();

        internal static Material[] Materials(int typeId, Material template)
        {
            if (Cache.TryGetValue(typeId, out var ready) && ready[0]) return ready;
            var type = OreCatalog.Main.Get(typeId);
            ready = new[]
            {
                Paint(template, type.main, type.metallic, type.smoothness),
                Paint(template, type.accent, type.metallic, type.smoothness),
                Paint(template, Color.Lerp(type.main, Color.black, .62f), 0f, .08f)
            };
            Cache[typeId] = ready;
            return ready;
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
                mesh.SetVertices(Points);
                mesh.subMeshCount = split ? 3 : 1;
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

        internal static Mesh Build(OreShape shape, int seed, float radius, float damage)
        {
            var draft = Sketch(shape, seed, radius);
            if (damage > .001f) draft.Chip(new System.Random(seed ^ 0x5bd1e995), damage, radius);
            return draft.Finish("Ore " + shape, true);
        }

        private static readonly Dictionary<(OreShape, int, int), Mesh> Hulls = new();

        // Simple convex shape for physics. It does not change with damage.
        internal static Mesh Hull(OreShape shape, int seed, float radius)
        {
            var key = (shape, seed, Mathf.RoundToInt(radius * 1000f));
            if (Hulls.TryGetValue(key, out var hull) && hull) return hull;
            if (Hulls.Count > 400) Hulls.Clear();
            hull = Sketch(shape, seed, radius).Finish("Ore hull", false);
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
                case OreShape.Lump: Ball(draft, random, new Vector3(1f, .88f, .94f), .76f, 1.1f, .26f); break;
                case OreShape.Nugget: Ball(draft, random, new Vector3(1.05f, .74f, .88f), .86f, 1.08f, .18f); break;
                case OreShape.Slab: Slab(draft, random); break;
                case OreShape.Cut: Cut(draft); break;
                case OreShape.Shard: Crystal(draft, Vector3.down * .9f, Vector3.up * .95f, .42f, 6, random); break;
                default: Cluster(draft, random); break;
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

        private static void Slab(Draft draft, System.Random random)
        {
            Sphere();
            var points = new Vector3[corners.Length];
            for (int i = 0; i < points.Length; i++)
            {
                // Push the sphere out towards a flat box.
                var p = corners[i];
                float side = Mathf.Max(Mathf.Abs(p.x), Mathf.Max(Mathf.Abs(p.y), Mathf.Abs(p.z)));
                p = Vector3.Lerp(p, p / side, .72f) * Range(random, .93f, 1.04f);
                points[i] = Vector3.Scale(p, new Vector3(1f, .5f, .74f));
            }
            for (int i = 0; i < faces.Length; i += 3)
                draft.Out(points[faces[i]], points[faces[i + 1]], points[faces[i + 2]], Vector3.zero,
                    random.NextDouble() < .16 ? 1 : 0);
        }

        // Brilliant cut: flat table, crown, girdle and a pointed base.
        private static void Cut(Draft draft)
        {
            const int n = 8;
            Vector3 Ring(float radius, float y, float turn, int i)
            {
                float a = (i + turn) * Mathf.PI * 2f / n;
                return new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius);
            }
            Vector3 top = Vector3.up * .48f, tip = Vector3.down * .82f;
            for (int i = 0; i < n; i++)
            {
                Vector3 t0 = Ring(.56f, .48f, .5f, i), t1 = Ring(.56f, .48f, .5f, i + 1);
                Vector3 g0 = Ring(1f, .10f, 0, i), g1 = Ring(1f, .10f, 0, i + 1), g2 = Ring(1f, .10f, 0, i + 2);
                Vector3 b0 = Ring(.96f, -.04f, 0, i), b1 = Ring(.96f, -.04f, 0, i + 1);
                draft.Out(top, t0, t1, Vector3.zero, 1);
                draft.Out(t0, g0, g1, Vector3.zero, i % 2);
                draft.Out(t0, t1, g1, Vector3.zero, 0);
                draft.Out(g0, g1, b0, Vector3.zero, 0);
                draft.Out(g1, b0, b1, Vector3.zero, 0);
                draft.Out(b0, b1, tip, Vector3.zero, i % 2);
            }
        }

        private static void Crystal(Draft draft, Vector3 from, Vector3 to, float radius, int sides, System.Random random)
        {
            var axis = (to - from).normalized;
            var side = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right).normalized;
            var other = Vector3.Cross(axis, side);
            float length = (to - from).magnitude;
            Vector3 low = from + axis * length * .2f, high = from + axis * length * .74f;
            var rim = new float[sides];
            for (int i = 0; i < sides; i++) rim[i] = radius * Range(random, .86f, 1.08f);
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                float a = i * Mathf.PI * 2f / sides, b = j * Mathf.PI * 2f / sides;
                var p = (side * Mathf.Cos(a) + other * Mathf.Sin(a)) * rim[i];
                var q = (side * Mathf.Cos(b) + other * Mathf.Sin(b)) * rim[j];
                var inside = (low + high) / 2f;
                int part = i % 3 == 0 ? 1 : 0;
                draft.Out(from, low + p * .9f, low + q * .9f, inside, 0);
                draft.Out(low + p * .9f, low + q * .9f, high + p, inside, part);
                draft.Out(low + q * .9f, high + p, high + q, inside, part);
                draft.Out(high + p, high + q, to, inside, 1 - part);
            }
        }

        private static void Cluster(Draft draft, System.Random random)
        {
            Crystal(draft, Vector3.down * .5f, Vector3.up, .34f, 6, random);
            for (int i = 0; i < 5; i++)
            {
                float a = (i + Range(random, -.2f, .2f)) * Mathf.PI * 2f / 5f;
                var lean = new Vector3(Mathf.Cos(a), Range(random, .35f, .95f), Mathf.Sin(a)).normalized;
                Crystal(draft, Vector3.down * .42f - lean * .12f, Vector3.down * .3f + lean * Range(random, .72f, 1f),
                    Range(random, .19f, .27f), 5, random);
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
