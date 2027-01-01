using System;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Loose things on the network (ore, crystals, bottles, the shop and the storage rack) and the two places
    // of the game. The lobby and the cave are built at the same coordinates and a machine holds only one of them, so
    // a thing left in the lobby must not hang in the air of the cave, and the other way round.
    //
    // The host remembers, for every network object that is not a player, the place it lies in. While the crew is in
    // the other place the thing is stowed: frozen on the host, hidden on every machine, and it comes back exactly
    // where it was. A thing that lies inside the train when the doors close rides along: every machine pins it to
    // its own copy of the train, the way PlatformRider does with players. The same holds for a thing that lies on
    // the lift platform when it starts to move or lands there on the way, until the platform stops. What gets under
    // the platform is put back on it: nobody could reach it there. A thing somebody carries is never touched,
    // and a thing that rides along can be picked up like one on solid ground, which frees it. Goods
    // the shop or the rack holds (IGoods.IsStored) always belong to the lobby, also when they get there while the crew
    // is away.
    //
    // It works on any NetworkObject from the outside; the ore scripts know nothing about it. What is left in a cave
    // stays stowed for good (that cave never comes back); its own system removes it (LeftInCave, see CaveOres).
    // Sits on the DayManager prefab.
    [DefaultExecutionOrder(-18)]   // LateUpdate after the lift and the train, before the scripts that look where a thing is
    [RequireComponent(typeof(DayManager))]
    public sealed class CargoKeeper : NetworkBehaviour
    {
        private const byte InLobby = 1, InCave = 2, InTrain = 3, OnLift = 4;
        private const float LookEvery = .25f;   // seconds between the host's looks for new things
        private const float LiftAtRest = .01f;  // metres between the platform and its goal that still count as standing
        private const float HideEvery = .25f;   // seconds between looks for parts that came back on while hidden
        private const float SlowApart = 1f;     // m/s at which things that lie inside one another are pushed apart
        private const int Rings = 3;            // how far round it free floor is looked for, in rings of its own width
        private const float WidestRest = .35f;  // metres round a thing that count when it is laid on the floor or on others
        private const float LiftHold = .5f;     // seconds a thing stays pinned after the host's platform has stopped

        private const float LiftRim = 5.5f;     // metres from the middle of the platform to the guard that is up during a ride
        private const float BackOnLift = 3f;    // no farther from the middle than this is a thing put back on the platform
        private const float Settled = .3f;      // m/s below which a thing counts as lying still

        private struct Entry : INetworkSerializeByMemcpy, IEquatable<Entry>
        {
            public ulong Id;
            public byte Place;
            public int Day;               // InCave: the day of that cave
            public Vector3 Position;      // InTrain and OnLift: in the train's or the platform's own space
            public Quaternion Rotation;

            public bool Equals(Entry other) => Id == other.Id && Place == other.Place && Day == other.Day &&
                                               Position == other.Position && Rotation == other.Rotation;
        }

        // Host only.
        private sealed class Item
        {
            public NetworkObject Thing;
            public ICargo Cargo;
            public IGoods Goods;
            public ILoose Loose;
            public IResting Rest;
            public Rigidbody Body;
            public bool Held;             // somebody carried it a moment ago
            public byte Place;
            public int Day;
            public bool Frozen, WasKinematic;
            public bool Lifted;           // frozen because it rides the lift platform right now
            public NetworkTransform Silent;   // it rides along and sends no positions, null = it sends them as usual
            public float MoveStep, TurnStep;  // what it sends from normally
        }

        // On every machine: what this machine switched off to hide a thing.
        private sealed class Cover
        {
            public readonly List<Renderer> Renderers = new();
            public readonly List<Collider> Colliders = new();
            public readonly List<Light> Lights = new();
        }

        // Everything that does not simply lie in the place the crew is in.
        private NetworkList<Entry> stowed;
        private DayManager day;
        private readonly Dictionary<ulong, Item> items = new();
        private readonly Dictionary<ulong, Cover> covers = new();
        private readonly List<ulong> gone = new();
        // The things themselves, not their ids: Netcode gives the id of a thing that is gone to a new one after a while
        // (NetworkIdRecycleDelay). An ore that got the id of yesterday's rock was left behind by the train.
        private readonly HashSet<NetworkObject> ignored = new();
        private TrainStage seen;
        private float lookAt, hideAt;
        private int lookCount;
        private int liftFrames;
        private bool liftRide;
        private float liftStood = -1f;

        // How many things are stowed or riding right now, and how many of them this machine hides. For tests.
        public int Stowed => stowed != null ? stowed.Count : 0;
        public int Hidden => covers.Count;

        private void Awake()
        {
            stowed = new NetworkList<Entry>();
            day = GetComponent<DayManager>();
        }

        public override void OnNetworkSpawn()
        {
            seen = day.Stage;
            lookAt = hideAt = 0f;
            lookCount = 0;
            liftFrames = 0;
            liftRide = false;
            liftStood = -1f;
        }

        public override void OnNetworkDespawn()
        {
            foreach (var cover in covers.Values) Show(cover);
            covers.Clear();
            items.Clear();
            ignored.Clear();
        }

        // The crew has left the lobby and has not come back through the train's doors yet.
        private bool LobbyLeft => day.ToCave ? day.Stage >= TrainStage.Leaving : day.Stage >= TrainStage.Closing && day.Stage < TrainStage.Waiting;
        private bool Rolling => day.Stage == TrainStage.Leaving || day.Stage == TrainStage.Loading || day.Stage == TrainStage.Arriving;
        private bool CrewInCave => day.ToCave ? day.Stage >= TrainStage.Loading : day.Stage == TrainStage.Closing || day.Stage == TrainStage.Leaving;

        // Host: this network object is no thing to keep. It is never frozen, hidden or taken along (the monster).
        public void Ignore(NetworkObject thing)
        {
            if (!thing || !IsServer) return;
            ignored.Add(thing);
            if (items.Remove(thing.NetworkObjectId)) Forget(thing.NetworkObjectId);
        }

        // Host, once the train is on its way home: everything that stayed behind in a cave. Nobody carries it.
        public void LeftInCave(List<NetworkObject> into)
        {
            into.Clear();
            foreach (var item in items.Values)
                // Held: somebody put it down in this very frame, inside the train. Follow has not seen that yet.
                if (item.Place == InCave && item.Thing && item.Thing.IsSpawned && !item.Held && !Carried(item)) into.Add(item.Thing);
        }

        // ---------- the host decides ----------

        private void Update()
        {
            if (!IsSpawned) return;
            if (IsServer) Decide();
            // The train and the lift have moved for this frame, and after this the players look for things to pick up. Left
            // where they were a frame ago, the things would lie up to half a metre beside the place they are drawn at.
            if (RideAlong()) Physics.SyncTransforms();
        }

        private void Decide()
        {
            byte here = CrewInCave ? InCave : InLobby;
            var stage = day.Stage;
            // At once when something was spawned: goods put on the rack during a shift must not show up in the cave.
            if (Time.unscaledTime >= lookAt || NetworkManager.SpawnManager.SpawnedObjects.Count != lookCount)
            {
                lookAt = Time.unscaledTime + LookEvery;
                Look(here);
            }
            Follow(here);
            LiftRide(here);
            if (stage == TrainStage.Closing) ClearDoors();
            if (stage != seen)
            {
                // The doors are shut and the train starts to move: what lies in it rides along, the rest stays.
                if (stage == TrainStage.Leaving) Depart();
                // The doors open again: riders are set down in this place, and what waited here is given back.
                // The same when a trip was called off and the crew is still in the lobby.
                else if (stage == TrainStage.Waiting || stage == TrainStage.Away) Arrive(here);
                seen = stage;
            }
            // Something else may have woken a stowed thing (a release timer of its own script). Then it is a loose
            // thing once it is let go.
            foreach (var item in items.Values)
                if (item.Frozen && item.Body && !item.Body.isKinematic)
                {
                    item.WasKinematic = false;
                    item.Body.isKinematic = true;
                }
        }

        // New things belong to the place the crew is in. Things that are gone are forgotten.
        private void Look(byte here)
        {
            var spawned = NetworkManager.SpawnManager.SpawnedObjects;
            lookCount = spawned.Count;
            ignored.RemoveWhere(thing => !thing || !thing.IsSpawned);
            foreach (var pair in spawned)
            {
                var thing = pair.Value;
                if (!thing || ignored.Contains(thing) || thing.IsPlayerObject || thing == NetworkObject || thing.transform.parent) continue;
                if (items.TryGetValue(pair.Key, out var known))
                {
                    if (known.Thing == thing) continue;
                    // The id is the same, the thing is not.
                    Forget(pair.Key);
                }
                items[pair.Key] = new Item
                {
                    Thing = thing, Cargo = thing.GetComponent<ICargo>(), Goods = thing.GetComponent<IGoods>(), Loose = thing.GetComponent<ILoose>(),
                    Rest = thing.GetComponent<IResting>(), Body = thing.GetComponent<Rigidbody>(),
                    Place = here, Day = day.DayNumber,
                    // Ore that is made in the moving train fell out of a backpack: it is pinned like one that was just put down.
                    Held = Rolling && thing.GetComponent<ICargo>() != null
                };
            }
            gone.Clear();
            foreach (var pair in items)
            {
                var item = pair.Value;
                if (!item.Thing || !item.Thing.IsSpawned) gone.Add(pair.Key);
                // A carried thing is wherever its carrier is.
                else if (!item.Frozen && Carried(item) && item.Place != InTrain)
                {
                    item.Place = here;
                    item.Day = day.DayNumber;
                }
            }
            foreach (ulong id in gone)
            {
                items.Remove(id);
                Forget(id);
            }
        }

        private static bool Carried(Item item) =>
            item.Cargo != null && item.Cargo.IsCarried || item.Goods != null && item.Goods.IsCarried || item.Loose != null && item.Loose.IsCarried;

        // Other systems move things too, at any moment of a trip: somebody picks up a bottle that rides in the train,
        // puts a thing down in the moving train, or the rack takes the goods of a player who died in the cave.
        private void Follow(byte here)
        {
            foreach (var pair in items)
            {
                var item = pair.Value;
                if (!item.Thing || !item.Thing.IsSpawned) continue;
                bool held = item.Held, stored = item.Goods != null && item.Goods.IsStored;
                item.Held = Carried(item);
                if (item.Held)
                {
                    if (item.Frozen) LetGo(pair.Key, item);
                    if (item.Place != InTrain) continue;
                    item.Place = here;
                    item.Day = day.DayNumber;
                }
                else if (stored)
                {
                    // It lies still by itself, so there is nothing to wake later.
                    item.WasKinematic = true;
                    bool away = LobbyLeft;
                    if (item.Place == InLobby && item.Frozen == away) continue;
                    if (item.Frozen) LetGo(pair.Key, item);
                    item.Place = InLobby;
                    if (away) Stow(pair.Key, item);
                }
                // Put down, or made in the moving train. Before Depart only the first: it takes the rest as it lies.
                else if (!item.Frozen && Rolling && (held || day.Stage == seen) && !(item.Goods != null && item.Goods.IsUsedUp)) PinDown(pair.Key, item);
            }
        }

        // Put down in the moving train: it stands on the car's floor at once and rides along like the rest.
        private void PinDown(ulong id, Item item)
        {
            var world = GameServices.World;
            var train = Platforms.Get(Platforms.Train);
            var at = item.Thing.transform;
            if (!train || world == null || !world.InTrain(at.position)) return;
            item.Place = InTrain;
            PinTo(train, InTrain, id, item, at.position);
        }

        // It stands on the floor of the train or the platform at or near this point and rides along from now on.
        private void PinTo(Transform floor, byte place, ulong id, Item item, Vector3 point)
        {
            var at = item.Thing.transform;
            at.rotation = Quaternion.Euler(0f, at.eulerAngles.y, 0f);
            at.position = Rest(item, floor, point);
            Freeze(item);
            Hush(item);
            Offer(item, true);
            // Its own script may still be about to drop it.
            item.WasKinematic = false;
            stowed.Add(new Entry
            {
                Id = id, Place = place, Position = floor.InverseTransformPoint(at.position),
                Rotation = Quaternion.Inverse(floor.rotation) * at.rotation
            });
        }

        // Where it comes to lie at or near this point of the train or the lift platform (train is either of them): on free floor, and only when there is none on top of the
        // others. Two things pinned into one another would burst apart at the next stop, out of the doors.
        private static Vector3 Rest(Item item, Transform train, Vector3 at)
        {
            var world = GameServices.World;
            Physics.SyncTransforms();
            var origin = item.Thing.transform.position;
            float under = 0f, wide = .05f;
            foreach (var collider in item.Thing.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled || collider.isTrigger) continue;
                var bounds = collider.bounds;
                under = Mathf.Max(under, origin.y - bounds.min.y);
                wide = Mathf.Max(wide, bounds.extents.x, bounds.extents.z);
            }
            wide = Mathf.Min(wide, WidestRest);
            // The platform comes up to a falling thing: the look down has to start above its floor.
            bool lift = train == Platforms.Get(Platforms.Lift);
            if (lift) at.y = Mathf.Max(at.y, train.position.y + wide + .2f);
            var first = Lower(item, train, at, wide, under, out bool free);
            for (int ring = 1; ring <= Rings && !free; ring++)
                for (int i = 0; i < ring * 6; i++)
                {
                    var spot = at + Quaternion.Euler(0f, i * 60f / ring, 0f) * train.forward * (wide * 2.1f * ring);
                    // Not in a wall or behind one.
                    if (!(lift ? world.OnLift(spot) : world.InTrain(spot)) || Touches(item, train, spot, wide, true) || Behind(train, at, spot)) continue;
                    var place = Lower(item, train, spot, wide, under, out bool empty);
                    if (empty) return place;
                }
            return first;
        }

        // Straight down from there. free = it touches no other thing.
        private static Vector3 Lower(Item item, Transform train, Vector3 at, float wide, float under, out bool free)
        {
            var from = at + Vector3.up * .1f;
            // A heap can be higher than the hand that lets go.
            for (float top = train.position.y + 3.5f; from.y < top && Touches(item, train, from, wide, false);) from.y += .1f;
            float floor = float.NegativeInfinity;
            foreach (var hit in Physics.SphereCastAll(from, wide, Vector3.down, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit.distance > 0f && (hit.transform.IsChildOf(train) || OtherThing(item, hit.collider)))
                    floor = Mathf.Max(floor, from.y - hit.distance - wide);
            if (float.IsNegativeInfinity(floor))
            {
                free = false;
                return at;
            }
            free = !Touches(item, train, new Vector3(at.x, floor + wide, at.z), wide, false);
            at.y = floor + under + .005f;
            return at;
        }

        // walls: does a ball there touch the train itself, otherwise: does it touch another thing.
        private static bool Touches(Item item, Transform train, Vector3 at, float radius, bool walls)
        {
            foreach (var collider in Physics.OverlapSphere(at, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (walls ? collider.transform.IsChildOf(train) : OtherThing(item, collider)) return true;
            return false;
        }

        private static bool Behind(Transform train, Vector3 from, Vector3 to)
        {
            foreach (var hit in Physics.RaycastAll(from, to - from, Vector3.Distance(from, to), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit.transform.IsChildOf(train)) return true;
            return false;
        }

        private static bool OtherThing(Item item, Collider collider)
        {
            var thing = collider.GetComponentInParent<NetworkObject>();
            return thing && thing != item.Thing && !thing.IsPlayerObject;
        }

        // The doors close: what lies on a door step would be pushed out by the leaves, so it goes into the car.
        private void ClearDoors()
        {
            var world = GameServices.World;
            var train = Platforms.Get(Platforms.Train);
            if (!train || world == null) return;
            foreach (var item in items.Values)
            {
                if (!item.Thing || !item.Thing.IsSpawned || item.Frozen || Carried(item) || item.Goods != null && item.Goods.IsStored ||
                    !world.InTrainDoor(item.Thing.transform.position, out var inside)) continue;
                var at = Rest(item, train, inside);
                item.Thing.transform.position = at;
                if (!item.Body) continue;
                item.Body.position = at;
                if (item.Body.isKinematic) continue;
                item.Body.linearVelocity = item.Body.angularVelocity = Vector3.zero;
                item.Body.WakeUp();
            }
        }

        // Its new holder decides about the body from now on.
        private void LetGo(ulong id, Item item)
        {
            item.Frozen = item.Lifted = false;
            Speak(item);
            Forget(id);
        }

        private void Stow(ulong id, Item item)
        {
            Freeze(item);
            stowed.Add(new Entry { Id = id, Place = item.Place, Day = item.Day, Position = item.Thing.transform.position, Rotation = item.Thing.transform.rotation });
        }

        // The lift platform starts to move: what lies on it is frozen and rides along, pinned to every machine's own
        // platform. The platform stands again: those things are let go where they are.
        private void LiftRide(byte here)
        {
            var world = GameServices.World;
            var deck = Platforms.Get(Platforms.Lift);
            // The platform only runs on a machine that shows the lobby.
            bool moving = here == InLobby && deck && world != null && world.Ready && !world.CaveReady &&
                          Mathf.Abs(world.LiftLevel - day.Goal) > LiftAtRest;
            // A single frame is no ride: the platform of a lobby that was just put back has not been set to its level yet.
            liftFrames = moving ? liftFrames + 1 : 0;
            if (moving) liftStood = -1f;
            if (liftFrames >= 2 && !liftRide)
            {
                liftRide = true;
                foreach (var pair in items)
                {
                    var item = pair.Value;
                    if (!item.Thing || !item.Thing.IsSpawned || item.Frozen || Carried(item) || item.Place != InLobby) continue;
                    var at = item.Thing.transform;
                    // What is still in the air is put down below, with the things that come later.
                    if (!world.OnLift(at.position) || Moves(item)) continue;
                    Freeze(item);
                    Hush(item);
                    Offer(item, true);
                    item.Lifted = true;
                    stowed.Add(new Entry
                    {
                        Id = pair.Key, Place = OnLift, Position = deck.InverseTransformPoint(at.position),
                        Rotation = Quaternion.Inverse(deck.rotation) * at.rotation
                    });
                }
            }
            else if (!moving && liftRide)
            {
                // The other machines play the same ride a moment behind the host. Their platforms are still on the
                // last centimetres, so the things stay pinned a little longer.
                if (liftStood < 0f) liftStood = Time.unscaledTime;
                if (Time.unscaledTime - liftStood < LiftHold) return;
                liftRide = false;
                liftStood = -1f;
                foreach (var pair in items)
                {
                    var item = pair.Value;
                    if (!item.Lifted) continue;
                    item.Lifted = false;
                    Forget(pair.Key);
                    Thaw(item);
                }
            }
            if (here != InLobby || !deck || world == null || !world.Ready || world.CaveReady) return;
            foreach (var pair in items)
            {
                var item = pair.Value;
                if (!item.Thing || !item.Thing.IsSpawned || item.Frozen || item.Place != InLobby || Carried(item) ||
                    item.Goods != null && (item.Goods.IsStored || item.Goods.IsUsedUp)) continue;
                var point = item.Thing.transform.position;
                bool under = world.UnderLift(point);
                if (under)
                {
                    var back = Vector3.ClampMagnitude(new Vector3(point.x - deck.position.x, 0f, point.z - deck.position.z), BackOnLift);
                    point = deck.position + back + Vector3.up;
                }
                if (liftRide)
                {
                    // Let go or thrown during the ride. Left to physics it would jump on the platform that moves away
                    // under it, lose value at every bounce and end up beside it.
                    var flat = new Vector2(point.x - deck.position.x, point.z - deck.position.z);
                    if (!under && (!world.OnLift(point) || flat.sqrMagnitude > LiftRim * LiftRim)) continue;
                    PinTo(deck, OnLift, pair.Key, item, point);
                    item.Lifted = true;
                }
                else if (under) PutAt(item, Rest(item, deck, point));
            }
        }

        private static bool Moves(Item item) =>
            item.Body && !item.Body.isKinematic && item.Body.linearVelocity.sqrMagnitude > Settled * Settled;

        // Far from where it was, so the other machines must not see it glide there.
        private static void PutAt(Item item, Vector3 at)
        {
            var thing = item.Thing.transform;
            if (item.Thing.TryGetComponent<NetworkTransform>(out var net)) net.Teleport(at, thing.rotation, thing.localScale);
            thing.position = at;
            if (!item.Body) return;
            item.Body.position = at;
            if (item.Body.isKinematic) return;
            item.Body.linearVelocity = item.Body.angularVelocity = Vector3.zero;
            item.Body.WakeUp();
        }

        private void Depart()
        {
            var world = GameServices.World;
            var train = Platforms.Get(Platforms.Train);
            foreach (var pair in items)
            {
                var item = pair.Value;
                if (!item.Thing || !item.Thing.IsSpawned || Carried(item)) continue;
                var at = item.Thing.transform;
                // Caught on the moving lift: it stays in the lobby like everything else there, where it is now.
                if (item.Lifted)
                {
                    item.Lifted = false;
                    Offer(item, false);
                    Speak(item);
                    Forget(pair.Key);
                    stowed.Add(new Entry { Id = pair.Key, Place = item.Place, Day = item.Day, Position = at.position, Rotation = at.rotation });
                    continue;
                }
                if (item.Frozen) continue;
                bool rides = train && world != null && world.InTrain(at.position);
                // Still falling or rolling: it must not hang in the air for the whole ride.
                if (rides && item.Rest != null && Moves(item))
                {
                    item.Place = InTrain;
                    PinTo(train, InTrain, pair.Key, item, at.position);
                }
                else if (rides)
                {
                    Freeze(item);
                    Hush(item);
                    Offer(item, true);
                    item.Place = InTrain;
                    stowed.Add(new Entry
                    {
                        Id = pair.Key, Place = InTrain, Position = train.InverseTransformPoint(at.position),
                        Rotation = Quaternion.Inverse(train.rotation) * at.rotation
                    });
                }
                else Stow(pair.Key, item);
            }
        }

        private void Arrive(byte here)
        {
            foreach (var pair in items)
            {
                var item = pair.Value;
                if (!item.Frozen) continue;
                if (item.Place == InTrain)
                {
                    item.Place = here;
                    item.Day = day.DayNumber;
                }
                // A cave is a new one every day: what was left in an old one never comes back.
                if (item.Place != here || here == InCave && item.Day != day.DayNumber) continue;
                Forget(pair.Key);
                Thaw(item);
            }
        }

        private static void Freeze(Item item)
        {
            item.Frozen = true;
            // A glass gets its body only when it is put down for the first time.
            if (!item.Body) item.Body = item.Thing.GetComponent<Rigidbody>();
            if (!item.Body) return;
            item.WasKinematic = item.Body.isKinematic;
            if (!item.WasKinematic) item.Body.linearVelocity = item.Body.angularVelocity = Vector3.zero;
            item.Body.isKinematic = true;
        }

        // What is pinned to the floor lies still, so it can be picked up although physics does not hold it.
        private static void Offer(Item item, bool on)
        {
            if (item.Rest != null) item.Rest.Resting = on;
        }

        // What rides along moves with the train or the platform, and every machine pins it to its own copy. Its
        // NetworkTransform would still send a new position 30 times a second, for each of maybe a hundred ores and to
        // every player, and nobody uses them. So it sends nothing until it is let go.
        private static void Hush(Item item)
        {
            if (item.Silent || !item.Thing.TryGetComponent<NetworkTransform>(out var net) || !net.CanCommitToTransform) return;
            item.Silent = net;
            item.MoveStep = net.PositionThreshold;
            item.TurnStep = net.RotAngleThreshold;
            net.PositionThreshold = net.RotAngleThreshold = float.MaxValue;
        }

        // Call it before the entry goes from the list: the others get the place first and unpin the thing after that.
        private static void Speak(Item item)
        {
            var net = item.Silent;
            item.Silent = null;
            if (!net) return;
            net.PositionThreshold = item.MoveStep;
            net.RotAngleThreshold = item.TurnStep;
            if (!net.IsSpawned || !net.CanCommitToTransform) return;
            var thing = net.transform;
            net.Teleport(thing.position, thing.rotation, thing.localScale);
        }

        private static void Thaw(Item item)
        {
            item.Frozen = false;
            Offer(item, false);
            Speak(item);
            if (!item.Body) return;
            item.Body.isKinematic = item.WasKinematic;
            if (item.WasKinematic) return;
            item.Body.maxDepenetrationVelocity = SlowApart;
            item.Body.linearVelocity = item.Body.angularVelocity = Vector3.zero;
            item.Body.WakeUp();
        }

        private void Forget(ulong id)
        {
            for (int i = stowed.Count - 1; i >= 0; i--)
                if (stowed[i].Id == id) stowed.RemoveAt(i);
        }

        // ---------- every machine shows it ----------

        // Puts everything that rides along on this machine's own copy of its floor. False when there is nothing like that.
        private bool RideAlong()
        {
            if (stowed == null || stowed.Count == 0) return false;
            var world = GameServices.World;
            bool cave = world != null && world.CaveReady, any = false;
            var train = Platforms.Get(Platforms.Train);
            var deck = Platforms.Get(Platforms.Lift);
            var spawned = NetworkManager.SpawnManager.SpawnedObjects;
            for (int i = 0; i < stowed.Count; i++)
            {
                var entry = stowed[i];
                var floor = entry.Place == InTrain ? train : entry.Place == OnLift && !cave ? deck : null;
                if (!floor || !spawned.TryGetValue(entry.Id, out var thing) || !thing) continue;
                thing.transform.SetPositionAndRotation(floor.TransformPoint(entry.Position), floor.rotation * entry.Rotation);
                any = true;
            }
            return any;
        }

        // After NetworkTransform has placed everything for this frame.
        private void LateUpdate()
        {
            if (!IsSpawned || stowed == null) return;
            // Once more after everybody's Update: a thing that changed hands in this frame is not pinned any more.
            if (IsServer) Follow(CrewInCave ? InCave : InLobby);
            bool again = Time.unscaledTime >= hideAt;
            if (again) hideAt = Time.unscaledTime + HideEvery;
            var world = GameServices.World;
            bool cave = world != null && world.CaveReady;
            var spawned = NetworkManager.SpawnManager.SpawnedObjects;
            RideAlong();

            gone.Clear();
            foreach (ulong id in covers.Keys) gone.Add(id);
            for (int i = 0; i < stowed.Count; i++)
            {
                var entry = stowed[i];
                if (!spawned.TryGetValue(entry.Id, out var thing) || !thing) continue;
                if (entry.Place == InTrain) continue;
                bool shown = entry.Place == InLobby || entry.Place == OnLift ? !cave : cave && entry.Day == day.DayNumber;
                if (shown) continue;
                gone.Remove(entry.Id);
                bool hidden = covers.TryGetValue(entry.Id, out var cover);
                if (!hidden) covers[entry.Id] = cover = new Cover();
                // A hidden thing goes on living: the shop fills its shelf, its cashier speaks.
                if (!hidden || again) Hide(thing, cover);
            }
            // What is no longer on the list, or lies in the place this machine shows again, is uncovered.
            foreach (ulong id in gone)
            {
                Show(covers[id]);
                covers.Remove(id);
            }
        }

        // Shared lists, so looking again does not make garbage.
        private static readonly List<Renderer> renderers = new();
        private static readonly List<Collider> colliders = new();
        private static readonly List<Light> lights = new();

        private static void Hide(NetworkObject thing, Cover cover)
        {
            thing.GetComponentsInChildren(false, renderers);
            foreach (var renderer in renderers)
                if (renderer.enabled) { renderer.enabled = false; if (!cover.Renderers.Contains(renderer)) cover.Renderers.Add(renderer); }
            thing.GetComponentsInChildren(false, colliders);
            foreach (var collider in colliders)
                if (collider.enabled) { collider.enabled = false; if (!cover.Colliders.Contains(collider)) cover.Colliders.Add(collider); }
            thing.GetComponentsInChildren(false, lights);
            foreach (var light in lights)
                if (light.enabled) { light.enabled = false; if (!cover.Lights.Contains(light)) cover.Lights.Add(light); }
        }

        private static void Show(Cover cover)
        {
            foreach (var renderer in cover.Renderers) if (renderer) renderer.enabled = true;
            foreach (var collider in cover.Colliders) if (collider) collider.enabled = true;
            foreach (var light in cover.Lights) if (light) light.enabled = true;
        }
    }
}
