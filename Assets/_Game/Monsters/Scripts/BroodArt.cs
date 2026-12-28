using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Monsters
{
    // Imported swarm assets are shared. Only the local treatment meshes and material are transient.
    internal sealed class BroodArt
    {
        private readonly Material shell;
        internal readonly Mesh rim, tooth, arm, distant;
        internal readonly Mesh[] spider;
        private readonly List<Vector3> vertices = new();
        private readonly List<Color> colors = new();
        private readonly List<int> indices = new();
        private static readonly Color Ink = new(.028f,.018f,.04f,0), Wine = new(.18f,.035f,.04f,0),
            Brass = new(.52f,.205f,.045f,.06f), Eye = new(1,.105f,.012f,1),
            Bone = new(.96f,.71f,.31f,.42f), Slate = new(.145f,.12f,.135f,0);

        internal BroodArt(SpiderColony colony)
        {
            shell = new Material(colony.broodShader) { enableInstancing = true };
            spider = colony.stride;
            distant = colony.distant;
            rim = colony.hollow;
            Oval(Vector3.zero, new Vector3(.042f,.012f,.038f), Wine, 9);
            Oval(Vector3.up * .01f, new Vector3(.024f,.009f,.023f), Eye, 7);
            var joint = new Vector3(.012f,.05f,0);
            Rod(Vector3.zero, joint, .017f,.012f, Bone);
            Rod(joint, new Vector3(-.011f,.082f,0), .012f,.001f, Bone);
            tooth = Build("Curved fang");
            var elbow = new Vector3(-.32f,-.2f,-.22f);
            var wrist = new Vector3(0,0,.24f);
            Rod(elbow,new Vector3(0,0,-.19f),.086f,.078f,Slate);
            Rod(new Vector3(0,0,-.19f),wrist,.081f,.056f,new Color(.16f,.21f,.225f,.09f));
            for (int i = 0; i < 2; i++)
                Rod(new Vector3(0,0,-.225f + .41f*i),new Vector3(0,0,-.185f + .41f*i),.087f-.019f*i,.084f-.019f*i,Brass);
            Oval(new Vector3(0,0,.31f),new Vector3(.068f,.047f,.09f),Slate);
            for (int i = 0; i < 4; i++)
            {
                var a = new Vector3((i-1.5f)*.03f,0,.35f);
                Rod(a,a + new Vector3(.004f*i,-.028f,.079f-.009f*Mathf.Abs(i-1)),.018f,.012f,Ink);
            }
            Rod(new Vector3(.04f,0,.28f),new Vector3(.088f,.024f,.347f),.025f,.016f,Slate);
            arm = Build("Miner glove and sleeve");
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
            Object.Destroy(shell); Object.Destroy(tooth); Object.Destroy(arm);
        }
    }
}
