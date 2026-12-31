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
            float oldYaw=root.eulerAngles.y;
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
            bool moving=(g.phase is Phase.Hunt or Phase.Search) && !g.feeding;
            var planar=new Vector3(delta.x,0,delta.z);
            if(moving && planar.sqrMagnitude>.000001f)
                gaitDirection=Vector3.Slerp(gaitDirection,planar.normalized,1-Exp(-14*dt)).normalized;
            running=Lerp(running,Ease(1.95f,3.55f,distance/Max(.001f,dt)),1-Exp(-6*dt));
            bank=Lerp(bank,Clamp(DeltaAngle(oldYaw,root.eulerAngles.y)/Max(1,dt*235),-1,1),1-Exp(-9*dt));
            if(g.phase==Phase.Slash) pace=0;
            else stride+=distance*PI/Max(.28f,scale*(moving?Lerp(.92f,1.27f,running):1.15f));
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
            if(moving) Walk(cycle,scale,g.phase==Phase.Search);
            else supporting[0]=supporting[1]=false;
            SpecialPose(g,t,clock,swing,wind);
            if(split>0) FitHead(g.feet,dt,scale);
            else { recoil=Vector3.zero; tuck=0; }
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
            if(g.phase==Phase.Slash && g.attack==BriarRing.Attack.Leap &&
               lastBeat<rules.contact && swing>=rules.contact) sound.Impact(root.position);
            if (g.leader && g.phase==Phase.Rise && lastBeat < .56f && growth >= .56f) sound.Roar(skull.position);
            if (g.phase==Phase.Slash && lastBeat < rules.contact && swing >= rules.contact) sound.Bite(jaw.position);
            if (beast>.85f && g.leader) sound.Breathe(skull.position,.88f,dt);
            if (previous==Phase.Shrink && g.phase!=previous) sound.Clear();
            lastBeat = g.phase==Phase.Slash ? swing : growth;
            previous = g.phase;
        }

        // The server tests the route. Each peer also has to fit the animated
        // skull between network samples, including turns and the bite follow-through.
        private readonly RaycastHit[] surfaces=new RaycastHit[12];
        private Vector3 recoil;
        private float tuck;

        // Split each generated mesh into short sections once. Project their
        // boxes onto the wall normal instead of guessing how far a tooth extends.
        private readonly Bounds[] upperHull,lowerHull;
        private static Bounds[] Sections(Transform bone)
        {
            var mesh=bone.GetComponent<MeshFilter>().sharedMesh;
            var bounds=mesh.bounds;
            var boxes=new Bounds[16];
            var used=new bool[boxes.Length];
            foreach(var p in mesh.vertices)
            {
                int row=Min(3,(int)(4*InverseLerp(bounds.min.y,bounds.max.y,p.y)));
                int column=Min(3,(int)(4*InverseLerp(bounds.min.z,bounds.max.z,p.z)));
                int i=4*row+column;
                if(used[i]) boxes[i].Encapsulate(p);
                else { boxes[i]=new Bounds(p,Vector3.zero); used[i]=true; }
            }
            return boxes;
        }

        private static float Support(Transform bone,Bounds[] boxes,Vector3 normal)
        {
            var axis=bone.localToWorldMatrix.transpose.MultiplyVector(normal);
            var extent=new Vector3(Abs(axis.x),Abs(axis.y),Abs(axis.z));
            float low=0;
            foreach(var box in boxes)
                low=Min(low,Vector3.Dot(axis,box.center)-Vector3.Dot(extent,box.extents));
            return Vector3.Dot(normal,bone.position)+low;
        }

        private void FitHead(Vector3 feet,float dt,float scale)
        {
            // Use authoritative feet even when the displayed root is interpolating.
            var origin=feet+Vector3.up*Mathf.Clamp(skull.position.y-feet.y,.65f,2.38f);
            var push=Vector3.zero;
            Probe(origin,skull.position,.39f*scale,ref push);
            Probe(origin,muzzle.TransformPoint(0,-.08f,.745f),.27f*scale,ref push);
            Probe(origin,jaw.TransformPoint(0,-.09f,.47f),.28f*scale,ref push);

            // Straighten the spine before pulling the neck back. Let go gradually
            // when the wall ends, but never ease into an obstruction.
            float bend=Clamp(Vector3.Dot(push,-root.forward)*44,0,36);
            tuck=Max(bend,MoveTowards(tuck,0,dt*132));
            ribs.localRotation*=Quaternion.Euler(-tuck,0,0);
            skull.localRotation*=Quaternion.Euler(tuck*1.35f,0,0);
            push=Vector3.Lerp(recoil,Vector3.zero,1-Exp(-16*dt));
            for(int side=-1;side<=1;side+=2)
            {
                Probe(origin,muzzle.TransformPoint(.37f*side,-.06f,.015f),.36f*scale,ref push);
                Probe(origin,muzzle.TransformPoint(.414f*side,.45f,-.15f),.34f*scale,ref push);
            }
            Probe(origin,skull.position,.42f*scale,ref push);
            Probe(origin,jaw.TransformPoint(0,-.10f,.42f),.33f*scale,ref push);
            Probe(origin,muzzle.TransformPoint(0,-.16f,.48f),.38f*scale,ref push);
            Probe(origin,muzzle.TransformPoint(0,-.08f,.756f),.285f*scale,ref push);
            skull.position+=push;
            recoil=push;
        }

        private void Probe(Vector3 origin,Vector3 center,float radius,ref Vector3 push)
        {
            var end=center+push;
            var path=end-origin;
            float distance=path.magnitude;
            if(distance<.001f) return;
            int count=Physics.SphereCastNonAlloc(origin,radius,path/distance,surfaces,distance+.025f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var hit=surfaces[i];
                if(hit.collider is CharacterController || (hit.rigidbody && !hit.rigidbody.isKinematic)) continue;
                var normal=hit.normal;
                float low=Min(Support(muzzle,upperHull,normal),Support(jaw,lowerHull,normal));
                float depth=.025f+Vector3.Dot(hit.point-push,normal)-low;
                if(depth>0) push+=normal*depth;
            }
        }

        private readonly Vector3[] planted=new Vector3[2];
        private readonly bool[] supporting=new bool[2];
        private Vector3 gaitDirection=Vector3.forward;
        private float running,bank;

        private void Walk(float cycle,float scale,bool search)
        {
            float lean=Sin(cycle)*pace;
            hips.localPosition+=new Vector3(.055f*lean,(-.058f*running-.04f*Abs(lean))*pace,0);
            Bend(hips,0,9*lean,4*lean+bank*5);
            Bend(ribs,35+running*13+(search?9:0)+4*Cos(cycle*2)*pace,-19*lean,-6*lean+bank*8);
            Bend(skull,-12-running*12+(search?4:0)+3*Sin(cycle*2),9*lean+(search?Sin(cycle*.61f)*18:0),-bank*6);
            for(int i=0;i<2;i++)
            {
                int side=2*i-1;
                float u=Repeat(cycle/(2*PI)+i*.5f,1);
                float support=Lerp(.59f,.42f,running);
                bool down=u<support;
                float swing=InverseLerp(support,1,u);
                float lift=Sin(PI*swing)*pace;
                float extent=.53f*pace;
                float step=down?1-2*u/support:2*SmoothStep(0,1,swing)-1;
                var foot=new Vector3(side*.31f,.134f,0)+gaitDirection*(step*extent);
                var target=root.TransformPoint(foot);
                var up=Vector3.up;
                bool grounded=Physics.Raycast(target+Vector3.up*.39f,Vector3.down,out var rock,.92f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && rock.collider is not CharacterController;
                if(grounded)
                {
                    target.y=rock.point.y+.134f*scale;
                    up=rock.normal;
                }
                if(down && !supporting[i])
                {
                    planted[i]=target;
                    if(grounded) sound.Step(rock.collider,rock.point,pace*(search?.65f:1));
                }
                supporting[i]=down;
                if(down) target=Vector3.Lerp(target,planted[i],Ease(.15f,.7f,pace)*(1-Ease(.77f,1,u/support)));
                target.y+=lift*scale*(.155f+.16f*running);

                // Aim a two-link leg at the planted world point, including lateral steps.
                var d=hips.InverseTransformPoint(target)-thighs[i].localPosition;
                float length=Clamp(d.magnitude,.16f,1.049f);
                float knee=Acos(Clamp((length*length-.54f*.54f-.51f*.51f)/(2*.54f*.51f),-1,1));
                float hip=-Atan2(.51f*Sin(knee),.54f+.51f*Cos(knee));
                thighs[i].localRotation=Quaternion.FromToRotation(Vector3.down,d.normalized)*Quaternion.Euler(hip*Rad2Deg,0,0);
                Bend(shins[i],knee*Rad2Deg);
                toes[i].rotation=Quaternion.FromToRotation(Vector3.up,up)*root.rotation*Quaternion.Euler(23*lift,side*7,0);
                float pendulum=step*pace;
                Bend(arms[i],10+pendulum*(30+16*running)-10*running,-9*side*running,side*(15+6*lift));
                Bend(wrists[i],-44-13*lift-22*running+9*pendulum,0,side*6);
                Bend(claws[i],9+lift*17);
            }
        }

        private void Brace(int i,float weight)
        {
            if(weight<=0) return;
            // Fold the elbow backward. The knuckles stay down as the shoulders
            // absorb the landing instead of swinging up past the wolf's ears.
            int side=2*i-1;
            var target=root.TransformPoint(side*.77f,.198f,1.18f);
            if(Physics.Raycast(target+Vector3.up*.39f,Vector3.down,out var rock,.94f,
               Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && rock.collider is not CharacterController)
                target.y=rock.point.y+.198f*root.localScale.y;
            var d=ribs.InverseTransformPoint(target)-arms[i].localPosition;
            float bend=Acos(Clamp((d.sqrMagnitude-.56f*.56f-.625f*.625f)/(2*.56f*.625f),-1,1));
            float shoulder=Atan2(.625f*Sin(bend),.56f+.625f*Cos(bend));
            var aim=Quaternion.FromToRotation(Vector3.down,d.normalized)*Quaternion.Euler(shoulder*Rad2Deg,0,0);
            arms[i].localRotation=Quaternion.Slerp(arms[i].localRotation,aim,weight);
            wrists[i].localRotation=Quaternion.Slerp(wrists[i].localRotation,Quaternion.Euler(-bend*Rad2Deg,0,0),weight);
            claws[i].rotation=Quaternion.Slerp(claws[i].rotation,root.rotation*Quaternion.Euler(-53,side*11,0),weight);
        }

        private void SpecialPose(BriarRing.Gnome g,float age,float clock,float swing,float wind)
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
            if(g.phase!=Phase.Slash) return;
            // Blend from the idle rig and recover before the server unlocks movement.
            float ready=Ease(0,.18f,swing)*(1-Ease(.78f,1,swing));
            float contact=rules.contact;
            float drive=Ease(contact-.16f,contact,swing)*(1-Ease(contact+.065f,1,swing));
            float recoil=Ease(contact,contact+.09f,swing)*(1-Ease(contact+.09f,1,swing));
            if(g.attack==BriarRing.Attack.Claw)
            {
                // Reach past the target and decelerate across the opposite hip.
                var slash=Ease(contact-.13f,contact+.12f,swing)*(1-Ease(contact+.12f,1,swing));
                Bend(ribs,35-17*wind+18*drive, -48*wind+53*slash,-13*wind+16*slash);
                Bend(skull,-11+10*wind-23*drive,33*wind-42*slash,-8*slash);
                Bend(arms[1],12-172*wind-141*drive+37*slash,52*wind-62*slash,16+41*wind+19*drive);
                Bend(wrists[1],-48+36*drive-25*slash,-17*slash,5+17*wind);
                Bend(arms[0],12-58*wind+36*drive,18*drive,-16-26*drive);
                Bend(claws[1],9+24*wind-32*drive+18*slash);
                return;
            }
            if(g.attack==BriarRing.Attack.Bite)
            {
                float snap=Ease(contact-.065f,contact+.015f,swing);
                float tug=Sin(InverseLerp(contact,1,swing)*PI*2)*recoil;
                hips.localPosition+=Vector3.forward*(.17f*drive-.12f*wind-.16f*recoil);
                Bend(ribs,35-16*wind+(g.feeding?52:26)*drive-12*recoil,12*tug,7*tug);
                Bend(skull,-11-17*wind-16*drive+9*recoil,17*tug,-14*tug);
                Bend(jaw,12+46*Ease(.1f,contact-.1f,swing)*(1-snap)-13*drive);
                for(int i=0;i<2;i++)
                {
                    int side=i*2-1;
                    Bend(arms[i],12-71*drive+21*wind,side*12*drive,side*(16+14*ready));
                    Bend(wrists[i],-48-15*ready+12*tug);
                }
                return;
            }

            float coil=Ease(0,.245f,swing)*(1-Ease(.255f,.36f,swing));
            float flight=InverseLerp(.32f,contact,swing);
            float air=4*flight*(1-flight);
            float reach=Ease(.26f,.39f,swing)*(1-Ease(contact,contact+.15f,swing));
            float land=Ease(contact-.035f,contact+.085f,swing)*(1-Ease(contact+.085f,.96f,swing));
            hips.localPosition=new Vector3(0,1.014f-.37f*coil+.68f*air-.39f*land,.22f*reach-.19f*coil);
            Bend(ribs,35+29*coil+19*air+26*land,0,4*land);
            Bend(skull,-11-26*coil-32*air-18*land);
            for(int i=0;i<2;i++)
            {
                int side=i*2-1;
                Bend(arms[i],12-71*coil-132*reach*(1-land)-69*land,0,side*(16+14*air));
                Bend(wrists[i],-48+31*coil+32*air-14*land);
                Bend(thighs[i],-32-37*coil+47*air-31*land+side*13*air,0,side*(11+7*land));
                Bend(shins[i],65+48*coil+30*air+46*land);
                Bend(toes[i],-33-11*coil-15*land+13*air,side*8);
                Brace(i,Max(coil,land));
            }
            Bend(jaw,12+35*air+19*reach);
        }
    }
}
