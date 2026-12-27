using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    [RequireComponent(typeof(MonsterHearing))]
    public sealed class MonsterAI : NetworkBehaviour
    {
        public enum Activity : byte { Idle, Listen, Crawl, Probe, Strike, Brace, Charge, Recover, Stalk }
        [SerializeField] private MonsterSettings settings;
        private readonly NetworkVariable<Activity> state = new();
        private readonly NetworkVariable<byte> anger = new();
        private readonly NetworkVariable<double> began = new();
        // The sound is a snapshot, never a reference to a hidden player's transform.
        private readonly NetworkVariable<Vector4> earCue = new();
        private readonly NetworkVariable<double> cueTime = new(-1000);
        internal Vector4 EarCue => earCue.Value;
        internal float CueAge => Mathf.Max(0, (float)(NetworkManager.ServerTime.Time - cueTime.Value));
        public Activity State => state.Value;
        public float Anger => anger.Value / 255f;
        internal MonsterSettings Settings => settings;
        internal float Age => Mathf.Max(0, (float)(NetworkManager.ServerTime.Time - began.Value));
        private MonsterHearing hearing;
        private CrawlRoute route;
        private Vector3 target, lastPlan, normal, facing, rush;
        private Vector3 centre, orbitUp, radial;
        private float nextArc;
        private int direction;
        private float glance;
        private float stalkUntil, confidence;
        private float startAt, speed, heardAt, nextCharge, remaining, nextPlan;
        private bool plan, tracking, finishedKill;
        private bool recoveringCharge, pendingCrash;
        private float distractedUntil, crashUntil;
        private PlayerHealth victim;
        private readonly RaycastHit[] hits = new RaycastHit[20];

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            route = new CrawlRoute();
            Change(Activity.Idle);
            anger.Value = 0;
            earCue.Value = Vector4.zero;
            cueTime.Value = -1000;
            speed = nextCharge = nextPlan = glance = 0;
            stalkUntil = 0;
            plan = tracking = finishedKill = false;
            recoveringCharge = pendingCrash = false;
            distractedUntil = crashUntil = 0;
            facing = transform.forward;
            normal = transform.up;
            hearing = GetComponent<MonsterHearing>();
            hearing.Listen(this);
        }

        public override void OnNetworkDespawn()
        {
            if (hearing) hearing.Forget();
            route = null;
            victim = null;
        }

        private void Change(Activity next)
        {
            glance = 0;
            state.Value = next;
            began.Value = NetworkManager.ServerTime.Time;
            if (next != Activity.Crawl && next != Activity.Stalk) speed = 0;
        }

        private void Stop(Activity next)
        {
            recoveringCharge = next == Activity.Recover && State == Activity.Charge;
            route.Clear();
            stalkUntil = 0;
            plan = tracking = false;
            if (next == Activity.Probe)
            {
                orbitUp = transform.up;
                var towards = Vector3.ProjectOnPlane(target - transform.position, orbitUp);
                if (State == Activity.Recover || towards.sqrMagnitude < .04f || towards.magnitude > settings.searchRadius * 1.5f)
                    towards = transform.forward * settings.searchRadius;
                centre = transform.position + Vector3.ClampMagnitude(towards, settings.searchRadius);
                radial = -towards.normalized;
                direction = Vector3.Dot(transform.right, towards) > 0 ? 1 : -1;
                nextArc = .68f;
            }
            Change(next);
        }

        internal void Glance(Vector3 offset, float clarity)
        {
            SignalEars(offset, Mathf.Lerp(.055f, .16f, clarity), false);
            if (State != Activity.Idle) return;
            var flat = Vector3.ProjectOnPlane(offset, transform.up);
            if (flat.sqrMagnitude < .0001f) return;
            float angle = Vector3.SignedAngle(transform.forward, flat, transform.up);
            float limit = settings.faintTurn * Mathf.Lerp(.36f, 1, clarity);
            glance = Mathf.Clamp(angle * .3f, -limit, limit);
        }

        internal void SignalEars(Vector3 offset, float intensity, bool close)
        {
            float level = Mathf.Clamp01(intensity);
            if (close) level = Mathf.Max(.65f, level);
            if (CueAge < .13f && Mathf.Abs(earCue.Value.w) >= level) return;
            var local = transform.InverseTransformDirection(offset.normalized);
            earCue.Value = new Vector4(local.x, local.y, local.z, close ? -level : level);
            cueTime.Value = NetworkManager.ServerTime.Time;
        }

        internal void Investigate(Vector3 guess, float clarity)
        {
            if (tracking || (State != Activity.Idle && State != Activity.Listen && State != Activity.Stalk)) return;
            // Only take a few steps along a noisy bearing. Never consult a player's live transform.
            if (stalkUntil == 0)
            {
                Change(Activity.Listen);
                startAt = Time.time + settings.stalkDelay;
            }
            confidence = Mathf.Clamp01(clarity);
            stalkUntil = Time.time + settings.stalkMemory;
            target = transform.position + Vector3.ClampMagnitude(guess, settings.stalkSpeed * settings.stalkMemory);
            plan = true;
        }

        private void Pursue()
        {
            route.Clear();
            plan = tracking = true;
            pendingCrash = false;
            stalkUntil = 0;
            heardAt = startAt = nextPlan = Time.time;
            facing = target - transform.position;
            Change(Activity.Listen);
        }

        internal void InvestigateCrash(Vector3 point)
        {
            target = point;
            distractedUntil = Time.time + settings.distractionSeconds;
            crashUntil = Time.time + settings.crashMemory;
            pendingCrash = true;
            // Finish a committed dash or strike, then turn toward the impact, not the thrower.
            if (State != Activity.Brace && State != Activity.Charge && State != Activity.Strike &&
                State != Activity.Recover) Pursue();
        }

        internal void Hear(Vector3 point, NoiseInfo sound, bool direct)
        {
            if (pendingCrash || Time.time < distractedUntil) return;
            if (State == Activity.Charge || State == Activity.Brace || State == Activity.Recover)
            {
                if ((State != Activity.Recover || recoveringCharge) && sound.Radius >= 1)
                    target = point;
                return;
            }
            if (direct && sound.Kind == NoiseKind.Footstep && TryCharge(sound)) return;
            if (State == Activity.Strike) return;
            crashUntil = 0;
            heardAt = Time.time;
            target = point;
            if (State == Activity.Probe && (target - transform.position).magnitude < settings.probeReach) return;
            if (State == Activity.Idle || State == Activity.Probe)
            {
                route.Clear();
                Change(Activity.Listen);
                startAt = Time.time + settings.listenTime;
            }
            tracking |= hearing.Anger >= settings.moveThreshold;
            // A single close rustle warrants reaching out, not knowing which object is a player.
            if (direct && (target - transform.position).magnitude < settings.probeReach) tracking = true;
            if (!tracking && (point - transform.position).magnitude >= settings.distantRange)
            {
                Investigate(point - transform.position, Mathf.Abs(EarCue.w));
                return;
            }
            if (stalkUntil > 0)
            {
                stalkUntil = 0;
                route.Clear();
                plan = false;
                Change(Activity.Listen);
                startAt = Time.time;
            }
            if (tracking && (route.Done || (lastPlan - point).sqrMagnitude > .16f)) plan = true;
        }

        private bool TryCharge(NoiseInfo sound)
        {
            if (Time.time < nextCharge || transform.up.y < .8f || sound.Radius < 3) return false;
            foreach (var item in PlayerRegistry.All)
            {
                if (item is not PlayerHealth p || p.ClientId != sound.SourceClientId || !p.IsAlive) continue;
                var offset = p.Body.position - transform.position;
                if (offset.magnitude > settings.chargeRange || Mathf.Abs(offset.y) > 1.35f) return false;
                var flat = Vector3.ProjectOnPlane(offset, Vector3.up);
                if (p.Velocity.magnitude < 3.1f || Vector3.Dot(flat.normalized, p.Velocity) < 1.7f ||
                    !Reachable(p)) return false;
                rush = (flat + p.Velocity * .18f).normalized;
                target = p.Body.position + p.Velocity * .18f;
                crashUntil = 0;
                normal = Vector3.up;
                facing = rush;
                remaining = settings.chargeDistance;
                nextCharge = Time.time + settings.chargeCooldown;
                Stop(Activity.Brace);
                return true;
            }
            return false;
        }

        private float FreeSpace(Vector3 from, Vector3 delta, float radius) =>
            FreeSpace(from, delta, radius, out _);

        private float FreeSpace(Vector3 from, Vector3 delta, float radius, out RaycastHit contact)
        {
            contact = default;
            float length = delta.magnitude;
            if (length < .001f) return 0;
            int count = Physics.SphereCastNonAlloc(from, radius, delta / length, hits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return 0;
            for (int i = 0; i < count; i++)
                if (hits[i].collider is not CharacterController && hits[i].distance <= length)
                {
                    contact = hits[i];
                    length = contact.distance;
                }
            return contact.collider ? Mathf.Max(0, length - .025f) : length;
        }

        private bool Reachable(PlayerHealth p)
        {
            Vector3 from = transform.position + transform.up * .32f;
            Vector3 delta = p.Body.position + Vector3.up * p.ChestHeight - from;
            return FreeSpace(from, delta, .075f) >= delta.magnitude - .001f;
        }

        // Probe the front first, then trace one continuous arc around both flanks and the back.
        private static readonly int[] Order = { 0, 1, 3, 5, 7, 6, 4, 2 };
        internal readonly struct ProbePose
        {
            public readonly int limb;
            public readonly float weight, yaw, lookYaw;
            public readonly Vector3 tip;
            public readonly RaycastHit contact;

            public ProbePose(MonsterAI owner)
            {
                float step = Mathf.Clamp01(owner.Age / owner.settings.probeSeconds) * Order.Length;
                int slot = Mathf.Min((int)step, Order.Length - 1);
                limb = Order[slot];
                int row = limb / 2;
                float side = limb % 2 == 0 ? -1 : 1;
                float t = step - slot;
                float reach = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.12f, .43f, t));
                float withdraw = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.72f, .98f, t));
                weight = reach * (1 - withdraw);
                float stroke = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.41f, .78f, t));
                if (slot == 0 || slot >= 5) stroke = 1 - stroke;
                float angle = Mathf.Lerp(row * 45f - 3, (row + 1) * 45f + 3, stroke);
                yaw = side * angle;
                // Look ahead of the claw and cross back through centre between shoulders.
                float lead = slot == 0 || slot >= 5 ? -10 : 10;
                lookYaw = side * Mathf.Clamp(angle + lead, 0, 112);
                if (slot == 4) lookYaw *= 1 - withdraw;
                float height = Mathf.Lerp(.32f, -.26f, row / 3f) + .17f * Mathf.Sin(t * 2 * Mathf.PI);
                // Rake the surface briefly at full extension. A wall can stop the tip earlier.
                float sweep = Mathf.Clamp01(1 - Mathf.Abs(t - .61f) / .16f);
                height = Mathf.Lerp(height, -.55f, Mathf.SmoothStep(0, 1, sweep));
                var axis = Quaternion.AngleAxis(yaw, owner.transform.up) * owner.transform.forward;
                Vector3 extended = axis * owner.settings.tentacleReach + owner.transform.up * height;
                var rest = owner.transform.TransformVector(side * .75f, row < 2 ? .21f : -.4f, .42f - row * .29f);
                tip = owner.ClampArm(owner.transform.position + Vector3.Lerp(rest, extended, weight)
                    + owner.transform.up * (.24f * Mathf.Sin(weight * Mathf.PI)), out contact);
            }
        }

        internal ProbePose Probe => new(this);

        internal Vector3 ClampArm(Vector3 point) => ClampArm(point, out _);

        private Vector3 ClampArm(Vector3 point, out RaycastHit contact)
        {
            var from = transform.position + transform.up * .45f;
            var delta = point - from;
            return from + delta.normalized * FreeSpace(from, delta, .095f, out contact);
        }

        private PlayerHealth Touch(Vector3 from, Vector3 to, float radius)
        {
            Vector3 line = to - from;
            float best = float.MaxValue;
            PlayerHealth result = null;
            foreach (var item in PlayerRegistry.All)
            {
                if (item is not PlayerHealth p || !p.IsAlive) continue;
                // Remote controllers are disabled. Test the replicated standing/crouched capsule.
                Vector3 center = p.Body.position + Vector3.up * p.ChestHeight;
                float u = Mathf.Clamp01(Vector3.Dot(center - from, line) / Mathf.Max(.0001f, line.sqrMagnitude));
                Vector3 contact = from + u * line;
                center.y = Mathf.Clamp(contact.y, p.Body.position.y + .32f, p.Body.position.y + p.ChestHeight + .38f);
                if ((center - contact).sqrMagnitude > radius * radius || u >= best || !Reachable(p)) continue;
                best = u;
                result = p;
            }
            return result;
        }

        // Walk successive chords around the last sound. Keep the centre fixed even on slopes.
        private void Circle(float dt)
        {
            if (Age < nextArc) return;
            if (route.Done)
            {
                var step = Quaternion.AngleAxis(direction * 36, orbitUp);
                var candidate = radial;
                for (int i = 0; i < 2; i++)
                {
                    candidate = step * candidate;
                    var point = route.SurfacePoint(centre + candidate * settings.searchRadius, orbitUp);
                    if (!route.Plan(transform.position, point, true)) continue;
                    radial = candidate;
                    break;
                }
                if (route.Done)
                {
                    // Reverse at a blocked arc instead of pushing into the same wall.
                    direction = -direction;
                    radial = Vector3.ProjectOnPlane(transform.position - centre, orbitUp).normalized;
                    if (radial.sqrMagnitude < .01f) radial = -transform.forward;
                    nextArc = Age + .14f;
                    return;
                }
            }
            if (!Follow(dt, settings.searchSpeed))
            {
                nextArc = Age + .075f;
                return;
            }
            var inward = Vector3.ProjectOnPlane(centre - transform.position, normal);
            if (inward.sqrMagnitude > .04f)
                facing = inward.normalized + facing.normalized * .6f;
            Turn(dt);
        }

        private void Search(float dt)
        {
            if (Age >= settings.probeSeconds) { Stop(Activity.Idle); return; }
            Circle(dt);
            var pose = Probe;
            if (pose.weight < .42f) return;
            Vector3 start = transform.position + transform.up * .36f;
            victim = Touch(Vector3.Lerp(start, pose.tip, .17f), pose.tip, .49f);
            if (victim)
            {
                facing = victim.Body.position - transform.position;
                SignalEars(facing, 1, true);
                Stop(Activity.Strike);
            }
        }

        private void Strike()
        {
            if (Age < settings.strikeWindup) return;
            if (victim && victim.IsSpawned && victim.IsAlive)
            {
                var offset = victim.Body.position + Vector3.up * victim.ChestHeight - transform.position;
                if (offset.magnitude < settings.tentacleReach + .48f &&
                    Vector3.Dot(transform.forward, offset.normalized) > .05f && Reachable(victim))
                {
                    victim.ServerTakeDamage(settings.strikeDamage, DeathCause.Monster);
                    finishedKill = !victim || !victim.IsAlive;
                }
            }
            victim = null;
            Stop(Activity.Recover);
        }

        private void Charge(float dt)
        {
            var start = transform.position;
            float step = Mathf.Min(remaining, settings.chargeSpeed * dt);
            float travel = FreeSpace(start, rush * step, .385f);
            Vector3 end = start + rush * travel;
            if (!Physics.Raycast(end + Vector3.up * .12f, Vector3.down, out var floor, .94f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || floor.normal.y < .7f)
            {
                Stop(Activity.Recover);
                return;
            }
            var hit = Touch(start, end, .85f);
            transform.position = floor.point + Vector3.up * .46f;
            remaining -= travel;
            if (hit)
            {
                if (!pendingCrash) target = hit.Body.position + hit.Velocity * .22f;
                hit.ServerTakeDamage(settings.chargeDamage, DeathCause.Monster);
                finishedKill = !hit || !hit.IsAlive;
            }
            if (hit || travel < step - .001f || remaining < .01f) Stop(Activity.Recover);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void RoarRpc()
        {
            LocalSounds.Play(SoundId.MonsterRoar, transform.position);
            if (TryGetComponent<MonsterMotion>(out var motion)) motion.Roar();
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer) return;
            float dt = Time.deltaTime;
            hearing.CoolDown(dt);
            byte level = (byte)Mathf.RoundToInt(hearing.Anger * 255f);
            if (anger.Value != level) anger.Value = level;
            switch (State)
            {
                case Activity.Idle:
                    if (Mathf.Abs(glance) > .01f)
                    {
                        float turn = glance * (1 - Mathf.Exp(-8 * dt));
                        transform.rotation *= Quaternion.Euler(0, turn, 0);
                        glance -= turn;
                    }
                    return;
                case Activity.Probe: Search(dt); break;
                case Activity.Strike: Strike(); break;
                case Activity.Brace:
                    if (Age >= settings.chargeWindup)
                    {
                        Change(Activity.Charge);
                        RoarRpc();
                    }
                    break;
                case Activity.Charge: Charge(dt); break;
                case Activity.Recover:
                    if (recoveringCharge || pendingCrash)
                    {
                        facing = target - transform.position;
                        Turn(dt);
                    }
                    if (Age >= (recoveringCharge ? settings.chargeRecovery : settings.recovery))
                    {
                        if (pendingCrash || (recoveringCharge && !finishedKill)) Pursue();
                        else Stop(finishedKill && hearing.Silent ? Activity.Idle : Activity.Probe);
                        recoveringCharge = false;
                        finishedKill = false;
                    }
                    return;
                default: Approach(dt); break;
            }
            if (State != Activity.Idle && State != Activity.Probe) Turn(dt);
        }

        private void Approach(float dt)
        {
            bool cautious = stalkUntil > 0;
            if (cautious ? Time.time >= stalkUntil :
                hearing.Silent && Time.time >= crashUntil && (!tracking || Time.time - heardAt > settings.approachMemory))
            {
                Stop(tracking ? Activity.Probe : Activity.Idle);
                return;
            }
            facing = target - transform.position;
            if (tracking && Time.time >= startAt && facing.magnitude < settings.probeReach * .8f &&
                FreeSpace(transform.position, facing, .05f) >= facing.magnitude - .16f)
            {
                Stop(Activity.Probe);
                return;
            }
            if (plan && Time.time >= startAt && Time.time >= nextPlan)
            {
                plan = false;
                nextPlan = Time.time + (cautious ? .46f : .12f);
                lastPlan = target;
                if (!route.Plan(transform.position, target)) route.Clear();
                if (route.Done) { Stop(cautious ? Activity.Idle : Activity.Probe); return; }
                Change(cautious ? Activity.Stalk : Activity.Crawl);
            }
            if (route.Done) return;
            float drive = Mathf.InverseLerp(settings.moveThreshold, 1, hearing.Anger);
            float desired = cautious ? settings.stalkSpeed * Mathf.Lerp(.64f, 1, confidence)
                : Mathf.Lerp(settings.startSpeed, settings.topSpeed, drive);
            if (Time.time < crashUntil) desired = Mathf.Max(desired, settings.searchSpeed);
            if (!Follow(dt, desired))
            {
                plan = true;
                nextPlan = Time.time + .12f;
            }
            else if (route.Done && cautious) Stop(Activity.Idle);
            else if (route.Done && Vector3.Distance(transform.position, target) > 2.2f) plan = true;
            else if (route.Done) Stop(Activity.Probe);
        }

        private bool Follow(float dt, float desired)
        {
            speed = Mathf.MoveTowards(speed, desired, dt * settings.acceleration * (State == Activity.Probe ? 2 : 1));
            float budget = speed * dt;
            while (!route.Done && budget > 0)
            {
                var next = route.Current;
                var ahead = route.Ahead;
                // Ore can move after planning. Invalidate this leg and replan from the current pose.
                if (!route.ClearStep(transform.position, next.Point))
                {
                    route.Clear();
                    return false;
                }
                float distance = Vector3.Distance(next.Point, transform.position);
                normal = Vector3.Slerp(next.Normal, ahead.Normal, .35f);
                facing = ahead.Point - transform.position;
                transform.position = Vector3.MoveTowards(transform.position, next.Point, budget);
                budget -= distance;
                if (budget >= 0) route.Advance();
            }
            return true;
        }

        private void Turn(float dt)
        {
            Vector3 up = Vector3.RotateTowards(transform.up, normal, 8.5f * dt, 0);
            Vector3 forward = Vector3.ProjectOnPlane(facing, up);
            Vector3 transported = Quaternion.FromToRotation(transform.up, up) * transform.forward;
            if (forward.sqrMagnitude > .001f)
            {
                float yaw = Vector3.SignedAngle(transported, forward, up);
                float limit = settings.turnDegreesPerSecond * dt;
                transported = Quaternion.AngleAxis(Mathf.Clamp(yaw, -limit, limit), up) * transported;
            }
            transform.rotation = Quaternion.LookRotation(transported, up);
        }
    }
}
