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

        // Canine skull and jaw sections run along the muzzle, with independent
        // width, height and centre line (z, y, half-width, half-height).
        internal void Snout(Color top,Color underside,params Vector4[] rings)
        {
            const int n=24;
            int start=vertices.Count;
            for(int i=0;i<rings.Length;i++)
            {
                var r=rings[i];
                for(int j=0;j<n;j++)
                {
                    float a=2*PI*j/n, y=-Sin(a);
                    vertices.Add(new Vector3(Cos(a)*r.z,r.y+y*r.w,r.x));
                    colors.Add(Color.Lerp(underside,top,SmoothStep(0,1,.50f+.86f*y)));
                    if(i==0) continue;
                    int b=start+i*n+j, c=start+i*n+(j+1)%n;
                    indices.Add(b-n); indices.Add(b); indices.Add(c);
                    indices.Add(b-n); indices.Add(c); indices.Add(c-n);
                }
            }
        }

        // A folded, tapered lock with a dark root and sun-bleached tip.
        internal void Lock(Vector3 root,Vector3 tip,Vector3 outward,float width,Color color)
        {
            var side=Vector3.Cross(tip-root,outward).normalized*width;
            var middle=Vector3.Lerp(root,tip,.45f)+outward*width*.55f;
            int b=vertices.Count;
            vertices.Add(root-side);
            vertices.Add(root+side);
            vertices.Add(middle-side*.74f);
            vertices.Add(middle+outward*width*.39f);
            vertices.Add(middle+side*.74f);
            vertices.Add(tip);
            colors.Add(color*.46f); colors.Add(color*.46f);
            colors.Add(color*.81f); colors.Add(color);
            colors.Add(color*.81f); colors.Add(color*1.28f);
            void Tri(int i,int j,int k) { indices.Add(b+i); indices.Add(b+j); indices.Add(b+k); }
            Tri(0,2,3); Tri(0,3,1); Tri(1,3,4); Tri(2,5,3); Tri(3,5,4);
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
