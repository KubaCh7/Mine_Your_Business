using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;
using System.Collections.Generic;

namespace MineYourBusiness.Monsters
{
    // One encounter, one server clock. Only the culprit loses sight of the transformation.
    [DefaultExecutionOrder(155)]
    public sealed partial class BriarRing : NetworkBehaviour
    {
        public enum Phase : byte { Tease, Grudge, Stalk, Guard, Throw, Lure, Caught, Dead, Rise, Hunt, Slash, Shrink, Stunned, Search }
        public enum Attack : byte { Claw, Bite, Leap }
        public struct Gnome : INetworkSerializeByMemcpy, System.IEquatable<Gnome>
        {
            public Vector3 feet, aim, rockFrom, rockTo;
            public double thrown, flinch;
            public Attack attack;
            public float yaw;
            public int seed;
            public bool leader, feeding;
            public double start;
            public ulong target;
            public Phase phase;
            public bool Equals(Gnome g) => feet.Equals(g.feet) && yaw == g.yaw && seed == g.seed && leader == g.leader &&
                start == g.start && phase == g.phase && target == g.target && feeding==g.feeding && aim.Equals(g.aim) && rockFrom.Equals(g.rockFrom) && rockTo.Equals(g.rockTo) && thrown==g.thrown && attack==g.attack && flinch==g.flinch;
        }

        private sealed class Intent
        {
            internal double next, hidden;
            internal Vector3 offset;
            internal float wait;
            internal bool struck;
            internal Vector3 seen, patrol, lastMark, destination;
            internal bool hasMark, hasClue;
            internal double seenAt = double.NegativeInfinity, wander;
            internal bool blocked;
            internal Vector3 takeoff;
            internal double leapReady, closeUntil;
            internal int turnSide;
        }

        public BriarSettings rules;
        public Shader shader;
        private NetworkList<Gnome> pack;
        private readonly List<Intent> minds = new();
        private readonly List<BriarRig> rigs = new();
        private Material paint;
        private double last, retry;
        private int desired, seed, angry = -1;
        private CaveTest.World cave;
        private int helper = -1, striker;
        private bool rolled;
        private double nextSwing, lureEnd, release;
        private Vector3 escape;
        private bool Distracted(double now) => helper >= 0 &&
            (pack[helper].phase is Phase.Lure or Phase.Caught ||
             (pack[helper].phase==Phase.Throw && now>=pack[helper].thrown+rules.rockFlight) || now<release);
        private double Now => NetworkManager.ServerTime.Time;
        public int Count => pack.Count;
        internal static BriarRing Active { get; private set; }
        public Gnome At(int i) => pack[i];
        public void SetCave(CaveTest.World world) => cave = world;
        private void Awake() => pack = new NetworkList<Gnome>();

        public override void OnNetworkSpawn()
        {
            if (IsClient) paint = new Material(shader);
            if (!IsServer) return;
            Active=this;
            desired = 0;
            seed = Random.Range(1,100000000);
            last = Now;
            GameEvents.NoiseMade += Noise;
        }

        public override void OnNetworkDespawn()
        {
            GameEvents.NoiseMade -= Noise;
            if(Active==this) Active=null;
            foreach (var rig in rigs) rig.Dispose();
            rigs.Clear();
            if (paint) Destroy(paint);
        }

        private bool Eligible(IPlayer p) => p != null && p.Body && p.IsAlive &&
            (!cave || Vector3.Distance(p.Body.position,cave.spawn) > rules.stationRadius);

        private IPlayer PlayerFor(int i, bool locked)
        {
            var all = PlayerRegistry.All;
            for (int j = 0; j < all.Count; j++)
            {
                var player = all[(i+j)%all.Count];
                if (Eligible(player) && (!locked || player.ClientId == pack[i].target)) return player;
            }
            return null;
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            double now = Now;
            if (IsServer && now-last >= 1/rules.stepRate)
            {
                float dt = Mathf.Min(.12f,(float)(now-last));
                last = now;
                if (angry<0)
                {
                    int players=0;
                    foreach(var p in PlayerRegistry.All) if(p.Body && p.IsAlive) players++;
                    desired = Mathf.Clamp(players,1,4)*rules.perPlayer;
                    // A sacrifice is permanent. Dead members still count towards the quota.
                    while(Count>desired)
                    {
                        pack.RemoveAt(Count-1);
                        minds.RemoveAt(minds.Count-1);
                        if(helper>=Count) helper=-1;
                    }
                }
                if (angry < 0 && Count < desired && now >= retry)
                {
                    retry = now + .5;
                    while (Count < desired && PlayerFor(Count,false) is IPlayer player &&
                           FindFloor(player, out var feet))
                    {
                        minds.Add(new Intent());
                        pack.Add(new Gnome { feet = feet, seed = seed+Count, start = now });
                    }
                }
                if (angry<0 || pack[angry].phase<Phase.Rise) CheckBoots(now);
                else Coordinate(now,dt);
                for (int i=0;i<Count;i++) Think(i,pack[i],now,dt);
            }
            if (!IsClient) return;
            while(rigs.Count>Count) { rigs[rigs.Count-1].Dispose(); rigs.RemoveAt(rigs.Count-1); }
            while (rigs.Count < Count)
                rigs.Add(new BriarRig(transform,paint,rules,pack[rigs.Count]));
            for (int i=0;i<Count;i++) rigs[i].Pose(pack[i],now,Time.deltaTime);
        }

        private static Vector3 Flat(Vector3 v) => new(v.x,0,v.z);
        private const QueryTriggerInteraction Ignore = QueryTriggerInteraction.Ignore;
        private const int Layers = Physics.DefaultRaycastLayers;
        private readonly Collider[] obstacles = new Collider[12];

        private bool Ground(Vector3 point, float range, bool large, out Vector3 floor)
        {
            floor = point;
            if (!Physics.Raycast(point+Vector3.up*range,Vector3.down,out var hit,range*2,Layers,Ignore) ||
                hit.normal.y < .69f || hit.rigidbody || hit.collider is CharacterController ||
                (cave && hit.point.y < cave.water+.08f)) return false;
            floor = hit.point;
            int count = Physics.OverlapCapsuleNonAlloc(floor+Vector3.up*(large?.58f:.21f),
                floor+Vector3.up*(large?2.54f:.54f),large?.43f:.15f,obstacles,Layers,Ignore);
            // A boot may overlap the entire gnome immediately after a stomp.
            for (int i=0;i<count;i++)
                if (large || obstacles[i] is not CharacterController) return false;
            return count < obstacles.Length;
        }

        private bool FindFloor(IPlayer p, out Vector3 result)
        {
            for (int k=0;k<24;k++)
            {
                var point = p.Body.position + Quaternion.Euler(0,Random.Range(95f,265f),0) *
                    p.Body.forward * Random.Range(2.4f,5.4f);
                if (!Ground(point,1.3f,false,out var floor) ||
                    !PitSites.Clear(floor+Vector3.up*.4f,p.Body.position+Vector3.up,p.Body)) continue;
                bool free = true;
                foreach (var other in pack)
                    if ((other.feet-floor).sqrMagnitude < .58f) free = false;
                if (free) { result = floor; return true; }
            }
            result = default;
            return false;
        }

        private void Noise(NoiseInfo hit)
        {
            if (angry>=0)
            {
                foreach(var p in PlayerRegistry.All)
                    if(p.ClientId==hit.SourceClientId && Eligible(p))
                        for(int i=0;i<Count;i++)
                            if(pack[i].phase==Phase.Search && Vector3.Distance(pack[i].feet,hit.Position)<hit.Radius &&
                               PitSites.Clear(pack[i].feet+Vector3.up,hit.Position+Vector3.up,p.Body))
                            { minds[i].seen=hit.Position; minds[i].hasClue=true; minds[i].wander=0; }
                return;
            }
            if (hit.Kind != NoiseKind.ItemDrop) return;
            for (int i=0;i<Count;i++)
                if (Vector3.Distance(hit.Position,pack[i].feet) < .48f && Offend(i,hit.SourceClientId)) return;
        }

        // Test the small silhouettes before the first solid surface. No colliders blocking boots.
        internal bool Strike(ulong owner, Vector3 eye, Vector3 ray, float reach, out Vector3 point)
        {
            point = default;
            if (!IsServer || !IsSpawned || angry >= 0) return false;
            int best = -1;
            for (int i=0;i<Count;i++)
            {
                if (pack[i].phase!=Phase.Tease) continue;
                var delta = pack[i].feet + Vector3.up*.34f - eye;
                float t = Vector3.Dot(delta,ray);
                float chord = .074f - (delta-ray*t).sqrMagnitude;
                if (t <= 0 || chord < 0) continue;
                t = Mathf.Max(0,t-Mathf.Sqrt(chord));
                if (t > reach) continue;
                best = i;
                reach = t;
            }
            point = eye + ray*reach;
            return best >= 0 && Offend(best,owner);
        }

        private struct Boot
        {
            public Vector3 feet;
            public int contacts;
        }
        private readonly Dictionary<ulong,Boot> boots = new();

        // Sweep between authoritative player samples. A teleport only tests its landing.
        internal static bool Crossed(Vector3 from,Vector3 to,Vector3 feet,float radius)
        {
            var delta=to-from;
            var flat=Flat(delta);
            float t=delta.sqrMagnitude>2.25f || flat.sqrMagnitude<.00001f ? 1 :
                Mathf.Clamp01(Vector3.Dot(feet-from,flat)/flat.sqrMagnitude);
            var gap=from+t*delta-feet;
            return Mathf.Abs(gap.y)<=.32f && Flat(gap).sqrMagnitude<=radius*radius;
        }

        private void CheckBoots(double now)
        {
            foreach(var p in PlayerRegistry.All)
            {
                if(!Eligible(p)) { boots.Remove(p.ClientId); continue; }
                var to=p.Body.position;
                bool known=boots.TryGetValue(p.ClientId,out var last);
                var from=known?last.feet:to;
                int contacts=0;
                bool triggered=false;
                for(int i=0;i<Count;i++)
                {
                    var g=pack[i];
                    if(g.phase>Phase.Stalk) continue;
                    int bit=1<<i;
                    bool held=(last.contacts&bit)!=0;
                    if(Crossed(to,to,g.feet,rules.stompRadius+(held?.1f:0))) contacts|=bit;
                    if(held || triggered || (known && (to-from).sqrMagnitude<.000001f) ||
                       !Crossed(from,to,g.feet,rules.stompRadius) ||
                       !PitSites.Clear(g.feet+Vector3.up*.23f,to+Vector3.up*.23f,p.Body)) continue;
                    if(angry<0)
                    {
                        if(!Offend(i,p.ClientId)) continue;
                        g=pack[i];
                    }
                    else
                    {
                        var lead=pack[angry];
                        if(lead.phase==Phase.Grudge)
                            minds[angry].wait=Mathf.Min(minds[angry].wait,(float)(now-lead.start)+rules.repeatWait);
                    }
                    g.flinch=now;
                    pack[i]=g;
                    triggered=true;
                }
                boots[p.ClientId]=new Boot { feet=to, contacts=contacts };
            }
        }

        private bool Offend(int i, ulong culprit)
        {
            if (angry >= 0 || pack[i].phase != Phase.Tease) return false;
            foreach (var p in PlayerRegistry.All)
            {
                if (p.ClientId != culprit || !Eligible(p)) continue;
                var g = pack[i];
                angry = i;
                g.target = culprit;
                minds[i].wait = Random.Range(rules.minWait,rules.maxWait);
                minds[i].hidden = 0;
                Set(ref g,Phase.Grudge,Now);
                pack[i] = g;
                return true;
            }
            return false;
        }

        private static void Set(ref Gnome g, Phase phase, double time)
        {
            g.phase = phase;
            g.start = time;
        }

        private void Signal(Phase phase, double now, IPlayer victim)
        {
            if (phase==Phase.Rise)
            {
                boots.Clear();
                markCount=markNext=0;
                if (!rolled)
                {
                    rolled = true;
                    if (Count>1 && Random.value<rules.helperChance)
                    {
                        // Choose one companion with a short route to the ambush.
                        float best = float.MaxValue;
                        for (int j=0;j<Count;j++)
                        {
                            if (j==angry) continue;
                            float d = Vector3.Distance(pack[j].feet,pack[angry].feet);
                            if (d>=best) continue;
                            helper = j;
                            best = d;
                        }
                    }
                }
                if (helper==angry) helper=-1;
                striker = angry;
                nextSwing = now+rules.riseSeconds;
            }
            for (int j=0;j<Count;j++)
            {
                var member = pack[j];
                if (member.phase==Phase.Dead) continue;
                member.leader = j==angry && phase!=Phase.Tease;
                member.feeding = false;
                var next = phase;
                if (phase==Phase.Rise)
                {
                    member.target = victim.ClientId;
                    minds[j].seen=victim.Body.position;
                    minds[j].seenAt=now;
                    minds[j].hasMark=false;
                    minds[j].hasClue=true;
                    var direction = Flat(victim.Body.position-member.feet);
                    if (direction.sqrMagnitude>.001f) member.yaw = Quaternion.LookRotation(direction).eulerAngles.y;
                    if (j==helper) next = Phase.Guard;
                }
                else if (j==helper)
                    next = member.phase is Phase.Lure or Phase.Caught ? Phase.Dead : Phase.Tease;
                Set(ref member,next,now);
                pack[j] = member;
            }
            if (phase==Phase.Tease) { angry = -1; release=0; }
        }

        // Only the server chooses the sacrifice and the order of the bites.
        private void Coordinate(double now,float dt)
        {
            var lead = pack[angry];
            if (lead.phase==Phase.Shrink)
            {
                if (now-lead.start>=rules.shrinkSeconds) Signal(Phase.Tease,now,null);
                return;
            }
            var victim = PlayerFor(angry,true) ?? PlayerFor(angry,false);
            if (victim==null)
            {
                Signal(Phase.Shrink,now,null);
                return;
            }
            var feet = victim.Body.position;
            bool ready = lead.phase==Phase.Hunt || (lead.phase==Phase.Rise && now-lead.start>=rules.riseSeconds);
            if (helper>=0 && pack[helper].phase==Phase.Guard && ready)
            {
                foreach (var wolf in pack)
                {
                    if (wolf.phase is not (Phase.Rise or Phase.Hunt) || Vector3.Distance(wolf.feet,feet)>rules.rescueRange ||
                        !PitSites.Clear(wolf.feet+Vector3.up,feet+Vector3.up,victim.Body)) continue;
                    var bait = pack[helper];
                    escape = Flat(bait.feet-feet).normalized;
                    if (escape.sqrMagnitude<.1f) escape = -victim.Body.forward;
                    Set(ref bait,Phase.Throw,now);
                    bait.thrown=now+rules.throwSeconds*.45f;
                    bait.rockFrom=bait.feet+Vector3.up*.48f;
                    bait.rockTo=HeadPosition(wolf);
                    var aim=Flat(bait.rockTo-bait.rockFrom);
                    if(aim.sqrMagnitude>.001f) bait.yaw=Quaternion.LookRotation(aim).eulerAngles.y;
                    pack[helper]=bait;
                    lureEnd=now+rules.throwSeconds+rules.lureSeconds;
                    nextSwing=lureEnd+rules.feastSeconds;
                    break;
                }
            }
            if(helper>=0 && pack[helper].phase==Phase.Throw)
            {
                var bait=pack[helper];
                if(now>=System.Math.Max(bait.start+rules.throwSeconds,bait.thrown+rules.rockFlight))
                {
                    Set(ref bait,Phase.Lure,now);
                    pack[helper]=bait;
                }
                return;
            }
            if (helper>=0 && pack[helper].phase==Phase.Lure)
            {
                var bait = pack[helper];
                float nearest=float.MaxValue;
                Vector3 pursuit=Vector3.zero;
                for(int j=0;j<Count;j++)
                {
                    var wolf=pack[j];
                    if(wolf.phase!=Phase.Hunt) continue;
                    var delta=wolf.feet-bait.feet;
                    if(delta.sqrMagnitude<nearest) { nearest=delta.sqrMagnitude; pursuit=Flat(delta); }
                    if(delta.magnitude>rules.killReach ||
                       Physics.Linecast(wolf.feet+Vector3.up,bait.feet+Vector3.up*.35f,Layers,Ignore)) continue;
                    if(now>=lureEnd)
                    {
                        wolf.feeding=true;
                        wolf.attack=Attack.Bite;
                        var aim=Flat(bait.feet-wolf.feet);
                        if(aim.sqrMagnitude>.001f) wolf.yaw=Quaternion.LookRotation(aim).eulerAngles.y;
                        Set(ref wolf,Phase.Slash,now);
                        minds[j].struck=true;
                        pack[j]=wolf;
                        Set(ref bait,Phase.Caught,now);
                        pack[helper]=bait;
                        return;
                    }
                    break;
                }
                // Double back if the helper slipped under a ledge the wolves cannot enter.
                bool returning=now>=lureEnd;
                if (!returning || pursuit.sqrMagnitude>.01f)
                {
                    if(returning) escape=pursuit.normalized;
                    for (int k=0;k<8;k++)
                    {
                        var dir=Quaternion.Euler(0,((k+1)/2)*45*(k%2==0?1:-1),0)*escape;
                        var step=bait.feet+dir*dt*rules.speed*.56f;
                        if (!Ground(step,.34f,!returning,out var floor) ||
                            Physics.Linecast(bait.feet+Vector3.up*.29f,floor+Vector3.up*.29f,Layers,Ignore)) continue;
                        escape=dir;
                        bait.feet=floor;
                        bait.yaw=Quaternion.LookRotation(dir).eulerAngles.y;
                        break;
                    }
                }
                pack[helper]=bait;
                return;
            }
            if(helper>=0 && pack[helper].phase==Phase.Caught)
            {
                var bait=pack[helper];
                if(now-bait.start>=rules.biteSeconds*rules.contact)
                {
                    Set(ref bait,Phase.Dead,now);
                    release=nextSwing=now+rules.feastSeconds;
                    pack[helper]=bait;
                }
                return;
            }
            if (now<nextSwing || lead.phase==Phase.Rise) return;
            float best=float.MaxValue;
            for (int j=0;j<Count;j++)
            {
                var wolf=pack[j];
                if (wolf.phase!=Phase.Hunt) continue;
                var quarry=VisiblePlayer(wolf);
                if(quarry==null) continue;
                float cost=Vector3.Distance(quarry.Body.position,wolf.feet)+(j==striker?0:.45f);
                if (cost>=best) continue;
                best=cost;
                striker=j;
            }
        }

        private void Think(int i,Gnome g,double now,float dt)
        {
            if (g.phase is Phase.Guard or Phase.Throw or Phase.Lure or Phase.Caught or Phase.Dead or Phase.Shrink) return;
            if(helper>=0 && pack[helper].phase==Phase.Throw && !Distracted(now) && g.phase==Phase.Hunt) return;
            if(g.phase==Phase.Stunned)
            {
                if(now-g.start>=rules.stunSeconds)
                {
                    Set(ref g,Phase.Search,now);
                    minds[i].seenAt=double.NegativeInfinity;
                    minds[i].wander=0;
                    pack[i]=g;
                }
                return;
            }
            var brain = minds[i];
            var p = PlayerFor(i,angry==i || g.phase>=Phase.Rise);
            double age = now-g.start;
            if(g.phase==Phase.Rise && age<rules.riseSeconds) return;
            if(p==null && g.phase>=Phase.Rise)
            {
                p=PlayerFor(i,false);
                if(g.phase==Phase.Slash) brain.struck=true;
            }
            if (p==null)
            {
                if (angry==i && g.phase<Phase.Rise)
                {
                    angry=-1;
                    Set(ref g,Phase.Tease,now);
                    pack[i]=g;
                }
                return;
            }
            bool diverted = Distracted(now);
            bool hunting=g.phase>=Phase.Rise;
            bool visible=!hunting;
            if(g.phase==Phase.Rise) Set(ref g,Phase.Hunt,now);
            if(diverted && g.phase==Phase.Search) Set(ref g,Phase.Hunt,now);
            if(hunting && !diverted && g.phase!=Phase.Slash)
            {
                var found=VisiblePlayer(g);
                if(found!=null) { p=found; g.target=p.ClientId; visible=true; }
                else visible=false;
                if(visible) { brain.seen=p.Body.position; brain.seenAt=now; brain.hasClue=true; brain.wander=0; }
                else if(now-brain.seenAt>rules.memorySeconds)
                {
                    if(g.phase!=Phase.Search) { Set(ref g,Phase.Search,now); brain.wander=0; }
                    Patrol(ref g,brain,dt,now);
                    pack[i]=g;
                    return;
                }
                if(visible && g.phase==Phase.Search) Set(ref g,Phase.Hunt,now);
            }
            var feet = diverted ? pack[helper].feet : hunting && !visible && g.phase!=Phase.Slash ? brain.seen : p.Body.position;
            var toward = Flat(feet-g.feet);
            float distance = toward.magnitude;
            bool large = g.phase >= Phase.Rise;
            if (g.phase == Phase.Slash)
            {
                float duration=rules.Duration(g.attack);
                if(g.attack==Attack.Leap) Leap(ref g,brain,(float)age/duration);
                toward=Flat(feet-g.feet);
                float reach=g.attack==Attack.Bite?rules.reach*.68f:rules.reach;
                if (!brain.struck && age >= duration*rules.contact)
                {
                    brain.struck = true;
                    if (!brain.blocked && !diverted && Vector3.Distance(feet,g.feet) <= reach &&
                        Corridor(g.feet,toward.normalized,Mathf.Max(.05f,toward.magnitude-.32f)) &&
                        Vector3.Dot(Quaternion.Euler(0,g.yaw,0)*Vector3.forward,toward.normalized) > .4f &&
                        PitSites.Clear(g.feet+Vector3.up*1.6f,feet+Vector3.up,p.Body))
                        p.ServerTakeDamage(rules.Damage(g.attack),DeathCause.Monster);
                }
                if (age >= duration) Set(ref g,Phase.Hunt,now);
                pack[i] = g;
                return;
            }

            if (g.phase == Phase.Grudge && age >= brain.wait) Set(ref g,Phase.Stalk,now);
            if (!large && distance > 14 && now >= brain.next)
            {
                brain.next = now + rules.minWhim;
                bool watched = false;
                foreach (var observer in PlayerRegistry.All)
                {
                    if (!Eligible(observer)) continue;
                    var direction = g.feet-observer.Body.position;
                    if (Vector3.Dot(direction.normalized,observer.Body.forward) > -.2f &&
                        PitSites.Clear(g.feet+Vector3.up*.4f,observer.Body.position+Vector3.up,observer.Body))
                        watched=true;
                }
                if (!watched && FindFloor(p,out var spot))
                {
                    g.feet = spot;
                    pack[i] = g;
                    return;
                }
            }
            if (!large && now >= brain.next)
            {
                brain.next = now+Random.Range(rules.minWhim,rules.maxWhim);
                var dir = Quaternion.Euler(0,Random.Range(-135f,135f),0)*(-toward.normalized);
                brain.offset = Random.value < .25f ? Vector3.zero : dir*Random.Range(1.1f,3.8f);
            }
            var goal = toward + brain.offset;
            float speed = 1.65f + .18f*(g.seed%5);
            if (g.phase == Phase.Stalk)
            {
                // Try side offsets in a narrow tunnel if the centre is under a low ceiling.
                var back=-Flat(p.Body.forward).normalized;
                goal=toward+back*2.85f;
                if(!Ground(feet+back*2.85f,.85f,true,out _))
                    for(int candidate=1;candidate<=6;candidate++)
                    {
                        float angle=(candidate%2==0?1:-1)*((candidate+1)/2)*12;
                        var offset=Quaternion.Euler(0,angle,0)*back*2.6f;
                        if(!Ground(feet+offset,.85f,true,out var spot) ||
                           !PitSites.Clear(spot+Vector3.up,feet+Vector3.up,p.Body)) continue;
                        goal=Flat(spot-g.feet);
                        break;
                    }
                speed = 4;
                // A conservative rear cone stays out of view even with a wide horizontal FOV.
                bool hidden = Vector3.Dot(toward.normalized,p.Body.forward) > .74f &&
                    distance > 2 && distance < 4.3f && Mathf.Abs(feet.y-g.feet.y) < .85f &&
                    Ground(g.feet,.28f,true,out _) &&
                    PitSites.Clear(g.feet+Vector3.up,feet+Vector3.up,p.Body);
                if (!hidden) brain.hidden = 0;
                else if (brain.hidden == 0) brain.hidden = now;
                else if (now-brain.hidden >= rules.unseenSeconds)
                {
                    Signal(Phase.Rise,now,p);
                    return;
                }
            }
            else if (large)
            {
                g.feeding = diverted && distance<1.85f;
                bool attack = !diverted && visible && i==striker && now>=nextSwing;
                // Keep two lanes relative to the quarry instead of circling a world-space point.
                var back=-toward.normalized;
                float side=((i+Count-striker)%Count%2==0?1:-1);
                var flank=Quaternion.Euler(0,side*(36+12*(i%3)),0)*back;
                var wing=flank*(diverted?.96f:rules.reach*1.25f);
                goal=attack || (!visible && !diverted) ? toward : toward+wing;
                speed=rules.speed;
                if(!attack && !diverted && visible)
                {
                    if(!Corridor(g.feet,goal.normalized,Mathf.Min(goal.magnitude,1.45f)))
                        goal=toward+back*(rules.reach*1.14f);
                    speed*=Mathf.Lerp(.48f,1,Mathf.Clamp01(goal.magnitude*.52f));
                }
                if(attack && Mathf.Abs(feet.y-g.feet.y)<1 &&
                   PitSites.Clear(g.feet+Vector3.up*1.6f,feet+Vector3.up,p.Body) &&
                   TryStrike(ref g,brain,toward,distance,now))
                {
                    striker = (i+1)%Count;
                    pack[i] = g;
                    return;
                }
            }
            else if (angry >= 0 && angry != i) goal = toward - toward.normalized*4;
            if (!large || i!=striker)
                for (int j=0;j<Count;j++)
                    if (j != i && pack[j].phase!=Phase.Dead)
                    {
                        var apart = Flat(g.feet-pack[j].feet);
                        goal += apart.normalized * Mathf.Max(0,(large?1.26f:.62f)-apart.magnitude)*3;
                    }
            var facing = (!large || distance>rules.leapRange) && goal.magnitude>.16f ? goal : toward;
            if (facing.sqrMagnitude > .001f)
                g.yaw = Mathf.MoveTowardsAngle(g.yaw,Quaternion.LookRotation(facing).eulerAngles.y,dt*480);
            if (goal.magnitude > .11f)
            {
                var step = Vector3.ClampMagnitude(goal,speed*dt);
                for (int j=0;j<9;j++)
                {
                    int preferred=large && brain.turnSide!=0 ? brain.turnSide : (i%2==0?1:-1);
                    float turn=(j+1)/2 * (large?32:43) * (j%2==0?1:-1) * preferred;
                    var candidate = g.feet + Quaternion.Euler(0,turn,0)*step;
                    // Stop just short of the boot. Steering around it every tick
                    // lets a gnome dodge even a miner walking directly over it.
                    if (g.phase==Phase.Tease && UnderBoot(candidate)) break;
                    if (!Ground(candidate,large?.5f:.32f,large,out var floor) ||
                        !PitSites.Clear(g.feet+Vector3.up*.32f,floor+Vector3.up*.32f,p.Body)) continue;
                    if(large)
                    {
                        var dir=Flat(floor-g.feet).normalized;
                        if(!Corridor(floor,dir,1.17f)) continue;
                        // Stick to one side of a corner until the direct route reopens.
                        brain.turnSide=turn==0?0:turn>0?-1:1;
                        if(j>0 && !Corridor(floor,toward.normalized,1.2f))
                            g.yaw=Mathf.MoveTowardsAngle(g.yaw,Quaternion.LookRotation(dir).eulerAngles.y,dt*720);
                    }
                    g.feet = floor;
                    break;
                }
            }
            if (!g.Equals(pack[i])) pack[i] = g;
        }

        private bool UnderBoot(Vector3 point)
        {
            foreach (var miner in PlayerRegistry.All)
                if (Eligible(miner) && Flat(miner.Body.position-point).sqrMagnitude<Mathf.Pow(rules.stompRadius+.06f,2)) return true;
            return false;
        }
    }
}
