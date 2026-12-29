using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// Self-test "ores": builds many caves of every type one after another, lets CaveOres plan their ores and walks from
    /// the train stop to every one of them with a body the size of a player. The ores sit in the walls: from where the
    /// player stands the pickaxe has to reach them, with nothing in between. Some lie behind a rope, a dive or a gate. Where the quick
    /// look (floor and room for the body) says no, a real CharacterController with the numbers of the player tries the step.
    /// "-caves 100" on the command line sets how many of each type (30 otherwise), "-firstseed 1" where the seeds start.
    public partial class NetTest
    {
        const float Cell = .5f, Climb = .6f, Rock = .85f, Hop = .74f; // Hop: how high a player jumps with an ore in the hands (PlayerSettings, 1.15 * .65)
        CharacterController probe; int tried, passed;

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
                sidestep = 0; int total = 0, fewest = 999, most = 0, unreached = 0, blocked = 0, off = 0, spotsLow = 9999, tries = 0, hops = 0, richest = 0, over = 0, all = 0, special = 0, hidden = 0, wet = 0, crystals = 0, dearest = 0, alone = 0; float far = 0; float worst = 0, slowest = 0; var kinds = new HashSet<int>(); var next = Job(type, first);
                for (int k = 0; k < caves; k++)
                {
                    int seed = first + k; var job = next; next = k + 1 < caves ? Job(type, seed + 1) : null; while (!job.IsCompleted) yield return null;
                    if (job.IsFaulted) { Ok(false, (CaveType)type + " " + seed + " could not be built: " + job.Exception.InnerException); continue; }
                    var w = World.Create(g, job.Result); g.player.Teleport(w.spawn, w.spawnYaw); Physics.SyncTransforms(); yield return null;
                    var places = new List<CaveOres.Place>(); float pay = w.cave.spec.pay, pool = catalog.PoolFor(pay), t = Time.realtimeSinceStartup;
                    CaveOres.Place big; var luck = new System.Random(seed * 31 + type); bool stands = CaveOres.PlanCrystal(catalog, settings, w.Spots, pay, luck, null, out big); if (stands) { crystals++; dearest = Mathf.Max(dearest, big.Ore.Value); } int taken = stands && k % 2 == 0 ? big.Ore.Value : 0; // every second cave holds one, as in the game
                    CaveOres.Plan(catalog, settings, w.WallSpots, pay, new System.Random(seed), null, places, taken); slowest = Mathf.Max(slowest, Time.realtimeSinceStartup - t);
                    int sum = taken + places.Sum(p => p.Ore.Value); float error = Mathf.Abs(sum - pool) / pool; worst = Mathf.Max(worst, error); spotsLow = Mathf.Min(spotsLow, w.WallSpots.Count);
                    richest = Mathf.Max(richest, sum); if (sum > pool) over++; if (error > settings.tolerance || sum > pool) { off++; W("off " + (CaveType)type + " " + seed + ": $" + sum + " in " + places.Count + " ores, " + w.WallSpots.Count + " spots"); }
                    total += places.Count; fewest = Mathf.Min(fewest, places.Count); most = Mathf.Max(most, places.Count); foreach (var p in places) kinds.Add(p.Ore.TypeId);
                    var rocks = new GameObject("Rocks"); foreach (var p in places) { all++; Hit(w, p, ref far, ref hidden, ref wet); if (p.Spot.Normal.y < .7f) continue; var s = new GameObject("Rock").AddComponent<SphereCollider>(); s.transform.SetParent(rocks.transform, false); s.transform.position = p.Spot.Position + Vector3.up * .4f; s.radius = Rock; }
                    // looking for what nobody can walk to would mean trying every rock of the cave
                    special += places.RemoveAll(p => !w.OnFoot(p.Spot.Room)); Physics.SyncTransforms(); tried = passed = 0; if (stands && Walk(w.spawn, new List<CaveOres.Place> { big }).Count > 0) { alone++; W("crystal not reached " + (CaveType)type + " " + seed + " at " + big.Spot.Position.ToString("0")); } tried = passed = 0; float began = Time.realtimeSinceStartup; if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nowalk") >= 0) places.Clear(); var lost = Walk(w.spawn, places); W("  " + (CaveType)type + " " + seed + ": " + places.Count + " ores to walk to, took " + (Time.realtimeSinceStartup - began).ToString("0.0") + " s"); hops += passed; tries += tried;
                    if (lost.Count > 0)
                    {
                        rocks.SetActive(false); Physics.SyncTransforms(); var still = Walk(w.spawn, places); unreached += lost.Count; blocked += lost.Count(i => !still.Contains(i));
                        W("not reached " + (CaveType)type + " " + seed + ": " + string.Join(", ", lost.Select(i => "room " + places[i].Spot.Room + " at " + places[i].Spot.Position.ToString("0") + (still.Contains(i) ? "" : " BLOCKED BY A ROCK")))); if (still.Count > 0) Needs(w.spawn, places, still);
                    }
                    rocks.SetActive(false); Destroy(rocks); w.gameObject.SetActive(false); Destroy(w.gameObject); yield return null; if (k % 10 == 9) { yield return Resources.UnloadUnusedAssets(); W("  " + (CaveType)type + ": " + (k + 1) + " caves done"); }
                }
                string n = (CaveType)type + ", " + caves + " caves: ";
                Ok(off == 0, n + "the sum is within " + (settings.tolerance * 100).ToString("0.#") + " % of $" + catalog.PoolFor(CaveSpec.Get((CaveType)type).pay).ToString("0") + ", worst " + (worst * 100).ToString("0.00") + " %, off in " + off);
                Ok(over == 0, n + "no cave holds more than its pool, the richest $" + richest + ", above in " + over);
                Ok(blocked == 0, n + "no rock stands in the way to another ore, blocked " + blocked);
                Ok(unreached == 0, n + "a player can walk to every ore, not reached " + unreached + " of " + total);
                Ok(hidden == 0 && far < 2.25f, n + "every ore can be hit from its place, nothing in between (" + hidden + " hidden, " + sidestep + " after half a step or crouching), the farthest " + far.ToString("0.00") + " m from the eyes");
                Ok(crystals > caves / 2 && alone == 0, n + crystals + " have a place for the big crystal, the dearest $" + dearest + ", not reached " + alone);
                W("OK   " + n + special + " of " + all + " ores lie behind a rope, a dive or a gate, " + wet + " are hit by somebody whose head is under water");
                W("OK   " + n + fewest + " to " + most + " ores, " + (total / (float)caves).ToString("0.0") + " on average, " + kinds.Count + " kinds, at least " + spotsLow + " spots, planning took " + (slowest * 1000).ToString("0") + " ms at most, the body tried " + tries + " hard steps and made " + hops);
            }
            g.lobby.gameObject.SetActive(true); g.train.gameObject.SetActive(true); g.player.Teleport(back, 0); End();
        }

        /// Can somebody who stands before the ore hit it: straight on, or after half a step to a side or crouching. A blow at the wall counts for the ore as in OreDeposit.Near
        const float Arm = 2.25f, Beside = .24f; int sidestep;
        static bool Struck(Vector3 eye, CaveOres.Place p, out RaycastHit hit) { return Struck(eye, p, Vector3.zero, out hit); }
        /// "off": the player does not have to aim at the middle of the ore
        static bool Struck(Vector3 eye, CaveOres.Place p, Vector3 off, out RaycastHit hit)
        {
            int mask = ~((1 << Loose.Man) | (1 << Loose.Small) | (1 << 2)); var way = p.Spot.Position + off - p.Spot.Normal * .1f - eye; if (!Physics.Raycast(eye, way, out hit, Arm, mask, QueryTriggerInteraction.Ignore)) return way.magnitude < Arm;
            return Vector3.Distance(hit.point, p.Spot.Position) < Beside + OreCatalog.RadiusOf(p.Ore.Kg);
        }
        void Hit(World w, CaveOres.Place p, ref float far, ref int hidden, ref int wet)
        {
            var eye = p.Stand + Vector3.up * 1.65f; far = Mathf.Max(far, Vector3.Distance(eye, p.Spot.Position)); if (w.game.WaterAt(eye) > eye.y) wet++; RaycastHit hit, other; if (Struck(eye, p, out hit)) return;
            int mask = ~((1 << Loose.Man) | (1 << Loose.Small) | (1 << 2));
            for (int i = 1; i < 18; i++)
            {
                var at = p.Stand + (i < 2 ? Vector3.zero : Quaternion.Euler(0, i / 2 * 45, 0) * Vector3.forward * .5f); if (Physics.CheckCapsule(at + Vector3.up * .5f, at + Vector3.up * 1.4f, .3f, mask, QueryTriggerInteraction.Ignore)) continue;
                if (Struck(at + Vector3.up * (i % 2 == 0 ? 1.65f : 1.1f), p, out other)) { sidestep++; return; }
            }
            // the player also walks around it and aims at its edges
            var turn = Quaternion.LookRotation(p.Spot.Normal); float edge = Beside + OreCatalog.RadiusOf(p.Ore.Kg) * .8f;
            for (int i = 0; i < 17; i++)
            {
                var at = p.Stand + (i == 0 ? Vector3.zero : Quaternion.Euler(0, i * 45, 0) * Vector3.forward * (i < 9 ? .5f : 1f)); if (Physics.CheckCapsule(at + Vector3.up * .5f, at + Vector3.up * 1.4f, .3f, mask, QueryTriggerInteraction.Ignore)) continue;
                for (int k = 0; k < 32; k++) if (Struck(at + Vector3.up * (k % 2 == 0 ? 1.65f : 1.1f), p, turn * Quaternion.Euler(0, 0, k / 4 * 45) * Vector3.up * edge * (k % 4 < 2 ? 1f : .5f), out other)) { sidestep++; W("  only its edge " + w.cave.spec.type + " " + w.cave.seed + ": at " + p.Spot.Position.ToString("0.0") + ", from " + at.ToString("0.0") + (k % 2 == 0 ? "" : " crouching")); return; }
            }
            hidden++; W("  hidden " + w.cave.spec.type + " " + w.cave.seed + ": room " + p.Spot.Room + " at " + p.Spot.Position.ToString("0.0") + " type " + p.Ore.TypeId + ", behind " + (hit.collider ? hit.collider.name + ", " + Vector3.Distance(hit.point, p.Spot.Position).ToString("0.00") + " m beside it" : "nothing, too far"));
        }

        /// How high a step the way to each of these ores asks for at least (up or down), and where it is
        void Needs(Vector3 from, List<CaveOres.Place> places, List<int> lost)
        {
            const float Most = 1.4f, Fine = 20; int mask = ~((1 << Loose.Man) | (1 << Loose.Small) | (1 << 2)); RaycastHit hit; if (!Physics.SphereCast(from + Vector3.up, .25f, Vector3.down, out hit, 4, mask, QueryTriggerInteraction.Ignore)) { W("  no floor at the start"); return; }
            var steps = new Queue<KeyValuePair<Vector3, Vector3>>[(int)(Most * Fine) + 2]; for (int i = 0; i < steps.Length; i++) steps[i] = new Queue<KeyValuePair<Vector3, Vector3>>(); var seen = new HashSet<Vector3Int>(); var left = new List<int>(lost); var said = new Dictionary<string, int>();
            steps[0].Enqueue(new KeyValuePair<Vector3, Vector3>(hit.point, hit.point));
            for (int level = 0; level < steps.Length && left.Count > 0; level++) while (steps[level].Count > 0 && left.Count > 0)
                {
                    var n = steps[level].Dequeue(); var p = n.Key; if (!seen.Add(Key(p))) continue;
                    for (int i = left.Count - 1; i >= 0; i--) if ((places[left[i]].Stand - p).sqrMagnitude < 1) { string at = "a step of " + N(level / Fine) + " m at " + n.Value.ToString("0.0"); int c; said.TryGetValue(at, out c); said[at] = c + 1; left.RemoveAt(i); }
                    for (int k = 0; k < 8; k++)
                    {
                        var q = p + new Vector3(k == 0 || k == 4 || k == 5 ? Cell : k == 1 || k == 6 || k == 7 ? -Cell : 0, 0, k == 2 || k == 4 || k == 6 ? Cell : k == 3 || k == 5 || k == 7 ? -Cell : 0);
                        if (!Physics.Raycast(q + Vector3.up * 1.5f, Vector3.down, out hit, 1.5f + Most, mask, QueryTriggerInteraction.Ignore) || seen.Contains(Key(hit.point))) continue; int need = Mathf.CeilToInt(Mathf.Abs(hit.point.y - p.y) * Fine); if (need >= steps.Length) continue;
                        if (Physics.CheckCapsule(hit.point + Vector3.up * .62f, hit.point + Vector3.up * 1.5f, .3f, mask, QueryTriggerInteraction.Ignore)) continue; steps[Mathf.Max(level, need)].Enqueue(new KeyValuePair<Vector3, Vector3>(hit.point, need > level ? p : n.Value));
                    }
                }
            foreach (var c in said) W("  " + c.Value + " of them need " + c.Key); if (left.Count > 0) W("  " + left.Count + " of them have no way at all: " + string.Join(", ", left.Select(i => places[i].Stand.ToString("0.0"))));
        }

        static Task<Cave> Job(int type, int seed) { return Task.Run(() => Cave.Make((CaveType)type, seed)); }

        /// Walks over the floor of the cave in steps of half a metre and returns the ores it never came near. Every step can be made back with an ore in the hands.
        /// The first floor is looked for with a ball, because a thin ray can fall between two boards of the train platform.
        /// "easy": only what the floor alone allows, without trying it with the body. Fast.
        List<int> Walk(Vector3 from, List<CaveOres.Place> places, bool easy = false)
        {
            var left = new List<int>(); for (int i = 0; i < places.Count; i++) left.Add(i); var seen = new HashSet<Vector3Int>(); var open = new Queue<Vector3>(); var hard = new Queue<KeyValuePair<Vector3, Vector3>>(); RaycastHit hit; int mask = ~((1 << Loose.Man) | (1 << Loose.Small) | (1 << 2));
            if (!Physics.SphereCast(from + Vector3.up, .25f, Vector3.down, out hit, 4, mask, QueryTriggerInteraction.Ignore)) return left; open.Enqueue(hit.point); seen.Add(Key(hit.point));
            while (left.Count > 0)
            {
                // the easy steps first, the body only for what they do not reach
                if (open.Count == 0)
                {
                    if (easy || hard.Count == 0) break; var h = hard.Dequeue(); Vector3 end; if (seen.Contains(Key(new Vector3(h.Value.x, h.Key.y, h.Value.z)))) continue; tried++; if (!Pass(h.Key, h.Value, out end) || !seen.Add(Key(end))) continue; passed++; open.Enqueue(end);
                }
                var p = open.Dequeue(); for (int i = left.Count - 1; i >= 0; i--) if ((places[left[i]].Stand - p).sqrMagnitude < 1) left.RemoveAt(i);
                for (int k = 0; k < 8; k++)
                {
                    var q = p + new Vector3(k == 0 || k == 4 || k == 5 ? Cell : k == 1 || k == 6 || k == 7 ? -Cell : 0, 0, k == 2 || k == 4 || k == 6 ? Cell : k == 3 || k == 5 || k == 7 ? -Cell : 0);
                    if (!Physics.Raycast(q + Vector3.up * 1.1f, Vector3.down, out hit, 1.1f + Climb, mask, QueryTriggerInteraction.Ignore) || hit.point.y - p.y > Climb) { hard.Enqueue(new KeyValuePair<Vector3, Vector3>(p, q)); continue; } var key = Key(hit.point); if (seen.Contains(key)) continue;
                    if (Physics.CheckCapsule(hit.point + Vector3.up * .62f, hit.point + Vector3.up * 1.5f, .3f, mask, QueryTriggerInteraction.Ignore)) { hard.Enqueue(new KeyValuePair<Vector3, Vector3>(p, q)); continue; } seen.Add(key); open.Enqueue(hit.point);
                }
            }
            return left;
        }

        /// The body gets from p to above or below q, walking or with a jump, and the same way back
        bool Pass(Vector3 p, Vector3 q, out Vector3 end) { Vector3 back; return (Go(p, q, 0, out end) || Go(p, q, Hop, out end)) && (Go(end, p, 0, out back) || Go(end, p, Hop, out back)) && Mathf.Abs(back.y - p.y) < .35f; }
        bool Go(Vector3 p, Vector3 q, float jump, out Vector3 end)
        {
            if (!probe)
            {
                var real = body.Controller; var o = new GameObject("Probe") { layer = g.player.gameObject.layer }; o.transform.SetParent(transform.root, true); probe = o.AddComponent<CharacterController>(); probe.height = real.height; probe.radius = real.radius; probe.center = real.center; probe.skinWidth = real.skinWidth; probe.stepOffset = real.stepOffset; probe.slopeLimit = real.slopeLimit; probe.minMoveDistance = 0; Physics.IgnoreCollision(probe, real);
                W("the body of the test: " + N(probe.height) + " m high, radius " + N(probe.radius) + ", steps up to " + N(probe.stepOffset) + " m, slopes up to " + probe.slopeLimit.ToString("0") + " degrees, jumps " + N(Hop) + " m");
            }
            const int Parts = 10; probe.enabled = false; probe.transform.position = p + Vector3.up * .06f; probe.enabled = true; if (jump > 0) probe.Move(Vector3.up * jump); var way = (q - p) / Parts; way.y = 0;
            for (int i = 0; i < Parts; i++) probe.Move(way + Vector3.down * (jump > 0 ? 0 : .06f)); for (int i = 0; i < 12 && !probe.isGrounded; i++) probe.Move(Vector3.down * .15f);
            end = probe.transform.position; bool there = probe.isGrounded && new Vector2(end.x - q.x, end.z - q.z).sqrMagnitude < .04f; probe.enabled = false; return there;
        }
        static Vector3Int Key(Vector3 p) { return new Vector3Int(Mathf.RoundToInt(p.x / Cell), Mathf.RoundToInt(p.y / 1.2f), Mathf.RoundToInt(p.z / Cell)); }
    }
}
