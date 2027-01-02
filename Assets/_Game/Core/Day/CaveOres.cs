using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The ores of every shift. While the train rolls into the cave the host looks for places in the bare stone
    // of the cave walls, some in every room, and shares the pool of this cave (OreCatalog.PoolFor) out among them:
    // many cheap ores and a few dear ones, the better ones rather deeper and never close to the train. The same cave gets the same ores. When the train is gone, the rocks and every ore left in
    // the cave are removed. Ores in the lobby, in the train and in somebody's hands are never touched.
    // In about every second cave a big crystal for two people stands free on the floor. Its value is a part of the
    // pool, so in such a cave the small ones are cheaper and the whole is worth the same.
    //
    // Core knows a rock only as a network prefab with an IOreDeposit. The prefab and the numbers come from the
    // DayManager prefab, wired by Mine Your Business > Build Main scene.
    // Sits on the DayManager prefab. "-noores" on the host's command line leaves the caves without ore, for tests.
    // "-crystal" puts a crystal into every cave that has a place for it.
    [RequireComponent(typeof(DayManager), typeof(CargoKeeper))]
    public sealed partial class CaveOres : NetworkBehaviour
    {
        private const string OffArgument = "-noores", CrystalArgument = "-crystal";
        private const int Layers = Physics.DefaultRaycastLayers;
        private const int Ways = 8;                 // directions tried for the side the ore looks to
        private const float BodyRadius = .36f;      // of a player who stands in front of a rock
        private const int Around = 16;              // places looked at round a rock, to see whether it stands in a way
        private const float AroundRock = 1.3f;      // metres from the middle of a rock where a player gets past it
        private const float HighestStep = .5f;     // metres up or down a player walks without a jump
        private const float MonsterRoom = 3f;       // metres kept free around the monster's lair
        private const float RollingFor = 1f;        // seconds the train rolls in before the first rock, so every machine shows the cave
        private const float CrystalRadius = .5f, CrystalLift = .55f;   // of the big crystal, and its middle over the floor

        public struct Ore
        {
            public int TypeId;
            public float Kg;
            public int Value;
        }

        public struct Place
        {
            public Ore Ore;
            public CaveSpot Spot;
            public Quaternion Rotation;   // local +Y points out of the wall or the floor, on a floor local +Z looks to the free side
            public Vector3 Stand;         // on the floor in front of the ore, a player fits there
        }

        // Tests that need empty caves switch this on before the host starts.
        public static bool Off { get; set; }
        // Every cave gets a big crystal, not only some. For tests.
        public static bool CrystalAlways { get; set; }

        [SerializeField] private NetworkObject prefab;
        [SerializeField] private NetworkObject crystalPrefab;
        [SerializeField] private CaveOreSettings settings;

        private DayManager day;
        private CargoKeeper keeper;
        private Coroutine placing;
        private bool sweep;
        private bool prepared;      // this shift's ores were planned while the train rolled in
        private readonly List<Place> places = new();
        private readonly List<NetworkObject> rocks = new();
        private readonly List<NetworkObject> left = new();

        public NetworkObject Prefab => prefab;
        public NetworkObject CrystalPrefab => crystalPrefab;
        // Host only: the big crystal this shift's cave was given, or null, and where it was put.
        public NetworkObject Crystal { get; private set; }
        public Place? CrystalPlace { get; private set; }
        // Host only: what this shift's cave was given, and whether all of it stands already.
        public IReadOnlyList<Place> Places => places;
        public bool Placed => places.Count > 0 && placing == null;
        // Rocks are still being stood up. False in a cave that gets none.
        public bool Placing => placing != null;
        public int Pool { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Off = Array.IndexOf(Environment.GetCommandLineArgs(), OffArgument) >= 0;
            CrystalAlways = Array.IndexOf(Environment.GetCommandLineArgs(), CrystalArgument) >= 0;
        }

        private void Awake()
        {
            day = GetComponent<DayManager>();
            keeper = GetComponent<CargoKeeper>();
            dents = new NetworkList<WallDent>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) GameEvents.DayStarted += OnDayStarted;
            GameServices.Digger = this;
        }

        public override void OnNetworkDespawn()
        {
            GameEvents.DayStarted -= OnDayStarted;
            if (ReferenceEquals(GameServices.Digger, this)) GameServices.Digger = null;
            Remove();
            sweep = prepared = false;
        }

        private void Update()
        {
            if (!IsSpawned) return;
            ShowDents();
            if (!IsServer) return;
            if (!day.ToCave) prepared = false;
            // Behind closed doors: building a hundred rocks when they open made the first steps in the cave stutter.
            if (!prepared && !CaveTest.Cave.Old && day.ToCave && day.Stage == TrainStage.Arriving && day.Now - day.StageStart > RollingFor &&
                GameServices.World is { CaveReady: true }) Prepare();
            if (!sweep) return;
            // Everything stays while the shift runs and until the train is in the tunnel: the crew looks out of it.
            if (day.ToCave || day.Stage == TrainStage.Closing || day.Stage == TrainStage.Leaving) return;
            sweep = false;
            Remove();
            keeper.LeftInCave(left);
            foreach (var thing in left)
                if (thing.TryGetComponent<ICargo>(out _) || thing.TryGetComponent<ILoose>(out _) ||
                    thing.TryGetComponent<IGoods>(out var goods) && goods.IsUsedUp) thing.Despawn();
            left.Clear();
        }

        private void OnDayStarted(DayInfo info)
        {
            if (!prepared) Prepare();
            prepared = false;
            if (CrystalPlace.HasValue) PutCrystal(CrystalPlace.Value);
        }

        private void Prepare()
        {
            prepared = true;
            Remove();
            // What the crew loses in the cave goes, whatever it was given today.
            sweep = true;
            var world = GameServices.World;
            if (Off || !prefab || !settings || world == null || !world.CaveReady) return;
            if (CaveTest.Cave.Old) OldPrices();
            var catalog = OreCatalog.Main;
            float multiplier = world.CaveMultiplier;
            Pool = Mathf.RoundToInt(catalog.PoolFor(multiplier));
            var lair = GetComponent<CaveMonster>();
            var monster = lair && lair.Current ? lair.Current.transform.position : (Vector3?)null;
            var random = new System.Random(unchecked(day.Seed * 7919 + day.CaveType * 104729 + 17));
            var spots = world.WallSpots;
            // Its own dice, so the ores of a cave without a crystal do not depend on it.
            var luck = new System.Random(unchecked(day.Seed * 6271 + day.CaveType * 7717 + 29));
            if (crystalPrefab && (luck.NextDouble() < settings.crystalChance || CrystalAlways) &&
                PlanCrystal(catalog, settings, world.CaveSpots, multiplier, luck, monster, out var big)) CrystalPlace = big;
            int sum = CrystalPlace?.Ore.Value ?? 0;
            Plan(catalog, settings, spots, multiplier, random, monster, places, sum);
            foreach (var place in places) sum += place.Ore.Value;
            string line = "CaveOres: day " + day.DayNumber + ", " + places.Count + " ores" + (CrystalPlace.HasValue ? " and a big crystal" : "") +
                          " worth $" + sum + " (pool $" + Pool + ")";
            if (Mathf.Abs(sum - Pool) > Pool * settings.tolerance) Debug.LogWarning(line + ", this cave has too few free places.");
            else Debug.Log(line);
            if (places.Count > 0) placing = StartCoroutine(Put(random));
        }

        // From here on it is a thing like any other ore: who leaves it in the cave loses it (see Update).
        private void PutCrystal(Place place)
        {
            Crystal = Instantiate(crystalPrefab, place.Spot.Position + Vector3.up * CrystalLift, place.Rotation);
            Crystal.GetComponent<ICrystal>().ServerSetup(place.Ore.Kg);
            Crystal.Spawn();
        }

        // The nearest first, spread over the ride in: every machine builds the shape of each one. When the doors are open
        // already, never more than one a frame.
        private IEnumerator Put(System.Random random)
        {
            float began = Time.time, ride = 0f;
            if (day.Stage == TrainStage.Arriving && GameServices.World != null)
                ride = Mathf.Max(0f, GameServices.World.TrainSeconds(TrainStage.Arriving) - (float)(day.Now - day.StageStart) - 1f);
            int inFrame = 0;
            for (int i = 0; i < places.Count; i++)
            {
                while (i > 0 && (inFrame >= (day.Stage == TrainStage.Arriving ? settings.spawnsPerFrame : 1) ||
                                 day.Stage == TrainStage.Arriving && Time.time < began + ride * i / places.Count))
                {
                    yield return null;
                    inFrame = 0;
                }
                inFrame++;
                var place = places[i];
                var rock = Instantiate(prefab, place.Spot.Position, place.Rotation);
                rock.GetComponent<IOreDeposit>().ServerSetup(place.Ore.TypeId, place.Ore.Kg, random.Next(1, int.MaxValue));
                rock.Spawn();
                keeper.Ignore(rock);
                rocks.Add(rock);
            }
            placing = null;
        }

        private void Remove()
        {
            ForgetDents();
            if (placing != null) StopCoroutine(placing);
            placing = null;
            var manager = NetworkManager;
            bool online = manager && manager.IsListening && !manager.ShutdownInProgress;
            foreach (var rock in rocks)
            {
                if (!rock) continue;
                if (rock.IsSpawned && online) rock.Despawn();
                else Destroy(rock.gameObject);
            }
            rocks.Clear();
            places.Clear();
            Crystal = null;
            CrystalPlace = null;
        }

        // ---------- what a cave gets, and where ----------

        // The ores of a cave and their places, nearest to the train first. The cave has to stand, because the places
        // are checked against its colliders. "taken" is the part of the pool the big crystal is worth.
        public static void Plan(OreCatalog catalog, CaveOreSettings settings, IReadOnlyList<CaveSpot> spots, float multiplier,
            System.Random random, Vector3? monster, List<Place> into, float taken = 0f)
        {
            into.Clear();
            if (CaveTest.Cave.Old)
            {
                OldPlan(catalog, settings, spots, multiplier, random, monster, into, taken);
                return;
            }
            float better = catalog.QualityOf(multiplier), whole = catalog.PoolFor(multiplier), pool = whole - taken;
            Choose(settings, spots, random, monster, Mathf.FloorToInt(whole / settings.averageValue),
                Mathf.Lerp(settings.farthestInWorst, settings.farthestInBest, better), into);
            var ores = Roll(catalog, settings, into.Count, pool, random);
            if (ores.Count == 0) into.Clear();
            if (into.Count > ores.Count) into.RemoveRange(ores.Count, into.Count - ores.Count);
            if (into.Count == 0) return;
            into.Sort((a, b) => a.Spot.Distance.CompareTo(b.Spot.Distance));

            // The dearest first: each takes a free place, rather a deep one, and never one close to the train when it is
            // worth much. Mixed up, so there is something cheap and something good in every part of the cave.
            ores.Sort((a, b) => b.Value.CompareTo(a.Value));
            var free = new List<int>(into.Count);
            for (int i = 0; i < into.Count; i++) free.Add(i);
            for (int i = 0; i < ores.Count; i++)
            {
                float nearest = settings.NearestFor(ores[i].Value), depth = 1f - (i + .5f) / ores.Count;
                int first = 0;
                while (first < free.Count - 1 && into[free[first]].Spot.Distance < nearest) first++;
                float want = Mathf.Lerp(depth, (float)random.NextDouble(), settings.mixing);
                int at = Mathf.Clamp(Mathf.FloorToInt(want * free.Count), first, free.Count - 1);
                var place = into[free[at]];
                place.Ore = ores[i];
                into[free[at]] = place;
                free.RemoveAt(at);
            }
        }

        // A big crystal and a free place for it: open floor that can be walked to, not close to the train and not at the
        // end of the cave. False when the cave has no such place.
        public static bool PlanCrystal(OreCatalog catalog, CaveOreSettings settings, IReadOnlyList<CaveSpot> spots, float multiplier,
            System.Random random, Vector3? monster, out Place place)
        {
            place = default;
            int first = random.Next(Mathf.Max(1, spots.Count));
            for (int i = 0; i < spots.Count; i++)
            {
                var spot = spots[(first + i) % spots.Count];
                if (spot.Distance < (CaveTest.Cave.Old ? 60f : settings.crystalNearest) || spot.Distance > (CaveTest.Cave.Old ? 150f : settings.crystalFarthest) || spot.Normal.y < .9f ||
                    monster.HasValue && Vector3.Distance(monster.Value, spot.Position) < MonsterRoom ||
                    Physics.CheckSphere(spot.Position + Vector3.up * (CrystalLift + .2f), CrystalRadius + .1f, Layers, QueryTriggerInteraction.Ignore) ||
                    InTheWay(spot.Position) || !Facing(spot, spot.Position, out var way, out var stand)) continue;
                int id = catalog.HeavyTypeId;
                float kg = catalog.RollWeight(random, id, multiplier);
                place = new Place { Ore = Of(catalog, id, kg), Spot = spot, Stand = stand, Rotation = Quaternion.LookRotation(way) };
                return true;
            }
            return false;
        }

        // "count" ores worth the pool together: never more, and less by the tolerance at most. Most are cheap, some are
        // worth a detour and a few are dear, in every cave alike. The curve gets as steep as the pool asks for.
        public static List<Ore> Roll(OreCatalog catalog, CaveOreSettings settings, int count, float pool, System.Random random)
        {
            var ores = new List<Ore>(count);
            if (count <= 0) return ores;
            var luck = new float[count];
            for (int i = 0; i < count; i++) luck[i] = (i + (float)random.NextDouble()) / count;
            float low = 0f, high = 60f;
            for (int step = 0; step < 24; step++)
            {
                float middle = (low + high) * .5f, sum = 0f;
                for (int i = 0; i < count; i++) sum += Wanted(settings, luck[i], middle);
                if (sum > pool) high = middle;
                else low = middle;
            }
            // Weights are round numbers, so each ore comes out a little cheaper than wanted. The next one makes up for it.
            float left = pool, due = 0f;
            for (int i = 0; i < count; i++)
            {
                due += Wanted(settings, luck[i], low);
                if (!Worth(catalog, Mathf.Min(due, Mathf.Min(left, settings.dearest)), random, out var ore)) continue;
                ores.Add(ore);
                left -= ore.Value;
                due -= ore.Value;
            }
            // Too few places for the pool even with dear ores, or a rest: the dearest ones grow by it, one after another.
            for (int i = ores.Count - 1; i >= 0 && left > pool * settings.tolerance * .5f; i--)
            {
                if (!Worth(catalog, Mathf.Min(ores[i].Value + left, settings.dearest), random, out var ore) || ore.Value <= ores[i].Value) continue;
                left -= ore.Value - ores[i].Value;
                ores[i] = ore;
            }
            return ores;
        }

        // luck 0 = the cheapest ore of the cave, 1 = the dearest.
        private static float Wanted(CaveOreSettings settings, float luck, float steep) =>
            Mathf.Min(settings.dearest, settings.cheapest * Mathf.Exp(luck * settings.spread + steep * Mathf.Pow(luck, settings.rare)));

        // An ore of about that value, never above it. The big two-person crystal has its own prefab and is left out, as in OreCatalog.Roll.
        private static bool Worth(OreCatalog catalog, float value, System.Random random, out Ore ore)
        {
            int found = 0;
            ore = default;
            for (int id = 1; id <= catalog.types.Length; id++)
            {
                var type = catalog.Get(id);
                // Rounded down: a cave never holds more than its pool.
                float kg = Mathf.Floor(value / Mathf.Max(.01f, type.pricePerKg) * 10f) / 10f;
                if (id == catalog.HeavyTypeId || kg < type.minKg || kg > type.maxKg || catalog.ValueOf(id, kg) > value || random.Next(++found) != 0) continue;
                ore = Of(catalog, id, kg);
            }
            return found > 0;
        }

        private static Ore Of(OreCatalog catalog, int typeId, float kg) =>
            new() { TypeId = typeId, Kg = kg, Value = catalog.ValueOf(typeId, kg) };

        // Up to "count" spots where a rock fits and somebody can stand before it. First one for every room, then more
        // for all of them in turn, the big ones more often.
        private static void Choose(CaveOreSettings settings, IReadOnlyList<CaveSpot> spots, System.Random random, Vector3? monster,
            int count, float farthest, List<Place> into)
        {
            var middles = new Dictionary<int, (Vector3 sum, int count)>();
            var rooms = new List<(float turn, float pace, List<int> spots)>();
            var numbers = new Dictionary<int, int>();
            for (int i = 0; i < spots.Count; i++)
            {
                middles.TryGetValue(spots[i].Room, out var room);
                middles[spots[i].Room] = (room.sum + spots[i].Position, room.count + 1);
                if (spots[i].Distance < settings.nearestWalk || spots[i].Distance > farthest) continue;
                if (!numbers.TryGetValue(spots[i].Room, out int number))
                {
                    numbers[spots[i].Room] = number = rooms.Count;
                    rooms.Add((0f, 0f, new List<int>()));
                }
                rooms[number].spots.Add(i);
            }
            for (int r = 0; r < rooms.Count; r++)
            {
                var pick = rooms[r].spots;
                for (int i = pick.Count - 1; i > 0; i--)
                {
                    int other = random.Next(i + 1);
                    (pick[i], pick[other]) = (pick[other], pick[i]);
                }
                rooms[r] = ((float)random.NextDouble(), 1f / Mathf.Sqrt(pick.Count), pick);
            }
            while (into.Count < count && rooms.Count > 0)
            {
                int next = 0;
                for (int r = 1; r < rooms.Count; r++)
                    if (rooms[r].turn < rooms[next].turn) next = r;
                var (turn, pace, pick) = rooms[next];
                bool found = false;
                while (!found && pick.Count > 0)
                {
                    var spot = spots[pick[pick.Count - 1]];
                    pick.RemoveAt(pick.Count - 1);
                    if (monster.HasValue && Vector3.Distance(monster.Value, spot.Position) < MonsterRoom || !Apart(into, spot, settings.spacing) ||
                        !Fits(spot, middles, out var place)) continue;
                    into.Add(place);
                    found = true;
                }
                if (pick.Count == 0) rooms.RemoveAt(next);
                // Everybody's first turn comes before anybody's second.
                else rooms[next] = ((turn < 1f ? 1f : turn) + pace * (.5f + (float)random.NextDouble()), pace, pick);
            }
        }

        private static bool Fits(CaveSpot spot, Dictionary<int, (Vector3 sum, int count)> middles, out Place place)
        {
            place = default;
            if (spot.Normal.y < .7f)
            {
                if (!BeforeWall(spot, out var before)) return false;
                place = new Place
                {
                    Spot = spot, Stand = before, Rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.up, spot.Normal), spot.Normal)
                };
                return true;
            }
            var room = middles[spot.Room];
            if (InTheWay(spot.Position) || !Facing(spot, room.sum / room.count, out var way, out var stand)) return false;
            var up = Vector3.Slerp(Vector3.up, spot.Normal, .5f);
            place = new Place { Spot = spot, Stand = stand, Rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(way, up), up) };
            return true;
        }

        private static bool Apart(List<Place> places, CaveSpot spot, float spacing)
        {
            foreach (var place in places)
                if ((place.Spot.Position - spot.Position).sqrMagnitude < spacing * spacing) return false;
            return true;
        }

        // Where somebody can stand and swing at an ore in a wall. Nothing may be in between or hang where the ore comes.
        private static bool BeforeWall(CaveSpot spot, out Vector3 stand)
        {
            stand = default;
            var way = Vector3.ProjectOnPlane(spot.Normal, Vector3.up).normalized;
            if (Physics.CheckSphere(spot.Position + spot.Normal * .75f, .35f, Layers, QueryTriggerInteraction.Ignore)) return false;
            foreach (float ahead in new[] { 1.3f, 1.55f, 1.1f })
            {
                if (!Physics.Raycast(spot.Position + way * ahead + Vector3.up * .4f, Vector3.down, out var floor, 2.6f, Layers, QueryTriggerInteraction.Ignore) ||
                    floor.normal.y < .7f) continue;
                stand = floor.point;
                if (Physics.CheckCapsule(stand + Vector3.up * (BodyRadius + .25f), stand + Vector3.up * (1.8f - BodyRadius), BodyRadius, Layers, QueryTriggerInteraction.Ignore)) continue;
                var eye = stand + Vector3.up * 1.65f;
                if (!Physics.Linecast(eye, spot.Position + spot.Normal * .3f, Layers, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        // A rock may stand against a wall or in the open, but never so that it cuts the floor round it in two: free
        // floor on two sides with no way past the rock between them is a passage it would close.
        private static bool InTheWay(Vector3 middle)
        {
            // Stretches of the round a player can walk along; a step up or down that is too high ends one.
            int stretches = 0;
            bool standing = Standing(middle, 0, out float height);
            for (int i = 1; i <= Around; i++)
            {
                bool next = Standing(middle, i % Around, out float other);
                if (standing && !(next && Mathf.Abs(other - height) <= HighestStep)) stretches++;
                standing = next;
                height = other;
            }
            return stretches > 1;
        }

        private static bool Standing(Vector3 middle, int side, out float height)
        {
            var at = middle + Quaternion.AngleAxis(side * (360f / Around), Vector3.up) * Vector3.forward * AroundRock;
            bool ground = Physics.Raycast(at + Vector3.up * 1.1f, Vector3.down, out var floor, 2.2f, Layers, QueryTriggerInteraction.Ignore);
            height = floor.point.y;
            return ground && !Physics.CheckCapsule(floor.point + Vector3.up * (BodyRadius + .25f), floor.point + Vector3.up * (1.8f - BodyRadius),
                BodyRadius, Layers, QueryTriggerInteraction.Ignore);
        }

        // The side the ore looks to: the middle of the room when there is free floor to stand on, else the first
        // free side round.
        private static bool Facing(CaveSpot spot, Vector3 middle, out Vector3 way, out Vector3 stand)
        {
            const float ahead = 1.55f;   // from the middle of the rock to the feet of the player
            way = stand = default;
            var above = spot.Position + Vector3.up * 1.1f;
            if (Physics.CheckSphere(above, .5f, Layers, QueryTriggerInteraction.Ignore)) return false;
            var first = Vector3.ProjectOnPlane(middle - spot.Position, Vector3.up);
            if (first.sqrMagnitude < .04f) first = Vector3.forward;
            first.Normalize();
            for (int i = 0; i < Ways; i++)
            {
                // 0, +45, -45, +90, -90 ... degrees away from the first choice
                way = Quaternion.AngleAxis((i + 1) / 2 * (360f / Ways) * (i % 2 == 0 ? -1f : 1f), Vector3.up) * first;
                if (Physics.SphereCast(above, .3f, way, out _, ahead, Layers, QueryTriggerInteraction.Ignore)) continue;
                if (!Physics.Raycast(above + way * ahead, Vector3.down, out var floor, 2f, Layers, QueryTriggerInteraction.Ignore) ||
                    floor.normal.y < .7f) continue;
                stand = floor.point;
                if (!Physics.CheckCapsule(stand + Vector3.up * (BodyRadius + .25f), stand + Vector3.up * (1.8f - BodyRadius), BodyRadius,
                        Layers, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }
    }
}
