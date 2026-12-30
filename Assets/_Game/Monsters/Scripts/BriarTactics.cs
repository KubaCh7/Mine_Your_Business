using UnityEngine;
using MineYourBusiness.Core;

namespace MineYourBusiness.Monsters
{
    public sealed partial class BriarRing
    {
        private bool CanSee(Gnome wolf,IPlayer player)
        {
            if(!Eligible(player)) return false;
            var delta=player.Body.position-wolf.feet;
            if(delta.sqrMagnitude>rules.sightRange*rules.sightRange) return false;
            var forward=Quaternion.Euler(0,wolf.yaw,0)*Vector3.forward;
            if(delta.magnitude>rules.closeSense &&
               Vector3.Dot(forward,Flat(delta).normalized)<Mathf.Cos(rules.sightAngle*.5f*Mathf.Deg2Rad)) return false;
            return PitSites.Clear(wolf.feet+Vector3.up*1.65f,player.Body.position+Vector3.up,player.Body);
        }

        private IPlayer VisiblePlayer(Gnome wolf)
        {
            IPlayer best=null;
            float distance=float.MaxValue;
            foreach(var player in PlayerRegistry.All)
            {
                if(!CanSee(wolf,player)) continue;
                if(player.ClientId==wolf.target) return player;
                float d=(player.Body.position-wolf.feet).sqrMagnitude;
                if(d>=distance) continue;
                best=player;
                distance=d;
            }
            return best;
        }

        private void Patrol(ref Gnome wolf,Intent brain,float dt,double now)
        {
            wolf.feeding=false;
            if(now>=brain.wander)
            {
                brain.wander=now+Random.Range(rules.minWhim,rules.maxWhim);
                var heading=Quaternion.Euler(0,wolf.yaw+Random.Range(-70f,70f),0)*Vector3.forward;
                brain.patrol=heading;
                if(Flat(brain.seen-wolf.feet).sqrMagnitude>1 && (brain.seen-wolf.feet).sqrMagnitude<100)
                    brain.patrol=Flat(brain.seen-wolf.feet).normalized;
                brain.seen=wolf.feet;
            }
            for(int j=0;j<9;j++)
            {
                float angle=((j+1)/2)*35*(j%2==0?1:-1);
                var direction=Quaternion.Euler(0,angle,0)*brain.patrol;
                var next=wolf.feet+direction*dt*rules.searchSpeed;
                if(!Ground(next,.5f,true,out var floor) ||
                   Physics.Linecast(wolf.feet+Vector3.up*.45f,floor+Vector3.up*.45f,Layers,Ignore)) continue;
                wolf.feet=floor;
                wolf.yaw=Mathf.MoveTowardsAngle(wolf.yaw,Quaternion.LookRotation(direction).eulerAngles.y,dt*180);
                brain.patrol=direction;
                return;
            }
            brain.seen=wolf.feet;
            brain.patrol=Quaternion.Euler(0,120,0)*brain.patrol;
            brain.wander=now+rules.minWhim;
        }

        private void Leap(ref Gnome wolf,float dt,float age)
        {
            // The takeoff aim is fixed. Turning or stepping aside can evade the landing.
            if(age<.32f || age>rules.contact) return;
            var next=Vector3.MoveTowards(wolf.feet,wolf.aim,
                rules.leapTravel*dt/(rules.leapSeconds*(rules.contact-.32f)));
            if(Ground(next,.5f,true,out var floor) &&
               !Physics.Linecast(wolf.feet+Vector3.up*.6f,floor+Vector3.up*.6f,Layers,Ignore))
                wolf.feet=floor;
        }

        public Vector3 Head(int index) => index<rigs.Count ? rigs[index].Head : HeadPosition(pack[index]);

        private static Vector3 HeadPosition(Gnome g)
        {
            float dip=g.phase==Phase.Stunned?.55f:0;
            return g.feet+Vector3.up*(1.9f-dip)+
                Quaternion.Euler(0,g.yaw,0)*Vector3.forward*1.03f;
        }

        // Called only for a server-simulated released object, sweeping its actual travelled segment.
        public bool ServerProjectile(Vector3 from,Vector3 to,float speed,ulong owner,float radius)
        {
            if(!IsServer || !IsSpawned || owner==ulong.MaxValue || speed<rules.projectileSpeed) return false;
            bool known=false;
            foreach(var player in PlayerRegistry.All)
                if(player.ClientId==owner && player.IsAlive) known=true;
            if(!known) return false;
            var path=to-from;
            int best=-1;
            float nearest=float.MaxValue;
            for(int i=0;i<Count;i++)
            {
                var g=pack[i];
                if(g.phase is not (Phase.Hunt or Phase.Slash or Phase.Search)) continue;
                var head=Head(i);
                float t=path.sqrMagnitude<.00001f?0:Mathf.Clamp01(Vector3.Dot(head-from,path)/path.sqrMagnitude);
                var point=from+path*t;
                if((point-head).sqrMagnitude>Mathf.Pow(.34f+Mathf.Min(radius,.25f),2) || t>=nearest ||
                   Physics.Linecast(from,point,Layers,Ignore)) continue;
                best=i;
                nearest=t;
            }
            if(best<0) return false;
            var wolf=pack[best];
            Set(ref wolf,Phase.Stunned,Now);
            wolf.feeding=false;
            pack[best]=wolf;
            minds[best].seenAt=double.NegativeInfinity;
            minds[best].seen=wolf.feet;
            nextSwing=System.Math.Max(nextSwing,Now+rules.attackPause);
            return true;
        }
    }
}
