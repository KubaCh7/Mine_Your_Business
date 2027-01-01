using System;
using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // What a vertex of the miner's face belongs to. It is read from the name of its material.
    internal enum FaceKind : byte { Other, White, Pupil, Lid, Brow, Lips, Tooth }

    // One movement of a face: where every vertex goes. Movements with several frames go through all of them,
    // so an eyelid slides around the eye instead of cutting through it.
    internal sealed class FaceShape
    {
        internal string Name;
        internal float[] At;            // 0-100, one per frame, rising
        internal Vector3[][] Move;      // [frame][vertex], metres in the space of the character
    }

    // Everything an expression can do to a face. Every number is 0 at rest and 1 at full strength; Left and Right are
    // the sides of the miner.
    internal struct FacePose
    {
        internal float CloseLeft, CloseRight;   // eyelids, from where they rest in this face to shut
        internal float Open;                    // eyelids up, from where they rest
        internal float Squint;                  // lower lids up
        internal float Wide, Tiny;              // bigger eyeballs, smaller pupils
        internal float LookX, LookY, Cross;     // pupils: to the miner's right, up, both to the nose
        internal float BrowLeft, BrowRight;     // up, or down below zero
        internal float Angry, Worried;          // inner ends of the brows down, up
        internal float Jaw;                     // mouth open
        internal float Smile, Round, Broad;     // corners up (below zero down), lips to an O, a wide mouth
        internal float Skew;                    // mouth to one side

        internal static FacePose Lerp(in FacePose a, in FacePose b, float k)
        {
            FacePose p;
            p.CloseLeft = Mathf.Lerp(a.CloseLeft, b.CloseLeft, k);
            p.CloseRight = Mathf.Lerp(a.CloseRight, b.CloseRight, k);
            p.Open = Mathf.Lerp(a.Open, b.Open, k);
            p.Squint = Mathf.Lerp(a.Squint, b.Squint, k);
            p.Wide = Mathf.Lerp(a.Wide, b.Wide, k);
            p.Tiny = Mathf.Lerp(a.Tiny, b.Tiny, k);
            p.LookX = Mathf.Lerp(a.LookX, b.LookX, k);
            p.LookY = Mathf.Lerp(a.LookY, b.LookY, k);
            p.Cross = Mathf.Lerp(a.Cross, b.Cross, k);
            p.BrowLeft = Mathf.Lerp(a.BrowLeft, b.BrowLeft, k);
            p.BrowRight = Mathf.Lerp(a.BrowRight, b.BrowRight, k);
            p.Angry = Mathf.Lerp(a.Angry, b.Angry, k);
            p.Worried = Mathf.Lerp(a.Worried, b.Worried, k);
            p.Jaw = Mathf.Lerp(a.Jaw, b.Jaw, k);
            p.Smile = Mathf.Lerp(a.Smile, b.Smile, k);
            p.Round = Mathf.Lerp(a.Round, b.Round, k);
            p.Broad = Mathf.Lerp(a.Broad, b.Broad, k);
            p.Skew = Mathf.Lerp(a.Skew, b.Skew, k);
            return p;
        }
    }

    // Movements for the eyes, the mouth, the head and the beards of MinerCharacter.fbx, worked out from their vertices.
    // The model has none of its own. Working them out here keeps every eye and mouth of the wardrobe the way it was
    // drawn: Janusz stays sleepy and has his gap, the boss his gold tooth.
    // Space: the character standing at zero in its bind pose, x to its right, y up, z ahead, metres.
    internal static class FaceShapes
    {
        internal const string UpperLeft = "Lid_L", UpperRight = "Lid_R", LowerLeft = "LowLid_L", LowerRight = "LowLid_R",
            Wide = "EyesWide", Tiny = "PupilsTiny", RightOfLeft = "LookRight_L", RightOfRight = "LookRight_R",
            LeftOfLeft = "LookLeft_L", LeftOfRight = "LookLeft_R", LookUp = "LookUp", LookDown = "LookDown",
            BrowUpLeft = "BrowUp_L", BrowUpRight = "BrowUp_R", BrowDown = "BrowDown", Angry = "BrowAngry",
            Worried = "BrowWorried", Jaw = "Jaw", Smile = "Smile", Frown = "Frown", Round = "Round", Broad = "Broad", Skew = "Skew";

        // ---------- the surface of the head ----------

        private static readonly float[] HeadY = { 1.275f, 1.30f, 1.35f, 1.44f, 1.54f, 1.64f, 1.72f };
        private static readonly Vector3[] HeadSize =    // half width, half depth, middle (ahead)
        {
            new(.10f, .09f, 0f), new(.16f, .145f, .008f), new(.194f, .18f, .01f), new(.212f, .2f, .006f),
            new(.216f, .206f, 0f), new(.207f, .201f, -.004f), new(.172f, .17f, -.006f)
        };

        // How far ahead the skin of the face is at this place.
        private static float Ahead(float x, float y)
        {
            int i = 0;
            while (i < HeadY.Length - 2 && y > HeadY[i + 1]) i++;
            var s = Vector3.Lerp(HeadSize[i], HeadSize[i + 1], Mathf.Clamp01((y - HeadY[i]) / (HeadY[i + 1] - HeadY[i])));
            float side = Mathf.Pow(Mathf.Clamp01(Mathf.Abs(x) / s.x), 2.4f);
            return s.z + s.y * Mathf.Pow(Mathf.Max(0f, 1f - side), 1f / 2.4f);
        }

        // Moves a point over the skin: it keeps its distance from it.
        private static Vector3 Slide(Vector3 p, float x, float y) =>
            new(x - p.x, y - p.y, Ahead(x, y) - Ahead(p.x, p.y));

        // ---------- the jaw ----------

        private const float JawDrop = .042f;

        // The chin and all that sits on it, for the skin of the head and for beards.
        internal static FaceShape Chin(Vector3[] v)
        {
            var move = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                float low = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.405f, 1.355f, v[i].y));
                float front = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.02f, .13f, v[i].z));
                move[i] = Vector3.down * (JawDrop * low * front);
            }
            return One(Jaw, move);
        }

        private static FaceShape One(string name, Vector3[] move) => new() { Name = name, At = new[] { 100f }, Move = new[] { move } };

        private static FaceShape Each(string name, Vector3[] v, Func<int, Vector3> way)
        {
            var move = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) move[i] = way(i);
            return One(name, move);
        }

        // ---------- the mouth ----------

        internal static List<FaceShape> Mouth(Vector3[] v, FaceKind[] kind)
        {
            float half = .001f;
            bool teeth = false;
            for (int i = 0; i < v.Length; i++)
            {
                if (kind[i] == FaceKind.Lips) half = Mathf.Max(half, Mathf.Abs(v[i].x));
                teeth |= kind[i] == FaceKind.Tooth;
            }
            // 1 for the upper lip, 0 for the lower one.
            var upper = new float[v.Length];
            var middle = teeth ? null : Rings(v);
            // A tooth moves as one piece, from its own middle.
            var tooth = new float[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                if (kind[i] == FaceKind.Tooth)
                {
                    upper[i] = 1f;
                    tooth[i] = Mathf.Round(v[i].x / .026f) * .026f;
                }
                else upper[i] = teeth ? v[i].y > 1.39f ? 1f : 0f : Mathf.Clamp01((v[i].y - middle[i]) / .018f + .5f);
            }
            float U(int i) => Mathf.Clamp((kind[i] == FaceKind.Tooth ? tooth[i] : v[i].x) / half, -1f, 1f);
            float Bow(int i) => Mathf.Pow(Mathf.Max(0f, 1f - U(i) * U(i)), .35f);
            // The corners of a grin with teeth are high already, more would come out above a moustache.
            float corner = teeth ? .010f : .030f;
            Vector3 To(int i, float x, float y) => Slide(v[i], x, y);

            return new List<FaceShape>
            {
                // The skin under the lower lip goes down with it, so the lip keeps its place on it.
                Each(Jaw, v, i => new Vector3(0f, -JawDrop * 1.05f * Bow(i) * (1f - upper[i]) + .006f * Bow(i) * upper[i], .004f)),
                Each(Smile, v, i => To(i, v[i].x * (kind[i] == FaceKind.Tooth ? 1f : 1.14f),
                    v[i].y + corner * Mathf.Pow(Mathf.Abs(U(i)), 1.7f) - .010f * Bow(i) * (1f - upper[i]))),
                Each(Frown, v, i => To(i, v[i].x, v[i].y - .034f * Mathf.Pow(Mathf.Abs(U(i)), 1.7f) + .010f * Bow(i))),
                Each(Round, v, i => To(i, v[i].x * .5f, v[i].y + Bow(i) * (upper[i] > .5f ? .010f : -.010f))),
                Each(Broad, v, i => To(i, v[i].x * 1.22f, v[i].y + Bow(i) * (upper[i] > .5f ? .004f : -.008f))),
                Each(Skew, v, i => To(i, v[i].x + .022f, v[i].y + corner * .8f * U(i)))
            };
        }

        // The lips without teeth are a tube. For each vertex: the height of the middle of its ring.
        private static float[] Rings(Vector3[] v)
        {
            var order = new int[v.Length];
            var x = new float[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                order[i] = i;
                x[i] = v[i].x;
            }
            Array.Sort(x, order);
            var middle = new float[v.Length];
            for (int from = 0; from < order.Length;)
            {
                int to = from + 1;
                while (to < order.Length && x[to] - x[to - 1] < .008f) to++;
                float low = float.MaxValue, high = float.MinValue;
                for (int i = from; i < to; i++)
                {
                    low = Mathf.Min(low, v[order[i]].y);
                    high = Mathf.Max(high, v[order[i]].y);
                }
                for (int i = from; i < to; i++) middle[order[i]] = (low + high) * .5f;
                from = to;
            }
            return middle;
        }

        // ---------- the eyes ----------

        internal const int Columns = 10, Bands = 5;        // of one eyelid
        private const float Top = 90f, UpperEnd = -60f, LowerEnd = 40f;
        internal const float Shut = -26f;                  // where the lids meet, degrees above the middle of the eye
        private const float Lash = 9f;

        internal sealed class Eyes
        {
            internal Vector3[] Points;                     // the old vertices, then the new eyelids
            internal Vector3[] Normals;                    // of the new ones
            internal readonly List<int> Skin = new(), Line = new();   // triangles of the lids and of their dark edge
            internal readonly List<FaceShape> Shapes = new();
            internal readonly float[] Rest = { Top, Top }; // height of the upper lid of this face: left, right
        }

        // The share of a whole lid movement that puts its edge at this height.
        internal static float Upper(float degrees) => Mathf.Clamp01(Mathf.InverseLerp(Top, UpperEnd, degrees));
        internal static float Lower(float degrees) => Mathf.Clamp01(Mathf.InverseLerp(-Top, LowerEnd, degrees));

        internal static Eyes Look(Vector3[] v, FaceKind[] kind)
        {
            var eyes = new Eyes();
            var points = new List<Vector3>(v);
            var normals = new List<Vector3>();
            var middle = new Vector3[2];
            var size = new Vector3[2];
            var pupil = new Vector3[2];
            for (int s = 0; s < 2; s++)
            {
                if (!Box(v, kind, FaceKind.White, s, out middle[s], out size[s])) return null;
                Box(v, kind, FaceKind.Pupil, s, out pupil[s], out _);
                float edge = float.MaxValue;
                for (int i = 0; i < v.Length; i++)
                    if (kind[i] == FaceKind.Lid && Side(v[i]) == s) edge = Mathf.Min(edge, v[i].y);
                if (edge < float.MaxValue)
                    eyes.Rest[s] = Mathf.Asin(Mathf.Clamp((edge - middle[s].y) / (size[s].y * 1.067f), -1f, 1f)) * Mathf.Rad2Deg;
            }

            // Four eyelids. At rest every one is folded up to a point above or below its eye.
            const int one = (Bands + 3) * Columns;
            int first = v.Length;
            for (int lid = 0; lid < 4; lid++)
            {
                int s = lid & 1;
                bool low = lid > 1;
                var open = Lid(middle[s], size[s], low, low ? -Top : Top);
                var shut = Lid(middle[s], size[s], low, low ? 0f : Shut);
                int at = points.Count;
                points.AddRange(open);
                foreach (var p in shut) normals.Add(Vector3.Scale(p - middle[s], Inverse(size[s])).normalized);
                for (int r = 0; r < Bands + 2; r++)
                {
                    if (r == Bands) continue;     // between the lid and its dark edge
                    var into = r < Bands ? eyes.Skin : eyes.Line;
                    for (int c = 0; c < Columns - 1; c++)
                    {
                        int a = at + r * Columns + c, b = a + 1, d = a + Columns, e = d + 1;
                        // The dark edge runs back over the lid, so it is wound the other way.
                        if (low == r < Bands) into.AddRange(new[] { a, b, e, a, e, d });
                        else into.AddRange(new[] { a, e, b, a, d, e });
                    }
                }
            }
            eyes.Points = points.ToArray();
            eyes.Normals = normals.ToArray();
            var all = eyes.Points;

            const int frames = 12;
            for (int lid = 0; lid < 4; lid++)
            {
                int s = lid & 1;
                bool low = lid > 1;
                var shape = new FaceShape
                {
                    Name = low ? s == 0 ? LowerLeft : LowerRight : s == 0 ? UpperLeft : UpperRight,
                    At = new float[frames], Move = new Vector3[frames][]
                };
                for (int f = 0; f < frames; f++)
                {
                    float k = (f + 1f) / frames;
                    shape.At[f] = k * 100f;
                    var move = shape.Move[f] = new Vector3[all.Length];
                    var now = Lid(middle[s], size[s], low, Mathf.Lerp(low ? -Top : Top, low ? LowerEnd : UpperEnd, k));
                    for (int i = 0; i < one; i++) move[first + lid * one + i] = now[i] - all[first + lid * one + i];
                }
                eyes.Shapes.Add(shape);
            }

            FaceKind Kind(int i) => i < kind.Length ? kind[i] : FaceKind.Lid;
            // Pupils lie on the eyeball and stay on it. In the model they stand out so far that they would come through a
            // closed lid.
            float Ball(int s, float x, float y)
            {
                float dx = (x - middle[s].x) / size[s].x, dy = (y - middle[s].y) / size[s].y;
                return middle[s].z + size[s].z * 1.045f * Mathf.Sqrt(Mathf.Max(0f, 1f - dx * dx - dy * dy));
            }
            for (int i = 0; i < v.Length; i++)
                if (kind[i] == FaceKind.Pupil) all[i].z = Ball(Side(v[i]), v[i].x, v[i].y);
            // A pupil goes along the curve of its eye in small steps. In one step it would cut through the eyeball and sink.
            // x and y: how far, in halves of the eye, so a small eye moves its pupil less.
            FaceShape Pupils(string name, Func<int, float, Vector3> to)
            {
                const int steps = 6;
                var shape = new FaceShape { Name = name, At = new float[steps], Move = new Vector3[steps][] };
                for (int f = 0; f < steps; f++)
                {
                    float k = (f + 1f) / steps;
                    shape.At[f] = k * 100f;
                    shape.Move[f] = new Vector3[all.Length];
                    for (int i = 0; i < v.Length; i++)
                        if (kind[i] == FaceKind.Pupil) shape.Move[f][i] = to(i, k);
                }
                return shape;
            }
            Vector3 Turn(int i, float x, float y)
            {
                int s = Side(all[i]);
                x *= size[s].x;
                y *= size[s].y;
                return new Vector3(x, y, Ball(s, all[i].x + x, all[i].y + y) - all[i].z);
            }
            const float side = .40f, up = .53f, down = -.43f, grow = .16f;
            var wide = Pupils(Wide, (i, k) =>
            {
                // The same place on an eyeball that has grown.
                int s = Side(all[i]);
                float big = 1f + grow * k;
                var near = middle[s] + (all[i] - middle[s]) / big;
                return Vector3.forward * (middle[s].z + (Ball(s, near.x, near.y) - middle[s].z) * big - all[i].z);
            });
            for (int f = 0; f < wide.At.Length; f++)
                for (int i = 0; i < v.Length; i++)
                    if (kind[i] == FaceKind.White) wide.Move[f][i] = (all[i] - middle[Side(all[i])]) * (grow * wide.At[f] * .01f);
            eyes.Shapes.Add(wide);
            eyes.Shapes.Add(Pupils(Tiny, (i, k) =>
            {
                int s = Side(all[i]);
                var d = (pupil[s] - all[i]) * (.5f * k);
                return new Vector3(d.x, d.y, Ball(s, all[i].x + d.x, all[i].y + d.y) - all[i].z);
            }));
            // Every eye has its own way to the sides, so looking aside and a squint become one movement (Weigh).
            FaceShape Aside(string name, int eye, float way) => Pupils(name, (i, k) => Side(all[i]) == eye ? Turn(i, way * k, 0f) : Vector3.zero);
            eyes.Shapes.Add(Aside(RightOfLeft, 0, side));
            eyes.Shapes.Add(Aside(RightOfRight, 1, side));
            eyes.Shapes.Add(Aside(LeftOfLeft, 0, -side));
            eyes.Shapes.Add(Aside(LeftOfRight, 1, -side));
            eyes.Shapes.Add(Pupils(LookUp, (i, k) => Turn(i, 0f, up * k)));
            eyes.Shapes.Add(Pupils(LookDown, (i, k) => Turn(i, 0f, down * k)));

            Vector3 Brow(int i, float inner, float outer)
            {
                if (Kind(i) != FaceKind.Brow) return Vector3.zero;
                float y = Mathf.LerpUnclamped(inner, outer, Mathf.InverseLerp(.045f, .13f, Mathf.Abs(all[i].x)));
                return Slide(all[i], all[i].x, all[i].y + y);
            }
            eyes.Shapes.Add(Each(BrowUpLeft, all, i => Side(all[i]) == 0 ? Brow(i, .034f, .034f) : Vector3.zero));
            eyes.Shapes.Add(Each(BrowUpRight, all, i => Side(all[i]) == 1 ? Brow(i, .034f, .034f) : Vector3.zero));
            eyes.Shapes.Add(Each(BrowDown, all, i => Brow(i, -.024f, -.024f)));
            eyes.Shapes.Add(Each(Angry, all, i => Brow(i, -.036f, .012f)));
            eyes.Shapes.Add(Each(Worried, all, i => Brow(i, .030f, -.024f)));
            return eyes;
        }

        private static int Side(Vector3 p) => p.x < 0f ? 0 : 1;
        private static Vector3 Inverse(Vector3 s) => new(1f / s.x, 1f / s.y, 1f / s.z);

        private static bool Box(Vector3[] v, FaceKind[] kind, FaceKind wanted, int side, out Vector3 middle, out Vector3 half)
        {
            var low = Vector3.one * 99f;
            var high = -low;
            for (int i = 0; i < v.Length; i++)
            {
                if (kind[i] != wanted || Side(v[i]) != side) continue;
                low = Vector3.Min(low, v[i]);
                high = Vector3.Max(high, v[i]);
            }
            middle = (low + high) * .5f;
            half = (high - low) * .5f;
            return high.x >= low.x;
        }

        // An eyelid whose edge is at this height, as rings from its root to the edge, then the two rings of the dark
        // edge. The edge shows only on a closed eye.
        private static Vector3[] Lid(Vector3 middle, Vector3 size, bool low, float edge)
        {
            var points = new Vector3[(Bands + 3) * Columns];
            float root = low ? -Top : Top;
            float shown = low ? Mathf.InverseLerp(4f, 14f, edge) : Mathf.InverseLerp(-8f, -22f, edge);
            for (int r = 0; r < Bands + 3; r++)
            {
                float height = r <= Bands ? Mathf.Lerp(root, edge, r / (float)Bands) :
                    r == Bands + 1 ? edge : edge + (low ? -Lash : Lash) * shown;
                float grown = r <= Bands ? low ? 1.06f : 1.075f : shown > 0f ? low ? 1.08f : 1.095f : low ? 1.05f : 1.06f;
                float a = height * Mathf.Deg2Rad;
                for (int c = 0; c < Columns; c++)
                {
                    float q = Mathf.PI * c / (Columns - 1);
                    points[r * Columns + c] = middle + Vector3.Scale(size, new Vector3(-Mathf.Cos(q) * Mathf.Cos(a) * grown,
                        Mathf.Sin(a) * grown, Mathf.Sin(q) * Mathf.Cos(a) * (grown + .04f)));
                }
            }
            return points;
        }

        // ---------- from an expression to the movements ----------

        // Tells every movement of the face its strength, 0-100. rest: Eyes.Rest of the eyes the miner wears.
        internal static void Weigh(in FacePose p, float[] rest, Action<string, float> set)
        {
            float raised = Mathf.Clamp01(p.Open), squint = Mathf.Clamp01(p.Squint), meet = Shut + 40f * squint;
            float LidAt(float close, float from)
            {
                float open = Mathf.Lerp(from, Top, raised);
                // An eye without a lid starts to close from its upper rim, not from behind it.
                return close <= 0f ? open : Mathf.Lerp(Mathf.Min(open, 62f), meet, Mathf.Clamp01(close));
            }
            float left = LidAt(p.CloseLeft, rest[0]), right = LidAt(p.CloseRight, rest[1]);
            float Under(float close, float upper)
            {
                return Mathf.Min(upper, Mathf.Lerp(Mathf.Lerp(-Top, -18f, squint), meet, Mathf.InverseLerp(.5f, 1f, close)));
            }
            set(UpperLeft, 100f * Upper(left));
            set(UpperRight, 100f * Upper(right));
            set(LowerLeft, 100f * Lower(Under(p.CloseLeft, left)));
            set(LowerRight, 100f * Lower(Under(p.CloseRight, right)));
            set(Wide, 100f * p.Wide);
            float leftEye = Mathf.Clamp(p.LookX + p.Cross, -1f, 1f), rightEye = Mathf.Clamp(p.LookX - p.Cross, -1f, 1f);
            // Far to the side a pupil that also shrinks would leave the curve of the eye.
            set(Tiny, 100f * p.Tiny * (1f - .8f * Mathf.Max(Mathf.Abs(leftEye), Mathf.Abs(rightEye))));
            set(RightOfLeft, 100f * Mathf.Max(0f, leftEye));
            set(LeftOfLeft, 100f * Mathf.Max(0f, -leftEye));
            set(RightOfRight, 100f * Mathf.Max(0f, rightEye));
            set(LeftOfRight, 100f * Mathf.Max(0f, -rightEye));
            set(LookUp, 100f * Mathf.Max(0f, p.LookY));
            set(LookDown, 100f * Mathf.Max(0f, -p.LookY));
            set(BrowUpLeft, 100f * Mathf.Max(0f, p.BrowLeft));
            set(BrowUpRight, 100f * Mathf.Max(0f, p.BrowRight));
            set(BrowDown, 100f * Mathf.Max(0f, -Mathf.Min(p.BrowLeft, p.BrowRight)));
            set(Angry, 100f * p.Angry);
            set(Worried, 100f * p.Worried);
            set(Jaw, 100f * p.Jaw);
            set(Smile, 100f * Mathf.Max(0f, p.Smile));
            set(Frown, 100f * Mathf.Max(0f, -p.Smile));
            set(Round, 100f * p.Round);
            set(Broad, 100f * p.Broad);
            set(Skew, 100f * p.Skew);
        }
    }
}
