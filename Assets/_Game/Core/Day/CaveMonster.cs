using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // One encounter for every shift: the host draws one entry from the pool of the cave (MonsterPool), a monster or a
    // whole colony (ICaveColony). The shift starts without it: it comes when the calm part is over
    // (CaveMonsterSettings.arriveAt). A monster is put far from the train and from everybody alive, out of their
    // sight. A colony finds its own places and opens them one after the other (colonyStep).
    // In some caves a second, different one follows later in the shift (CaveMonsterSettings.secondAt).
    // Either is taken out when the doors have closed for the way home, when a trip is called off and when the game
    // ends. It never rides to the lobby.
    //
    // Core knows the monster only as a network prefab; what it does is its own business (Monsters). The prefabs and
    // the numbers come from the DayManager prefab, wired by Mine Your Business > Build Main scene.
    // Sits on the DayManager prefab. On the host's command line, for tests: "-nomonster" leaves the caves empty,
    // "-encounter vesper|spiders|briars|petrified|random" says what waits in them, "-second <the same names>" what follows it. The runs of NetSmoke get the monster unless they
    // ask for something else.
    [RequireComponent(typeof(DayManager))]
    public sealed class CaveMonster : NetworkBehaviour
    {
        private const string OffArgument = "-nomonster", EncounterArgument = "-encounter", SecondArgument = "-second";
        private const int Layers = Physics.DefaultRaycastLayers;
        private const int CaveTypes = 3;
        private const float EyeHeight = 1.6f;        // metres above the feet of a player or the floor of the train
        private const float Patience = 20f;          // seconds it waits for a place out of sight
        private const int Ways = 8;                  // directions tried for the way it faces

        public enum Encounter { Random, Vesper, Spiders, Briars, Petrified }

        // What waits in the caves. Read when a shift starts, host only. Tests may set it.
        public static Encounter Wanted { get; set; }
        // What follows it. Null: as the settings of the cave say, but nothing when Wanted names the first one.
        public static Encounter? WantedSecond { get; set; }

        // Where the monster of this shift was put. Host only, not for a colony.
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
        private bool off;

        // One thing that comes in a shift. The first of the two is what the shift is known by (Current, Lair).
        private sealed class Visit
        {
            public NetworkObject drawn;    // the prefab this shift gets
            public NetworkObject monster;  // it, once it is there
            public Coroutine moving;
            public bool due;               // the shift still waits for it
            public float at;               // share of the shift that passes before it comes
            public float retry, patience;
        }

        private readonly Visit first = new(), second = new();
        private readonly List<Vector3> eyes = new();
        private readonly RaycastHit[] hits = new RaycastHit[16];

        public NetworkObject Prefab => prefab;
        public NetworkObject Current => first.monster;
        // The second one of this shift, null while there is none.
        public NetworkObject Follower => second.monster;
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
        // For tests: the monster, or the whole colony, is there from the first second of the shift. Set on the host before the shift starts.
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
            first.drawn = second.drawn = null;
            if (off) return;
            first.drawn = Draw();
            if (AtOnce || !settings || settings.arriveAt <= 0f) Put(first, true);
            else Expect(first, settings.arriveAt);

            // A test that asks for one kind, or for it at once, gets that one alone.
            float later = settings ? settings.SecondAt(day.CaveType) : 0f;
            if (WantedSecond is Encounter named) second.drawn = named == Encounter.Random ? Another(first.drawn) : Draw(named);
            else if (!AtOnce && Wanted == Encounter.Random && later > 0f) second.drawn = Another(first.drawn);
            if (second.drawn && second.drawn != first.drawn) Expect(second, later > 0f ? later : .5f);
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
            visit.retry = 2f;
            // People walk about: when somebody can see every good place, it waits a little for one out of sight.
            if (Put(visit, visit.patience <= 0f) || visit.patience <= 0f) visit.due = false;
        }

        private static bool Idle(Visit visit) => !visit.monster && !visit.due && visit.moving == null;

        private void Update()
        {
            if (!IsSpawned || !IsServer || Idle(first) && Idle(second)) return;
            // It stays while the shift runs and while the doors close: who is still outside can still be caught.
            bool wanted = day.ToCave ? day.Stage == TrainStage.Waiting && day.Phase == DayPhase.Expedition
                                     : day.Stage == TrainStage.Closing;
            if (!wanted) Clear();
            else
            {
                if (first.due) Await(first);
                if (second.due) Await(second);
            }
        }

        // For the team menu, host only. Off: what is in the cave goes and nothing comes in later shifts.
        internal void ServerSwitch(bool on)
        {
            off = !on;
            if (!on) Clear();
        }

        // For the team menu, host only: that one comes now, as the first of the shift or beside it. The one that came
        // second makes room. False when this cave has no such monster or no place for it.
        internal bool ServerSummon(Encounter wanted)
        {
            if (!pool || !Lives(wanted)) return false;
            var visit = Idle(first) || first.due ? first : second;
            visit.due = false;
            visit.drawn = Draw(wanted);
            return Put(visit, true);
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
            first.due = second.due = false;
            Remove(first);
            Remove(second);
        }

        // True when the monster stands in the cave. seen = a place in somebody's sight will do.
        private bool Put(Visit visit, bool seen)
        {
            Remove(visit);
            var world = GameServices.World;
            if (!prefab || !settings || world == null || !world.CaveReady) return false;
            if (!visit.drawn) visit.drawn = Draw();
            if (visit.drawn.TryGetComponent<ICaveColony>(out _))
            {
                visit.moving = StartCoroutine(MoveIn(visit));
                return true;
            }
            if (!ChoosePlace(world, seen, out var place))
            {
                if (seen) Debug.LogWarning("CaveMonster: day " + day.DayNumber + ", this cave has no place for a monster that is far enough from the crew.");
                return false;
            }
            if (visit == first)
            {
                Lair = place;
                lastRoom = place.Room;
            }
            var monster = visit.monster = Instantiate(visit.drawn, place.Position, place.Rotation);
            monster.Spawn();
            // It is no cargo: nothing may freeze it, hide it or carry it to the lobby in the train.
            if (TryGetComponent<CargoKeeper>(out var keeper)) keeper.Ignore(monster);
            Debug.Log("CaveMonster: day " + day.DayNumber + ", room " + place.Room + ", " + place.Walk.ToString("0") + " m of walking and " +
                      place.Straight.ToString("0") + " m in a straight line from the crew, " + (place.Hidden ? "out of sight" : "in sight") + ", " +
                      day.SecondsLeft.ToString("0") + " s before the train leaves");
            return true;
        }

        // One entry of this cave's pool. All are equally likely, unless a test asks for one.
        private NetworkObject Draw() => Draw(Wanted);

        private NetworkObject Draw(Encounter wanted)
        {
            if (wanted == Encounter.Vesper || !pool) return prefab;
            if (wanted == Encounter.Random)
            {
                var rolled = pool.Roll(day.CaveType);
                return rolled ? rolled.GetComponent<NetworkObject>() : prefab;
            }
            foreach (var entry in pool.PrefabsFor(day.CaveType))
                if (entry.TryGetComponent<ICaveColony>(out var colony) && colony.Encounter == wanted.ToString()) return entry.GetComponent<NetworkObject>();
            Debug.LogWarning("CaveMonster: the pool of cave type " + day.CaveType + " holds no " + wanted);
            return prefab;
        }

        // Any entry of this cave's pool but that one, all equally likely. Null when there is no other.
        private NetworkObject Another(NetworkObject taken)
        {
            NetworkObject chosen = null;
            int count = 0;
            if (pool)
                foreach (var entry in pool.PrefabsFor(day.CaveType))
                    if (entry.TryGetComponent<NetworkObject>(out var network) && network != taken && UnityEngine.Random.Range(0, ++count) == 0) chosen = network;
            return chosen;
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
