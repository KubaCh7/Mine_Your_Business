using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;
using Phase = MineYourBusiness.Monsters.SkinwalkerMind.Phase;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Monsters
{
    // Geometry only. Neither the double nor the two remains acquire a controller or NetworkObject.
    internal sealed class SkinwalkerBody
    {
        private readonly Transform root, pale, spine, head, mouth;
        private readonly Transform[] hips = new Transform[2], knees = new Transform[2],
            arms = new Transform[2], elbows = new Transform[2];
        private readonly List<Mesh> owned = new();
        private Transform copy, wave, left, right;
        private ulong copied = ulong.MaxValue;
        private Vector3 previous;
        private float gait, speed, disguise;
        private readonly Material skin;

        private static Transform Joint(Transform parent, string name, float x = 0, float y = 0, float z = 0)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = new Vector3(x,y,z);
            return t;
        }

        // Elliptical sections with a separate forward displacement for the stooped spinal curve.
        private Transform Form(Transform parent, string name, Material mat, params (float y,float w,float d,float z)[] rows)
        {
            const int n = 12;
            var t = Joint(parent, name);
            var v = new Vector3[n * rows.Length];
            var triangles = new List<int>();
            for (int j = 0; j < rows.Length; j++)
            {
                var r = rows[j];
                for (int k = 0; k < n; k++)
                {
                    float a = k * 2 * Mathf.PI / n;
                    int i = j * n + k, b = j * n + (k+1)%n;
                    v[i] = new Vector3(Mathf.Sin(a)*r.w, r.y, r.z + Mathf.Cos(a)*r.d);
                    if (j == 0) continue;
                    triangles.Add(i-n); triangles.Add(b-n); triangles.Add(i);
                    triangles.Add(i); triangles.Add(b-n); triangles.Add(b);
                }
            }
            var mesh = new Mesh { name = name, vertices = v, triangles = triangles.ToArray() };
            mesh.RecalculateNormals();
            owned.Add(mesh);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            t.gameObject.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return t;
        }

        private Transform Bone(Transform p, string name, float length, float size, float depth)
            => Form(p, name, skin, (-length-.013f,0,0,0), (-length,size*.61f,depth*.61f,0),
                (-length*.46f,size*.82f,depth*.85f,-.015f), (-length*.16f,size,depth,0),
                (.008f,size*.8f,depth*.75f,0), (.04f,0,0,0));

        public SkinwalkerBody(Transform parent, Material material, Material glow, Material dark)
        {
            root = parent;
            previous = parent.position;
            skin = material;
            pale = Joint(root, "Pale");
            spine = Joint(pale, "Spine", 0, 1.09f);
            Form(spine, "Ribcage", skin, (-.17f,0,0,0),(-.08f,.165f,.125f,-.035f),
                (.04f,.144f,.095f,-.04f),(.21f,.102f,.083f,-.068f),(.36f,.15f,.12f,-.05f),
                (.49f,.193f,.15f,-.035f),(.60f,.213f,.13f,.008f),(.64f,.24f,.105f,.04f),
                (.70f,.094f,.08f,.095f),(.88f,.055f,.065f,.21f),(.90f,0,0,.21f));
            head = Joint(spine,"Head",0,.89f,.21f);
            Form(head,"Skull",skin,(-.145f,0,0,.073f),(-.117f,.057f,.069f,.057f),
                (-.06f,.079f,.084f,.034f),(-.018f,.108f,.117f,.015f),
                (.04f,.11f,.12f,0),(.09f,.114f,.127f,-.012f),(.154f,.091f,.1f,-.024f),
                (.19f,.048f,.047f,-.032f),(.195f,0,0,-.033f));
            mouth = Form(head,"Mouth",dark,(-.035f,0,0,0),(0,.049f,.009f,0),(.025f,0,0,0));
            mouth.localPosition = new Vector3(0,-.086f,.125f);
            Form(head,"Nose",skin,(-.052f,0,0,.153f),(-.042f,.019f,.019f,.14f),(.04f,0,0,.114f));
            for (int i=0; i<2; ++i)
            {
                int s = 2*i-1;
                var socket = Joint(head,"Socket",s*.047f,.018f,.108f);
                socket.localRotation = Quaternion.Euler(0,s*21,s*12);
                Form(socket,"Hollow",dark,(-.035f,0,0,0),(0,.045f,.017f,0),(.03f,0,0,0));
                Form(socket,"Eye",glow,(-.012f,0,0,.019f),(0,.021f,.012f,.02f),(.013f,0,0,.019f));
                hips[i] = Joint(pale,"Hip",s*.097f,1.08f);
                Bone(hips[i],"Thigh",.54f,.084f,.11f);
                knees[i] = Joint(hips[i],"Knee",0,-.54f);
                Bone(knees[i],"Shin",.47f,.056f,.069f);
                Form(knees[i],"Foot",skin,(-.543f,0,0,.05f),(-.53f,.062f,.142f,.08f),
                    (-.49f,.061f,.13f,.07f),(-.446f,.045f,.062f,0),(-.426f,0,0,0));
                arms[i] = Joint(spine,"Shoulder",s*.216f,.602f,.045f);
                Bone(arms[i],"Upper arm",.485f,.066f,.078f);
                elbows[i] = Joint(arms[i],"Elbow",0,-.48f);
                Bone(elbows[i],"Forearm",.46f,.051f,.059f);
                var palm = Joint(elbows[i],"Palm",0,-.455f);
                Bone(palm,"Hand",.128f,.042f,.063f);
                for (int f=0; f<5; ++f)
                {
                    var finger = Joint(palm,"Finger",f==4 ? -.027f*s : 0,f==4 ? -.049f : -.112f,(f-1.6f)*.023f);
                    finger.localRotation = Quaternion.Euler(10-7*f,0,s*(f==4 ? -26 : -6));
                    Bone(finger,"Phalanx",.15f-.015f*Mathf.Abs(f-1),.012f,.013f);
                }
            }
        }

        private static Transform Miner(ulong id)
        {
            foreach (var p in PlayerRegistry.All)
                if (p.ClientId == id && p.Body) return p.Body.Find("Miner");
            return null;
        }

        private static void CopyPart(MeshFilter part, Transform miner, Transform parent)
        {
            if (!part.sharedMesh || !part.TryGetComponent<MeshRenderer>(out var renderer)) return;
            Vector3 local = miner.InverseTransformPoint(part.transform.position);
            var node = Joint(parent, part.name);
            node.localPosition = local - parent.localPosition;
            node.localRotation = Quaternion.Inverse(miner.rotation) * part.transform.rotation;
            node.localScale = part.transform.lossyScale;
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = part.sharedMesh;
            node.gameObject.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
        }

        private void Dress(ulong id)
        {
            var miner = Miner(id);
            if (!miner) return;
            if (copy) Object.Destroy(copy.gameObject);
            copied = id;
            copy = Joint(root,"Borrowed coat");
            wave = Joint(copy,"Wave",.335f,1.31f);
            right = Joint(copy,"Right",.145f,.78f);
            left = Joint(copy,"Left",-.145f,.78f);
            var still = Joint(copy,"Torso");
            foreach (var part in miner.GetComponentsInChildren<MeshFilter>(true))
            {
                float x = miner.InverseTransformPoint(part.transform.position).x;
                bool leg = part.name is "Boot" or "Leg";
                bool arm = x > 0 && (part.name is "Glove" or "Sleeve");
                CopyPart(part, miner, leg ? x > 0 ? right : left : arm ? wave : still);
            }
        }

        internal static void Split(ulong id, Vector3 pos, Quaternion facing)
        {
            var miner = Miner(id);
            if (!miner) return;
            for (int i=0; i<2; ++i)
            {
                bool upper = i == 1;
                var piece = Joint(null,upper ? "Torn jacket" : "Torn boots");
                piece.SetPositionAndRotation(pos, facing);
                var pivot = Joint(piece, "Half");
                foreach (var part in miner.GetComponentsInChildren<MeshFilter>(true))
                    if (upper != (part.name is "Boot" or "Leg")) CopyPart(part, miner, pivot);
                var box = piece.gameObject.AddComponent<BoxCollider>();
                box.center = Vector3.up * (upper ? 1.24f : .385f);
                box.size = new Vector3(.5f, upper ? .94f : .74f,.38f);
                piece.gameObject.layer = 2;
                var rb = piece.gameObject.AddComponent<Rigidbody>();
                rb.mass = upper ? 33 : 25;
                rb.linearVelocity = facing * new Vector3(upper ? 2.4f : -2.4f,upper ? 2 : 1,.4f);
                rb.angularVelocity = new Vector3(3,1,upper ? -5 : 5);
                Object.Destroy(piece.gameObject, 9);
            }
        }

        internal void Pose(Phase state, float age, ulong id, SkinwalkerSettings rules)
        {
            float dt = Time.deltaTime;
            float travel = Vector3.Distance(previous,root.position);
            previous = root.position;
            gait += travel * 4.3f;
            speed = Mathf.MoveTowards(speed, Mathf.Clamp01(travel / Mathf.Max(.001f,dt*1.7f)),dt*6);
            float step = Mathf.Sin(gait)*speed;
            if (id != ulong.MaxValue && copied != id) Dress(id);
            float goal = state == Phase.Change ? Mathf.SmoothStep(0,1,age/rules.changeSeconds) :
                state == Phase.Beckon ? 1 : 0;
            disguise = Mathf.MoveTowards(disguise,goal,dt*(goal > disguise ? 2 : 1.6f/rules.revealSeconds));
            float blend = copy ? disguise : 0;
            if (copy)
            {
                copy.gameObject.SetActive(blend > .04f);
                copy.localScale = new Vector3(blend, .9f+.1f*blend, blend);
                wave.localRotation = Quaternion.Euler(-71-34*Mathf.Sin(age*5.7f),0,17);
                left.localRotation = Quaternion.Euler(23*step,0,0);
                right.localRotation = Quaternion.Euler(-23*step,0,0);
            }
            pale.gameObject.SetActive(blend < .995f);
            if (!pale.gameObject.activeSelf) return;
            float breath = Mathf.Sin(Time.time*3.1f);
            float reach = state == Phase.Seize ? 1 : state == Phase.Reveal ? Mathf.Clamp01(age/rules.revealSeconds) : 0;
            float recoil = state == Phase.Tear ? Mathf.Clamp01(1-age*1.4f) : 0;
            pale.localScale = new Vector3(1-.94f*blend,1-.21f*blend,1-.92f*blend);
            pale.localPosition = Vector3.down * (.034f + .036f*Mathf.Abs(step));
            spine.localRotation = Quaternion.Euler(13+breath*1.8f+reach*5-22*recoil,0,step*4);
            head.localRotation = Quaternion.Euler(-16+breath*2, 7*Mathf.Sin(Time.time*1.49f),-9+5*breath);
            mouth.localScale = new Vector3(1,.17f+reach*1.3f+recoil,1);
            for (int i=0; i<2; ++i)
            {
                int side = i*2-1;
                hips[i].localRotation = Quaternion.Euler(-14+side*step*26,0,side*3);
                knees[i].localRotation = Quaternion.Euler(24+Mathf.Max(0,side*step)*26,0,0);
                arms[i].localRotation = Quaternion.Euler(9-side*step*24-reach*100,0,side*(7+recoil*84));
                elbows[i].localRotation = Quaternion.Euler(-25+breath*4-reach*9,0,-side*5);
            }
        }

        internal void Dispose()
        {
            foreach (var mesh in owned) Object.Destroy(mesh);
            if (pale) Object.Destroy(pale.gameObject);
            if (copy) Object.Destroy(copy.gameObject);
        }
    }
}
