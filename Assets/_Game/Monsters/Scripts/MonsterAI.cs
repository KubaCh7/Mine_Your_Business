using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    [RequireComponent(typeof(MonsterHearing))]
    public sealed class MonsterAI : NetworkBehaviour
    {
        public enum Activity : byte { Idle, Listen, Crawl }
        [SerializeField] private MonsterSettings settings;
        private readonly NetworkVariable<Activity> state = new();
        private readonly NetworkVariable<byte> anger = new();
        public Activity State => state.Value;
        public float Anger => anger.Value / 255f;
        internal MonsterSettings Settings => settings;
        private MonsterHearing hearing;
        private CrawlRoute route;
        private Vector3 target, lastPlan, normal, facing;
        private float startAt, speed;
        private bool plan;

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            route = new CrawlRoute();
            state.Value = Activity.Idle;
            anger.Value = 0;
            speed = 0;
            plan = false;
            facing = transform.forward;
            normal = transform.up;
            hearing = GetComponent<MonsterHearing>();
            hearing.Listen(this);
        }

        public override void OnNetworkDespawn()
        {
            if (hearing) hearing.Forget();
            route = null;
        }

        internal void Hear(Vector3 point)
        {
            target = point;
            if (State == Activity.Idle)
            {
                state.Value = Activity.Listen;
                startAt = Time.time + settings.listenTime;
            }
            if (hearing.Anger >= settings.moveThreshold &&
                (route.Done || (lastPlan - point).sqrMagnitude > .16f)) plan = true;
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer) return;
            float dt = Time.deltaTime;
            hearing.CoolDown(dt);
            byte quantized = (byte)Mathf.RoundToInt(hearing.Anger * 255f);
            if (anger.Value != quantized) anger.Value = quantized;
            if (hearing.Silent)
            {
                plan = false;
                speed = 0;
                route.Clear();
                if (State != Activity.Idle) state.Value = Activity.Idle;
                return;
            }
            if (plan && Time.time >= startAt)
            {
                plan = false;
                lastPlan = target;
                if (!route.Plan(transform.position, target)) route.Clear();
            }
            if (!route.Done)
            {
                state.Value = Activity.Crawl;
                float drive = Mathf.InverseLerp(settings.moveThreshold, 1, hearing.Anger);
                float desired = Mathf.Lerp(settings.startSpeed, settings.topSpeed, drive);
                speed = Mathf.MoveTowards(speed, desired, dt * settings.acceleration);
                float budget = speed * dt;
                while (!route.Done && budget > 0)
                {
                    var next = route.Current;
                    var ahead = route.Ahead;
                    var delta = next.Point - transform.position;
                    float distance = delta.magnitude;
                    normal = Vector3.Slerp(next.Normal, ahead.Normal, .35f);
                    facing = ahead.Point - transform.position;
                    transform.position = Vector3.MoveTowards(transform.position, next.Point, budget);
                    budget -= distance;
                    if (budget >= 0) route.Advance();
                }
            }
            if (route.Done)
            {
                speed = 0;
                if (State != Activity.Listen) state.Value = Activity.Listen;
                facing = target - transform.position;
            }
            // Transport forward across corners, including when heading straight into a wall.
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
