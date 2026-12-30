using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace MineYourBusiness.Monsters
{
    // Batches sculpted sections per articulated bone. Vertex alpha is bioluminescence.
    internal sealed class BriarCarver
    {
        private readonly List<Vector3> vertices = new();
        private readonly List<Color> colors = new();
        private readonly List<int> indices = new();
        internal static Color Dye(int rgb,float glow=0) =>
            new Color((rgb>>16)/255f,((rgb>>8)&255)/255f,(rgb&255)/255f,glow).linear;

        internal void Oval(Vector3 center,Vector3 size, Color dye,float roll=0,int n=12)
        {
            var axis = Quaternion.Euler(0,0,roll);
            var rings = new Vector3[n/2+1];
            for (int i=0;i<rings.Length;i++)
            {
                float a = PI*(i*2f/n-.5f);
                rings[i] = new Vector3(0,Sin(a)*size.y,Max(.002f,Cos(a))*size.x);
            }
            Profile(center,axis,dye,size.z/size.x,n,rings);
        }

        // Each section is (side offset, height, radius). Elliptical sections allow a bent hat or haunch.
        internal void Profile(Vector3 origin,Quaternion q,Color dye,float depth,int n,params Vector3[] rings)
        {
            int start = vertices.Count;
            for (int i=0;i<rings.Length;i++)
            {
                var r = rings[i];
                for (int j=0;j<n;j++)
                {
                    float a = 2*PI*j/n;
                    float grain = Sin(a*5+i*.62f)*.045f + Cos(a*3)*.035f;
                    vertices.Add(origin + q*new Vector3(r.x+Cos(a)*r.z*(1+grain),r.y,Sin(a)*r.z*depth*(1+grain)));
                    float shade = (.64f+.39f*i/(rings.Length-1))*(1+grain*2);
                    colors.Add(new Color(dye.r*shade,dye.g*shade,dye.b*shade,dye.a));
                    if (i==0) continue;
                    int b=start+i*n+j, c=start+i*n+(j+1)%n;
                    indices.Add(b-n); indices.Add(b); indices.Add(c);
                    indices.Add(b-n); indices.Add(c); indices.Add(c-n);
                }
            }
        }

        internal void Spike(Vector3 root,Vector3 tip,float width,Color color,float curl=0)
        {
            var d = tip-root;
            var q = Quaternion.FromToRotation(Vector3.up,d);
            Profile(root,q,color,.84f,7,new(0,-width*.4f,.002f),new(0,0,width),
                new(curl,d.magnitude*.46f,width*.68f),new(0,d.magnitude,.001f));
        }

        internal Mesh Finish(Transform part,Material material)
        {
            var mesh = new Mesh { name = part.name };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
            vertices.Clear();
            indices.Clear();
            colors.Clear();
            return mesh;
        }
    }
}
