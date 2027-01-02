using System;
using System.Collections.Generic;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;
using Random = UnityEngine.Random;

namespace MineYourBusiness.Monsters
{
    // Miners turned to stone. One stands still for as long as anybody looks at it and walks up to the crew when nobody
    // does. Whoever turns round in time stops the blow over his own head. A pickaxe breaks it, and that is loud.
    // The host decides everything. The statues have no network objects of their own: a list, as with the gnomes.
    [DefaultExecutionOrder(155)]
    public sealed class Petrified : NetworkBehaviour, ICaveColony
    {
        public enum Phase : byte { Away, Still, Walk, Strike, Broken }
        public enum Stance : byte { Rest, Step, Reach, Raise, Struck }

        public struct Statue : INetworkSerializeByMemcpy, IEquatable<Statue>
        {
            public Vector3 feet;
            public float yaw;
            public double start;
            public int seed;
            public Phase phase;
            public Stance stance;
            public byte cracks;

            public bool Equals(Statue s) => feet.Equals(s.feet) && yaw == s.yaw && start == s.start && seed == s.seed &&
                phase == s.phase && stance == s.stance && cracks == s.cracks;
        }

        private sealed class Mind
        {
            internal readonly FloorRoute route = new();
            internal double seen, restUntil, retry, plan;
        }

        public PetrifiedSettings rules;
        public Shader shader;

        private const float EyeHeight = 1.6f, Tall = 1.75f;
        private const int Layers = Physics.DefaultRaycastLayers;
        private NetworkList<Statue> statues;
        private readonly List<Mind> minds = new();
        private readonly List<PetrifiedRig> rigs = new();
        private readonly Collider[] near = new Collider[16];
        private readonly RaycastHit[] hits = new RaycastHit[16];
        private Material paint;
        private IWorldService world;
        private double last, nextStatue;
        private float every;
        private int wanted;

        private double Now => NetworkManager.ServerTime.Time;
        public int Count => statues.Count;
        public Statue At(int i) => statues[i];
        string ICaveColony.Encounter => nameof(Petrified);

        bool ICaveColony.ServerEnter(IWorldService cave, float seconds, IReadOnlyList<Vector3> ahead)
        {
            world = cave;
            every = seconds;
            if (cave == null || !cave.CaveReady || cave.CaveSpots.Count == 0) return false;
            if (ahead == null) return true;
            var train = Platforms.Get(Platforms.Train);
            foreach (var point in ahead)
            {
                if (train && Vector3.Distance(train.position, point) < rules.trainRadius || !FloorRoute.Floor(point, .6f, .8f, out var feet, near)) continue;
                var victim = Victim(feet, out _);
                if (victim == null) return false;
                first = new Statue { feet = feet, yaw = Quaternion.LookRotation(Flat(victim.Body.position - feet)).eulerAngles.y, phase = Phase.Still, stance = Stance.Rest };
                return true;
            }
            return false;
        }
        // Called by the admin: the first one stands here from the start.
        private Statue? first;

        private void Awake() => statues = new NetworkList<Statue>();

        public override void OnNetworkSpawn()
        {
            if (IsClient) paint = new Material(shader);
            if (!IsServer) return;
            int crew = 0;
            foreach (var player in PlayerRegistry.All)
                if (player.IsAlive) crew++;
            wanted = Mathf.Clamp((crew + rules.playersEach - 1) / rules.playersEach, 1, rules.most);
            last = nextStatue = Now;
            if (first is not { } statue) return;
            statue.seed = Random.Range(1, 1000000);
            statue.start = Now;
            minds.Add(new Mind { retry = Now, seen = Now });
            statues.Add(statue);
            nextStatue = Now + every;
        }

        public override void OnNetworkDespawn()
        {
            foreach (var rig in rigs) rig.Dispose();
            rigs.Clear();
            if (paint) Destroy(paint);
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            double now = Now;
            if (IsServer && world is { CaveReady: true } && now - last >= 1 / rules.stepRate)
            {
                float dt = Mathf.Min(.12f, (float)(now - last));
                last = now;
                if (Count < wanted && now >= nextStatue)
                {
                    nextStatue = now + every;
                    minds.Add(new Mind { retry = now });
                    statues.Add(new Statue { seed = Random.Range(1, 1000000), start = now });
                }
                for (int i = 0; i < Count; i++) Think(i, now, dt);
            }
            if (!IsClient) return;
            while (rigs.Count < Count) rigs.Add(new PetrifiedRig(transform, paint, rules, statues[rigs.Count].seed));
            for (int i = 0; i < Count; i++) rigs[i].Pose(statues[i], now, Time.deltaTime);
        }

        // ---------- the host decides ----------

        private void Think(int i, double now, float dt)
        {
            var s = statues[i];
            var mind = minds[i];
            if (s.phase == Phase.Broken) return;
            if (s.phase == Phase.Away)
            {
                if (now < mind.retry) return;
                mind.retry = now + 1;
                if (!Appear(i, out s.feet, out s.yaw)) return;
                mind.route.Clear();
                mind.seen = now;
                s.stance = Stance.Rest;
                Set(ref s, Phase.Still, now);
                statues[i] = s;
                return;
            }

            if (Watched(s.feet))
            {
                mind.seen = now;
                if (s.phase == Phase.Still) return;
                // The pickaxe stays where it was: over the head of whoever turned round.
                Set(ref s, Phase.Still, now);
                statues[i] = s;
                return;
            }
            if (now - mind.seen < rules.reaction || now < mind.restUntil) return;

            var victim = Victim(s.feet, out float distance);
            if (victim == null)
            {
                if (s.phase == Phase.Still) return;
                s.stance = Stance.Rest;
                Set(ref s, Phase.Still, now);
                statues[i] = s;
                return;
            }
            if (distance > rules.forget)
            {
                Leave(i, s, now);
                return;
            }

            var toward = victim.Body.position - s.feet;
            float height = Mathf.Abs(toward.y);
            toward.y = 0;
            bool close = toward.magnitude <= rules.reach && height < 1.1f && Free(s.feet + Vector3.up * 1.2f, victim.Body.position + Vector3.up * 1.1f);
            if (s.phase == Phase.Strike)
            {
                if (now - s.start < rules.windup) return;
                // Still near enough: a step to the side is no escape, a leap is.
                if (toward.magnitude <= rules.reach + .5f && height < 1.3f)
                {
                    victim.ServerTakeDamage(rules.damage, DeathCause.Monster);
                    if (victim.IsAlive && victim is IVaultReceiver body) body.ServerPush(toward.normalized * rules.push, .35f, 6);
                }
                mind.restUntil = now + rules.rest;
                mind.route.Clear();
                s.stance = Stance.Struck;
                Set(ref s, Phase.Still, now);
                statues[i] = s;
                return;
            }
            if (close)
            {
                if (toward.sqrMagnitude > .001f) s.yaw = Quaternion.LookRotation(toward).eulerAngles.y;
                s.stance = Stance.Raise;
                Set(ref s, Phase.Strike, now);
                statues[i] = s;
                return;
            }
            Walk(i, ref s, mind, victim.Body.position, distance, now, dt);
        }

        private void Walk(int i, ref Statue s, Mind mind, Vector3 to, float distance, double now, float dt)
        {
            var route = mind.route;
            bool moved = (route.Goal - to).sqrMagnitude > (distance > 10 ? 9f : 1f);
            if (!route.Searching && now >= mind.plan && (moved || route.Done))
            {
                mind.plan = now + .5;
                route.Begin(s.feet, to);
            }
            if (route.Searching)
            {
                route.Step(60);
                if (!route.Searching && !route.Failed) route.Catch(s.feet);
            }
            if (route.Failed)
            {
                // No way on foot from here: it is gone and turns up somewhere else.
                Leave(i, s, now);
                return;
            }
            float left = rules.speed * dt;
            var before = s.feet;
            while (left > 0 && !route.Done)
            {
                var gap = route.Next - s.feet;
                float length = gap.magnitude;
                if (length > left)
                {
                    s.feet += gap / length * left;
                    break;
                }
                s.feet = route.Next;
                left -= length;
                route.Advance();
            }
            // Never round a corner into somebody's view, or it would be seen to move for a moment.
            if (Watched(s.feet))
            {
                s.feet = before;
                mind.seen = now;
                if (s.phase == Phase.Still) return;
                Set(ref s, Phase.Still, now);
                statues[i] = s;
                return;
            }
            var way = s.feet - before;
            way.y = 0;
            if (way.sqrMagnitude < 1e-6f) return;
            float yaw = Quaternion.LookRotation(distance < 5 ? Flat(to - s.feet) : way).eulerAngles.y;
            s.yaw = Mathf.MoveTowardsAngle(s.yaw, yaw, 540 * dt);
            s.stance = distance < 5 ? Stance.Reach : Stance.Step;
            if (s.phase != Phase.Walk) Set(ref s, Phase.Walk, now);
            statues[i] = s;
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);

        private static void Set(ref Statue s, Phase phase, double now)
        {
            s.phase = phase;
            s.start = now;
        }

        private void Leave(int i, Statue s, double now)
        {
            minds[i].route.Clear();
            minds[i].retry = now + Random.Range(4f, 9f);
            Set(ref s, Phase.Away, now);
            statues[i] = s;
        }

        // ---------- the players ----------

        // Away from the train, on its feet and in nobody's grip.
        private bool Hunted(IPlayer player)
        {
            if (!player.IsAlive || !player.Body || player is PlayerHealth { Grabbed: true } or PlayerHealth { Down: true } or PlayerHealth { Watching: true }) return false;
            var at = player.Body.position;
            var train = Platforms.Get(Platforms.Train);
            return !world.InTrain(at) && (!train || Vector3.Distance(train.position, at) > rules.trainRadius);
        }

        private IPlayer Victim(Vector3 from, out float distance)
        {
            IPlayer best = null;
            distance = float.MaxValue;
            foreach (var player in PlayerRegistry.All)
            {
                if (!Hunted(player)) continue;
                float d = Vector3.Distance(player.Body.position, from);
                if (d >= distance) continue;
                best = player;
                distance = d;
            }
            return best;
        }

        // Does anybody alive look its way with nothing in between. The host knows only which way a body faces, so where
        // the eyes point up or down does not count, and the angle is wider than a screen.
        private bool Watched(Vector3 feet)
        {
            foreach (var player in PlayerRegistry.All)
            {
                if (!player.IsAlive || !player.Body) continue;
                var eye = player.Body.position + Vector3.up * EyeHeight;
                var toward = Flat(feet - eye);
                if ((feet - eye).magnitude > rules.sight) continue;
                if (toward.sqrMagnitude > .04f && Vector3.Angle(toward, Flat(player.Body.forward)) > rules.halfView) continue;
                if (Visible(eye, feet)) return true;
            }
            return false;
        }

        private bool Visible(Vector3 eye, Vector3 feet)
        {
            // Both shoulders too: the edge of a statue behind a corner is enough to be seen.
            var side = Vector3.Cross(Vector3.up, feet - eye).normalized * .35f;
            return Free(eye, feet + Vector3.up * Tall) || Free(eye, feet + Vector3.up * .9f) || Free(eye, feet + Vector3.up * .25f) ||
                   Free(eye, feet + Vector3.up * 1.3f + side) || Free(eye, feet + Vector3.up * 1.3f - side);
        }

        // Rock and what stands fast blocks a look. Players, statues and loose things do not.
        private bool Free(Vector3 from, Vector3 to)
        {
            var delta = to - from;
            int count = Physics.RaycastNonAlloc(from, delta.normalized, hits, delta.magnitude, Layers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (hits[i].collider is not CharacterController && !hits[i].rigidbody) return false;
            return true;
        }

        // A place near the crew that nobody can see, whichever way they turn.
        private bool Appear(int self, out Vector3 feet, out float yaw)
        {
            feet = default;
            yaw = 0;
            var spots = world.CaveSpots;
            if (spots.Count == 0) return false;
            int start = Random.Range(0, spots.Count), looks = 24;
            for (int i = 0; i < spots.Count && looks > 0; i++)
            {
                var spot = spots[(start + i) % spots.Count].Position;
                if (Victim(spot, out float distance) == null) return false;
                if (distance < rules.nearest || distance > rules.farthest) continue;
                looks--;
                if (!Alone(spot) || !Apart(self, spot) || !FloorRoute.Floor(spot, .6f, .8f, out feet, near)) continue;
                yaw = Random.Range(0f, 360f);
                return true;
            }
            return false;
        }

        private bool Alone(Vector3 spot)
        {
            var train = Platforms.Get(Platforms.Train);
            if (train && Vector3.Distance(train.position, spot) < rules.trainRadius) return false;
            foreach (var player in PlayerRegistry.All)
                if (player.IsAlive && player.Body && (Vector3.Distance(player.Body.position, spot) < rules.nearest ||
                    Visible(player.Body.position + Vector3.up * EyeHeight, spot))) return false;
            return true;
        }

        private bool Apart(int self, Vector3 spot)
        {
            for (int i = 0; i < Count; i++)
                if (i != self && statues[i].phase != Phase.Away && Vector3.Distance(statues[i].feet, spot) < 6) return false;
            return true;
        }

        // ---------- the pickaxe ----------

        // Host only. The blow of a player meets a statue before anything farther away than reach.
        internal bool Strike(ulong owner, Vector3 eye, Vector3 ray, float reach, out Vector3 point)
        {
            point = default;
            if (!IsServer || !IsSpawned) return false;
            int best = -1;
            for (int i = 0; i < Count; i++)
            {
                if (statues[i].phase is Phase.Away or Phase.Broken) continue;
                for (float h = .2f; h < Tall; h += .2f)
                {
                    var delta = statues[i].feet + Vector3.up * h - eye;
                    float t = Vector3.Dot(delta, ray);
                    float chord = .32f * .32f - (delta - ray * t).sqrMagnitude;
                    if (chord < 0 || t <= 0) continue;
                    t = Mathf.Max(0, t - Mathf.Sqrt(chord));
                    if (t > reach) continue;
                    best = i;
                    reach = t;
                }
            }
            if (best < 0) return false;
            point = eye + ray * reach;
            var s = statues[best];
            s.cracks++;
            if (s.cracks >= rules.blows) Set(ref s, Phase.Broken, Now);
            statues[best] = s;
            return true;
        }

        // For tests, host only: the first statue stands there and forgets its way.
        internal void Place(Vector3 feet, float yaw)
        {
            if (!IsServer || Count == 0) return;
            var s = statues[0];
            s.feet = feet;
            s.yaw = yaw;
            s.stance = Stance.Rest;
            minds[0].route.Clear();
            minds[0].seen = Now;
            minds[0].restUntil = 0;
            Set(ref s, Phase.Still, Now);
            statues[0] = s;
        }
    }
}
