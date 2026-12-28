using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// Wydarzenia w jaskiniach. Odpalaja sie same co jakis czas, a w tescie takze klawiszami 1, 2, 3.
    /// Sa nieodwracalne: zawal, zerwany most, ciemnosc, zarodniki i woda zostaja do konca wyprawy. Droga do pociagu zawsze zostaje wolna.
    public partial class EventRunner : MonoBehaviour
    {
        public string[] names; public string banner = "", sub = ""; public float next, rise; public int done; public bool[] busy = new bool[3];
        /// Dla testu i innych systemow: gdzie wlasnie cos sie dzieje
        public Vector3 cloud, caveAt, caveDir; public Transform cart; public float cloudR;
        World w; Transform fx; float bannerEnd; readonly bool[] once = new bool[3]; readonly List<Vector4> clouds = new List<Vector4>();
        CaveType T { get { return w.cave.spec.type; } }
        Vector3 P { get { return w.game.player.transform.position; } }

        public void Init(World world)
        {
            w = world; fx = new GameObject("Efekty").transform; fx.SetParent(w.transform, false); next = Time.time + 25; rise = T == CaveType.FloodedShaft ? .004f : 0;
            names = T == CaveType.RustyVein ? new[] { "Cave-in", "Power cut", "Runaway cart" } : T == CaveType.FungalHollow ? new[] { "Spore cloud", "Mushrooms go dark", "Super bounce" } : new[] { "Flood surge", "Short circuit", "Wall collapse" }; Air();
        }
        public void Say(string a, string b, float t) { banner = a; sub = b; bannerEnd = Time.time + t; }
        void Update()
        {
            if (Time.time > bannerEnd) banner = sub = ""; Choke(); if (rise > 0) w.waterTarget = Mathf.Min(w.waterTarget + rise * Time.deltaTime, Top);
            // network mode: no cave events yet, every machine would roll its own
            if (!w.game.Net && Time.time > next) { next = Time.time + Random.Range(35f, 60f); int k = Random.Range(0, 3); for (int i = 0; i < 3 && busy[k]; i++) k = (k + 1) % 3; Fire(k); }
        }
        /// Najwyzszy poziom wody: hale da sie jeszcze przejsc w brod albo przeplynac
        float Top { get { return Mathf.Min(w.cave.waterline + 2.3f, w.cave.station.pos.y - 1.2f); } }
        public void Fire(int i) { if (i < 0 || i > 2 || busy[i]) return; StartCoroutine(Run(i)); }
        IEnumerator Run(int i)
        {
            busy[i] = true; done++; IEnumerator e;
            if (T == CaveType.RustyVein) e = i == 0 ? CaveIn() : i == 1 ? Dark("POWER CUT", "It is not coming back. Use your lamp [F]") : Cart();
            else if (T == CaveType.FungalHollow) e = i == 0 ? Spores() : i == 1 ? Dark("THE MUSHROOMS GO DARK", "They will not glow again") : Super();
            else e = i == 0 ? Surge() : i == 1 ? Dark("SHORT CIRCUIT", "It is not coming back. Use your lamp [F]") : CaveIn();
            yield return StartCoroutine(e); busy[i] = once[i];
        }

        // ---------- czastki ----------
        static readonly Material[] mats = new Material[3];
        /// kind: 0 dym oswietlany lampami, 1 swieci samo, 2 drobny pyl widoczny tylko w swietle
        static Material Mat(int kind) { if (mats[kind]) return mats[kind]; var m = Props.New("Smoke", Props.water); m.SetFloat("_Self", kind == 1 ? 1 : 0); m.SetFloat("_Rag", kind == 0 ? 1 : 0); m.SetFloat("_Soft", kind == 0 ? .55f : 6); m.SetFloat("_Gain", kind == 0 ? 1.5f : kind == 1 ? 1.6f : 5); return mats[kind] = m; }
        public ParticleSystem Fx(string n, Vector3 p, Color c, float rate, float life, float size, float speed, float grav, Vector3 box, bool world = true, int kind = 0) { return Spray(fx, n, p, c, rate, life, size, speed, grav, box, world, kind); }
        public static ParticleSystem Spray(Transform fx, string n, Vector3 p, Color c, float rate, float life, float size, float speed, float grav, Vector3 box, bool world = true, int kind = 0)
        {
            var g = new GameObject(n); g.transform.SetParent(fx, false); g.transform.position = p; var ps = g.AddComponent<ParticleSystem>(); var m = ps.main; m.startLifetime = new ParticleSystem.MinMaxCurve(life * .6f, life * 1.2f); m.startSize = new ParticleSystem.MinMaxCurve(size * .5f, size * 1.4f); m.startSpeed = speed; m.startColor = c; m.gravityModifier = grav; m.maxParticles = 1500; m.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f); if (world) m.simulationSpace = ParticleSystemSimulationSpace.World;
            var e = ps.emission; e.rateOverTime = rate * Gfx.Haze; var s = ps.shape; s.shapeType = ParticleSystemShapeType.Box; s.scale = box; var o = ps.colorOverLifetime; o.enabled = true; var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .2f), new GradientAlphaKey(1, .6f), new GradientAlphaKey(0, 1) }); o.color = gr;
            var no = ps.noise; no.enabled = grav < .2f; no.strength = size > 2 ? .12f : .35f; no.frequency = size > 2 ? .08f : .3f; var r = g.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = Mat(kind); r.shadowCastingMode = ShadowCastingMode.Off; r.maxParticleSize = 3; return ps;
        }
        /// Pyl w swietle lamp i niska mgla wokol gracza
        void Air()
        {
            var f = w.cave.spec.fog; float k = 1 / Mathf.Max(.01f, Mathf.Max(f.r, Mathf.Max(f.g, f.b))); var tint = new Color(f.r * k, f.g * k, f.b * k); var pl = w.game.player.transform;
            var c = Color.Lerp(Color.white, tint, .45f); c.a = .55f; Fx("Pyl", P, c, 70, 8, .028f, .06f, -.001f, new Vector3(24, 8, 24), true, 2).gameObject.AddComponent<Follow>().t = pl;
            c = Color.Lerp(Color.white, tint, .7f); c.a = T == CaveType.RustyVein ? .09f : .15f; var m = Fx("Mgla przy ziemi", P, c, 5, 15, 7.5f, .05f, 0, new Vector3(46, .5f, 46)); var a = m.gameObject.AddComponent<Follow>(); a.t = pl; a.up = .5f; a.ground = w;
            var foam = Color.Lerp(w.cave.spec.river, Color.white, .72f); foreach (var q in w.splash) { foam.a = .42f; var at = new Vector3(q.x, q.y + .5f, q.z); Fx("Mgielka wodospadu", at, foam, 9, 3.2f, 2.6f, .5f, -.02f, new Vector3(q.w, .4f, 2)); foam.a = .8f; Fx("Krople wodospadu", at, foam, 40, .8f, .07f, 2.6f, .9f, new Vector3(q.w, .2f, 1), true, 1); }
            if (T == CaveType.FungalHollow) { var s = Fx("Zarodniki w powietrzu", P, new Color(tint.r, tint.g, tint.b, .8f), 16, 9, .05f, .08f, -.004f, new Vector3(26, 7, 26), true, 1); s.gameObject.AddComponent<Follow>().t = pl; }
        }
        public void Stop(ParticleSystem p, float wait) { if (!p) return; p.Stop(); Destroy(p.gameObject, wait); }
        public void Boom(Vector3 c, float r)
        {
            StartCoroutine(Burst(Fx("Ogien", c, new Color(1, .62f, .25f, .9f), 420, .5f, 2.1f, 5, -.1f, Vector3.one * r * .5f, true, 1), .16f, 2)); StartCoroutine(Burst(Fx("Dym", c, new Color(.52f, .47f, .42f, .55f), 130, 6.5f, 4.6f, 1.7f, -.012f, Vector3.one * r), .45f, 9)); StartCoroutine(Burst(Fx("Iskry", c, new Color(1, .78f, .4f, 1), 900, 1.1f, .07f, 9, .8f, Vector3.one * .6f, true, 1), .12f, 3));
        }
        /// Mniejszy huk: rozbita blokada, wozek
        public void Boom2(Vector3 c) { Puff(Fx("Dym", c, new Color(.56f, .47f, .37f, .5f), 120, 3, 2.6f, 1.6f, -.01f, new Vector3(2, 1.6f, 2)), .25f, 5); Puff(Fx("Drzazgi", c, new Color(.7f, .54f, .34f, 1), 900, 1.2f, .07f, 7, 1, Vector3.one * .8f), .1f, 2); }
        public void Puff(ParticleSystem p, float on, float wait) { StartCoroutine(Burst(p, on, wait)); }
        IEnumerator Burst(ParticleSystem p, float t, float wait) { yield return new WaitForSeconds(t); Stop(p, wait); }

        // ---------- RUSTY VEIN ----------
        class Heap { public List<GameObject> g = new List<GameObject>(); }
        IEnumerator CaveIn()
        {
            // tylko przejscie, bez ktorego nadal da sie dojsc do stacji: most sie urywa albo szczelina sie zasypuje
            var c = w.cave.tunnels.FindAll(t => (t.bar == Bar.None && (t.way == Way.Gorge ? t.Length > 14 && t.width < 7 && t.b.kind != RoomKind.Station : t.way == Way.Bridge)) && w.cave.CanBlock(t)); if (c.Count == 0) { Say("The mine holds... for now", "", 3); yield break; }
            c.Sort((x, y) => (Mid(x) - P).sqrMagnitude.CompareTo((Mid(y) - P).sqrMagnitude)); var tn = c[Random.Range(0, Mathf.Min(2, c.Count))]; if (tn.way == Way.Bridge) { yield return StartCoroutine(Tear(tn)); yield break; } int k = tn.pts.Count / 2; float bd = 1e9f;
            for (int i = 3; i < tn.pts.Count - 3; i++) { if (w.cave.RoomAt(tn.pts[i]) != null) continue; float d = (tn.pts[i] - P).sqrMagnitude; if (d < bd) { bd = d; k = i; } }
            Vector3 at = tn.pts[k], g; if (w.cave.Ground(at + Vector3.up * 1.5f, out g)) at = g; var dir = tn.pts[k + 1] - tn.pts[k - 1]; dir.y = 0; dir.Normalize(); caveAt = at; caveDir = dir; var sd = new Vector3(-dir.z, 0, dir.x);
            Say("THE CEILING CREAKS!", "Get out of the tunnel", 4.5f); var pl = w.game.player; var dust = Fx("Sypiacy pyl", at + Vector3.up * 3.2f, new Color(.62f, .5f, .38f, .6f), 50, 1.6f, .5f, .1f, .45f, new Vector3(6, .3f, 6)); StartCoroutine(w.After(at, 3, 4));
            // stemple w poblizu trzeszcza i pekaja jeden po drugim, zanim runie strop
            foreach (var x in w.Near("Stemple", at, 6)) w.Crack(x, Random.Range(2.2f, 3.8f), at + Vector3.up * 3, 3, 7);
            float t0 = Time.time, beat = 0; while (Time.time - t0 < 4) { float n = Mathf.Clamp01(1 - (P - at).magnitude / 45), k0 = (Time.time - t0) / 4; if (Time.time > beat) { beat = Time.time + Mathf.Lerp(.9f, .25f, k0); w.Rumble(at, .35f + k0 * .6f, 45); } pl.shake = Mathf.Max(pl.shake, n * .3f * k0); yield return null; }
            tn.blocked = true; w.game.MapChanged(); var h = new Heap(); int N = 34; var to = new Vector3[N]; var from = new Vector3[N]; var go = new float[N]; var spin = new Vector3[N]; var land = new bool[N]; var rest = new Quaternion[N]; Vector3 top; float roof = w.cave.Ceiling(at + Vector3.up * 1.5f, out top) ? top.y - .5f : at.y + 6;
            for (int i = 0; i < N; i++)
            {
                // najpierw kilka drobnych, potem wielkie plyty, na koncu reszta
                bool slab = i > 5 && i < 12; float s = i <= 5 ? Random.Range(.3f, .5f) : slab ? Random.Range(1.3f, 1.7f) : Random.Range(.65f, 1.15f); float lift = Mathf.Max(0, (i - 5f) / (N - 5f)); to[i] = at + sd * Random.Range(-.62f, .62f) * tn.width + dir * Random.Range(-1.9f, 1.9f) + Vector3.up * (lift * 3.8f - .1f); from[i] = new Vector3(to[i].x, Mathf.Max(roof + Random.Range(0, .8f), to[i].y + .4f), to[i].z); go[i] = i <= 5 ? i * .09f : slab ? .55f + (i - 6) * .13f : 1.05f + (i - 12) * .055f; spin[i] = Random.insideUnitSphere * 260; rest[i] = Random.rotation;
                var o = Props.Put("boulder" + Random.Range(0, 4), from[i], rest[i], Vector3.one * s, fx); o.SetActive(false); h.g.Add(o);
            }
            bool struck = false; for (float a = 0; a < 3.4f; a += Time.deltaTime)
            {
                int left = 0; for (int i = 0; i < N; i++) { if (land[i]) continue; left++; float q = a - go[i]; if (q < 0) continue; var o = h.g[i]; if (!o.activeSelf) o.SetActive(true); float y = from[i].y - 1.2f * q - 9 * q * q; if (y > to[i].y) { o.transform.position = new Vector3(to[i].x, y, to[i].z); o.transform.rotation = Quaternion.Euler(spin[i] * q) * rest[i]; if (!struck && (P - o.transform.position).magnitude < 1.5f) { struck = true; pl.Hurt(40, (P - at).normalized * 9 + Vector3.up); } continue; } land[i] = true; o.transform.position = to[i]; Props.Solid(o, true); float big = o.transform.localScale.x; w.Rumble(to[i], .35f + big * .5f, 38); if (big > .9f || i % 3 == 0) Crumbs(to[i], .6f + big, new Color(.5f, .42f, .33f, .5f)); if (i == 8) Ring(at + Vector3.up * .3f, 5); }
                if (left == 0) break; yield return null;
            }
            for (int i = 0; i < N; i++) if (!land[i]) { h.g[i].SetActive(true); h.g[i].transform.position = to[i]; Props.Solid(h.g[i], true); }
            var wall = new GameObject("Zawal"); wall.transform.SetParent(fx, false); wall.transform.position = at + Vector3.up * 2; wall.transform.rotation = Quaternion.LookRotation(dir); wall.AddComponent<BoxCollider>().size = new Vector3(tn.width * 1.7f, 5.5f, 1.6f); h.g.Add(wall);
            if (Mathf.Abs(Vector3.Dot(P - at, dir)) < 1.4f && (P - at).magnitude < 5) pl.Teleport(at + dir * 4 + Vector3.up * .6f, 0); var puff = Fx("Chmura pylu", at + Vector3.up, new Color(.5f, .42f, .33f, .5f), 90, 4, 3.6f, 1.2f, 0, new Vector3(5, 3, 5)); StartCoroutine(w.After(at, 5, 3)); yield return new WaitForSeconds(.7f); Stop(puff, 5); Stop(dust, 3); Say("CAVE-IN", "Nothing will move that. Find another way", 5);
        }
        IEnumerator Tear(Tunnel t)
        {
            var s = w.spans.Find(x => x.t == t); caveAt = t.Deck(.5f); caveDir = Cave.Way2(t.p0, t.p1); Say("A BRIDGE IS GIVING WAY!", "Get off the planks", 4.5f); float t0 = Time.time, beat = 0; while (Time.time - t0 < 4) { float k = (Time.time - t0) / 4; if (Time.time > beat) { beat = Time.time + Mathf.Lerp(.8f, .2f, k); w.Rumble(caveAt, .3f + k * .5f, 30); Crumbs(t.Deck(Random.Range(.3f, .7f)), .35f, new Color(.56f, .45f, .32f, .4f)); } yield return null; }
            yield return StartCoroutine(w.Unzip(s)); var puff = Fx("Kurz", caveAt, new Color(.5f, .42f, .33f, .5f), 60, 3, 2.4f, 1, 0, new Vector3(5, 1, 5)); Say("BRIDGE DOWN", "It is gone. Find another way", 5); yield return new WaitForSeconds(.8f); Stop(puff, 4);
        }
        static Vector3 Mid(Tunnel t) { return t.pts[t.pts.Count / 2]; }
        IEnumerator Cart()
        {
            var tr = w.track; if (tr.Count < 20) yield break; int near = 0; for (int i = 0; i < tr.Count; i++) if ((tr[i] - P).sqrMagnitude < (tr[near] - P).sqrMagnitude) near = i; bool fwd = near > tr.Count / 2; int s = Mathf.Clamp(near + (fwd ? -40 : 40), 1, tr.Count - 2); if (Mathf.Abs(s - near) < 14) { fwd = !fwd; s = Mathf.Clamp(near + (fwd ? -40 : 40), 1, tr.Count - 2); } int st = fwd ? 1 : -1;
            Say("RUNAWAY CART!", "Get off the tracks", 5); var g = Props.Put("cart", tr[s], Quaternion.identity, Vector3.one * 1.1f, fx); cart = g.transform; var lg = new GameObject("swiatlo"); lg.transform.SetParent(g.transform, false); lg.transform.localPosition = new Vector3(0, 1.8f, 0); var li = lg.AddComponent<Light>(); li.type = LightType.Point; li.color = new Color(1, .45f, .2f); li.intensity = 26; li.range = 15; float f = s; bool hit = false; var spark = Fx("Iskry spod kol", tr[s], new Color(1, .7f, .3f, 1), 90, .5f, .05f, 2, .7f, new Vector3(1, .1f, 1), true, 1);
            while (f > 0 && f < tr.Count - 1 && Mathf.Abs(f - s) < 95)
            {
                f += st * Time.deltaTime * 6.4f; if (f <= 0 || f >= tr.Count - 1) break; int i = (int)f; var p = Vector3.Lerp(tr[i], tr[i + 1], f - i); var d = tr[i + 1] - tr[i]; g.transform.position = p + Vector3.up * .22f; spark.transform.position = p + Vector3.up * .3f; if (d.sqrMagnitude > .01f) g.transform.rotation = Quaternion.LookRotation(d * st) * Quaternion.Euler(0, 90, Mathf.Sin(Time.time * 17) * 1.6f);
                float q = (P - p).magnitude; w.game.player.shake = Mathf.Max(w.game.player.shake, Mathf.Clamp01(.6f - q / 25)); if (q < 1.7f && !hit) { hit = true; w.game.player.Hurt(45, d.normalized * st * 11 + Vector3.up * 2); } yield return null;
            }
            Stop(spark, 1);
            // wykoleja sie, podskakuje i rozpada na kawalki
            var e0 = g.transform.position; var q0 = g.transform.rotation; var go = q0 * Quaternion.Euler(0, -90, 0) * Vector3.forward; for (float a = 0; a < .5f; a += Time.deltaTime) { float k = a / .5f; g.transform.position = e0 + go * (1.5f * k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * .8f); g.transform.rotation = Quaternion.AngleAxis(-55 * k, Vector3.Cross(Vector3.up, go)) * q0; yield return null; }
            var c = g.transform.position + Vector3.up * .5f; cart = null; Boom2(c); Ring(c, 3); w.Rumble(c, 1, 30); w.Smash(g, c - go * 1.5f, 6, 9); w.Spill(c, go, 9); yield return new WaitForSeconds(.4f);
        }

        // ---------- ciemnosc ----------
        IEnumerator Dark(string a, string b)
        {
            once[1] = true; for (int i = 0; i < 7; i++) { w.Power(i % 2 == 1); yield return new WaitForSeconds(Random.Range(.06f, .28f)); } w.Power(false); Say(a, b, 6);
        }

        // ---------- FUNGAL HOLLOW ----------
        /// Zarodniki zostaja w tym miejscu na zawsze. Przebiegniecie boli, stanie w srodku zabija.
        IEnumerator Spores()
        {
            var l = w.spores.FindAll(x => !clouds.Exists(c => (new Vector3(c.x, c.y, c.z) - x).sqrMagnitude < 200)); if (l.Count == 0 || clouds.Count > 3) { once[0] = true; yield break; } l.Sort((x, y) => (x - P).sqrMagnitude.CompareTo((y - P).sqrMagnitude)); var s = l[0]; Say("SPORE CLOUD", "This place is poisoned for good", 5); cloud = s + Vector3.up * 2; int k = clouds.Count; clouds.Add(new Vector4(s.x, s.y, s.z, 0));
            Fx("Zarodniki", s + Vector3.up * 2, new Color(.50f, .72f, .34f, .30f), 11, 7, 5f, .6f, -.01f, new Vector3(8, 3, 8)); Fx("Iskry", s + Vector3.up * 2, new Color(.8f, 1, .5f, .9f), 60, 5, .08f, 1, -.02f, new Vector3(9, 4, 9), true, 1); float t = 0; while (t < 3) { t += Time.deltaTime; cloudR = Mathf.Min(7.5f, t * 3); clouds[k] = new Vector4(s.x, s.y + 2, s.z, cloudR); yield return null; }
        }
        void Choke() { foreach (var c in clouds) if ((P - new Vector3(c.x, c.y, c.z)).magnitude < c.w) { w.game.player.Hurt(Time.deltaTime * 4.5f, Vector3.zero); w.game.haze = Mathf.MoveTowards(w.game.haze, 1, Time.deltaTime * .8f); } }
        IEnumerator Super()
        {
            Say("SUPER BOUNCE", "The caps are swollen. Jump on them!", 6); w.bounceV = 21; var l = new List<ParticleSystem>(); foreach (var b in w.bouncers) if ((b - P).magnitude < 90) l.Add(Fx("Bable", b + Vector3.up * 1.4f, new Color(.7f, 1, .75f, .9f), 34, 2.2f, .12f, .9f, -.06f, new Vector3(3, .3f, 3), true, 1)); once[2] = true; yield return new WaitForSeconds(12); foreach (var p in l) Stop(p, 3);
        }

        // ---------- FLOODED SHAFT ----------
        IEnumerator Surge() { Say("THE DAM IS LEAKING!", "The water will not go back down", 5); float t = 0; while (t < 3) { t += Time.deltaTime; w.game.player.shake = Mathf.Max(w.game.player.shake, .5f); yield return null; } w.waterTarget = Mathf.Min(w.waterTarget + .8f, Top); if (w.waterTarget >= Top - .05f) once[0] = true; yield return new WaitForSeconds(2); }
    }
    /// Efekt podaza za graczem; z ground trzyma sie podlogi
    public class Follow : MonoBehaviour { public Transform t; public float up = 2; public World ground; void LateUpdate() { if (!t) return; Vector3 g, p = t.position; if (ground && ground.cave.Ground(p + Vector3.up, out g)) p = g; transform.position = Vector3.Lerp(transform.position, p + Vector3.up * up, (transform.position - p).sqrMagnitude > 900 ? 1 : Time.deltaTime * 4); } }
}
