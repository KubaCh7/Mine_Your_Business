using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Zycie w lobby: wszystko, co sie rusza samo (lampy, drony, ogien, ruletka, prasa, dzwig...), czastki i rzeczy, ktore mozna podniesc.
    /// Kazdy ruchomy obiekt ma etykiete z Blendera, np. "swing:12" albo "spin:f:9". Liczby po dwukropku to jego ustawienia.
    public class LobbyLife : MonoBehaviour
    {
        public Player player; public Lobby lobby; public Loose hand; public readonly List<Loose> loose = new List<Loose>();
        delegate void Move(float t, float dt); class Mover { public Transform t; public Move f; public Vector3 p; public float near; } readonly List<Mover> movers = new List<Mover>();
        class Drone { public Transform body; public readonly Transform[] prop = new Transform[4]; public float phase; public Vector3 pos, vel; } readonly Dictionary<int, Drone> drones = new Dictionary<int, Drone>();
        class Arm { public Transform[] seg = new Transform[4]; public Quaternion[] q = new Quaternion[4]; public float phase; public ParticleSystem sparks; } readonly Dictionary<int, Arm> arms = new Dictionary<int, Arm>();
        class Slot { public Transform box, lever; public Quaternion lq; public Transform[] reel = new Transform[3]; public Quaternion[] q = new Quaternion[3]; public float[] at = new float[3], to = new float[3]; public float start = -99, next; public bool mine; } readonly Dictionary<int, Slot> slots = new Dictionary<int, Slot>();
        class Zap { public GameObject g; public int k; } readonly List<Zap> zaps = new List<Zap>();
        class Rail { public Transform t; public Vector3 p, dir; public float s, v, min, max; public BoxCollider box; } readonly List<Rail> rails = new List<Rail>();
        readonly Collider[] near = new Collider[48]; readonly List<Transform> bats = new List<Transform>(); ParticleSystem shards, ember, dust, drips; float batT = 14, dripT, tick; int turn; Transform fx;

        static float N(string s) { return float.Parse(s, System.Globalization.CultureInfo.InvariantCulture); }
        void Add(Transform t, float dist, Move f) { movers.Add(new Mover { t = t, f = f, p = t.position, near = dist * dist }); }

        public static LobbyLife Create(Lobby l, Player p) { var g = new GameObject("Zycie"); g.transform.SetParent(l.transform, false); var x = g.AddComponent<LobbyLife>(); x.lobby = l; x.player = p; x.fx = g.transform; Physics.IgnoreLayerCollision(Loose.Man, Loose.Small, true); p.gameObject.layer = Loose.Man; return x; }
        void OnDestroy() { Physics.IgnoreLayerCollision(Loose.Man, Loose.Small, false); }

        // ---------- etykiety ----------
        public void Tag(GameObject g, string tag)
        {
            var a = tag.Split(':'); var t = g.transform; var q = t.localRotation; var p = t.localPosition; var s = t.localScale; float h = p.x * 1.7f + p.z * 2.3f;
            switch (a[0])
            {
                case "loose": loose.Add(Loose.Make(g, tag, this)); break;
                // wahadlo: lampy, haki, hamak
                case "crt": lobby.screens.Tag(g, a); break;
                // widly wozka: powoli w gore i w dol
                case "lift": { float amp = N(a[1]), per = N(a[2]); Add(t, 45, (T, d) => t.localPosition = p + Vector3.up * amp * Ride(T, 0, 1, per)); break; }
                case "swing": { float o = N(a[1]) * 1.37f, k = 1.6f + Mathf.Repeat(o * .37f, 1) * 1.5f; Add(t, 34, (T, d) => t.localRotation = q * Quaternion.Euler(Mathf.Sin(T * 1.35f + o) * k, 0, Mathf.Cos(T * 1.07f + o * 1.7f) * k * .8f)); break; }
                case "sway": { float o = N(a[1]); Add(t, 60, (T, d) => t.localRotation = q * Quaternion.Euler(Mathf.Sin(T * 1.1f + o + p.x * .4f) * 9 + Mathf.Sin(T * 2.3f + o) * 3, 0, Mathf.Sin(T * .9f + o) * 3)); break; }
                // obrot: f = wokol osi patrzacej na plac, y = wokol pionu
                case "spin": { float v = N(a[2]); bool y = a[1] == "y"; Add(t, 90, (T, d) => t.localRotation = q * (y ? Quaternion.Euler(0, Mathf.Repeat(T * v, 360), 0) : Quaternion.Euler(0, 0, Mathf.Repeat(T * v, 360)))); break; }
                case "tilt": { float v = N(a[1]); Add(t, 90, (T, d) => { float c = Mathf.Repeat(T / 7, 1), k = c < .3f ? Mathf.Sin(c / .3f * Mathf.PI) : 0; t.localRotation = q * Quaternion.Euler(0, 0, k * k * v); }); break; }
                case "breath": Add(t, 22, (T, d) => { float k = Mathf.Sin(T * 1.6f + h); t.localScale = new Vector3(s.x * (1 + k * .010f), s.y * (1 + k * .035f), s.z * (1 + k * .012f)); }); break;
                // jezyki ognia
                case "flame": { float o = N(a[1]) * 2.1f + h; Add(t, 45, (T, d) => { float k = Mathf.PerlinNoise(T * 4.2f, o), w = Mathf.PerlinNoise(o, T * 3.1f); t.localScale = new Vector3(s.x * (.75f + .5f * w), s.y * (.55f + .95f * k), s.z * (.75f + .5f * w)); t.localRotation = q * Quaternion.Euler((Mathf.PerlinNoise(T * 2.3f, o + 9) - .5f) * 34, T * 70 + o * 50, (Mathf.PerlinNoise(o + 4, T * 2.6f) - .5f) * 34); }); break; }
                // prasa: powoli w gore, szybko w dol, para
                case "ram":
                    {
                        float amp = N(a[1]), per = N(a[2]); int last = -1; var puff = EventRunner.Spray(fx, "Para z prasy", t.position + Vector3.down * .55f, new Color(.85f, .88f, .9f, .22f), 0, 1.5f, .55f, .5f, -.05f, new Vector3(.7f, .05f, .5f)); var spark = EventRunner.Spray(fx, "Iskry z prasy", t.position + Vector3.down * .7f, new Color(1, .75f, .35f, 1), 0, .45f, .035f, 2.4f, .8f, new Vector3(.4f, .05f, .3f), true, 1);
                        Add(t, 40, (T, d) => { float c = Mathf.Repeat(T / per, 1); float k = c < .72f ? 0 : c < .76f ? (c - .72f) / .04f : c < .84f ? 1 : 1 - (c - .84f) / .16f; t.localPosition = p + Vector3.down * amp * k * k; int n = Mathf.FloorToInt(T / per); if (c > .76f && n != last) { if (last >= 0) { puff.Emit(14); spark.Emit(16); } last = n; } }); break;
                    }
                // rzeczy na tasmie: wjezdzaja z jednej strony, wyjezdzaja z drugiej
                case "belt": { float x0 = N(a[2]), lo = x0 < 0 ? -6.3f : 2.25f, hi = x0 < 0 ? -2.25f : 6.3f, L = hi - lo; var ax = t.localRotation * Vector3.right; Add(t, 40, (T, d) => { float u = Mathf.Repeat(x0 - lo + T * .34f, L), e = Mathf.Clamp01(Mathf.Min(u, L - u) / .16f); t.localPosition = p + ax * (lo + u - x0) + Vector3.down * (1 - e) * .22f; t.localScale = s * Mathf.Max(.02f, e); }); break; }
                // dzwig przed magazynem: hoist = ladunek, rope = lina miedzy nim a wysiegnikiem
                case "hoist": { float hi = N(a[2]), lo = N(a[3]), per = N(a[4]); Add(t, 90, (T, d) => t.localPosition = new Vector3(p.x, Lift(T, hi, lo, per), p.z)); hoist = (T) => Lift(T, hi, lo, per); break; }
                case "rope": Add(t, 90, (T, d) => { if (hoist != null) t.localScale = new Vector3(1, Mathf.Max(.1f, p.y - hoist(T)), 1); }); break;
                case "trolley": { float lo = N(a[2]), hi = N(a[3]), per = N(a[4]); Add(t, 90, (T, d) => t.localPosition = new Vector3(p.x, p.y, p.z + Ride(T, lo, hi, per))); break; }
                case "trolleyload": { float lo = N(a[2]), hi = N(a[3]), per = N(a[4]); Add(t, 90, (T, d) => { float z = Ride(T, lo, hi, per), v = Ride(T + .15f, lo, hi, per) - Ride(T - .5f, lo, hi, per); t.localPosition = new Vector3(p.x, p.y, p.z + z); t.localRotation = q * Quaternion.Euler(-v * 3.2f + Mathf.Sin(T * 1.2f) * 1.1f, 0, Mathf.Sin(T * .8f) * 1.3f); }); break; }
                case "steam": { var fz = EventRunner.Spray(fx, "Para z kratki", t.position + Vector3.up * .1f, new Color(.72f, .78f, .82f, .13f), 5, 3.4f, 1.15f, .75f, -.03f, new Vector3(.5f, .05f, .5f)); fz.transform.rotation = Quaternion.Euler(-90, 0, 0); break; }
                case "drone": { var x = Get(drones, (int)N(a[1])); x.body = t; x.phase = N(a[1]) * 2.4f; x.pos = p; var l = new GameObject("Swiatelko").AddComponent<Light>(); l.transform.SetParent(t, false); l.transform.localPosition = new Vector3(0, -.2f, -.3f); l.type = LightType.Point; l.range = 6; l.intensity = 2.2f; l.color = new Color(.5f, 1, .9f); l.shadows = LightShadows.None; break; }
                case "dprop": Get(drones, (int)N(a[1])).prop[(int)N(a[2])] = t; break;
                case "arm": { var x = Get(arms, (int)N(a[1])); x.seg[0] = t; x.q[0] = q; x.phase = N(a[1]) * 5.3f; break; }
                case "armp": { var x = Get(arms, (int)N(a[1])); int k = (int)N(a[2]); x.seg[k] = t; x.q[k] = q; break; }
                case "zap": zaps.Add(new Zap { g = g, k = (int)N(a[1]) }); break;
                case "claw": Add(t, 24, (T, d) => { float c = Mathf.Repeat(T / 9, 1), down = c > .55f && c < .85f ? Mathf.Sin((c - .55f) / .3f * Mathf.PI) : 0; t.localPosition = p + q * new Vector3(Mathf.Sin(T * .7f) * .26f, 0, Mathf.Cos(T * .53f) * .2f) + Vector3.down * down * .34f; }); break;
                case "slot": { var x = Get(slots, (int)N(a[1])); x.box = t; x.next = UnityEngine.Random.Range(4, 60f); break; }
                case "reel": { var x = Get(slots, (int)N(a[1])); int k = (int)N(a[2]); x.reel[k] = t; x.q[k] = q; x.at[k] = x.to[k] = 60 * UnityEngine.Random.Range(0, 6); t.localRotation = q * Quaternion.Euler(x.at[k], 0, 0); break; }
                case "lever": { var x = Get(slots, (int)N(a[1])); x.lever = t; x.lq = q; break; }
                case "railcart": { var r = new Rail { t = t, p = p, dir = new Vector3(N(a[1]), 0, N(a[2])), min = N(a[3]), max = N(a[4]), box = g.GetComponent<BoxCollider>() }; var rb = g.AddComponent<Rigidbody>(); rb.isKinematic = true; rails.Add(r); break; }
                // szlaban przy windzie co jakis czas sam sprawdza, czy dziala
                case "barrier": { float o = N(a[1]) * 9; Add(t, 60, (T, d) => { float c = Mathf.Repeat(T + o, 38), k = c < 2 ? c / 2 : c < 5 ? 1 : c < 7 ? (7 - c) / 2 : 0; t.localRotation = q * Quaternion.Euler(0, 0, -74 * k * k * (3 - 2 * k) + (k <= 0 ? Mathf.Sin(T * 1.3f + o) * .7f : 0)); }); break; }
            }
        }
        Func<float, float> hoist;
        static float Lift(float t, float hi, float lo, float per) { float c = Mathf.Repeat(t / per, 1), k = c < .35f ? 0 : c < .55f ? (c - .35f) / .2f : c < .8f ? 1 : (1 - c) / .2f; return Mathf.Lerp(hi, lo, k * k * (3 - 2 * k)); }
        static float Ride(float t, float lo, float hi, float per) { float c = Mathf.PingPong(t / per * 2, 1), k = Mathf.Clamp01((c - .06f) / .88f); return Mathf.Lerp(lo, hi, k * k * (3 - 2 * k)); }
        static V Get<V>(Dictionary<int, V> d, int k) where V : new() { V v; if (!d.TryGetValue(k, out v)) d[k] = v = new V(); return v; }

        // ---------- czastki ----------
        public void Air()
        {
            // drobny pyl plynacy w powietrzu, widac go tylko w swietle lamp; nic nie blokuje
            var c = new Color(.95f, .90f, .82f, .5f); dust = EventRunner.Spray(fx, "Pyl w powietrzu", Lobby.Spawn, c, 34, 9, .026f, .07f, -.001f, new Vector3(26, 8, 26), true, 2); dust.gameObject.AddComponent<Follow>().t = player.transform;
            var m = EventRunner.Spray(fx, "Mgielka przy ziemi", Lobby.Spawn, new Color(.55f, .66f, .70f, .045f), 3, 15, 7, .05f, 0, new Vector3(40, .5f, 40)); var f = m.gameObject.AddComponent<Follow>(); f.t = player.transform; f.up = .4f;
            // zar nad ogniskiem i w kominku, para nad garnkiem z ramenem
            foreach (var l in lobby.look.lamps) if (l.f == Flick.Fire) { bool big = l.i > 18; var e = EventRunner.Spray(fx, "Iskry", l.p + Vector3.down * (big ? .75f : .35f), new Color(1, .62f, .25f, 1), big ? 11 : 3, 2.1f, .034f, .5f, -.10f, new Vector3(.35f, .1f, .3f), true, 1); e.transform.rotation = Quaternion.Euler(-90, 0, 0); if (l.p.x < -8) { var s = EventRunner.Spray(fx, "Dym z ogniska", l.p, new Color(.34f, .32f, .31f, .12f), 4, 5, 1.6f, .6f, -.03f, new Vector3(.3f, .1f, .3f)); s.transform.rotation = Quaternion.Euler(-90, 0, 0); } }
            var pot = Ring(67.5f, 17.9f, -.7f, 1.5f); var st = EventRunner.Spray(fx, "Para z ramenu", pot, new Color(.9f, .92f, .95f, .16f), 5, 2.0f, .42f, .45f, -.03f, new Vector3(.25f, .05f, .25f)); st.transform.rotation = Quaternion.Euler(-90, 0, 0);
            shards = EventRunner.Spray(fx, "Odlamki szkla", Vector3.zero, new Color(.75f, .95f, .88f, .9f), 0, .8f, .05f, 2.2f, 1, Vector3.one * .08f, true, 1); drips = EventRunner.Spray(fx, "Krople", Vector3.zero, Color.white, 0, 1.9f, .05f, 0, 1.1f, Vector3.one, true, 0);
            foreach (var a in arms.Values) { a.sparks = EventRunner.Spray(fx, "Iskry spawania", Vector3.zero, new Color(1, .86f, .55f, 1), 0, .55f, .035f, 2.8f, .9f, Vector3.one * .05f, true, 1); }
        }
        /// Punkt na pierscieniu wokol windy: kat, promien, przesuniecie w prawo patrzac na budynek
        static Vector3 Ring(float a, float r, float x, float y) { a *= Mathf.Deg2Rad; return new Vector3(r * Mathf.Cos(a) + x * Mathf.Sin(a), y, r * Mathf.Sin(a) - x * Mathf.Cos(a)); }
        public void Shards(Vector3 p) { if (shards) { shards.transform.position = p + Vector3.up * .08f; shards.Emit(22); } }

        // ---------- ruch ----------
        void Update()
        {
            float t = Time.time, dt = Mathf.Min(Time.deltaTime, .05f); var eye = player.cam.transform.position; float oct = Mathf.Max(Mathf.Abs(eye.x), Mathf.Max(Mathf.Abs(eye.z), (Mathf.Abs(eye.x) + Mathf.Abs(eye.z)) * .7071f)); lobby.look.indoor = oct > 22.4f && eye.y < 3.95f && eye.x > -29;
            foreach (var m in movers) if (m.t && (m.p - eye).sqrMagnitude < m.near) m.f(t, dt);
            Fly(t, dt, eye); Weld(t); Arcs(t); Gamble(t); Carts(dt); Bats(t, eye); Drip(t, eye); Kicks(); Carry(dt);
            for (int i = 0; i < 24 && loose.Count > 0; i++) { turn = (turn + 1) % loose.Count; if (loose[turn]) loose[turn].Tick(eye); }
        }
        /// Drony lataja po petli nad placem, omijaja suwnice, przechylaja sie w zakretach
        void Fly(float t, float dt, Vector3 eye)
        {
            foreach (var kv in drones)
            {
                var d = kv.Value; if (!d.body) continue; int i = kv.Key; float a = t * (.17f + .03f * i) * (i == 1 ? -1 : 1) + d.phase, r = 12.6f + 3.2f * Mathf.Sin(a * 1.7f + i); var goal = new Vector3(Mathf.Cos(a) * r, 7.6f + i * 1.15f + .5f * Mathf.Sin(t * .8f + i * 2), Mathf.Sin(a) * r);
                if (i == 0) { float c = Mathf.Repeat(t / 34, 1); if (c > .8f) goal = Vector3.Lerp(goal, Ring(135, 17.6f, 1.2f, 4.9f), Mathf.Sin((c - .8f) / .2f * Mathf.PI)); }
                var want = Vector3.ClampMagnitude((goal - d.pos) * 1.4f, 4.2f); d.vel = Vector3.Lerp(d.vel, want, dt * 1.6f); d.pos += d.vel * dt; var f = d.vel; f.y = 0; var look = f.sqrMagnitude > .02f ? Quaternion.LookRotation(-f.normalized) : d.body.localRotation; var lean = Quaternion.AngleAxis(Mathf.Clamp(f.magnitude * 4, 0, 16), Vector3.Cross(Vector3.up, f.sqrMagnitude > .001f ? f.normalized : Vector3.forward));
                d.body.localPosition = d.pos; d.body.localRotation = Quaternion.Slerp(d.body.localRotation, lean * look, dt * 4); for (int k = 0; k < 4; k++) if (d.prop[k]) { float b = Mathf.PI / 4 + k * Mathf.PI / 2; d.prop[k].localPosition = d.pos + d.body.localRotation * new Vector3(.42f * Mathf.Cos(b), .07f, .42f * Mathf.Sin(b)); d.prop[k].localRotation = d.body.localRotation * Quaternion.Euler(0, t * 1900 * (k % 2 == 0 ? 1 : -1) + k * 40, 0); }
            }
        }
        /// Ramiona robotow: sklaniaja sie nad robote, spawaja, prostuja sie
        void Weld(float t)
        {
            float best = 0; foreach (var a in arms.Values)
            {
                if (!a.seg[0] || !a.seg[3]) continue; float c = Mathf.Repeat(t / 11 + a.phase, 1), work = Mathf.Clamp01(Mathf.Min((c - .18f) / .1f, (.82f - c) / .1f)); work = work * work * (3 - 2 * work); float jit = work * Mathf.Sin(t * 9 + a.phase) * 1.2f, yaw = Mathf.Lerp(-55, 6 + Mathf.Sin(t * .6f + a.phase) * 14, work);
                var root = a.seg[0]; var y = a.q[0] * Quaternion.Euler(0, yaw, 0); var j0 = root.localPosition + Vector3.up * .55f; var q1 = y * Quaternion.Euler(0, 0, Mathf.Lerp(24, -20, work)); var j1 = j0 + q1 * Vector3.up * 1.0f; var q2 = q1 * Quaternion.Euler(0, 0, Mathf.Lerp(-118, -74, work) + jit); var j2 = j1 + q2 * Vector3.up * .78f; var q3 = q2 * Quaternion.Euler(0, 0, Mathf.Lerp(-40, -50, work) - jit * 2);
                a.seg[1].localPosition = j0; a.seg[1].localRotation = q1; a.seg[2].localPosition = j1; a.seg[2].localRotation = q2; a.seg[3].localPosition = j2; a.seg[3].localRotation = q3; bool on = work > .95f && Mathf.PerlinNoise(t * 1.4f, a.phase) > .36f; if (on) { best = 1; if (a.sparks) { a.sparks.transform.position = root.parent.TransformPoint(j2 + q3 * Vector3.up * .5f); a.sparks.Emit(2); } }
            }
            lobby.look.Weld = Mathf.MoveTowards(lobby.look.Weld, best, Time.deltaTime * 14);
        }
        void Arcs(float t) { bool on = Mathf.PerlinNoise(t * .9f, 3.3f) > .52f; int k = on ? (int)(t * 17) % 5 : -1; foreach (var z in zaps) if (z.g.activeSelf != (z.k == k)) z.g.SetActive(z.k == k); lobby.look.Zap = k >= 0 && k < 3 ? 1 : 0; }

        // ---------- automaty ----------
        void Gamble(float t)
        {
            foreach (var s in slots.Values)
            {
                if (!s.reel[2]) continue; if (t > s.next) { Spin(s, t, false); s.next = t + UnityEngine.Random.Range(26, 80f); }
                float u = t - s.start; if (u > 4.2f) continue; if (s.lever) s.lever.localRotation = s.lq * Quaternion.Euler(u < .7f ? -62 * Mathf.Sin(Mathf.Clamp01(u / .7f) * Mathf.PI) : 0, 0, 0);
                for (int k = 0; k < 3; k++) { float T = 1.7f + k * .65f, c = Mathf.Clamp01((u - .25f) / T); c = 1 - (1 - c) * (1 - c) * (1 - c); s.reel[k].localRotation = s.q[k] * Quaternion.Euler(Mathf.Lerp(s.at[k], s.to[k], c), 0, 0); }
                if (s.mine && u > 3.6f) { s.mine = false; int a = Face(s.to[0]), b = Face(s.to[1]), d = Face(s.to[2]); if (a == b && b == d) { player.game.cash += 50; player.game.Note("Three of a kind! +$50", 3); for (int k = 0; k < 60; k++) shards.transform.position = s.box.position + Vector3.up * .9f; shards.Emit(60); } else player.game.Note(a == b || b == d || a == d ? "So close." : "The house thanks you.", 2); }
            }
        }
        static int Face(float a) { return Mathf.RoundToInt(Mathf.Repeat(a, 360) / 60) % 6; }
        void Spin(Slot s, float t, bool mine) { s.start = t; s.mine = mine; bool win = UnityEngine.Random.value < (mine ? .16f : .1f); int f = UnityEngine.Random.Range(0, 6); for (int k = 0; k < 3; k++) { s.at[k] = Mathf.Repeat(s.to[k], 360); int g = win ? f : UnityEngine.Random.Range(0, 6); s.to[k] = 360 * (4 + k * 2) + g * 60; } }

        // ---------- wozek na torach ----------
        void Carts(float dt)
        {
            foreach (var r in rails)
            {
                var pl = player.transform.position; var w = r.t.position; var q = pl - w; q.y = 0; float along = Vector3.Dot(q, r.dir), side = (q - r.dir * along).magnitude; if (side < .85f && Mathf.Abs(along) < 1.45f && pl.y < 1.2f) { float go = Vector3.Dot(player.Want, r.dir); if (go * along < 0) r.v = Mathf.MoveTowards(r.v, go * .9f, dt * 5); }
                r.v = Mathf.MoveTowards(r.v, 0, dt * .55f); if (Mathf.Abs(r.v) < 1e-3f) continue; r.s += r.v * dt; if (r.s < r.min || r.s > r.max) { r.s = Mathf.Clamp(r.s, r.min, r.max); r.v *= -.25f; } r.t.localPosition = r.p + r.dir * r.s;
            }
        }

        // ---------- nietoperze i krople ----------
        void Bats(float t, Vector3 eye)
        {
            if (bats.Count == 0) { if (t < batT) return; for (int i = 0; i < 6; i++) { var o = Props.Put("batfly", Vector3.zero, Quaternion.identity, Vector3.one * UnityEngine.Random.Range(.55f, .85f), transform, false); bats.Add(o.transform); } batT = t; }
            float u = (t - batT) / 9; if (u > 1) { foreach (var b in bats) Destroy(b.gameObject); bats.Clear(); batT = t + UnityEngine.Random.Range(35, 80f); return; }
            for (int i = 0; i < bats.Count; i++) { float a = u * 6.6f + i * .13f; Func<float, Vector3> P = x => { float c = Mathf.Clamp01(Mathf.Min(x, 1 - x) * 5); return Vector3.Lerp(new Vector3(-52 - i * 2, 11 + i, 4 - i), new Vector3(Mathf.Cos(x * 6.6f + 3 + i * .1f) * (11 + i), 13.6f + Mathf.Sin(x * 9 + i) * 1.2f, Mathf.Sin(x * 6.6f + 3 + i * .1f) * (11 + i)), c * c * (3 - 2 * c)); }; var p = P(u); var n = P(Mathf.Min(1, u + .01f)) - p; bats[i].position = p; if (n.sqrMagnitude > 1e-6f) bats[i].rotation = Quaternion.LookRotation(-n) * Quaternion.Euler(0, 0, Mathf.Sin(t * 24 + i * 2) * 40); }
        }
        void Drip(float t, Vector3 eye) { if (t < dripT || !drips) return; dripT = t + UnityEngine.Random.Range(.25f, .9f); var a = UnityEngine.Random.insideUnitCircle * 14; var e = new ParticleSystem.EmitParams(); e.position = new Vector3(Mathf.Clamp(eye.x + a.x, -30, 20), 15.5f, Mathf.Clamp(eye.z + a.y, -19, 19)); e.velocity = Vector3.down * .5f; e.startSize = .05f; e.startLifetime = 1.75f; e.startColor = new Color(.72f, .88f, 1, .75f); drips.Emit(e, 1); }

        // ---------- przedmioty ----------
        /// Gracz przechodzac roztraca drobiazgi
        void Kicks()
        {
            if (player.locked || player.fly) return; var p = player.transform.position; var v = player.Want; int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * .22f, p + Vector3.up * 1.45f, .40f, near, 1 << Loose.Small);
            for (int i = 0; i < n; i++) { var r = near[i].attachedRigidbody; if (!r) continue; var l = r.GetComponent<Loose>(); if (!l || !l.light || l.held || l.Gone) continue; var d = r.worldCenterOfMass - p; d.y = 0; if (d.sqrMagnitude < 1e-4f) d = player.transform.forward; l.Kick(d.normalized * Mathf.Max(1.1f, v.magnitude * .85f) + Vector3.up * .7f); }
        }
        void Carry(float dt)
        {
            if (!hand) return; var c = player.cam.transform; var want = c.position + c.forward * 1.15f + c.right * .22f - c.up * .26f; var d = want - hand.rb.worldCenterOfMass; if (d.magnitude > 2.4f || player.locked) { Drop(Vector3.zero); return; }
            hand.rb.linearVelocity = d * 13; hand.rb.angularVelocity *= .82f; if (Inp.Click && Cursor.lockState == CursorLockMode.Locked) Drop(c.forward * Mathf.Lerp(11, 4.5f, Mathf.Clamp01(hand.rb.mass / 14)) + Vector3.up * 1.2f);
        }
        void Drop(Vector3 v) { if (!hand) return; var h = hand; hand = null; h.Hold(false); h.rb.linearVelocity = v.sqrMagnitude > .1f ? v : Vector3.ClampMagnitude(h.rb.linearVelocity, 1.5f); if (v.sqrMagnitude > .1f) h.rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 5; }
        /// Podpowiedz na dole ekranu i co zrobi [E]
        public string Hint(out Action act)
        {
            act = null; if (hand) { act = () => Drop(Vector3.zero); return "[E] Put down   [LMB] Throw"; }
            if (lobby.screens.Near()) { act = lobby.screens.Dress; return "[E] Change your look"; }
            var c = player.cam.transform; RaycastHit h; if (Physics.SphereCast(c.position, .10f, c.forward, out h, 2.5f)) { var l = h.rigidbody ? h.rigidbody.GetComponent<Loose>() : null; if (l && !l.Gone && l.rb.mass < 21 && !player.HandsFull) { act = () => { hand = l; l.Hold(true); }; return "[E] Pick up " + l.nice; } }
            foreach (var s in slots.Values) if (s.box && (s.box.position + s.box.forward * -.7f + Vector3.up * .9f - player.transform.position - Vector3.up * .9f).sqrMagnitude < 1.1f && Vector3.Dot(c.forward, s.box.position + Vector3.up * 1.2f - c.position) > .2f && Time.time - s.start > 4.4f) { var x = s; act = () => { x.next = Time.time + 60; Spin(x, Time.time, true); }; return "[E] Spin"; }
            return null;
        }
        /// Powrot do lobby z jaskini: porzadek na polkach
        public void Tidy() { hand = null; foreach (var l in loose) if (l && (l.Moved || l.Gone)) { foreach (Transform t in l.transform) t.gameObject.SetActive(true); l.Home(); } }
        public int Disturbed(float d) { int n = 0; foreach (var l in loose) if (l && l.Moved) n++; return n; }
    }
}
