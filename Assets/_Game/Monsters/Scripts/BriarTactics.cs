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

        // Shared by the pack on the host. Mark walked ground, never projected destinations.
        private struct Mark { public Vector3 point; public double time; }
        private readonly Mark[] marks=new Mark[512];
        private int markCount, markNext;

        private void Remember(Vector3 point,double now)
        {
            marks[markNext]=new Mark { point=point,time=now };
            markNext=(markNext+1)%marks.Length;
            markCount=Mathf.Min(markCount+1,marks.Length);
        }

        internal float Recent(Vector3 point,double now)
        {
            for(int j=0;j<markCount;j++)
            {
                var mark=marks[(markNext-1-j+marks.Length)%marks.Length];
                double age=now-mark.time;
                if(age>=rules.revisitSeconds) break;
                if((point-mark.point).sqrMagnitude<1.6f)
                    return 1f-.6f*(float)(age/rules.revisitSeconds);
            }
            return 0;
        }

        private void PickRoute(Gnome wolf,Intent brain,double now)
        {
            var forward=Quaternion.Euler(0,wolf.yaw,0)*Vector3.forward;
            var clue=Flat(brain.seen-wolf.feet);
            if(clue.sqrMagnitude<1 || clue.sqrMagnitude>rules.sightRange*rules.sightRange)
                brain.hasClue=false;
            var heading=brain.hasClue?clue.normalized:forward;
            float best=float.NegativeInfinity;
            brain.patrol=Vector3.zero;
            // Rate the exits, including the way back out of a blind alley.
            for(int j=0;j<12;j++)
            {
                var dir=Quaternion.Euler(0,j*30,0)*heading;
                var floor=wolf.feet;
                float score=Vector3.Dot(dir,forward)*1.6f;
                int steps=0;
                for(int k=1;k<=4;k++)
                {
                    var next=floor+dir*.85f;
                    if(!Ground(next,.62f,true,out var ground) ||
                       Physics.Linecast(floor+Vector3.up*.6f,ground+Vector3.up*.6f,Layers,Ignore)) break;
                    floor=ground;
                    steps++;
                    score+=1;
                    if(k>1 && !brain.hasClue) score-=Recent(floor,now)*4;
                }
                if(steps==0) continue;
                if(brain.hasClue) score+=20*Vector3.Dot(dir,heading);
                else
                    foreach(var other in minds)
                        if(other!=brain && other.wander>now && (other.destination-floor).sqrMagnitude<5)
                            score-=6;
                if(score<=best) continue;
                best=score;
                brain.patrol=dir;
                brain.destination=floor;
            }
            if(brain.patrol==Vector3.zero) brain.patrol=forward;
            brain.wander=now+Mathf.Clamp(Vector3.Distance(wolf.feet,brain.destination)/rules.searchSpeed,.35f,1.1f);
            // Follow a real sighting or sound only while we can make progress.
            if(Vector3.Dot(brain.patrol,heading)<.25f) brain.hasClue=false;
        }

        private void Patrol(ref Gnome wolf,Intent brain,float dt,double now)
        {
            wolf.feeding=false;
            if(!brain.hasMark || (brain.lastMark-wolf.feet).sqrMagnitude>1)
            {
                Remember(wolf.feet,now);
                brain.lastMark=wolf.feet;
                brain.hasMark=true;
            }
            if(now>=brain.wander) PickRoute(wolf,brain,now);
            for(int j=0;j<12;j++)
            {
                float angle=((j+1)/2)*30*(j%2==0?1:-1);
                var direction=Quaternion.Euler(0,angle,0)*brain.patrol;
                var next=wolf.feet+direction*dt*rules.searchSpeed;
                if(!Ground(next,.5f,true,out var floor) ||
                   Physics.Linecast(wolf.feet+Vector3.up*.45f,floor+Vector3.up*.45f,Layers,Ignore)) continue;
                wolf.feet=floor;
                wolf.yaw=Mathf.MoveTowardsAngle(wolf.yaw,Quaternion.LookRotation(direction).eulerAngles.y,dt*240);
                brain.patrol=direction;
                if(j>0) brain.wander=System.Math.Min(brain.wander,now+.22f);
                if(brain.hasClue && Flat(brain.seen-floor).sqrMagnitude<1)
                {
                    brain.hasClue=false;
                    brain.wander=0;
                }
                return;
            }
            brain.hasClue=false;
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
            minds[best].hasClue=false;
            nextSwing=System.Math.Max(nextSwing,Now+rules.attackPause);
            return true;
        }
    }
}
