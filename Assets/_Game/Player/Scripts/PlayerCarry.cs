using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    public sealed class PlayerCarry : NetworkBehaviour
    {
        private const float GripDistance = .52f;
        private const float OreRadius = .32f;
        private readonly RaycastHit[] obstacles = new RaycastHit[8];
        internal static readonly Quaternion GripRotation = Quaternion.Euler(12, -22, 4);
        internal Vector3 ViewGrip { get; set; }
        public OreItem Held { get; private set; }
        public bool Holding => Held != null;
        internal NoiseLure Lure { get; set; }
        internal bool HasDrink => Lure && Lure.IsDrink;
        internal bool Occupied => Holding || Lure;
        internal float ThrowTime { get; set; } = float.NegativeInfinity;
        internal HeavyCrystal Heavy => Holding ? Held.Heavy : null;
        internal bool Dragging => Heavy && !Heavy.Paired;
        public Vector3 WorldGrip => transform.TransformPoint(0, 1.08f, GripDistance);

        internal void Attach(OreItem item)
        {
            Held = item;
            ViewGrip = new Vector3(0, -.336f, .864f);
            GetComponent<Pickaxe>().Stow();
        }

        internal void Detach(OreItem item)
        {
            if (Held == item) Held = null;
        }

        public override void OnNetworkDespawn()
        {
            ServerReleaseCargo();
            Held = null;
            Lure = null;
        }

        internal void ServerReleaseCargo()
        {
            if (Lure && Lure.IsServer && Lure.IsSpawned && !NetworkManager.ShutdownInProgress)
                Lure.ReturnUnused(this);
            if (Holding && Held.IsServer && Held.IsSpawned && !NetworkManager.ShutdownInProgress)
            {
                if (Heavy) Heavy.Leave(this, false);
                else Held.ServerRelease(ReleasePoint(WorldGrip, 1.08f), transform.rotation, hover: false);
            }
        }

        private Vector3 ReleasePoint(Vector3 target, float height, float radius = OreRadius)
        {
            // Only retract the grip if it would put the ore through a wall. No floor required.
            Vector3 start = transform.position + Vector3.up * height;
            Vector3 offset = target - start;
            float distance = offset.magnitude;
            if (distance < .001f) return start;
            Vector3 forward = offset / distance;
            int count = Physics.SphereCastNonAlloc(start, radius, forward, obstacles, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == obstacles.Length) return start;
            for (int i = 0; i < count; i++)
            {
                if (obstacles[i].collider.transform.IsChildOf(transform)) continue;
                distance = Mathf.Min(distance, Mathf.Max(0f, obstacles[i].distance - .01f));
            }
            return start + forward * distance;
        }

        internal void DropGlass(Transform eyes, Quaternion view)
        {
            if (!IsServer || !HasDrink || !Mathf.Approximately(Quaternion.Dot(view, view), 1f)
                || !((view * Vector3.forward).z >= 0)) return;
            var rotation = transform.rotation * view;
            var target = eyes.position + rotation * new Vector3(.21f, -.21f, .8f);
            var point = ReleasePoint(target, Mathf.Min(eyes.localPosition.y, 1.5f), .16f);
            Lure.ReleaseGlass(this, point, rotation * GripRotation, true);
        }

        internal void ServerThrowOre(Transform eyes,Vector3 direction,MiningSettings rules)
        {
            if(!IsServer || !Holding || Heavy || !Mathf.Approximately(direction.sqrMagnitude,1) ||
               Vector3.Dot(transform.forward,direction)<-.05f) return;
            var health=GetComponent<PlayerHealth>();
            if(!health.IsAlive || health.Busy || health.Drinking) return;
            var ore=Held;
            var position=ReleasePoint(eyes.position+direction*.65f,Mathf.Min(eyes.localPosition.y,1.5f));
            ore.ServerRelease(position,Quaternion.LookRotation(direction),false);
            var rigid=ore.GetComponent<Rigidbody>();
            rigid.linearVelocity=direction*rules.throwSpeed+Vector3.up*rules.throwLift;
            rigid.angularVelocity=new Vector3(3,5,2);
            ThrowTime=Time.time;
        }

        internal void ServerDrop(Transform eyes, Quaternion view, Vector3 grip)
        {
            if (!IsServer || !Holding) return;
            if (Heavy)
            {
                Heavy.Leave(this, true);
                return;
            }
            // Keep the release within arm's reach. The host owns the position and wall sweep.
            if (!Mathf.Approximately(Quaternion.Dot(view, view), 1f)
                || !((view * Vector3.forward).z >= 0f)
                || !(Mathf.Abs(grip.x) <= .08f && grip.y >= -.8f && grip.y <= -.22f
                    && Mathf.Abs(grip.z - .864f) < .01f)) return;
            var rotation = transform.rotation * view;
            var target = eyes.position + rotation * grip;
            var point = ReleasePoint(target, Mathf.Min(eyes.localPosition.y, 1.5f));
            Held.ServerRelease(point, rotation * GripRotation, hover: true);
        }
    }
}
