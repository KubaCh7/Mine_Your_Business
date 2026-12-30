using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// How the cave events look and sound. Each one plays from its order alone (kind, place, seed, start), so every machine
    /// shows the same thing. Nothing here writes on the screen: every event has a warning that can be heard and seen first.
    /// What stays behind (a buried passage, a bridge that is gone, darkness) is the same everywhere, also for a machine that
    /// got the order late.
    public partial class EventRunner
    {
        static readonly Color Dusty = new Color(.62f, .5f, .38f, .34f), Haze = new Color(.5f, .42f, .33f, .5f);
        /// Seconds since the event began on the host's clock; negative = not yet
        static float Age(HazardOrder o) { return (float)(HazardNet.Now - o.start); }
        /// An order this old is not played any more, only what it leaves behind is put in place
        const float Stale = 20;

        /// The last event of this cave and what is changed for good so far, for tests: must read the same on every machine
        public HazardOrder last;
        public string Left { get { int shut = 0, down = 0; foreach (var t in w.cave.tunnels) if (t.blocked) shut++; foreach (var s in w.spans) if (s.down) down++; return "passages shut " + shut + ", bridges down " + down + ", dark " + (gone && w.dark); } }
        void Play(HazardOrder o) { last = o; StartCoroutine(Run(o)); }
        IEnumerator Run(HazardOrder o)
        {
            int key = System.Array.IndexOf(keys, o.kind); if (key >= 0) busy[key] = true; done++; while (Age(o) < 0) yield return null; IEnumerator e = null;
            switch (o.kind)
            {
                case HazardKind.Bats: e = Swarm(o); break;
                case HazardKind.Tremor: e = Tremor(o); break;
                case HazardKind.Blackout: e = Blackout(o); break;
                case HazardKind.CeilingFall: e = Buried(o); break;
                case HazardKind.BridgeTear: e = Tear(o); break;
                case HazardKind.RunawayCart: e = Cart(o); break;
                case HazardKind.GasBlast: e = Firedamp(o); break;
                case HazardKind.Spores: e = Spores(o); break;
                case HazardKind.SuperBounce: e = Super(o); break;
                case HazardKind.Surge: e = Surge(o); break;
            }
            if (e != null) yield return StartCoroutine(e); if (key >= 0) busy[key] = o.kind == HazardKind.Blackout && w.dark || o.kind == HazardKind.SuperBounce;
            Debug.Log("Cave events: " + o.id + " " + o.kind + " at place " + o.site + " way " + o.way + " seed " + o.seed + " is over: " + Left);
        }
        HazardSite Place(HazardOrder o) { return o.site >= 0 && o.site < w.cave.hazards.Count ? w.cave.hazards[o.site] : null; }
        static float R(System.Random r, float a, float b) { return a + (float)r.NextDouble() * (b - a); }
        static Vector3 Across(Vector3 d) { return new Vector3(-d.z, 0, d.x); }

        /// More than anybody's health: right under the slab, in the middle of a blast
        const int Deadly = 999;
        /// Something big hit the local player: the body flies as a ragdoll. Who has health left gets up where the body landed, who has not stays there.
        void Knock(Vector3 v, int damage) { w.game.Hit(v, damage, true, "The mine got you. The crew dragged you back."); }

        // ---------- the mountain shakes ----------
        IEnumerator Tremor(HazardOrder o)
        {
            if (Age(o) > 7) yield break; sound.Around("rumble", .85f); StartCoroutine(w.After(P + Vector3.up * .5f, 9, 5.5f)); StartCoroutine(w.After(P + Vector3.up * .5f, 5, 4)); float drop = 0, spit = 0; int n = 0;
            for (float t = Age(o); t < 6.5f; t = Age(o))
            {
                float k = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 6.5f)); var pl = w.game.player; pl.shake = Mathf.Max(pl.shake, .62f * k);
                // dust breaks loose from the ceiling all around, in curtains
                if (t > drop)
                {
                    drop = t + Mathf.Lerp(.42f, .12f, k); Vector3 c, q = P + new Vector3(Random.Range(-8f, 8f), 1.4f, Random.Range(-8f, 8f));
                    // under a high vault the dust would never come down in time, so it is let go at most 5 m up
                    if (w.cave.Sample(q) > .3f && w.cave.Ceiling(q, out c)) { c.y = Mathf.Min(c.y - .2f, P.y + 5); Puff(Fx("Kurtyna pylu", c, Dusty, 150, 2.2f, .7f, .1f, .55f, new Vector3(2, .1f, .6f)), .6f, 3); }
                    // and the floor itself jumps: grit and dust off the ground
                    if (n++ % 2 == 0 && w.cave.Ground(q, out c)) Crumbs(c + Vector3.up * .1f, .5f + .6f * k, Haze);
                }
                // the lamps shake loose contacts
                if (t > spit && k > .5f && !w.dark) { spit = t + Random.Range(.9f, 1.5f); Spit(); }
                yield return null;
            }
        }

        // ---------- a passage caves in ----------
        const float Creaking = 5.5f;
        IEnumerator Buried(HazardOrder o)
        {
            var s = Place(o); if (s == null || s.tunnel < 0 || s.tunnel >= w.cave.tunnels.Count) yield break; var tn = w.cave.tunnels[s.tunnel]; var rnd = new System.Random(o.seed); Vector3 at = s.pos, dir = s.dir, sd = Across(dir); caveAt = at; caveDir = dir; var pl = w.game.player; bool stale = Age(o) > Stale;
            Vector3 top; float roof = w.cave.Ceiling(at + Vector3.up * 1.5f, out top) ? top.y - .4f : at.y + s.roof, half = s.width * .5f + .4f;
            if (!stale)
            {
                // the warning: the timber screams, stones trickle, dust runs out of cracks that open one after the other
                sound.Play("creak", at + Vector3.up * 2, 1, 55, R(rnd, .8f, .95f)); StartCoroutine(w.After(at, 3, Creaking)); foreach (var x in w.Near("Stemple", at, 6)) w.Crack(x, Random.Range(Creaking - 2, Creaking), at + Vector3.up * 3, 9, 15);
                var dust = new List<ParticleSystem>(); float shot = 0, open = 0; int n = 0;
                for (float t = Age(o); t < Creaking; t = Age(o))
                {
                    float k = Mathf.Clamp01(t / Creaking), near = Mathf.Clamp01(1 - (P - at).magnitude / 45); pl.shake = Mathf.Max(pl.shake, near * .35f * k);
                    if (t > open && dust.Count < 5) { open = t + 1; dust.Add(Fx("Sypiacy pyl", new Vector3(at.x, roof, at.z) + dir * (dust.Count - 2) * .8f, Dusty, 34, 1.6f, .3f, .1f, .5f, new Vector3(half, .1f, half))); }
                    if (t > shot) { shot = t + Mathf.Lerp(1.5f, .35f, k); var q = at + sd * Random.Range(-half, half) + Vector3.up * Random.Range(1.5f, 3); sound.Play(n % 3 == 1 ? "creak" : "crack", q, .5f + .4f * k, 55, Random.Range(.8f, 1.2f)); w.Rumble(at, .25f + k * .5f, 45); Crumbs(new Vector3(q.x, roof, q.z), .5f, Haze); n++; }
                    yield return null;
                }
                foreach (var d in dust) Stop(d, 3); sound.Play("collapse", at + Vector3.up * 1.5f, 1, 130);
            }
            tn.blocked = true; w.game.MapChanged(); const int N = 38; var stone = new Transform[N]; Vector3[] from = new Vector3[N], to = new Vector3[N], spin = new Vector3[N]; var rest = new Quaternion[N]; var go = new float[N]; var down = new bool[N]; float high = Mathf.Min(4.2f, Mathf.Max(2.4f, roof - at.y));
            for (int i = 0; i < N; i++)
            {
                // a few small ones, then the slabs, then everything else on top
                bool slab = i > 5 && i < 13; float size = i <= 5 ? R(rnd, .3f, .5f) : slab ? R(rnd, 1.25f, 1.7f) : R(rnd, .6f, 1.1f), pile = Mathf.Max(0, (i - 5f) / (N - 5f)); to[i] = at + sd * (R(rnd, -1, 1) * half) + dir * R(rnd, -2, 2) * (1 - pile * .45f) + Vector3.up * (pile * high * .92f - .1f);
                from[i] = new Vector3(to[i].x, Mathf.Max(roof, to[i].y + .4f), to[i].z); go[i] = i <= 5 ? i * .09f : slab ? .5f + (i - 6) * .13f : 1.2f + (i - 13) * .05f; spin[i] = new Vector3(R(rnd, -240, 240), R(rnd, -240, 240), R(rnd, -240, 240)); rest[i] = Quaternion.Euler(R(rnd, 0, 360), R(rnd, 0, 360), R(rnd, 0, 360));
                var g = Props.Put("boulder" + rnd.Next(0, 4), stale ? to[i] : from[i], rest[i], Vector3.one * size, fx); g.SetActive(stale); stone[i] = g.transform; Darken(g); if (stale) { Props.Solid(g, true); down[i] = true; } else if (i % 8 == 7) yield return null;
            }
            if (!stale)
            {
                float t0 = Time.time; bool hit = false; int left = N; while (left > 0 && Time.time - t0 < 6)
                {
                    float a = Time.time - t0; for (int i = 0; i < N; i++)
                    {
                        float q = a - go[i]; if (down[i] || q < 0) continue; var x = stone[i]; if (!x.gameObject.activeSelf) x.gameObject.SetActive(true); float y = from[i].y - 1.2f * q - 9 * q * q;
                        if (y > to[i].y) { x.position = new Vector3(to[i].x, y, to[i].z); x.rotation = Quaternion.Euler(spin[i] * q) * rest[i]; if (!hit && x.localScale.x > .55f && (P + Vector3.up - x.position).sqrMagnitude < 2.6f)
                            {
                                // thrown out along the passage, clear of the heap. Right under the slabs nobody survives it, at the edge it only hurts.
                                hit = true; float along = Vector3.Dot(P - at, dir); Knock(dir * (along < 0 ? -9.5f : 9.5f) + Vector3.up * 3, Mathf.Abs(along) < .9f ? Deadly : 40);
                            }
                            continue; }
                        // it lands: a little hop is hidden by the dust, the body is solid from now on
                        down[i] = true; left--; x.position = to[i]; x.rotation = rest[i]; Props.Solid(x.gameObject, true); float big = x.localScale.x; w.Rumble(to[i], .35f + big * .5f, 38); if (big > .9f || i % 4 == 0) Crumbs(to[i], .6f + big, Haze); if (i == 9) Ring(at + Vector3.up * .3f, 6);
                    }
                    yield return null;
                }
            }
            // no gap between the stones is wide enough to squeeze through, and none of this reaches above the heap
            var wall = new GameObject("Zawal"); wall.transform.SetParent(fx, false); wall.transform.position = at + Vector3.up * (high * .5f); wall.transform.rotation = Quaternion.LookRotation(dir); wall.AddComponent<BoxCollider>().size = new Vector3(s.width + 1.6f, high, 1.5f);
            StartCoroutine(Free(at, dir, half));
            if (stale) yield break; var cloud = Fx("Chmura pylu", at + Vector3.up * .4f, Haze, 30, 3.2f, 2.6f, 1.6f, 0, new Vector3(5, 3, 5)); StartCoroutine(w.After(at, 5, 4)); yield return new WaitForSeconds(1.2f); Stop(cloud, 6);
        }

        /// Nobody stays inside the heap: who stands in it once the dust settles, or gets up in it, is put next to it
        IEnumerator Free(Vector3 at, Vector3 dir, float half)
        {
            var pl = w.game.player; for (float t = 0; t < 12; t += Time.deltaTime)
            {
                float side = Vector3.Dot(P - at, dir); if (!pl.Fallen && Mathf.Abs(side) < 1.2f && (P - at).magnitude < half + 2 && (!w.game.Net || w.game.Alive)) { Vector3 g, to = at + dir * (side < 0 ? -4 : 4); if (w.cave.Ground(to + Vector3.up * 1.5f, out g)) to = g; pl.Teleport(to + Vector3.up * .1f, pl.transform.eulerAngles.y); } yield return null;
            }
        }
        /// Loose boulders are drawn lighter than the walls. In the heap that looks like foreign stone, so these are toned down.
        static MaterialPropertyBlock tone; static readonly string[] Tones = { "_C0", "_C1", "_C2", "_C3" };
        internal static void Darken(GameObject g)
        {
            var r = g.GetComponent<MeshRenderer>(); if (!r || !r.sharedMaterial) return; var m = r.sharedMaterial; if (tone == null) tone = new MaterialPropertyBlock(); tone.Clear(); foreach (var n in Tones) if (m.HasProperty(n)) { var c = m.GetColor(n) * new Color(.6f, .54f, .48f); c.a = 1; tone.SetColor(n, c); } r.SetPropertyBlock(tone);
        }

        // ---------- a bridge gives way ----------
        IEnumerator Tear(HazardOrder o)
        {
            var s = Place(o); if (s == null || s.tunnel < 0 || s.tunnel >= w.cave.tunnels.Count) yield break; var t = w.cave.tunnels[s.tunnel]; var span = w.spans.Find(x => x.t == t); if (span == null || span.down) yield break; caveAt = t.Deck(.5f); caveDir = Cave.Way2(t.p0, t.p1); var pl = w.game.player; const float Warn = 5; float shot = 0; int n = 0;
            for (float a = Age(o); a < Warn; a = Age(o))
            {
                // ropes groan, dust and splinters jump off the planks, closer and closer to the middle
                float k = a / Warn, d = Mathf.Clamp01(1 - (P - caveAt).magnitude / 26); pl.shake = Mathf.Max(pl.shake, d * (.15f + .35f * k));
                if (a > shot) { shot = a + Mathf.Lerp(1.1f, .25f, k); var q = t.Deck(.5f + Random.Range(-.45f, .45f) * (1 - k * .6f)); if (n++ % 2 == 0) sound.Play("groan", q, .8f, 60, Random.Range(.85f, 1.15f)); else sound.Play("crack", q, .7f, 50, Random.Range(1.2f, 1.6f)); Crumbs(q, .35f, new Color(.56f, .45f, .32f, .4f)); }
                yield return null;
            }
            sound.Play("groan", caveAt, 1, 80, .7f); sound.Play("crack", caveAt, 1, 80, .7f); 
            // who stands on it goes down with it, head over heels
            var line = t.p1 - t.p0; line.y = 0; float along = Vector3.Dot(P - t.p0, line) / Mathf.Max(.01f, line.sqrMagnitude); if (along > .02f && along < .98f && Mathf.Abs(P.y - t.Deck(along).y) < 1.6f && Apart(P, t.p0, t.p1) < 1.6f) w.game.Hit(Across(line.normalized) * R(new System.Random(o.seed), -2, 2) + Vector3.up * 1.5f, 0, false, "");
            yield return StartCoroutine(w.Unzip(span)); var puff = Fx("Kurz", caveAt + Vector3.down * 5, Haze, 24, 3, 2.4f, 1, 0, new Vector3(5, 1, 5)); yield return new WaitForSeconds(1.1f); sound.Play("collapse", caveAt + Vector3.down * 12, .6f, 90, 1.25f); Stop(puff, 4);
        }

        // ---------- the runaway cart ----------
        const float Sing = 3.5f, CartSpeed = 8.5f, CartRun = 95;
        IEnumerator Cart(HazardOrder o)
        {
            var tr = w.track; if (tr.Count < 20 || o.site < 1 || o.site > tr.Count - 2 || Age(o) > Stale) yield break; int st = o.way < 0 ? -1 : 1; var path = new List<Vector3>(); var far = new List<float>(); float len = 0; for (int i = o.site; i >= HazardPicker.Platform && i < tr.Count && len < CartRun; i += st) { if (path.Count > 0) len += Vector3.Distance(path[path.Count - 1], tr[i]); path.Add(tr[i]); far.Add(len); } if (path.Count < 4) yield break; var pl = w.game.player;
            // the rails sing where the player stands before anything is in sight, and small stones dance on the sleepers
            var ring = sound.Play("rails", Closest(path, P), .8f, 28, 1, true); ring.level = 0; float jump = 0;
            for (float a = Age(o); a < Sing; a = Age(o)) { var q = Closest(path, P); ring.transform.position = q; ring.level = Mathf.Clamp01(a / Sing) * .8f; if (a > jump) { jump = a + .3f; Puff(Fx("Drzace kamyki", q + Vector3.up * .15f, new Color(.6f, .5f, .4f, 1), 60, .35f, .04f, .8f, 1, new Vector3(1.4f, .05f, 3)), .12f, 1); } yield return null; }
            var axles = new List<Transform>(); bool iron = CaveModels.Get("rv_cart_body") != null; var g = iron ? Iron(axles) : Props.Put("cart", path[0], Quaternion.identity, Vector3.one * 1.1f, fx); g.transform.position = path[0]; var car = g.transform; cart = car; bool crash = false; float ride = iron ? RigLook.RailTop : .2f, yaw = iron ? 0 : 90; var lamp = new GameObject("Lampa wozka").AddComponent<Light>(); lamp.transform.SetParent(car, false); lamp.transform.localPosition = new Vector3(0, 1.6f, 0); lamp.type = LightType.Point; lamp.color = new Color(1, .52f, .2f); lamp.range = 24;
            var roll = sound.Play("wheels", path[0], 1, 60, 1, true); var spark = Fx("Iskry spod kol", path[0], new Color(1, .7f, .3f, 1), 110, .5f, .05f, 2.4f, .7f, new Vector3(1, .1f, 1), true, 1); var smoke = Fx("Kurz za wozkiem", path[0], Haze, 16, 2.2f, 1.1f, .3f, 0, new Vector3(1, .2f, 1)); bool hit = false; int k = 1; Vector3 go = Vector3.forward, last = path[0];
            for (float d = (Age(o) - Sing) * CartSpeed; d < len; d = (Age(o) - Sing) * CartSpeed)
            {
                while (k < path.Count - 1 && far[k] < d) k++; float u = Mathf.InverseLerp(far[k - 1], far[k], d), T0 = Time.time; var p = Vector3.Lerp(path[k - 1], path[k], u); var v = path[k] - path[k - 1]; if (v.sqrMagnitude > .01f) go = Vector3.Slerp(go, v.normalized, d < 1 ? 1 : 1 - Mathf.Exp(-Time.deltaTime * 9)).normalized;
                // it jumps on the joints and leans in the bends
                float bounce = Mathf.Abs(Mathf.Sin(d * 1.6f)) * .05f; car.position = p + Vector3.up * (ride + bounce); car.rotation = Quaternion.LookRotation(go) * Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(Mathf.Sin(d * 1.6f) * 2, 0, Mathf.Sin(T0 * 15) * 2.4f); foreach (var x in axles) x.localRotation = Quaternion.Euler(d / .17f * Mathf.Rad2Deg, 0, 0); lamp.intensity = 24 + 8 * Mathf.PerlinNoise(T0 * 14, 3); spark.transform.position = p + Vector3.up * .25f; smoke.transform.position = p + Vector3.up * .2f - go; roll.transform.position = p + Vector3.up; ring.transform.position = Closest(path, P); ring.level = .8f;
                var to = P - p; w.Rumble(p, .6f, 20); if (!hit && Mathf.Abs(to.y) < 1.8f && Apart(P, last, p) < 1.25f) { hit = true; sound.Play("crack", p, .9f, 30, .7f); Knock(go * 10 + Vector3.up * 5, 55); } last = p;
                // the crew's own cart stands on the same rails
                if (w.cart && (w.cart.transform.position - p).sqrMagnitude < 3.6f) { crash = true; if (net == null || net.Host) w.cart.Struck(go * CartSpeed); break; } yield return null;
            }
            // it jumps the rail, turns over and breaks up
            ring.End(.4f); roll.End(.15f); Stop(spark, 1); Stop(smoke, 3); var e0 = car.position; var q0 = car.rotation; sound.Play("wreck", e0, 1, 80); for (float a = 0; a < .55f; a += Time.deltaTime) { float z = a / .55f; car.position = e0 + go * ((crash ? -1.2f : 3) * z) + Vector3.up * (Mathf.Sin(z * Mathf.PI) * .9f); car.rotation = Quaternion.AngleAxis(-70 * z, Vector3.Cross(Vector3.up, go)) * q0; yield return null; }
            var c = car.position + Vector3.up * .5f; if (cart == car) cart = null; Destroy(lamp.gameObject); Boom2(c); Ring(c, 3); w.Rumble(c, 1, 30); yield return null; w.Spill(c, go, 9); yield return null; if (!iron) { if (g) w.Smash(g, c - go * 1.5f, 6, 6); yield break; }
            // what is left lies on the rails until somebody shoves it off
            var end = c; w.cave.Ground(c, out end); var q1 = Quaternion.Euler(0, new System.Random(o.seed).Next(360), 0); Destroy(g); var left = CaveRig.Wreck(w.cart ? w.cart.Sim.Track : new TrackPath(tr, false), o.id, end, q1); left.Shoved += p => { sound.Play("shove", p, .8f, 45); Puff(Fx("Kurz spod wraku", p + Vector3.up * .2f, Haze, 40, 2.2f, 1.4f, .8f, 0, new Vector3(2, .2f, 2)), .5f, 3); };
        }
        /// The ore cart of the mine, wheels apart so that they can turn
        GameObject Iron(List<Transform> axles)
        {
            var g = new GameObject("Runaway cart"); g.transform.SetParent(fx, false); CaveModels.Put("rv_cart_body", Vector3.zero, Quaternion.Euler(0, 180, 0), Vector3.one, g.transform, false); for (int i = 0; i < 2; i++) { var a = CaveModels.Put("rv_cart_wheels", new Vector3(0, .17f, i == 0 ? .36f : -.36f), Quaternion.identity, Vector3.one, g.transform, false); if (a) { a.layer = 0; axles.Add(a.transform); } } return g;
        }
        static Vector3 Closest(List<Vector3> l, Vector3 p) { var b = l[0]; foreach (var q in l) if ((q - p).sqrMagnitude < (b - p).sqrMagnitude) b = q; return b; }
        /// Flat distance of a point from the way the cart made in this frame
        static float Apart(Vector3 p, Vector3 a, Vector3 b) { p.y = a.y = b.y = 0; var d = b - a; float t = d.sqrMagnitude < 1e-6f ? 0 : Mathf.Clamp01(Vector3.Dot(p - a, d) / d.sqrMagnitude); return (a + d * t - p).magnitude; }

        // ---------- firedamp ----------
        const float Leaking = 6, BlastR = 5.5f;
        IEnumerator Firedamp(HazardOrder o)
        {
            var s = Place(o); if (s == null || Age(o) > Leaking + 3) yield break; var at = s.pos; var pl = w.game.player; var hiss = sound.Play("hiss", at + Vector3.up * .4f, .9f, 34, 1, true);
            // a sick yellow-green haze creeps over the floor, blue flames wander in it, then they catch
            var gas = Fx("Gaz", at + Vector3.up * .5f, new Color(.62f, .72f, .22f, .34f), 26, 4, 2.6f, .35f, -.004f, new Vector3(1.5f, .4f, 1.5f)); var wisp = Fx("Blekitne plomyki", at + Vector3.up * .4f, new Color(.35f, .6f, 1, .95f), 26, 1.1f, .16f, .3f, -.05f, new Vector3(2, .3f, 2), true, 1); var glow = new GameObject("Blask gazu").AddComponent<Light>(); glow.transform.SetParent(fx, false); glow.transform.position = at + Vector3.up; glow.type = LightType.Point; glow.color = new Color(.5f, .72f, .5f); glow.range = 9; glow.intensity = 0; var gs = gas.shape; var ws = wisp.shape;
            for (float a = Age(o); a < Leaking; a = Age(o)) { float k = Mathf.Clamp01(a / Leaking), r = Mathf.Lerp(1.5f, BlastR * 1.7f, k); gs.scale = new Vector3(r, .5f, r); ws.scale = new Vector3(r, .3f, r); hiss.Pitch = 1 + .5f * k * k; glow.intensity = (3 + 9 * k) * (.6f + .5f * Mathf.PerlinNoise(Time.time * (4 + 14 * k), 1)); yield return null; }
            hiss.End(.05f); Stop(gas, 4); Stop(wisp, 1.5f); sound.Play("blast", at + Vector3.up, 1, 150); Boom(at + Vector3.up * 1.2f, 5); Boom(at + Vector3.up * 2.4f, 3); Ring(at + Vector3.up * .3f, BlastR * 1.5f);
            // the gas itself burns off, low over the whole floor, after the bang
            Puff(Fx("Plonacy gaz", at + Vector3.up * .4f, new Color(1, .5f, .16f, .95f), 260, .8f, 1.5f, 1.4f, -.35f, new Vector3(BlastR * 1.5f, .3f, BlastR * 1.5f), true, 1), 1.1f, 2); w.Rumble(at, 1.1f, 48); StartCoroutine(w.After(at, 6, 3.5f));
            var off = P + Vector3.up * .9f - at; if (off.magnitude < BlastR && !Physics.Linecast(at + Vector3.up * 1.2f, P + Vector3.up * 1.2f, 1, QueryTriggerInteraction.Ignore)) { off.y = 0; float close = 1 - off.magnitude / BlastR; Knock(off.normalized * (8 + 6 * close) + Vector3.up * (4 + 4 * close), Mathf.RoundToInt(25 + 55 * close)); }
            StartCoroutine(Shred(at)); foreach (var x in w.Near("Stemple", at + Vector3.up, 3.5f)) w.Crack(x, Random.Range(.05f, .4f), at, 8, 12);
            // a white hot heart inside the orange, and black smoke above it
            Puff(Fx("Jadro ognia", at + Vector3.up * .5f, new Color(1, .88f, .5f, 1), 200, .5f, .8f, 1.6f, -.3f, new Vector3(BlastR, .4f, BlastR), true, 1), .7f, 2); Puff(Fx("Czarny dym", at + Vector3.up * 1.6f, new Color(.13f, .11f, .1f, .6f), 40, 3.4f, 1.8f, 1, -.05f, new Vector3(BlastR, .6f, BlastR)), 1.2f, 5); glow.color = new Color(1, .7f, .35f); glow.range = 26; for (float a = 0; a < .7f; a += Time.deltaTime) { glow.intensity = Mathf.Max(60, 260 * Mathf.Pow(1 - a / .7f, 2)); yield return null; }
            // the burning gas lights the walls until it is gone
            glow.color = new Color(1, .5f, .18f); for (float a = 0; a < 1.6f; a += Time.deltaTime) { glow.intensity = 60 * (1 - a / 1.6f) * (.75f + .5f * Mathf.PerlinNoise(Time.time * 11, 5)); yield return null; } Destroy(glow.gameObject);
        }
        /// One thing per frame, so the blast does not stop the picture
        IEnumerator Shred(Vector3 at) { foreach (string n in Light_) foreach (var x in w.Near(n, at + Vector3.up * .5f, 4.5f)) { yield return null; if (x) w.Smash(x, at, 9, 4); } }
        /// Things light enough to go to pieces next to a blast
        static readonly string[] Light_ = { "barrel", "crate", "pallet", "planks", "spool" };

        // ---------- the power fails ----------
        const float OutFor = 38; int outs; bool gone;
        IEnumerator Blackout(HazardOrder o)
        {
            if (o.way > 0) gone = true; int me = ++outs; var rnd = new System.Random(o.seed); if (Age(o) < 6 && !w.dark)
            {
                float t = Age(o); bool on = true; while (t < 2.6f) { float k = Mathf.Clamp01(t / 2.6f); if (rnd.NextDouble() < .75) { on = !on; w.Power(on); if (!on) { Spit(); sound.Around("buzz", .2f + .15f * k, Random.Range(.85f, 1.1f)); } } yield return new WaitForSeconds(R(rnd, .05f, .32f) * (1.25f - k * .7f)); t = Age(o); }
                Spit();
            }
            if (outs != me) yield break; if (Age(o) < 6) sound.Around("down", .6f); w.Power(false); if (gone) yield break;
            while (Age(o) < OutFor) { if (gone || outs != me) yield break; yield return null; }
            // it comes back, not at the first try
            sound.Around("up", .5f); for (int i = 0; i < 5; i++) { if (gone || outs != me) yield break; w.Power(i % 2 == 0); yield return new WaitForSeconds(i == 1 ? .7f : R(rnd, .05f, .18f)); } if (!gone && outs == me) w.Power(true);
        }
        /// Sparks out of the lamps nearest to the player
        void Spit() { int n = 0; foreach (var l in w.look.lamps) { if (!l.l || !l.power || (l.p - P).sqrMagnitude > 400) continue; Puff(Fx("Iskry z lampy", l.p, new Color(1, .82f, .5f, 1), 260, .7f, .035f, 2.6f, .9f, Vector3.one * .12f, true, 1), .08f, 1.5f); if (++n >= 3) break; } }

        // ---------- bats run from something ----------
        const int Flight = 44; const float BatSpeed = 11;
        IEnumerator Swarm(HazardOrder o)
        {
            // from the farthest place somebody can walk to, through the passages, out towards the station
            var walk = w.cave.WalkHome(); var from = w.cave.station; foreach (var r in w.cave.rooms) if (walk[r.id] > walk[from.id]) from = r; var way = w.cave.Route(from, w.cave.station); var path = new List<Vector3>(); var at = from; foreach (var t in way) { bool fwd = t.a == at; at = fwd ? t.b : t.a; float up = Mathf.Clamp(t.height * .55f, 1.9f, 3.2f); for (int i = 0; i < t.pts.Count; i++) path.Add(t.pts[fwd ? i : t.pts.Count - 1 - i] + Vector3.up * up); }
            for (int i = path.Count - 1; i > 0; i--) if ((path[i] - path[i - 1]).sqrMagnitude < .04f) path.RemoveAt(i); if (path.Count < 4) yield break; var far = new float[path.Count]; for (int i = 1; i < far.Length; i++) far[i] = far[i - 1] + Vector3.Distance(path[i - 1], path[i]); float len = far[far.Length - 1], end = len / BatSpeed + 3; if (Age(o) > end) yield break;
            var rnd = new System.Random(o.seed); var bat = new Transform[Flight]; var off = new Vector4[Flight]; var size = new float[Flight]; for (int i = 0; i < Flight; i++) { size[i] = R(rnd, .8f, 1.35f); bat[i] = Props.Put("batfly", path[0], Quaternion.identity, Vector3.one * size[i], fx, false).transform; off[i] = new Vector4(R(rnd, -1.15f, 1.15f), R(rnd, -.6f, .5f), R(rnd, 0, 26), R(rnd, 0, 6.28f)); bat[i].gameObject.SetActive(false); }
            var voice = sound.Play("bats", path[0], 1, 42, 1, true); int seg = 1;
            for (float t = Age(o); t < end; t = Age(o))
            {
                float head = t * BatSpeed; for (int i = 0; i < Flight; i++)
                {
                    float d = head - off[i].z; bool on = d > 0 && d < len - 6; if (bat[i].gameObject.activeSelf != on) bat[i].gameObject.SetActive(on); if (!on) continue; int k = System.Array.BinarySearch(far, d); k = Mathf.Clamp(k < 0 ? ~k : k, 1, far.Length - 1); var a = path[k - 1]; var b = path[k]; var v = (b - a).normalized; var sd = Across(new Vector3(v.x, 0, v.z).normalized); float ph = off[i].w;
                    bat[i].position = Vector3.Lerp(a, b, Mathf.InverseLerp(far[k - 1], far[k], d)) + sd * (off[i].x + .35f * Mathf.Sin(t * 3.1f + ph)) + Vector3.up * (off[i].y + .25f * Mathf.Sin(t * 4.3f + ph * 2)); bat[i].rotation = Quaternion.Slerp(bat[i].rotation, Quaternion.LookRotation(-v), Time.deltaTime * 8) ; float flap = Mathf.Sin(t * 27 + ph * 3); bat[i].localScale = new Vector3(size[i] * (.72f + .28f * Mathf.Abs(flap)), size[i] * (1 + .55f * flap), size[i]);
                }
                while (seg < far.Length - 1 && far[seg] < head - 12) seg++; voice.transform.position = path[seg]; voice.level = Mathf.Clamp01((end - t) / 2); yield return null;
            }
            voice.End(.3f); foreach (var b in bat) if (b) Destroy(b.gameObject);
        }

        // ---------- FUNGAL HOLLOW ----------
        /// A chimney coughs, then a cloud of spores stands there for most of a minute. Running through hurts, standing in it hurts a lot.
        const float Cough = 3, Cloudy = 55;
        IEnumerator Spores(HazardOrder o)
        {
            var place = Place(o); if (place == null || Age(o) > Cloudy) yield break; var s = place.pos; foreach (var x in w.spores) if ((x - place.pos).sqrMagnitude < 16) { s = x; break; }
            var green = new Color(.50f, .72f, .34f, .30f); for (float t = Age(o), puff = 0; t < Cough; t = Age(o)) { if (t >= puff) { puff = t + 1; sound.Play("hiss", s + Vector3.up, .5f + .15f * t, 40, .5f + .12f * t).End(.5f); Puff(Fx("Kaszel komina", s + Vector3.up * 1.2f, green, 60, 2.5f, 1.2f + .4f * t, 1.6f, -.03f, Vector3.one * .4f), .25f, 3); } yield return null; }
            cloud = s + Vector3.up * 2; sound.Play("hiss", cloud, .9f, 45, .6f).End(3); int k = clouds.Count; clouds.Add(new Vector4(s.x, s.y + 2, s.z, 0));
            var a = Fx("Zarodniki", cloud, green, 11, 7, 5f, .6f, -.01f, new Vector3(8, 3, 8)); var b = Fx("Iskry", cloud, new Color(.8f, 1, .5f, .9f), 60, 5, .08f, 1, -.02f, new Vector3(9, 4, 9), true, 1);
            for (float t = Age(o); t < Cloudy; t = Age(o)) { cloudR = Mathf.Min(7, (t - Cough) * 2.5f); clouds[k] = new Vector4(s.x, s.y + 2, s.z, cloudR); if (t > Cloudy - 6) { Stop(a, 7); Stop(b, 7); break; } yield return null; }
            while (Age(o) < Cloudy) { clouds[k] = new Vector4(s.x, s.y + 2, s.z, 7 * Mathf.Clamp01((Cloudy - Age(o)) / 6)); yield return null; } clouds[k] = Vector4.zero;
        }
        IEnumerator Super(HazardOrder o)
        {
            w.bounceV = 21; var l = new List<ParticleSystem>(); foreach (var b in w.bouncers) if ((b - P).magnitude < 90) l.Add(Fx("Bable", b + Vector3.up * 1.4f, new Color(.7f, 1, .75f, .9f), 34, 2.2f, .12f, .9f, -.06f, new Vector3(3, .3f, 3), true, 1)); yield return new WaitForSeconds(12); foreach (var p in l) Stop(p, 3);
        }

        // ---------- FLOODED SHAFT ----------
        IEnumerator Surge(HazardOrder o) { if (Age(o) < Stale) { sound.Around("surge", .9f); for (float t = Age(o); t < 3; t = Age(o)) { w.game.player.shake = Mathf.Max(w.game.player.shake, .5f); yield return null; } } w.waterTarget = Mathf.Min(w.waterTarget + .8f, Top); yield return new WaitForSeconds(2); }
    }
}
