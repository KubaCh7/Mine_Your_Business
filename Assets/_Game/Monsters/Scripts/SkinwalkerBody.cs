using MineYourBusiness.Core;
using MineYourBusiness.Player;
using UnityEngine;
using Phase = MineYourBusiness.Monsters.SkinwalkerMind.Phase;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Monsters
{
    // Geometry only. Neither the double nor the two remains acquire a controller or NetworkObject.
    internal sealed partial class SkinwalkerBody
    {
        private readonly Transform root, pale, spine, head, mouth;
        private readonly Transform[] hips = new Transform[2], knees = new Transform[2],
            arms = new Transform[2], elbows = new Transform[2];
        private Transform copy, wave, leftArm, left, right, helmet;
        private ulong copied = ulong.MaxValue;
        private Vector3 previous;
        private float gait, speed, disguise;

        private static Transform Joint(Transform parent, string name, float x = 0, float y = 0, float z = 0)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = new Vector3(x,y,z);
            return t;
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
            var replica = node.gameObject.AddComponent<MeshRenderer>();
            replica.sharedMaterials = renderer.sharedMaterials;
            if (renderer.HasPropertyBlock())
            {
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                replica.SetPropertyBlock(block);
            }
        }

        private void Dress(ulong id)
        {
            var miner = Miner(id);
            if (!miner) return;
            if (copy) Object.Destroy(copy.gameObject);
            copied = id;
            copy = Joint(root,"Borrowed coat");
            wave = Joint(copy,"Wave",.335f,1.31f);
            leftArm = Joint(copy,"Other arm",-.335f,1.31f);
            helmet = Joint(copy,"Glance",0,1.35f);
            right = Joint(copy,"Right",.145f,.78f);
            left = Joint(copy,"Left",-.145f,.78f);
            var still = Joint(copy,"Torso");
            foreach (var part in miner.GetComponentsInChildren<MeshFilter>(true))
            {
                float x = miner.InverseTransformPoint(part.transform.position).x;
                bool leg = part.name is "Boot" or "Leg";
                bool arm = part.name is "Glove" or "Sleeve";
                bool skull = part.name is "Helmet" or "Goggles" or "Head" or "Brim";
                if (part.GetComponent<Renderer>() is not MeshRenderer renderer || !renderer.enabled) continue;
                CopyPart(part, miner, leg ? x > 0 ? right : left : arm ? x > 0 ? wave : leftArm : skull ? helmet : still);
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

        internal void Pose(Phase state, float age, ulong id, SkinwalkerSettings rules, Vector4 stance, PlayerHealth captive = null)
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
            if (state == Phase.Seize) disguise = 0;
            float blend = copy ? disguise : 0;
            if (state==Phase.Reveal) blend=Mathf.Min(.74f,blend);
            if (copy)
            {
                copy.gameObject.SetActive(blend > .04f && state!=Phase.Reveal);
                copy.localScale = new Vector3(blend, .9f+.1f*blend, blend);
                float call = Mathf.SmoothStep(0,1,age/.48f)*Mathf.SmoothStep(0,1,(2.75f-age)/.7f);
                wave.localRotation = Quaternion.Euler(Mathf.Lerp(21*step,-78-29*Mathf.Sin(age*6.7f),call),0,16*call);
                leftArm.localRotation = Quaternion.Euler(-21*step,0,-3);
                helmet.localRotation = Quaternion.Euler(3*step,Mathf.Clamp(stance.w,-34,34),-3*call);
                copy.localPosition = Vector3.up*(.028f*Mathf.Abs(step));
                left.localRotation = Quaternion.Euler(23*step,0,0);
                right.localRotation = Quaternion.Euler(-23*step,0,0);
            }
            pale.gameObject.SetActive(blend < .995f);
            if (!pale.gameObject.activeSelf) return;
            float breath = Mathf.Sin(Time.time*2.35f);
            float reach = state == Phase.Seize ? 1 : state == Phase.Reveal ? Mathf.Clamp01(age/rules.revealSeconds) : 0;
            float recoil = state == Phase.Tear ? Mathf.Clamp01(1-age*1.4f) : 0;
            // Negative lift is a top-edge peek, positive lift a ceiling perch.
            float rise=Mathf.Abs(stance.y);
            float over=Mathf.Clamp01(-stance.y/.78f);
            float climb=Mathf.SmoothStep(0,1,stance.y/.85f);
            float slam = captive ? captive.SlamTime : 0;
            float impact = captive ? captive.SlamDrop : 0;
            float scare = PlayerHealth.Ease(.73f, .81f, slam);
            if (captive) reach = captive.ArmReach;
            float pull = state == Phase.Seize && id == ulong.MaxValue ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(.46f,.94f,age/rules.breakSeconds)) : 0;
            if (heart) heart.gameObject.SetActive(id == ulong.MaxValue && (pull>.13f || (state==Phase.Tear && age<2.6f)));
            float lean = stance.x;
            float scuttle = state == Phase.Retreat ? speed : 0;
            float bob = .038f*Mathf.Abs(step);
            float tuck = climb*.16f+scuttle*.12f + impact*.72f;
            float liftBody=Mathf.Max(0,rise-over*.78f);
            float squat = (1-blend*.28f);
            pale.localScale = new Vector3(1-.8f*blend,squat,1-.78f*blend);
            pale.localPosition = Vector3.down*(bob+tuck) + Vector3.up*liftBody;
            // Leave room between the folded rib cage and the victim's camera.
            float back = captive ? Mathf.Max(0, 1.55f - Vector3.Dot(captive.SlamOrigin-root.position,root.forward)) * impact : 0;
            pale.localPosition -= Vector3.forward * back;
            spine.localRotation = Quaternion.Euler(1+breath*1.8f+reach*(captive ? 9 : 23)+impact*39+scuttle*9-19*recoil,
                3*step,2*step);
            // Move the cranium and the skinned end of the neck together. Shoulders,
            // hands and feet stay on the concealed side of the silhouette.
            nape.localPosition=new Vector3(.745f*lean,.78f*over-.075f*Mathf.Abs(lean),-.048f*lean*lean);
            head.localPosition=new Vector3(0,1.049f,.779f)+nape.localPosition;
            head.localRotation = Quaternion.Euler(stance.z+2*breath+reach*6,stance.w,
                -6+breath*4-37*lean);
            if (captive)
            {
                // Both hands track the temples. Fold over the victim, pause, then snap forward.
                Vector3 skull = captive.SlamHead;
                float high = PlayerHealth.Ease(.12f, .41f, slam) - impact;
                Vector3 above = root.position + root.forward * .50f + Vector3.up * (2.24f + high*.41f);
                Vector3 low = skull - root.forward * (.38f - .14f*scare) + Vector3.up * (.74f - .405f*scare);
                head.position = Vector3.Lerp(head.position, Vector3.Lerp(above, low, impact), reach);
                nape.localPosition = head.localPosition - new Vector3(0,1.049f,.779f);
                Quaternion look = Quaternion.LookRotation(skull - head.position, root.up);
                head.rotation = Quaternion.Slerp(head.rotation, look * Quaternion.Euler(0,0,-8+11*scare), reach);
            }
            lung.localScale = Vector3.one*(1+.067f*breath);
            mouth.localRotation = Quaternion.Euler(2+breath*1.6f+reach*19+recoil*11+scare*18,0,2.4f+reach*3);
            heart.localScale = Vector3.one*(1+.044f*Mathf.Max(0,Mathf.Sin(Time.time*11)));
            for (int i=0; i<2; ++i)
            {
                int s = i*2-1;
                float stride = s*step;
                float swing = Mathf.Max(0,s*Mathf.Cos(gait))*speed;
                float lift = swing*(.14f+scuttle*.12f);
                Vector3 ankle = new Vector3(s*(.126f+climb*.24f)-.15f*lean,
                    .081f+lift+bob+tuck+climb*(.57f+.13f*s),.339f*stride-.025f-climb*(.72f+.068f*s*Mathf.Sin(stance.y*8)));
                ankle=Vector3.Lerp(ankle,new Vector3(s*.23f,.45f+s*.14f,.67f),Mathf.Clamp01(liftBody/.44f)*over);
                ankle.z += back;
                Solve(hips[i], knees[i], pale.TransformPoint(ankle), pale.forward + pale.right*(s*(.19f+climb*.82f)),
                    .745f,.715f);
                feet[i].rotation = pale.rotation*Quaternion.Euler(24*swing+climb*59,8*s,0);
                float spread = .327f+.055f*breath+.54f*recoil-.106f*Mathf.Abs(lean);
                Vector3 hand = new Vector3(s*spread,.976f+.09f*s*step,.291f-.34f*stride);
                hand = Vector3.Lerp(hand,new Vector3(s*.185f,1.33f-.17f*s,1.27f),reach);
                if (i==1) hand = Vector3.Lerp(hand,new Vector3(.43f,1.82f,.91f),Mathf.Max(pull,recoil));
                hand = Vector3.Lerp(hand,new Vector3(s*.66f,2.83f+tuck,-.075f-.09f*s),climb);
                hand=Vector3.Lerp(hand,new Vector3(s*.27f,2.52f+.09f*s,.91f),over);
                Vector3 wrist = pale.TransformPoint(hand);
                if (captive)
                    wrist = Vector3.Lerp(wrist, captive.SlamHead + root.right*(s*.185f) - root.forward*.11f, reach);
                Solve(arms[i],elbows[i],wrist,
                    pale.right*(s*(.54f+climb-.4f*Mathf.Abs(lean))) - pale.forward*(1-climb) + pale.up*climb,.69f,.646f);
                wrists[i].rotation=pale.rotation*Quaternion.Euler(-14-reach*86-climb*85-over*124,0,s*(6+climb*37));
                for (int j=0;j<5;j++)
                    tips[5*i+j].localRotation=Quaternion.Euler(0,0,-s*(10+reach*38+6*Mathf.Sin(3*Time.time+j)));
            }
        }

        // Two-link limb with a stable bend plane, keeping ankles on the ground during the support stroke.
        private static void Solve(Transform upper, Transform lower, Vector3 end, Vector3 pole, float a, float b)
        {
            Vector3 start=upper.position, axis=(end-start).normalized;
            float distance=Mathf.Clamp((end-start).magnitude,Mathf.Abs(a-b)+.002f,a+b-.002f);
            float along=(a*a+distance*distance-b*b)/(2*distance);
            Vector3 outward=Vector3.ProjectOnPlane(pole,axis).normalized;
            Vector3 mid=start+axis*along+outward*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
            upper.rotation=Quaternion.FromToRotation(Vector3.down,mid-start);
            lower.rotation=Quaternion.FromToRotation(Vector3.down,start+axis*distance-mid);
        }

        internal const int ProbeCount=17;
        internal Vector3 Probe(int index)
        {
            int side=index&1;
            return (index/2) switch
            {
                0 => arms[side].position+root.right*(side==0?-.11f:.11f),
                1 => elbows[side].position,
                2 => wrists[side].position,
                3 => tips[side*5+1].position,
                4 => hips[side].position,
                5 => knees[side].position,
                6 => feet[side].position,
                7 => spine.TransformPoint(new Vector3(side==0?-.16f:.16f,1.29f,.22f)),
                _ => spine.TransformPoint(new Vector3(0,1.4f,.19f))
            };
        }

        internal Vector3 Eyes => head.TransformPoint(new Vector3(0,.025f,.118f));
        internal void Dispose()
        {
            if (pale) Object.Destroy(pale.gameObject);
            if (copy) Object.Destroy(copy.gameObject);
        }
    }
}
