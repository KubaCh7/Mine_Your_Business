using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Core
{
    // The ore test of NetSmoke: two instances play two working days in a cave with ore.
    //     -netsmoke host|client -day -ores [-shift <seconds>] [-port <n>] [-out <folder>]     (host with -nomonster)
    // Day 1: the cave holds ores worth its pool, both machines see the same rocks, the client digs three ores out with
    // its own mouse. One of them goes into the train, one stays in the cave, one is in the client's hands when the
    // doors close; a fourth piece has been lying in the lobby all the time. At home the rocks and the ore left behind
    // are gone and the other three are there. Day 2: a new cave with other ores, nobody dies, home again. On the way
    // out both players pick an ore up in the moving train and put it down again.
    // With -film <folder> the frames of both windows are saved too, and with -shots <folder> pictures: after digging,
    // the client then looks at rocks in other rooms from a few metres away. The TAKE line covers the digging and that.
    public sealed partial class NetSmoke
    {
        private const int Digs = 3, Looks = 6;
        private bool oreRun;

        private static CaveOres Veins => Day is DayManager manager ? manager.GetComponent<CaveOres>() : null;

        private static List<T> Spawned<T>() where T : class
        {
            var found = new List<T>();
            var network = NetworkManager.Singleton;
            if (!network || !network.IsListening) return found;
            foreach (var thing in network.SpawnManager.SpawnedObjectsList)
                if (thing && thing.TryGetComponent<T>(out var part)) found.Add(part);
            return found;
        }

        private static NetworkObject Thing(string id) =>
            id != null && NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(ulong.Parse(id, Plain), out var thing) ? thing : null;

        // The same number on two machines means the same rocks with the same ores at the same places.
        private static string RockSum()
        {
            var rocks = Spawned<IOreDeposit>();
            int sum = 0, value = 0;
            foreach (var rock in rocks)
            {
                var at = ((Component)rock).transform;
                value += rock.Value;
                unchecked
                {
                    sum += Mathf.RoundToInt(at.position.x * 20f) * 31 + Mathf.RoundToInt(at.position.z * 20f) * 17 +
                           Mathf.RoundToInt(at.eulerAngles.y) * 7 + rock.OreTypeId * 1009 + Mathf.RoundToInt(rock.WeightKg * 10f);
                }
            }
            return rocks.Count + " rocks worth $" + value + " sum " + sum;
        }

        // ---------- the host ----------

        private IEnumerator OreHost()
        {
            Devices();
            if (film != null) StartFilm();
            GameEvents.PlayerDied += info => deaths.Add(info);
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 90f, "the host sees 2 players");
            if (failed) yield break;
            Check(Veins && Veins.Prefab, "the day manager carries the prefab of the rocks");
            Check(Spawned<IOreDeposit>().Count == 0, "there are no rocks in the lobby");
            if (!Veins) yield break;
            yield return SpawnOre("square", OreOnSquare);

            // ---------- day 1 ----------
            yield return OreTrip(1);
            if (failed) yield break;
            string first = RockSum();
            var oldRocks = new HashSet<ulong>(Spawned<IOreDeposit>().Select(rock => ((NetworkBehaviour)rock).NetworkObjectId));
            StartCoroutine(TossToClient());
            Roll();
            yield return Until(() => Marked("client", "digdone"), 190f, "day 1: the client has dug its ores out");
            Cut();
            if (failed) yield break;
            yield return Catch();
            string theirDents = Read("client", "DENTS");
            Check(theirDents == null || theirDents == GameServices.World.WallDents.ToString(), "both machines have the same dents in the walls (" + GameServices.World.WallDents + " and " + theirDents + ")");
            var one = Thing(Read("client", "DUG 0"));
            var two = Thing(Read("client", "DUG 1"));
            Check(one && two, "day 1: the host knows the ores the client dug out");
            if (!one || !two) yield break;
            one.GetComponent<ICargo>().ServerTeleport(TrainFloor.TransformPoint(OreInTrain));
            yield return Wait(1.5f);
            Check(GameServices.World.InTrain(one.transform.position), "day 1: the first ore lies in the train");
            Check(!GameServices.World.InTrain(two.transform.position), "day 1: the second ore lies in the cave at " + Text(two.transform.position));
            Write("KEPT " + one.NetworkObjectId);
            Write("LOST " + two.NetworkObjectId);
            ulong lost = two.NetworkObjectId;
            Mark("sorted");
            yield return Until(() => Stage(TrainStage.Leaving, false), Day.SecondsLeft + 20f, "day 1: the train leaves the cave");
            if (failed) yield break;
            Check(Spawned<IOreDeposit>().Count > 0, "day 1: the rocks still stand while the train rolls out");
            yield return Until(() => Stage(TrainStage.Waiting, false) && Day.Phase == DayPhase.Settlement && InLobby(), 90f, "day 1: home, settlement");
            if (failed) yield break;
            yield return Wait(1.5f);
            Check(Spawned<ICrystal>().Count == 0, "day 1: the big crystal nobody took is gone");
            Check(Spawned<IOreDeposit>().Count == 0, "day 1: no rock is left (" + Spawned<IOreDeposit>().Count + ")");
            Check(Thing(lost.ToString(Plain)) == null, "day 1: the ore left in the cave is gone");
            Check(one && one.IsSpawned && GameServices.World.InTrain(one.transform.position), "day 1: the ore in the train came home");
            Check(Ore("square") && Shown(Ore("square")), "day 1: the ore on the square is still there");
            Check(Keeper.Stowed == 0, "day 1: nothing is stowed any more (" + Keeper.Stowed + ")");
            Check(deaths.Count == 0, "day 1: nobody died (" + deaths.Count + ")");
            // The $200 the crew starts with lie on the counter all day and are cargo too.
            Check(Cash.Count == 1 && Cash[0].Amount == 200, "day 1: the first $200 still lie in the shop (" + Cash.Count + ")");
            int kept = Spawned<ICargo>().Count(c => c is not Player.Cart) - Cash.Count;
            Check(kept == 3, "day 1: three ores are in the lobby, the train and the client's hands (" + kept + ")");
            yield return Until(() => Marked("client", "home1"), 30f, "day 1: the client has looked too");

            // ---------- day 2 ----------
            var heir = OreWithIdOf(oldRocks);
            Check(heir, "day 2: a new ore got the network id of one of yesterday's rocks");
            if (!heir) yield break;
            yield return Wait(1.5f);
            Check(GameServices.World.InTrain(heir.transform.position), "day 2: it lies in the train before the ride");
            StartCoroutine(SpillOnTheWay());
            yield return OreTrip(2);
            if (failed) yield break;
            CheckSpilled("in the cave", true);
            Check(heir && heir.IsSpawned && Shown(heir) && GameServices.World.InTrain(heir.transform.position),
                "day 2: the ore with the used id rode to the cave in the train" + (heir ? ", it is at " + Text(heir.transform.position) : ", it is gone"));
            Check(RockSum() != first, "day 2: other ores than yesterday");
            yield return Until(() => Marked("client", "same2"), 30f, "day 2: the client has compared the rocks");
            foreach (var player in PlayerRegistry.All.ToArray()) player.ServerKill(DeathCause.Other);
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby(), 120f, "day 2: the empty train is home");
            if (failed) yield break;
            yield return Wait(1.5f);
            Check(Spawned<IOreDeposit>().Count == 0, "day 2: no rock is left");
            Check(heir && heir.IsSpawned && Shown(heir) && GameServices.World.InTrain(heir.transform.position),
                "day 2: the ore with the used id came home in the train" + (heir ? ", it is at " + Text(heir.transform.position) : ", it is gone"));
            CheckSpilled("at home", false);
            Step("the host quits now");
        }

        // ---------- caught in the air ----------

        // Host: an ore flies up in front of that player, about a second until it is down again.
        private static NetworkObject Toss(Transform player, int seed)
        {
            var ore = Instantiate(OrePrefab(), player.position + player.forward * 1.1f + Vector3.up * 1.1f, Quaternion.identity);
            var item = ore.GetComponent<Player.OreItem>();
            item.ServerSetup(1, 6f, seed);
            var thing = ore.GetComponent<NetworkObject>();
            thing.Spawn();
            item.Throw(Vector3.up * 4f);
            return thing;
        }

        // The ore is followed with the eyes and grabbed on its way.
        private IEnumerator Reach(NetworkObject thing)
        {
            var ore = thing.GetComponent<Player.OreItem>();
            var hand = Self.GetComponent<Player.PlayerInteractor>();
            for (float end = Time.time + .25f; Time.time < end;)
            {
                LookAt(thing.transform.position);
                yield return null;
            }
            bool flies = ore.InAir;
            hand.GripLocked = true;
            StartCoroutine(RightClick());
            for (float end = Time.time + .5f; Time.time < end && !ore.IsCarried;)
            {
                flies &= ore.InAir;
                LookAt(thing.transform.position);
                yield return null;
            }
            Check(flies && ore.IsCarried, "catch: an ore was caught in the air (in the air until then: " + flies + ", in the hand: " + ore.IsCarried + ")");
        }

        private IEnumerator Catch()
        {
            yield return Grab();
            var thing = Toss(Self, 95);
            var ore = thing.GetComponent<Player.OreItem>();
            yield return Reach(thing);
            yield return Wait(.3f);
            Self.GetComponent<Player.PlayerInteractor>().GripLocked = false;
            yield return Wait(.8f);
            Check(!ore.IsCarried, "catch: let go it falls again");
            if (thing && thing.IsSpawned) thing.Despawn();
            // Two players reach for the same one in the same frame.
            var both = Toss(Self, 96);
            yield return null;
            yield return null;
            ore = both.GetComponent<Player.OreItem>();
            ulong other = NetworkManager.Singleton.ConnectedClientsIds.First(id => id != NetworkManager.ServerClientId);
            ore.ServerInteract(other);
            ore.ServerInteract(NetworkManager.ServerClientId);
            Check(ore.IsCarried && ore.LastCarrierId == other && !Self.GetComponent<Player.PlayerCarry>().Holding, "catch: of two players only the first one has the ore");
            yield return Wait(.3f);
            if (both && both.IsSpawned) both.Despawn();
        }

        // Host: throws an ore up in front of the client when it asks, and takes it away when the client is done.
        private IEnumerator TossToClient()
        {
            while (!failed && !Marked("client", "toss")) yield return null;
            if (failed || Other() == null) yield break;
            var thing = Toss(Other().Body, 97);
            Write("TOSSED " + thing.NetworkObjectId);
            while (!failed && !Marked("client", "caught")) yield return null;
            if (thing && thing.IsSpawned) thing.Despawn();
            Mark("tossgone");
        }

        private IEnumerator CatchToss()
        {
            yield return Grab();
            GameServices.LocalBody.LookAt(FreeYaw(Self.position), 0f);
            yield return Wait(.5f);
            Mark("toss");
            for (float end = Time.time + 3f; Time.time < end && !Thing(Read("host", "TOSSED"));) yield return null;
            var thing = Thing(Read("host", "TOSSED"));
            Check(thing, "catch: the client sees the ore the host threw up");
            if (thing) yield return Reach(thing);
            yield return Wait(.3f);
            Self.GetComponent<Player.PlayerInteractor>().GripLocked = false;
            yield return Wait(.5f);
            Mark("caught");
            yield return Until(() => Marked("host", "tossgone"), 10f, "catch: the host took the ore away again");
        }

        // Loose ore on the way to the cave: one piece lies on the door step when the doors start to close, and four are
        // dropped at the same spot of the third car while the train moves.
        private const int Spills = 4;
        private static readonly Vector3 DoorStep = new Vector3(-15f, 1.45f, -2.2f), SpillSpot = new Vector3(-27.1f, 2.2f, 0f);
        // The host stands beside that spot while it drops them: an ore may be pinned at the hands that held it, and a player's hands are never a train's length away.
        private static readonly Vector3 SpillStand = new Vector3(-26.2f, 1.13f, 0f);
        private NetworkObject onStep;
        private readonly List<NetworkObject> spilled = new();

        private NetworkObject TestOre(Vector3 inTrain, int seed)
        {
            var ore = Instantiate(OrePrefab(), TrainFloor.TransformPoint(inTrain), Quaternion.identity);
            ore.GetComponent<Player.OreItem>().ServerSetup(1, 10f, seed);
            var thing = ore.GetComponent<NetworkObject>();
            thing.Spawn();
            return thing;
        }

        private IEnumerator SpillOnTheWay()
        {
            while (!failed && !Stage(TrainStage.Closing, true)) yield return null;
            if (failed) yield break;
            onStep = TestOre(DoorStep, 71);
            while (!failed && !Stage(TrainStage.Leaving, true)) yield return null;
            yield return Wait(.8f);
            Seat(SpillStand);
            yield return null;
            yield return null;
            var hands = Self ? Self.GetComponent<Player.PlayerCarry>() : null;
            for (int i = 0; i < Spills && !failed && hands; i++)
            {
                var thing = TestOre(SpillSpot, 80 + i);
                var ore = thing.GetComponent<Player.OreItem>();
                ore.SetCarrier(hands);
                yield return null;
                yield return null;
                ore.ServerRelease(TrainFloor.TransformPoint(SpillSpot), Quaternion.identity, false);
                StartCoroutine(Released(thing, i));
                spilled.Add(thing);
                yield return null;
            }
            Seat(HostSeat);
            Step("day 2: " + spilled.Count + " ores were dropped in the moving train");
            yield return null;
            yield return PickOnTheWay(TestOre(HostSeat + new Vector3(-1f, .6f, 0f), 90));
        }

        // Client, day 2: the ore it still holds is put down in the moving train and picked up again.
        private IEnumerator ClientOnTheWay()
        {
            while (!failed && !Stage(TrainStage.Leaving, true)) yield return null;
            if (failed) yield break;
            Seat(ClientSeat);
            yield return Wait(.8f);
            var thing = Thing(Read("client", "DUG " + (Digs - 1)));
            Check(thing && thing.GetComponent<Player.OreItem>().IsCarried, "day 2 on the way: the client still holds its ore");
            if (!thing) yield break;
            LookAt(Self.position + Self.forward * .9f);
            yield return Wait(.2f);
            yield return LetGoOnTheWay(thing);
            yield return PickOnTheWay(thing);
        }

        private static bool OnTheWay => Stage(TrainStage.Leaving, true) || Stage(TrainStage.Arriving, true);

        // On the host or the client, with empty hands: an ore that lies in the moving train keeps its place in the car, can
        // be picked up with the right button, and lies down again when the button is let go.
        private IEnumerator PickOnTheWay(NetworkObject thing)
        {
            var ore = thing.GetComponent<Player.OreItem>();
            var hand = Self.GetComponent<Player.PlayerInteractor>();
            int value = ore.Value;
            yield return Wait(.4f);
            var place = TrainFloor.InverseTransformPoint(thing.transform.position);
            float off = 0f;
            int frames = 0;
            for (float end = Time.time + .5f; Time.time < end && OnTheWay; frames++)
            {
                yield return RideFrame();
                off = Mathf.Max(off, Vector3.Distance(place, TrainFloor.InverseTransformPoint(thing.transform.position)));
            }
            Check(frames > 5 && off < .02f, "day 2 on the way: the ore on the floor keeps its place in the car, at most " + off.ToString("0.000", Plain) + " m off in " + frames + " frames");
            bool ready = ore.CanPickUp;
            int tries = 0;
            for (; tries < 4 && !ore.IsCarried && OnTheWay; tries++)
            {
                yield return Grab();
                LookAt(thing.transform.position);
                yield return Wait(.15f);
                hand.GripLocked = true;
                yield return RightClick();
                yield return Wait(.3f);
            }
            Check(ready && ore.IsCarried && OnTheWay, "day 2 on the way: the ore was picked up in the moving train after " + tries + " clicks (offered: " + ready + ", train: " + Line.Stage + ")");
            if (!ore.IsCarried) yield break;
            yield return Wait(.3f);
            yield return LetGoOnTheWay(thing);
            yield return Wait(.3f);
            Check(ore.Value == value && GameServices.World.InTrain(thing.transform.position), "day 2 on the way: put down again it lies in the train at " + InCar(thing) + " and lost nothing ($" + value + ", now $" + ore.Value + ")");
        }

        // The picture of the ore must go from the hand to the floor beside it and not stay behind the train.
        private IEnumerator LetGoOnTheWay(NetworkObject thing)
        {
            var ore = thing.GetComponent<Player.OreItem>();
            Self.GetComponent<Player.PlayerInteractor>().GripLocked = false;
            for (float end = Time.time + 2f; Time.time < end && ore.IsCarried;) yield return null;
            float far = 0f;
            for (float end = Time.time + .25f; Time.time < end;)
            {
                yield return RideFrame();
                far = Mathf.Max(far, Vector3.Distance(Self.position + Vector3.up, ore.Visual.position));
            }
            Check(!ore.IsCarried && far < 1.9f, "day 2 on the way: an ore that is let go stays beside the player, at most " + far.ToString("0.00", Plain) + " m away (train: " + Line.Stage + ")");
        }

        // A window is looked at once everything is drawn, without one a frame never ends.
        private static IEnumerator RideFrame()
        {
            yield return Application.isBatchMode ? null : new WaitForEndOfFrame();
        }

        // Where the train has a dropped ore at once and two frames later, when the cargo keeper has pinned it.
        private IEnumerator Released(NetworkObject thing, int number)
        {
            string at = InCar(thing), host = Self ? Text(TrainFloor.InverseTransformPoint(Self.transform.position)) : "nowhere";
            yield return null;
            yield return null;
            Step("day 2: ore " + number + " was let go at " + at + ", two frames later it is at " + InCar(thing) + ", the host stands at " + host);
        }

        private static string InCar(NetworkObject thing) => thing ? Text(TrainFloor.InverseTransformPoint(thing.transform.position)) : "nowhere";

        private void CheckSpilled(string where, bool near)
        {
            var world = GameServices.World;
            Check(onStep && onStep.IsSpawned && Shown(onStep) && world.InTrain(onStep.transform.position),
                "day 2 " + where + ": the ore from the door step is in the train" + (onStep ? ", in the car at " + Text(TrainFloor.InverseTransformPoint(onStep.transform.position)) : ", it is gone"));
            int inside = 0;
            float far = 0f;
            for (int i = 0; i < spilled.Count; i++) Step("day 2 " + where + ": ore " + i + " lies in the train at " + InCar(spilled[i]));
            foreach (var thing in spilled)
            {
                if (!thing || !thing.IsSpawned || !Shown(thing) || !world.InTrain(thing.transform.position)) continue;
                inside++;
                far = Mathf.Max(far, Flat(TrainFloor.InverseTransformPoint(thing.transform.position), SpillSpot));
            }
            Check(spilled.Count == Spills && inside == Spills, "day 2 " + where + ": the ores dropped at one spot during the ride are all in the train (" + inside + " of " + Spills + ")");
            if (near) Check(far < 1.2f, "day 2 " + where + ": they did not burst apart (the farthest lies " + far.ToString("0.00", Plain) + " m from where it was dropped)");
        }

        // Netcode hands out the ids of things that are gone again after two minutes. A test is faster than that, so the
        // wait is switched off for a moment and ores are made until one gets an id from the list. It lies in the second car.
        private static NetworkObject OreWithIdOf(HashSet<ulong> ids)
        {
            var prefab = OrePrefab();
            if (!prefab || !TrainFloor) return null;
            var config = NetworkManager.Singleton.NetworkConfig;
            float delay = config.NetworkIdRecycleDelay;
            config.NetworkIdRecycleDelay = 0f;
            NetworkObject found = null;
            for (int i = 0; i < 300 && !found; i++)
            {
                var ore = Instantiate(prefab, TrainFloor.TransformPoint(new Vector3(-15f, 1.5f, 0f)), Quaternion.identity).GetComponent<NetworkObject>();
                ore.Spawn();
                if (ids.Contains(ore.NetworkObjectId)) found = ore;
                else ore.Despawn();
            }
            config.NetworkIdRecycleDelay = delay;
            return found;
        }

        private IEnumerator OreTrip(int day)
        {
            Line.Order(CaveWanted);
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 8f, "day " + day + ": the train stands at the platform");
            if (failed) yield break;
            yield return Wait(1f);
            Check(Seat(HostSeat), "day " + day + ": the host stands in the first car");
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 150f,
                "day " + day + ": the shift has begun");
            if (failed) yield break;
            yield return Frames(1f, "ores day " + day + ": the first second on the host, while the rocks appear");
            yield return Until(() => Veins.Placed, 10f, "day " + day + ": all rocks stand");
            if (failed) yield break;
            var rocks = Spawned<IOreDeposit>();
            int big = Veins.Crystal ? Veins.Crystal.GetComponent<ICargo>().Value : 0;
            int value = rocks.Sum(r => r.Value) + big, pool = Veins.Pool;
            Check(Spawned<ICrystal>().Count == (big > 0 ? 1 : 0), "day " + day + ": the big crystal of this cave is worth $" + big);
            var places = Veins.Places;
            Check(rocks.Count == places.Count && value <= pool && value >= pool * .98f - 1f, "day " + day + ": " + rocks.Count + " rocks hold ores worth $" + value +
                                                                                          " of the pool $" + pool);
            int half = places.Count / 2;
            Step("measure ores day " + day + ": the nearest " + places[0].Spot.Distance.ToString("0", Plain) + " m, the farthest " +
                 places[places.Count - 1].Spot.Distance.ToString("0", Plain) + " m from the train; the nearer half is worth $" +
                 places.Take(half).Sum(p => p.Ore.Value) + ", the farther half $" + places.Skip(half).Sum(p => p.Ore.Value));
            int shown = 0;
            var eye = Vector3.up * 1.65f;
            for (int i = 0; i < places.Count; i++)
            {
                // From where a player would stand the rock has to be the first thing a pickaxe meets.
                var from = places[i].Stand + eye;
                var rock = rocks.OrderBy(r => Vector3.Distance(((Component)r).transform.position, places[i].Spot.Position)).First();
                var core = ((Component)rock).transform.Find("Ore core");
                var to = core ? core.position : places[i].Spot.Position + Vector3.up * .5f;
                // In a wall the pickaxe may also land on the stone right beside the ore, it breaks all the same.
                if (Physics.Raycast(from, to - from, out var hit, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.distance < 2.25f &&
                    (hit.collider.GetComponentInParent<IOreDeposit>() != null || Player.OreDeposit.Near(hit.point) == (Component)rock)) shown++;
                else Step("  rock " + i + " at " + Text(to) + " is not in reach from " + Text(from));
            }
            Check(shown == places.Count, "day " + day + ": every rock is in reach of a pickaxe from its free side (" + shown + " of " + places.Count + ")");
            // Where the client digs: ores near the train that are quick to free.
            for (int i = 0; i < Digs; i++)
                Write("DIG " + i + " " + Numbers(places[i].Stand) + " " + Numbers(places[i].Spot.Position));
            // One rock of every few rooms, from near the train to the far end, for the pictures.
            var rooms = places.GroupBy(p => p.Spot.Room).Select(g => g.First()).ToList();
            for (int i = 0; i < Mathf.Min(Looks, rooms.Count); i++)
                Write("LOOK" + day + " " + i + " " + Numbers(rooms[i * rooms.Count / Mathf.Min(Looks, rooms.Count)].Spot.Position));
            Write("ROCKS " + day + " " + RockSum());
        }

        // ---------- the client ----------

        private IEnumerator OreClient()
        {
            Devices();
            Player.PlayerLook.Unattended = Application.isBatchMode;
            if (film != null) StartFilm();
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 30f, "the client stands in the lobby");
            if (failed) yield break;
            yield return SameRocks(1);
            if (failed) yield break;
            caption = "Digging the ores out";
            for (int i = 0; i < Digs; i++) yield return Dig(i);
            yield return DigWall();
            yield return CatchToss();
            caption = "Ores in other rooms";
            if (film != null || shots != null) for (int i = 0; i < Looks; i++) yield return Look(i);
            caption = "";
            Mark("digdone");
            if (failed) yield break;
            yield return Until(() => Marked("host", "sorted"), 30f, "day 1: the host has put the first ore into the train");
            if (failed) yield break;
            // The last ore goes home in the hands.
            yield return Hold(Digs - 1);
            yield return MapKeepsTheOre(Digs - 1);
            Seat(ClientSeat);
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !GameServices.World.CaveReady, Day.SecondsLeft + 120f, "day 1: home again");
            if (failed) yield break;
            yield return Wait(1.5f);
            Check(SelfAlive, "day 1: the client is alive");
            Check(Spawned<IOreDeposit>().Count == 0, "day 1: the client sees no rock in the lobby");
            Check(Thing(Read("host", "LOST")) == null, "day 1: the ore left in the cave is gone on the client");
            Check(Shown(Thing(Read("host", "KEPT"))) && Shown(Ore("square")), "day 1: the client sees the ore in the train and the one on the square");
            var held = Thing(Read("client", "DUG " + (Digs - 1)));
            Check(held && held.GetComponent<ICargo>().IsCarried, "day 1: the last ore is still in the client's hands");
            Mark("home1");
            StartCoroutine(ClientOnTheWay());
            yield return SameRocks(2);
            if (failed) yield break;
            Mark("same2");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !GameServices.World.CaveReady, 150f, "day 2: home again");
            yield return Wait(.8f);
            Check(Spawned<IOreDeposit>().Count == 0, "day 2: the client sees no rock in the lobby");
        }

        private IEnumerator SameRocks(int day)
        {
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 200f, "day " + day + ": the shift has begun");
            if (failed) yield break;
            yield return Frames(1f, "ores day " + day + ": the first second on the client, while the rocks appear");
            yield return Until(() => Read("host", "ROCKS " + day) != null, 25f, "day " + day + ": the host has counted its rocks");
            if (failed) yield break;
            string theirs = Read("host", "ROCKS " + day);
            yield return Wait(.5f);
            Check(RockSum() == theirs, "day " + day + ": both machines have the same rocks (" + RockSum() + " and " + theirs + ")");
            yield return Frames(4f, "ores day " + day + " on the client");
        }

        // The client stands before a rock and swings at the ore until it falls out.
        private IEnumerator Dig(int number)
        {
            string line = Read("host", "DIG " + number);
            if (line == null) yield break;
            string[] part = line.Split(' ');
            var stand = Parse(string.Join(" ", part.Take(3)));
            var rock = Parse(string.Join(" ", part.Skip(3)));
            var deposit = Spawned<IOreDeposit>().OrderBy(d => Vector3.Distance(((Component)d).transform.position, rock)).First();
            var body = GameServices.LocalBody;
            body.Teleport(stand + Vector3.up * .08f, 0f);
            yield return Wait(.5f);
            yield return Grab();
            LookAtOre(deposit);
            yield return Wait(.5f);
            if (number == 0) yield return Picture("ore_before");
            var before = new HashSet<ulong>(Spawned<ICargo>().Select(c => ((NetworkBehaviour)c).NetworkObjectId));
            int hits = 0;
            for (; hits < 25 && !deposit.Released; hits++)
            {
                yield return Grab();
                LookAtOre(deposit);
                yield return Click();
                yield return Wait(.8f);
                if (number == 0 && hits == 2) yield return Picture("ore_during");
            }
            yield return Wait(1f);
            var ore = Spawned<ICargo>().FirstOrDefault(c => !before.Contains(((NetworkBehaviour)c).NetworkObjectId));
            Check(deposit.Released && ore != null, "ore " + number + ": it fell out after " + hits + " swings");
            if (ore == null) yield break;
            if (number == 0)
            {
                LookAt(((Component)ore).transform.position);
                yield return Wait(.6f);
                yield return Picture("ore_after");
            }
            Step("measure ore " + number + ": type " + ore.OreTypeId + ", " + ore.WeightKg.ToString("0.0", Plain) + " kg, $" + ore.Value + " (in the rock $" + deposit.Value + ")");
            Write("DUG " + number + " " + ((NetworkBehaviour)ore).NetworkObjectId);
        }

        // A bare wall gives way too, but only a little, and the ore's stone was part of the same wall.
        private IEnumerator DigWall()
        {
            var world = GameServices.World;
            int before = world.WallDents;
            Check(before > 0, "the wall round the dug out ores is dented on the client (" + before + " dents)");
            var spot = world.WallSpots.FirstOrDefault(w => w.Normal.y < .3f && Spawned<IOreDeposit>().All(d => Vector3.Distance(((Component)d).transform.position, w.Position) > 2f) &&
                                                           world.CanDent(w.Position, w.Normal));
            if (spot.Normal == Vector3.zero)
            {
                Step("measure wall: no bare wall is free for the test");
                yield break;
            }
            var way = Vector3.ProjectOnPlane(spot.Normal, Vector3.up).normalized;
            GameServices.LocalBody.Teleport(spot.Position + way * 1.25f + Vector3.down * .9f, 0f);
            yield return Wait(.6f);
            yield return Grab();
            var face = world.WallFace(spot.Position, spot.Normal);
            LookAt(spot.Position);
            yield return Wait(.3f);
            yield return Picture("wall_before");
            // On rough rock the blows land beside each other, so it takes some more until the wall gives no further.
            int blows = 0;
            while (blows < 9 || blows < 24 && world.CanDent(spot.Position, spot.Normal))
            {
                blows++;
                yield return Grab();
                LookAt(spot.Position);
                yield return Click();
                yield return Wait(.8f);
            }
            float deep = Vector3.Dot(face - world.WallFace(spot.Position, spot.Normal), spot.Normal);
            int now = world.WallDents;
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nodig") >= 0)
            {
                Check(now == before && Mathf.Abs(deep) < .01f, "with digging switched off a bare wall stays as it is (" + (now - before) + " new dents)");
                Write("DENTS " + now);
                yield break;
            }
            Check(now > before, "a bare wall gives way (" + (now - before) + " dents)");
            Check(deep > .05f && deep < .5f && !world.CanDent(spot.Position, spot.Normal), blows + " blows went " + deep.ToString("0.00", Plain) + " m deep and no further");
            yield return Picture("wall_after");
            Write("DENTS " + now);
        }

        // The ore is a part of the rock with its own collider, called "Ore core".
        private static void LookAtOre(IOreDeposit deposit)
        {
            var root = ((Component)deposit).transform;
            var core = root.Find("Ore core");
            LookAt(core ? core.position : root.position + root.up * .3f);
        }

        private static void LookAt(Vector3 point)
        {
            var d = point - GameServices.LocalBody.Eyes.transform.position;
            GameServices.LocalBody.LookAt(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg);
        }

        // Stands a few metres in front of a rock, where it can be seen, and saves a picture.
        private IEnumerator Look(int number)
        {
            string line = Read("host", "LOOK1 " + number);
            if (line == null) yield break;
            var at = Parse(line);
            var deposit = Spawned<IOreDeposit>().OrderBy(d => Vector3.Distance(((Component)d).transform.position, at)).First();
            var rock = ((Component)deposit).transform;
            var front = Vector3.ProjectOnPlane(rock.up.y < .7f ? rock.up : rock.forward, Vector3.up).normalized;
            // Into the ore, not only up to it: in a wall it hardly stands out.
            var core = rock.Find("Ore core");
            var inside = rock.up.y < .7f ? (core ? core.position : rock.position) - rock.up * .1f : rock.position + rock.up * .3f;
            foreach (float away in new[] { 4.5f, 5.5f, 3.8f, 3.2f, 2.6f })
                foreach (float turn in new[] { 0f, 25f, -25f, 50f, -50f })
                {
                    var from = rock.position + Quaternion.AngleAxis(turn, Vector3.up) * front * away;
                    if (!Physics.Raycast(from + Vector3.up * 1.6f, Vector3.down, out var floor, 3.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    var eye = floor.point + Vector3.up * 1.65f;
                    if (Physics.CheckCapsule(floor.point + Vector3.up * .62f, floor.point + Vector3.up * 1.5f, .36f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                        !Physics.Linecast(eye, inside, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                        hit.collider.GetComponentInParent<IOreDeposit>() != deposit) continue;
                    GameServices.LocalBody.Teleport(floor.point + Vector3.up * .08f, 0f);
                    LookAtOre(deposit);
                    yield return Wait(.3f);
                    LookAtOre(deposit);
                    yield return Wait(1.2f);
                    yield return Snap("rock_" + number);
                    Step("rock " + number + ": " + deposit.OreTypeId + " at " + Text(rock.position) + " seen from " + away.ToString("0.0", Plain) + " m");
                    yield break;
                }
            Step("rock " + number + " at " + Text(rock.position) + ": no place to see it from a few metres");
        }

        private IEnumerator Hold(int number)
        {
            var thing = Thing(Read("client", "DUG " + number));
            if (!thing) yield break;
            var cargo = thing.GetComponent<ICargo>();
            var body = GameServices.LocalBody;
            for (int i = 0; i < 8 && !cargo.IsCarried; i++)
            {
                // An ore that fell out may have rolled away. Then the client says how it lies and goes to it.
                if (i == 3)
                {
                    var eye = body.Eyes.transform.position;
                    var to = thing.transform.position - eye;
                    bool seen = Physics.Raycast(eye, to, out var hit, to.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    Step("  ore " + number + " is not picked up yet: " + to.magnitude.ToString("0.00", Plain) + " m from the eyes at " + Text(thing.transform.position) +
                         ", first in the way: " + (seen ? hit.collider.name + " at " + hit.distance.ToString("0.00", Plain) + " m" : "nothing") +
                         ", ready: " + Ready(thing));
                    if (Beside(thing.transform.position, out var place)) body.Teleport(place, 0f);
                    else Step("  there is no place to stand beside it");
                    yield return Wait(.5f);
                }
                LookAt(thing.transform.position);
                yield return Wait(.3f);
                Self.GetComponent<MineYourBusiness.Player.PlayerInteractor>().GripLocked = true;
                yield return RightClick();
                yield return Wait(.6f);
            }
            Check(cargo.IsCarried, "ore " + number + ": the client picked it up");
        }

        // With the map open Q changes its floor, so it must not throw what the player holds, also not once the map is closed.
        private IEnumerator MapKeepsTheOre(int number)
        {
            var thing = Thing(Read("client", "DUG " + number));
            if (!thing) yield break;
            var cargo = thing.GetComponent<ICargo>();
            var body = GameServices.LocalBody;
            yield return Tap(Key.M);
            yield return Wait(.3f);
            Check(body.ThrowTaken, "map: M opens it");
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.Q));
            yield return Wait(.7f);
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Wait(.6f);
            Check(cargo.IsCarried, "map: Q does not throw the ore while the map is open");
            yield return Tap(Key.M);
            yield return Wait(.6f);
            Check(!body.ThrowTaken && cargo.IsCarried, "map: closed again, the ore is still in the hands");
        }

        // Whether the ore itself lets a player take it. Core does not know the ore class, so it asks by name.
        private static string Ready(NetworkObject thing)
        {
            var part = (Component)thing.GetComponent<ICargo>();
            return part.GetType().GetProperty("CanPickUp")?.GetValue(part)?.ToString() ?? "unknown";
        }

        // Free floor about a metre from a thing that lies in the cave.
        private static bool Beside(Vector3 thing, out Vector3 place)
        {
            place = default;
            for (int i = 0; i < 24; i++)
            {
                var from = thing + Quaternion.AngleAxis(i * 45f, Vector3.up) * Vector3.forward * (.9f + i / 8 * .3f);
                if (!Physics.Raycast(from + Vector3.up * 1.2f, Vector3.down, out var floor, 2.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    Physics.CheckCapsule(floor.point + Vector3.up * .62f, floor.point + Vector3.up * 1.5f, .36f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    Physics.Linecast(floor.point + Vector3.up * 1.65f, thing + Vector3.up * .25f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                place = floor.point + Vector3.up * .08f;
                return true;
            }
            return false;
        }

        private IEnumerator Picture(string name)
        {
            if (Application.isBatchMode) Render(Path.Combine(folder, name + ".png"));
            else ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return Wait(.3f);
        }

        // Without a window there is no screen to capture, so the eyes of the player draw one picture by hand.
        private static void Render(string file)
        {
            var eyes = LossNow && LossNow.Eye ? LossNow.Eye : GameServices.LocalBody?.Eyes; // the cutscene has a camera of its own
            if (!eyes) return;
            var target = RenderTexture.GetTemporary(1600, 900, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var old = eyes.targetTexture;
            eyes.targetTexture = target;
            eyes.Render();
            eyes.targetTexture = old;
            var active = RenderTexture.active;
            RenderTexture.active = target;
            var picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
            File.WriteAllBytes(file, picture.EncodeToPNG());
            Destroy(picture);
        }
    }
}
