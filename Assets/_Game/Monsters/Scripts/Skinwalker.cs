using System.Collections.Generic;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Phase = MineYourBusiness.Monsters.SkinwalkerMind.Phase;

namespace MineYourBusiness.Monsters
{
    [RequireComponent(typeof(NetworkObject))]
    public sealed partial class Skinwalker : NetworkBehaviour
    {
        public SkinwalkerSettings rules;
        public Phase CurrentPhase => phase.Value;
        internal ulong CopiedId => likeness.Value;
        internal bool HasInvitation(ulong id) => Find(id)?.clip != null;
        public Material skin, eye, hollow;
        private readonly NetworkVariable<Phase> phase = new();
        private readonly NetworkVariable<double> began = new();
        private readonly NetworkVariable<ulong> likeness = new(ulong.MaxValue);
        private SkinwalkerMind mind;
        private SkinwalkerBody body;
        private NavMeshAgent agent;
        private Light[] lamps;
        private NavMeshPath path;
        private readonly RaycastHit[] rays = new RaycastHit[32];
        private readonly List<Trace> people = new(4);
        private readonly Dictionary<(ulong, ulong), (Vector3 point, float time)> meetings = new();
        private Trace target, model;
        private float nextSample, nextPlan, started, previous;
        private Vector3 previousFoot, lureStart, lureDirection;
        private int population;
        private float cooldown, impactAt = -999, miningAt = -999;
        private Vector3 impactSite, miningSite;
        private bool atCover, solo;
        private Vector3 Position => transform.position;
        private Vector3 Eyes => Position + Vector3.up * 1.77f;
        private static float D(Vector3 a, Vector3 b) => Vector3.Distance(a, b);

        private sealed class Trace
        {
            public IPlayer player;
            public ulong Id => player.ClientId;
            public Vector3 Feet => player.Body.position;
            public Vector3 Head => Feet + Vector3.up * 1.5f;
            public Vector3 known;
            public float seen = -999, heard = -999, spoke = -999, study;
            public bool visible, looking;
            public byte[] clip;
            public SkinwalkerTrust.Meaning meaning;
            public float recorded = -999, lastVoice = -999;
        }

        public override void OnNetworkSpawn()
        {
            body = new SkinwalkerBody(transform, skin, eye, hollow);
            OpenVoice();
            if (!IsServer) return;
            path = new NavMeshPath();
            started = previous = Time.time;
            mind = new SkinwalkerMind(rules);
            lamps = FindObjectsByType<Light>(FindObjectsSortMode.None);
            if (NavMesh.SamplePosition(Position, out var floor, 3, NavMesh.AllAreas))
            {
                transform.position = floor.position;
                agent = gameObject.AddComponent<NavMeshAgent>();
                agent.radius = .32f;
                agent.height = 2.15f;
                agent.angularSpeed = 360;
                agent.acceleration = 15;
                agent.stoppingDistance = .28f;
                agent.updateRotation = false;
            }
            else Debug.LogError("Skinwalker requires a walkable spawn on the test NavMesh.");
            GameEvents.NoiseMade += Noise;
            GameEvents.DayEnded += EndDay;
        }

        private void EndDay(DayInfo _) { if (IsSpawned && IsServer) NetworkObject.Despawn(); }

        public override void OnNetworkDespawn()
        {
            GameEvents.NoiseMade -= Noise;
            GameEvents.DayEnded -= EndDay;
            Release();
            CloseVoice();
            if (agent) Destroy(agent);
            body?.Dispose();
            people.Clear();
            meetings.Clear();
            target = model = null;
        }

        private void Release()
        {
            if (IsServer && target?.player is PlayerHealth p && p && p.IsSpawned) p.ReleaseGrip(NetworkObjectId);
        }

        private bool Clear(Vector3 a, Vector3 b)
        {
            Vector3 delta = b - a;
            int n = Physics.RaycastNonAlloc(a, delta.normalized, rays, delta.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (n == rays.Length) return false;
            for (int i = 0; i < n; ++i)
                if (CrawlRoute.Surface(rays[i].collider)) return false;
            return true;
        }

        private Trace Find(ulong id)
        {
            foreach (var t in people) if (t.Id == id) return t;
            return null;
        }

        private void Noise(NoiseInfo info)
        {
            var t = Find(info.SourceClientId);
            if (t == null || !t.player.IsAlive) return;
            bool voice = info.Kind == NoiseKind.Voice;
            if (voice) t.spoke = Time.time;
            if (D(Eyes, info.Position) > Mathf.Min(rules.hearing, info.Radius) *
                (Clear(Eyes, info.Position) ? 1 : .48f)) return;
            if (info.Kind == NoiseKind.Mining)
            {
                miningAt = Time.time;
                miningSite = info.Position;
            }
            if (info.Kind == NoiseKind.ItemDrop && info.Radius >= 9)
            {
                impactAt = Time.time;
                impactSite = info.Position;
            }
            t.known = info.Position;
            t.known.y = t.Feet.y;
            t.heard = Time.time;
            if (voice) t.lastVoice = Time.time;
            if (voice) t.study = Mathf.Min(rules.studySeconds, t.study + .17f);
        }

        private static bool Watching(Trace t, Vector3 point) =>
            Vector3.Dot(t.player.Body.forward, (point - t.Head).normalized) > .52f;

        private void Observe(float now)
        {
            float dt = Mathf.Clamp(now - previous, 0, .35f);
            previous = now;
            var players = PlayerRegistry.All;
            for (int i = people.Count - 1; i >= 0; --i)
            {
                var t = people[i];
                bool present = false;
                for (int j = 0; j < players.Count; ++j)
                    if (ReferenceEquals(players[j], t.player) && players[j].Body && players[j].IsAlive)
                        present = true;
                if (!present)
                {
                    uploads.Remove(t.Id);
                    t.clip = null;
                    people.RemoveAt(i);
                }
            }
            foreach (var p in players)
                if (p.Body && p.IsAlive && Find(p.ClientId) == null) people.Add(new Trace { player = p });
            if (population != people.Count) { population = people.Count; nextPlan = 0; }
            foreach (var t in people)
            {
                float distance = D(t.Head, Eyes);
                t.visible = distance <= rules.sight && Clear(Eyes, t.Head);
                t.looking = t.visible && Watching(t, Eyes);
                if (t.visible)
                {
                    t.known = t.Feet;
                    t.seen = now;
                    t.study = Mathf.Min(rules.studySeconds + 1, t.study + dt);
                }
                else if (now - Mathf.Max(t.seen, t.heard) > rules.memorySeconds) t.study = 0;
                if (now - t.recorded > rules.forgetClip) t.clip = null;
            }
            foreach (var a in people)
                foreach (var b in people)
                {
                    if (a == b) continue;
                    float d = D(a.Head, b.Head);
                    if (d <= rules.separation || (d <= rules.sight && Clear(a.Head, b.Head) &&
                        (Watching(a, b.Head) || now - b.spoke < .45f)))
                        meetings[(a.Id, b.Id)] = (b.Feet, now);
                }
        }

        private bool Plausible(Trace a, Trace b, float now) =>
            !meetings.TryGetValue((a.Id, b.Id), out var m) ||
            SkinwalkerTrust.CouldArrive(m.point, Position, now - m.time, rules.plausibleSpeed);

        private bool Conflict(Trace a, Trace b)
        {
            float gap = D(a.Head, b.Head);
            return SkinwalkerTrust.Contradiction(gap, D(Eyes, b.Head),
                gap < rules.sight && Clear(a.Head, b.Head) && Watching(a, b.Head),
                rules.separation, rules.voiceRange);
        }

        private bool Witness(Trace victim)
        {
            foreach (var other in people)
            {
                if (other == victim) continue;
                float d = D(other.Head, Eyes);
                if (D(other.Head, victim.Head) <= rules.witnessRange || d <= rules.voiceRange ||
                    (d < rules.sight && Watching(other, Eyes) && Clear(other.Head, Eyes)) ||
                    (D(other.Head, victim.Head) < rules.sight && Watching(other, victim.Head) &&
                        Clear(other.Head, victim.Head))) return true;
            }
            return false;
        }

        private void SelectPair(float now)
        {
            Trace best = null, copy = null;
            float top = float.NegativeInfinity;
            foreach (var a in people)
            {
                if (now - Mathf.Max(a.seen, a.heard) > rules.memorySeconds) continue;
                float value = -D(Position, a.known) + (a.visible ? 4 : 0) + (a == target ? 3 : 0);
                if (people.Count == 1) { best = a; break; }
                bool surrounded = Witness(a);
                foreach (var b in people)
                {
                    if (a == b || now - Mathf.Max(b.seen, b.heard) > rules.memorySeconds) continue;
                    float score = value + b.study + (b.clip != null ? 3 : 0) + (model == b ? 2 : 0);
                    if (!surrounded && !Conflict(a, b) && Plausible(a, b, now)) score += 32;
                    if (score <= top) continue;
                    top = score;
                    best = a;
                    copy = b;
                }
                if (best == null) { best = a; top = value - 20; }
            }
            if (best == target && copy == model && solo == (people.Count == 1)) return;
            target = best;
            model = copy;
            solo = people.Count == 1;
            mind = new SkinwalkerMind(rules);
            if (target != null) previousFoot = target.Feet;
            atCover = false;
            nextPlan = 0;
        }

        private void Update()
        {
            if (!IsSpawned) return;
            UpdateVoice();
            if (!IsServer || !agent || !agent.isOnNavMesh) return;
            float now = Time.time;
            if (now < nextSample) return;
            nextSample = now + rules.samplePeriod;
            Observe(now);
            if (now < started + rules.startDelay) return;
            var old = mind.State;
            if (old == Phase.Watch) SelectPair(now);
            bool valid = target != null && people.Contains(target) &&
                (solo ? people.Count == 1 : model != null && people.Contains(model));
            bool exposed = false, talking = false;
            float light = Brightness(Eyes);
            foreach (var p in people)
            {
                exposed |= p.looking && D(p.Head, Eyes) < (light > .55f ? 13 : 7);
                talking |= now - p.spoke < rules.quietSeconds;
            }
            float distance = valid ? D(Position, target.Feet) : 999;
            var miner = valid ? target.player as PlayerHealth : null;
            bool available = valid && (!miner || !miner.Grabbed || miner.HeldBy(NetworkObjectId));
            var facts = new SkinwalkerMind.Facts
            {
                tracked = available && now - Mathf.Max(target.seen, target.heard) < rules.memorySeconds,
                studied = valid && now >= cooldown && (solo ? target : model).study >= rules.studySeconds,
                solo = solo, exposed = exposed, speaking = talking,
                hidden = valid && !target.looking && !exposed,
                unsafePair = !valid || (!solo && Conflict(target, model)),
                plausible = valid && (solo || Plausible(target, model, now)),
                witness = !valid || Witness(target), distance = distance,
                atCover = atCover && !agent.pathPending && (!agent.hasPath || agent.remainingDistance < .85f),
                clearReach = available && target.visible && Mathf.Abs(target.Feet.y - Position.y) < .75f &&
                    Clear(Position + Vector3.up, target.Feet + Vector3.up),
                holding = miner && miner.HeldBy(NetworkObjectId),
                movingCloser = valid && Vector3.Dot(target.Feet - previousFoot, (Position - target.Feet).normalized) > .08f,
                approach = valid ? Vector3.Dot(target.Feet - lureStart, lureDirection) : 0,
                hasCall = valid && !solo && model.clip != null && now - model.recorded >= rules.callAge &&
                    SkinwalkerTrust.Fits(model.meaning, now - target.lastVoice < rules.questionWindow,
                        now - impactAt < rules.impactWindow && D(impactSite, Position) < rules.witnessRange,
                        now - miningAt < rules.memorySeconds && D(miningSite, Position) < rules.witnessRange)
            };
            if (valid) previousFoot = target.Feet;
            mind.Tick(now, facts);
            if (old != mind.State)
            {
                phase.Value = mind.State;
                began.Value = NetworkManager.ServerTime.Time;
                nextPlan = 0;
                if (mind.State == Phase.Change) likeness.Value = model.Id;
                if (mind.State == Phase.Beckon)
                {
                    lureStart = target.Feet;
                    lureDirection = (Position - lureStart).normalized;
                }
                if (mind.State == Phase.Seize && miner)
                    miner.ServerGrab(NetworkObjectId, target.Feet + Vector3.up * 2.4f,
                        rules.breakSeconds * .42f, rules.breakSeconds * .58f);
                if (mind.Kill && miner && miner.HeldBy(NetworkObjectId))
                {
                    SplitRpc(miner.OwnerClientId, miner.transform.position, miner.transform.rotation);
                    miner.ServerKill(DeathCause.Monster);
                }
                if (mind.State == Phase.Tear || mind.State == Phase.Retreat) cooldown = now + rules.retrySeconds;
                if (mind.State == Phase.Retreat) Release();
                if (mind.State == Phase.Watch) { likeness.Value = ulong.MaxValue; target = model = null; }
            }
            if (mind.Call) { SendEcho(target.Id, model.clip); model.clip = null; }
            if (!mind.CanSpeak) Silence();
            if (now >= nextPlan)
            {
                nextPlan = now + rules.planPeriod;
                Navigate(now);
            }
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void SplitRpc(ulong id, Vector3 at, Quaternion facing) =>
            SkinwalkerBody.Split(id, at, facing);

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            if (IsServer && agent)
            {
                Vector3 look = agent.velocity;
                if (target != null && (mind.Deceiving || mind.State == Phase.Seize ||
                    mind.State == Phase.Reveal || look.sqrMagnitude < .04f))
                    look = target.known - Position;
                look.y = 0;
                if (look.sqrMagnitude > .02f) transform.rotation = Quaternion.RotateTowards(transform.rotation,
                    Quaternion.LookRotation(look), 300 * Time.deltaTime);
            }
            body?.Pose(phase.Value, (float)(NetworkManager.ServerTime.Time - began.Value), likeness.Value, rules);
        }
    }
}
