using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Phase = MineYourBusiness.Monsters.SkinwalkerMind.Phase;

namespace MineYourBusiness.Monsters
{
    public sealed partial class Skinwalker
    {
        private struct Hide
        {
            public Vector3 feet, facing;
            public float side, height;
            public bool High => height > 0;
            public bool Over => height < 0;
        }

        private enum Peek { Side, Over, Perch }
        private int nextStyle;
        private float glimpsedAt;
        private readonly NetworkVariable<Vector4> posture = new();
        private Vector4 pose;
        private BoxCollider[] walls;
        private Hide hide;
        private bool approaching, stationed, descending;
        private float leaveAt, nextHide, lastSeenEye, patience;
        private Vector3 previousHide, lastProgress;
        private float checkProgress;
        public Vector4 Posture => pose;

#if UNITY_EDITOR
        public bool TestHide(bool high,bool over=false)
        {
            if (people.Count==0 || !agent.isOnNavMesh) return false;
            target=people[0];
            solo=true;
            target.known=target.Feet;
            target.seen=Time.time;
            mind=new SkinwalkerMind(rules);
            phase.Value=Phase.Watch;
            agent.ResetPath();
            nextHide=Time.time+30;
            return SeekHide(target.viewpoint,over ? Peek.Over : high ? Peek.Perch : Peek.Side);
        }
        public bool TestOver => stationed && hide.Over && Mathf.Abs(hide.height-pose.y)<.015f;
        public bool TestSight => target!=null && Clear(Eyes,target.viewpoint);
        public Vector3 TestFrom => target.viewpoint;
        public bool TestBusy => approaching || stationed;
#endif

        // The entire ordinary silhouette must be concealed, even when the
        // watched miner turns towards the slit. Reserve some room for animation.
        private bool Screened(Vector3 aim,Vector3 feet,Vector3 face,float lift)
        {
            var up=Vector3.up;
            var side=Vector3.Cross(up,face)*.51f;
            for (int i=-1;i<=1;i++)
            {
                Vector3 p=feet+side*i;
                if (Clear(aim,p+up*(2.88f+lift)+face*.22f) ||
                    Clear(aim,p+up*(1.55f+lift)) || Clear(aim,p+up*.18f)) return false;
            }
            return true;
        }

        // Inspect both ends of a wall from the last place we actually saw or heard
        // a player. A valid slit must hide the torso while exposing the eye at full lean.
        private bool SeekHide(Vector3 aim, Peek kind)
        {
            bool high=kind==Peek.Perch;
            bool over=kind==Peek.Over;
            float best = float.NegativeInfinity;
            Hide choice = default;
            foreach(var wall in walls)
            {
                if (!wall || !wall.enabled || wall.isTrigger || wall.attachedRigidbody ||
                    wall.bounds.size.y < (high ? 3.65f : over ? 2.88f : 2.45f)) continue;
                var tr=wall.transform;
                if (Mathf.Abs(tr.up.y)<.98f) continue;
                var size=Vector3.Scale(tr.lossyScale,wall.size);
                bool axis=Mathf.Abs(size.x)>Mathf.Abs(size.z);
                float half=Mathf.Abs(axis?size.x:size.z)*.5f, depth=Mathf.Abs(axis?size.z:size.x)*.5f;
                if (half<.72f || depth>2.5f) continue;
                var tangent=axis?tr.right:tr.forward;
                var normal=axis?tr.forward:tr.right;
                var centre=wall.bounds.center;
                centre.y=Position.y;
                float side=Vector3.Dot(normal,aim-centre);
                if (Mathf.Abs(side)<depth+.25f) continue;
                normal*=Mathf.Sign(side);
                if (over)
                {
                    if (Mathf.Abs(side)-depth<1.6f || D(centre,Position)>rules.sight+half) continue;
                    float top=wall.bounds.max.y;
                    for(int i=0;i<5;i++)
                    {
                        float along=(i==0 ? 0 : (i%2==0?1:-1)*(i<3?.45f:.84f))*Mathf.Max(0,half-.83f);
                        Vector3 anchor=centre+tangent*along-normal*(depth+1.22f);
                        if (!NavMesh.SamplePosition(anchor,out var floor,.26f,agent.areaMask)) continue;
                        anchor=floor.position;
                        Vector3 eye=anchor+normal*.89f;
                        float setback=depth-Vector3.Dot(eye-centre,normal);
                        // Extend the line from the observer through the nearer top edge.
                        eye.y=top+Mathf.Max(0,top-aim.y)*setback/(Mathf.Abs(side)-depth)+.155f;
                        float rise=eye.y-anchor.y-2.54f;
                        if (rise<.44f || rise>rules.maxRise || Vector3.Dot((aim-eye).normalized,normal)<.63f ||
                            !Clear(eye,aim) || !Screened(aim,anchor,normal,Mathf.Max(0,rise-.78f)) ||
                            !Clear(anchor+Vector3.up*1.6f,anchor+Vector3.up*(rise+2.9f)) ||
                            Physics.CheckCapsule(anchor+normal*.79f+Vector3.up*2.52f,
                                eye+Vector3.up*.085f,.18f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                            continue;
                        Consider(new Hide {feet=anchor,facing=normal,height=-rise},eye,0);
                    }
                    continue;
                }
                int ends=high?5:2;
                for(int e=0;e<ends;e++)
                {
                    float sign=e%2==0?1:-1;
                    float along=high ? (e==4?0:sign*(half-(e<2?1.18f:half*.48f))) : sign*half;
                    Vector3 edge=centre+tangent*along;
                    if (high)
                    {
                        Vector3 perch=edge+normal*(depth+.87f);
                        if (!NavMesh.SamplePosition(perch,out var floor,.45f,agent.areaMask)) continue;
                        perch=floor.position;
                        if (!Physics.Raycast(perch+Vector3.up*2.9f,Vector3.up,out var cap,3.8f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || cap.normal.y>-.86f) continue;
                        float lift=cap.point.y-perch.y-2.94f;
                        if (lift<1 || wall.bounds.max.y<cap.point.y-.65f ||
                            !Clear(perch+Vector3.up*.25f,cap.point-Vector3.up*.08f)) continue;
                        Vector3 above=perch+Vector3.up*(lift+2.35f)+normal*.85f;
                        if (Vector3.Dot((aim-above).normalized,normal)<.24f || !Clear(above,aim) ||
                            Spotted(above)) continue;
                        if (!Clear(perch+Vector3.up*1.6f,aim) && D(perch,Position)>15) continue;
                        float bonus=Physics.Raycast(above,tangent*sign,2.1f,Physics.DefaultRaycastLayers,
                            QueryTriggerInteraction.Ignore)?7:0;
                        Consider(new Hide {feet=perch,facing=normal,height=lift},above,bonus);
                        continue;
                    }
                    if (D(edge,Position)>rules.sight) continue;
                    // Use the outer silhouette corner, including wall thickness.
                    var outer=tangent*sign;
                    var corner=edge+normal*(Vector3.Dot(edge-aim,outer)>0 ? depth : -depth);
                    var ray=Vector3.ProjectOnPlane(corner-aim,Vector3.up).normalized;
                    if (Vector3.Dot(ray,-normal)<.44f) continue;
                    var right=Vector3.Cross(Vector3.up,-ray);
                    float lean=Mathf.Sign(Vector3.Dot(outer,right));
                    var face=-ray;
                    for(int offset=0;offset<3;offset++)
                    {
                        var anchor=corner-right*(lean*(.585f+.042f*offset));
                        anchor+=ray*((depth+1.22f+Vector3.Dot(anchor-centre,normal))/Vector3.Dot(ray,-normal));
                        if (!NavMesh.SamplePosition(anchor,out var floor,.18f,agent.areaMask)) continue;
                        anchor=floor.position;
                        var hidden=anchor+face*.89f+Vector3.up*2.54f;
                        var eye=hidden+right*(.733f*lean)-Vector3.up*.08f;
                        if (Clear(hidden,aim) || !Screened(aim,anchor,face,0) || !Clear(eye,aim) ||
                            Physics.CheckCapsule(hidden,eye,.185f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                        Consider(new Hide { feet=anchor,facing=face,side=lean },eye,0);
                        break;
                    }
                }
            }
            if (float.IsNegativeInfinity(best)) return false;
            hide=choice;
            nextStyle=((int)kind+1)%3;
#if UNITY_EDITOR
            if (Application.isBatchMode) Debug.Log($"SKINWALKER ROUTE {Position} -> {hide.feet} height {hide.height}, facing {hide.facing}");
#endif
            approaching=true;
            stationed=descending=false;
            atCover=false;
            patience=Time.time + 3 + D(choice.feet,Position)/rules.walk*2;
            agent.speed=rules.walk;
            agent.stoppingDistance=.04f;
            lastProgress=Position;
            checkProgress=Time.time+1;
            agent.isStopped=false;
            if (!agent.CalculatePath(choice.feet,path) || !agent.SetPath(path))
            {
                approaching=false;
                agent.stoppingDistance=.24f;
                return false;
            }
            return true;

            void Consider(Hide option, Vector3 eye, float bonus)
            {
                float gap=D(eye,aim);
                if (gap<3 || gap>rules.sight || D(previousHide,option.feet)<1.2f) return;
                foreach (var t in people)
                    if (t!=target && InSight(t,eye,.2f)) return;
                float score=bonus-4*Brightness(eye)-.45f*Mathf.Abs(8-gap)-Cost(option.feet,true)*.58f;
                if (score<=best) return;
                best=score;
                choice=option;
            }
        }

        private bool ConcealedFrom(Vector3 origin)
        {
            for(int i=0;i<SkinwalkerBody.ProbeCount;i++)
                if (Clear(origin,body.Probe(i))) return false;
            return true;
        }

        private void HideUpdate(float now)
        {
            if (!approaching && !stationed) return;
            bool lost=target == null || !people.Contains(target);
            if (approaching && !lost && mind.State==Phase.Watch && now<patience)
            {
                if (now>checkProgress)
                {
                    if (D(lastProgress,Position)<.12f)
                    {
#if UNITY_EDITOR
                        if (Application.isBatchMode) Debug.Log($"SKINWALKER REPLAN {agent.pathStatus} {agent.hasPath} speed {agent.speed} remain {agent.remainingDistance}");
#endif
                        agent.ResetPath();
                        agent.SetDestination(hide.feet);
                    }
                    checkProgress=now+.9f;
                    lastProgress=Position;
                }
                if (agent.pathPending || Vector3.ProjectOnPlane(Position-hide.feet,Vector3.up).magnitude>.095f) return;
                agent.ResetPath();
                approaching=false;
                stationed=true;
                glimpsedAt=-1;
                lastSeenEye=now;
#if UNITY_EDITOR
                if (Application.isBatchMode) Debug.Log($"SKINWALKER ARRIVED {Position}, height {hide.height}");
#endif
                leaveAt=now+(hide.High?rules.perchTime:rules.peekTime);
            }
            if (lost || approaching || mind.State!=Phase.Watch || now>leaveAt) descending=true;
            if (!descending && target.visible) lastSeenEye=now;
            if (!descending && now-lastSeenEye>rules.blindWait) descending=true;
            bool caught=false;
            if (!descending)
            {
                if (HeadSeen())
                {
                    if (glimpsedAt<0) glimpsedAt=now;
                    foreach(var t in people)
                    {
                        var local=t.inverse*(Eyes-t.viewpoint);
                        if (local.z>0 && Mathf.Abs(local.x)<local.z*.31f &&
                            Mathf.Abs(local.y)<local.z*.31f && InSight(t,Eyes)) caught=true;
                    }
                    if (now-glimpsedAt>rules.glimpse) caught=true;
                }
                else glimpsedAt=-1;
                // A moving observer may have rounded the wall while we climbed.
                if (!hide.High && !lost && !ConcealedFrom(target.viewpoint)) caught=true;
            }
            if (caught) descending=true;
            if (descending && Mathf.Abs(pose.x)<.035f && Mathf.Abs(pose.y)<.03f)
            {
#if UNITY_EDITOR
                if (Application.isBatchMode) Debug.Log($"SKINWALKER LEFT {Position}, {mind.State}, spotted {caught}, en route {approaching}, lost {lost}, time left {patience-now}");
#endif
                approaching=stationed=descending=false;
                previousHide=hide.feet;
                agent.stoppingDistance=.24f;
                nextHide=now+rules.hideRest;
                nextPlan=0;
                atCover=false;
            }
        }

        private void UpdatePose(float now)
        {
            float side=0, height=0;
            if (stationed && !descending && Vector3.Dot(transform.forward,hide.facing)>.97f)
            {
                if (hide.High || hide.Over) height=hide.height;
                else
                {
                    float elapsed=rules.peekTime-(leaveAt-now);
                    float retract=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.25f,.56f,Mathf.Sin(elapsed*2.25f-2.7f)));
                    side=hide.side*(1-.91f*retract);
                }
            }
            float pitch=10, yaw=0;
            if (target!=null && people.Contains(target))
            {
                var delta=transform.InverseTransformDirection(target.known+Vector3.up*1.46f-Eyes);
                yaw=Mathf.Clamp(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,-56,56);
                pitch=Mathf.Clamp(-Mathf.Atan2(delta.y,new Vector2(delta.x,delta.z).magnitude)*Mathf.Rad2Deg,-20,51);
            }
            var value=new Vector4(side,height,pitch,yaw);
            if ((posture.Value-value).sqrMagnitude>.015f) posture.Value=value;
        }

        private void AnimatePose()
        {
            float dt=Time.deltaTime;
            var v=posture.Value;
            pose.x=Mathf.MoveTowards(pose.x,v.x,dt*(Mathf.Abs(v.x)<.1f?5:2.2f));
            pose.y=Mathf.MoveTowards(pose.y,v.y,dt*(Mathf.Abs(v.y)<Mathf.Abs(pose.y)?rules.descend:rules.ascend));
            pose.z=Mathf.MoveTowards(pose.z,v.z,dt*92);
            pose.w=Mathf.MoveTowards(pose.w,v.w,dt*116);
        }
    }
}
