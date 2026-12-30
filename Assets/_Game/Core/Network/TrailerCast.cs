using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MineYourBusiness.Player;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Moves the crew of the trailer once a frame, before anything measures how fast a body moves.
    [DefaultExecutionOrder(-58)]   // LateUpdate after PlatformRider (-60), before the steps of the miners (-55)
    internal sealed class TrailerCast : MonoBehaviour
    {
        public readonly List<TrailerActor> Actors = new List<TrailerActor>();

        private void LateUpdate()
        {
            if (Time.deltaTime <= 0f) return;
            foreach (var actor in Actors) actor.Tick(Time.deltaTime);
        }
    }

    // One of the crew: a real player body that belongs to a client who does not exist. The game draws it like any other
    // player, with steps, dust and sounds. What the owner's machine would do, this does.
    internal sealed class TrailerActor
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;

        public readonly Transform Body;
        public readonly ulong Id;
        public readonly Pickaxe Axe;
        public readonly PlayerCarry Carry;

        public float Speed = 2f;            // m/s, the walk gets there softly
        public Vector3? Look;               // where it looks while it stands
        public float? Fixed;                // walks this way round, whatever the direction

        private readonly PlayerHealth health;
        private readonly PlayerMovement movement;
        private readonly PlatformRider rider;
        private readonly PlayerMiner miner;
        private readonly int look;
        private readonly float skin, own;
        private Vector3? goal;
        private Vector3 at;
        private float yaw, pace;
        private bool dressed, thrown, seated;
        private Hold holding;

        public TrailerActor(GameObject body, ulong id, int look, Vector3 at, float yaw)
        {
            Body = body.transform;
            Id = id;
            this.look = look;
            Axe = body.GetComponent<Pickaxe>();
            Carry = body.GetComponent<PlayerCarry>();
            health = body.GetComponent<PlayerHealth>();
            movement = body.GetComponent<PlayerMovement>();
            rider = body.GetComponent<PlatformRider>();
            miner = body.GetComponent<PlayerMiner>();
            // Nobody sends its place. NGO leaves a switched off NetworkTransform alone.
            body.GetComponent<NetworkTransform>().enabled = false;
            skin = movement.Controller ? movement.Controller.skinWidth : 0f;
            own = id * .37f % 10f;
            Put(at, yaw);
        }

        public Vector3 At => at;
        public bool Limp => thrown || !Body || !health.IsAlive;

        // ---------- orders ----------

        public void Put(Vector3 where, float turn)
        {
            at = Ground(where, .9f, out var floor) ? floor : where;
            yaw = turn;
            goal = null;
            Look = null;
            pace = 0f;
            Show();
        }

        public void Turn(float to) => yaw = to;
        public void Go(Vector3 to) => goal = to;
        public void Stop() => goal = null;
        public void Low(bool on) => Set(movement, "low", on);
        public void EmptyHands() => Carry.ServerSlot(1);

        public void Take(OreItem ore)
        {
            EmptyHands();
            ore.SetCarrier(Carry);
        }

        // Pushes or rides a cart. The cart then keeps the body in its place.
        public void Hold(Hold what)
        {
            holding = what;
            if (what.Kind != HoldKind.None) EmptyHands();
            Set(movement, "held", what.Bits);
        }

        // Stands on a moving floor.
        public void Ride(int platform, Vector3 place, float turn)
        {
            var field = typeof(PlatformRider).GetField("seat", Inside);
            var type = typeof(PlatformRider).GetNestedType("Seat", BindingFlags.NonPublic);
            object seat = System.Activator.CreateInstance(type);
            type.GetField("Platform").SetValue(seat, platform);
            type.GetField("Position").SetValue(seat, place);
            type.GetField("Yaw").SetValue(seat, turn);
            Store(field.GetValue(rider), seat);
            seated = platform != Platforms.None;
        }

        // Something hits it: from here on it is a ragdoll.
        public void Fly(Vector3 velocity)
        {
            if (Limp) return;
            thrown = true;
            goal = null;
            health.StageThrow(velocity);
        }

        // ---------- every frame ----------

        public void Tick(float dt)
        {
            if (!Body) return;
            if (!dressed && miner.Body)
            {
                dressed = true;
                miner.Dress(CaveTest.MinerLook.Preset(look));
            }
            if (health.Grabbed)
            {
                // The monster has it. The owner's machine would carry the body there.
                Body.position = health.GripPosition;
                return;
            }
            if (Limp) return;
            if (seated)
            {
                at = Body.position;
                return;
            }
            if (holding.Kind == HoldKind.CartRide || holding.Kind == HoldKind.CartPush)
            {
                at = Body.position - Vector3.up * skin;
                if (Ground(at, .6f, out var under) && holding.Kind == HoldKind.CartPush) Body.position = new Vector3(Body.position.x, under.y + skin, Body.position.z);
                Body.rotation = Quaternion.Euler(0f, yaw, 0f);
                return;
            }
            Walk(dt);
            Show();
        }

        private void Walk(float dt)
        {
            float wanted = yaw;
            var way = goal.HasValue ? Vector3.ProjectOnPlane(goal.Value - at, Vector3.up) : Vector3.zero;
            float left = way.magnitude;
            if (goal.HasValue && left < .06f)
            {
                goal = null;
                left = 0f;
            }
            // Nobody starts, stops or keeps a speed like a machine.
            float now = goal.HasValue ? Mathf.Min(Speed * (1f + .05f * Mathf.Sin(Time.time * 1.7f + own)), .35f + left * 3f) : 0f;
            pace = Mathf.MoveTowards(pace, now, 7f * dt);
            if (left > 0f)
            {
                at += way / left * Mathf.Min(pace * dt, left);
                wanted = Quaternion.LookRotation(way).eulerAngles.y + 2.5f * Mathf.Sin(Time.time * 1.1f + own * 2f);
            }
            else if (Look.HasValue)
            {
                var there = Vector3.ProjectOnPlane(Look.Value - at, Vector3.up);
                if (there.sqrMagnitude > .01f) wanted = Quaternion.LookRotation(there).eulerAngles.y;
            }
            if (Fixed.HasValue) wanted = Fixed.Value;
            yaw = Mathf.LerpAngle(yaw, wanted, 1f - Mathf.Exp(-8f * dt));
            if (Ground(at, .8f, out var floor)) at.y = Mathf.Lerp(at.y, floor.y, 1f - Mathf.Exp(-18f * dt));
        }

        private void Show() => Body.SetPositionAndRotation(at + Vector3.up * skin, Quaternion.Euler(0f, yaw, 0f));

        // The floor within so many metres above or below a point. Players and loose things are no floor.
        public static bool Ground(Vector3 near, float range, out Vector3 floor)
        {
            floor = near;
            float best = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(near + Vector3.up * range, Vector3.down, range * 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y < .5f || hit.distance >= best || hit.rigidbody || hit.collider.GetComponentInParent<PlayerMovement>()) continue;
                best = hit.distance;
                floor = hit.point;
            }
            return best < float.MaxValue;
        }

        // ---------- what only the owner may write ----------

        private static void Set(object script, string field, object value) => Store(script.GetType().GetField(field, Inside).GetValue(script), value);

        private static void Store(object variable, object value)
        {
            for (var type = variable.GetType(); type != null; type = type.BaseType)
            {
                var inside = type.GetField("m_InternalValue", Inside | BindingFlags.DeclaredOnly);
                if (inside == null) continue;
                inside.SetValue(variable, value);
                return;
            }
            Debug.LogError("Trailer: NGO has no m_InternalValue any more.");
        }
    }
}
