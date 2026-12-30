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
        internal int InvitationCount(ulong id) => Find(id)?.calls.Count ?? 0;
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
        private Vector3 previousFoot;
        private int population;
        private float cooldown, impactAt = -999, miningAt = -999;
        private Vector3 impactSite, miningSite;
        private bool atCover, solo;
        private Vector3 Position => transform.position;
        private Vector3 Eyes => mind != null && mind.Deceiving ? Position + Vector3.up*1.56f :
            body != null ? body.Eyes : Position + Vector3.up*2.52f;
        private static float D(Vector3 a, Vector3 b) => Vector3.Distance(a, b);

        private sealed class Trace
        {
            public IPlayer player;
            public ulong Id => player.ClientId;
            public Vector3 Feet => player.Body.position;
            public Vector3 Head => Feet + Vector3.up * 1.5f;
            public Vector3 known, viewpoint;
            public Quaternion inverse;
            public Vector2 slopes;
            public float seen = -999, heard = -999, spoke = -999, study;
            public bool visible, looking, learned;
            public readonly List<Sample> calls = new(6);
            public float contact = -999;
            public float recorded = -999, lastVoice = -999;
        }

        public override void OnNetworkSpawn()
        {
            body = new SkinwalkerBody(transform, eye);
            OpenVoice();
            if (!IsServer) return;
            path = new NavMeshPath();
            started = previous = Time.time;
            mind = new SkinwalkerMind(rules);
            walls = FindObjectsByType<BoxCollider>(FindObjectsSortMode.None);
            lamps = FindObjectsByType<Light>(FindObjectsSortMode.None);
            if (NavMesh.SamplePosition(Position, out var floor, 3, NavMesh.AllAreas))
            {
                transform.position = floor.position;
                agent = gameObject.AddComponent<NavMeshAgent>();
                agent.radius = .32f;
                agent.height = 2.87f;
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
            // Trust only server noise events. A third party hearing either end also breaks isolation.
            foreach (var other in people)
            {
                if (other == t || !other.player.IsAlive) continue;
                float attenuation = Clear(other.Head,info.Position) ? 1f : .48f;
                if (D(other.Head,info.Position) <= info.Radius*attenuation)
                    other.contact = t.contact = Time.time;
            }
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

        }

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
                    lenses.Remove(t.Id);
                    uploads.Remove(t.Id);
                    t.calls.Clear();
                    if (target == t) target = null;
                    if (model == t) model = null;
                    people.RemoveAt(i);
                }
            }
            foreach (var p in players)
                if (p.Body && p.IsAlive && Find(p.ClientId) == null) people.Add(new Trace { player = p });
            if (population != people.Count) { population = people.Count; nextPlan = 0; }
            foreach (var t in people)
            {
                RefreshView(t);
                float distance = D(t.Head, Eyes);
                t.visible = distance <= rules.sight && Clear(Eyes, t.Head);
                t.looking = InSight(t,Eyes);
                if (t.visible)
                {
                    t.known = t.Feet;
                    t.seen = now;
                    t.study = Mathf.Min(rules.studySeconds + 1, t.study + dt);
                    t.learned |= t.study >= rules.appearanceSeconds;
                }
                else if (now - Mathf.Max(t.seen, t.heard) > rules.memorySeconds) t.study = 0;
                for(int j=t.calls.Count-1;j>=0;j--)
                    if (now-t.calls[j].at>rules.forgetClip) t.calls.RemoveAt(j);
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
            if (people.Count>1 && Time.time-victim.contact < rules.heardMemory) return true;
            foreach (var other in people)
            {
                if (other == victim) continue;
                float d = D(other.Head, Eyes);
                if (D(other.Head, victim.Head) <= rules.isolation || d <= rules.voiceRange ||
                    (d < rules.sight && Watching(other, Eyes) && Clear(other.Head, Eyes)) ||
                    (D(other.Head, victim.Head) < rules.sight &&
                        (Watching(other, victim.Head) || Watching(victim,other.Head)) &&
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
                bool alone = !Witness(a);
                Trace candidate = null;
                int options=0;
                foreach(var b in people)
                {
                    if (a == b || !b.learned ||
                        Conflict(a,b) || !Plausible(a,b,now)) continue;
                    // Reservoir sampling gives each credible identity the same chance.
                    if (b == model && a == target) { candidate=b; break; }
                    if (Random.Range(0,++options)==0) candidate=b;
                }
                if (alone && candidate != null) value += 50;
                if (value<=top) continue;
                top=value;
                best=a;
                copy=candidate;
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
            ReportAim();
            if (!IsServer || !agent || !agent.isOnNavMesh) return;
            float now = Time.time;
            if (now < nextSample) return;
            nextSample = now + rules.samplePeriod;
            Observe(now);
            if (now < started + rules.startDelay) return;
            var old = mind.State;
            if (old == Phase.Watch && !stationed && !approaching) SelectPair(now);
            if (old==Phase.Watch && !stationed && Brake()) nextPlan=0;
            HideUpdate(now);
            bool valid = target != null && people.Contains(target) &&
                (solo ? people.Count == 1 : model != null && people.Contains(model));
            bool exposed=(old==Phase.Watch || old==Phase.Change) &&
                (BodySeen() || (!stationed && HeadSeen()));
            bool talking=false;
            foreach (var p in people) talking |= now - p.spoke < rules.quietSeconds;
            float distance = valid ? D(Position, target.Feet) : 999;
            var miner = valid ? target.player as PlayerHealth : null;
            bool held = miner && miner.HeldBy(NetworkObjectId);
            if (held && miner.Ending == PlayerHealth.Finish.HeadSlam)
                distance = D(Position, miner.SlamOrigin);
            bool available = valid && (!miner || !miner.Grabbed || miner.HeldBy(NetworkObjectId));
            int pick = valid && !solo && old==Phase.Beckon && !listener.HasValue ? PickCall(model,target,now) : -1;
            var facts = new SkinwalkerMind.Facts
            {
                tracked = available && now - Mathf.Max(target.seen, target.heard) < rules.memorySeconds,
                studied = !stationed && !approaching && valid && now >= cooldown && (solo ? target.study >= rules.studySeconds : model.learned),
                solo = solo, exposed = exposed, speaking = talking,
                hidden = valid && !target.looking && !exposed && !stationed && !approaching,
                unsafePair = !valid || (!solo && Conflict(target, model)),
                plausible = valid && (solo || Plausible(target, model, now)),
                witness = !valid || Witness(target), distance = distance,
                atCover = (atCover || distance < rules.voiceRange) && !agent.pathPending &&
                    (!agent.hasPath || agent.remainingDistance < .85f),
                clearReach = available && (held && miner.Ending == PlayerHealth.Finish.HeadSlam
                    ? D(target.Feet, miner.GripPosition) < 1.5f && Clear(Position + Vector3.up, miner.SlamOrigin + Vector3.up)
                    : target.visible && Mathf.Abs(target.Feet.y - Position.y) < .75f &&
                        Clear(Position + Vector3.up, target.Feet + Vector3.up)),
                holding = held,
                movingAway = valid && Vector3.Dot(target.Feet - previousFoot, (target.Feet - Position).normalized) > .055f,
                movingCloser = valid && Vector3.Dot(target.Feet - previousFoot, (Position - target.Feet).normalized) > .08f,
                facing = valid && target.looking,
                hasCall = pick >= 0
            };
            if (valid) previousFoot = target.Feet;
            mind.Tick(now, facts);
            if (old != mind.State)
            {
                phase.Value = mind.State;
                began.Value = NetworkManager.ServerTime.Time;
                nextPlan = 0;
                if (mind.State == Phase.Change) likeness.Value = model.Id;
                if (mind.State == Phase.Seize && miner)
                {
                    // ResetPath alone lets a sprinting agent coast through the victim.
                    agent.ResetPath();
                    agent.velocity = Vector3.zero;
                    if (solo)
                        miner.ServerGrab(NetworkObjectId, target.Feet + Vector3.up * 2.4f,
                            rules.breakSeconds * .42f, rules.breakSeconds * .58f);
                    else
                    {
                        SplitRpc(model.Id, Position, transform.rotation);
                        float rise = 1.08f;
                        var crown = target.Feet + Vector3.up * 1.57f;
                        int hits = Physics.SphereCastNonAlloc(crown, .25f, Vector3.up, rays, rise,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                        for (int i = 0; i < hits; i++)
                            if (CrawlRoute.Surface(rays[i].collider))
                                rise = Mathf.Min(rise, Mathf.Max(0, rays[i].distance - .04f));
                        miner.ServerGrab(NetworkObjectId, Position, rules.slamSeconds * .12f,
                            rules.slamSeconds * .88f, PlayerHealth.Finish.HeadSlam, rise);
                    }
                }
                if (mind.Kill && miner && miner.HeldBy(NetworkObjectId))
                {
                    if (solo) ExtractRpc();
                    miner.ServerKill(DeathCause.Monster);
                }
                if (mind.State == Phase.Tear || mind.State == Phase.Retreat) cooldown = now + rules.retrySeconds;
                if (mind.State == Phase.Retreat)
                {
                    Release();
                    agent.ResetPath();
                    approaching=false;
                    if (stationed) descending=true;
                }
                if (mind.State == Phase.Watch) { likeness.Value = ulong.MaxValue; target = model = null; }
            }
            if (mind.Call && pick >= 0)
            {
                SendEcho(target.Id,model.calls[pick].clip);
                model.calls.RemoveAt(pick);
            }
            if (!mind.CanSpeak) Silence();
            UpdatePose(now);
            if (!stationed && !approaching && now >= nextPlan)
            {
                nextPlan = now + (mind.State == Phase.Beckon ? rules.samplePeriod : rules.planPeriod);
                Navigate(now);
            }
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void SplitRpc(ulong id, Vector3 at, Quaternion facing) =>
            SkinwalkerBody.Split(id, at, facing);

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void ExtractRpc() => body?.Extract();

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
                if (stationed) look = hide.facing;
                if (look.sqrMagnitude > .02f) transform.rotation = Quaternion.RotateTowards(transform.rotation,
                    Quaternion.LookRotation(look), 300 * Time.deltaTime);
            }
            PlayerHealth captive = null;
            if (phase.Value == Phase.Seize)
                foreach (var player in PlayerRegistry.All)
                    if (player is PlayerHealth p && p && p.HeldBy(NetworkObjectId)) { captive = p; break; }
            bool slam = captive && captive.Ending == PlayerHealth.Finish.HeadSlam;
            AnimatePose();
            body?.Pose(phase.Value, (float)(NetworkManager.ServerTime.Time - began.Value),
                likeness.Value, rules, pose, slam ? captive : null);
            if (!captive || !captive.IsOwner) return;
            if (slam)
            {
                captive.GetComponent<PlayerLook>().FaceSlam(captive, body.Eyes - Vector3.up*.055f);
                return;
            }
            var eye = captive.transform.Find("Eyes");
            if (eye)
            {
                Vector3 focus = Position + Vector3.up*1.94f + transform.forward*.39f;
                float t = Mathf.Clamp01(captive.GripAge / (rules.breakSeconds*.32f));
                eye.rotation = Quaternion.Slerp(eye.rotation, Quaternion.LookRotation(focus-eye.position), t);
            }
        }
    }
}
