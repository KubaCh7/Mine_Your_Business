using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;
using System.Collections.Generic;

namespace MineYourBusiness.Monsters
{
    // One encounter, one server clock. Only the culprit loses sight of the transformation.
    [DefaultExecutionOrder(155)]
    public sealed class BriarRing : NetworkBehaviour, ICaveColony
    {
        public enum Phase : byte { Tease, Grudge, Stalk, Guard, Lure, Dead, Rise, Hunt, Slash, Shrink, Leave }
        public struct Gnome : INetworkSerializeByMemcpy, System.IEquatable<Gnome>
        {
            public Vector3 feet;
            public float yaw;
            public int seed;
            public bool leader, feeding;
            public double start;
            public ulong target;
            public Phase phase;
            public bool Equals(Gnome g) => feet.Equals(g.feet) && yaw == g.yaw && seed == g.seed && leader == g.leader &&
                start == g.start && phase == g.phase && target == g.target && feeding==g.feeding;
        }

        private sealed class Intent
        {
            internal double next, hidden;
            internal Vector3 offset;
            internal float wait;
            internal bool struck;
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
        private bool rolled, leaving;
        private double huntEnd, nextSwing, lureEnd, release, leaveEnd;
        private Vector3 escape;
        private bool Distracted(double now) => helper >= 0 &&
            (pack[helper].phase==Phase.Lure || now<release);
        private double Now => NetworkManager.ServerTime.Time;
        public int Count => pack.Count;
        public Gnome At(int i) => pack[i];
        public void SetCave(CaveTest.World world) => cave = world;
        string ICaveColony.Encounter => "Briars";
        // The network game (CaveMonster). They come one by one near the crew, so there is no pace to keep.
        bool ICaveColony.ServerEnter(IWorldService world, float every, IReadOnlyList<Vector3> ahead)
        {
            SetCave(world is CaveTest.NetWorld net ? net.Cave : null);
            if (!cave || ahead == null) return cave;
            if (PlayerFor(0,false) == null) return false;
            foreach (var point in ahead)
                if (Vector3.Distance(point,cave.spawn) > rules.stationRadius && Ground(point,1.3f,false,out var floor) &&
                    !first.Exists(other => (other-floor).sqrMagnitude < .58f)) first.Add(floor);
            return first.Count > 0;
        }
        // Called by the admin: they start here, in front of that player.
        private readonly List<Vector3> first = new();
        private void Awake() => pack = new NetworkList<Gnome>();

        public override void OnNetworkSpawn()
        {
            if (IsClient) paint = new Material(shader);
            if (!IsServer) return;
            desired = Random.Range(rules.minCount, Mathf.Max(rules.minCount,rules.maxCount)+1);
            seed = Random.Range(1,100000000);
            last = Now;
            foreach (var feet in first)
            {
                if (Count >= desired) break;
                minds.Add(new Intent());
                pack.Add(new Gnome { feet = feet, seed = seed+Count, start = last });
            }
            GameEvents.NoiseMade += Noise;
        }

        public override void OnNetworkDespawn()
        {
            GameEvents.NoiseMade -= Noise;
            foreach (var rig in rigs) rig.Dispose();
            rigs.Clear();
            if (paint) Destroy(paint);
        }

        // The train is longer than the station radius, so its rear cars count on their own.
        private bool Eligible(IPlayer p) => p != null && p.Body && p.IsAlive && !Aboard(p) && p is not PlayerHealth { Watching: true } &&
            (!cave || Vector3.Distance(p.Body.position,cave.spawn) > rules.stationRadius);

        private static bool Aboard(IPlayer p) => p != null && p.Body && p.IsAlive &&
            GameServices.World is { CaveReady: true } world && world.InTrain(p.Body.position);

        // Nobody waits at the train doors: when somebody is aboard and nobody is left to tease, the whole ring goes.
        // It gathers again around the first one who walks away from the station. Wolves shrink first.
        private void Depart(double now)
        {
            if (leaving)
            {
                if (now-leaveEnd < 0) return;
                foreach (var g in pack) if (g.phase==Phase.Dead) desired--;
                pack.Clear();
                minds.Clear();
                helper = -1;
                release = 0;
                retry = now+.5;
                leaving = false;
                return;
            }
            if (angry >= 0 || Count == 0 || PlayerFor(0,false) != null) return;
            bool aboard = false;
            foreach (var p in PlayerRegistry.All) aboard |= Aboard(p);
            if (!aboard) return;
            leaving = true;
            leaveEnd = now+rules.leaveSeconds;
            for (int i=0;i<Count;i++)
            {
                var g = pack[i];
                if (g.phase==Phase.Dead) continue;
                Set(ref g,Phase.Leave,now);
                pack[i] = g;
            }
        }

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
                Depart(now);
                if (!leaving && angry < 0 && Count < desired && now >= retry)
                {
                    retry = now + .5;
                    while (Count < desired && PlayerFor(Count,false) is IPlayer player &&
                           FindFloor(player, out var feet))
                    {
                        minds.Add(new Intent());
                        pack.Add(new Gnome { feet = feet, seed = seed+Count, start = now });
                    }
                }
                if (angry>=0 && pack[angry].phase>=Phase.Rise) Coordinate(now,dt);
                for (int i=0;i<Count;i++) Think(i,pack[i],now,dt);
            }
            if (!IsClient) return;
            while (rigs.Count > Count)
            {
                rigs[^1].Dispose();
                rigs.RemoveAt(rigs.Count-1);
            }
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
            if (hit.Kind != NoiseKind.ItemDrop || angry >= 0) return;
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
                huntEnd = nextSwing+rules.huntSeconds;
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
                    var direction = Flat(victim.Body.position-member.feet);
                    if (direction.sqrMagnitude>.001f) member.yaw = Quaternion.LookRotation(direction).eulerAngles.y;
                    if (j==helper) next = Phase.Guard;
                }
                else if (j==helper)
                    next = member.phase==Phase.Lure ? Phase.Dead : Phase.Tease;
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
            var victim = PlayerFor(angry,true);
            if (victim==null || now>=huntEnd)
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
                    if (wolf.phase<Phase.Rise || Vector3.Distance(wolf.feet,feet)>rules.rescueRange ||
                        !PitSites.Clear(wolf.feet+Vector3.up,feet+Vector3.up,victim.Body)) continue;
                    var bait = pack[helper];
                    escape = Flat(bait.feet-feet).normalized;
                    if (escape.sqrMagnitude<.1f) escape = -victim.Body.forward;
                    Set(ref bait,Phase.Lure,now);
                    pack[helper]=bait;
                    lureEnd=now+rules.lureSeconds;
                    nextSwing=lureEnd+rules.feastSeconds;
                    break;
                }
            }
            if (helper>=0 && pack[helper].phase==Phase.Lure)
            {
                var bait = pack[helper];
                if (now>=lureEnd)
                {
                    Set(ref bait,Phase.Dead,now);
                    release=now+rules.feastSeconds;
                }
                else
                {
                    for (int k=0;k<8;k++)
                    {
                        var dir=Quaternion.Euler(0,((k+1)/2)*45*(k%2==0?1:-1),0)*escape;
                        var step=bait.feet+dir*dt*rules.speed*.56f;
                        if (!Ground(step,.34f,false,out var floor) ||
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
            if (now<nextSwing || lead.phase==Phase.Rise) return;
            float best=float.MaxValue;
            for (int j=0;j<Count;j++)
            {
                var wolf=pack[j];
                if (wolf.phase!=Phase.Hunt ||
                    !PitSites.Clear(wolf.feet+Vector3.up*1.6f,feet+Vector3.up,victim.Body)) continue;
                float cost=Vector3.Distance(feet,wolf.feet)+(j==striker?0:.45f);
                if (cost>=best) continue;
                best=cost;
                striker=j;
            }
        }

        private void Think(int i,Gnome g,double now,float dt)
        {
            if (g.phase is Phase.Guard or Phase.Lure or Phase.Dead or Phase.Shrink or Phase.Leave) return;
            var brain = minds[i];
            var p = PlayerFor(i,angry==i || g.phase>=Phase.Rise);
            double age = now-g.start;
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
            var feet = diverted ? pack[helper].feet : p.Body.position;
            var toward = Flat(feet-g.feet);
            float distance = toward.magnitude;
            bool large = g.phase >= Phase.Rise;
            if (g.phase == Phase.Rise)
            {
                if (age < rules.riseSeconds) return;
                Set(ref g,Phase.Hunt,now);

            }
            if (g.phase == Phase.Slash)
            {
                if (!brain.struck && age >= rules.swingSeconds*rules.contact)
                {
                    brain.struck = true;
                    // Nobody is torn while another monster holds him.
                    if (!diverted && p is not PlayerHealth { Grabbed: true } && Vector3.Distance(feet,g.feet) <= rules.reach &&
                        Vector3.Dot(Quaternion.Euler(0,g.yaw,0)*Vector3.forward,toward.normalized) > .4f &&
                        PitSites.Clear(g.feet+Vector3.up*1.6f,feet+Vector3.up,p.Body))
                        p.ServerTakeDamage(rules.damage,DeathCause.Monster);
                }
                if (age >= rules.swingSeconds) { Set(ref g,Phase.Hunt,now); pack[i] = g; }
                return;
            }

            if (g.phase == Phase.Tease && angry < 0)
                foreach (var walker in PlayerRegistry.All)
                    if (Eligible(walker) && Vector3.Distance(walker.Body.position,g.feet)<.41f &&
                        Offend(i,walker.ClientId)) return;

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
            if (now >= brain.next)
            {
                brain.next = now+Random.Range(rules.minWhim,rules.maxWhim);
                var dir = Quaternion.Euler(0,Random.Range(-135f,135f),0)*(-toward.normalized);
                brain.offset = Random.value < .25f ? Vector3.zero : dir*Random.Range(1.1f,3.8f);
            }
            var goal = toward + brain.offset;
            float speed = 1.65f + .18f*(g.seed%5);
            if (g.phase == Phase.Stalk)
            {
                goal = toward - Flat(p.Body.forward).normalized*2.85f;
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
                bool attack = !diverted && i==striker && now>=nextSwing;
                float angle = (i-angry)*360f/Count + (float)(now-huntEnd)*18;
                var flank = Quaternion.Euler(0,angle,0)*Vector3.forward;
                goal = attack ? toward : toward+flank*(diverted?.96f:rules.reach*1.36f);
                speed = rules.speed;
                if (attack && distance < rules.reach*.8f && Mathf.Abs(feet.y-g.feet.y)<1 &&
                    PitSites.Clear(g.feet+Vector3.up*1.6f,feet+Vector3.up,p.Body))
                {
                    if (distance > .01f) g.yaw = Quaternion.LookRotation(toward).eulerAngles.y;
                    Set(ref g,Phase.Slash,now);
                    brain.struck = false;
                    nextSwing = now+rules.swingSeconds;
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
            var facing = !large && goal.magnitude > .16f ? goal : toward;
            if (facing.sqrMagnitude > .001f)
                g.yaw = Mathf.MoveTowardsAngle(g.yaw,Quaternion.LookRotation(facing).eulerAngles.y,dt*480);
            if (goal.magnitude > .11f)
            {
                var step = Vector3.ClampMagnitude(goal,speed*dt);
                for (int j=0;j<5;j++)
                {
                    float turn = (j+1)/2 * 43 * (j%2 == 0 ? 1 : -1) * (i%2 == 0 ? 1 : -1);
                    var candidate = g.feet + Quaternion.Euler(0,turn,0)*step;
                    // They cut across a miner's path, but standing still cannot cause a stomp.
                    if (g.phase==Phase.Tease && UnderBoot(candidate)) continue;
                    if (!Ground(candidate,large?.5f:.32f,large,out var floor) ||
                        !PitSites.Clear(g.feet+Vector3.up*.32f,floor+Vector3.up*.32f,p.Body)) continue;
                    g.feet = floor;
                    break;
                }
            }
            if (!g.Equals(pack[i])) pack[i] = g;
        }

        private bool UnderBoot(Vector3 point)
        {
            foreach (var miner in PlayerRegistry.All)
                if (Eligible(miner) && Flat(miner.Body.position-point).sqrMagnitude<.23f) return true;
            return false;
        }
    }
}
