using System.Collections.Generic;
using MineYourBusiness.Player;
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
        }

        private readonly NetworkVariable<Vector4> posture = new();
        private Vector4 pose;
        private BoxCollider[] walls;
        private Hide hide;
        private bool approaching, stationed, descending;
        private float leaveAt, nextHide, lastSeenEye, nextPitch, sentPitch, patience, highAfter;
        private Vector3 previousHide, lastProgress;
        private float checkProgress;
        private readonly Dictionary<ulong, float> elevations = new();
        public Vector4 Posture => pose;

#if UNITY_EDITOR
        public bool TestHide(bool high)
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
            return SeekHide(target.Head,high);
        }
        public bool TestSight => target!=null && Clear(Eyes,target.Head);
        public bool TestTorso => target!=null && Clear(Position+Vector3.up*1.6f,target.Head);
        public bool TestBusy => approaching || stationed;
#endif

        // Only the owner's camera has an accurate vertical aim. Body yaw is already replicated.
        private void ReportAim()
        {
            if (!IsClient || Time.time < nextPitch) return;
            nextPitch = Time.time + .12f;
            var player = NetworkManager.LocalClient?.PlayerObject;
            if (!player) return;
            var camera = player.GetComponentInChildren<Camera>();
            if (!camera) return;
            float y = camera.transform.forward.y;
            if (Mathf.Abs(y-sentPitch) < .035f) return;
            sentPitch = y;
            AimRpc(y);
        }

        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Everyone,Delivery=RpcDelivery.Unreliable)]
        private void AimRpc(float y, RpcParams rpc = default)
        {
            if (float.IsFinite(y)) elevations[rpc.Receive.SenderClientId] = Mathf.Clamp(y,-.999f,.999f);
        }

        private bool Watching(Trace t, Vector3 point)
        {
            elevations.TryGetValue(t.Id,out float y);
            var view = t.player.Body.forward * Mathf.Sqrt(1-y*y) + Vector3.up*y;
            var to = (point-t.Head).normalized;
            return Vector3.Dot(view,to) > .54f &&
                Mathf.Abs(Mathf.Asin(to.y)-Mathf.Asin(y)) < .71f;
        }

        private bool Spotted(Vector3 at, float max)
        {
            foreach(var t in people)
                if (D(t.Head,at) < max && Watching(t,at) && Clear(t.Head,at)) return true;
            return false;
        }

        // Test the whole route at intervals. A straight edge across an open hall may
        // have two concealed endpoints and expose the walker for most of the trip.
        private float Cost(Vector3 point, bool hideRoute)
        {
            if (!agent.CalculatePath(point,path) || path.status != NavMeshPathStatus.PathComplete)
                return float.PositiveInfinity;
            int n=path.GetCornersNonAlloc(corners);
            if (n==corners.Length) return float.PositiveInfinity;
            float cost=0;
            for(int i=1;i<n;i++)
            {
                float length=D(corners[i-1],corners[i]);
                cost += length;
                if (!hideRoute) continue;
                int count=Mathf.Max(1,Mathf.CeilToInt(length/1.6f));
                for (int j=1;j<=count;j++)
                {
                    Vector3 p=Vector3.Lerp(corners[i-1],corners[i],j/(float)count);
                    if (Spotted(p+Vector3.up*1.65f,rules.sight) || Spotted(p+Vector3.up*2.52f,rules.sight))
                        cost+=length/count*2.1f;
                }
            }
            return cost;
        }

        // Inspect both ends of a wall from the last place we actually saw or heard
        // a player. A valid slit must hide the torso while exposing the eye at full lean.
        private bool SeekHide(Vector3 aim, bool high)
        {
            float best = float.NegativeInfinity;
            Hide choice = default;
            foreach(var wall in walls)
            {
                if (!wall || !wall.enabled || wall.isTrigger || wall.attachedRigidbody ||
                    wall.bounds.size.y < (high ? 3.65f : 2.45f)) continue;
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
                            Spotted(above,rules.sight)) continue;
                        if (!Clear(perch+Vector3.up*1.6f,aim) && D(perch,Position)>15) continue;
                        float bonus=Physics.Raycast(above,tangent*sign,2.1f,Physics.DefaultRaycastLayers,
                            QueryTriggerInteraction.Ignore)?7:0;
                        Consider(new Hide {feet=perch,facing=normal,height=lift},above,bonus);
                        continue;
                    }
                    if (D(edge,Position)>rules.sight) continue;
                    var ray=Vector3.ProjectOnPlane(edge-aim,Vector3.up).normalized;
                    if (Vector3.Dot(ray,-normal)<.35f) continue;
                    var right=Vector3.Cross(Vector3.up,-ray);
                    float lean=Mathf.Sign(Vector3.Dot(tangent*sign,right));
                    for(int offset=0;offset<3;offset++)
                    {
                        Vector3 anchor=edge+ray*((depth+1.23f)/Vector3.Dot(ray,-normal))-
                            right*(lean*(.23f+.14f*offset));
                        if (!NavMesh.SamplePosition(anchor,out var floor,.29f,agent.areaMask)) continue;
                        anchor=floor.position;
                        var face=Vector3.ProjectOnPlane(aim-anchor,Vector3.up).normalized;
                        var front=anchor+face*.92f;
                        var hidden=front+Vector3.up*2.54f;
                        var eye=front+Vector3.up*2.30f+Vector3.Cross(Vector3.up,face)*(.66f*lean);
                        if (Clear(hidden,aim) || Clear(anchor+Vector3.up*1.65f,aim) ||
                            !Clear(eye,aim) || !Clear(hidden,eye) ||
                            !Clear(anchor+Vector3.up*2.54f,hidden+face*.20f)) continue;
                        Consider(new Hide {feet=anchor,facing=face,side=lean},eye,0);
                        break;
                    }
                }
            }
            if (float.IsNegativeInfinity(best)) return false;
            hide=choice;
#if UNITY_EDITOR
            if (Application.isBatchMode) Debug.Log($"SKINWALKER ROUTE {Position} -> {hide.feet} height {hide.height}, facing {hide.facing}");
#endif
            approaching=true;
            stationed=descending=false;
            atCover=false;
            patience=Time.time + 3 + D(choice.feet,Position)/rules.walk*1.65f;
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
                float score=bonus-4*Brightness(eye)-.45f*Mathf.Abs(8-gap)-Cost(option.feet,true)*.58f;
                if (score<=best) return;
                best=score;
                choice=option;
            }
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
                if (agent.pathPending || Vector3.ProjectOnPlane(Position-hide.feet,Vector3.up).magnitude>.20f) return;
                agent.ResetPath();
                approaching=false;
                stationed=true;
                lastSeenEye=now;
#if UNITY_EDITOR
                if (Application.isBatchMode) Debug.Log($"SKINWALKER ARRIVED {Position}, height {hide.height}");
#endif
                leaveAt=now+(hide.High?rules.perchTime:rules.peekTime);
            }
            if (lost || approaching || mind.State!=Phase.Watch || now>leaveAt) descending=true;
            if (!descending && target.visible) lastSeenEye=now;
            if (!descending && now-lastSeenEye>rules.blindWait) descending=true;
            bool caught = !descending && Spotted(Eyes,rules.sight);
            if (caught) descending=true;
            if (descending && Mathf.Abs(pose.x)<.035f && pose.y<.03f)
            {
#if UNITY_EDITOR
                if (Application.isBatchMode) Debug.Log($"SKINWALKER LEFT {Position}, {mind.State}, spotted {caught}, en route {approaching}, lost {lost}, time left {patience-now}");
#endif
                approaching=stationed=descending=false;
                previousHide=hide.feet;
                highAfter=hide.High ? now+rules.hideRest*2 : now;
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
                if (hide.High) height=hide.height;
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
            pose.y=Mathf.MoveTowards(pose.y,v.y,dt*(v.y<pose.y?rules.descend:rules.ascend));
            pose.z=Mathf.MoveTowards(pose.z,v.z,dt*92);
            pose.w=Mathf.MoveTowards(pose.w,v.w,dt*116);
        }
    }
}
