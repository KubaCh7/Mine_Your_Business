using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;
using System.Collections.Generic;

namespace MineYourBusiness.Monsters
{
    // One encounter, one server clock. Only the culprit loses sight of the transformation.
    [DefaultExecutionOrder(155)]
    public sealed class BriarRing : NetworkBehaviour
    {
        public enum Phase : byte { Tease, Grudge, Stalk, Rise, Hunt, Slash, Shrink }
        public struct Gnome : INetworkSerializeByMemcpy, System.IEquatable<Gnome>
        {
            public Vector3 feet;
            public float yaw;
            public int seed;
            public double start;
            public ulong target;
            public Phase phase;
            public bool Equals(Gnome g) => feet.Equals(g.feet) && yaw == g.yaw && seed == g.seed &&
                start == g.start && phase == g.phase && target == g.target;
        }

        private sealed class Intent
        {
            internal double next, hidden, end;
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
        private double Now => NetworkManager.ServerTime.Time;
        public int Count => pack.Count;
        public Gnome At(int i) => pack[i];
        public void SetCave(CaveTest.World world) => cave = world;
        private void Awake() => pack = new NetworkList<Gnome>();

        public override void OnNetworkSpawn()
        {
            if (IsClient) paint = new Material(shader);
            if (!IsServer) return;
            desired = Random.Range(rules.minCount, Mathf.Max(rules.minCount,rules.maxCount)+1);
            seed = Random.Range(1,100000000);
            last = Now;
            GameEvents.NoiseMade += Noise;
        }

        public override void OnNetworkDespawn()
        {
            GameEvents.NoiseMade -= Noise;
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
                if (Count < desired && now >= retry)
                {
                    retry = now + .5;
                    while (Count < desired && PlayerFor(Count,false) is IPlayer player &&
                           FindFloor(player, out var feet))
                    {
                        minds.Add(new Intent());
                        pack.Add(new Gnome { feet = feet, seed = seed+Count, start = now });
                    }
                }
                for (int i=0;i<Count;i++) Think(i,pack[i],now,dt);
            }
            if (!IsClient) return;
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

        private void Think(int i,Gnome g,double now,float dt)
        {
            var brain = minds[i];
            var p = PlayerFor(i,angry == i);
            double age = now-g.start;
            if (g.phase == Phase.Shrink)
            {
                if (age >= rules.shrinkSeconds)
                {
                    angry = -1;
                    Set(ref g,Phase.Tease,now);
                    pack[i] = g;
                }
                return;
            }
            if (p == null || (g.phase == Phase.Hunt && now >= brain.end))
            {
                if (angry == i)
                {
                    if (g.phase >= Phase.Rise) Set(ref g,Phase.Shrink,now);
                    else { angry = -1; Set(ref g,Phase.Tease,now); }
                    pack[i] = g;
                }
                return;
            }

            var feet = p.Body.position;
            var toward = Flat(feet-g.feet);
            float distance = toward.magnitude;
            bool large = g.phase >= Phase.Rise;
            if (g.phase == Phase.Rise)
            {
                if (age < rules.riseSeconds) return;
                Set(ref g,Phase.Hunt,now);
                brain.end = now + rules.huntSeconds;
            }
            if (g.phase == Phase.Slash)
            {
                if (!brain.struck && age >= rules.swingSeconds*rules.contact)
                {
                    brain.struck = true;
                    if (Vector3.Distance(feet,g.feet) <= rules.reach &&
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
                    g.yaw = Quaternion.LookRotation(toward).eulerAngles.y;
                    Set(ref g,Phase.Rise,now);
                    pack[i] = g;
                    return;
                }
            }
            else if (large)
            {
                goal = toward;
                speed = rules.speed;
                if (distance < rules.reach*.8f && Mathf.Abs(feet.y-g.feet.y)<1 &&
                    PitSites.Clear(g.feet+Vector3.up*1.6f,feet+Vector3.up,p.Body))
                {
                    if (distance > .01f) g.yaw = Quaternion.LookRotation(toward).eulerAngles.y;
                    Set(ref g,Phase.Slash,now);
                    brain.struck = false;
                    pack[i] = g;
                    return;
                }
            }
            else if (angry >= 0 && angry != i) goal = toward - toward.normalized*4;
            if (!large)
                for (int j=0;j<Count;j++)
                    if (j != i)
                    {
                        var apart = Flat(g.feet-pack[j].feet);
                        goal += apart.normalized * Mathf.Max(0,.62f-apart.magnitude)*3;
                    }
            var facing = goal.magnitude > .16f ? goal : toward;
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
