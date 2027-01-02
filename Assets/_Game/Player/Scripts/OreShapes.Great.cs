using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The models of the big crystal two people carry, all of the same size, so that the hands and the dragging fit every one.
    // The seed of the ore says which one it is: seed 1 is the first, 2 the second and so on, round and round.
    internal static partial class OreShapes
    {
        internal const int GreatModels = 15;
        // Metres round the middle of the body. The floor is that far below it, see HeavyCrystal.InHands.
        private const float GreatFloor = .51f, GreatTop = .58f, GreatWide = .66f, GreatDeep = .5f;
        private static readonly Mesh[] Great = new Mesh[GreatModels], GreatHulls = new Mesh[GreatModels];

        private const float GreatGlow = .75f;   // it has to be seen from far away
        private static float greatScale;

        internal static int GreatModel(int seed) => ((seed - 1) % GreatModels + GreatModels) % GreatModels;

        // Main colour and the paler one of the tips and edges. Seeds 1 to 15 are red, 16 to 30 orange and so on.
        private static readonly (Color main, Color accent)[] GreatPalette =
        {
            (Rgb(0xFF3A5A), Rgb(0xFF86A0)),   // red
            (Rgb(0xFF7A1F), Rgb(0xFFC070)),   // orange
            (Rgb(0xFFD21F), Rgb(0xFFF09A)),   // yellow
            (Rgb(0x2FE05A), Rgb(0xA6FFB0)),   // green
            (Rgb(0x1FE0D8), Rgb(0xA8FFF6)),   // turquoise
            (Rgb(0x2F6BFF), Rgb(0x8FB8FF)),   // blue
            (Rgb(0x7434FF), Rgb(0xC0A0FF)),   // violet
            (Rgb(0xFF55B0), Rgb(0xFFB8DC))    // pink
        };

        internal static int GreatColours => GreatPalette.Length;
        internal static int GreatSeed(int model, int colour) => 1 + model + colour * GreatModels;
        internal static int GreatColour(int seed) => Mathf.Max(0, seed - 1) / GreatModels % GreatColours;
        internal static Color GreatShine(int seed) => GreatPalette[GreatColour(seed)].main;

        private static Color Rgb(int hex) => new((hex >> 16 & 255) / 255f, (hex >> 8 & 255) / 255f, (hex & 255) / 255f);

        // The same parts as of an ore (Materials), shared by all crystals of one colour.
        internal static Material[] GreatMaterials(int seed, Material template)
        {
            int colour = GreatColour(seed);
            // Ores have keys from 1 up.
            if (Cache.TryGetValue(-1 - colour, out var ready) && ready[0]) return ready;
            var type = OreCatalog.Main.Get(OreCatalog.Main.HeavyTypeId);
            var (main, accent) = GreatPalette[colour];
            ready = Parts(template, main, accent, type.metallic, type.smoothness, GreatGlow);
            Cache[-1 - colour] = ready;
            return ready;
        }

        // scale = size of the object it is shown on. Both meshes are shared, never change or destroy them.
        internal static (Mesh look, Mesh hull) BuildGreat(int seed, float scale)
        {
            int i = GreatModel(seed);
            if (greatScale != scale)
            {
                System.Array.Clear(Great, 0, GreatModels);
                greatScale = scale;
            }
            if (!Great[i] || !GreatHulls[i])
            {
                var draft = GreatSketch(i);
                for (int k = 0; k < draft.Points.Count; k++) draft.Points[k] /= scale;
                Great[i] = draft.Finish("Big crystal " + (i + 1), true);
                GreatHulls[i] = draft.Finish("Big crystal hull " + (i + 1), false);
            }
            return (Great[i], GreatHulls[i]);
        }

        private static Draft GreatSketch(int model)
        {
            var random = new System.Random(7001 + model * 131);
            var draft = new Draft();
            switch (model)
            {
                case 0: Crown(draft, random); break;
                case 1: Tower(draft, random); break;
                case 2: FallenPillar(draft, random); break;
                case 3: HeartStone(draft, random); break;
                case 4: OpenShell(draft, random); break;
                case 5: CutGem(draft, random); break;
                case 6: BigCubes(draft, random); break;
                case 7: Peacock(draft, random); break;
                case 8: SplitRock(draft, random); break;
                case 9: Urchin(draft, random); break;
                case 10: Crossed(draft, random); break;
                case 11: Organ(draft, random); break;
                case 12: Gate(draft, random); break;
                case 13: Rose(draft, random); break;
                default: Claw(draft, random); break;
            }
            Seat(draft);
            return draft;
        }

        // Fills the room of the big crystal and stands on its floor.
        private static void Seat(Draft draft)
        {
            // Flat underneath, whatever the crystals do in the rock.
            for (int i = 0; i < draft.Points.Count; i++)
                if (draft.Points[i].y < 0f) draft.Points[i] = new Vector3(draft.Points[i].x, 0f, draft.Points[i].z);
            Vector3 low = draft.Points[0], high = low;
            foreach (var p in draft.Points)
                for (int k = 0; k < 3; k++)
                {
                    low[k] = Mathf.Min(low[k], p[k]);
                    high[k] = Mathf.Max(high[k], p[k]);
                }
            var size = high - low;
            float grow = Mathf.Min(2f * GreatWide / size.x, Mathf.Min((GreatFloor + GreatTop) / size.y, 2f * GreatDeep / size.z));
            var foot = new Vector3((low.x + high.x) * .5f, low.y, (low.z + high.z) * .5f);
            for (int i = 0; i < draft.Points.Count; i++) draft.Points[i] = (draft.Points[i] - foot) * grow + Vector3.down * GreatFloor;
        }

        // ---------- the stones it has to be dug out of ----------

        // Metres from the middle of the body. They leave the upper half of the crystal free.
        internal static Vector3 CrustAt(int stone, int count)
        {
            bool upper = stone % 3 == 2;
            float a = stone * Mathf.PI * 2f / count + .3f;
            return new Vector3(Mathf.Cos(a) * (upper ? .58f : .7f), upper ? -.27f : -.42f, Mathf.Sin(a) * (upper ? .46f : .58f));
        }

        // "there" has one bit for each stone that is left.
        internal static Mesh BuildCrust(int seed, int there, int count, float scale, bool split)
        {
            var draft = new Draft();
            for (int i = 0; i < count; i++)
            {
                var random = new System.Random(seed * 397 + i * 7919);
                if ((there & 1 << i) == 0) continue;
                float size = Range(random, .21f, .28f);
                Stone(random, 11, .8f, 1f, RockPart).Cut(draft, CrustAt(i, count), Quaternion.Euler(Range(random, -20f, 20f), Range(random, 0f, 360f), 0f),
                    new Vector3(size, size * .9f, size));
            }
            for (int i = 0; i < draft.Points.Count; i++) draft.Points[i] /= scale;
            return draft.Finish("Crystal crust", split);
        }

        // ---------- parts, the floor is at 0 ----------

        // The flat piece of rock it stands on, with a few loose lumps round it.
        private static void Ground(Draft draft, System.Random random, float wide, float high, float deep, int lumps)
        {
            Stone(random, 17, .8f, 1f, RockPart).Side(Vector3.down, .55f, RockPart)
                .Cut(draft, Vector3.up * (high * .55f), Quaternion.identity, new Vector3(wide, high, deep));
            float first = Range(random, 0f, 6.28f);
            for (int i = 0; i < lumps; i++)
            {
                float a = first + i * 6.28f / lumps + Range(random, -.3f, .3f), r = Range(random, .13f, .21f);
                Stone(random, 10, .7f, 1f, RockPart).Cut(draft, new Vector3(Mathf.Cos(a) * wide * .8f, r * .75f, Mathf.Sin(a) * deep * .8f),
                    Quaternion.Euler(0f, Range(random, 0f, 360f), 0f), new Vector3(r, r * .8f, r));
            }
        }

        // A thick crystal with six sides and a short tip.
        private static void Beam(Draft draft, System.Random random, Vector3 foot, Vector3 way, float length, float thick)
        {
            var block = new Block().Side(Vector3.down, 0f, 0);
            float turn = Range(random, 0f, 6.28f);
            for (int i = 0; i < 6; i++)
            {
                float a = turn + (i + Range(random, -.1f, .1f)) * Mathf.PI / 3f;
                var side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                block.Side(side, thick * Range(random, .84f, 1.05f), i == 4 ? 1 : 0);
                var slope = (side + Vector3.up * Range(random, .75f, 1.15f)).normalized;
                block.Side(slope, slope.y * length - thick * Range(random, 0f, .25f), i % 3 == 0 ? 1 : 0);
            }
            block.Cut(draft, foot, Quaternion.FromToRotation(Vector3.up, way), Vector3.one);
        }

        // Small crystals round a foot.
        private static void Sprouts(Draft draft, System.Random random, Vector3 at, float wide, float deep, int count, float length)
        {
            float first = Range(random, 0f, 6.28f);
            for (int i = 0; i < count; i++)
            {
                float a = first + i * 6.28f / count + Range(random, -.25f, .25f);
                var foot = at + new Vector3(Mathf.Cos(a) * wide, 0f, Mathf.Sin(a) * deep);
                float l = length * Range(random, .6f, 1.1f);
                Prism(draft, random, foot, Lean(a, Range(random, .3f, .8f)), l, l * Range(random, .2f, .28f), 6, .4f, 0, 1);
            }
        }

        // ---------- the models ----------

        // 1. A ring of crystals leaning out round a tall one.
        private static void Crown(Draft draft, System.Random random)
        {
            Ground(draft, random, .54f, .2f, .46f, 4);
            Prism(draft, random, new Vector3(0f, .1f, 0f), Lean(1f, .07f), 1.12f, .2f, 6, .4f, 0, 1);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f + Range(random, -.12f, .12f);
                Prism(draft, random, new Vector3(Mathf.Cos(a) * .2f, .1f, Mathf.Sin(a) * .17f), Lean(a, Range(random, .42f, .58f)),
                    Range(random, .68f, .84f), Range(random, .11f, .14f), 6, .4f, 0, 1);
            }
            Sprouts(draft, random, new Vector3(0f, .1f, 0f), .36f, .3f, 7, .34f);
        }

        // 2. One huge thick crystal with small ones at its foot.
        private static void Tower(Draft draft, System.Random random)
        {
            Ground(draft, random, .46f, .2f, .42f, 5);
            Beam(draft, random, new Vector3(-.03f, .05f, 0f), Lean(.4f, .1f), 1.15f, .26f);
            Beam(draft, random, new Vector3(.27f, .06f, .1f), Lean(.3f, .24f), .66f, .13f);
            Beam(draft, random, new Vector3(-.24f, .06f, .2f), Lean(2.3f, .28f), .5f, .11f);
            Sprouts(draft, random, new Vector3(0f, .1f, 0f), .36f, .32f, 7, .28f);
        }

        // 3. A long crystal that fell over and lies in its broken rock.
        private static void FallenPillar(Draft draft, System.Random random)
        {
            Ground(draft, random, .58f, .18f, .42f, 6);
            Beam(draft, random, new Vector3(-.62f, .3f, 0f), new Vector3(1f, .24f, .06f).normalized, 1.32f, .25f);
            Beam(draft, random, new Vector3(-.16f, .3f, -.1f), Lean(4.4f, .22f), .72f, .14f);
            Beam(draft, random, new Vector3(-.34f, .3f, .05f), Lean(2.6f, .45f), .6f, .11f);
            Sprouts(draft, random, new Vector3(.05f, .1f, 0f), .36f, .36f, 6, .32f);
            Stone(random, 13, .8f, 1f, RockPart).Cut(draft, new Vector3(-.5f, .25f, .02f), Quaternion.identity, new Vector3(.24f, .26f, .36f));
        }

        // 4. The Heart of the Mountain as its name says: two halves grown together.
        private static void HeartStone(Draft draft, System.Random random)
        {
            Ground(draft, random, .5f, .22f, .42f, 5);
            for (int side = -1; side <= 1; side += 2)
            {
                // Outline of one half, seen from the front: way of each edge and how far it lies from the middle of the half.
                var half = new Block().Side(new Vector3(-side, 0f, 0f), .3f, 0);
                var edges = new (float x, float y, float far)[] { (.0f, 1f, .41f), (.62f, .8f, .395f), (1f, .18f, .375f), (.84f, -.54f, .4f), (.72f, -.72f, .455f), (-.55f, .84f, .405f) };
                for (int i = 0; i < edges.Length; i++)
                {
                    var way = new Vector3(edges[i].x * side, edges[i].y, 0f).normalized;
                    half.Side(way, edges[i].far, i == 1 ? 1 : 0);
                    for (int face = -1; face <= 1; face += 2)
                        half.Side(way * .62f + Vector3.forward * (face * Range(random, .74f, .86f)), edges[i].far * .62f + Range(random, .125f, .15f), (i + (face + side) / 2) % 4 == 2 ? 1 : 0);
                }
                half.Side(Vector3.forward, .27f, 0).Side(Vector3.back, .27f, 0);
                half.Cut(draft, new Vector3(side * .285f, .78f, 0f), Quaternion.identity, Vector3.one);
            }
            Sprouts(draft, random, new Vector3(0f, .12f, 0f), .32f, .26f, 7, .3f);
        }

        // 5. A hollow stone, broken open at the front and full of crystals.
        private static void OpenShell(Draft draft, System.Random random)
        {
            Ground(draft, random, .56f, .24f, .48f, 3);
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < 7; i++)
                {
                    float a = Mathf.Lerp(-.1f, Mathf.PI + .1f, i / 6f), up = row * .42f + .1f, r = Mathf.Cos(up * .85f);
                    Stone(random, 11, .8f, 1f, RockPart).Cut(draft, new Vector3(Mathf.Cos(a) * .55f * r, .22f + Mathf.Sin(up) * .78f, Mathf.Sin(a) * -.42f * r),
                        Quaternion.Euler(0f, a * 57.3f, 0f), new Vector3(.13f, .24f, .22f));
                }
            for (int i = 0; i < 17; i++)
            {
                float a = i * 2.39996f, far = Mathf.Sqrt((i + .5f) / 17f);
                var way = new Vector3(Mathf.Cos(a) * far * .95f, Mathf.Sin(a) * far * .85f + .22f, 1f).normalized;
                Prism(draft, random, new Vector3(Mathf.Cos(a) * far * .4f, .5f + Mathf.Sin(a) * far * .33f, -.3f + far * .16f), way,
                    Range(random, .5f, .72f), Range(random, .08f, .13f), 6, .4f, i % 5 == 4 ? 1 : 0, 1);
            }
        }

        // 6. A giant gem that looks cut, stuck in the rock at a slant.
        private static void CutGem(Draft draft, System.Random random)
        {
            Ground(draft, random, .46f, .24f, .42f, 6);
            var gem = new Block().Side(Vector3.up, .22f, 0);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f, b = a + Mathf.PI / 8f;
                gem.Side(new Vector3(Mathf.Cos(a), 1.15f, Mathf.Sin(a)), .445f, 1);
                gem.Side(new Vector3(Mathf.Cos(b), .6f, Mathf.Sin(b)), .535f, 0);
                gem.Side(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), .6f, 1);
                gem.Side(new Vector3(Mathf.Cos(a), -.8f, Mathf.Sin(a)), .475f, i % 2);
                gem.Side(new Vector3(Mathf.Cos(b), -.5f, Mathf.Sin(b)), .54f, 0);
            }
            gem.Cut(draft, new Vector3(0f, .74f, 0f), Quaternion.Euler(20f, 20f, 8f), Vector3.one);
            Sprouts(draft, random, new Vector3(0f, .14f, 0f), .42f, .34f, 6, .3f);
        }

        // 7. Cubes grown into each other.
        private static void BigCubes(Draft draft, System.Random random)
        {
            Ground(draft, random, .64f, .2f, .5f, 4);
            var spots = new (float x, float y, float z, float half)[]
            {
                (-.08f, .5f, .04f, .33f), (.34f, .34f, -.08f, .23f), (-.42f, .3f, -.1f, .19f), (.16f, .84f, .1f, .18f), (-.28f, .86f, -.06f, .13f),
                (.1f, .3f, -.34f, .16f), (.5f, .62f, .1f, .12f), (-.36f, .24f, .28f, .15f), (.28f, .24f, .28f, .17f), (-.22f, .52f, -.3f, .1f)
            };
            for (int i = 0; i < spots.Length; i++)
                Box(i % 4 == 3 ? 1 : 0).Cut(draft, new Vector3(spots[i].x, spots[i].y, spots[i].z),
                    Quaternion.Euler(Range(random, -7f, 7f) + 8f, 24f + Range(random, -8f, 8f), Range(random, -7f, 7f) - 6f), Vector3.one * spots[i].half);
        }

        // 8. Blades side by side in one plane, like the tail of a peacock.
        private static void Peacock(Draft draft, System.Random random)
        {
            Ground(draft, random, .58f, .26f, .4f, 5);
            for (int layer = 0; layer < 2; layer++)
            {
                int count = layer == 0 ? 9 : 6;
                for (int i = 0; i < count; i++)
                {
                    float t = i / (count - 1f) * 2f - 1f, lean = t * (layer == 0 ? 1.18f : .95f);
                    var way = new Vector3(Mathf.Sin(lean), Mathf.Cos(lean), layer == 0 ? -.1f : .42f).normalized;
                    Prism(draft, random, new Vector3(t * .14f, .12f, layer == 0 ? -.08f : .08f), way,
                        (layer == 0 ? 1.02f - .28f * t * t : .6f) * Range(random, .94f, 1.04f), layer == 0 ? .125f : .09f, 6, .3f, i % 4 == 2 ? 1 : 0, 1);
                }
            }
        }

        // 9. A boulder split by thick seams of crystal.
        private static void SplitRock(Draft draft, System.Random random)
        {
            var body = Stone(random, 18, .82f, 1f, RockPart).Side(Vector3.down, .78f, RockPart);
            var way = new Vector3(.86f, .42f, -.2f).normalized;
            var at = new[] { -1.3f, -.46f, -.2f, .16f, .5f, 1.3f };
            for (int i = 0; i + 1 < at.Length; i++)
            {
                bool ore = i % 2 == 1;
                var layer = new Block();
                foreach (var side in body.Sides) layer.Side(side.way, side.far * (ore ? 1.08f : .95f), ore ? random.NextDouble() < .2 ? 1 : 0 : RockPart);
                layer.Side(way, at[i + 1] + (ore ? .03f : 0f), ore ? 0 : RockPart).Side(-way, -at[i] + (ore ? .03f : 0f), ore ? 0 : RockPart);
                layer.Cut(draft, Vector3.up * .5f, Quaternion.identity, new Vector3(.64f, .54f, .48f));
                if (!ore) continue;
                var x = Vector3.Cross(way, Vector3.forward).normalized;
                var y = Vector3.Cross(way, x);
                float middle = (at[i] + at[i + 1]) * .5f;
                for (int k = 0; k < 9; k++)
                {
                    float a = k * .7f + Range(random, -.15f, .15f);
                    var side = x * Mathf.Cos(a) + y * Mathf.Sin(a);
                    if (side.y < -.35f) continue;
                    Prism(draft, random, Vector3.up * .5f + Vector3.Scale(way * middle + side * .72f, new Vector3(.64f, .54f, .48f)),
                        (side + way * Range(random, -.35f, .35f)).normalized, Range(random, .24f, .36f), Range(random, .06f, .1f), 6, .4f, 0, 1);
                }
            }
        }

        // 10. Spikes to all sides, like a sea urchin.
        private static void Urchin(Draft draft, System.Random random)
        {
            Ground(draft, random, .5f, .22f, .42f, 4);
            var core = new Vector3(0f, .44f, 0f);
            Stone(random, 16, .9f, 1f, 0, .2f).Cut(draft, core, Quaternion.identity, Vector3.one * .24f);
            for (int i = 0; i < 26; i++)
            {
                float y = Mathf.Lerp(-.3f, .99f, (i + .5f) / 26f), r = Mathf.Sqrt(1f - y * y), a = i * 2.39996f;
                var way = new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a) * .82f).normalized;
                Prism(draft, random, core + way * .12f, way, Range(random, .44f, .6f), Range(random, .06f, .085f), 5, .2f, i % 5 == 2 ? 1 : 0, 1);
            }
        }

        // 11. Two big crystals that grew through each other.
        private static void Crossed(Draft draft, System.Random random)
        {
            Ground(draft, random, .52f, .18f, .4f, 5);
            Beam(draft, random, new Vector3(-.36f, .04f, .07f), new Vector3(.56f, .83f, -.05f).normalized, 1.3f, .17f);
            Beam(draft, random, new Vector3(.36f, .04f, -.07f), new Vector3(-.56f, .83f, .05f).normalized, 1.14f, .15f);
            Sprouts(draft, random, new Vector3(-.34f, .1f, 0f), .17f, .25f, 5, .36f);
            Sprouts(draft, random, new Vector3(.34f, .1f, 0f), .17f, .25f, 5, .32f);
        }

        // 12. Six-sided columns with flat tops, in steps like the pipes of an organ.
        private static void Organ(Draft draft, System.Random random)
        {
            Ground(draft, random, .64f, .2f, .5f, 5);
            const float R = .125f;
            for (int row = -2; row <= 2; row++)
                for (int i = -2; i <= 2; i++)
                {
                    float x = (i + (row & 1) * .5f) * R * 2f, z = row * R * 1.74f;
                    float off = Mathf.Sqrt(x * x / .3f + z * z / .17f);
                    if (off > 1.06f) continue;
                    float high = Mathf.Max(.28f, 1.1f - off * .62f - x * .55f + Range(random, -.07f, .07f));
                    var column = new Block().Side(Vector3.down, 0f, 0).Side(new Vector3(Range(random, -.1f, .1f), 1f, Range(random, -.1f, .1f)), high, 1);
                    for (int k = 0; k < 6; k++)
                    {
                        float a = k * Mathf.PI / 3f;
                        var side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        column.Side(side, R * Range(random, .95f, 1.01f), 0);
                        column.Side(side + Vector3.up, (high + R * .78f) * .7071f, 0);
                    }
                    column.Cut(draft, new Vector3(x, .06f, z), Quaternion.identity, Vector3.one);
                }
        }

        // 13. Two crystals leaning on each other over a hole, with a third one on top.
        private static void Gate(Draft draft, System.Random random)
        {
            Ground(draft, random, .66f, .18f, .46f, 5);
            Prism(draft, random, new Vector3(-.5f, .05f, 0f), new Vector3(.4f, .9f, .03f).normalized, 1.02f, .17f, 6, .3f, 0, 1);
            Prism(draft, random, new Vector3(.5f, .05f, 0f), new Vector3(-.44f, .88f, -.03f).normalized, .98f, .18f, 6, .3f, 0, 1);
            Prism(draft, random, new Vector3(-.02f, .72f, 0f), Lean(1.2f, .1f), .44f, .13f, 6, .35f, 0, 1);
            Sprouts(draft, random, new Vector3(-.48f, .1f, 0f), .17f, .24f, 6, .34f);
            Sprouts(draft, random, new Vector3(.48f, .1f, 0f), .17f, .24f, 6, .34f);
            Stone(random, 14, .85f, 1f, 1).Cut(draft, new Vector3(0f, .24f, 0f), Quaternion.identity, Vector3.one * .1f);
        }

        // 14. Broad plates set like the petals of a rose.
        private static void Rose(Draft draft, System.Random random)
        {
            Ground(draft, random, .44f, .2f, .4f, 4);
            for (int ring = 0; ring < 3; ring++)
            {
                int count = 3 + ring * 2;
                for (int i = 0; i < count; i++)
                {
                    float a = (i + ring * .4f) * Mathf.PI * 2f / count, lean = .06f + ring * .2f;
                    var up = Lean(a, lean);
                    var back = new Vector3(Mathf.Cos(a) * Mathf.Cos(lean), -Mathf.Sin(lean), Mathf.Sin(a) * Mathf.Cos(lean));
                    var side = Vector3.Cross(up, back);
                    // A petal: thin from front to back, broad, with an edge of five cuts.
                    var petal = new Block().Side(back, .045f, 0).Side(-back, .045f, 0).Side(-up, .05f, 0);
                    float tall = .98f - ring * .1f, broad = .2f + ring * .045f;
                    for (int k = -2; k <= 2; k++)
                    {
                        float b = k * .72f;
                        petal.Side(up * Mathf.Cos(b) + side * Mathf.Sin(b), Mathf.Lerp(tall, broad, Mathf.Abs(Mathf.Sin(b))) * Range(random, .95f, 1.03f), k % 2 == 0 ? 0 : 1);
                    }
                    petal.Side(side, broad, 0).Side(-side, broad, 0);
                    petal.Cut(draft, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (.06f + ring * .1f) + Vector3.up * .12f, Quaternion.identity, Vector3.one);
                }
            }
        }

        // 15. A round stone of crystal held by claws of rock.
        private static void Claw(Draft draft, System.Random random)
        {
            Ground(draft, random, .6f, .26f, .5f, 4);
            Stone(random, 34, .95f, 1f, 0, .16f).Cut(draft, new Vector3(0f, .62f, 0f), Quaternion.identity, Vector3.one * .42f);
            for (int i = 0; i < 5; i++)
            {
                float a = .5f + i * Mathf.PI * 2f / 5f;
                var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a) * .9f);
                // Three pieces, each bent more to the middle.
                Vector3 p = outward * .4f + Vector3.up * .08f, q = outward * .53f + Vector3.up * .5f, r = outward * .42f + Vector3.up * .84f, s = outward * .2f + Vector3.up * 1.02f;
                Pillar(draft, p, q, .15f, .115f, 5, a, RockPart, RockPart);
                Pillar(draft, q - (r - q) * .12f, r, .115f, .08f, 5, a + .4f, RockPart, RockPart);
                Pillar(draft, r - (s - r) * .12f, s, .08f, 0f, 5, a, RockPart, RockPart);
            }
            Sprouts(draft, random, new Vector3(0f, .12f, 0f), .42f, .36f, 5, .24f);
        }
    }
}
