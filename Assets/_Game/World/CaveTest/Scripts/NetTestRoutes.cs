using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MineYourBusiness.Monsters;
using UnityEngine;

namespace CaveTest
{
    /// Self-test "routes": the monster crawls from place to place through many caves with its own route finder (CrawlRoute).
    /// Wherever it stops on its way, it has to find a way on: a place without one would hold it there for the whole shift.
    /// Every second stop is pushed against the rock. Some of those lie inside a mushroom or between two rocks, so 2 % may fail.
    /// "-caves 5" and "-firstseed 1" as in the test "ores", "-cave 1" only one type, "-legs 60" ways in each cave,
    /// "-from x y z -to x y z" one way more.
    public partial class NetTest
    {
        static Vector3? Where(string name)
        {
            var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, name); if (i < 0 || i + 3 >= a.Length) return null; var v = Vector3.zero;
            for (int k = 0; k < 3; k++) v[k] = float.Parse(a[i + 1 + k], System.Globalization.CultureInfo.InvariantCulture); return v;
        }

        IEnumerator Routes()
        {
            yield return null; int caves = Number("-caves", 5), first = Number("-firstseed", 1), only = Number("-cave", -1), legs = Number("-legs", 60); var back = g.player.transform.position; g.lobby.gameObject.SetActive(false); g.train.gameObject.SetActive(false);
            for (int type = 0; type < 3; type++)
            {
                if (only >= 0 && type != only) continue; int ways = 0, stops = 0, held = 0, tight = 0, stuck = 0, none = 0, through = 0, inside = 0; float slowest = 0;
                for (int k = 0; k < caves; k++)
                {
                    int seed = first + k; var job = Job(type, seed); while (!job.IsCompleted) yield return null;
                    if (job.IsFaulted) { Ok(false, (CaveType)type + " " + seed + " could not be built: " + job.Exception.InnerException); continue; }
                    var w = World.Create(g, job.Result); g.player.Teleport(w.spawn, w.spawnYaw); Physics.SyncTransforms(); yield return null;
                    var route = new CrawlRoute(); var dice = new System.Random(seed); var spots = w.Spots.Select(s => s.Position).ToList(); var from = Where("-from"); var to = Where("-to");
                    if (from.HasValue && to.HasValue)
                    {
                        bool ok = route.Plan(from.Value, to.Value); W("way from " + from.Value.ToString("0.000") + " to " + to.Value.ToString("0.000") + ": " + (ok ? "found, " + Length(route, from.Value).ToString("0.0") + " m" : "NONE") + "; touching within .285: " + Touching(from.Value, .285f) + "; within .31: " + Touching(from.Value, .31f) + "; within .62: " + Touching(from.Value, .62f));
                    }
                    for (int leg = 0; leg < legs; leg++)
                    {
                        var a = route.SurfacePoint(spots[dice.Next(spots.Count)] + Vector3.up * .3f, Vector3.up); var near = spots.Where(s => Vector3.Distance(s, a) > 4 && Vector3.Distance(s, a) < 14 && Mathf.Abs(s.y - a.y) < 3).ToList(); if (near.Count == 0) continue; var b = near[dice.Next(near.Count)];
                        ways++; if (!route.Plan(a, b)) { none++; continue; }
                        var stations = new List<Vector3>(); var at = a; while (!route.Done) { var next = route.Current.Point; stations.Add(Vector3.Lerp(at, next, (float)dice.NextDouble())); stations.Add(next); at = next; route.Advance(); }
                        // from a few stops on the way back to the start
                        for (int i = 0; i < 6 && stations.Count > 0; i++)
                        {
                            var stop = stations[dice.Next(stations.Count)]; if (Vector3.Distance(stop, a) < 1.5f) continue; stops++;
                            // every second time it leans on the rock beside it, as after a jump that ended at a wall
                            RaycastHit rock; var side = new Vector3((float)dice.NextDouble() - .5f, (float)dice.NextDouble() - .5f, (float)dice.NextDouble() - .5f).normalized; if (i % 2 == 1 && Physics.Raycast(stop, side, out rock, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) stop = rock.point + rock.normal * (.12f + .15f * (float)dice.NextDouble());
                            bool leans = Physics.CheckSphere(stop, .285f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore); if (leans) tight++; float t = Time.realtimeSinceStartup;
                            if (!route.Plan(stop, a)) { held++; if (leans) stuck++; if (held <= 12) W("  held " + (CaveType)type + " " + seed + ": at " + stop.ToString("0.000") + ", touching " + Touching(stop, .285f)); }
                            slowest = Mathf.Max(slowest, Time.realtimeSinceStartup - t);
                            // no step of the way may lead out of the cave through a wall. Back in is fine, for a body that was pushed into the rock
                            for (var here = stop; !route.Done; route.Advance()) { var next = route.Current.Point; string wall = Wall(here, next); if (Wall(next, here) != null) inside++; if (wall != null && through++ < 12) W("  through " + (CaveType)type + " " + seed + ": from " + here.ToString("0.000") + " to " + next.ToString("0.000") + ", " + wall + (leans ? ", leaning" : "")); here = next; }
                        }
                        if (leg % 5 == 4) yield return null;
                    }
                    w.gameObject.SetActive(false); Destroy(w.gameObject); yield return null; yield return Resources.UnloadUnusedAssets();
                }
                Ok(through == 0, (CaveType)type + ": no way leads out through rock (" + through + " steps do, " + inside + " lead back in)");
                Ok(held == stuck && stuck * 50 <= tight, (CaveType)type + ", " + caves + " caves: from every stop the monster finds a way on, held at " + held + " of " + stops + " (" + tight + " of them leaning on a rock, held there " + stuck + "), no way at all for " + none + " of " + ways + " ways, planning took " + (slowest * 1000).ToString("0") + " ms at most");
            }
            g.lobby.gameObject.SetActive(true); g.train.gameObject.SetActive(true); g.player.Teleport(back, 0); End();
        }
        static string Wall(Vector3 a, Vector3 b) { RaycastHit h; return Physics.Linecast(a, b, out h, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && CrawlRoute.Surface(h.collider) ? h.collider.name : null; }
        static float Length(CrawlRoute r, Vector3 at) { float l = 0; while (!r.Done) { l += Vector3.Distance(at, r.Current.Point); at = r.Current.Point; r.Advance(); } return l; }
        static string Touching(Vector3 p, float r) { return string.Join(", ", Physics.OverlapSphere(p, r, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Select(c => c.name + " (" + c.GetType().Name + ")").DefaultIfEmpty("nothing")); }
    }
}
