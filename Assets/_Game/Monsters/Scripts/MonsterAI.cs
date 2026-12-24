using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace MineYourBusiness.Monsters
{
    [RequireComponent(typeof(NavMeshAgent), typeof(MonsterHearing))]
    public sealed class MonsterAI : NetworkBehaviour
    {
        public enum Activity : byte { Patrol, Listen, Investigate, Search }
        [SerializeField] private MonsterSettings settings;
        private readonly NetworkVariable<Activity> state = new();
        public Activity State => state.Value;
        internal MonsterSettings Settings => settings;
        private NavMeshAgent agent;
        private MonsterHearing hearing;
        private NavMeshPath candidate;
        private Vector3 home, sound, progress;
        private float deadline, lastMove, scanYaw;
        private bool walking;

        public override void OnNetworkSpawn()
        {
            agent = GetComponent<NavMeshAgent>();
            hearing = GetComponent<MonsterHearing>();
            agent.enabled = IsServer;
            if (!IsServer) return;
            if (!agent.isOnNavMesh)
            {
                Debug.LogError("Spawn the monster on a baked NavMesh.", this);
                agent.enabled = false;
                return;
            }
            agent.updateRotation = false;
            agent.stoppingDistance = settings.arrivalDistance * .8f;
            candidate = new NavMeshPath();
            home = transform.position;
            hearing.Listen(this);
            Patrol();
        }

        public override void OnNetworkDespawn()
        {
            hearing.Forget();
            agent.enabled = false;
            walking = false;
        }

        private bool TryRoute(Vector3 point, float radius)
        {
            if (!NavMesh.SamplePosition(point, out var hit, radius, agent.areaMask) ||
                !agent.CalculatePath(hit.position, candidate) || candidate.status != NavMeshPathStatus.PathComplete)
                return false;
            if (!agent.SetPath(candidate)) return false;
            return true;
        }

        internal bool Investigate(Vector3 point)
        {
            if (!agent.enabled || !agent.isOnNavMesh) return false;
            bool near = (point - sound).sqrMagnitude < settings.arrivalDistance * settings.arrivalDistance;
            if (State != Activity.Patrol && near)
            {
                if (State == Activity.Search) deadline = Time.time + settings.searchTime;
                return true;
            }
            if (!TryRoute(point, settings.noiseProjection)) return false;
            sound = point;
            if (State == Activity.Investigate)
            {
                Walk(settings.investigateSpeed);
                return true;
            }
            // Updating a burst of footsteps must not keep restarting the listening delay.
            if (State != Activity.Listen) deadline = Time.time + settings.listenTime;
            state.Value = Activity.Listen;
            agent.isStopped = true;
            walking = false;
            return true;
        }

        private void Walk(float speed)
        {
            progress = transform.position;
            lastMove = Time.time;
            agent.speed = speed;
            agent.isStopped = false;
            walking = true;
        }

        private void Patrol()
        {
            state.Value = Activity.Patrol;
            for (int i = 0; i < 10; i++)
            {
                var offset = Random.insideUnitCircle * settings.patrolRadius;
                var target = home + new Vector3(offset.x, 0, offset.y);
                if ((target - transform.position).sqrMagnitude < 16 || !TryRoute(target, 2f)) continue;
                Walk(settings.patrolSpeed);
                return;
            }
            Pause(false);
        }

        private void Pause(bool search)
        {
            agent.ResetPath();
            walking = false;
            state.Value = search ? Activity.Search : Activity.Patrol;
            scanYaw = transform.eulerAngles.y;
            deadline = Time.time + (search ? settings.searchTime : settings.patrolPause);
        }

        private void Face(Vector3 direction)
        {
            direction.y = 0;
            if (direction.sqrMagnitude < .0001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction),
                settings.turnDegreesPerSecond * Time.deltaTime);
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer || !agent.enabled || !agent.isOnNavMesh) return;
            if (State == Activity.Listen)
            {
                Face(sound - transform.position);
                if (Time.time >= deadline)
                {
                    state.Value = Activity.Investigate;
                    Walk(settings.investigateSpeed);
                }
                return;
            }
            if (!walking)
            {
                if (Time.time >= deadline) Patrol();
                else if (State == Activity.Search)
                {
                    float t = 1 - (deadline - Time.time) / settings.searchTime;
                    Face(Quaternion.Euler(0, scanYaw + 52f * Mathf.Sin(t * 2 * Mathf.PI), 0) * Vector3.forward);
                }
                return;
            }
            if (agent.pathPending) return;
            if ((transform.position - progress).sqrMagnitude > .04f)
            {
                lastMove = Time.time;
                progress = transform.position;
            }
            if (!agent.hasPath || agent.pathStatus != NavMeshPathStatus.PathComplete ||
                agent.remainingDistance <= settings.arrivalDistance || Time.time - lastMove > settings.stuckTimeout)
            {
                Pause(State == Activity.Investigate);
                return;
            }
            Face(agent.steeringTarget - transform.position);
        }
    }
}
