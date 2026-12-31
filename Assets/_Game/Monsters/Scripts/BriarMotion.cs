using UnityEngine;
using static UnityEngine.Mathf;
using Phase = MineYourBusiness.Monsters.BriarRing.Phase;

namespace MineYourBusiness.Monsters
{
    internal sealed partial class BriarRig
    {
        private float stride, pace, lastBeat;
        private Phase previous;
        internal Vector3 Head => skull.TransformPoint(0,0,.2f);
        private static float Ease(float a,float b,float x) => SmoothStep(0,1,InverseLerp(a,b,x));
        private static void Bend(Transform t,float pitch,float yaw=0,float roll=0) =>
            t.localRotation = Quaternion.Euler(pitch,yaw,roll);

        internal void Pose(BriarRing.Gnome g,double now,float dt)
        {
            float t=(float)(now-g.start), clock=(float)(now%1000)+bias*3;
            float growth = g.phase switch
            {
                Phase.Rise => Clamp01(t/rules.riseSeconds),
                Phase.Shrink => 1-Clamp01(t/rules.shrinkSeconds),
                Phase.Hunt or Phase.Slash or Phase.Search or Phase.Stunned => 1,
                _ => 0
            };
            float twist = Ease(.04f,.25f,growth)-Ease(.44f,.83f,growth);
            float beast = Ease(.22f,.81f,growth);
            float surge = Ease(.5f,.77f,growth)-Ease(.78f,1,growth);
            float shock = g.phase==Phase.Grudge ? 1-Ease(.04f,.5f,t) : 0;
            if(g.flinch>0 && g.phase<=Phase.Stalk)
                shock=Max(shock,1-Ease(.08f,.52f,(float)(now-g.flinch)));
            float swing = g.phase==Phase.Slash ? Clamp01(t/rules.Duration(g.attack)) : 0;
            float wind = Ease(0,rules.contact-.14f,swing)-Ease(rules.contact-.14f,rules.contact+.02f,swing);
            float hit = Ease(rules.contact-.14f,rules.contact+.03f,swing)-Ease(rules.contact+.12f,1,swing);
            float rake = Ease(rules.contact-.09f,rules.contact+.12f,swing)-Ease(rules.contact+.12f,1,swing);
            float shake = Sin(57*clock)*twist;
            float breath = Sin(clock*(2.5f+.47f*bias));
            float scale = Lerp(.207f,.915f,beast)*size;
            float burst = Ease(.42f,.99f,growth);
            bool shedding = g.phase==Phase.Rise && burst>0 && burst<1;
            if (spores.gameObject.activeSelf!=shedding) spores.gameObject.SetActive(shedding);
            if (shedding)
            {
                spores.localPosition = Vector3.up*(1.55f+1.62f*burst);
                spores.localRotation = Quaternion.Euler(0,125*burst,0);
                spores.localScale = Vector3.one*(.21f+burst*1.23f);
            }
            var old = root.position;
            root.position = Vector3.Distance(old,g.feet)>2 ? g.feet : Vector3.Lerp(old,g.feet,1-Exp(-23*dt));
            root.rotation = Quaternion.Slerp(root.rotation,Quaternion.Euler(0,g.yaw,0),1-Exp(-18*dt));
            root.localScale = Vector3.one*scale;
            float flight=(float)(now-g.thrown)/rules.rockFlight;
            bool flying=g.thrown>0 && flight>=0 && flight<1;
            bool held=g.phase==Phase.Throw && flight<0;
            pebble.gameObject.SetActive(flying || held);
            if(flying)
            {
                pebble.position=Vector3.Lerp(g.rockFrom,g.rockTo,flight)+Vector3.up*(4*flight*(1-flight)*.7f);
                pebble.rotation=Quaternion.Euler(flight*650,flight*400,0);
            }
            var delta = root.InverseTransformDirection(root.position-old);
            float distance = Min(delta.magnitude,8*dt);
            pace = Lerp(pace,Clamp01(distance/Max(.001f,dt*1.1f)),1-Exp(-16*dt));
            stride += distance*PI/Max(.28f,scale*1.15f);
            float cycle = stride + bias*PI;
            float bob = pace*Cos(2*cycle);
            bool stare = g.phase==Phase.Tease && pace < .35f;
            float peek = (1-pace)*Sin(clock*2.7f);
            float fallen = g.phase==Phase.Dead ? Ease(0,.42f,t) : 0;
            float bite = g.feeding ? .75f+.25f*Sin(clock*11) : 0;
            float sink = .29f*twist+.12f*wind+.11f*hit+.11f*shock+.23f*bite+.56f*fallen;
            float height = 1.074f - sink + .046f*bob - .06f*beast + .011f*breath + .08f*surge;
            hips.localPosition = new Vector3(.048f*pace*Sin(cycle),height,.31f*hit-.14f*wind);
            Bend(hips,0,0,3*pace*Sin(cycle)+fallen*89);
            Bend(ribs,4+31*beast+6*pace+56*twist-26*surge-19*wind+18*hit+2*breath-20*shock+47*bite,
                12*pace*Cos(cycle)-42*wind+39*rake+10*shake,6*peek-12*wind+8*hit);
            ribs.localScale = new Vector3(1+.19f*beast+.018f*breath,1+.12f*surge,1+.026f*breath);
            skull.localPosition = new Vector3(0,1.34f,.09f+beast*.23f);
            skull.localScale = Vector3.one*Lerp(1.19f,1,beast);
            Bend(skull,-16+5*beast-7*pace+41*twist+18*surge+7*shake-8*hit,
                -9*pace*Cos(cycle)+21*wind-23*rake+10*peek,stare?18*Sin(clock*1.7f):bias*7+9*shake);
            float split = Ease(.36f,.57f,growth);
            bool tearing=g.phase==Phase.Rise;
            mask.gameObject.SetActive(tearing ? growth<.39f : split<1);
            coat.gameObject.SetActive(tearing ? growth<.27f : growth<.56f);
            if (muzzle.gameObject.activeSelf != (split>0))
            {
                muzzle.gameObject.SetActive(split>0);
                jaw.gameObject.SetActive(split>0);
            }
            if (mantle.gameObject.activeSelf != (beast>0))
            {
                mantle.gameObject.SetActive(beast>0);
                foreach (var hand in claws) hand.gameObject.SetActive(beast>0);
            }
            mask.localScale = Vector3.one*Max(.001f,1-split);
            muzzle.localScale = new Vector3(split,split,split*split);
            jaw.localScale = Vector3.one*split;
            Bend(jaw,12+31*surge+23*hit+19*wind+4*breath+6*shake+30*bite);
            whiskers.localPosition = new Vector3(0,-.24f*split,-.18f*split);
            Bend(whiskers,-4+6*Sin(clock*5)*pace-14*twist,0,5*peek);
            coat.localScale = Vector3.one*(tearing?1:Max(.001f,1-Ease(.24f,.56f,growth)));
            mantle.localScale = Vector3.one*Max(.001f,Ease(.26f,.64f,growth));
            cap.localScale = Vector3.one*(1-.22f*beast);
            cap.localPosition = new Vector3(-.081f*beast,.086f*beast,-.063f*beast);
            Bend(cap,-7*beast+7*bob,0,6*Sin(cycle)*pace+(14+bias*8)*beast+13*shake);

            for (int i=0;i<2;i++)
            {
                int s=i*2-1;
                float plait = Ease(.41f,.79f,growth);
                braids[i].localScale = new Vector3(plait,plait*(.96f+.15f*bias),plait);
                Bend(braids[i],-19-9*surge-11*pace*Sin(cycle+.72f*s)-24*hit+4*breath,
                    12*s+22*rake, s*(12+6*surge)+23*wind-34*rake+6*shake);
                float step = Cos(cycle)*s*pace;
                float lift = Max(0,Sin(cycle)*s)*pace;
                // Two-link inverse kinematics keep the supporting paw on the floor during the crouch.
                float down = height-.132f-.23f*lift;
                float forward = -.47f*step-.31f*hit+.14f*wind;
                float length = Clamp(Sqrt(down*down+forward*forward),.12f,1.049f);
                float bend = Acos(Clamp((length*length-.54f*.54f-.51f*.51f)/(2*.54f*.51f),-1,1));
                float hip = -Atan2(forward,down)-Atan2(.51f*Sin(bend),.54f+.51f*Cos(bend));
                Bend(thighs[i],hip*Rad2Deg,0,s*(6+beast*5));
                Bend(shins[i],bend*Rad2Deg);
                Bend(toes[i],-(hip+bend)*Rad2Deg+18*lift,s*8);
                float attack = i==1 ? -135*wind-94*hit+39*rake : 29*wind-28*hit;
                float wave = stare && i==0 ? Ease(.65f,.91f,Sin(clock*2.8f)) : 0;
                if (g.phase==Phase.Guard || g.phase==Phase.Lure) wave=.85f+.15f*Sin(clock*12+s);
                Bend(arms[i],-29*step+12*beast-60*twist-(26+s*21)*surge+attack-72*wave,
                    i==1 ? 34*wind-46*rake : 0,s*(16+4*breath+30*twist+(17-11*s)*surge+wave*38+22*wind));
                Bend(wrists[i],-26-14*lift-22*beast-42*twist+33*hit-49*wave-17*s*surge,0,s*(5+wave*19*Sin(clock*19)));
                claws[i].localScale = Vector3.one*beast;
                Bend(claws[i],9+21*wind-21*hit+4*breath);
            }
            SpecialPose(g,t,clock,swing,wind,hit);
            if(shock>0)
            {
                hips.localPosition-=Vector3.up*(.26f*shock);
                skull.localRotation*=Quaternion.Euler(-28*shock,0,20*shock);
                for(int i=0;i<2;i++)
                    arms[i].localRotation*=Quaternion.Euler(-68*shock,0,(i*2-1)*52*shock);
            }
            if(held) pebble.position=Vector3.Lerp(wrists[1].TransformPoint(0,-.59f,.04f),g.rockFrom,
                Ease(.34f,.45f,t/rules.throwSeconds));
            for(int j=0;j<shell.Length;j++)
            {
                var part=shell[j];
                float begin=j<4?.39f:.27f;
                bool open=tearing && growth>=begin && growth<.94f;
                if(part.gameObject.activeSelf!=open) part.gameObject.SetActive(open);
                if(!open) continue;
                float rip=Ease(begin+.012f*(j%3),begin+.24f,growth);
                float fall=Ease(begin+.16f,.94f,growth);
                var outward=Vector3.ProjectOnPlane(hinges[j],Vector3.up).normalized;
                part.localPosition=hinges[j]+outward*(rip*(.75f+.12f*(j%4)));
                part.localRotation=Quaternion.AngleAxis(rip*(95+13*j),Vector3.Cross(Vector3.up,outward));
                part.position+=Vector3.up*(.27f*rip);
                part.position=Vector3.Lerp(part.position,new Vector3(part.position.x,g.feet.y+.04f,part.position.z),fall);
                part.localScale=Vector3.one*(1-.5f*rip)*(1-Ease(.79f,.94f,growth));
            }
            if (previous != g.phase) lastBeat=0;
            if (previous==Phase.Throw && g.phase==Phase.Lure) sound.Impact(g.rockTo);
            if (g.phase==Phase.Dead && previous!=g.phase) sound.Bite(hips.position);
            if (g.leader && g.phase==Phase.Rise && lastBeat < .25f && growth >= .25f) sound.Impact(hips.position);
            if (g.phase==Phase.Hunt && pace>.35f && Physics.Raycast(root.position+Vector3.up*.3f,Vector3.down,out var rock,.6f))
                sound.Step(rock.collider,rock.point,pace);
            if (g.leader && g.phase==Phase.Rise && lastBeat < .56f && growth >= .56f) sound.Roar(skull.position);
            if (g.phase==Phase.Slash && lastBeat < rules.contact && swing >= rules.contact) sound.Bite(jaw.position);
            if (beast>.85f && g.leader) sound.Breathe(skull.position,.88f,dt);
            if (previous==Phase.Shrink && g.phase!=previous) sound.Clear();
            lastBeat = g.phase==Phase.Slash ? swing : growth;
            previous = g.phase;
        }

        private void SpecialPose(BriarRing.Gnome g,float age,float clock,float swing,float wind,float hit)
        {
            bool stunned=g.phase==Phase.Stunned;
            dizziness.gameObject.SetActive(stunned);
            if(stunned)
            {
                float sit=Ease(0,.22f,age)*(1-Ease(rules.stunSeconds-.35f,rules.stunSeconds,age));
                hips.localPosition+=new Vector3(0,-.55f*sit,-.13f*sit);
                Bend(ribs,12,8*Sin(clock*3),6*Cos(clock*3));
                Bend(skull,-8,19*Sin(clock*4),15*Cos(clock*4));
                for(int i=0;i<2;i++)
                {
                    Bend(thighs[i],-85,0,(i*2-1)*25);
                    Bend(shins[i],75);
                    Bend(arms[i],-115,0,(i*2-1)*34);
                    Bend(wrists[i],-92);
                }
                dizziness.localPosition=Vector3.up*2.35f;
                dizziness.localRotation=Quaternion.Euler(13,clock*210,0);
            }
            if(g.phase==Phase.Throw)
            {
                float p=Clamp01(age/rules.throwSeconds);
                float load=Ease(0,.28f,p), release=Ease(.32f,.48f,p), settle=Ease(.55f,1,p);
                Bend(ribs,-12*load+30*release-18*settle,-36*load+65*release-29*settle);
                Bend(arms[1],-165*load+75*release+90*settle,0,35*(1-release));
                Bend(wrists[1],-88*(1-release));
            }
            if(g.phase!=Phase.Slash || g.attack==BriarRing.Attack.Claw) return;
            if(g.attack==BriarRing.Attack.Bite)
            {
                hips.localPosition+=Vector3.forward*(.33f*hit-.12f*wind);
                Bend(ribs,38-19*wind+(g.feeding?52:29)*hit);
                Bend(skull,-26-12*wind+17*hit);
                Bend(jaw,12+56*wind-5*hit);
                for(int i=0;i<2;i++) { Bend(arms[i],-58*hit+22*wind,0,(i*2-1)*24); Bend(wrists[i],-62); }
            }
            else
            {
                float coil=Ease(0,.27f,swing)*(1-Ease(.3f,.4f,swing));
                float air=InverseLerp(.32f,rules.contact,swing);
                float arc=swing>=.32f && swing<rules.contact?Sin(air*PI):0;
                hips.localPosition+=new Vector3(0,-.37f*coil+.68f*arc,0);
                Bend(ribs,67*coil+22*arc+16*hit);
                Bend(skull,-36*coil-19*arc);
                for(int i=0;i<2;i++)
                {
                    int side=i*2-1;
                    Bend(arms[i],-78*coil-126*arc-38*hit,0,side*(15+18*arc));
                    Bend(wrists[i],-23*coil-32*arc-47*hit);
                    Bend(thighs[i],-72*coil+27*arc,0,side*16);
                    Bend(shins[i],104*coil+25*arc);
                }
                Bend(jaw,13+35*arc+30*hit);
            }
        }
    }
}
