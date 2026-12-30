using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // -netsmoke host|client -walls [-cave <0 to 2>] [-seed <n>] [-alone]
    // Digs a lot of bare wall in one cave: many blows into the same places, places all over the cave, thin walls too.
    // Can the wall be seen through, can a player walk through it or fall out, does the client show the same dents, also
    // when its cave is ready long after the first blows. Then thousands of dents, and what they cost.
    // With -alone there is no client and the frames are measured before and after.
    public sealed partial class NetSmoke
    {
        private const int HitsInOnePlace = 40;
        private bool wallsRun;

        private static int Number(string name, int otherwise) => int.TryParse(Arg(Environment.GetCommandLineArgs(), name), out int n) ? n : otherwise;

        // The face of the rock at a set of points, as this machine shows it.
        private static string Faces()
        {
            var world = GameServices.World;
            var spots = world.WallSpots;
            long sum = 0;
            for (int i = 0; i < spots.Count; i += Mathf.Max(1, spots.Count / 60))
            {
                var p = world.WallFace(spots[i].Position, spots[i].Normal);
                unchecked { sum = sum * 31 + Mathf.RoundToInt(p.x * 100f) * 7 + Mathf.RoundToInt(p.y * 100f) * 13 + Mathf.RoundToInt(p.z * 100f); }
            }
            return world.WallDents + " dents, faces " + sum.ToString("x");
        }

        private static List<string> Solids() => FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Where(c => c.enabled && c.sharedMesh)
            .Select(c => c.name + " " + c.transform.position + " " + c.sharedMesh.GetInstanceID() + " " + c.sharedMesh.vertexCount).OrderBy(s => s, StringComparer.Ordinal).ToList();

        // The rock has to stay as it was. Crates, springy caps and the like may move while people walk about.
        private void SameRock(List<string> before, string what)
        {
            var moved = Solids().Except(before).ToList();
            int rock = moved.Count(s => s.StartsWith("Kawalek", StringComparison.Ordinal));
            if (moved.Count > 0) Step("walls: not as before: " + string.Join("; ", moved.Take(6)));
            Check(rock == 0 && before.Count(s => s.StartsWith("Kawalek", StringComparison.Ordinal)) > 20, what);
        }

        // Walls a pickaxe can reach, all over the cave, found the way a player would: from where one can stand.
        private static List<RaycastHit> Walls(int most, System.Random random)
        {
            var found = new List<RaycastHit>();
            var spots = GameServices.World.CaveSpots;
            for (int i = 0; i < most * 12 && found.Count < most; i++)
            {
                var from = spots[random.Next(spots.Count)].Position + Vector3.up * (.5f + 1.5f * (float)random.NextDouble());
                var way = Quaternion.Euler(-25f + 50f * (float)random.NextDouble(), 360f * (float)random.NextDouble(), 0f) * Vector3.forward;
                if (Physics.Raycast(from, way, out var hit, 14f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.collider is MeshCollider &&
                    !hit.collider.GetComponentInParent<Unity.Netcode.NetworkObject>() && Mathf.Abs(hit.normal.y) < .7f) found.Add(hit);
            }
            return found;
        }

        // Metres from the wall that stops a player to the rock that is seen there now. Above .7 there is none: a hole.
        private static float Behind(Vector3 point, Vector3 normal)
        {
            var world = GameServices.World;
            var face = world.WallFace(point, normal);
            return face == point ? float.MaxValue : Vector3.Dot(point - face, normal);
        }

        // Points of the same wall round this one, as the wall that stops a player has them.
        private static List<Vector3> Grid(RaycastHit wall)
        {
            var found = new List<Vector3>();
            var side = Vector3.Cross(Vector3.up, wall.normal).normalized;
            var up = Vector3.Cross(wall.normal, side);
            for (int x = -3; x <= 3; x++)
                for (int y = -3; y <= 3; y++)
                    if (Physics.Raycast(wall.point + wall.normal * .6f + side * (x * .15f) + up * (y * .15f), -wall.normal, out var hit, 1.3f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.collider == wall.collider) found.Add(hit.point);
            return found;
        }

        private IEnumerator WallsRide()
        {
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 8f, "walls: the train stands at the platform");
            if (failed) yield break;
            yield return Wait(1f);
            Check(Seat(Host ? HostSeat : ClientSeat), "walls: this player stands in the first car");
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 150f, "walls: the shift has begun");
        }

        private IEnumerator WallsHost()
        {
            bool alone = Array.IndexOf(Environment.GetCommandLineArgs(), "-alone") >= 0;
            int cave = Number("-cave", 0);
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == (alone ? 1 : 2) && Day != null && Line != null, 60f, "the players stand in the lobby");
            if (failed) yield break;
            UnityEngine.Random.InitState(Number("-seed", 7));
            AllCaves();
            Line.Order(cave);
            yield return WallsRide();
            if (failed) yield break;
            var world = GameServices.World;
            var random = new System.Random(5);
            yield return Until(() => Veins.Placed, 20f, "walls: all ores are in the walls");
            var settings = Part<MiningSettings>(Self.GetComponent<PlayerInteractor>(), "settings");
            var solids = Solids();
            Check(solids.Count > 0, "walls: " + solids.Count + " mesh colliders");
            var frames = new List<float>();
            var view = world.CaveSpots[world.CaveSpots.Count / 2].Position + Vector3.up * .08f;
            if (alone)
            {
                GameServices.LocalBody.Teleport(view, 0f);
                yield return Wait(1f);
                yield return Round("walls untouched", frames, true);
            }
            if (!alone) yield return Until(() => Marked("client", "blind"), 60f, "walls: the client looks away");

            // ---------- the same places again and again ----------
            var walls = Walls(400, random);
            int refused = walls.Count(w => !world.CanDent(w.point, w.normal)), places = 0, blows = 0, holes = 0, most = 0;
            float deepest = 0f;
            Step("measure walls: " + walls.Count + " places aimed at, " + refused + " of them give nothing (thin, beside a passage, floor or props)");
            foreach (var wall in walls.Where(w => world.CanDent(w.point, w.normal)).Take(12))
            {
                places++;
                int here = 0;
                // Where the rock already lay far behind the wall before the first blow, digging made no hole.
                var grid = Grid(wall);
                var closed = grid.Select(p => Behind(p, wall.normal) < 1f).ToList();
                for (int i = 0; i < HitsInOnePlace; i++)
                {
                    var side = Vector3.Cross(Vector3.up, wall.normal).normalized;
                    var at = wall.point + side * (.15f * Mathf.Sin(i * 2.4f)) + Vector3.up * (.15f * Mathf.Cos(i * 2.4f));
                    if (GameServices.Digger.ServerDig(at, wall.normal, settings.dentRadius, settings.dentDepth)) here++;
                    yield return null;
                    yield return null;
                }
                blows += here;
                most = Mathf.Max(most, here);
                yield return Wait(.3f);
                for (int i = 0; i < grid.Count; i++)
                {
                    if (!closed[i]) continue;
                    float behind = Behind(grid[i], wall.normal);
                    if (behind > 1f)
                    {
                        holes++;
                        Step("hole at " + grid[i].ToString("0.00") + ", wall " + wall.point.ToString("0.00") + ", normal " + wall.normal.ToString("0.00"));
                        if (holes == 1)
                        {
                            GameServices.LocalBody.Teleport(wall.point + Vector3.ProjectOnPlane(wall.normal, Vector3.up).normalized * 1.6f + Vector3.down * .9f, 0f);
                            yield return Wait(.8f);
                            LookAt(grid[i]);
                            yield return Wait(.3f);
                            yield return Snap("wall_hole_cave" + cave);
                        }
                    }
                    else deepest = Mathf.Max(deepest, behind);
                }
                if (places == 1 && alone)
                {
                    GameServices.LocalBody.Teleport(wall.point + Vector3.ProjectOnPlane(wall.normal, Vector3.up).normalized * 1.6f + Vector3.down * .9f, 0f);
                    yield return Wait(.8f);
                    LookAt(wall.point);
                    yield return Wait(.3f);
                    yield return Snap("wall_dug_cave" + cave);
                }
            }
            Check(places > 0 && blows > 0, "walls: " + places + " places hit " + HitsInOnePlace + " times each gave " + blows + " dents, at most " + most + " in one place");
            Check(holes == 0, "walls: no hole to look through (" + holes + ")");
            Check(deepest < .6f, "walls: the deepest is " + deepest.ToString("0.00", Plain) + " m behind the wall that stops a player");

            // ---------- every place is dug out some day ----------
            const int enough = 24;
            int full = 0, endless = 0, longest = 0;
            foreach (var wall in walls.Where(w => world.CanDent(w.point, w.normal)).Skip(12).ToList())
            {
                if (full + endless == 20) break;
                if (!world.CanDent(wall.point, wall.normal)) continue;
                int here = 0;
                while (here < enough && world.CanDent(wall.point, wall.normal))
                {
                    if (!GameServices.Digger.ServerDig(wall.point, wall.normal, settings.dentRadius, settings.dentDepth)) break;
                    here++;
                    for (float t = 0f; t < 3f && world.WallDents != Dug().Count; t += Time.unscaledDeltaTime) yield return null;
                }
                longest = Mathf.Max(longest, here);
                if (world.CanDent(wall.point, wall.normal))
                {
                    endless++;
                    Step("walls: still takes blows after " + here + " at " + wall.point.ToString("0.00"));
                }
                else full++;
            }
            // Known: where the rock gives way least, a wall may take blows for ever. So this only measures.
            Step("measure walls: " + full + " places are dug out after at most " + longest + " blows, " + endless + " take blows for ever");

            // ---------- walking against them ----------
            var body = Self.GetComponent<CharacterController>();
            int walked = 0, through = 0, fallen = 0;
            foreach (var wall in walls.Where(w => w.point.y > -200f).Take(30))
            {
                var away = Vector3.ProjectOnPlane(wall.normal, Vector3.up).normalized;
                if (!Physics.Raycast(wall.point + away * .7f, Vector3.down, out var floor, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                var start = floor.point + Vector3.up * .08f;
                if (Physics.CheckCapsule(start + Vector3.up * .45f, start + Vector3.up * 1.4f, .3f, Physics.DefaultRaycastLayers & ~(1 << Self.gameObject.layer), QueryTriggerInteraction.Ignore)) continue;
                GameServices.LocalBody.Teleport(start, 0f);
                yield return Wait(.15f);
                for (int i = 0; i < 40; i++) body.Move(-away * .08f);
                yield return Wait(.1f);
                walked++;
                // Beside the place there may be a way on. Through the wall itself there must be none.
                var chest = start + Vector3.up * .9f;
                var gone = Self.position + Vector3.up * .9f - chest;
                if (Vector3.Dot(gone, -away) > 1.2f && Physics.Raycast(chest, gone.normalized, gone.magnitude, Physics.DefaultRaycastLayers & ~(1 << Self.gameObject.layer), QueryTriggerInteraction.Ignore) &&
                    Physics.Raycast(Self.position + Vector3.up * .9f, -gone.normalized, out var back, gone.magnitude) && back.collider == wall.collider) through++;
                if (Self.position.y < start.y - 6f) fallen++;
            }
            Check(walked > 5 && through == 0 && fallen == 0, "walls: walked against " + walked + " walls, through " + through + ", fell " + fallen);
            SameRock(solids, "walls: the rock that stops a player is the same as before the first blow");
            Write("DENTS " + Dug().Count + " a");
            Mark("same places");
            if (!alone) yield return Until(() => Marked("client", "caught up"), 120f, "walls: the client has caught up");
            if (failed) yield break;
            Write("FACES a " + Faces());
            Mark("faces a");

            // ---------- all over the cave ----------
            foreach (int goal in new[] { 1000, 2000, 4000, 6000 })
            {
                float worst = 0f, spent = 0f;
                int drawn = 0;
                for (float began = Time.time; Dug().Count < goal && Time.time - began < 60f;)
                {
                    foreach (var wall in Walls(6, random))
                        GameServices.Digger.ServerDig(wall.point, wall.normal, settings.dentRadius, settings.dentDepth);
                    yield return null;
                    worst = Mathf.Max(worst, Time.unscaledDeltaTime * 1000f);
                    spent += Time.unscaledDeltaTime * 1000f;
                    drawn++;
                }
                yield return Until(() => world.WallDents == Dug().Count, 60f, "walls: the host shows all " + Dug().Count + " dents");
                Step("measure walls at " + Dug().Count + " dents: a frame while digging " + (spent / Mathf.Max(1, drawn)).ToString("0.0", Plain) + " ms, the slowest " +
                     worst.ToString("0", Plain) + " ms, memory " + (GC.GetTotalMemory(false) >> 20) + " MB");
                // One blow at a time, the way players dig.
                float one = 0f, hardest = 0f;
                int count = 0;
                foreach (var wall in Walls(30, random))
                {
                    if (!GameServices.Digger.ServerDig(wall.point, wall.normal, settings.dentRadius, settings.dentDepth)) continue;
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    Veins.SendMessage("ShowDents");
                    float took = (float)watch.Elapsed.TotalMilliseconds;
                    one += took;
                    hardest = Mathf.Max(hardest, took);
                    count++;
                    yield return null;
                    yield return null;
                }
                Step("measure walls at " + Dug().Count + " dents: one more blow takes " + (one / Mathf.Max(1, count)).ToString("0.0", Plain) + " ms, at most " + hardest.ToString("0.0", Plain) + " ms");
                if (alone)
                {
                    GameServices.LocalBody.Teleport(view, 0f);
                    yield return Wait(1.5f);
                    yield return Round("walls at " + Dug().Count, frames, true);
                }
                if (Dug().Count < goal) break;
            }
            int all = Dug().Count;
            GameServices.Digger.ServerDig(walls[0].point, walls[0].normal, settings.dentRadius, settings.dentDepth, true);
            yield return Wait(.5f);
            Check(Dug().Count <= 6000, "walls: the list stops at " + Dug().Count + " (" + all + " before one more blow)");
            SameRock(solids, "walls: the rock that stops a player is still the same");
            Write("DENTS " + Dug().Count + " b");
            Mark("everywhere");
            if (!alone) yield return Until(() => Marked("client", "all"), 120f, "walls: the client shows all of them");
            Write("FACES b " + Faces());
            Mark("faces b");
            yield return Wait(4f);
        }

        private static Unity.Netcode.NetworkList<WallDent> Dug() => Part<Unity.Netcode.NetworkList<WallDent>>(Veins, "dents");

        private IEnumerator WallsClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 30f, "the client stands in the lobby");
            if (failed) yield break;
            yield return WallsRide();
            if (failed) yield break;
            // As if its cave took much longer: nothing is shown until the host is through with the first part.
            Veins.enabled = false;
            Mark("blind");
            yield return Until(() => Marked("host", "same places"), 200f, "walls: the host has dug");
            Check(GameServices.World.WallDents < Dug().Count, "walls: this cave is behind, " + GameServices.World.WallDents + " of " + Dug().Count + " dents");
            Veins.enabled = true;
            float since = Time.time;
            yield return Until(() => GameServices.World.WallDents == Dug().Count && Dug().Count > 0, 60f, "walls: the late cave shows " + Dug().Count + " dents");
            Step("measure walls: caught up in " + (Time.time - since).ToString("0.0", Plain) + " s");
            Mark("caught up");
            yield return Until(() => Marked("host", "faces a"), 60f, "walls: the host wrote its faces");
            Check(Read("host", "FACES a") == Faces(), "walls: the late cave looks the same (" + Faces() + ", host " + Read("host", "FACES a") + ")");
            yield return Until(() => Marked("host", "everywhere"), 400f, "walls: the host is through");
            string count = Read("host", "DENTS");
            yield return Until(() => count != null && count.StartsWith(GameServices.World.WallDents + " ") && GameServices.World.WallDents == Dug().Count, 90f, "walls: the client shows all (" + count + ")");
            Mark("all");
            yield return Until(() => Marked("host", "faces b"), 60f, "walls: the host wrote its faces again");
            Check(Read("host", "FACES b") == Faces(), "walls: both caves look the same (" + Faces() + ", host " + Read("host", "FACES b") + ")");
        }
    }
}
