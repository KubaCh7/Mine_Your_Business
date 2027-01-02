using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Everything that lives in a cave comes in every shift: the host shuffles the pool of the cave (MonsterPool), monsters
    // and whole colonies (ICaveColony), and lets them in one after the other. The shift starts without them: the first
    // comes when the calm part is over (CaveMonsterSettings.arriveAt), the last one at lastAt, the others in between, each
    // a little sooner or later than that (spread). So the order, the times and the places differ from trip to trip.
    // A monster is put far from the train and from everybody alive, out of their sight. A colony finds its own places
    // and opens them one after the other (colonyStep).
    // All are taken out when the doors have closed for the way home, when a trip is called off and when the game
    // ends. They never ride to the lobby.
    //
    // Core knows the monster only as a network prefab; what it does is its own business (Monsters). The prefabs and
    // the numbers come from the DayManager prefab, wired by Mine Your Business > Build Main scene.
    // Sits on the DayManager prefab. On the host's command line, for tests: "-nomonster" leaves the caves empty,
    // "-encounter vesper|spiders|briars|petrified|random" lets in only that one ("random": all of them, as in the
    // game), "-second <the same names>" adds one that follows it. The runs of NetSmoke get Vesper alone unless they ask
    // for something else.
    [RequireComponent(typeof(DayManager))]
    public sealed class CaveMonster : NetworkBehaviour
    {
        private const string OffArgument = "-nomonster", EncounterArgument = "-encounter", SecondArgument = "-second";
        private const int Layers = Physics.DefaultRaycastLayers;
        private const int CaveTypes = 3;
        private const float EyeHeight = 1.6f;        // metres above the feet of a player or the floor of the train
        private const float Patience = 20f;          // seconds it waits for a place out of sight
        private static readonly float[] AheadMetres = { 7f, 6f, 5f, 8f, 9f, 4f }, AheadTurns = { 0f, 12f, -12f, 25f, -25f, 40f, -40f };
        private const int Ways = 8;                  // directions tried for the way it faces

        public enum Encounter { Random, Vesper, Spiders, Briars, Petrified }

        // What waits in the caves, Random: everything that lives there. Read when a shift starts, host only. Tests may set it.
        public static Encounter Wanted { get; set; }
        // What follows the one that Wanted names, half way through the shift. Null: nothing.
        public static Encounter? WantedSecond { get; set; }

        // Where Vesper was put in this shift. Host only, a colony has no such place.
        public struct Place
        {
            public Vector3 Position;      // the middle of its body
            public Quaternion Rotation;
            public int Room;              // number of the cave room (CaveSpot.Room)
            public float Walk;            // metres of walking from the train stop
            public float Straight;        // metres in a straight line to the nearest player or the train
            public bool Hidden;           // no straight line of sight from the train or from a player
        }

        [SerializeField] private NetworkObject prefab;     // the monster (Vesper), also what comes when a pool is empty
        [SerializeField] private MonsterPool pool;
        [SerializeField] private CaveMonsterSettings settings;

        private DayManager day;
        private int lastRoom = -1;
        private NetworkObject lastOpener;     // what came first in the last shift
        private bool off;

        // One thing that comes in a shift.
        private sealed class Visit
        {
            public NetworkObject drawn;    // the prefab this shift gets
            public NetworkObject monster;  // it, once it is there
            public Coroutine moving;
            public bool due;               // the shift still waits for it
            public float at;               // share of the shift that passes before it comes
            public float retry, patience;
            public bool told;              // the log knows that there is no place for it
        }

        private readonly List<Visit> visits = new();   // of this shift, in the order they come
        private readonly List<Vector3> eyes = new();
        private readonly RaycastHit[] hits = new RaycastHit[16];

        public NetworkObject Prefab => prefab;
        // The first and the second one of this shift, null while they are not there.
        public NetworkObject Current => Arrived(0);
        public NetworkObject Follower => Arrived(1);
        // How many come in this shift, and the one that comes as number i.
        public int Expected => visits.Count;
        public NetworkObject Arrived(int i) => i < visits.Count ? visits[i].monster : null;
        // Every prefab a cave can hold. Host and clients register the same ones.
        public IEnumerable<NetworkObject> Prefabs
        {
            get
            {
                if (prefab) yield return prefab;
                if (!pool) yield break;
                for (int type = 0; type < CaveTypes; type++)
                    foreach (var entry in pool.PrefabsFor(type))
                        if (entry.TryGetComponent<NetworkObject>(out var network)) yield return network;
            }
        }
        public Place Lair { get; private set; }
        // For tests: everything but WantedSecond is there, every colony complete, from the first second of the shift. Set on the host before the shift starts.
        public bool AtOnce { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            string[] args = Environment.GetCommandLineArgs();
            Wanted = Array.IndexOf(args, "-netsmoke") >= 0 && Array.IndexOf(args, "manual") < 0 ? Encounter.Vesper : Encounter.Random;
            Wanted = Named(args, EncounterArgument) ?? Wanted;
            WantedSecond = Named(args, SecondArgument);
        }

        private static Encounter? Named(string[] args, string argument)
        {
            int at = Array.IndexOf(args, argument);
            if (at < 0) return null;
            if (at + 1 < args.Length && Enum.TryParse(args[at + 1], true, out Encounter wanted) && Enum.IsDefined(typeof(Encounter), wanted)) return wanted;
            Debug.LogWarning("CaveMonster: " + argument + " takes vesper, spiders, briars, petrified or random");
            return null;
        }

        private void Awake() => day = GetComponent<DayManager>();

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            off = Array.IndexOf(Environment.GetCommandLineArgs(), OffArgument) >= 0;
            if (off) Debug.Log("CaveMonster: switched off from the command line");
            lastRoom = -1;
            lastOpener = null;
            GameEvents.DayStarted += OnDayStarted;
        }

        public override void OnNetworkDespawn()
        {
            GameEvents.DayStarted -= OnDayStarted;
            Clear();
        }

        private void OnDayStarted(DayInfo info)
        {
            Clear();
            visits.Clear();
            if (off || !settings) return;
            if (Wanted == Encounter.Random) Shuffle();
            else visits.Add(new Visit { drawn = Draw(Wanted) });
            float from = settings.arriveAt, to = Mathf.Max(from, settings.lastAt);
            for (int i = 0; i < visits.Count; i++)
            {
                float at = i == 0 ? from : Mathf.Lerp(from, to, i / (visits.Count - 1f)) + UnityEngine.Random.Range(-settings.spread, settings.spread);
                Expect(visits[i], AtOnce ? 0f : Mathf.Clamp(at, from, .9f));
            }
            if (WantedSecond is Encounter named && named != Encounter.Random && Draw(named) is var second && !visits.Exists(v => v.drawn == second))
            {
                visits.Add(new Visit { drawn = second });
                Expect(visits[^1], .5f);
            }
            foreach (var visit in visits)
                if (visit.at <= 0f && Put(visit, true)) visit.due = false;
        }

        // Everything in the pool of this cave, in a new order. What opened the last shift does not open this one.
        private void Shuffle()
        {
            if (pool)
                foreach (var entry in pool.PrefabsFor(day.CaveType))
                    if (entry.TryGetComponent<NetworkObject>(out var network)) visits.Insert(UnityEngine.Random.Range(0, visits.Count + 1), new Visit { drawn = network });
            if (visits.Count == 0) visits.Add(new Visit { drawn = prefab });
            if (visits.Count > 1 && visits[0].drawn == lastOpener)
            {
                int other = UnityEngine.Random.Range(1, visits.Count);
                (visits[0], visits[other]) = (visits[other], visits[0]);
            }
            lastOpener = visits[0].drawn;
        }

        private static void Expect(Visit visit, float at)
        {
            visit.due = true;
            visit.at = at;
            visit.retry = 0f;
            visit.patience = Patience;
        }

        // The calm part is a share of the shift, so a short test shift has a short calm part.
        private void Await(Visit visit)
        {
            float shift = day.ShiftSeconds;
            if (shift <= 0f || day.SecondsLeft > shift * (1f - visit.at)) return;
            visit.patience -= Time.deltaTime;
            visit.retry -= Time.deltaTime;
            if (visit.retry > 0f) return;
            // People walk about: when somebody can see every good place, it waits a little for one out of sight. And when
            // the whole crew is in the way, it comes as soon as they have moved on.
            bool seen = visit.patience <= 0f;
            visit.retry = seen ? 10f : 2f;
            if (Put(visit, seen)) visit.due = false;
        }

        private static bool Idle(Visit visit) => !visit.monster && !visit.due && visit.moving == null;

        private void Update()
        {
            if (!IsSpawned || !IsServer || visits.TrueForAll(Idle)) return;
            // It stays while the shift runs and while the doors close: who is still outside can still be caught.
            bool wanted = day.ToCave ? day.Stage == TrainStage.Waiting && day.Phase == DayPhase.Expedition
                                     : day.Stage == TrainStage.Closing;
            if (!wanted) Clear();
            else if (day.ToCave)     // nobody new comes while the doors close for the way home
                foreach (var visit in visits)
                    if (visit.due) Await(visit);
        }

        // For the team menu, host only. Off: what is in the cave goes and nothing comes in later shifts.
        internal void ServerSwitch(bool on)
        {
            off = !on;
            if (!on) Clear();
        }

        // For the team menu, host only: that one comes now. When it is there already, it starts again from a new place.
        // False when this cave has no such monster or no place for it.
        internal bool ServerSummon(Encounter wanted)
        {
            if (!pool || !Lives(wanted)) return false;
            var drawn = Draw(wanted);
            var visit = visits.Find(v => v.drawn == drawn);
            if (visit == null) visits.Add(visit = new Visit { drawn = drawn });
            visit.due = false;
            return Put(visit, true);
        }

        // For the admin page, host only: that one comes now, in front of this player. What is already there goes only when
        // the new one has found room.
        internal bool ServerSummonBefore(Encounter wanted, IPlayer player, out string line)
        {
            line = "IT DOES NOT LIVE IN THIS CAVE";
            if (!pool || !settings || !Lives(wanted)) return false;
            line = "THE CAVE IS NOT READY YET";
            var world = GameServices.World;
            if (world == null || !world.CaveReady || TryGetComponent<CaveOres>(out var ores) && ores.Placing) return false;
            line = "NO ROOM FOR IT HERE. TAKE A FEW STEPS AND TRY AGAIN";
            Physics.SyncTransforms();
            var ahead = Ahead(world, player.Body);
            var drawn = Draw(wanted);
            NetworkObject made = null;
            if (drawn.TryGetComponent<ICaveColony>(out _))
            {
                if (ahead.Count == 0) return false;
                made = Instantiate(drawn);
                if (!made.GetComponent<ICaveColony>().ServerEnter(world, settings.colonyStep * day.ShiftSeconds, ahead))
                {
                    Destroy(made.gameObject);
                    return false;
                }
            }
            else
            {
                foreach (var floor in ahead)
                {
                    if (!Fits(floor)) continue;
                    var place = new Place
                    {
                        Position = floor + Vector3.up * settings.floorClearance, Room = lastRoom,
                        Rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(player.Body.position - floor, Vector3.up)),
                        Straight = Vector3.Distance(player.Body.position, floor)
                    };
                    Lair = place;
                    made = Instantiate(drawn, place.Position, place.Rotation);
                    break;
                }
                if (!made) return false;
            }
            var visit = visits.Find(v => v.drawn == drawn);
            if (visit == null) visits.Add(visit = new Visit { drawn = drawn });
            visit.due = false;
            Remove(visit);
            visit.monster = made;
            made.Spawn();
            if (TryGetComponent<CargoKeeper>(out var keeper)) keeper.Ignore(made);
            Debug.Log("CaveMonster: " + wanted + " was put in front of player " + player.ClientId);
            line = "IT IS IN FRONT OF YOU";
            return true;
        }

        // Floor in front of somebody, in their sight and outside the train. The best first: about 7 m away, straight ahead.
        private List<Vector3> Ahead(IWorldService world, Transform body)
        {
            var found = new List<Vector3>();
            var eye = body.position + Vector3.up * EyeHeight;
            var forward = Vector3.ProjectOnPlane(body.forward, Vector3.up).normalized;
            foreach (float away in AheadMetres)
                foreach (float turn in AheadTurns)
                    for (int up = 0; up < 2; up++)     // straight, then up a slope
                    {
                        var point = eye + Quaternion.AngleAxis(turn, Vector3.up) * forward * away + Vector3.up * (up * away * .35f);
                        if (Blocked(eye, point) || !Physics.Raycast(point, Vector3.down, out var floor, EyeHeight + 3.5f, Layers, QueryTriggerInteraction.Ignore) ||
                            floor.normal.y < .7f || floor.rigidbody || floor.collider is CharacterController ||
                            world.InTrain(floor.point) || floor.point.y < world.WaterAt(floor.point) + .05f) continue;
                        found.Add(floor.point);
                        break;
                    }
            return found;
        }

        // For the admin page, host only: that one goes and does not come back in this shift by itself. Random: all of them,
        // also those that have not come yet. False when there was nothing to take away.
        internal bool ServerDismiss(Encounter wanted)
        {
            if (wanted != Encounter.Random && !Lives(wanted)) return false;
            bool any = false;
            foreach (var visit in visits)
            {
                if (wanted != Encounter.Random && visit.drawn != Draw(wanted)) continue;
                any |= visit.monster || visit.moving != null || wanted == Encounter.Random && visit.due;
                if (wanted != Encounter.Random && !visit.monster && visit.moving == null) continue;
                visit.due = false;
                Remove(visit);
            }
            return any;
        }

        private bool Lives(Encounter wanted)
        {
            if (wanted == Encounter.Vesper) return true;
            foreach (var entry in pool.PrefabsFor(day.CaveType))
                if (entry.TryGetComponent<ICaveColony>(out var colony) && colony.Encounter == wanted.ToString()) return true;
            return false;
        }

        private void Clear()
        {
            foreach (var visit in visits)
            {
                visit.due = false;
                Remove(visit);
            }
        }

        // True when the monster stands in the cave. seen = a place in somebody's sight will do.
        private bool Put(Visit visit, bool seen)
        {
            Remove(visit);
            var world = GameServices.World;
            if (!prefab || !settings || world == null || !world.CaveReady) return false;
            if (visit.drawn.TryGetComponent<ICaveColony>(out _))
            {
                visit.moving = StartCoroutine(MoveIn(visit));
                return true;
            }
            if (!ChoosePlace(world, seen, out var place))
            {
                if (seen && !visit.told) Debug.LogWarning("CaveMonster: day " + day.DayNumber + ", this cave has no place for a monster that is far enough from the crew. It waits for one.");
                visit.told |= seen;
                return false;
            }
            Lair = place;
            lastRoom = place.Room;
            var monster = visit.monster = Instantiate(visit.drawn, place.Position, place.Rotation);
            monster.Spawn();
            // It is no cargo: nothing may freeze it, hide it or carry it to the lobby in the train.
            if (TryGetComponent<CargoKeeper>(out var keeper)) keeper.Ignore(monster);
            Debug.Log("CaveMonster: day " + day.DayNumber + ", room " + place.Room + ", " + place.Walk.ToString("0") + " m of walking and " +
                      place.Straight.ToString("0") + " m in a straight line from the crew, " + (place.Hidden ? "out of sight" : "in sight") + ", " +
                      day.SecondsLeft.ToString("0") + " s before the train leaves");
            return true;
        }

        // The entry of this cave's pool with that name.
        private NetworkObject Draw(Encounter wanted)
        {
            if (wanted == Encounter.Vesper || !pool) return prefab;
            foreach (var entry in pool.PrefabsFor(day.CaveType))
                if (entry.TryGetComponent<ICaveColony>(out var colony) && colony.Encounter == wanted.ToString()) return entry.GetComponent<NetworkObject>();
            Debug.LogWarning("CaveMonster: the pool of cave type " + day.CaveType + " holds no " + wanted);
            return prefab;
        }

        // The ores are stood up over several frames, after DayStarted. The colony waits for the last one.
        private IEnumerator MoveIn(Visit visit)
        {
            var ores = GetComponent<CaveOres>();
            do yield return null;
            while (ores && ores.Placing);
            Physics.SyncTransforms();
            visit.moving = null;
            var made = Instantiate(visit.drawn);
            if (!made.GetComponent<ICaveColony>().ServerEnter(GameServices.World, AtOnce ? 0f : settings.colonyStep * day.ShiftSeconds))
            {
                Destroy(made.gameObject);
                Debug.LogWarning("CaveMonster: day " + day.DayNumber + ", there is no cave for a colony.");
                yield break;
            }
            var monster = visit.monster = made;
            monster.Spawn();
            if (TryGetComponent<CargoKeeper>(out var keeper)) keeper.Ignore(monster);
            string line = "CaveMonster: day " + day.DayNumber + ", a colony with " + monster.GetComponent<ICaveColony>().Count + " places so far (" + monster.GetComponent<ICaveColony>().Encounter + "), " + day.SecondsLeft.ToString("0") + " s before the train leaves";
            if (monster.GetComponent<ICaveColony>().Count > 0 || monster.GetComponent<ICaveColony>().Encounter != nameof(Encounter.Spiders)) Debug.Log(line);
            else Debug.LogWarning(line);
        }

        private void Remove(Visit visit)
        {
            if (visit.moving != null) StopCoroutine(visit.moving);
            visit.moving = null;
            var monster = visit.monster;
            visit.monster = null;
            if (!monster) return;
            var manager = NetworkManager;
            if (monster.IsSpawned && manager && manager.IsListening && !manager.ShutdownInProgress) monster.Despawn();
            else Destroy(monster.gameObject);
        }

        // ---------- where it starts ----------

        // The place the monster comes from. The whole choice is behind this one method, so another chooser
        // can take its place. The rules, in the order they give way when a cave is small: far enough to walk
        // (the band of the settings), far enough in a straight line, then half that straight line. Among the places
        // that pass, a room other than yesterday's counts most, then a place nobody can see. Without "seen" only places nobody can see pass.
        private bool ChoosePlace(IWorldService world, bool seen, out Place place)
        {
            place = default;
            var spots = world.CaveSpots;
            Watchers();
            for (int attempt = 0; attempt < 3; attempt++)
            {
                float nearest = attempt == 0 ? settings.nearestWalk : 0f;
                float farthest = attempt == 0 ? settings.farthestWalk : float.MaxValue;
                float straight = attempt < 2 ? settings.straightDistance : settings.straightDistance * .5f;
                float best = -1f;
                for (int i = 0; i < spots.Count; i++)
                {
                    var spot = spots[i];
                    if (spot.Distance < nearest || spot.Distance > farthest) continue;
                    var middle = spot.Position + spot.Normal * settings.floorClearance;
                    float apart = Apart(middle);
                    if (apart < straight || !Fits(spot.Position) || !Facing(spots, spot, middle, out var forward)) continue;
                    bool hidden = Hidden(middle);
                    if (!hidden && !seen) continue;
                    float score = UnityEngine.Random.value + (spot.Room != lastRoom ? 8f : 0f) + (hidden ? 2f : 0f);
                    if (score <= best) continue;
                    best = score;
                    place = new Place
                    {
                        Position = middle, Rotation = Quaternion.LookRotation(forward), Room = spot.Room,
                        Walk = spot.Distance, Straight = apart, Hidden = hidden
                    };
                }
                if (best >= 0f) return true;
            }
            return false;
        }

        // The points it has to keep away from and hide from: the train and everybody alive.
        private void Watchers()
        {
            eyes.Clear();
            var train = Platforms.Get(Platforms.Train);
            if (train) eyes.Add(train.position + Vector3.up * EyeHeight);
            foreach (var player in PlayerRegistry.All)
                if (player.IsAlive && player.Body) eyes.Add(player.Body.position + Vector3.up * EyeHeight);
        }

        private float Apart(Vector3 point)
        {
            float nearest = float.MaxValue;
            foreach (var eye in eyes) nearest = Mathf.Min(nearest, Vector3.Distance(eye, point));
            return nearest;
        }

        private bool Hidden(Vector3 point)
        {
            foreach (var eye in eyes)
                if (!Blocked(eye, point)) return false;
            return true;
        }

        // Is there rock or something built on the straight line. The train, players and loose things do not count.
        private bool Blocked(Vector3 from, Vector3 to)
        {
            var delta = to - from;
            float length = delta.magnitude;
            if (length < .01f) return false;
            int count = Physics.RaycastNonAlloc(from, delta / length, hits, length, Layers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = hits[i].collider;
                if (collider is CharacterController || collider.attachedRigidbody) continue;
                return true;
            }
            return count >= hits.Length;
        }

        // Free space for its body above the floor of a spot.
        private bool Fits(Vector3 floor)
        {
            float radius = settings.bodyRadius, low = radius + .13f, high = Mathf.Max(low + .01f, settings.bodyHeight - radius);
            return !Physics.CheckCapsule(floor + Vector3.up * low, floor + Vector3.up * high, radius, Layers, QueryTriggerInteraction.Ignore);
        }

        // The way it faces: towards the middle of its room when the way there is free, else the first free way round.
        // A way is free when nothing stands in it and there is floor at its end.
        private bool Facing(IReadOnlyList<CaveSpot> spots, CaveSpot spot, Vector3 middle, out Vector3 forward)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            for (int i = 0; i < spots.Count; i++)
                if (spots[i].Room == spot.Room)
                {
                    sum += spots[i].Position;
                    count++;
                }
            var first = Vector3.ProjectOnPlane(sum / Mathf.Max(1, count) - spot.Position, Vector3.up);
            if (first.sqrMagnitude < .04f) first = Vector3.forward;
            first.Normalize();
            float ahead = settings.clearAhead;
            for (int i = 0; i < Ways; i++)
            {
                // 0, +45, -45, +90, -90 ... degrees away from the first choice
                float turn = (i + 1) / 2 * (360f / Ways) * (i % 2 == 0 ? -1f : 1f);
                forward = Quaternion.AngleAxis(turn, Vector3.up) * first;
                if (Physics.SphereCast(middle + Vector3.up * .35f, .4f, forward, out _, ahead, Layers, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.Raycast(middle + forward * ahead + Vector3.up, Vector3.down, out var floor, 2.2f + settings.floorClearance, Layers,
                        QueryTriggerInteraction.Ignore) && floor.normal.y > .7f && !floor.rigidbody) return true;
            }
            forward = first;
            return false;
        }
    }
}
