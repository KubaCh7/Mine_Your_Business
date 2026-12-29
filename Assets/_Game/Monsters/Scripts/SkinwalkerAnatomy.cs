using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    public sealed partial class Skinwalker
    {
        public static readonly Vector3 JawHinge = new(0,-.031f,.005f);
    }

    internal sealed partial class SkinwalkerBody
    {
        private readonly Transform lung, heart, nape;
        private readonly Transform[] feet = new Transform[2], wrists = new Transform[2];
        private readonly Transform[] tips = new Transform[10];
        private readonly Dictionary<string,Mesh> sections = new();
        private readonly Material tissue;
        private readonly List<Renderer> near = new(), far = new();

        // Shared imported geometry, one material for all anatomical details except the eyes.
        private Transform Attach(Transform parent, string part, Material overrideMaterial = null)
        {
            var t = Joint(parent,part);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = sections[part];
            var renderer = t.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = overrideMaterial ? overrideMaterial : tissue;
            if (sections.TryGetValue(part+"_Far",out var reduced))
            {
                var low = Joint(t,"Far");
                low.gameObject.AddComponent<MeshFilter>().sharedMesh = reduced;
                var proxy = low.gameObject.AddComponent<MeshRenderer>();
                proxy.sharedMaterial = renderer.sharedMaterial;
                near.Add(renderer);
                far.Add(proxy);
            }
            return t;
        }

        private SkinnedMeshRenderer Articulate(string section, Transform parent, Transform joint, Bounds bounds)
        {
            var surface=Joint(parent,section).gameObject.AddComponent<SkinnedMeshRenderer>();
            surface.sharedMesh=sections[section];
            surface.sharedMaterial=tissue;
            surface.bones=new[] { parent,joint };
            surface.rootBone=parent;
            surface.localBounds=bounds;
            return surface;
        }

        public SkinwalkerBody(Transform parent, Material glow)
        {
            root = parent;
            previous = parent.position;
            tissue = Resources.Load<Material>("GauntSkin");
            var model = Resources.Load<GameObject>("Gaunt");
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
                sections.Add(filter.name,filter.sharedMesh);
            pale = Joint(root,"Pale");
            spine = Joint(pale,"Spine",0,1.49f);
            nape=Joint(spine,"Nape");
            var trunkBounds=new Bounds(new Vector3(0,1,.28f),new Vector3(2.15f,2.7f,1.56f));
            near.Add(Articulate("Back",spine,nape,trunkBounds));
            far.Add(Articulate("Back_Far",spine,nape,trunkBounds));
            lung = Attach(spine,"Pleura");
            lung.localPosition = new Vector3(-.066f,.829f,.113f);
            head = Joint(spine,"Head",0,1.049f,.779f);
            mouth = Joint(head,"Hinge");
            mouth.localPosition = Skinwalker.JawHinge;
            var faceBounds=new Bounds(Vector3.down*.03f, new Vector3(.5f,.57f,.55f));
            near.Add(Articulate("Cranium",head,mouth,faceBounds));
            far.Add(Articulate("Cranium_Far",head,mouth,faceBounds));
            Attach(head,"Glints",glow);
            Attach(mouth,"Jaw").localPosition = -mouth.localPosition;

            for (int i=0; i<2; ++i)
            {
                int s = 2*i-1;
                hips[i] = Joint(pale,"Hip",s*.103f,1.49f);
                Attach(hips[i],"Femur");
                knees[i] = Joint(hips[i],"Knee",0,-.745f);
                Attach(knees[i],"Tibia");
                feet[i] = Joint(knees[i],"Ankle",0,-.715f);
                Attach(feet[i],"Heel");
                arms[i] = Joint(spine,"Shoulder",s*.261f,1.132f,.152f);
                Attach(arms[i],"Brachium");
                elbows[i] = Joint(arms[i],"Elbow",0,-.69f);
                Attach(elbows[i],"Radius");
                var palm = wrists[i] = Joint(elbows[i],"Palm",0,-.646f);
                Attach(palm,"Palm");
                for (int f=0; f<5; ++f)
                {
                    bool thumb=f==4;
                    var finger = Joint(palm,"Finger",thumb ? -.027f*s : 0,thumb ? -.052f : -.136f,(f-1.6f)*.028f);
                    finger.localRotation = Quaternion.Euler(10-7*f,0,s*(thumb ? -26 : -6));
                    float length = .131f-.015f*Mathf.Abs(f-1);
                    Attach(finger,"Digit").localScale = new Vector3(1,length/.129f,1);
                    var tip=tips[5*i+f]=Joint(finger,"Tip",0,-length);
                    Attach(tip,"Nail").localScale = new Vector3(s,1,1);
                }
            }
            heart = Joint(wrists[1],"Heart",-.061f,-.15f,-.015f);
            Attach(heart,"HeartMuscle");
            heart.gameObject.SetActive(false);
            var lod = pale.gameObject.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(.245f,near.ToArray()), new LOD(.001f,far.ToArray()) });
            lod.localReferencePoint = new Vector3(0,1.44f,.24f);
            lod.size = 2.92f;
        }

        internal void Extract()
        {
            if (heart) heart.gameObject.SetActive(true);
        }
    }
}
