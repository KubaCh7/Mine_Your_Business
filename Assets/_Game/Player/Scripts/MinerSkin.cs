using System;
using System.Collections.Generic;
using CaveTest;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Player
{
    // Finds places on the surface a wardrobe miner really shows, whatever it wears: a ray against its clothes and skin
    // in the pose of this moment. The place belongs to a bone and moves with it afterwards.
    // It bakes every visible part, so ask once and keep the answer, not every frame.
    internal sealed class MinerSkin
    {
        internal struct Spot
        {
            public Transform Bone;
            public Vector3 Point, Normal;      // in the space of the bone
            public bool Found => Bone;
            public Vector3 World => Bone.TransformPoint(Point);
            public Vector3 Out => Bone.TransformDirection(Normal);
        }

        private readonly struct Part
        {
            public readonly Vector3[] Points;
            public readonly int[] Triangles;
            public readonly BoneWeight[] Weights;
            public readonly Transform[] Bones;

            public Part(SkinnedMeshRenderer source, Mesh baked)
            {
                source.BakeMesh(baked, true);
                Points = baked.vertices;
                var place = source.transform.localToWorldMatrix;
                for (int i = 0; i < Points.Length; i++) Points[i] = place.MultiplyPoint3x4(Points[i]);
                Triangles = baked.triangles;
                Weights = source.sharedMesh.boneWeights;
                Bones = source.bones;
            }
        }

        private readonly List<Part> parts = new();

        internal MinerSkin(Miner miner)
        {
            var baked = new Mesh { name = "Miner skin" };
            foreach (var part in miner.parts)
            {
                if (part.forceRenderingOff || !part.enabled || !part.gameObject.activeInHierarchy || !part.sharedMesh || !part.sharedMesh.isReadable) continue;
                parts.Add(new Part(part, baked));
            }
            Object.Destroy(baked);
        }

        // The first surface on the ray whose bone is wanted. Both sides of a triangle count.
        internal Spot Hit(Vector3 from, Vector3 direction, float length, Predicate<Transform> wanted = null)
        {
            var spot = default(Spot);
            direction.Normalize();
            foreach (var part in parts)
                for (int i = 0; i < part.Triangles.Length; i += 3)
                {
                    int a = part.Triangles[i];
                    Vector3 p = part.Points[a], u = part.Points[part.Triangles[i + 1]] - p, v = part.Points[part.Triangles[i + 2]] - p;
                    var across = Vector3.Cross(direction, v);
                    float volume = Vector3.Dot(u, across);
                    if (volume > -1e-12f && volume < 1e-12f) continue;
                    var offset = from - p;
                    float x = Vector3.Dot(offset, across) / volume;
                    if (x < 0f || x > 1f) continue;
                    var other = Vector3.Cross(offset, u);
                    float y = Vector3.Dot(direction, other) / volume;
                    if (y < 0f || x + y > 1f) continue;
                    float away = Vector3.Dot(v, other) / volume;
                    if (away < 0f || away >= length) continue;
                    var bone = part.Bones[Strongest(part.Weights[a])];
                    if (!bone || wanted != null && !wanted(bone)) continue;
                    length = away;
                    var normal = Vector3.Cross(u, v).normalized;
                    if (Vector3.Dot(normal, direction) > 0f) normal = -normal;
                    spot = new Spot
                    {
                        Bone = bone, Point = bone.InverseTransformPoint(from + direction * away), Normal = bone.InverseTransformDirection(normal)
                    };
                }
            return spot;
        }

        private static int Strongest(BoneWeight w)
        {
            int bone = w.boneIndex0;
            float most = w.weight0;
            if (w.weight1 > most) { bone = w.boneIndex1; most = w.weight1; }
            if (w.weight2 > most) { bone = w.boneIndex2; most = w.weight2; }
            return w.weight3 > most ? w.boneIndex3 : bone;
        }
    }
}
