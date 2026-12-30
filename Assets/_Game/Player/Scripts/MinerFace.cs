using System;
using System.Collections.Generic;
using CaveTest;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Player
{
    // The face of one wardrobe miner: shows an expression, blinks and moves its mouth with a voice.
    // The meshes with the movements are made once for each eye, mouth and beard and shared by all miners.
    internal sealed class MinerFace
    {
        private const float BigHead = 1.28f;      // what the blend shape of that name does to a head

        private sealed class Made
        {
            internal Mesh Mesh;
            internal float[] Rest;                // eyes only
        }

        private static readonly Dictionary<(Mesh, bool), Made> made = new();

        private readonly struct Muscle
        {
            internal readonly SkinnedMeshRenderer Part;
            internal readonly int Shape;
            internal readonly float Strength;
            internal Muscle(SkinnedMeshRenderer part, int shape, float strength) => (Part, Shape, Strength) = (part, shape, strength);
        }

        private readonly Miner miner;
        private readonly Dictionary<SkinnedMeshRenderer, Mesh> plain = new();
        private readonly Dictionary<string, List<Muscle>> muscles = new();
        private readonly Action<string, float> set;
        private float[] rest = { 90f, 90f };
        private bool patched;
        private FacePose shown;
        private float mouth, blink, nextBlink, clock;

        internal FaceMood Mood { get; private set; }
        internal float Mouth => mouth;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => made.Clear();

        internal MinerFace(Miner miner)
        {
            this.miner = miner;
            set = Set;
            clock = UnityEngine.Random.value * 20f;
            nextBlink = clock + UnityEngine.Random.Range(1f, 4f);
            Dress();
        }

        // After every change of clothes: the face may have other eyes, another mouth, a beard.
        internal void Dress()
        {
            muscles.Clear();
            patched = miner.Worn("Eyewear").Length > 0;
            foreach (var part in miner.parts)
            {
                bool eyes = Is(part, "Eyes_"), lips = Is(part, "Mouth_"), chin = part.name == "Body_Head" || Is(part, "Beard_");
                if (!eyes && !lips && !chin || !part.gameObject.activeSelf || !part.sharedMesh) continue;
                if (!plain.TryGetValue(part, out var source)) plain[part] = source = part.sharedMesh;
                if (!source.isReadable) continue;
                bool big = eyes && miner.BigHead;
                if (!made.TryGetValue((source, big), out var face) || !face.Mesh)
                    made[(source, big)] = face = eyes ? MakeEyes(part, source, big) : MakeSkin(part, source, lips);
                if (face.Rest != null) rest = face.Rest;
                if (part.sharedMesh != face.Mesh) Wear(part, face.Mesh);
                if (eyes) Lids(part, face.Mesh.subMeshCount);
                for (int i = source.blendShapeCount; i < face.Mesh.blendShapeCount; i++)
                {
                    string name = face.Mesh.GetBlendShapeName(i);
                    if (!muscles.TryGetValue(name, out var list)) muscles[name] = list = new List<Muscle>();
                    list.Add(new Muscle(part, i, miner.BigHead && !eyes ? BigHead : 1f));
                }
            }
            // The new eyelids get the colour of this miner's skin.
            miner.look.SetSkinColor(miner.SkinColor);
        }

        private static bool Is(SkinnedMeshRenderer part, string slot) => part.name.StartsWith(slot, StringComparison.Ordinal);

        // The build of the body is a blend shape too and stays what it was. The old shapes keep their numbers.
        private static void Wear(SkinnedMeshRenderer part, Mesh mesh)
        {
            int count = Mathf.Min(part.sharedMesh.blendShapeCount, mesh.blendShapeCount);
            var weights = new float[count];
            for (int i = 0; i < count; i++) weights[i] = part.GetBlendShapeWeight(i);
            part.sharedMesh = mesh;
            for (int i = 0; i < count; i++) part.SetBlendShapeWeight(i, weights[i]);
        }

        // Two more materials: skin for the lids, the black of the pupils for their edge.
        private void Lids(SkinnedMeshRenderer part, int wanted)
        {
            var materials = part.sharedMaterials;
            if (materials.Length >= wanted) return;
            var head = Array.Find(miner.parts, p => p.name == "Body_Head");
            var skin = Array.Find(head.sharedMaterials, m => m && m.name == "Skin");
            var black = Array.Find(materials, m => m && m.name == "Pupil");
            Array.Resize(ref materials, wanted);
            materials[wanted - 2] = skin;
            materials[wanted - 1] = black;
            part.sharedMaterials = materials;
        }

        // ---------- every frame ----------

        // voice: 0-1, how loud this miner talks now.
        internal void Tick(FaceMood mood, float voice, float dt)
        {
            Mood = mood;
            clock += dt;
            shown = FacePose.Lerp(shown, FaceMoods.Of(mood), 1f - Mathf.Exp(-dt * (mood is FaceMood.Pain or FaceMood.Terror ? 22f : 11f)));
            mouth = Mathf.MoveTowards(mouth, voice > 0f ? .45f + .55f * Mathf.Clamp01(voice) : 0f, dt * 8f);

            var pose = shown;
            FaceMoods.Move(mood, clock, ref pose);
            if (mood != FaceMood.Dead) FaceMoods.Speak(mouth, clock, ref pose);
            if (clock >= nextBlink)
            {
                blink = 1f;
                nextBlink = clock + UnityEngine.Random.Range(1.8f, 5.5f);
            }
            blink = Mathf.MoveTowards(blink, 0f, dt / .17f);
            if (blink > 0f && FaceMoods.Blinks(mood))
            {
                float shut = Mathf.Sin(blink * Mathf.PI);
                pose.CloseLeft = Mathf.Max(pose.CloseLeft, shut);
                pose.CloseRight = Mathf.Max(pose.CloseRight, shut);
            }
            // Bigger eyes would come out behind a patch or through glasses.
            if (patched) pose.Wide = 0f;
            FaceShapes.Weigh(pose, rest, set);
        }

        private void Set(string name, float weight)
        {
            if (!muscles.TryGetValue(name, out var list)) return;
            weight = Mathf.Clamp(weight, 0f, 100f);
            foreach (var muscle in list)
            {
                float now = weight * muscle.Strength;
                if (Mathf.Abs(muscle.Part.GetBlendShapeWeight(muscle.Shape) - now) > .2f || now == 0f && muscle.Part.GetBlendShapeWeight(muscle.Shape) != 0f)
                    muscle.Part.SetBlendShapeWeight(muscle.Shape, now);
            }
        }

        // For tests: how far a movement is on this face now, 0-100. -1 when the face does not have it.
        internal float Weight(string name) =>
            muscles.TryGetValue(name, out var list) && list.Count > 0 ? list[0].Part.GetBlendShapeWeight(list[0].Shape) : -1f;

        // ---------- the meshes ----------

        private Matrix4x4 Place(SkinnedMeshRenderer part) => miner.transform.worldToLocalMatrix * part.transform.localToWorldMatrix;

        private static Vector3[] In(Vector3[] points, Matrix4x4 to) => Array.ConvertAll(points, to.MultiplyPoint3x4);

        private static FaceKind[] Kinds(SkinnedMeshRenderer part, Mesh mesh)
        {
            var kinds = new FaceKind[mesh.vertexCount];
            var materials = part.sharedMaterials;
            for (int s = 0; s < mesh.subMeshCount && s < materials.Length; s++)
            {
                var kind = (materials[s] ? materials[s].name : "") switch
                {
                    "EyeWhite" => FaceKind.White, "Pupil" => FaceKind.Pupil, "Skin" => FaceKind.Lid, "Hair" => FaceKind.Brow,
                    "MouthDark" => FaceKind.Lips, "Teeth" or "GoldTooth" => FaceKind.Tooth, _ => FaceKind.Other
                };
                foreach (int i in mesh.GetIndices(s)) kinds[i] = kind;
            }
            return kinds;
        }

        private static void Add(Mesh mesh, FaceShape shape, Matrix4x4 back)
        {
            for (int f = 0; f < shape.At.Length; f++)
                mesh.AddBlendShapeFrame(shape.Name, shape.At[f], Array.ConvertAll(shape.Move[f], back.MultiplyVector), null, null);
        }

        // The mouth, the head and the beards keep their vertices.
        private Made MakeSkin(SkinnedMeshRenderer part, Mesh source, bool lips)
        {
            var to = Place(part);
            var points = In(source.vertices, to);
            var mesh = Object.Instantiate(source);
            mesh.name = source.name;
            var back = to.inverse;
            if (lips)
                foreach (var shape in FaceShapes.Mouth(points, Kinds(part, source))) Add(mesh, shape, back);
            else Add(mesh, FaceShapes.Chin(points), back);
            return new Made { Mesh = mesh };
        }

        // The eyes get new eyelids, so their mesh is put together again.
        private Made MakeEyes(SkinnedMeshRenderer part, Mesh source, bool big)
        {
            var to = Place(part);
            var back = to.inverse;
            var points = In(source.vertices, to);
            var kinds = Kinds(part, source);
            var eyes = FaceShapes.Look(points, kinds);
            if (eyes == null) return new Made { Mesh = source };
            int old = points.Length, all = eyes.Points.Length, white = Array.IndexOf(kinds, FaceKind.White);

            // Growing the head moves every point away from one middle. An eyelid slides along its eye, which a second
            // blend shape on top could not follow, so big heads have eyes of their own, made in the big size.
            int growing = source.GetBlendShapeIndex("BigHead");
            var grown = new Vector3[old];
            if (growing >= 0) source.GetBlendShapeFrameVertices(growing, source.GetBlendShapeFrameCount(growing) - 1, grown, null, null);
            float size = big && growing >= 0 ? BigHead : 1f;
            var shift = to.MultiplyVector(grown[white]);
            var place = Array.ConvertAll(eyes.Points, p => size == 1f ? p : p + shift + (p - points[white]) * (BigHead - 1f));

            var mesh = new Mesh { name = source.name };
            mesh.vertices = In(place, back);
            var normals = new Vector3[all];
            Array.Copy(source.normals, normals, old);
            for (int i = old; i < all; i++) normals[i] = back.MultiplyVector(eyes.Normals[i - old]).normalized;
            mesh.normals = normals;
            var weights = new BoneWeight[all];
            Array.Copy(source.boneWeights, weights, old);
            for (int i = old; i < all; i++) weights[i] = weights[white];
            mesh.boneWeights = weights;
            mesh.bindposes = source.bindposes;
            mesh.subMeshCount = source.subMeshCount + 2;
            for (int s = 0; s < source.subMeshCount; s++)
            {
                var triangles = source.GetTriangles(s);
                // The new lids take the place of the ones that cannot move.
                if (triangles.Length > 0 && kinds[triangles[0]] == FaceKind.Lid) triangles = Array.Empty<int>();
                mesh.SetTriangles(triangles, s);
            }
            // A mirrored part would turn the lids inside out.
            bool turned = to.determinant < 0f;
            mesh.SetTriangles(Wound(eyes.Skin, turned), source.subMeshCount);
            mesh.SetTriangles(Wound(eyes.Line, turned), source.subMeshCount + 1);
            mesh.RecalculateBounds();

            var delta = new Vector3[old];
            for (int i = 0; i < source.blendShapeCount; i++)
                for (int f = 0; f < source.GetBlendShapeFrameCount(i); f++)
                {
                    source.GetBlendShapeFrameVertices(i, f, delta, null, null);
                    var move = new Vector3[all];
                    if (i != growing) Array.Copy(delta, move, old);
                    else if (!big)
                        for (int v = 0; v < all; v++)
                            move[v] = back.MultiplyVector(shift + (eyes.Points[v] - points[white]) * (BigHead - 1f));
                    mesh.AddBlendShapeFrame(source.GetBlendShapeName(i), source.GetBlendShapeFrameWeight(i, f), move, null, null);
                }
            var scaled = back * Matrix4x4.Scale(Vector3.one * size);
            foreach (var shape in eyes.Shapes) Add(mesh, shape, scaled);
            return new Made { Mesh = mesh, Rest = eyes.Rest };
        }

        private static int[] Wound(List<int> triangles, bool turned)
        {
            var result = triangles.ToArray();
            if (turned)
                for (int i = 0; i < result.Length; i += 3) (result[i + 1], result[i + 2]) = (result[i + 2], result[i + 1]);
            return result;
        }
    }
}
