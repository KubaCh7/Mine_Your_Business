using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MineYourBusiness.Core;
using MineYourBusiness.Monsters;
using MineYourBusiness.Player;
using UnityEngine;

namespace CaveTest
{
    /// Self-test "pits": builds many caves of every type, lays their ores and lets the spiders choose their pits (PitSites).
    /// Then it walks the cave with a body the size of a player, once without the pits and once with every pit closed off as
    /// far as its hand reaches. A free spot reached only without them means that a pit lies in the only way.
    /// "-caves 10" and "-firstseed 1" as in the test "ores".
    public partial class NetTest
    {
        IEnumerator Pits()
        {
            yield return null;
            var settings = Resources.FindObjectsOfTypeAll<CaveOreSettings>().FirstOrDefault(); var rules = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings"); Ok(settings && rules, "the settings of the ores and of the spiders are there"); if (!settings || !rules) { End(); yield break; }
            int caves = Number("-caves", 10), first = Number("-firstseed", 1); var catalog = OreCatalog.Main; var back = g.player.transform.position; g.lobby.gameObject.SetActive(false); g.train.gameObject.SetActive(false);
            for (int type = 0; type < 3; type++)
            {
                int total = 0, fewest = 99, atRocks = 0, closed = 0, station = 0, rail = 0, carts = 0; float nearest = 999, slowest = 0; var next = Job(type, first);
                for (int k = 0; k < caves; k++)
                {
                    int seed = first + k; var job = next; next = k + 1 < caves ? Job(type, seed + 1) : null; while (!job.IsCompleted) yield return null;
                    if (job.IsFaulted) { Ok(false, (CaveType)type + " " + seed + " could not be built: " + job.Exception.InnerException); continue; }
                    var w = World.Create(g, job.Result); g.player.Teleport(w.spawn, w.spawnYaw); Physics.SyncTransforms(); yield return null;
                    var places = new List<CaveOres.Place>(); CaveOres.Plan(catalog, settings, w.Spots, w.cave.spec.pay, new System.Random(seed), null, places);
                    var things = new GameObject("Rocks"); foreach (var p in places) { var s = new GameObject("Rock").AddComponent<SphereCollider>(); s.transform.SetParent(things.transform, false); s.transform.position = p.Spot.Position + Vector3.up * .4f; s.radius = Rock; }
                    Physics.SyncTransforms(); Random.InitState(seed); float t = Time.realtimeSinceStartup; var sites = new PitSites(w, rules.grabRadius); var pits = new List<Vector3>(); var rocks = places.Select(p => p.Spot.Position).ToList(); Vector3 at;
                    while (pits.Count < rules.maxPits && sites.Choose(pits, rocks, out at)) pits.Add(at); slowest = Mathf.Max(slowest, Time.realtimeSinceStartup - t); total += pits.Count; fewest = Mathf.Min(fewest, pits.Count);
                    foreach (var p in pits)
                    {
                        nearest = Mathf.Min(nearest, Vector3.Distance(p, w.spawn)); if (rocks.Any(r => Vector3.Distance(r, p) < 3.6f)) atRocks++;
                        if (w.cave.RoomAt(p) == w.cave.station) station++; if (w.cave.NearRail(p, 5)) rail++; if (w.track.Any(s => Vector3.Distance(s, p) < 2.5f)) carts++;
                    }
                    var goals = w.Spots.Where(s => pits.All(p => Vector3.Distance(p, s.Position) > rules.grabRadius + 1.5f)).Select(s => new CaveOres.Place { Spot = s, Stand = s.Position }).ToList(); var before = Walk(w.spawn, goals);
                    var holes = new GameObject("Pits"); foreach (var p in pits) { var c = new GameObject("Pit").AddComponent<CapsuleCollider>(); c.transform.SetParent(holes.transform, false); c.transform.position = p + Vector3.up; c.radius = rules.grabRadius - .3f; c.height = 6; }
                    Physics.SyncTransforms(); var lost = Walk(w.spawn, goals).Except(before).ToList(); if (lost.Count > 0) { closed++; W("closed " + (CaveType)type + " " + seed + ": " + lost.Count + " of " + goals.Count + " spots, first " + goals[lost[0]].Stand.ToString("0.0") + ", pits " + string.Join(" ", pits.Select(p => p.ToString("0.0")))); }
                    things.SetActive(false); Destroy(things); holes.SetActive(false); Destroy(holes); w.gameObject.SetActive(false); Destroy(w.gameObject); yield return null; if (k % 10 == 9) yield return Resources.UnloadUnusedAssets();
                }
                string n = (CaveType)type + ", " + caves + " caves: ";
                Ok(fewest >= rules.minPits, n + "at least " + rules.minPits + " pits in each, fewest " + fewest + ", " + total + " together, " + atRocks + " of them at an ore, choosing took " + (slowest * 1000).ToString("0") + " ms at most");
                Ok(closed == 0, n + "no pit lies in the only way to a place, closed in " + closed + " caves");
                Ok(station == 0 && rail == 0 && nearest >= 14, n + "none at the train stop (" + station + ") or at its rails (" + rail + "), the nearest " + N(nearest) + " m from the stop");
                Ok(carts == 0, n + "none on the rails of the mine carts (" + carts + ")");
            }
            g.lobby.gameObject.SetActive(true); g.train.gameObject.SetActive(true); g.player.Teleport(back, 0); End();
        }
    }
}
