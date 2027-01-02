using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using CaveTest;
using MineYourBusiness.Economy;
using MineYourBusiness.Monsters;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The shots of the trailer. One window, no second game:
    //     -netsmoke host -trailer <scenes> -film <folder> -fps 1000 -screen-width 1920 -screen-height 1080
    // scenes: any of menu, lobby, casino, boss, night, cave, crystal (the last shot of cave alone), monster, gnomes, joined with commas. cave and crystal need -nomonster,
    // monster needs -encounter vesper, gnomes needs -cave 1. Only one of the last three in a run.
    // The game counts every picture as exactly 1/60 s, however long the computer needs for it (TrailerStage.cs), so the
    // film cannot stutter. The crew are real player bodies on the host that belong to nobody: TrailerCast moves them.
    // Each shot becomes a folder of its own: <folder>/<shot>/host/f_<number>.jpg and <folder>/<shot>/sound.wav.
    // FilmEncoder.Shots makes one film of each. A shot that finds no place in this cave is skipped and says so in the log.
    public sealed partial class NetSmoke
    {
        private bool trailerRun;
        private string trailerScenes = "";
        private TrailerStage studio;
        private Game trailerGame;
        private readonly List<TrailerActor> crew = new List<TrailerActor>();

        private void TrailerOptions(string[] args)
        {
            trailerScenes = Arg(args, "-trailer") ?? "";
            trailerRun = trailerScenes.Length > 0 && film != null;
            if (!trailerRun) return;
            clean = true;
            Options.Film = true;
            CaveOres.CrystalAlways = true;
            // These six still come from ESC-50, which is non-commercial (Audio/CREDITS.md). The trailer goes to Steam.
            foreach (string sound in new[] { "train_inside", "freight", "lift_start", "lift_motor", "cave_fungal", "beams" }) Audio.SoundBank.Muted.Add(sound);
            Player.PlayerLook.Unattended = true;
            if (Wants("gnomes")) CaveMonster.Wanted = CaveMonster.Encounter.Briars;
            if (Wants("monster") || Wants("eaten")) CaveMonster.Wanted = CaveMonster.Encounter.Vesper;
        }

        private bool Wants(string scene) => trailerScenes.Split(',').Contains(scene);

        // ---------- time of the film ----------

        // Seconds of the film, not of the computer.
        private static IEnumerator Beat(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        private bool came;

        // Waits at most so many seconds of the film. A shot can do without what does not come.
        private IEnumerator Await(Func<bool> condition, float seconds, string what)
        {
            came = false;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                if (condition()) { came = true; break; }
                yield return null;
            }
            Step((came ? "ok: " : "NOT: ") + what);
        }

        // Films while view shows where the camera is. The first half second is not kept: bodies and camera get going.
        private IEnumerator Shoot(string name, float seconds, Func<float, TrailerView> view, Func<bool> until = null, bool rigid = false, float after = 0f)
        {
            float t = -.5f;
            if (view != null) studio.Eye(() => view(t), rigid);
            for (; t < 0f; t += Time.deltaTime) yield return null;
            studio.Roll(name);
            float end = seconds;
            for (; t < end; t += Time.deltaTime)
            {
                yield return null;
                if (until != null && until()) { end = Mathf.Min(end, t + after); until = null; }
            }
            Step("SHOT " + name + " " + studio.Cut() + " pictures");
        }

        // ---------- the crew ----------

        private TrailerActor Enter(int look, Vector3 at, float yaw)
        {
            var body = Instantiate(NetworkManager.Singleton.NetworkConfig.PlayerPrefab, at, Quaternion.Euler(0f, yaw, 0f));
            ulong id = 700ul + (ulong)crew.Count + (ulong)Time.frameCount % 1000ul * 10ul;
            body.GetComponent<NetworkObject>().SpawnWithOwnership(id);
            var actor = new TrailerActor(body, id, look, at, yaw);
            crew.Add(actor);
            studio.Cast.Actors.Add(actor);
            return actor;
        }

        private void Exit(TrailerActor actor)
        {
            crew.Remove(actor);
            studio.Cast.Actors.Remove(actor);
            if (!actor.Body) return;
            var thing = actor.Body.GetComponent<NetworkObject>();
            if (thing && thing.IsSpawned) thing.Despawn();
        }

        private void ExitAll() { foreach (var actor in crew.ToArray()) Exit(actor); }

        // ---------- places ----------

        private static bool Clear(Vector3 from, Vector3 to, float radius) =>
            !Physics.SphereCastAll(from, radius, (to - from).normalized, (to - from).magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(h => !h.collider.GetComponentInParent<PlayerMovement>());

        // A straight, level and wide way through the cave: the points of its floor, about a metre apart.
        private List<Vector3> Lane(IEnumerable<Vector3> starts, float length, float half, bool tell = true, int only = -1)
        {
            List<Vector3> best = null;
            float score = 0f;
            foreach (var start in starts)
                for (int i = 0; i < 24; i++)
                {
                    if (only >= 0 && i != only) continue;
                    var way = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
                    var side = new Vector3(way.z, 0f, -way.x) * half;
                    var points = new List<Vector3> { start };
                    var at = start;
                    float steps = 0f;
                    for (int k = 1; k <= Mathf.CeilToInt(length); k++)
                    {
                        if (!TrailerActor.Ground(at + way, .7f, out var floor) || Mathf.Abs(floor.y - at.y) > .4f) break;
                        if (!Clear(at + Vector3.up * 1.05f, floor + Vector3.up * 1.05f, .38f)) break;
                        bool wide = true;
                        foreach (float s in new[] { -1f, 1f })
                            wide &= Clear(floor + Vector3.up * 1.1f, floor + side * s + Vector3.up * 1.1f, .25f) && TrailerActor.Ground(floor + side * s, .8f, out _);
                        if (!wide) break;
                        steps += Mathf.Abs(floor.y - at.y);
                        points.Add(at = floor);
                    }
                    float worth = points.Count - steps * 2f;
                    if (worth <= score) continue;
                    score = worth;
                    best = points;
                }
            if (best != null && tell) Step("trailer: a way of " + best.Count + " m from " + Numbers(best[0]) + " to " + Numbers(best[best.Count - 1]));
            return best != null && best.Count >= length * .6f ? best : null;
        }

        private static IEnumerable<Vector3> Floors(int most, float nearest = 8f, float farthest = 400f)
        {
            var all = GameServices.World.CaveSpots.Where(s => s.Distance >= nearest && s.Distance <= farthest).ToArray();
            int step = Mathf.Max(1, all.Length / most);
            for (int i = 0; i < all.Length; i += step) yield return all[i].Position;
        }

        private static Vector3 On(List<Vector3> lane, float metres)
        {
            metres = Mathf.Clamp(metres, 0f, lane.Count - 1.001f);
            return Vector3.Lerp(lane[(int)metres], lane[(int)metres + 1], metres % 1f);
        }

        // The side from which a point is seen best: yaw of the direction towards the camera.
        private static float BestSide(Vector3 target, float wanted, float away, float height, float sweep = 0f)
        {
            float best = wanted, cost = float.MaxValue;
            for (int i = 0; i < 24; i++)
            {
                float yaw = wanted + i * 15f, price = Mathf.Abs(Mathf.DeltaAngle(yaw, wanted)) / 60f;
                foreach (float turn in new[] { -sweep, 0f, sweep })
                {
                    var way = (Quaternion.Euler(0f, yaw + turn, 0f) * Vector3.forward * away + Vector3.up * height).normalized;
                    float whole = new Vector2(away, height).magnitude;
                    float free = Physics.SphereCastAll(target, .22f, way, whole, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        .Where(h => h.distance > 0f && !h.collider.GetComponentInParent<PlayerMovement>()).Select(h => h.distance).DefaultIfEmpty(whole).Min();
                    price += (1f - free / whole) * 6f;
                }
                if (price >= cost) continue;
                cost = price;
                best = yaw;
            }
            return best;
        }

        private static Vector3 Round(Vector3 target, float yaw, float away, float height) =>
            target + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * away + Vector3.up * height;

        // ---------- the run ----------

        private IEnumerator TrailerRun()
        {
            Devices();
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Day != null && Line != null, 90f, "trailer: the host stands in the lobby");
            if (failed) yield break;
            yield return Wait(2f);
            trailerGame = FindFirstObjectByType<Game>();
            studio = TrailerStage.Open(trailerGame, film, Write);
            // The monster of a shift is drawn when the shift starts.
            if ((Wants("monster") || Wants("eaten") || Wants("gnomes")) && Lairs) Lairs.AtOnce = true;
            yield return Beat(.5f);
            if (Wants("menu")) yield return Safely(SceneMenu());
            if (Wants("casino")) yield return Safely(SceneCasino());
            ExitAll();
            if (Wants("boss")) yield return Safely(SceneBoss());
            ExitAll();
            if (Wants("night")) yield return Safely(SceneNight());
            ExitAll();
            if (Wants("lobby")) yield return Safely(SceneLobby());
            if (!Wants("cave") && !Wants("cart") && !Wants("crystal") && !Wants("monster") && !Wants("eaten") && !Wants("gnomes"))
            {
                if (Wants("lobby")) yield return Safely(SceneRide());
                ExitAll();
                studio.Close();
                yield break;
            }
            yield return Safely(SceneRide());
            studio.Eye(null);
            yield return Await(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 300f, "trailer: the train stands in the cave");
            ExitAll();
            if (!came) { studio.Close(); yield break; }
            // Nobody has to hurry home while the camera is running.
            EndShiftIn(3000f);
            // The world sets its air and colours only while no film runs.
            trailerGame.cut = false;
            yield return Beat(1.5f);
            trailerGame.cut = true;
            if (Wants("cave")) yield return Safely(SceneCave());
            if (Wants("cart"))
            {
                // Only the cart on the rails, for another throw of the rider ("-crashthrow").
                yield return Await(() => Veins && Veins.Placed, 60f, "trailer: the ores stand");
                studio.Reach = 14f;
                if (came) yield return Safely(SceneCart());
                ExitAll();
            }
            if (Wants("crystal"))
            {
                yield return Await(() => Veins && Veins.Placed, 60f, "trailer: the ores stand");
                studio.Reach = 14f;
                studio.Light = 8f;
                Seat(HostSeat);
                if (came) yield return Safely(SceneCrystal());
                ExitAll();
            }
            if (Wants("monster")) yield return Safely(SceneMonster());
            if (Wants("eaten")) yield return Safely(SceneEaten());
            if (Wants("gnomes")) yield return Safely(SceneGnomes());
            ExitAll();
            studio.Close();
        }

        // A scene that breaks says so in the log and ends. The next one is filmed all the same.
        private IEnumerator Safely(IEnumerator scene)
        {
            var open = new Stack<IEnumerator>();
            open.Push(scene);
            while (open.Count > 0)
            {
                object next = null;
                bool more = false;
                try
                {
                    more = open.Peek().MoveNext();
                    if (more) next = open.Peek().Current;
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    studio.Cut();
                    yield break;
                }
                if (!more) open.Pop();
                else if (next is IEnumerator inner) open.Push(inner);
                else yield return next;
            }
        }

        // ---------- the picture for the end card ----------

        // The train behind the main menu, without any words on it.
        private IEnumerator SceneMenu()
        {
            studio.Eye(null);
            float light = studio.Light;
            studio.Light = 0f;
            var look = trailerGame.lobby.look;
            var scene = MenuScene.Create(look);
            var eye = new GameObject("Menu view").AddComponent<Camera>();
            eye.enabled = false;
            eye.aspect = 16f / 9f;
            yield return Beat(1f);
            yield return Shoot("70_menu", 11f, t =>
            {
                scene.View(eye);
                var from = eye.transform;
                return new TrailerView(from.position, from.position + from.forward * 4f, eye.fieldOfView);
            }, null, true);
            studio.Eye(null);
            studio.Light = light;
            Destroy(scene.gameObject);
            Destroy(eye.gameObject);
            yield return null;
            look.lamps.RemoveAll(old => !old.l);
        }

        // ---------- the lobby and the train ----------

        private IEnumerator SceneLobby()
        {
            // Side by side towards the platform, straight at the camera.
            float lane = 0f, most = -1f;
            for (float z = -7f; z <= 7f; z += .5f)
            {
                float free = new[] { -1.9f, 0f, 1.9f }.Min(s =>
                {
                    var from = new Vector3(-17.5f, 1.1f, z + s);
                    return Physics.SphereCast(from, .45f, Vector3.left, out var hit, 17f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.distance : 17f;
                }) - Mathf.Abs(z) * .15f;
                if (free <= most) continue;
                most = free;
                lane = z;
            }
            Step("trailer: the way to the platform at z " + lane.ToString("0.0", Plain) + ", " + most.ToString("0.0", Plain) + " m free");
            Stand(new Vector3(-12f, 0f, lane + 6f), new Vector3(-20f, 0f, lane));
            float[] beside = { -.55f, .75f, -1.75f, 1.95f }, behind = { 0f, .55f, .9f, 1.5f };
            for (int i = 0; i < 4; i++)
            {
                var actor = Enter(i, new Vector3(-17.2f + behind[i], .1f, lane + beside[i]), -90f);
                actor.Speed = 1.75f + .05f * i;
            }
            yield return Beat(.6f);
            foreach (var actor in crew) actor.Go(actor.At + Vector3.left * (most - 1f));
            TrailerActor lead = crew[0], sleepy = crew[1], loud = crew[2], boss = crew[3];
            studio.Light = 6f;
            loud.Mood = FaceMood.Happy;
            sleepy.Mood = FaceMood.Tired;
            StartCoroutine(Chat());
            IEnumerator Chat()
            {
                loud.Talks = true;
                for (float t = 0f; t < 6.5f; t += Time.deltaTime)
                {
                    loud.Eyes = t < 2.6f ? sleepy.Head : lead.Head;
                    lead.Eyes = t is > .9f and < 2.3f || t > 4.4f ? loud.Head : null;
                    sleepy.Eyes = t is > 1.6f and < 3.4f ? loud.Head : null;
                    boss.Eyes = t > 3.2f ? lead.Head : null;
                    loud.Does = t is > 1.2f and < 2.9f ? Gesture.Cheer : Gesture.None;
                    boss.Does = t is > 3f and < 5f ? Gesture.Wave : Gesture.None;
                    lead.Mood = t > 4.4f ? FaceMood.Happy : FaceMood.Calm;
                    yield return null;
                }
                foreach (var actor in crew)
                {
                    actor.Talks = false;
                    actor.Does = Gesture.None;
                    actor.Eyes = null;
                    actor.Mood = FaceMood.Calm;
                }
            }
            yield return Shoot("01_crew", 6f, t => new TrailerView(
                new Vector3(lead.At.x - Mathf.Lerp(3.3f, 2.7f, t / 6f), Mathf.Lerp(.6f, 1.05f, t / 6f), lane + Mathf.Lerp(1.2f, -.4f, t / 6f)),
                new Vector3(lead.At.x + .4f, 1.12f, lane + .1f), 50f, -2f));

            // One of them stands where he should not.
            studio.Light = 4f;
            studio.Eye(null);
            var place = new Vector3(-40f, 0f, -5f);
            var victim = crew[3];
            victim.Put(TrailerActor.Ground(new Vector3(-40f, -.4f, -5f), 1.2f, out var rail) ? rail : new Vector3(-40f, -.7f, -5f), 90f);
            for (int i = 0; i < 3; i++)
            {
                crew[i].Put(Floor(new Vector3(-37.1f + .5f * (i % 2), 0f, -6.1f - 1.25f * i)), -90f);
                crew[i].Look = victim.Body.position + Vector3.forward * .6f;
            }
            victim.EmptyHands();
            victim.Look = new Vector3(-36.6f, 1f, 3f);
            Line.Order(CaveWanted);
            yield return Await(() => Stage(TrainStage.Coming, true), 20f, "trailer: the train is coming");
            var train = TrainFloor;
            Func<float> nose = () => train ? train.TransformPoint(new Vector3(4.7f, 1f, 0f)).z : -99f;
            var trainScript = trailerGame.train;
            yield return Await(() => trainScript.v > 1f && nose() > victim.At.z - 27f, 40f, "trailer: the train is near");
            bool hit = false;
            StartCoroutine(Struck());
            IEnumerator Struck()
            {
                victim.Mood = FaceMood.Happy;
                victim.Does = Gesture.Wave;
                victim.Talks = true;
                foreach (var actor in crew.Take(3)) actor.Mood = FaceMood.Scared;
                for (float t = 0f; t < 8f && nose() < victim.At.z - 2.5f; t += Time.deltaTime)
                {
                    float left = victim.At.z - nose();
                    if (left < 22f) foreach (var actor in crew.Take(3)) actor.Does = Gesture.Panic;
                    if (left < 6f)
                    {
                        // Too late.
                        victim.Talks = false;
                        victim.Mood = FaceMood.Terror;
                        victim.Does = Gesture.Panic;
                        victim.Eyes = new Vector3(-40f, 1.4f, nose());
                    }
                    yield return null;
                }
                hit = true;
                Step("trailer: the train hits him at " + trainScript.v.ToString("0.0", Plain) + " m/s");
                victim.Fly(new Vector3(2.4f, 6.6f, 10.4f));
                foreach (var actor in crew.Take(3)) { actor.Does = Gesture.None; actor.Look = null; actor.Mood = FaceMood.Terror; }
                float told = 0f;
                bool down = false;
                for (float t = 0f; t < 3f; t += Time.deltaTime)
                {
                    // The train would swallow him: nothing touches him until he comes down over the platform.
                    down |= t > .8f && victim.Middle.x > -37.9f && victim.Middle.y < 1.1f || t > 1.5f;
                    foreach (var part in victim.Parts) part.detectCollisions = down;
                    if (t >= told) { told += .2f; Step("trailer: he flies at " + Text(victim.Middle)); }
                    foreach (var actor in crew.Take(3)) actor.Eyes = victim.Middle;
                    yield return null;
                }
            }
            yield return Shoot("02_train", 7f, t => new TrailerView(new Vector3(-36.6f, 1.3f, 9.4f), hit ? Vector3.Lerp(victim.Middle, new Vector3(-39f, 1f, -5f), .15f) : new Vector3(-39.3f, 1f, -5f), hit ? 44f : 28f), () => hit, false, 2.4f);
            Exit(victim);
        }

        // The crew rides: they stand in the first car and are thrown about a little.
        // "-caveseed 52416" films in exactly this cave, so that a shot can be taken again in the same place. The day manager
        // draws the seed from the generator of Unity when the train is ordered: look for a start of it that draws this one.
        private static void DrawCave(string number)
        {
            if (!int.TryParse(number, out int wanted) || wanted < 1 || wanted >= 99999) return;
            for (int start = 1; start < 5000000; start++)
            {
                UnityEngine.Random.InitState(start);
                if (UnityEngine.Random.Range(1, 99999) != wanted) continue;
                UnityEngine.Random.InitState(start);
                return;
            }
        }

        private IEnumerator SceneRide()
        {
            if (!Stage(TrainStage.Coming, true) && !Stage(TrainStage.Boarding, true))
            {
                DrawCave(Arg(Environment.GetCommandLineArgs(), "-caveseed"));
                Line.Order(CaveWanted);
                Step("trailer: cave " + CaveWanted + " seed " + Line.Seed);
            }
            yield return Await(() => Stage(TrainStage.Boarding, true), 60f, "trailer: the train stands at the platform");
            yield return Beat(1f);
            while (crew.Count < 4) Enter(3, Self.position, 0f);
            yield return Beat(.6f);
            var seats = new[] { new Vector3(-1.5f, 1.13f, -.75f), new Vector3(-2.2f, 1.13f, .8f), new Vector3(-3.4f, 1.13f, -.55f), new Vector3(-4.2f, 1.13f, .6f) };
            var turns = new[] { 60f, 125f, 85f, 100f };
            for (int i = 0; i < 4; i++) crew[i].Ride(Platforms.Train, seats[i], turns[i]);
            for (int i = 0; i < 4; i++)
            {
                crew[i].Sway = 4.5f;
                crew[i].Eyes = null;
                crew[i].Does = Gesture.None;
                crew[i].Mood = new[] { FaceMood.Scared, FaceMood.Tired, FaceMood.Happy, FaceMood.Calm }[i];
            }
            crew[2].Talks = true;
            StartCoroutine(Glances());
            IEnumerator Glances()
            {
                for (float t = 0f; crew.Count == 4 && !crew[0].Limp && t < 60f; t += Time.deltaTime)
                {
                    crew[0].Eyes = t % 3f < 1.4f ? crew[1].Head : null;
                    crew[1].Eyes = t % 4f > 2.6f ? crew[2].Head : null;
                    crew[2].Eyes = t % 5f < 3f ? crew[0].Head : crew[3].Head;
                    crew[3].Eyes = t % 3.4f > 1.8f ? crew[2].Head : null;
                    crew[2].Does = t % 3f > 1.8f ? Gesture.Cheer : Gesture.None;
                    yield return null;
                }
            }
            Seat(new Vector3(-7.4f, 1.13f, 0f));
            yield return Await(() => Stage(TrainStage.Leaving, true) && Age > 1f, 60f, "trailer: the train leaves");
            if (!came) yield break;
            var floor = TrainFloor;
            yield return Shoot("03_ride", 4.5f, t => new TrailerView(
                floor.TransformPoint(new Vector3(.45f, 2.3f + .035f * Mathf.Sin(t * 11f), .15f)), floor.TransformPoint(new Vector3(-3f, 2.15f + .04f * Mathf.Sin(t * 13f), .05f)), 62f, 3f * Mathf.Sin(t * 2.6f)), null, true);
            studio.Eye(null);
        }

        // ---------- roulette ----------

        private IEnumerator SceneCasino()
        {
            yield return Await(() => TheTable && TheTable.IsSpawned, 20f, "trailer: the roulette table stands");
            if (!came) yield break;
            var table = TheTable;
            var at = table.transform;
            Stand(at.TransformPoint(new Vector3(0f, 0f, -5f)), at.position);
            var places = new[] { new Vector3(-.95f, .05f, -1.35f), new Vector3(0f, .05f, -1.45f), new Vector3(.95f, .05f, -1.35f) };
            for (int i = 0; i < 3; i++)
            {
                var actor = Enter(i, at.TransformPoint(places[i]), at.eulerAngles.y);
                actor.EmptyHands();
                actor.Look = at.TransformPoint(new Vector3(RouletteLayout.Wheel.x, .8f, RouletteLayout.Wheel.y));
            }
            var bets = (NetworkList<int>)typeof(RouletteTable).GetField("bets", Inside).GetValue(table);
            bets[RouletteLayout.Red] = 1000;
            RouletteTable.Forced = 26;
            foreach (var actor in crew)
            {
                actor.Mood = FaceMood.Happy;
                actor.Does = Gesture.Cheer;
                actor.Hop = .07f;
            }
            crew[1].Talks = true;
            yield return Beat(1.2f);
            typeof(RouletteTable).GetMethod("Spin", Inside).Invoke(table, null);
            var wheel = at.TransformPoint(new Vector3(RouletteLayout.Wheel.x, RouletteLayout.Felt + .1f, RouletteLayout.Wheel.y));
            yield return Shoot("40_roulette", 3.4f, t => new TrailerView(
                at.TransformPoint(new Vector3(.45f - .05f * t, 1.55f, 1.7f - .1f * t)), at.TransformPoint(new Vector3(.05f, 1.2f, -1.2f)), 55f));
            float stood = 0f;
            yield return Shoot("41_wheel", 8f, t =>
            {
                if (!table.Spinning) stood += Time.deltaTime;
                float near = Mathf.SmoothStep(0f, 1f, stood / .7f);
                return new TrailerView(wheel + at.rotation * new Vector3(.12f - .03f * t, 1.05f - .35f * near, -.62f),
                    wheel + at.rotation * new Vector3(0f, 0f, -.06f - .2f * near), 50f - 14f * near);
            }, () => !table.Spinning, false, 1.6f);
            foreach (var actor in crew)
            {
                actor.Does = Gesture.None;
                actor.Hop = 0f;
                actor.Talks = false;
                actor.Mood = FaceMood.Terror;
            }
            StartCoroutine(Lost());
            IEnumerator Lost()
            {
                yield return Beat(1.3f);
                crew[1].Mood = FaceMood.Sad;
                yield return Beat(.5f);
                crew[0].Mood = crew[2].Mood = FaceMood.Sad;
                yield return Beat(.6f);
                crew[0].Eyes = crew[2].Eyes = crew[1].Head;
            }
            yield return Shoot("42_lost", 3.6f, t => new TrailerView(
                at.TransformPoint(new Vector3(.1f, 1.5f, 1.35f - .12f * t)), at.TransformPoint(new Vector3(0f, 1.35f, -1.4f)), 46f - 1.5f * t));
            RouletteTable.Forced = -1;
        }

        // ---------- the boss ----------

        private IEnumerator SceneBoss()
        {
            var room = FindFirstObjectByType<BossRoom>(FindObjectsInactive.Include);
            if (!room) { Step("NOT: trailer: no room of the boss"); yield break; }
            var at = room.transform;
            Vector3 In(float x, float y, float z) => at.TransformPoint(new Vector3(x, y, z));
            for (int i = 0; i < 4; i++)
            {
                var actor = Enter(i, In(-2.1f + 1.4f * i, .05f, 21.6f - .5f * Mathf.Abs(i - 1.5f)), at.eulerAngles.y);
                actor.EmptyHands();
                actor.Speed = 1.5f;
                actor.Mood = i == 1 ? FaceMood.Weak : FaceMood.Scared;
                actor.Eyes = In(0f, 4f, 33f);
                actor.Go(In(-1.8f + 1.2f * i, .05f, 25.2f - .5f * Mathf.Abs(i - 1.5f)));
            }
            GameServices.LocalBody.Teleport(In(0f, .1f, 8f), at.eulerAngles.y);
            yield return Beat(.4f);
            yield return Shoot("50_boss", 5f, t => new TrailerView(In(.5f, 1.15f + .1f * t, 18.4f + .5f * t), In(0f, 3.1f, 33f), 50f));
            yield return Shoot("51_crew_small", 4f, t => new TrailerView(In(-1.1f + .2f * t, 2.5f - .1f * t, 29.2f - .12f * t), In(0f, 1.25f, 25.2f), 52f));
            GameServices.LocalBody.Teleport(Place(0), -90f);
            yield return Beat(1f);
        }

        // ---------- the night after the last day ----------

        private IEnumerator SceneNight()
        {
            Stand(new Vector3(-17f, 0f, 0f), new Vector3(-25f, 0f, 0f));
            studio.Eye(null);
            trailerGame.cut = true;
            bool over = false;
            Game.Loss(trailerGame, () => over = true);
            yield return Await(() => LossNow && LossNow.Ready && LossNow.shot == LossShot.Door, 60f, "trailer: somebody comes in");
            if (came)
            {
                yield return Shoot("60_night", 25f, null, () => over);
            }
            yield return Await(() => over, 60f, "trailer: the night is over");
            trailerGame.cut = true;
        }

        // ---------- the cave ----------

        private NetworkObject Rock(Vector3 at, int type, float kg, int seed)
        {
            var ore = Instantiate(OrePrefab(), at, Quaternion.Euler(0f, seed * 47f, 0f));
            ore.GetComponent<OreItem>().ServerSetup(type, kg, seed);
            var thing = ore.GetComponent<NetworkObject>();
            thing.Spawn(true);
            return thing;
        }

        private IEnumerator SceneCave()
        {
            yield return Await(() => Veins && Veins.Placed, 60f, "trailer: the ores stand");
            if (!came) yield break;
            yield return Safely(SceneDigging());
            ExitAll();
            yield return Safely(SceneCart());
            ExitAll();
            yield return Safely(SceneRun());
            ExitAll();
            yield return Safely(SceneCrystal());
            ExitAll();
        }

        private IEnumerator SceneDigging()
        {
            // ---------- through the own eyes ----------
            var rocks = Veins.Places.Where(p => Vector3.Distance(p.Stand, p.Spot.Position) < 2.2f && p.Spot.Position.y - p.Stand.y is > .5f and < 1.7f).OrderByDescending(p => p.Ore.Value).ToArray();
            int shots = 0;
            studio.Torch(4.5f);
            foreach (var rock in rocks.Take(3))
            {
                studio.Eye(null);
                StandAt(rock.Stand, rock.Spot.Position);
                GameServices.LocalBody.InputLocked = false;
                trailerGame.player.locked = false;
                yield return Beat(.8f);
                var aim = rock.Spot.Position;
                float t0 = Time.time;
                bool digging = true;
                StartCoroutine(Aim());
                IEnumerator Aim()
                {
                    while (digging)
                    {
                        float t = Time.time - t0;
                        var sway = Self.right * (.10f * Mathf.Sin(t * 1.3f)) + Vector3.up * (.05f * Mathf.Sin(t * 1.9f + 1f));
                        LookAt(aim + sway);
                        yield return null;
                    }
                }
                Buttons(false, true);
                var deposit = Spawned<OreDeposit>().OrderBy(d => Vector3.Distance(d.transform.position, aim)).FirstOrDefault();
                yield return Shoot("1" + shots + "_my_eyes", 9f, null, () => !deposit || deposit.Depleted, false, 1.6f);
                Buttons(false);
                digging = false;
                shots++;
            }
            studio.Torch(0f);
            studio.Reach = 14f;
            studio.Light = 4f;
            Seat(HostSeat);
            yield return Beat(.3f);

            // ---------- two at one rock ----------
            int made = 0;
            foreach (var rock in rocks.Skip(3).Concat(rocks.Take(3)))
            {
                var outward = Vector3.ProjectOnPlane(rock.Stand - rock.Spot.Position, Vector3.up).normalized;
                var along = new Vector3(outward.z, 0f, -outward.x);
                Vector3 one = rock.Stand + along * .98f, two = rock.Stand - along * .98f;
                if (!TrailerActor.Ground(one, .7f, out one) || !TrailerActor.Ground(two, .7f, out two)) continue;
                var middle = rock.Stand + Vector3.up * 1.15f;
                float side = BestSide(middle, Quaternion.LookRotation(outward * .55f + along).eulerAngles.y, 2.7f, .25f, 12f);
                if (!Clear(middle, Round(middle, side, 2.4f, .2f), .2f)) continue;
                Enter(made * 2 % 4, one, 0f).Look = rock.Spot.Position;
                Enter((made * 2 + 1) % 4, two, 0f).Look = rock.Spot.Position;
                bool on = true;
                crew[0].Mood = FaceMood.Strain;
                crew[1].Mood = FaceMood.Happy;
                crew[1].Talks = true;
                for (int i = 0; i < 2; i++) StartCoroutine(Swings(crew[i], rock.Spot.Position, .36f * i, () => on));
                yield return Beat(.8f);
                yield return Shoot("2" + made + "_two_dig", 6f, t => new TrailerView(
                    Round(middle, side - 6f + 2f * t, 2.85f - .12f * t, -.1f + .1f * t), Vector3.Lerp(middle, rock.Spot.Position, .45f), 50f));
                // What the rock sees: both faces, and two pickaxes that come closer.
                Vector3 inside = rock.Spot.Position + outward * .3f + Vector3.up * (rock.Stand.y + 1.5f - rock.Spot.Position.y);
                crew[0].Eyes = crew[1].Eyes = inside;
                yield return Shoot("2" + (made + 2) + "_rock_sees", 5f, t => new TrailerView(inside + outward * (.02f * t), rock.Stand + outward * .25f + Vector3.up * 1.32f, 78f - 2f * t), null, true);
                on = false;
                yield return Beat(.8f);
                ExitAll();
                if (++made == 2) break;
            }
            Step("trailer: " + made + " shots of two at one rock");
        }

        // One swing after another. The blow lands on what is really there.
        private IEnumerator Swings(TrailerActor actor, Vector3 at, float late, Func<bool> on)
        {
            const float swing = .72f;
            yield return Beat(late);
            while (on() && actor.Body)
            {
                actor.Axe.StageSwing(swing);
                yield return Beat(swing * .40f);
                if (actor.Body) actor.Axe.StageStrike(at);
                yield return Beat(swing * .72f);
            }
        }

        private IEnumerator SceneCart()
        {
            var rig = CaveRig.On;
            if (!rig || rig.carts.Count == 0) { Step("NOT: trailer: no cart on rails in this cave"); yield break; }
            var cart = rig.carts[0];
            var track = cart.Sim.Track;
            Step("trailer: the track is " + track.Length.ToString("0", Plain) + " m long" + (track.Closed ? ", a loop" : ""));
            studio.Eye(null);
            studio.Light = 11f;
            // ---------- ore in, and a push ----------
            for (int i = 0; i < 6; i++)
            {
                Rock(cart.transform.TransformPoint(new Vector3(.22f * (i % 2 == 0 ? 1 : -1), 1.35f + .3f * (i / 2), -.45f + .45f * (i % 3))), 2 + i % 4, 8f, 11 + i);
                yield return Beat(.25f);
            }
            yield return Beat(1.2f);
            var pusher = Enter(0, cart.StandAt(false, 0f, cart.transform.position.y), cart.transform.eulerAngles.y);
            var friend = Enter(2, cart.StandAt(false, .3f, cart.transform.position.y) - cart.Ahead * 1.2f, cart.transform.eulerAngles.y);
            friend.Speed = 3.6f;
            pusher.Mood = FaceMood.Strain;
            friend.Mood = FaceMood.Happy;
            friend.EmptyHands();
            friend.Does = Gesture.Cheer;
            friend.Talks = true;
            float near = Clear(cart.transform.position + Vector3.up, cart.transform.position + Vector3.up + cart.transform.right * 2.6f, .3f) ? 1f : -1f;
            bool pushing = true;
            StartCoroutine(Push());
            IEnumerator Push()
            {
                pusher.Hold(new Hold(HoldKind.CartPush, cart.Id, 1, true));
                while (pushing && pusher.Body)
                {
                    pusher.Eyes = friend.Head;
                    friend.Eyes = pusher.Head;
                    pusher.Turn(Quaternion.LookRotation(cart.Ahead).eulerAngles.y);
                    friend.Go(cart.transform.position - cart.Ahead * 1.5f + cart.transform.right * (1.35f * near));
                    yield return null;
                }
            }
            float side = near;
            pusher.Talks = true;
            yield return Beat(.8f);
            yield return Shoot("12_push", 5f, t => new TrailerView(
                cart.transform.position + cart.transform.right * (side * 2.5f) + cart.Ahead * (1.5f - .2f * t) + Vector3.up * 1.35f, cart.transform.position - cart.Ahead * .95f + Vector3.up * 1.1f, 60f));
            pushing = false;
            pusher.Hold(default);
            Exit(friend);

            // ---------- the friend rides ----------
            var rider = Enter(1, cart.SeatAt, 0f);
            rider.Hold(new Hold(HoldKind.CartRide, cart.Id));
            rider.Low(true);
            rider.Mood = FaceMood.Happy;
            rider.Does = Gesture.Cheer;
            rider.Talks = true;
            pusher.Put(cart.StandAt(false, 0f, cart.transform.position.y), cart.transform.eulerAngles.y);
            float from = Mathf.Clamp(track.Length * .35f, cart.Sim.First, track.Length);
            if (!track.Closed) from = Mathf.Max(cart.Sim.First, Mathf.Min(from, cart.Sim.Last - 26f));
            cart.Sim.S = from;
            int blows = cart.Sim.Blows;
            bool driving = true, crashed = false;
            // "-crashthrow 7.5;5.2,4;3": how hard the crash throws the rider, ahead and up in m/s. Every further pair is one more take.
            var throws = (Arg(Environment.GetCommandLineArgs(), "-crashthrow") ?? "7.5;5.2").Split(',')
                .Select(pair => pair.Split(';').Select(part => float.Parse(part, NumberStyles.Float, Plain)).ToArray()).ToArray();
            int take = 0;
            float v = 2f;
            StartCoroutine(Drive());
            IEnumerator Drive()
            {
                while (driving)
                {
                    if (cart.Sim.Blows != blows)
                    {
                        crashed = true;
                        rider.Hold(default);
                        rider.Fly(cart.Ahead * throws[take][0] + Vector3.up * throws[take][1]);
                        yield break;
                    }
                    v = Mathf.Min(7.2f, v + 2.6f * Time.deltaTime);
                    cart.Sim.Braked = false;
                    cart.Sim.V = v;
                    rider.Turn(Quaternion.LookRotation(cart.Ahead).eulerAngles.y);
                    yield return null;
                }
            }
            yield return Beat(.4f);
            yield return Shoot("13_ride", 4.2f, t => new TrailerView(
                cart.transform.position + cart.Ahead * 2.5f + cart.transform.right * (.55f * side) + Vector3.up * 1.5f, cart.transform.position - cart.Ahead * .3f + Vector3.up * 1.35f, 66f), () => crashed, true, .2f);
            if (!crashed && !track.Closed)
            {
                cart.Sim.S = Mathf.Max(cart.Sim.First, cart.Sim.Last - 13f);
                yield return null;
                Vector3 end = track.At(cart.Sim.Last), way = track.Along(cart.Sim.Last - .5f);
                float look = BestSide(end + Vector3.up * 1.2f, Quaternion.LookRotation(-way + Vector3.Cross(Vector3.up, way) * .9f).eulerAngles.y, 4f, .3f);
                yield return Shoot("14_crash", 5f, t => new TrailerView(Round(end + Vector3.up * 1.2f, look, 4.2f, .15f), Vector3.Lerp(cart.transform.position + Vector3.up, end + Vector3.up * .9f, .6f), 58f), () => crashed, false, 2.4f);
                for (take = 1; take < throws.Length; take++)
                {
                    Exit(rider);
                    cart.Sim.V = 0f;
                    yield return Beat(1f);
                    cart.Sim.S = Mathf.Max(cart.Sim.First, cart.Sim.Last - 22f);
                    yield return null;
                    rider = Enter(1, cart.SeatAt, 0f);
                    rider.Hold(new Hold(HoldKind.CartRide, cart.Id));
                    rider.Low(true);
                    rider.Mood = FaceMood.Happy;
                    rider.Does = Gesture.Cheer;
                    rider.Talks = true;
                    yield return Beat(1f);
                    blows = cart.Sim.Blows;
                    crashed = false;
                    v = 7.2f;
                    cart.Sim.S = Mathf.Max(cart.Sim.First, cart.Sim.Last - 13f);
                    StartCoroutine(Drive());
                    yield return null;
                    yield return Shoot("14_crash_" + (take + 1), 5f, t => new TrailerView(Round(end + Vector3.up * 1.2f, look, 4.2f, .15f), Vector3.Lerp(cart.transform.position + Vector3.up, end + Vector3.up * .9f, .6f), 58f), () => crashed, false, 2.4f);
                }
            }
            driving = false;
            cart.Sim.V = 0f;
        }

        // Everybody runs home with a rock in the arms.
        private IEnumerator SceneRun()
        {
            studio.Eye(null);
            studio.Light = 8f;
            var lane = Lane(Floors(60), 16f, 1.3f);
            if (lane == null) { Step("NOT: trailer: no way to run"); yield break; }
            var way = (lane[lane.Count - 1] - lane[0]).normalized;
            var side = new Vector3(way.z, 0f, -way.x);
            float yaw = Quaternion.LookRotation(way).eulerAngles.y;
            for (int i = 0; i < 3; i++)
            {
                var actor = Enter(i, On(lane, 2.6f - 1.2f * i) + side * new[] { 0f, .85f, -.75f }[i], yaw);
                actor.Speed = 4.9f;
                actor.Mood = i == 1 ? FaceMood.Tired : FaceMood.Terror;
                actor.Take(Rock(actor.At + Vector3.up, 3 + i * 3, 14f, 21 + i).GetComponent<OreItem>());
            }
            yield return Beat(.7f);
            if (crew.Any(c => !c.Carry.Occupied)) { Step("NOT: trailer: somebody runs with empty hands"); yield break; }
            foreach (var actor in crew) actor.Go(lane[lane.Count - 1] + (actor.At - On(lane, 0f)) * .05f + side * new[] { 0f, .85f, -.75f }[crew.IndexOf(actor)]);
            var lead = crew[0];
            yield return Shoot("15_run", 3.4f, t => new TrailerView(lead.At + way * 2.9f + side * (.7f - .3f * t) + Vector3.up * .75f, lead.At + Vector3.up * 1.15f, 60f, 2f));
        }

        // Two carry the crystal, a cart comes down from above and takes the one in front with it. Three ways of it, one is used.
        private IEnumerator SceneCrystal()
        {
            var big = Veins.Crystal;
            var lane = Lane(Floors(60), 12f, 1.5f);
            if (!big || lane == null) { Step("NOT: trailer: no crystal or no way for it"); yield break; }
            var way = (lane[lane.Count - 1] - lane[0]).normalized;
            var side = new Vector3(way.z, 0f, -way.x);
            float seen = Clear(On(lane, 4f) + Vector3.up, On(lane, 4f) + Vector3.up + side * 2.4f, .3f) ? 1f : -1f;
            var near = side * seen;     // towards the camera
            yield return Safely(Carried("16_cart_a", way * 6f + Vector3.down * 5f, way * 6.5f + Vector3.up * 5.6f));
            ExitAll();
            yield return Safely(Carried("16_cart_b", way * 4.5f - near * 2.5f + Vector3.down * 5f, way * 5f + near * .4f + Vector3.up * 6.8f));
            ExitAll();
            yield return Safely(Carried("16_cart_c", -way * 6f + Vector3.down * 4.5f, -way * 4.6f - near * .8f + Vector3.up * 7.2f));

            // coming: how fast the cart is when it hits. thrown: how fast he flies off.
            IEnumerator Carried(string name, Vector3 coming, Vector3 thrown)
            {
                studio.Eye(null);
                float yaw = Quaternion.LookRotation(way).eulerAngles.y;
                // The one in front walks backwards.
                var back = Enter(0, On(lane, .5f), yaw);
                var front = Enter(3, On(lane, 2.7f), yaw + 180f);
                big.GetComponent<ICargo>().ServerTeleport(On(lane, 1.6f) + Vector3.up * .9f);
                yield return Beat(.3f);
                var ore = big.GetComponent<OreItem>();
                front.EmptyHands();
                back.Take(ore);
                yield return Beat(.3f);
                if (!ore.Heavy || !ore.Heavy.TryJoin(front.Carry)) { Step("NOT: trailer: two hold the crystal"); yield break; }
                yield return Beat(1f);
                back.Speed = front.Speed = 1.25f;
                back.Mood = front.Mood = FaceMood.Strain;
                front.Talks = true;
                front.Fixed = yaw + 180f;
                back.Fixed = yaw;
                back.Go(On(lane, 9f));
                front.Go(On(lane, 11.2f));
                Vector3 struck = Vector3.zero;
                float hitAt = -1f, falls = -1f;
                var label = FindFirstObjectByType<OreHologram>();
                GameObject cart = null;
                Func<Vector3> middle = () => hitAt < 0f ? (back.At + front.At) * .5f : struck;
                StartCoroutine(Trip());
                IEnumerator Trip()
                {
                    const float fall = 1f;
                    yield return Beat(5.1f - fall);
                    cart = LooseCart();
                    falls = Time.time;
                    // The name of the crystal hangs right where the cart comes down.
                    if (label) label.gameObject.SetActive(false);
                    var turn = Quaternion.LookRotation(Vector3.ProjectOnPlane(coming, Vector3.up)) * Quaternion.Euler(28f, 0f, 0f);
                    var centre = Vector3.up * .75f;
                    var dash = coming.normalized;
                    for (float t = fall; ; t -= Time.deltaTime)
                    {
                        // Straight into his shoulders, wherever he has walked to.
                        float s = Mathf.Max(0f, t);
                        var q = turn * Quaternion.Euler(-95f * s, 0f, 24f * s);
                        var aim = front.At + Vector3.up * 1.35f - dash * .85f;
                        cart.transform.SetPositionAndRotation(aim - coming * s + Vector3.down * (2f * s * s) - q * centre, q);
                        if (t < .35f) back.Eyes = cart.transform.position;
                        if (t <= 0f) break;
                        yield return null;
                    }
                    struck = (back.At + front.At) * .5f;
                    hitAt = Time.time;
                    front.Talks = false;
                    // His own capsule must not hold him, and nothing touches him until he is up in the air.
                    foreach (var actor in new[] { front, back })
                        if (actor.Body.TryGetComponent<CharacterController>(out var capsule)) capsule.enabled = false;
                    front.Fly(thrown);
                    Step("trailer: " + name + ": the cart hits him at " + Text(front.At));
                    CartBang(cart.transform.position);
                    var body = cart.GetComponent<Rigidbody>();
                    // The falling body is made at the end of this picture, before the next step of the physics.
                    yield return new WaitForEndOfFrame();
                    var spin = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(thrown, Vector3.up).normalized) * 5f;
                    foreach (var part in front.Parts)
                    {
                        part.detectCollisions = false;
                        part.linearVelocity = thrown + Vector3.Cross(spin, part.worldCenterOfMass - front.Middle);
                        foreach (var limb in part.GetComponents<Collider>())
                            foreach (var box in cart.GetComponents<Collider>()) Physics.IgnoreCollision(limb, box, true);
                    }
                    body.isKinematic = false;
                    foreach (var box in cart.GetComponents<Collider>()) box.enabled = true;
                    body.linearVelocity = coming * .35f;
                    body.angularVelocity = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(coming, Vector3.up).normalized) * 3.5f + UnityEngine.Random.insideUnitSphere;
                    back.Stop();
                    back.Mood = FaceMood.Terror;
                    bool rang = false;
                    float told = 0f;
                    for (float t = 0f; t < 3f && cart; t += Time.deltaTime)
                    {
                        foreach (var part in front.Parts) part.detectCollisions = t > .4f;
                        back.Eyes = front.Middle;
                        if (!rang && t > .15f && body.linearVelocity.y > -.5f) { rang = true; CartBang(cart.transform.position); }
                        if (t >= told) { told += .3f; Step("trailer: he is at " + Text(front.Middle)); }
                        yield return null;
                    }
                }
                // Once he flies the camera goes after him and opens up, so that he stays in the picture.
                yield return Shoot(name, 8f, t =>
                {
                    float since = hitAt < 0f ? 0f : Time.time - hitAt, wide = Mathf.SmoothStep(0f, 1f, since / .45f);
                    var gone = hitAt < 0f ? Vector3.zero : front.Middle - (struck + Vector3.up);
                    var shift = Vector3.ProjectOnPlane(gone, Vector3.up) * .72f;
                    // It opens up a little before, so that the cart is seen coming.
                    float early = falls < 0f ? 0f : Mathf.SmoothStep(0f, 1f, (Time.time - falls + .1f) / .45f);
                    float shake = hitAt < 0f ? 0f : Mathf.Exp(-since * 6f);
                    var jolt = new Vector3(Mathf.Sin(since * 61f), Mathf.Sin(since * 73f + 1f), 0f) * (.09f * shake);
                    float calm = Mathf.Min(t, 4.6f);
                    return new TrailerView(
                        middle() + shift + near * (2.75f - .05f * calm + .4f * early + .4f * wide) + way * (.9f - .2f * calm) + Vector3.up * .95f + jolt,
                        middle() + shift + Vector3.up * (1f + .25f * early + .4f * Mathf.Max(0f, gone.y)) + jolt * 1.6f, 55f + 11f * early + 6f * wide, 3f * shake * Mathf.Sin(since * 47f));
                });
                studio.Eye(null);
                back.Carry.ServerReleaseCargo();
                if (cart) Destroy(cart);
                if (label) label.gameObject.SetActive(true);
                yield return Beat(.3f);
            }
        }

        // An ore cart that belongs to no rails. It only falls once it is let go.
        private static GameObject LooseCart()
        {
            var cart = new GameObject("Falling cart");
            CaveModels.Put("rv_cart_body", Vector3.zero, Quaternion.identity, Vector3.one, cart.transform, false).layer = 0;
            foreach (float z in new[] { .36f, -.36f })
                CaveModels.Put("rv_cart_wheels", new Vector3(0f, .17f, z), Quaternion.identity, Vector3.one, cart.transform, false).layer = 0;
            var body = cart.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.mass = 140f;
            body.angularDamping = .4f;
            foreach (var (at, size) in new[] { (new Vector3(0f, .83f, 0f), new Vector3(1.1f, .6f, 1.6f)), (new Vector3(0f, .27f, 0f), new Vector3(.8f, .52f, 1.05f)) })
            {
                var box = cart.AddComponent<BoxCollider>();
                box.center = at;
                box.size = size;
                box.enabled = false;
            }
            return cart;
        }

        // The bang of a cart that hits the end of its rails.
        private void CartBang(Vector3 at)
        {
            var sounds = FindFirstObjectByType<Audio.GameSounds>();
            var play = typeof(Audio.GameSounds).GetMethod("At", Inside);
            if (!sounds || play == null) { Step("NOT: trailer: the sound of the cart"); return; }
            play.Invoke(sounds, new object[] { "cart_bang", at, 1f, 60f, 1f, .05f, 4f });
        }

        // ---------- the monster ----------

        private IEnumerator SceneMonster()
        {
            studio.Reach = 18f;
            studio.Light = 12f;
            if (Lairs) Lairs.AtOnce = true;
            yield return Await(() => Lairs && Lairs.Current, 120f, "trailer: the monster is in the cave");
            if (!came) yield break;
            var beast = Lairs.Current;
            Func<Vector3> body = () => beast ? beast.transform.position : Vector3.zero;
            // A fresh one stands where the shot needs it, put there the way the game does it (CaveMonster.Put).
            void Bring(Vector3 at, Vector3 way)
            {
                if (beast && beast.IsSpawned) beast.Despawn();
                beast = Instantiate(Lairs.Prefab, at + Vector3.up * .46f, Quaternion.LookRotation(way));
                beast.Spawn();
                studio.Shine(beast.transform, new Vector3(0f, 1.7f, 2.3f), 16f, 8f);
            }
            void Crash(Vector3 at) => GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.ItemDrop, Radius = 120f, Position = at + Vector3.up * .2f, SourceClientId = NetworkManager.Singleton.LocalClientId });

            for (int take = 0; take < 2; take++)
            {
                var near = GameServices.World.CaveSpots.OrderBy(s => Vector3.Distance(s.Position, body())).Take(160).Where((s, i) => i % 3 == 0).Select(s => s.Position);
                var at = LaneAt(take == 0 ? "-laneat" : "-laneat2", 14f, 1.4f);
                var lane = at ?? Lane(near, 14f, 1.4f);
                if (lane == null) { Step("NOT: trailer: no way near the monster"); yield break; }
                if (at == null && Vector3.Distance(lane[0], body()) < Vector3.Distance(lane[lane.Count - 1], body())) lane.Reverse();
                var way = (lane[lane.Count - 1] - lane[0]).normalized;
                var side = new Vector3(way.z, 0f, -way.x);
                float yaw = Quaternion.LookRotation(-way).eulerAngles.y;

                // ---------- nobody moves ----------
                var one = Enter(take, On(lane, 2.2f) + side * .5f, yaw);
                var two = Enter(take + 2, On(lane, 2.7f) - side * .55f, yaw);
                one.Low(true);
                two.Low(true);
                one.Mood = two.Mood = FaceMood.Scared;
                studio.Eye(() => new TrailerView(On(lane, .2f) + Vector3.up * .8f, On(lane, 5f) + Vector3.up * 1.1f, 50f));
                Bring(On(lane, 11.5f), -way);
                yield return Beat(1f);
                Step("trailer: the monster is " + Vector3.Distance(body(), On(lane, 6f)).ToString("0.0", Plain) + " m from the crew's back");
                StartCoroutine(Lure());
                IEnumerator Lure()
                {
                    yield return Beat(.6f);
                    Crash(On(lane, 6f));
                    yield return Beat(1.4f);
                    one.Look = On(lane, 0f) + side * 2f + Vector3.up * 1.4f;
                    yield return Beat(1.2f);
                    one.Look = null;
                    if (Vector3.Distance(body(), On(lane, 5.5f)) > 4f) Crash(On(lane, 5f));
                }
                yield return Shoot("3" + take + "_still", 9f, t => new TrailerView(On(lane, .15f) + side * (.3f - .05f * t) + Vector3.up * .75f, On(lane, 4.5f) + Vector3.up * 1.15f, 48f - t));

                // ---------- run ----------
                // Fresh ones: the monster may have knocked one of them down.
                ExitAll();
                yield return Beat(.4f);
                one = Enter(take, On(lane, 2.2f), yaw);
                two = Enter(take + 2, On(lane, 2.7f), yaw);
                yield return Beat(.3f);
                var run = new List<Vector3>(lane);
                run.Reverse();
                var on = Lane(new[] { lane[0], lane[1] }, 18f, 1f);
                if (on != null && Vector3.Dot((on[on.Count - 1] - on[0]).normalized, -way) > -.2f) run = on;
                var ahead = (run[run.Count - 1] - run[0]).normalized;
                one.Put(On(run, 4f), Quaternion.LookRotation(ahead).eulerAngles.y);
                two.Put(On(run, 2.8f) + new Vector3(ahead.z, 0f, -ahead.x) * .7f, Quaternion.LookRotation(ahead).eulerAngles.y);
                one.Speed = 4.6f;
                two.Speed = 4.4f;
                one.Mood = two.Mood = FaceMood.Terror;
                two.EmptyHands();
                two.Does = Gesture.Panic;
                Bring(On(run, .4f), ahead);
                // For this shot it does not think, it just runs right behind them.
                if (beast.TryGetComponent<MonsterAI>(out var brain)) brain.enabled = false;
                yield return Beat(.7f);
                var beside = new Vector3(ahead.z, 0f, -ahead.x);
                one.Go(run[run.Count - 1]);
                two.Go(run[run.Count - 1] - ahead * 1.2f + beside * 1f);
                bool running = true;
                StartCoroutine(Hunt());
                IEnumerator Hunt()
                {
                    var from = beast.transform.position;
                    var motion = beast.GetComponentInChildren<MonsterMotion>();
                    if (motion) motion.Roar();
                    while (running && one.Body && beast)
                    {
                        var goal = one.At - ahead * 2.3f - beside * 1.5f;
                        if (TrailerActor.Ground(goal, 1f, out var floor)) goal = floor;
                        from = Vector3.MoveTowards(from, goal + Vector3.up * .95f, 7.5f * Time.deltaTime);
                        beast.transform.SetPositionAndRotation(from, Quaternion.LookRotation(ahead));
                        yield return null;
                    }
                }
                yield return Shoot("3" + (take + 2) + "_chase", 2.9f, t => new TrailerView(one.At + ahead * 2.9f - beside * .3f + Vector3.up * .8f, one.At - ahead * 1.2f - beside * .5f + Vector3.up * 1.5f, 68f, -3f));
                running = false;

                // ---------- caught ----------
                Exit(two);
                int before = deaths.Count;
                Action<PlayerDiedInfo> died = info => deaths.Add(info);
                GameEvents.PlayerDied += died;
                bool noisy = true;
                StartCoroutine(Noisy());
                IEnumerator Noisy()
                {
                    while (noisy && one.Body && !one.Limp)
                    {
                        one.Axe.StageSwing(.72f);
                        Crash(one.At);
                        yield return Beat(1.1f);
                    }
                }
                Bring(one.At - ahead * 5f, ahead);
                yield return Await(() => Vector3.Distance(body(), one.At) < 6f, 25f, "trailer: the monster comes for him");
                float angle = BestSide(one.At + Vector3.up * 1.2f, Quaternion.LookRotation(Vector3.Cross(Vector3.up, body() - one.At)).eulerAngles.y, 3.6f, .3f);
                yield return Shoot("3" + (take + 4) + "_caught", 14f, t => new TrailerView(Round(one.At + Vector3.up * 1.2f, angle + 1.5f * t, 3.7f, .2f), Vector3.Lerp(one.At + Vector3.up * 1.2f, body(), .35f), 55f), () => deaths.Count > before, false, 1.8f);
                noisy = false;
                GameEvents.PlayerDied -= died;
                ExitAll();
                yield return Beat(2f);
            }
            if (beast && beast.IsSpawned) beast.Despawn();
        }

        // ---------- eaten ----------

        // Vesper takes one of the crew by the leg, throws him up, catches him with the maw and swallows him. Seen from outside.
        // "-eatenat 67.6;-8.4;-11;90": the way that starts at this place and goes this way (degrees), to shoot an old scene
        // again where it was. Null without the argument, and then the monster's lair decides, which is different every time.
        private List<Vector3> LaneAt(string argument, float length, float half)
        {
            string text = Arg(Environment.GetCommandLineArgs(), argument);
            if (text == null) return null;
            var n = text.Split(';').Select(part => float.Parse(part, NumberStyles.Float, Plain)).ToArray();
            var at = new Vector3(n[0], n[1], n[2]);
            if (TrailerActor.Ground(at, 1.5f, out var floor)) at = floor;
            var lane = Lane(new[] { at }, length, half, true, Mathf.RoundToInt(n[3] / 15f));
            Step((lane == null ? "NOT: " : "") + "trailer: " + argument + " " + text);
            return lane;
        }

        private IEnumerator SceneEaten()
        {
            studio.Reach = 18f;
            studio.Light = 12f;
            if (Lairs) Lairs.AtOnce = true;
            yield return Await(() => Lairs && Lairs.Current, 120f, "trailer: the monster is in the cave");
            if (!came) yield break;
            var beast = Lairs.Current;
            void Bring(Vector3 at, Vector3 to)
            {
                if (beast && beast.IsSpawned) beast.Despawn();
                beast = Instantiate(Lairs.Prefab, at + Vector3.up * .46f, Quaternion.LookRotation(Vector3.ProjectOnPlane(to - at, Vector3.up)));
                beast.Spawn();
                // It does what the shot says, so it neither listens nor thinks.
                if (beast.TryGetComponent<MonsterAI>(out var brain)) brain.enabled = false;
                if (beast.TryGetComponent<MonsterHearing>(out var ears)) ears.enabled = false;
                studio.Shine(beast.transform, new Vector3(0f, 1.9f, 2.6f), 4f, 8f);
            }
            IEnumerator Stalk(Vector3 to, float seconds, Vector3 prey)
            {
                var mind = beast.GetComponent<MonsterAI>();
                var from = beast.transform.position - Vector3.up * .46f;
                float height = from.y;
                for (float t = 0f; t < seconds && beast; t += Time.deltaTime)
                {
                    TrailerMeal.Do(mind, t < seconds - .7f ? MonsterAI.Activity.Stalk : MonsterAI.Activity.Listen);
                    float k = t / seconds;
                    var at = Vector3.Lerp(from, to, Mathf.Lerp(k, Mathf.SmoothStep(0f, 1f, k), .7f));
                    if (TrailerActor.Ground(new Vector3(at.x, height, at.z), .8f, out var floor)) height = Mathf.Lerp(height, floor.y, 1f - Mathf.Exp(-14f * Time.deltaTime));
                    at.y = height;
                    var way = Quaternion.LookRotation(Vector3.ProjectOnPlane(prey - at, Vector3.up));
                    beast.transform.SetPositionAndRotation(at + Vector3.up * .46f, Quaternion.RotateTowards(beast.transform.rotation, way, 140f * Time.deltaTime));
                    yield return null;
                }
            }
            float Roof(Vector3 floor) => Physics.SphereCast(floor + Vector3.up * .5f, .3f, Vector3.up, out var hit, 9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.distance + .8f : 9f;

            // A straight way with room over it for the throw.
            var start = beast.transform.position;
            var ways = GameServices.World.CaveSpots.OrderBy(s => Vector3.Distance(s.Position, start)).Where((s, i) => i % 3 == 0 && Roof(s.Position) > 4f).Take(90)
                .Select(s => Lane(new[] { s.Position }, 11f, 1.4f, false)).Where(l => l != null && l.Count > 8)
                .Select(l => (lane: l, roof: Enumerable.Range(2, 5).Min(m => Roof(l[m])))).OrderByDescending(l => Mathf.Min(l.roof, 4.8f) * 2f + Mathf.Min(l.lane.Count, 11)).ToList();
            if (ways.Count == 0) { Step("NOT: trailer: no way with a high roof"); yield break; }
            Step("trailer: " + ways.Count + " ways, the best roof is " + ways[0].roof.ToString("0.0", Plain) + " m");

            for (int take = 0; take < 4; take++)
            {
                var lane = ways[0].lane;
                if (take > 1) lane = ways.Select(w => w.lane).FirstOrDefault(l => Vector3.Distance(l[0], ways[0].lane[0]) > 6f) ?? lane;
                lane = LaneAt(take < 2 ? "-eatenat" : "-caughtat", 11f, 1.4f) ?? lane;
                var way = (lane[lane.Count - 1] - lane[0]).normalized;
                var side = new Vector3(way.z, 0f, -way.x);
                TrailerMeal meal = null;
                float held = 0f;
                // 0 while nothing happens, 1 while he is in the air, a little less while it chews.
                // A lamp on the side of the camera, so the throw and the maw are not black.
                var mark = new GameObject("Trailer mark").transform;
                void Lamp(Vector3 at)
                {
                    mark.position = at;
                    studio.Shine(mark, Vector3.zero, 34f, 11f);
                }
                float High()
                {
                    if (meal != null) held = Mathf.MoveTowards(held, meal.Chewing > .5f ? .55f : 1f, Time.deltaTime / .8f);
                    return Mathf.SmoothStep(0f, 1f, held);
                }
                float high = 0f, near = 0f;
                // It goes close to the maw when the maw closes.
                TrailerView Close(TrailerView far, float from)
                {
                    if (meal != null && meal.Chewing > -.25f) near = Mathf.MoveTowards(near, 1f, Time.deltaTime / .9f);
                    float k = Mathf.SmoothStep(0f, 1f, near);
                    if (k <= 0f) return far;
                    var at = meal.Mouth + Vector3.up * .25f;
                    return new TrailerView(Vector3.Lerp(far.Eye, Round(at, from, 2.9f, .15f), k), Vector3.Lerp(far.At, at, k), Mathf.Lerp(far.Fov, 52f, k));
                }

                if (take < 2)
                {
                    // ---------- stand very, very still ----------
                    float yaw = Quaternion.LookRotation(-way).eulerAngles.y;
                    var one = Enter(0, On(lane, 2.3f) + side * .75f, yaw);
                    var two = Enter(2, On(lane, 2.7f) - side * .55f, yaw);
                    one.Easy = two.Easy = true;
                    if (take == 0) one.EmptyHands();
                    one.Low(true);
                    two.Low(true);
                    one.Mood = two.Mood = FaceMood.Scared;
                    var goal = two.At + way * 1.95f;
                    if (TrailerActor.Ground(goal, .8f, out var under)) goal = under;
                    studio.Eye(() => new TrailerView(On(lane, .2f) + Vector3.up * .8f, On(lane, 5f) + Vector3.up * 1.1f, 50f));
                    Bring(On(lane, lane.Count - 1.5f), two.At);
                    yield return Beat(1f);
                    StartCoroutine(Play());
                    IEnumerator Play()
                    {
                        yield return Beat(.5f);
                        StartCoroutine(Stalk(goal, 3.9f, two.At));
                        yield return Beat(1.5f);
                        one.Eyes = two.Head;
                        yield return Beat(.9f);
                        two.Eyes = two.At + way * 2f - side * 2f + Vector3.up * 1.5f;
                        yield return Beat(1f);
                        // He turns round and says hello.
                        two.Eyes = null;
                        two.Look = goal + Vector3.up * 1.9f;
                        yield return Beat(1.3f);
                        two.Low(false);
                        two.Does = Gesture.Wave;
                        yield return Beat(1.1f);
                        meal = two.Feed(beast.GetComponent<MonsterAI>());
                        Step("trailer: eaten, " + (meal.Toss ? "thrown " + meal.Peak.ToString("0.0", Plain) + " m up" : "NOT thrown, pulled in") + ", held " + meal.Holds);
                        one.Mood = FaceMood.Terror;
                        for (float t = 0f; t < 3.4f; t += Time.deltaTime) { one.Eyes = two.Middle; yield return null; }
                        // The other one looks at us and does not move.
                        one.Eyes = On(lane, .1f) + Vector3.up * .9f;
                        yield return Await(() => meal.Over, 5f, "trailer: swallowed");
                        for (float t = 0f; t < 2f && beast; t += Time.deltaTime)
                        {
                            beast.transform.rotation = Quaternion.RotateTowards(beast.transform.rotation, Quaternion.LookRotation(Vector3.ProjectOnPlane(one.At - beast.transform.position, Vector3.up)), 55f * Time.deltaTime);
                            yield return null;
                        }
                    }
                    var middle = Vector3.Lerp(two.At, goal, .5f);
                    float from = BestSide(middle + Vector3.up * 1.4f, Quaternion.LookRotation(-side - way * .35f).eulerAngles.y, 4.4f, .1f, 8f);
                    Lamp(take == 0 ? On(lane, 1.2f) - side * 1.4f + Vector3.up * 3f : Round(middle, from + 25f, 2.4f, 3f));
                    yield return Shoot("36_eaten_" + (take == 0 ? "front" : "side"), 11.6f, t =>
                    {
                        high = High();
                        return take == 0
                            ? new TrailerView(On(lane, .1f) + side * .5f + Vector3.up * .72f, On(lane, 4.2f) - side * .1f + Vector3.up * (1.15f + .75f * high), 48f + 14f * high)
                            : Close(new TrailerView(Round(middle + Vector3.up * 1.2f, from + 1.2f * t, 4.5f, -.1f), middle + Vector3.up * (1.35f + .55f * high), 54f + 8f * high), from + 12f);
                    });
                }
                else
                {
                    // ---------- caught ----------
                    float yaw = Quaternion.LookRotation(-way).eulerAngles.y;
                    var one = Enter(0, On(lane, 3.6f), yaw);
                    var last = On(lane, 5.1f);
                    one.Easy = true;
                    one.Fixed = yaw;
                    one.Mood = FaceMood.Terror;
                    one.EmptyHands();
                    var goal = last - way * 1.95f;
                    if (TrailerActor.Ground(goal, .8f, out var under)) goal = under;
                    Bring(On(lane, .2f), one.At);
                    var middle = Vector3.Lerp(last, goal, .5f);
                    float from = BestSide(middle + Vector3.up * 1.4f, Quaternion.LookRotation(take == 2 ? side : -side - way * .7f).eulerAngles.y, 4.4f, .1f, 8f);
                    studio.Eye(() => new TrailerView(Round(middle + Vector3.up * 1.2f, from, 4.5f, -.1f), middle + Vector3.up * 1.35f, 54f));
                    yield return Beat(1f);
                    StartCoroutine(Play());
                    IEnumerator Play()
                    {
                        yield return Beat(.5f);
                        StartCoroutine(Stalk(goal, 1.8f, last));
                        one.Does = Gesture.Panic;
                        one.Speed = 1.2f;
                        one.Go(last);
                        yield return Beat(1.95f);
                        meal = one.Feed(beast.GetComponent<MonsterAI>());
                        Step("trailer: eaten, " + (meal.Toss ? "thrown " + meal.Peak.ToString("0.0", Plain) + " m up" : "NOT thrown, pulled in") + ", held " + meal.Holds);
                    }
                    Lamp(Round(middle, from + 25f, 2.4f, 3f));
                    yield return Shoot("37_eaten_" + (take == 2 ? "side" : "half"), 7.4f, t =>
                    {
                        high = High();
                        return Close(new TrailerView(Round(middle + Vector3.up * 1.2f, from + 1.5f * t, 4.5f, -.1f), middle + Vector3.up * (1.35f + .55f * high), 54f + 8f * high), from + 12f);
                    });
                }
                ExitAll();
                Destroy(mark.gameObject);
                yield return Beat(1f);
            }
            if (beast && beast.IsSpawned) beast.Despawn();
        }

        // ---------- the gnomes ----------

        private IEnumerator SceneGnomes()
        {
            studio.Reach = 18f;
            studio.Light = 11f;
            if (Lairs) Lairs.AtOnce = true;
            yield return Await(() => Ring, 60f, "trailer: the ring is in the cave");
            if (!came) yield break;
            var ring = Ring;
            var place = Clearing();
            var one = Enter(1, place, 0f);
            studio.Eye(() => new TrailerView(place + new Vector3(2f, 2f, 2f), place + Vector3.up * .5f, 55f));
            yield return Await(() => ring.Count >= ring.rules.minCount, 60f, "trailer: the gnomes came");
            if (!came) yield break;
            yield return Beat(2f);
            var two = Enter(2, TrailerActor.Ground(place + Vector3.right * 1.1f, .7f, out var next) ? next : place + Vector3.right * .8f, 0f);
            two.Low(true);
            Vector3 Nearest() => Enumerable.Range(0, ring.Count).Select(i => ring.At(i).feet).OrderBy(f => Vector3.Distance(f, one.At)).First();
            one.Mood = two.Mood = FaceMood.Happy;
            two.EmptyHands();
            two.Does = Gesture.Wave;
            two.Talks = true;
            // Each of them watches one gnome for a while and then finds another, never both at once.
            one.Easy = two.Easy = true;
            bool watching = true, busy = false;
            StartCoroutine(Watch(one, 2.6f, 0));
            StartCoroutine(Watch(two, 3.3f, 1));
            IEnumerator Watch(TrailerActor who, float each, int rank)
            {
                int seen = -1;
                float left = 0f;
                while (watching)
                {
                    left -= Time.deltaTime;
                    if (left <= 0f && !(busy && who == one))
                    {
                        // Not the one just seen, and rather one in front than one behind.
                        var ahead = who.Body.forward;
                        float Worth(int i)
                        {
                            var way = Vector3.ProjectOnPlane(ring.At(i).feet - who.At, Vector3.up);
                            return way.magnitude + Vector3.Angle(ahead, way) / 45f + (i == seen ? 9f : 0f);
                        }
                        seen = Enumerable.Range(0, ring.Count).OrderBy(Worth).Skip(seen < 0 ? rank : 0).First();
                        left = each;
                    }
                    if (seen >= 0 && seen < ring.Count && !(busy && who == one)) who.Look = ring.At(seen).feet + Vector3.up * .3f;
                    yield return null;
                }
            }
            float side = BestSide(place + Vector3.up * .6f, 30f, 3.4f, .1f, 20f);
            yield return Shoot("30_gnomes", 6f, t => new TrailerView(Round(place + Vector3.up * .6f, side - 15f + 6f * t, 3.4f, -.05f + .06f * t), place + Vector3.up * .65f, 52f));

            // ---------- somebody touches one ----------
            bool angry = false;
            StartCoroutine(Hit());
            IEnumerator Hit()
            {
                yield return Beat(1.2f);
                busy = true;
                for (int i = 0; i < 12 && !angry; i++)
                {
                    var small = Nearest();
                    if (Vector3.Distance(small, one.At) > 1.5f)
                    {
                        one.Look = null;
                        one.Speed = 2.6f;
                        one.Go(small + (one.At - small).normalized * 1f);
                        yield return Beat(.6f);
                    }
                    one.Look = Nearest() + Vector3.up * .3f;
                    yield return Beat(i == 0 ? .9f : .3f);
                    one.Axe.StageSwing(.72f);
                    yield return Beat(.29f);
                    var eyes = one.At + Vector3.up * 1.6f;
                    var target = Nearest() + Vector3.up * .34f;
                    one.Look = target;
                    angry = ring.Strike(one.Id, eyes, (target - eyes).normalized, 3f, out _);
                    yield return Beat(.5f);
                }
            }
            yield return Shoot("31_touched", 14f, t => new TrailerView(Round(one.At + Vector3.up * .8f, side + 20f - 2f * t, 3.1f, .3f), one.At + Vector3.up * .6f, 50f), () => angry, false, 1.6f);
            watching = false;
            one.Look = two.Look = null;
            if (!angry) { Step("NOT: trailer: no gnome was hit"); yield break; }
            two.Low(false);
            two.Does = Gesture.None;
            two.Talks = false;
            one.Mood = two.Mood = FaceMood.Scared;
            var away = Quaternion.Euler(0f, side, 0f) * Vector3.forward;
            one.Look = one.At + away * 4f + Vector3.up * 1.5f;
            two.Look = two.At + away * 4f + Vector3.up * 1.5f;
            // The pack only frightens: both must still run in the last shot. And it grows only behind somebody's back, where
            // there is room: if nothing happens, the two turn round until there is.
            int bite = ring.rules.damage;
            ring.rules.damage = 0;
            bool waiting = true;
            StartCoroutine(TurnRound());
            IEnumerator TurnRound()
            {
                for (float turn = 50f; ; turn += 50f)
                {
                    yield return Beat(7f);
                    if (!waiting) yield break;
                    var to = Quaternion.Euler(0f, turn, 0f) * away;
                    one.Look = one.At + to * 4f + Vector3.up * 1.5f;
                    two.Look = two.At + to * 4f + Vector3.up * 1.5f;
                }
            }
            yield return Await(() => Large(ring), 90f, "trailer: the gnomes grow");
            waiting = false;
            if (!came) { ring.rules.damage = bite; yield break; }
            one.Look = one.At + away * 4f + Vector3.up * 1.5f;
            two.Look = two.At + away * 4f + Vector3.up * 1.5f;
            // The pack closes in from all sides. Whoever stands between the camera and the crew is not drawn.
            var pack = ring.transform.Cast<Transform>().Select(root => root.GetComponentsInChildren<Renderer>(true)).Where(all => all.Length > 0).ToArray();
            TrailerView Free(Vector3 from, Vector3 to, float fov)
            {
                var ahead = (one.At + Vector3.up - from).normalized;
                float crewAt = Vector3.Dot(one.At + Vector3.up - from, ahead);
                foreach (var gnome in pack)
                {
                    var box = gnome[0].bounds;
                    foreach (var part in gnome) box.Encapsulate(part.bounds);
                    bool before = Vector3.Dot(box.center - from, ahead) < crewAt + .2f;
                    foreach (var part in gnome) part.forceRenderingOff = before;
                }
                return new TrailerView(from, to, fov);
            }
            yield return Shoot("32_large", 2.9f, t => Free(Round(one.At + Vector3.up * .9f, side, 3.6f, .05f + .05f * t), one.At + Vector3.up * 1.3f, 58f));
            var lane = Lane(new[] { one.At, two.At }, 14f, .9f);
            if (lane != null)
            {
                one.Look = two.Look = null;
                one.Speed = 5.4f;
                two.Speed = 5.1f;
                one.Mood = two.Mood = FaceMood.Terror;
                two.Does = Gesture.Panic;
                var way = (lane[lane.Count - 1] - lane[0]).normalized;
                one.Go(lane[lane.Count - 1]);
                two.Go(On(lane, lane.Count - 2.2f));
                yield return Shoot("33_away", 3.2f, t => Free(one.At + way * 3.2f + Vector3.up * .9f, one.At - way * .5f + Vector3.up * 1.3f, 64f));
            }
            ring.rules.damage = bite;
        }
    }
}
