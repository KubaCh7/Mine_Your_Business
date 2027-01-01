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

        private void Awake() => gameObject.AddComponent<TrailerActing>().Cast = this;
    }

    // What a player cannot do in the game: turn only the head, wave, cheer. On top of the finished pose.
    [DefaultExecutionOrder(70)]   // LateUpdate after PlayerMiner (50) and Backpack (60), before the camera (100)
    internal sealed class TrailerActing : MonoBehaviour
    {
        internal TrailerCast Cast;

        private void LateUpdate()
        {
            if (Time.deltaTime <= 0f) return;
            foreach (var actor in Cast.Actors) actor.Perform(Time.deltaTime);
        }
    }

    // Cheer and Panic take both arms when the hands are empty, the left one when the right one has the pickaxe.
    internal enum Gesture { None, Wave, Cheer, Panic, Point }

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
        public bool Easy;                   // turns like a person: the eyes first, then the feet, and only as far as it must
        public float? Fixed;                // walks this way round, whatever the direction
        public Vector3? Eyes;               // where only the head turns to
        public FaceMood Mood;
        public bool Talks;
        public Gesture Does;
        public float Sway;                  // degrees, for a floor that shakes
        public float Hop;                   // metres, jumps for joy

        private readonly PlayerHealth health;
        private readonly PlayerMovement movement;
        private readonly PlatformRider rider;
        private readonly PlayerMiner miner;
        private readonly int look;
        private readonly float skin, own;
        private Vector3? goal;
        private Vector3 at;
        private float yaw, pace, spin, waits, headSpin, headTilt;
        private bool turning;
        private TrailerMeal meal;
        private bool dressed, thrown, seated;
        private Hold holding;
        private FaceMood shown;
        private float headYaw, headPitch, hop, flown;
        private readonly float[] raised = new float[2];
        private Gesture last;
        private readonly Transform tool;
        private Quaternion toolWas;
        private bool toolMoved;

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
            tool = (Transform)typeof(PlayerMiner).GetField("tool", Inside).GetValue(miner);
            // Nobody sends its place. NGO leaves a switched off NetworkTransform alone.
            body.GetComponent<NetworkTransform>().enabled = false;
            skin = movement.Controller ? movement.Controller.skinWidth : 0f;
            own = id * .37f % 10f;
            Put(at, yaw);
        }

        public Vector3 At => at;
        // Where it is in the picture, also while it flies.
        public Vector3 Middle => miner.Tumble != null ? miner.Tumble.Hips : (Body ? Body.position : at) + Vector3.up;
        public Vector3 Head => miner.Body ? miner.Body.pose.head.position : at + Vector3.up * 1.6f;
        // The parts of the thrown body. The falling body is not a child of the player.
        public Rigidbody[] Parts => miner.Body ? miner.Body.GetComponentsInChildren<Rigidbody>() : System.Array.Empty<Rigidbody>();
        public bool Limp => thrown || !Body || !health.IsAlive;

        // ---------- orders ----------

        public void Put(Vector3 where, float turn)
        {
            at = Ground(where, .9f, out var floor) ? floor : where;
            yaw = turn;
            goal = null;
            Look = Eyes = null;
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

        // The monster eats it. From here on nothing else moves it. False: the monster cannot take it.
        public TrailerMeal Feed(Monsters.MonsterAI beast, bool cup = false)
        {
            if (Limp || meal != null) return meal;
            Drop();
            goal = null;
            Talks = false;
            Does = Gesture.None;
            return meal = new TrailerMeal(beast, health, cup);
        }

        // The pickaxe falls out of the hand.
        private void Drop()
        {
            if (!Carry.PickaxeOut || !tool) return;
            var loose = new GameObject("Trailer pickaxe");
            loose.transform.SetPositionAndRotation(tool.position, tool.rotation);
            var box = new Bounds();
            foreach (var part in tool.GetComponentsInChildren<MeshRenderer>())
            {
                if (!part.enabled || !part.TryGetComponent<MeshFilter>(out var mesh) || !mesh.sharedMesh) continue;
                var copy = new GameObject(part.name, typeof(MeshFilter), typeof(MeshRenderer));
                copy.GetComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                copy.GetComponent<MeshRenderer>().sharedMaterials = part.sharedMaterials;
                copy.transform.SetPositionAndRotation(part.transform.position, part.transform.rotation);
                copy.transform.localScale = part.transform.lossyScale;
                copy.transform.SetParent(loose.transform, true);
                foreach (float x in new[] { -1f, 1f })
                    foreach (float y in new[] { -1f, 1f })
                        foreach (float z in new[] { -1f, 1f })
                            box.Encapsulate(loose.transform.InverseTransformPoint(copy.transform.TransformPoint(mesh.sharedMesh.bounds.center + Vector3.Scale(mesh.sharedMesh.bounds.extents, new Vector3(x, y, z)))));
            }
            var hull = loose.AddComponent<BoxCollider>();
            hull.center = box.center;
            hull.size = box.size;
            var body = loose.AddComponent<Rigidbody>();
            body.interpolation = RigidbodyInterpolation.None;
            body.linearVelocity = Body.right * 1.3f + Vector3.up * 1.2f;
            body.angularVelocity = new Vector3(2f, 4f, -5f);
            if (movement.Controller) Physics.IgnoreCollision(hull, movement.Controller);
            Object.Destroy(loose, 15f);
        }

        // ---------- the acting ----------

        public void Perform(float dt)
        {
            if (!Body || !miner.Body) return;
            float t = Time.time + own;
            if (thrown) flown += dt;
            // A copy of a thrown body is drawn to the place its owner reports, five times the distance every second.
            // Nobody reports for an actor, so the place runs ahead of the body and never holds it back.
            if (thrown && miner.Tumble != null && miner.Body.pose.hips.TryGetComponent<Rigidbody>(out var hips))
                Body.position = new Vector3(hips.position.x + hips.linearVelocity.x * .2f, hips.position.y, hips.position.z + hips.linearVelocity.z * .2f);
            var mood = thrown ? flown < 1.6f ? FaceMood.Terror : FaceMood.Dazed : health.Grabbed ? FaceMood.Terror : Mood;
            if (mood != shown) Set(miner, "mood", shown = mood);
            miner.TestVoice = Talks && !Limp ? Mathf.Clamp01(.15f + .85f * Mathf.PerlinNoise(t * 5f, own)) * (Mathf.PerlinNoise(t * .9f, 7f + own) > .32f ? 1f : 0f) : 0f;
            if (meal != null)
            {
                meal.Shape(miner.Body);
                return;
            }
            if (Limp || health.Grabbed) return;
            var pose = miner.Body.pose;
            Vector3 right = Body.right, up = Vector3.up, ahead = Body.forward;
            // A pickaxe goes with the hand that holds it. What is carried stays where it is, and so do the arms.
            var hand = pose.ha[0];
            Vector3 from = hand.position;
            var turned = hand.rotation;
            bool loaded = Carry.Occupied;
            if (Sway > 0f && !loaded)
            {
                var lean = Quaternion.AngleAxis(Sway * (Mathf.Sin(t * 2.6f) + .5f * Mathf.Sin(t * 5.7f)), ahead) * Quaternion.AngleAxis(Sway * .6f * Mathf.Sin(t * 3.7f), right);
                pose.spine.rotation = lean * pose.spine.rotation;
            }

            float yawTo = 7f * Mathf.Sin(t * .8f), pitchTo = 3f * Mathf.Sin(t * 1.3f);
            var sees = Eyes ?? (Easy ? Look : null);
            if (sees.HasValue)
            {
                var way = Quaternion.Inverse(Body.rotation) * (sees.Value - pose.head.position);
                yawTo = Mathf.Clamp(Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, -52f, 52f);
                pitchTo = Mathf.Clamp(-Mathf.Atan2(way.y, new Vector2(way.x, way.z).magnitude) * Mathf.Rad2Deg, -35f, 35f);
            }
            if (Talks) pitchTo += 6f * Mathf.Sin(t * 7f) * Mathf.PerlinNoise(t * 1.5f, 3f);
            if (Easy)
            {
                headYaw = Mathf.SmoothDamp(headYaw, yawTo, ref headSpin, .17f, 260f, dt);
                headPitch = Mathf.SmoothDamp(headPitch, pitchTo, ref headTilt, .2f, 160f, dt);
            }
            else
            {
                headYaw = Mathf.Lerp(headYaw, yawTo, 1f - Mathf.Exp(-9f * dt));
                headPitch = Mathf.Lerp(headPitch, pitchTo, 1f - Mathf.Exp(-9f * dt));
            }
            var part = Quaternion.AngleAxis(headYaw * .3f, up);
            if (!loaded) pose.chest.rotation = part * pose.chest.rotation;
            pose.head.rotation = Quaternion.AngleAxis(headYaw * .7f, up) * Quaternion.AngleAxis(headPitch, right) * pose.head.rotation;

            if (Carry.PickaxeOut && tool)
            {
                var by = hand.rotation * Quaternion.Inverse(turned);
                toolWas = tool.localRotation;
                toolMoved = true;
                tool.SetPositionAndRotation(hand.position + by * (tool.position - from), by * tool.rotation);
            }

            if (Does != Gesture.None) last = Does;
            bool free = !Carry.PickaxeOut && !Carry.Occupied && holding.Kind != HoldKind.CartPush;
            for (int side = 0; side < 2; side++)
            {
                bool wanted = Does != Gesture.None && (side == 0 ? free && Does is Gesture.Cheer or Gesture.Panic : !Carry.Occupied && holding.Kind != HoldKind.CartPush);
                raised[side] = Mathf.MoveTowards(raised[side], wanted ? 1f : 0f, 4.5f * dt);
                if (raised[side] <= 0f) continue;
                float s = side == 0 ? 1f : -1f, beat = t + side * .13f;
                var shoulder = pose.ua[side].position;
                var palm = shoulder + last switch
                {
                    Gesture.Wave => up * .40f + right * (s * (.22f + .15f * Mathf.Sin(beat * 10f))) + ahead * .10f,
                    Gesture.Cheer => up * (.46f + .09f * Mathf.Sin(beat * 11f)) + right * (s * .20f) + ahead * .08f,
                    Gesture.Panic => up * (.34f + .16f * Mathf.Sin(beat * 15f + side * 2.4f)) + right * (s * (.28f + .12f * Mathf.Cos(beat * 13f))) + ahead * .06f,
                    _ => ((Eyes ?? shoulder + ahead) - shoulder).normalized * .52f
                };
                MinerReach.Reach(pose, side, palm, last == Gesture.Point ? up : -ahead, false, right * (s * .7f) - up * .4f, Mathf.SmoothStep(0f, 1f, raised[side]));
            }
        }

        // ---------- every frame ----------

        public void Tick(float dt)
        {
            if (!Body) return;
            if (toolMoved && tool) tool.localRotation = toolWas;
            toolMoved = false;
            if (!dressed && miner.Body)
            {
                dressed = true;
                miner.Dress(CaveTest.MinerLook.Preset(look));
            }
            if (meal != null)
            {
                meal.Tick(dt);
                yaw = Mathf.SmoothDampAngle(yaw, meal.Facing, ref spin, .1f, 900f, dt);
                Body.SetPositionAndRotation(meal.Place, Quaternion.Euler(0f, yaw, 0f));
                return;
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
                var rig = CaveTest.CaveRig.On;
                if (rig && holding.Id < rig.carts.Count)
                {
                    var cart = rig.carts[holding.Id];
                    Body.position = holding.Kind == HoldKind.CartRide ? cart.SeatAt : cart.StandAt(holding.Far, 0f, Body.position.y);
                }
                at = Body.position - Vector3.up * skin;
                if (Ground(at, .6f, out var under) && holding.Kind == HoldKind.CartPush) Body.position = new Vector3(Body.position.x, under.y + skin, Body.position.z);
                Body.rotation = Quaternion.Euler(0f, yaw, 0f);
                return;
            }
            Walk(dt);
            hop = Hop > 0f && Time.time >= 0f ? Hop * Mathf.Abs(Mathf.Sin((Time.time + own) * 6.5f)) : Mathf.MoveTowards(hop, 0f, 2f * dt);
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
            if (Easy) TurnEasy(wanted, left > 0f, dt);
            else yaw = Mathf.LerpAngle(yaw, wanted, 1f - Mathf.Exp(-8f * dt));
            if (Ground(at, .8f, out var floor)) at.y = Mathf.Lerp(at.y, floor.y, 1f - Mathf.Exp(-18f * dt));
        }

        // Standing, the head does the small turns. Beyond them the feet follow a moment later, not faster than a person
        // turns on the spot. MinerWalk puts the feet over one after the other.
        private void TurnEasy(float wanted, bool walks, float dt)
        {
            float off = Mathf.Abs(Mathf.DeltaAngle(yaw, wanted));
            if (walks || Fixed.HasValue)
            {
                turning = false;
                waits = 0f;
                yaw = Mathf.SmoothDampAngle(yaw, wanted, ref spin, .16f, 300f, dt);
                return;
            }
            waits = off > 38f ? waits + dt : 0f;
            if (waits > .16f) turning = true;
            else if (off < 5f) turning = false;
            yaw = Mathf.SmoothDampAngle(yaw, turning ? wanted : yaw, ref spin, turning ? .3f : .12f, 190f, dt);
        }

        private void Show() => Body.SetPositionAndRotation(at + Vector3.up * (skin + hop), Quaternion.Euler(0f, yaw, 0f));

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

        internal static void Store(object variable, object value)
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
