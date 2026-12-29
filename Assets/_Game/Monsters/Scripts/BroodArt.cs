using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Monsters
{
    // Imported swarm assets are shared. Only the local treatment meshes and material are transient.
    internal sealed class BroodArt
    {
        private readonly Material shell;
        internal readonly Mesh rim, tooth, distant;
        internal readonly Mesh[] spider;
        private readonly List<Vector3> vertices = new();
        private readonly List<Color> colors = new();
        private readonly List<int> indices = new();
        private static readonly Color Ink = new(.028f,.018f,.04f,0), Wine = new(.18f,.035f,.04f,0),
            Bone = new(.62f,.48f,.29f,0);

        internal BroodArt(SpiderColony colony)
        {
            shell = new Material(colony.broodShader) { enableInstancing = true };
            spider = colony.stride;
            distant = colony.distant;
            rim = colony.hollow;
            Oval(Vector3.zero, new Vector3(.042f,.012f,.038f), Wine, 9);
            Oval(Vector3.up * .01f, new Vector3(.024f,.009f,.023f), Ink, 7);
            var joint = new Vector3(.012f,.05f,0);
            Rod(Vector3.zero, joint, .017f,.012f, Bone);
            Rod(joint, new Vector3(-.011f,.082f,0), .012f,.001f, Bone);
            tooth = Build("Curved fang");
        }

        internal Transform Part(Transform parent, Mesh mesh)
        {
            var obj = new GameObject(mesh.name);
            obj.transform.SetParent(parent,false);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = shell;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return obj.transform;
        }

        private void Tri(Vector3 a, Vector3 b, Vector3 c, Color color)
        {
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            for (int i = 0; i < 3; i++) { colors.Add(color); indices.Add(indices.Count); }
        }

        private void Rod(Vector3 a, Vector3 b, float r, float end, Color color, int sides = 8)
        {
            var q = Quaternion.FromToRotation(Vector3.forward,(b-a).normalized);
            Vector3 D(int i) => q * (Quaternion.Euler(0,0,360f*i/sides) * Vector3.up);
            for (int i = 0; i < sides; i++)
            {
                var u = D(i); var v = D(i+1);
                Tri(a+u*r,a+v*r,b+u*end,color);
                Tri(b+u*end,a+v*r,b+v*end,color);
            }
        }

        private void Oval(Vector3 center, Vector3 size, Color color, int n = 7)
        {
            Vector3 At(int i,float y) => center + Vector3.Scale(size,
                Quaternion.Euler(0,360f*i/n,0) * new Vector3(Mathf.Sqrt(1-y*y),y,0));
            for (int i = 0; i < n; i++)
            {
                var a = At(i,-.4f); var b = At(i+1,-.4f); var c = At(i,.52f); var d = At(i+1,.52f);
                Tri(a,b,At(0,-1),color); Tri(c,d,At(0,1),color);
                Tri(a,c,b,color); Tri(b,c,d,color);
            }
        }

        private Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices); mesh.SetColors(colors); mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            vertices.Clear(); colors.Clear(); indices.Clear();
            return mesh;
        }

        internal void Dispose()
        {
            Object.Destroy(shell); Object.Destroy(tooth);
        }
    }
}
