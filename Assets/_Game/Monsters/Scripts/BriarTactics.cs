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
                if(!Ground(next,.5f,true,out var floor) || !Corridor(floor,direction,1.32f) ||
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

        private readonly RaycastHit[] contacts=new RaycastHit[12];

        // Test a volume at shoulder and head height. Players are targets, not walls.
        private bool Corridor(Vector3 feet,Vector3 direction,float distance,bool airborne=false)
        {
            if(distance<.001f) return true;
            int count=Physics.CapsuleCastNonAlloc(feet+Vector3.up*(airborne?.55f:1.04f),
                feet+Vector3.up*(airborne?2.74f:2.14f),.37f,direction,contacts,distance,Layers,Ignore);
            for(int j=0;j<count;j++)
                if(contacts[j].collider is not CharacterController &&
                   (!contacts[j].rigidbody || contacts[j].rigidbody.isKinematic)) return false;
            return count<contacts.Length;
        }

        private bool CanPounce(Vector3 feet,Vector3 direction,float travel)
        {
            if(!Corridor(feet,direction,travel+1.48f,true)) return false;
            var previous=feet;
            int steps=Mathf.CeilToInt(travel/.45f);
            for(int j=1;j<=steps;j++)
            {
                Vector3 next=feet+direction*(travel*j/steps);
                if(!Ground(next,.52f,true,out var floor) || Mathf.Abs(floor.y-previous.y)>.36f) return false;
                previous=floor;
            }
            return true;
        }

        private void Leap(ref Gnome wolf,Intent brain,float age)
        {
            // The server and animation share takeoff / landing times. Integrate
            // the complete interval even when a tick straddles the contact frame.
            if(brain.blocked) return;
            float progress=Mathf.InverseLerp(.32f,rules.contact,age);
            var next=Vector3.Lerp(brain.takeoff,wolf.aim,progress);
            var motion=Flat(next-wolf.feet);
            if(motion.sqrMagnitude<.000001f) return;
            if(!Corridor(wolf.feet,motion.normalized,motion.magnitude+1.1f,true))
            {
                brain.blocked=true;
                return;
            }
            int steps=Mathf.CeilToInt(motion.magnitude/.32f);
            for(int j=0;j<steps;j++)
            {
                if(!Ground(wolf.feet+motion/steps,.5f,true,out var floor))
                {
                    brain.blocked=true;
                    return;
                }
                wolf.feet=floor;
            }
        }

        private bool TryStrike(ref Gnome wolf,Intent brain,Vector3 toward,float distance,double now)
        {
            var dir=toward.normalized;
            float travel=Mathf.Min(rules.leapTravel,distance-1.18f);
            Attack kind;
            if(distance>rules.reach*1.32f && distance<=rules.leapRange && now>=brain.leapReady &&
               CanPounce(wolf.feet,dir,travel))
                kind=Attack.Leap;
            else if(distance<rules.reach*.59f) kind=Attack.Bite;
            else if(distance<rules.reach*.81f && now>=brain.closeUntil)
                kind=Attack.Claw;
            else return false;
            if(!Corridor(wolf.feet,dir,Mathf.Max(.05f,distance-.33f))) return false;
            if(distance>.01f) wolf.yaw=Quaternion.LookRotation(dir).eulerAngles.y;
            wolf.attack=kind;
            // After a swipe, try to close to biting range. Revert to the
            // longer reach if a ledge or another miner prevents the approach.
            brain.closeUntil=kind==Attack.Claw?now+rules.swingSeconds+2*rules.attackPause:0;
            brain.takeoff=wolf.feet;
            brain.blocked=brain.struck=false;
            wolf.aim=wolf.feet+dir*Mathf.Max(0,travel);
            if(kind==Attack.Leap) brain.leapReady=now+rules.leapSeconds*3;
            Set(ref wolf,Phase.Slash,now);
            nextSwing=now+rules.Duration(kind)+rules.attackPause;
            return true;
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
