using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// Self-test "ores": builds many caves of every type one after another, lets CaveOres plan their ores and walks from
    /// the train stop to every one of them with a body the size of a player, the rocks standing in the way.
    /// "-caves 100" on the command line sets how many of each type (30 otherwise), "-firstseed 1" where the seeds start.
    public partial class NetTest
    {
        const float Cell = .5f, Climb = .6f, Rock = .85f;

        static int Number(string name, int normal)
        {
            var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, name), n;
            return i >= 0 && i + 1 < a.Length && int.TryParse(a[i + 1], out n) ? n : normal;
        }

        IEnumerator Ores()
        {
            yield return null;
            var settings = Resources.FindObjectsOfTypeAll<CaveOreSettings>().FirstOrDefault(); Ok(settings, "the ore settings are there"); if (!settings) { End(); yield break; }
            int caves = Number("-caves", 30), first = Number("-firstseed", 1); var catalog = OreCatalog.Main; var back = g.player.transform.position;
            // the caves stand at the coordinates of the lobby
            g.lobby.gameObject.SetActive(false); g.train.gameObject.SetActive(false);
            for (int type = 0; type < 3; type++)
            {
                int total = 0, fewest = 999, most = 0, unreached = 0, blocked = 0, off = 0, spotsLow = 9999; float worst = 0, slowest = 0; var kinds = new HashSet<int>(); var next = Job(type, first);
                for (int k = 0; k < caves; k++)
                {
                    int seed = first + k; var job = next; next = k + 1 < caves ? Job(type, seed + 1) : null; while (!job.IsCompleted) yield return null;
                    if (job.IsFaulted) { Ok(false, (CaveType)type + " " + seed + " could not be built: " + job.Exception.InnerException); continue; }
                    var w = World.Create(g, job.Result); g.player.Teleport(w.spawn, w.spawnYaw); Physics.SyncTransforms(); yield return null;
                    var places = new List<CaveOres.Place>(); float pay = w.cave.spec.pay, pool = catalog.PoolFor(pay), t = Time.realtimeSinceStartup;
                    CaveOres.Plan(catalog, settings, w.Spots, pay, new System.Random(seed), null, places); slowest = Mathf.Max(slowest, Time.realtimeSinceStartup - t);
                    int sum = places.Sum(p => p.Ore.Value); float error = Mathf.Abs(sum - pool) / pool; worst = Mathf.Max(worst, error); spotsLow = Mathf.Min(spotsLow, w.Spots.Count);
                    if (error > settings.tolerance) { off++; W("off " + (CaveType)type + " " + seed + ": $" + sum + " in " + places.Count + " ores, " + w.Spots.Count + " spots"); }
                    total += places.Count; fewest = Mathf.Min(fewest, places.Count); most = Mathf.Max(most, places.Count); foreach (var p in places) kinds.Add(p.Ore.TypeId);
                    var rocks = new GameObject("Rocks"); foreach (var p in places) { var s = new GameObject("Rock").AddComponent<SphereCollider>(); s.transform.SetParent(rocks.transform, false); s.transform.position = p.Spot.Position + Vector3.up * .4f; s.radius = Rock; }
                    Physics.SyncTransforms(); var lost = Walk(w.spawn, places);
                    if (lost.Count > 0)
                    {
                        rocks.SetActive(false); Physics.SyncTransforms(); var still = Walk(w.spawn, places); unreached += lost.Count; blocked += lost.Count(i => !still.Contains(i));
                        W("not reached " + (CaveType)type + " " + seed + ": " + string.Join(", ", lost.Select(i => "room " + places[i].Spot.Room + " at " + places[i].Spot.Position.ToString("0") + (still.Contains(i) ? "" : " BLOCKED BY A ROCK"))));
                    }
                    rocks.SetActive(false); Destroy(rocks); w.gameObject.SetActive(false); Destroy(w.gameObject); yield return null; if (k % 10 == 9) { yield return Resources.UnloadUnusedAssets(); W("  " + (CaveType)type + ": " + (k + 1) + " caves done"); }
                }
                string n = (CaveType)type + ", " + caves + " caves: ";
                Ok(off == 0, n + "the sum is within " + (settings.tolerance * 100).ToString("0.#") + " % of $" + catalog.PoolFor(CaveSpec.Get((CaveType)type).pay).ToString("0") + ", worst " + (worst * 100).ToString("0.00") + " %, off in " + off);
                Ok(blocked == 0, n + "no rock stands in the way to another ore, blocked " + blocked);
                Ok(unreached == 0, n + "a player can walk to every ore, not reached " + unreached + " of " + total);
                W("OK   " + n + fewest + " to " + most + " ores, " + (total / (float)caves).ToString("0.0") + " on average, " + kinds.Count + " kinds, at least " + spotsLow + " spots, planning took " + (slowest * 1000).ToString("0") + " ms at most");
            }
            g.lobby.gameObject.SetActive(true); g.train.gameObject.SetActive(true); g.player.Teleport(back, 0); End();
        }

        static Task<Cave> Job(int type, int seed) { return Task.Run(() => Cave.Make((CaveType)type, seed)); }

        /// Walks over the floor of the cave in steps of half a metre, without a jump, and returns the ores it never came near
        static List<int> Walk(Vector3 from, List<CaveOres.Place> places)
        {
            var left = new List<int>(); for (int i = 0; i < places.Count; i++) left.Add(i); var seen = new HashSet<Vector3Int>(); var open = new Queue<Vector3>(); RaycastHit hit; int mask = ~((1 << Loose.Man) | (1 << Loose.Small) | (1 << 2));
            if (!Physics.Raycast(from + Vector3.up, Vector3.down, out hit, 4, mask, QueryTriggerInteraction.Ignore)) return left; open.Enqueue(hit.point); seen.Add(Key(hit.point));
            while (open.Count > 0 && left.Count > 0)
            {
                var p = open.Dequeue(); for (int i = left.Count - 1; i >= 0; i--) if ((places[left[i]].Stand - p).sqrMagnitude < 1) left.RemoveAt(i);
                for (int k = 0; k < 8; k++)
                {
                    var q = p + new Vector3(k == 0 || k == 4 || k == 5 ? Cell : k == 1 || k == 6 || k == 7 ? -Cell : 0, 0, k == 2 || k == 4 || k == 6 ? Cell : k == 3 || k == 5 || k == 7 ? -Cell : 0);
                    if (!Physics.Raycast(q + Vector3.up * 1.1f, Vector3.down, out hit, 1.1f + Climb, mask, QueryTriggerInteraction.Ignore) || hit.point.y - p.y > Climb) continue; var key = Key(hit.point); if (seen.Contains(key)) continue;
                    if (Physics.CheckCapsule(hit.point + Vector3.up * .62f, hit.point + Vector3.up * 1.5f, .3f, mask, QueryTriggerInteraction.Ignore)) continue; seen.Add(key); open.Enqueue(hit.point);
                }
            }
            return left;
        }
        static Vector3Int Key(Vector3 p) { return new Vector3Int(Mathf.RoundToInt(p.x / Cell), Mathf.RoundToInt(p.y / 1.2f), Mathf.RoundToInt(p.z / Cell)); }
    }
}
