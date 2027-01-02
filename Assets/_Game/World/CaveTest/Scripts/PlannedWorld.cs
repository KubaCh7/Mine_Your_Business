// Builds what CavePlan worked out: the models, the lights, the cables, and the things that move (ropes, the ore cart).
// Decides nothing about places itself, so what the tests saw outside the game is what stands in the game.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    public partial class World
    {
        /// null in a cave that is still furnished the old way
        public CavePlan plan; public OreCart cart;

        static ModelSize SizeOf(string name)
        {
            var m = CaveModels.Get(name); if (m == null) return new ModelSize(); Pose lamp; m.sockets.TryGetValue("lamp", out lamp); return new ModelSize { min = m.bounds.min, max = m.bounds.max, lamp = lamp.position };
        }

        void Planned()
        {
            if (Wet) Drown(); Station(); track.AddRange(cave.track);
            foreach (var t in cave.tunnels) { if (t.way == Way.Bridge) { var s = new Span { t = t, deck = new GameObject("Bridge") }; s.deck.transform.SetParent(deco, false); for (float k = 0, step = 1.2f / Mathf.Max(2, Flat2(t.p0, t.p1)); k <= 1; k += step) if (!Torn(t, k)) s.boards.Add(t.Deck(k)); spans.Add(s); Strip(s, 1.02f); } if (t.bar == Bar.Climb) Ladder(t); else if (t.bar == Bar.Gap) GapRope(t); }
            Build(); if (Wet) Waterworks();
            // the rope hangs from the pulley of the winch, in the order the plan built them
            var pulleys = new List<Vector3>(); foreach (var t in plan.things) if (t.model == "rv_winch") { Pose u; if (CaveModels.Get(t.model).sockets.TryGetValue("rope", out u)) pulleys.Add(t.p + t.q * Vector3.Scale(u.position, t.s)); }
            for (int i = 0; i < cave.shafts.Count; i++) { var s = cave.shafts[i]; var top = s.anchor; if (i < pulleys.Count && Flat2(pulleys[i], top) < .8f && pulleys[i].y > s.top.y + 2.2f) top = pulleys[i]; CaveRig.Descent(top, s.top, s.floor); pits.Add(new Vector4(s.mouth.x, s.floor.y, s.mouth.z, s.radius)); }
            if (track.Count > 20) cart = CaveRig.Cart(CaveRig.Track(track, false, null, false), 5);
            if (!Wet) foreach (var z in cave.zones) { Falls(z); Deep(z); } foreach (var q in cave.skies) Sky(q); Roost(); Names(); wires.Flush(deco);
        }

        void Build()
        {
            var made = stood = new GameObject[plan.things.Count]; var flat = new Dictionary<Vector2Int, List<Placed>>();
            for (int i = 0; i < made.Length; i++)
            {
                var t = plan.things[i];
                // rails and sleepers: a thousand small things that never move, so they are drawn as a few big ones
                if (t.model == "rv_rail" || t.model.StartsWith("rv_sleeper")) { var k = new Vector2Int(Mathf.FloorToInt(t.p.x / 16), Mathf.FloorToInt(t.p.z / 16)); List<Placed> l; if (!flat.TryGetValue(k, out l)) flat[k] = l = new List<Placed>(); l.Add(t); continue; }
                Span span = null; if (t.span != null) span = spans.Find(s => s.t == t.span); props++;
                made[i] = CaveModels.Put(t.model, t.p, t.q, t.s, span != null ? span.deck.transform : deco, t.solid, !t.fine); if (span != null && t.model != "rv_bridge_end") span.parts.Add(made[i]);
            }
            foreach (var l in flat.Values)
            {
                var parts = new CombineInstance[l.Count]; for (int i = 0; i < parts.Length; i++) parts[i] = new CombineInstance { mesh = CaveModels.Get(l[i].model).mesh, transform = Matrix4x4.TRS(l[i].p, l[i].q, l[i].s) };
                var m = new Mesh { name = "track", indexFormat = IndexFormat.UInt32 }; m.CombineMeshes(parts, true, true, false); m.RecalculateBounds(); var g = new GameObject("Track"); g.transform.SetParent(deco, false); g.AddComponent<MeshFilter>().sharedMesh = m; g.AddComponent<MeshRenderer>().sharedMaterial = CaveModels.mat; merged.Add(m); props++;
            }
            foreach (var b in plan.bulbs)
            {
                var r = b.of >= 0 && made[b.of] ? made[b.of].GetComponent<MeshRenderer>() : null; if (b.dead) { if (r) r.sharedMaterial = CaveModels.matOff; continue; }
                bool tower = r && plan.things[b.of].model == "rv_headframe"; if (tower) b.p = CaveModels.Socket(made[b.of], b.kind == "warm" ? "lamp0" : "lamp1").position + Vector3.down * .15f; // its lamps hang on the tower
                Tint(b.p); var a = Shine(b.p, b.kind, b.power, null); a.cave = true; a.r = r; if (tower) a.power = true;
            }
            foreach (var w in plan.cables) { bool down = Flat2(w[0], w[1]) < .1f; if (down) wires.Line(w[0], w[1], .018f, "black"); else wires.Sag(w[0], w[1], Mathf.Min(.45f, (w[1] - w[0]).magnitude * .05f), .022f, "black"); }
            PointToTrain();
            Warren(made);
            StoryProps.Graveyard(plan, deco);
        }
        readonly List<Mesh> merged = new List<Mesh>(); GameObject[] stood;

        /// A torn bridge: a rope hangs over the hole. Whoever misses it goes back to the edge, a little bruised.
        void GapRope(Tunnel t)
        {
            float k = CavePlan.Hole / Flat2(t.p0, t.p1); Vector3 m = t.Deck(.5f), c, top = m + Vector3.up * 9; if (cave.Ceiling(m + Vector3.up * 1.5f, out c)) { if (c.y < top.y) top = c + Vector3.down * .1f; else wires.Line(top, c, .03f, "rope"); }
            CaveRig.HangingRope(top, top.y - m.y - .5f); brinks.Add(t.Deck(.5f - k)); brinks.Add(t.Deck(.5f + k)); var glow = Shine(m + Vector3.up * 3.4f, "warm", .8f, null); glow.power = true; glow.glow = 0; // no haze where there is no lamp, and it goes out with the rest
        }

        /// The bottom of a chasm: a cold glow that shows how deep it is, and rock that came down
        void Deep(Zone z)
        {
            Vector3 g; float area = z.a * z.b, brim = z.pos.y; if (z.rooms.Count > 0) { brim = 1e9f; foreach (var r in z.rooms) brim = Mathf.Min(brim, r.pos.y); } int lamps = Mathf.RoundToInt(area / 170); bool abyss = z.bottom == Bottom.Abyss;
            for (int i = 0; i < lamps; i++) { var p = z.At((i + Rf(-.3f, .3f)) * 6.283f / lamps * 2.4f, Rf(.15f, .85f)); if (cave.Ground(new Vector3(p.x, z.floor + 9, p.z), out g)) Shine(g + Vector3.up * Rf(2.5f, 5), "deep", abyss ? 1.5f : 1, null).haze = Mathf.Clamp(brim - g.y - 3, 4, abyss ? 13 : 8); } // the haze stays below the edge, or it hangs in the air as a ball
            if (z.bottom == Bottom.River) Pool(z);
            for (int i = 0, n = Mathf.RoundToInt(area * .02f); i < n; i++) { var p = z.At(Rf(0, 6.283f), Mathf.Sqrt(Rf(0, 1)) * .95f); if (!cave.Ground(new Vector3(p.x, z.floor + 8, p.z), out g) || g.y > z.floor + 7) continue; string m = P(.6f) ? "cv_boulder_" + (char)('c' + cave.Ri(0, 4)) : "cv_slab_" + (char)('a' + cave.Ri(0, 3)); CaveModels.Put(m, g + Vector3.down * .15f, Quaternion.Euler(0, Rf(0, 360), 0), Vector3.one * Rf(.9f, 1.7f), deco, false); }
        }

        /// Bats sleep under the roof of the big rooms, away from the train
        void Roost() { Vector3 c; foreach (var r in cave.rooms) if (!r.open && r.h > 6.5f && r != cave.station && P(.5f) && cave.Ceiling(r.At(Rf(0, 6.283f), Rf(.1f, .5f)) + Vector3.up * 1.5f, out c)) Bats(c, cave.Ri(4, 9)); }

        void Names()
        {
            foreach (var r in cave.rooms) if (r.name == null && r != cave.station) r.name = r.open ? Pick("Windy edge|The long drop|Lookout|Gary's leap|High shelf|Lonely rock|Echo point|Mind the gap|Loose rock|No railing|Half way|Bad idea|Last light|Do not lean|Second thoughts") : r.use == RoomUse.Shaft ? Pick("The rope hole|Down we go|Long way down") : r.use == RoomUse.Stope ? Pick("Dry stope|Pillar room|Old stope|Roof watch|Hollow ground") : r.use == RoomUse.Face ? Pick("Old face|Blind heading|Dead vein|Dust hole|Last shift|Short shift|End of the line|Number nine") : r.use == RoomUse.Junction ? Pick("Level one|Level two|Level three|Main cross|Cart corner|The turnout") : Pick("Crosscut|Low gallery|The bend|Ore pass|Knee breaker|The squeeze|Side drift|Elbow");
        }

        /// A bridge made of models comes down span by span, from the middle to both edges
        IEnumerator Fall(Span s)
        {
            var c = s.t.Deck(.5f); s.parts.RemoveAll(o => !o); s.parts.Sort((a, b) => (a.transform.position - c).sqrMagnitude.CompareTo((b.transform.position - c).sqrMagnitude)); foreach (var x in s.deck.GetComponentsInChildren<Collider>()) x.enabled = false;
            foreach (var b in s.bulbs) { b.on = false; b.power = false; b.alive = false; }
            float wait = .34f; foreach (var g in s.parts)
            {
                if (!g) continue; var t = g.transform; var p = t.position; for (float a = 0; a < wait; a += Time.deltaTime) { t.position = p + Vector3.down * (a / wait * .16f) + Random.insideUnitSphere * .02f; yield return null; }
                g.layer = Loose.Small; t.SetParent(transform, true); var r = g.AddComponent<Rigidbody>(); r.mass = 25; r.angularVelocity = Random.insideUnitSphere * 1.6f; r.linearVelocity = Vector3.down * 1.5f; g.AddComponent<Bury>().life = Random.Range(7, 11f); Rumble(p, .55f, 28); if (events) events.Crumbs(p, .55f, new Color(.56f, .45f, .32f, .3f)); wait = Mathf.Max(.06f, wait * .82f);
            }
        }
    }
}
