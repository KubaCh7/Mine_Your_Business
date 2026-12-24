using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    [RequireComponent(typeof(MonsterHearing))]
    public sealed class MonsterAI : NetworkBehaviour
    {
        public enum Activity : byte { Idle, Listen, Crawl, Probe, Strike, Brace, Charge, Recover }
        [SerializeField] private MonsterSettings settings;
        private readonly NetworkVariable<Activity> state = new();
        private readonly NetworkVariable<byte> anger = new();
        private readonly NetworkVariable<double> began = new();
        public Activity State => state.Value;
        public float Anger => anger.Value / 255f;
        internal MonsterSettings Settings => settings;
        internal float Age => Mathf.Max(0, (float)(NetworkManager.ServerTime.Time - began.Value));
        private MonsterHearing hearing;
        private CrawlRoute route;
        private Vector3 target, lastPlan, normal, facing, rush;
        private float startAt, speed, heardAt, nextCharge, remaining, nextPlan;
        private bool plan, tracking;
        private PlayerHealth victim;
        private readonly RaycastHit[] hits = new RaycastHit[20];

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            route = new CrawlRoute();
            Change(Activity.Idle);
            anger.Value = 0;
            speed = nextCharge = nextPlan = 0;
            plan = tracking = false;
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
            state.Value = next;
            began.Value = NetworkManager.ServerTime.Time;
            if (next != Activity.Crawl) speed = 0;
        }

        private void Stop(Activity next)
        {
            route.Clear();
            plan = tracking = false;
            Change(next);
        }

        internal void Hear(Vector3 point, NoiseInfo sound, bool direct)
        {
            if (State == Activity.Charge || State == Activity.Brace || State == Activity.Recover) return;
            if (direct && sound.Kind == NoiseKind.Footstep && TryCharge(sound)) return;
            if (State == Activity.Strike) return;
            heardAt = Time.time;
            target = point;
            if (State == Activity.Probe && (target - transform.position).magnitude < settings.probeReach) return;
            if (State == Activity.Idle || State == Activity.Probe)
            {
                Change(Activity.Listen);
                startAt = Time.time + settings.listenTime;
            }
            tracking |= hearing.Anger >= settings.moveThreshold;
            // A single close rustle warrants reaching out, not knowing which object is a player.
            if (direct && (target - transform.position).magnitude < settings.probeReach) tracking = true;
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
                normal = Vector3.up;
                facing = rush;
                remaining = settings.chargeDistance;
                nextCharge = Time.time + settings.chargeCooldown;
                Stop(Activity.Brace);
                return true;
            }
            return false;
        }

        private float FreeSpace(Vector3 from, Vector3 delta, float radius)
        {
            float length = delta.magnitude;
            if (length < .001f) return 0;
            int count = Physics.SphereCastNonAlloc(from, radius, delta / length, hits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return 0;
            for (int i = 0; i < count; i++)
                if (hits[i].collider is not CharacterController)
                    length = Mathf.Min(length, Mathf.Max(0, hits[i].distance - .025f));
            return length;
        }

        private bool Reachable(PlayerHealth p)
        {
            Vector3 from = transform.position + transform.up * .32f;
            Vector3 delta = p.Body.position + Vector3.up * p.ChestHeight - from;
            return FreeSpace(from, delta, .075f) >= delta.magnitude - .001f;
        }

        // Both rendered arms and the server's touch test use this same surface-clamped sweep.
        internal Vector3 Feel(float side)
        {
            float t = Age / settings.probeSeconds;
            float sweep = .5f - .5f * Mathf.Cos((t * 2.4f + side * .06f) * 2 * Mathf.PI);
            float angle = side * Mathf.Lerp(-9, 112, sweep);
            Vector3 from = transform.position + transform.up * .45f;
            var direction = Quaternion.AngleAxis(angle, transform.up) * transform.forward;
            Vector3 delta = direction * (settings.probeReach * (.85f + .15f * Mathf.Sin(t * 11 + side)))
                + transform.up * (.36f * Mathf.Sin(t * 15 + side) - .22f);
            return from + delta.normalized * FreeSpace(from, delta, .095f);
        }

        internal Vector3 ClampArm(Vector3 point)
        {
            var from = transform.position + transform.up * .45f;
            var delta = point - from;
            return from + delta.normalized * FreeSpace(from, delta, .095f);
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

        private void Search()
        {
            if (Age < .16f) return;
            Vector3 start = transform.position + transform.up * .45f;
            victim = Touch(start, Feel(-1), .51f) ?? Touch(start, Feel(1), .51f);
            if (victim)
            {
                facing = victim.Body.position - transform.position;
                Stop(Activity.Strike);
            }
            else if (Age >= settings.probeSeconds) Stop(Activity.Idle);
        }

        private void Strike()
        {
            if (Age < settings.strikeWindup) return;
            if (victim && victim.IsSpawned && victim.IsAlive)
            {
                var offset = victim.Body.position + Vector3.up * victim.ChestHeight - transform.position;
                if (offset.magnitude < settings.probeReach + .48f &&
                    Vector3.Dot(transform.forward, offset.normalized) > .05f && Reachable(victim))
                    victim.ServerTakeDamage(settings.strikeDamage, DeathCause.Monster);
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
            if (hit) hit.ServerTakeDamage(settings.chargeDamage, DeathCause.Monster);
            if (hit || travel < step - .001f || remaining < .01f) Stop(Activity.Recover);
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
                case Activity.Idle: return;
                case Activity.Probe: Search(); break;
                case Activity.Strike: Strike(); break;
                case Activity.Brace:
                    if (Age >= settings.chargeWindup) Change(Activity.Charge);
                    break;
                case Activity.Charge: Charge(dt); break;
                case Activity.Recover:
                    if (Age >= settings.recovery) Stop(Activity.Probe);
                    return;
                default: Approach(dt); break;
            }
            if (State != Activity.Idle) Turn(dt);
        }

        private void Approach(float dt)
        {
            if (hearing.Silent && (!tracking || Time.time - heardAt > settings.approachMemory))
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
                nextPlan = Time.time + .12f;
                lastPlan = target;
                if (!route.Plan(transform.position, target)) route.Clear();
                if (route.Done) { Stop(Activity.Probe); return; }
                Change(Activity.Crawl);
            }
            if (route.Done) return;
            float drive = Mathf.InverseLerp(settings.moveThreshold, 1, hearing.Anger);
            float desired = Mathf.Lerp(settings.startSpeed, settings.topSpeed, drive);
            speed = Mathf.MoveTowards(speed, desired, dt * settings.acceleration);
            float budget = speed * dt;
            while (!route.Done && budget > 0)
            {
                var next = route.Current;
                var ahead = route.Ahead;
                float distance = Vector3.Distance(next.Point, transform.position);
                normal = Vector3.Slerp(next.Normal, ahead.Normal, .35f);
                facing = ahead.Point - transform.position;
                transform.position = Vector3.MoveTowards(transform.position, next.Point, budget);
                budget -= distance;
                if (budget >= 0) route.Advance();
            }
            if (route.Done) Stop(Activity.Probe);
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
