using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MineYourBusiness.Monsters;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // The spider test of NetSmoke: two instances play two working days in a cave with a colony.
    //     -netsmoke host|client -day -spiders [-shift <seconds>] [-port <n>] [-out <folder>] [-shots <folder>] [-film <folder>]
    // Day 1: a colony instead of the monster, the same pits on both machines and none of them where it must not be.
    // The client walks into a pit with an ore in its hands: it is pulled in, comes out on the spot it was taken from,
    // on both screens, free to walk, with the ore lying in the cave and its slots as before. The venom takes health by
    // the number of fangs. The fangs sit on the surface of what is really seen, in every outfit. The client pulls one
    // out of its own arm, the host pulls one out of the client. Then the host is taken and the client helps it. Both go
    // home hurt: colony and venom stay behind. Day 2: a new colony; the host pulls the client out of the swarm in time; the train leaves while the client is in a pit.
    // The host cuts the shift short when its part is done, so a shift of 240 seconds does not make the run longer.
    public sealed partial class NetSmoke
    {
        private bool spiderRun;
        private long filmFrom;

        private static SpiderColony Colony => Spawned<SpiderColony>().FirstOrDefault();
        private static PlayerHealth Vital(Transform body) => body ? body.GetComponent<PlayerHealth>() : null;
        private static PlayerHealth Me => Vital(Self);
        private static ulong MyId => NetworkManager.Singleton.LocalClientId;
        private static int Fangs(ulong id) => Colony ? Colony.Wounds(id).Count : 0;

        private void Film(string text)
        {
            caption = text;
            filmFrom = FrameNow;
        }

        private void FilmEnd()
        {
            if (film != null && Host) Write("TAKE " + filmFrom + " " + FrameNow);
        }

        // The rest of the running shift, cut down. The clock of the shift is private, only a test may turn it.
        private static void EndShiftIn(float seconds)
        {
            var clock = typeof(DayManager).GetField("day", Inside).GetValue(Day);
            var value = clock.GetType().GetProperty("Value");
            object today = value.GetValue(clock);
            today.GetType().GetField("ShiftEnd").SetValue(today, NetworkManager.Singleton.ServerTime.Time + seconds);
            value.SetValue(clock, today);
        }

        // ---------- the host ----------

        private IEnumerator SpiderHost()
        {
            GameEvents.PlayerDied += info => deaths.Add(info);
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 90f, "the host sees 2 players and the day manager");
            if (failed) yield break;
            Check(!Colony && MonstersAlive() == 0, "spiders: nothing lives in the lobby");
            Lairs.AtOnce = true;    // this test is about the pits themselves, not about when they open

            // ---------- day 1 ----------
            yield return MonsterTrip(1);
            if (failed) yield break;
            yield return NewColony(1);
            if (failed) yield break;
            ulong first = Colony.NetworkObjectId;
            yield return Frames(4f, "spiders day 1 on the host, in the train");
            Check(SelfAlive && Other().IsAlive && Fangs(MyId) == 0 && Fangs(Other().ClientId) == 0, "spiders: nobody is touched in the train");

            // The client goes into a pit, with an ore in its hands.
            if (!PitWithApproach(out int pit, out var stand)) yield break;
            yield return SpawnOre("bait", stand + Vector3.up * .5f + Aside(stand, Colony.At(pit).Point) * .7f);
            var ore = Ore("bait");
            var watch = Beside(stand, Colony.At(pit).Point, 4.2f, 6.5f);
            StandAt(watch, stand);
            yield return Wait(1f);
            Write("HOLE " + pit + " " + Numbers(stand));
            yield return Witness("client");
            if (failed) yield break;
            Check(ore && ore.IsSpawned && !Hands(Other().Body).Holding, "pit: the ore the client carried lies in the cave, nobody holds it, " +
                Vector3.Distance(ore ? ore.transform.position : Vector3.zero, stand).ToString("0.0", Plain) + " m from where it was dropped");
            Check(Spawned<OreItem>().Count(o => o.NetworkObjectId == ore.NetworkObjectId) == 1, "pit: that ore is there once");
            yield return Until(() => Marked("client", "pulled"), 45f, "care: the client pulled a fang out of its own arm");
            if (failed) yield break;

            // The fangs in the client, seen by the host, in several outfits. Then the host helps.
            ulong patient = Other().ClientId;
            StandAt(InFront(Other().Body, 1.5f), Other().Body.position);
            yield return Wait(.6f);
            for (int i = 1; i <= Outfits; i++)
            {
                yield return Until(() => Marked("client", "outfit" + i), 15f, "care: the client wears outfit " + i);
                if (failed) yield break;
                yield return Wait(.7f);
                yield return SeeFangs(patient, i);
                Mark("saw" + i);
            }
            yield return Help(patient, "the host helps the client");
            Mark("helped");
            if (failed) yield break;

            // Now the host itself, with nothing in its hands.
            yield return Until(() => Marked("client", "watching"), 20f, "pit 2: the client watches");
            if (!PitWithApproach(out pit, out stand)) yield break;
            Write("HOSTPIT " + pit + " " + Numbers(Beside(stand, Colony.At(pit).Point, 4.2f, 6.5f)) + " " + Numbers(stand));
            yield return Until(() => Marked("client", "ready2"), 20f, "pit 2: the client stands near by");
            yield return GoIntoPit(pit, stand, null);
            if (failed) yield break;
            LookAt(Other().Body.position + Vector3.up * 1.4f);
            Mark("needhelp");
            yield return Until(() => Marked("client", "helpedhost"), 30f, "care: the client helped the host");
            if (failed) yield break;

            // Home, both hurt.
            Check(Seat(HostSeat), "home: the host is in the train");
            yield return Until(() => Marked("client", "seated"), 15f, "home: the client is in the train");
            yield return Wait(1f);
            Step("home: fangs in the host " + Fangs(MyId) + ", in the client " + Fangs(patient));
            Check(Fangs(MyId) > 0, "home: the host still has fangs in it when the train leaves (" + Fangs(MyId) + ")");
            EndShiftIn(2.5f);
            yield return HomeHurt(1);
            if (failed) yield break;
            Check(deaths.Count == 0 && Players == 2 && Other().IsAlive, "home: both came home alive (" + deaths.Count + " deaths)");
            // The keeper gives the things of the lobby back in the frame after the train has stopped.
            yield return Until(() => Keeper && Keeper.Stowed <= 1, 3f, "home: nothing of the colony is kept with the cargo");
            if (failed) yield break;
            yield return Until(() => Marked("client", "home1"), 25f, "home: the client looked too");

            // ---------- day 2 ----------
            yield return MonsterTrip(2);
            if (failed) yield break;
            yield return NewColony(2);
            if (failed) yield break;
            Check(Colony.NetworkObjectId != first, "day 2: another colony, not yesterday's");
            Check(Fangs(MyId) == 0 && Fangs(patient) == 0, "day 2: yesterday's fangs are gone");
            // The host pulls the client out of the swarm before it goes under.
            if (!PitWithApproach(out pit, out stand)) yield break;
            Write("SAVEPIT " + pit + " " + Numbers(stand) + " " + Numbers(Beside(stand, Colony.At(pit).Point, 4.2f, 6.5f)));
            yield return PullOut(pit);
            if (failed) yield break;
            // A rescued player is left alone for a while, and a pit takes whoever else stands close. So the host steps
            // back and waits that long before the client goes to a pit again.
            StandAt(Beside(stand, Colony.At(pit).Point, 4.2f, 6.5f), Colony.At(pit).Point);
            yield return Wait(Resources.Load<CaveEncounterSettings>("CaveEncounterSettings").scatterSeconds + 1f);
            // The colony is taken away while a pit holds the client, as when a trip is called off.
            if (!PitWithApproach(out pit, out stand)) yield break;
            Write("LATEPIT 1 " + pit + " " + Numbers(stand));
            var victim = Vital(Other().Body);
            yield return Taken(pit, () => victim.Grabbed && victim.GripAge > 2.6f, 30f, "gone: a pit has the client");
            if (failed) yield break;
            var lairs = Lairs;
            typeof(CaveMonster).GetMethod("Clear", Inside).Invoke(lairs, null);
            yield return Wait(.4f);
            Check(!Colony && !victim.Grabbed && Other().IsAlive, "gone: the colony was taken away and let the client go, alive");
            yield return Until(() => Marked("client", "freed"), 15f, "gone: the client looked at itself");
            typeof(CaveMonster).GetMethod("Put", Inside).Invoke(lairs, new[] { ((IList)typeof(CaveMonster).GetField("visits", Inside).GetValue(lairs))[0], true });
            yield return NewColony(3);
            if (failed) yield break;

            // The doors close while a pit holds the client: it is not on the train, so it dies with the others left behind.
            if (!PitWithApproach(out pit, out stand)) yield break;
            // The host went out to the pit for the rescue. Only the client is to be left behind.
            Check(Seat(HostSeat), "late: the host is back in the train");
            Write("LATEPIT 2 " + pit + " " + Numbers(stand));
            yield return Taken(pit, () => victim.Grabbed, 25f, "late: a pit has the client");
            if (failed) yield break;
            EndShiftIn(.6f);
            yield return Until(() => Stage(TrainStage.Leaving, false), 12f, "late: the train leaves");
            yield return Wait(.3f);
            Check(!Colony && !victim.Grabbed && !Other().IsAlive, "late: the colony is gone, nobody is held, the client was left behind");
            Check(deaths.Count == 1 && deaths[0].Cause == DeathCause.LeftBehind, "late: one death, of being left behind (" + string.Join(" ", deaths.Select(d => d.Cause)) + ")");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby(), 90f, "late: the train is home");
            if (failed) yield break;
            yield return Wait(1f);
            Check(SelfAlive && Other().IsAlive && !Colony, "late: the host is home, so the client that was left behind lives again");
            yield return Until(() => Marked("client", "end"), 20f, "late: the client looked too");
            Step("the host quits now");
        }

        // The colony of this shift: that it is one, how many pits, and that none lies where it must not.
        private IEnumerator NewColony(int day)
        {
            yield return Until(() => Colony, 12f, "day " + day + ": the colony moved in after the ores stood");
            if (failed) yield break;
            var colony = Colony;
            var rules = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            Check(Spawned<SpiderColony>().Count == 1 && MonstersAlive() == 0, "day " + day + ": one encounter in the cave, a colony and no monster");
            Check(Veins && Veins.Placed, "day " + day + ": the ores stood before the spiders came (" + Spawned<IOreDeposit>().Count + " rocks)");
            Check(colony.Count >= rules.minPits && colony.Count <= rules.maxPits, "day " + day + ": " + colony.Count + " pits");
            var cave = ((CaveTest.NetWorld)GameServices.World).Cave;
            float stop = float.MaxValue, rail = float.MaxValue;
            for (int i = 0; i < colony.Count; i++)
            {
                var at = colony.At(i).Point;
                stop = Mathf.Min(stop, Vector3.Distance(at, cave.spawn));
                foreach (var sleeper in cave.track) rail = Mathf.Min(rail, Vector3.Distance(at, sleeper));
                Check(cave.cave.RoomAt(at) != cave.cave.station && !cave.cave.NearRail(at, 5f), "day " + day + ": pit " + i + " at " + Text(at) + " is not at the train stop");
            }
            Check(stop >= 14f && rail > 2.5f, "day " + day + ": the nearest pit is " + stop.ToString("0.0", Plain) + " m from the train stop" +
                (cave.track.Count > 0 ? " and " + rail.ToString("0.0", Plain) + " m from the cart rails" : ""));
            Write("PITS " + day + " " + PitList());
        }

        private static string PitList()
        {
            var colony = Colony;
            return colony ? string.Join(";", Enumerable.Range(0, colony.Count).Select(i => Numbers(colony.At(i).Point).Replace(' ', ','))) : "none";
        }

        // ---------- the client ----------

        private IEnumerator SpiderClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 30f, "the client stands in the lobby and sees 2 players");
            if (failed) yield break;
            string look = CaveTest.MinerLook.Saved;
            yield return SeeColony(1);
            if (failed) yield break;

            yield return Until(() => Read("host", "HOLE") != null, 40f, "pit: the host says where");
            if (failed) yield break;
            ReadPlace("HOLE", out int pit, out var stand);
            yield return GoIntoPit(pit, stand, Ore("bait"));
            if (failed) yield break;

            // Its own fang.
            yield return PullOwn();
            Mark("pulled");
            if (failed) yield break;
            for (int i = 1; i <= Outfits; i++)
            {
                CaveTest.MinerLook.Try(CaveTest.MinerLook.Preset(i));
                yield return Wait(.5f);
                yield return OwnArm(i);
                GameServices.LocalBody.LookAt(Self.eulerAngles.y, 0f);
                Mark("outfit" + i);
                yield return Until(() => Marked("host", "saw" + i), 15f, "care: the host looked at outfit " + i);
                if (failed) yield break;
            }
            CaveTest.MinerLook.Try(look);
            yield return Until(() => Marked("host", "helped"), 25f, "care: the host is done");
            if (failed) yield break;

            // The host is taken, this side watches and helps.
            Mark("watching");
            yield return Until(() => Read("host", "HOSTPIT") != null, 20f, "pit 2: the host says where");
            if (failed) yield break;
            string[] part = Read("host", "HOSTPIT").Split(' ');
            var watch = Parse(part[1] + " " + part[2] + " " + part[3]);
            var there = Parse(part[4] + " " + part[5] + " " + part[6]);
            StandAt(watch, there);
            yield return Wait(.6f);
            Mark("ready2");
            yield return Witness("host");
            if (failed) yield break;
            yield return Until(() => Marked("host", "needhelp"), 25f, "care: the host waits for help");
            StandAt(InFront(Other().Body, 1.5f), Other().Body.position);
            yield return Wait(.6f);
            yield return Help(Other().ClientId, "the client helps the host");
            Mark("helpedhost");
            if (failed) yield break;
            Check(Seat(ClientSeat), "home: the client is in the train");
            yield return Wait(.5f);
            Mark("seated");
            yield return HomeHurt(1);
            Mark("home1");
            if (failed) yield break;

            // ---------- day 2 ----------
            yield return SeeColony(2);
            if (failed) yield break;
            yield return PulledOut();
            if (failed) yield break;
            yield return IntoLatePit(1);
            if (failed) yield break;
            var from = Colony.At(int.Parse(Read("host", "LATEPIT 1").Split(' ')[0], Plain)).From;
            yield return Until(() => !Me.Grabbed && !Colony, 10f, "gone: the pit let go, there is no colony any more");
            yield return Wait(.6f);
            float off = Vector3.Distance(Self.position, from);
            Check(SelfAlive && off < .3f && Self.GetComponent<CharacterController>().enabled && !Me.Busy, "gone: the client stands where it was taken from, free (" + off.ToString("0.00", Plain) + " m off)");
            yield return NotDark("gone: it sees again");
            CheckOwnArms();
            Check(FindObjectsByType<SpiderColony>(FindObjectsSortMode.None).Length == 0, "gone: nothing of the colony is left here");
            Mark("freed");
            yield return IntoLatePit(2);
            if (failed) yield break;
            yield return Until(() => !SelfAlive, 15f, "late: the train left without it, so it is dead");
            yield return Wait(5f);
            yield return NotDark("late: the dead client watches, it is not left in the dark");
            yield return Snap("spiders_07_left_behind");
            yield return Until(() => Stage(TrainStage.Waiting, false) && InLobby() && !GameServices.World.CaveReady, 90f, "late: the client's machine is home");
            yield return Wait(1f);
            Check(!Colony, "late: no colony in the lobby");
            Mark("end");
        }

        // The host: the swarm drags the client over the ground, the host stands beside it, aims at its chest and holds the key.
        private IEnumerator PullOut(int pit)
        {
            Film("Hold X to pull your mate out");
            yield return Grab();
            var rules = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            var victim = Vital(Other().Body);
            int healthy = victim.Health;
            yield return Taken(pit, () => victim.Grabbed, 30f, "rescue: the swarm has the client");
            if (failed) yield break;
            var key = CaveTest.Binds.Of(Key.X);
            var hole = Colony.At(pit).Point;
            var from = Colony.At(pit).From;
            var middle = Vector3.Lerp(from, hole, .4f);
            // Beside the drag, close enough to reach the chest all the way.
            var side = Aside(from, hole);
            Vector3 place = default;
            bool found = false;
            foreach (float r in new[] { 1.3f, 1.1f, 1.6f, .9f })
                foreach (float sign in new[] { 1f, -1f })
                    if (!found && Ground(middle + side * (sign * r), from.y, .5f, out var floor))
                    {
                        place = floor;
                        found = true;
                    }
            Check(found, "rescue: there is room beside the client");
            if (!found) yield break;
            StandAt(place, middle);
            Pressed(CaveTest.Binds.Name(Key.X));
            float began = Time.realtimeSinceStartup, whole = rules.pullSeconds + rules.extraDragSeconds;
            bool aimed = false, shot = false, saved = false;
            while (victim.Grabbed && Time.realtimeSinceStartup - began < whole + 6f)
            {
                LookAt(victim.SwarmMotion.At(0f, 1.08f, .16f));
                aimed |= Colony.Focused >= 0;
                saved |= Colony.At(pit).Timing.Saved;
                Buttons(false, false, key);
                if (!shot && Colony.Pulling)
                {
                    shot = true;
                    if (shots != null) PitPicture("spiders_08_rescue");
                }
                yield return null;
            }
            Buttons(false);
            Check(aimed, "rescue: the prompt aimed at the client");
            Check(saved, "rescue: holding " + CaveTest.Binds.Name(Key.X) + " pulled it out after " + (Time.realtimeSinceStartup - began).ToString("0.0", Plain) + " s");
            yield return Wait(.4f);
            Check(!victim.Grabbed && Other().IsAlive && victim.Health == healthy && Fangs(Other().ClientId) == 0, "rescue: the client is free, not hurt, without fangs");
            FilmEnd();
            yield return Until(() => Marked("client", "rescued"), 15f, "rescue: the client looked at itself");
        }

        // The client in that: no dark, no fangs, it stands where it was taken from.
        private IEnumerator PulledOut()
        {
            yield return Until(() => Read("host", "SAVEPIT") != null, 40f, "rescue: the host says where");
            if (failed) yield break;
            ReadPlace("SAVEPIT", out int pit, out var stand);
            string[] part = Read("host", "SAVEPIT").Split(' ');
            var away = Parse(part[4] + " " + part[5] + " " + part[6]);
            StandAt(stand, Colony.At(pit).Point);
            yield return Wait(.6f);
            yield return Grab();
            yield return WalkIn(pit, false, "rescue: the swarm has this player");
            if (failed) yield break;
            var from = Colony.At(pit).From;
            yield return Until(() => !Me.Grabbed, 12f, "rescue: it let go");
            yield return Wait(.4f);
            float off = Vector3.Distance(Self.position, from);
            Check(SelfAlive && off < .4f && Fangs(MyId) == 0 && Self.GetComponent<CharacterController>().enabled && !Me.Busy,
                "rescue: it stands where it was taken from, free and without fangs (" + off.ToString("0.00", Plain) + " m off)");
            yield return NotDark("rescue: it sees");
            CheckOwnArms();
            // Before the swarm may come again.
            StandAt(away, stand);
            Mark("rescued");
        }

        // Walks over a pit with the keyboard until it takes this player. A chase can be given up on rough ground, so who
        // was let past turns round and walks over it again; the log says so, and the host says why (Taken).
        private IEnumerator WalkIn(int pit, bool grip, string what)
        {
            var hole = Colony.At(pit).Point;
            bool over = false;
            int passes = 0;
            for (float end = Time.realtimeSinceStartup + 14f; !Me.Grabbed && Time.realtimeSinceStartup < end;)
            {
                float far = Flat(Self.position, hole);
                over |= far < 1f;
                if (over && far > 2.2f)
                {
                    over = false;
                    passes++;
                    Step("NOT TAKEN: walked over pit " + pit + " at " + Text(hole) + ", pass " + passes + ", now at " + Text(Self.position));
                    Buttons(grip);
                    yield return Wait(1f);
                    var back = hole - Self.position;
                    GameServices.LocalBody.LookAt(Mathf.Atan2(back.x, back.z) * Mathf.Rad2Deg, 0f);
                }
                Buttons(grip, false, Key.W);
                yield return null;
            }
            Buttons(false);
            if (!Me.Grabbed) Step("NOT TAKEN: pit " + pit + " at " + Text(hole) + ", this player stands at " + Text(Self.position));
            yield return Until(() => Me.Grabbed, .5f, what);
        }

        // The host waits until a pit has the client. Near the pit the log follows what the pit does and why.
        private IEnumerator Taken(int pit, Func<bool> has, float seconds, string what)
        {
            string last = null;
            for (float end = Time.realtimeSinceStartup + seconds; !has() && Time.realtimeSinceStartup < end;)
            {
                if (Colony && Other() != null && Vector3.Distance(Other().Body.position, Colony.At(pit).Point) < 4.5f)
                {
                    string now = Colony.Obstacle(pit, Other()) + "; last retreat " + Colony.LastRetreat;
                    if (now != last) Step("pit " + pit + " at " + Text(Colony.At(pit).Point) + ", client at " + Text(Other().Body.position) + ": " + now);
                    last = now;
                }
                yield return null;
            }
            yield return Until(has, .5f, what);
        }

        private IEnumerator IntoLatePit(int number)
        {
            yield return Until(() => Read("host", "LATEPIT " + number) != null, 40f, "late: the host says where, pit " + number);
            if (failed) yield break;
            yield return Until(() => Colony, 5f, "late: there is a colony");
            if (failed) yield break;
            ReadPlace("LATEPIT " + number, out int pit, out var stand);
            StandAt(stand, Colony.At(pit).Point);
            yield return Wait(.6f);
            yield return Grab();
            yield return WalkIn(pit, false, "late: the pit has the client");
        }

        // The window shows something.
        private IEnumerator NotDark(string what)
        {
            if (Application.isBatchMode)
            {
                Step("not checked without a window: " + what);
                yield break;
            }
            yield return new WaitForEndOfFrame();
            float light = Brightest();
            if (light <= .06f)
            {
                var eye = Camera.main ? Camera.main.transform : null;
                Step("dark: camera " + (eye ? Text(eye.position) + " under " + (eye.parent ? eye.parent.name : "nothing") : "none") + ", others at " + (Other() != null ? Text(Other().Body.position) : "-") + ", touching " +
                     (eye ? string.Join(", ", Physics.OverlapSphere(eye.position, .2f).Select(c => c.name)) : ""));
                PitPicture("dark");
            }
            Check(light > .06f, what + " (brightest point " + light.ToString("0.00", Plain) + ")");
        }

        // A picture in the middle of something, without the wait of Snap.
        private void PitPicture(string name)
        {
            System.IO.Directory.CreateDirectory(shots);
            string file = System.IO.Path.Combine(shots, name + ".png");
            if (Application.isBatchMode) Render(file);
            else ScreenCapture.CaptureScreenshot(file);
        }

        // The brightest of some points of the picture, away from the boxes at its edges.
        private static float Brightest()
        {
            var picture = ScreenCapture.CaptureScreenshotAsTexture();
            float light = 0f;
            for (int x = 1; x < 16; x++)
                for (int y = 3; y < 13; y++) light = Mathf.Max(light, picture.GetPixel(picture.width * x / 16, picture.height * y / 16).maxColorComponent);
            Destroy(picture);
            return light;
        }

        // Rides along and compares the pits with the host's.
        private IEnumerator SeeColony(int day)
        {
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 200f, "day " + day + ": the client rode to the cave");
            if (failed) yield break;
            yield return Until(() => Read("host", "PITS " + day) != null && Colony, 25f, "day " + day + ": the colony exists on the client");
            if (failed) yield break;
            yield return Wait(.5f);
            Check(PitList() == Read("host", "PITS " + day), "day " + day + ": the client has the same pits (" + PitList() + ")");
            Check(MonstersAlive() == 0 && Spawned<SpiderColony>().Count == 1, "day " + day + ": no monster beside the colony on the client");
        }

        private void ReadPlace(string key, out int pit, out Vector3 stand)
        {
            string[] part = Read("host", key).Split(' ');
            pit = int.Parse(part[0], Plain);
            stand = Parse(part[1] + " " + part[2] + " " + part[3]);
        }

        // ---------- pieces both sides play ----------

        private const int Outfits = 4;
        private const float Approach = 3.3f;     // outside CaveEncounterSettings.grabRadius, or the swarm comes too early

        private static Vector3 Aside(Vector3 from, Vector3 to) => Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(to - from, Vector3.up).normalized);

        // Floor a player can stand on near a height, or false.
        private static bool Ground(Vector3 at, float height, float tolerance, out Vector3 floor)
        {
            floor = default;
            if (!Physics.Raycast(new Vector3(at.x, height + 1.6f, at.z), Vector3.down, out var hit, 3.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                hit.normal.y < .8f || Mathf.Abs(hit.point.y - height) > tolerance || hit.collider is CharacterController) return false;
            floor = hit.point;
            return !Physics.CheckCapsule(floor + Vector3.up * .55f, floor + Vector3.up * 1.45f, .34f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        // A waiting pit and a place from which it can be walked into in a straight line. The place is on the side the other
        // player comes from: on this machine it glides to where it was put, and on its way it must not pass over the pit.
        private bool PitWithApproach(out int pit, out Vector3 stand)
        {
            var colony = Colony;
            stand = default;
            for (pit = 0; pit < colony.Count; pit++)
            {
                if (colony.At(pit).Active) continue;
                var hole = colony.At(pit).Point;
                var here = Vector3.ProjectOnPlane(Other().Body.position - hole, Vector3.up).normalized;
                for (int i = 0; i < 24; i++)
                {
                    var way = Quaternion.Euler(0f, (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 15f, 0f) * here;
                    if (!Ground(hole + way * Approach, hole.y, .35f, out stand)) continue;
                    bool free = true;
                    for (float r = 1.3f; r < Approach && free; r += .3f) free = Ground(hole + way * r, hole.y, .35f, out _);
                    if (free) return true;
                }
            }
            failed = true;
            Fail("pit: no waiting pit has a free way of " + Approach.ToString(Plain) + " m to it");
            return false;
        }

        // Somewhere to watch a place from, off the line between it and the pit and out of the reach of every pit.
        private static Vector3 Beside(Vector3 stand, Vector3 hole, float nearest, float farthest)
        {
            var colony = Colony;
            var eye = stand + Vector3.up * 1.2f;
            for (float r = nearest; r <= farthest; r += .5f)
                for (int i = 0; i < 24; i++)
                {
                    var at = stand + Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward * r;
                    if (!Ground(at, stand.y, 1.2f, out var floor)) continue;
                    if (Enumerable.Range(0, colony.Count).Any(p => Vector3.Distance(colony.At(p).Point, floor) < 3.1f)) continue;
                    if (Physics.Linecast(floor + Vector3.up * 1.6f, eye, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.Linecast(floor + Vector3.up * 1.6f, hole + Vector3.up * .5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    return floor;
                }
            return GameServices.World.CaveSpots.OrderBy(s => Mathf.Abs(Vector3.Distance(s.Position, stand) - nearest)).First().Position;
        }

        // Free floor near the front of a player who stands.
        private static Vector3 InFront(Transform body, float metres)
        {
            var colony = Colony;
            for (int i = 0; i < 24; i++)
            {
                var way = Quaternion.Euler(0f, (i % 2 == 0 ? 1 : -1) * (i + 1) / 2 * 15f, 0f) * body.forward;
                if (!Ground(body.position + way * metres, body.position.y, .5f, out var floor)) continue;
                if (Enumerable.Range(0, colony.Count).Any(p => !colony.At(p).Done && Vector3.Distance(colony.At(p).Point, floor) < 3.1f)) continue;
                return floor;
            }
            return body.position + body.forward * metres;
        }

        // The one who is taken: walks into the pit with its own keyboard, is gone, and stands where it was.
        private IEnumerator GoIntoPit(int pit, Vector3 stand, NetworkObject ore)
        {
            var colony = Colony;
            var rules = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            // Two are alive, so the drag over the ground is longer: time for a mate to help.
            float pull = rules.pullSeconds + rules.extraDragSeconds, whole = pull + rules.darknessSeconds + rules.ejectSeconds;
            Film("The pit takes a miner");
            StandAt(stand, colony.At(pit).Point);
            yield return Wait(.8f);
            yield return Grab();
            if (ore)
            {
                LookAt(ore.transform.position);
                yield return Wait(.4f);
                Buttons(true);
                yield return Until(() => HasInHand(ore), 4f, "pit: the client holds an ore");
                if (failed) yield break;
                LookAt(colony.At(pit).Point + Vector3.up * 1.2f);
                yield return Wait(.5f);
            }
            string slots = Slots(Hands(Self));
            int health = Health(), had = Fangs(MyId);
            yield return Snap("spiders_01_before_" + mode);
            yield return WalkIn(pit, ore, "pit: walking up to it, this player was taken");
            if (failed) yield break;
            float began = Time.realtimeSinceStartup;
            var from = colony.At(pit).From;
            float deepest = 0f;
            bool shot = false, dark = false;
            while (Me.Grabbed && Time.realtimeSinceStartup - began < whole + 3f)
            {
                deepest = Mathf.Max(deepest, from.y - Self.position.y);
                float age = Time.realtimeSinceStartup - began;
                if (!shot && age > pull * .5f)
                {
                    shot = true;
                    if (shots != null) PitPicture("spiders_02_pull_" + mode);
                }
                // The dark lies over the whole window, a camera alone does not see it, so this needs a window.
                if (!dark && !Application.isBatchMode && age > pull + rules.darknessSeconds * .5f)
                {
                    dark = true;
                    yield return new WaitForEndOfFrame();
                    float light = Brightest();
                    Check(light < .03f, "pit: inside it is dark, brightest point " + light.ToString("0.000", Plain));
                }
                yield return null;
            }
            float took = Time.realtimeSinceStartup - began;
            Check(!Me.Grabbed && Mathf.Abs(took - whole) < .7f, "pit: let go after " + took.ToString("0.0", Plain) + " s (settings " + whole.ToString("0.0", Plain) + ")");
            Check(deepest > 1.5f, "pit: this player was " + deepest.ToString("0.0", Plain) + " m under the floor");
            yield return Until(() => Me.Tumbling, 1f, "pit: it is thrown out as a ragdoll");
            yield return Until(() => !Me.Tumbling, 14f, "pit: it gets up again");
            if (failed) yield break;
            yield return Wait(.6f);
            float off = Vector3.Distance(Self.position, from);
            Check(off < 3.5f && Mathf.Abs(Self.position.y - from.y) < 1.2f, "pit: it stands near the place it was taken from, " + off.ToString("0.00", Plain) + " m off");
            Write("BACK " + mode + " " + Numbers(Self.position) + " " + Fangs(MyId));
            Check(Self.GetComponent<CharacterController>().enabled && !Me.Busy && !GameServices.LocalBody.InputLocked && Self.GetComponentsInChildren<Camera>().Count(c => c.enabled && c == GameServices.LocalBody.Eyes) == 1,
                "pit: the body, the controls and the eyes work again");
            Check(!Hands(Self).Holding && Slots(Hands(Self)) == slots, "pit: empty hands, the slots are as before (" + slots + ")");
            CheckOwnArms();
            int bites = Fangs(MyId) - had;
            Check(bites >= 2 && bites <= 5, "pit: " + bites + " fangs stayed in this player");
            FilmEnd();
            yield return Until(() => Marked(OtherRole, "sawback_" + mode), 15f, "pit: the other side looked at it");

            // Walks a little with the keyboard, away from the pit, and back.
            yield return Grab();
            var away = Self.position - colony.At(pit).Point;
            GameServices.LocalBody.LookAt(Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg, 0f);
            yield return Wait(.2f);
            var start = Self.position;
            Buttons(false, false, Key.W);
            yield return Wait(.45f);
            Buttons(false);
            yield return Wait(.3f);
            Check(Flat(Self.position, start) > .4f, "pit: it walks with its own keys again (" + Flat(Self.position, start).ToString("0.0", Plain) + " m)");

            // The venom, by the number of fangs, in whole bites.
            int before = Health(), count = Fangs(MyId);
            yield return Wait(rules.venomInterval * 2f + .3f);
            int lost = before - Health();
            Check(count > 0 && lost >= count && lost <= count * 3 && lost % count == 0,
                "venom: " + count + " fangs took " + lost + " health in " + (rules.venomInterval * 2f).ToString("0", Plain) + " s (health " + health + " before the pit, " + Health() + " now)");
        }

        private static string Slots(PlayerCarry carry)
        {
            string line = "slot " + (carry.ActiveSlot + 1) + ":";
            for (int i = 0; i < PlayerCarry.SlotCount; i++) line += carry.IsBuiltIn(i) ? " pickaxe" : carry.InSlot(i) is { } item ? " " + item.NetworkObject.NetworkObjectId : " -";
            return line;
        }

        // The one who watches: the other goes under, comes back to the same spot, is drawn once and stands free.
        private IEnumerator Witness(string role)
        {
            Film("The other one watches");
            var other = Other().Body;
            var health = Vital(other);
            yield return Until(() => health.Grabbed, 30f, "watch: the pit takes the " + role);
            if (failed) yield break;
            float top = other.position.y, deepest = 0f, began = Time.realtimeSinceStartup;
            bool shot = false;
            while (health.Grabbed)
            {
                deepest = Mathf.Max(deepest, top - other.position.y);
                LookAt(Vector3.Lerp(other.position, new Vector3(other.position.x, top, other.position.z), .7f) + Vector3.up * .8f);
                if (!shot && Time.realtimeSinceStartup - began > 2f)
                {
                    shot = true;
                    if (shots != null) PitPicture("spiders_03_watched_" + role);
                }
                yield return null;
            }
            Check(deepest > 1.5f, "watch: here too the " + role + " went " + deepest.ToString("0.0", Plain) + " m under");
            yield return Until(() => Read(role, "BACK " + role) != null, 20f, "watch: the " + role + " says where it stands");
            if (failed) yield break;
            string[] part = Read(role, "BACK " + role).Split(' ');
            var there = Parse(part[0] + " " + part[1] + " " + part[2]);
            float off = Vector3.Distance(other.position, there);
            Check(off < .2f, "watch: both screens have the " + role + " at the same spot, " + off.ToString("0.00", Plain) + " m apart");
            Check(OtherMiner.Shown && other.GetComponentsInChildren<CaveTest.Miner>().Length == 1, "watch: the " + role + " is drawn, and once");
            HiddenBlocks();
            Check(Fangs(Other().ClientId).ToString(Plain) == part[3], "watch: both sides count " + part[3] + " fangs in the " + role);
            FilmEnd();
            Mark("sawback_" + role);
        }

        // The fangs of the other player on this screen: each on its clothes or skin, close to its body.
        private IEnumerator SeeFangs(ulong id, int outfit)
        {
            var body = Other().Body;
            LookAt(body.position + Vector3.up * .8f);
            yield return Wait(.5f);
            string line = "";
            bool right = true;
            var skin = new MinerSkin(OtherMiner.Body);
            for (int slot = 0; slot < 5; slot++)
            {
                if (Colony.Wounds(id).At(slot) == 0) continue;
                bool drawn = Colony.TryFang(id, slot, out var at, out bool onMiner);
                float far = drawn && onMiner ? Gap(skin, at, body) : 99f;
                right &= far < .05f;
                line += " " + slot + ":" + (drawn ? onMiner ? (far * 100f).ToString("0.0", Plain) + "cm" : "not on the miner" : "not drawn");
            }
            Check(right && line != "", "fangs: outfit " + outfit + ", every fang sits on what is seen of the client:" + line);
            yield return Snap("spiders_05_outfit_" + outfit);
        }

        // How far a point is from the drawn surface of a miner, measured along a few rays through it.
        private static float Gap(MinerSkin skin, Vector3 point, Transform body)
        {
            float least = 99f;
            foreach (var way in new[] { body.forward, -body.forward, body.right, -body.right, Vector3.up, Vector3.down })
            {
                var hit = skin.Hit(point - way * .15f, way, .4f);
                if (hit.Found) least = Mathf.Min(least, Vector3.Distance(hit.World, point));
            }
            return least;
        }

        // Looks down at the own forearm: the fangs are on it, and each is met at its own angle.
        private IEnumerator OwnArm(int outfit)
        {
            string line = "";
            bool right = true;
            float yaw = Self.eulerAngles.y;
            for (int slot = 0; slot < 5; slot++)
            {
                if (Colony.Wounds(MyId).At(slot) == 0) continue;
                GameServices.LocalBody.LookAt(yaw, FangView.Angle(slot));
                yield return Wait(line == "" ? .8f : .25f);
                bool drawn = Colony.TryFang(MyId, slot, out var at, out bool onMiner);
                var eye = GameServices.LocalBody.Eyes.transform;
                float miss = drawn ? Vector3.Angle(eye.forward, at - eye.position) : 99f;
                right &= drawn && onMiner && miss < 3f && Colony.Focused == slot;
                line += " " + slot + ":" + (drawn ? onMiner ? miss.ToString("0.0", Plain) + " deg" : "not on the arm" : "not drawn");
                if (outfit <= Outfits && line.Count(c => c == ':') == 1) yield return Snap("spiders_04_own_arm_" + outfit);
            }
            Check(right && line != "", "fangs: outfit " + outfit + ", the own fangs sit on the arm in front of the eyes:" + line);
        }

        // Pulls one fang out of the own arm by holding the key.
        private IEnumerator PullOwn()
        {
            Film("Look down at your arm and hold X");
            yield return OwnArm(0);
            int slot = Enumerable.Range(0, 5).First(i => Colony.Wounds(MyId).At(i) > 0), had = Fangs(MyId);
            GameServices.LocalBody.LookAt(Self.eulerAngles.y, FangView.Angle(slot));
            yield return Wait(.5f);
            var rules = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            var key = CaveTest.Binds.Of(Key.X);
            Pressed(CaveTest.Binds.Name(Key.X));
            // Let go too early: nothing happens.
            Buttons(false, false, key);
            yield return Wait(rules.selfSeconds * .5f);
            Check(Colony.Pulling, "care: the client is pulling");
            yield return Snap("spiders_04_own_pull");
            Buttons(false);
            yield return Wait(.6f);
            Check(Fangs(MyId) == had, "care: letting go too early leaves the fang in");
            float began = Time.realtimeSinceStartup;
            Buttons(false, false, key);
            // The aim drifts to the place of the next fang: the hold stays with the one it began with.
            yield return Wait(rules.selfSeconds * .3f);
            GameServices.LocalBody.LookAt(Self.eulerAngles.y, FangView.Angle(slot) + (slot == 4 ? -8f : 8f));
            yield return Wait(.3f);
            Check(Colony.Pulling && Colony.Focused == slot, "care: the hold keeps its fang when the aim drifts (" + Colony.Focused + ", wanted " + slot + ")");
            yield return Until(() => Fangs(MyId) < had, rules.selfSeconds + 2f, "care: holding " + CaveTest.Binds.Name(Key.X) + " pulled a fang out");
            float took = Time.realtimeSinceStartup - began;
            Buttons(false);
            Check(Fangs(MyId) == had - 1 && took > rules.selfSeconds - .15f, "care: one fang less after " + took.ToString("0.0", Plain) + " s (" + had + " to " + Fangs(MyId) + ")");
            FilmEnd();
        }

        // Aims at a fang in the other player and holds the key.
        private IEnumerator Help(ulong id, string what)
        {
            Film("Help your mate: it is faster");
            yield return Grab();
            var rules = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            int had = Fangs(id);
            Check(had > 0, "care: there is a fang to pull (" + had + ")");
            if (had == 0) yield break;
            int slot = -1;
            for (int i = 4; i >= 0 && slot < 0; i--) if (Colony.Wounds(id).At(i) > 0) slot = i;
            for (float end = Time.realtimeSinceStartup + 1f; Time.realtimeSinceStartup < end;)
            {
                if (Colony.TryFang(id, slot, out var at, out _)) LookAt(at);
                yield return null;
            }
            Check(Colony.Focused >= 0, "care: a fang is aimed at (" + Colony.Focused + ", wanted " + slot + ")");
            yield return Snap("spiders_06_help_" + mode);
            Pressed(CaveTest.Binds.Name(Key.X));
            float began = Time.realtimeSinceStartup;
            Buttons(false, false, CaveTest.Binds.Of(Key.X));
            yield return Until(() => Fangs(id) < had, rules.helpSeconds + 3f, "care: " + what);
            Buttons(false);
            Check(Fangs(id) == had - 1, "care: one fang less in the other player after " + (Time.realtimeSinceStartup - began).ToString("0.0", Plain) + " s (" + had + " to " + Fangs(id) + ")");
            FilmEnd();
        }

        // Both ride home with fangs in them: the colony stays behind and the venom ends with it.
        private IEnumerator HomeHurt(int day)
        {
            yield return Until(() => Stage(TrainStage.Leaving, false), 20f, "home: the doors have closed, the train leaves");
            if (failed) yield break;
            yield return Wait(.5f);
            Check(!Colony && Spawned<SpiderColony>().Count == 0 && FindObjectsByType<SpiderColony>(FindObjectsSortMode.None).Length == 0, "home: the colony is gone when the train leaves");
            Check(SelfAlive && !Me.Grabbed, "home: this player is alive in the train");
            int health = Health();
            float left = Time.realtimeSinceStartup;
            yield return Until(() => Stage(TrainStage.Waiting, false) && Day.Phase == DayPhase.Settlement && InLobby() && !GameServices.World.CaveReady, 90f, "home: the train is home, settlement");
            if (failed) yield break;
            float missing = 9f - (Time.realtimeSinceStartup - left);
            if (missing > 0f) yield return Wait(missing);
            Check(Health() == health, "home: the venom ended with the colony, health " + health + " when the train left and " + Health() + " after " +
                (Time.realtimeSinceStartup - left).ToString("0", Plain) + " s");
            Check(Self.GetComponent<CharacterController>().enabled && !Me.Busy, "home: this player is free to walk");
        }
    }
}
