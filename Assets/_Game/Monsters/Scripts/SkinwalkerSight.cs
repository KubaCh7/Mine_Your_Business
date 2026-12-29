using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace MineYourBusiness.Monsters
{
    public sealed partial class Skinwalker
    {
        // The owner supplies camera optics and local pose. Only the server decides
        // visibility, using the replicated player transform and world colliders.
        private struct Lens
        {
            public Vector3 offset;
            public Quaternion tilt;
            public Vector2 slopes;
            public float received;
        }

        private readonly Dictionary<ulong,Lens> lenses = new();
        private Lens lastLens;
        private float nextReport;
        private Camera localLens;

        private void ReportAim()
        {
            if (!IsClient || Time.time<nextReport) return;
            var player=NetworkManager.LocalClient?.PlayerObject;
            if (!player) return;
            if (!localLens || !localLens.isActiveAndEnabled || !localLens.transform.IsChildOf(player.transform))
                localLens=player.GetComponentInChildren<Camera>();
            if (!localLens) return;
            var tr=localLens.transform;
            var offset=player.transform.InverseTransformPoint(tr.position);
            var tilt=Quaternion.Inverse(player.transform.rotation)*tr.rotation;
            float y=Mathf.Tan(localLens.fieldOfView*Mathf.Deg2Rad*.5f);
            var slopes=new Vector2(y*localLens.aspect,y);
            if (IsServer)
            {
                StoreLens(NetworkManager.LocalClientId,offset,tilt,slopes);
                return;
            }
            nextReport=Time.time+.065f;
            if (Time.time-lastLens.received<.48f && (slopes-lastLens.slopes).sqrMagnitude<.0004f &&
                (offset-lastLens.offset).sqrMagnitude<.0036f && Quaternion.Angle(tilt,lastLens.tilt)<1.5f) return;
            lastLens=new Lens { offset=offset,tilt=tilt,slopes=slopes,received=Time.time };
            AimRpc(offset,tilt,slopes);
        }

        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Everyone,Delivery=RpcDelivery.Unreliable)]
        private void AimRpc(Vector3 offset, Quaternion tilt, Vector2 slopes, RpcParams rpc=default) =>
            StoreLens(rpc.Receive.SenderClientId,offset,tilt,slopes);

        private void StoreLens(ulong id,Vector3 offset,Quaternion tilt,Vector2 slopes)
        {
            if (!float.IsFinite(offset.sqrMagnitude+slopes.sqrMagnitude+Quaternion.Dot(tilt,tilt)) ||
                offset.y<.15f || offset.y>2.3f || offset.x*offset.x+offset.z*offset.z>.85f ||
                slopes.x<=0 || slopes.y<=0) return;
            lenses[id]=new Lens { offset=offset,tilt=tilt.normalized,received=Time.time,
                slopes=new Vector2(Mathf.Clamp(slopes.x,.25f,5),Mathf.Clamp(slopes.y,.2f,2.4f)) };
        }

        private void RefreshView(Trace t)
        {
            Transform tr=t.player.Body;
            if (!lenses.TryGetValue(t.Id,out var lens) || Time.time-lens.received>1.5f)
                lens=new Lens { offset=Vector3.up*1.6f,tilt=Quaternion.identity,slopes=new Vector2(1.65f,.91f) };
            t.viewpoint=tr.TransformPoint(lens.offset);
            t.inverse=Quaternion.Inverse(tr.rotation*lens.tilt);
            t.slopes=lens.slopes;
        }

        private static bool Watching(Trace t,Vector3 point,float pad=0)
        {
            Vector3 p=t.inverse*(point-t.viewpoint);
            return p.z>0 && Mathf.Abs(p.x)<=p.z*t.slopes.x+pad && Mathf.Abs(p.y)<=p.z*t.slopes.y+pad;
        }

        private bool InSight(Trace t,Vector3 point,float pad=0) =>
            Watching(t,point,pad) && Clear(t.viewpoint,point);

        private bool Spotted(Vector3 point,float pad=0)
        {
            foreach (var t in people)
                if (InSight(t,point,pad)) return true;
            return false;
        }

        // Test actual animated landmarks at rest and during a peek. In particular,
        // looking over a player's head is not evidence that they cannot see our legs.
        private bool BodySeen()
        {
            if (body==null) return false;
            for (int i=0;i<SkinwalkerBody.ProbeCount;i++)
                if (Spotted(body.Probe(i))) return true;
            return false;
        }

        private bool HeadSeen() => Spotted(Eyes) || Spotted(Eyes+Vector3.up*.14f) ||
            Spotted(Eyes+transform.right*.115f) || Spotted(Eyes-transform.right*.115f);

        // Conservative walking silhouette. A cheap frustum check precedes each ray.
        private bool Crossing(Vector3 p,Vector3 forward)
        {
            var side=Vector3.Cross(Vector3.up,forward)*.46f;
            var chest=p+Vector3.up*1.68f;
            var brow=p+Vector3.up*2.54f+forward*.9f;
            foreach (var t in people)
            {
                const float pad=.25f;
                if (InSight(t,chest,pad) || InSight(t,brow,pad) ||
                    InSight(t,p+Vector3.up*2.85f,pad) || InSight(t,p+Vector3.up*.16f,pad) ||
                    InSight(t,chest+side,pad) || InSight(t,chest-side,pad) ||
                    InSight(t,brow-forward*.72f+side,pad) || InSight(t,brow-forward*.72f-side,pad) ||
                    InSight(t,p+Vector3.up*.79f+side,pad) || InSight(t,p+Vector3.up*.79f-side,pad)) return true;
            }
            return false;
        }

        // Reject an exposed route outright. Resample before stepping because
        // nearby miners can turn after the path was selected.
        private float Cost(Vector3 point,bool hideRoute)
        {
            if (!agent.CalculatePath(point,path) || path.status!=NavMeshPathStatus.PathComplete)
                return float.PositiveInfinity;
            int n=path.GetCornersNonAlloc(corners);
            if (n==corners.Length || n==0) return float.PositiveInfinity;
            float cost=0;
            for (int i=1;i<n;i++)
            {
                var delta=corners[i]-corners[i-1];
                float length=delta.magnitude;
                cost+=length;
                if (!hideRoute) continue;
                int count=Mathf.Max(1,Mathf.CeilToInt(length/.67f));
                var dir=Vector3.ProjectOnPlane(delta,Vector3.up).normalized;
                for(int j=1;j<=count;j++)
                    if (Crossing(corners[i-1]+delta*(j/(float)count),dir)) return float.PositiveInfinity;
            }
            return cost;
        }

        private bool Brake()
        {
            if (!agent.hasPath || agent.pathPending) return false;
            var step=Vector3.ProjectOnPlane(agent.steeringTarget-Position,Vector3.up);
            var dir=step.normalized;
            float length=Mathf.Min(step.magnitude,agent.speed*rules.samplePeriod+.55f);
            if (!Crossing(Position+dir*length,dir) && !Crossing(Position+dir*(length*.42f),dir)) return false;
            agent.ResetPath();
            agent.velocity=Vector3.zero;
            approaching=false;
            atCover=false;
            return true;
        }

#if UNITY_EDITOR
        public bool TestBodyBlocked(Vector3 from) => ConcealedFrom(from);
        public bool TestCamera(Vector3 point) => people.Count>0 && InSight(people[0],point);
        public bool TestRouteBlocked(Vector3 point) =>
            float.IsFinite(Cost(point,false)) && !float.IsFinite(Cost(point,true));
        public Vector3 TestEyes => Eyes;
#endif
    }
}
