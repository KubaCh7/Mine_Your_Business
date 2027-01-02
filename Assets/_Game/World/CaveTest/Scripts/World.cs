using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// Buduje jaskinie w scenie. Podzial na pliki: World (skala, stacja, woda), Decor (scenki i wystroj komor),
    /// Machines (zadania i hale), Dynamite (ukryte komory i wybuchy).
    public partial class World : MonoBehaviour
    {
        public Cave cave; public Game game; public Look look = new Look(); public EventRunner events; public Vector3 spawn; public float spawnYaw; public int props;
        public List<Vector3> bouncers = new List<Vector3>(), spores = new List<Vector3>(), track = new List<Vector3>();
        /// Gdzie stoja scenki: srodek, a w kierunku - w strone komory
        public readonly List<KeyValuePair<string, Vector3[]>> stages = new List<KeyValuePair<string, Vector3[]>>(); public float water = -999, waterTarget, bounceV = 14.5f; public int bounces; public bool dark;
        Transform deco, shell; Vector3 warmSpot; readonly Dictionary<int, GameObject> pieces = new Dictionary<int, GameObject>(); Material skin;
        Mesh waterMesh; Vector3[] wv; Transform waterT; float nextDrip, nextDust; ParticleSystem drips;
        CaveType T { get { return cave.spec.type; } }

        public static World Create(Game g, Cave c)
        {
            Props.Load(); Models(); CavePlan plan = c.ready ? c.things : CavePlan.Of(c, SizeOf); Look.Dirt(plan != null ? 0 : 1); Dye(c.spec); CaveModels.Dye(c.spec); var o = new GameObject("Cave " + c.spec.type + " #" + c.seed); var w = o.AddComponent<World>(); w.game = g; w.cave = c; w.plan = plan; w.look.dim = .55f; w.look.Apply(c.spec); Look.Water(-999); Props.stone = Props.Rock(c.spec, true); w.skin = Props.Rock(c.spec, false);
            w.shell = new GameObject("Skala").transform; w.shell.SetParent(o.transform, false); w.deco = new GameObject("Dekoracje").transform; w.deco.SetParent(o.transform, false); for (int i = 0; i < c.chunks.Length; i++) w.Piece(i); if (plan != null) w.Crust();
            CaveRig.Open(o.transform, c.seed);
            if (plan != null) w.Planned(); else { w.WaterLevel(); w.Station(); w.Landmark(); w.Hurdles(); w.Machines(); w.Furnish(); w.Hideouts(); w.Extras(); w.Pebbles(); w.wires.Flush(w.deco); w.Junk(); }
            w.events = o.AddComponent<EventRunner>(); w.events.Init(w); w.look.Tick(w.spawn, true); return w;
        }
        /// Krysztaly dostaja kolory tej jaskini
        static void Dye(CaveSpec s) { foreach (var f in new[] { "cra", "crb" }) { var c = f == "cra" ? s.crysA : s.crysB; Props.Dye(f + "1", Color.Lerp(c, Color.black, .45f), .5f); Props.Dye(f + "2", c, .9f); Props.Dye(f + "3", Color.Lerp(c, Color.white, .45f), 1.5f); } }
        /// Tworzy albo podmienia kawalek skaly (po wybuchu podmieniamy tylko kilka)
        void Piece(int i)
        {
            GameObject g; pieces.TryGetValue(i, out g); var c = cave.chunks[i]; if (c == null || c.t.Count == 0) { if (g) g.SetActive(false); return; }
            if (!g) { g = new GameObject("Kawalek " + i); g.transform.SetParent(shell, false); g.AddComponent<MeshFilter>(); g.AddComponent<MeshRenderer>().sharedMaterial = skin; g.AddComponent<MeshCollider>(); pieces[i] = g; }
            g.SetActive(true); var old = g.GetComponent<MeshFilter>().sharedMesh; var m = Ready(i) ?? Rock(c); g.GetComponent<MeshFilter>().sharedMesh = m; g.GetComponent<MeshCollider>().sharedMesh = Firm(c) ? m : null; Mend(g.GetComponent<MeshFilter>()); if (old) Destroy(old);
        }
        static Mesh Rock(ChunkMesh c) { var m = Props.Build("skala", c.v, c.n, null, c.t.ToArray()); m.SetUVs(0, c.uv); m.SetColors(c.look); return m; }
        /// A piece that Bake has prepared. It is given out once: after a blast the piece is made anew
        Mesh Ready(int i) { var m = cave.rock != null ? cave.rock[i] : null; if (m) cave.rock[i] = null; return m ? m : null; }

        // ---------- what can be worked out before the cave is built, so that the loading screen does not stand still ----------
        /// The rock, where everything goes and the broken surface of the walls: plain numbers, worked out beside the game while the train still waits. Call it on the main thread
        public static Task<Cave> Ahead(CaveType t, int seed)
        {
            // the sizes are read here: models belong to Unity, and Unity's things may be touched on the main thread only
            var sizes = new Dictionary<string, ModelSize>(); foreach (var n in CaveModels.Names) sizes[n] = SizeOf(n);
            return Task.Run(() => { var c = Cave.Make(t, seed); c.things = CavePlan.Of(c, n => { ModelSize z; if (!sizes.TryGetValue(n, out z)) Debug.LogError("CaveTest: brak modelu jaskini " + n); return z; }); if (c.things != null) c.crust = c.Crust(c.things.Bare); c.ready = true; return c; });
        }
        struct Cook : IJobParallelFor { public NativeArray<EntityId> all; public void Execute(int i) { Physics.BakeMesh(all[i], false); } }
        /// The meshes of the rock a few at a time, and what physics needs of them on the other cores
        public static IEnumerator Bake(Cave c)
        {
            var w = System.Diagnostics.Stopwatch.StartNew(); c.rock = new Mesh[c.chunks.Length]; var firm = new List<EntityId>();
            for (int i = 0; i < c.chunks.Length; i++)
            {
                var k = c.chunks[i]; if (k == null || k.t.Count == 0) continue; c.rock[i] = Rock(k); if (Firm(k)) firm.Add(c.rock[i].GetEntityId()); if (w.ElapsedMilliseconds > 8) { yield return null; w.Restart(); }
            }
            var job = new Cook { all = new NativeArray<EntityId>(firm.ToArray(), Allocator.Persistent) }; var run = job.Schedule(firm.Count, 1); JobHandle.ScheduleBatchedJobs();
            try { while (!run.IsCompleted) yield return null; } finally { run.Complete(); job.all.Dispose(); }
        }
        /// Physics refuses a mesh whose triangles are all crumbs and reports an error. A piece of rock that small (3 mm across) needs no collision
        static bool Firm(ChunkMesh c)
        {
            float most = 0; for (int i = 0; i + 2 < c.t.Count; i += 3) { var a = c.v[c.t[i]]; most = Mathf.Max(most, Vector3.Cross(c.v[c.t[i + 1]] - a, c.v[c.t[i + 2]] - a).sqrMagnitude); if (most > 4e-10f) return true; }
            Debug.Log("CaveTest: rock piece " + c.id + " is a crumb, " + c.t.Count / 3 + " triangles, no collision"); return false;
        }
        /// The broken surface of the walls: only for the eye, without collisions (see CaveCrust). It throws no shadow, the rock behind it does
        void Crust()
        {
            var all = cave.crust ?? cave.Crust(plan.Bare); cave.crust = null; for (int i = 0; i < all.Length; i++)
            {
                var c = all[i]; GameObject on; if (c == null || c.t.Count == 0 || !pieces.TryGetValue(i, out on)) continue; var g = new GameObject("Crust"); g.transform.SetParent(on.transform, false); var m = Props.Build("crust", c.v, c.n, null, c.t.ToArray()); m.SetUVs(0, c.uv); m.SetColors(c.look);
                g.AddComponent<MeshFilter>().sharedMesh = m; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = skin; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; merged.Add(m);
            }
        }
        void OnDestroy() { foreach (var x in merged) if (x) Destroy(x); Look.Dirt(0); Look.Weak(null, Vector3.zero); foreach (var g in pieces.Values) if (g) { var m = g.GetComponent<MeshFilter>(); if (m && m.sharedMesh) Destroy(m.sharedMesh); } if (cave != null && cave.rock != null) foreach (var m in cave.rock) if (m) Destroy(m); }

        // ---------- pomocnicze ----------
        public static Color Hex(string h) { return new Color(System.Convert.ToInt32(h.Substring(0, 2), 16) / 255f, System.Convert.ToInt32(h.Substring(2, 2), 16) / 255f, System.Convert.ToInt32(h.Substring(4, 2), 16) / 255f); }
        float Rf(float a, float b) { return cave.Rf(a, b); }
        bool P(float p) { return cave.Rf(0, 1) < p; }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v.normalized; }
        static Vector3 Dir(float a) { return new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); }
        static float Yaw(Vector3 d) { return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }
        public GameObject Put(string n, Vector3 p, float yaw, float s = 1, float tilt = 0) { return Put(n, p, Quaternion.Euler(Rf(-tilt, tilt), yaw, Rf(-tilt, tilt)), Vector3.one * s); }
        GameObject Put(string n, Vector3 p, Quaternion q, Vector3 s) { props++; return Props.Put(n, p, q, s, deco); }

        // ---------- stacja ----------
        public const float Buffer = 6.4f; public Vector3 TrainStop; public Vector3 Platform { get { return warmSpot; } }
        /// Tor wychodzi z tunelu w scianie, przy nim drewniany peron ze schodkami, na koncu odboj
        void Station()
        {
            var c = cave; var root = deco; Vector3 F = c.railF, D = c.railD, U = Vector3.up, P = c.railP + U * .36f, g; TrainStop = P + F * (c.railB - Buffer); var along = Quaternion.LookRotation(Vector3.Cross(F, U), U);
            look.Tunnel(P - F * (c.railA + .3f), -F, 0, false);
            for (float x = -c.railA - 1; x < c.railB - .5f; x += 4) Put("tor4", P + F * Mathf.Min(x, c.railB - 4), along, Vector3.one); Props.Solid(Put("portal", P - F * (c.railA + .3f), along, Vector3.one), false); Props.Box(Put("odboj", P + F * (c.railB - .75f), along, Vector3.one));
            for (int k = 0; k < 9; k++) Lobby.Tube(root, P - F * (c.railA + .9f + 8 * k), -F, k, look); Put("zaslepka", P - F * (c.railA + 72.8f), along, Vector3.one); var end = new GameObject("Koniec tunelu").AddComponent<BoxCollider>(); end.transform.SetParent(root, false); end.transform.position = P - F * (c.railA + 73) + U * 2; end.transform.rotation = along; end.size = new Vector3(1, 8, 8);
            // peron: prawa strona modelu to -z
            bool right = Vector3.Dot(Vector3.Cross(U, F), D) > 0; var q = right ? along : along * Quaternion.Euler(0, 180, 0); float a = -c.railA + 1.2f, b = c.railB - 1.4f; int n = Mathf.Max(2, Mathf.CeilToInt((b - a) / 4)); for (int i = 0; i < n; i++) Props.Solid(Put("peronj", P + F * (a + (b - a) * (i + .5f) / n), q, new Vector3((b - a) / n / 4, 1, 1)), false);
            var top = P + D * 3 + U * .95f; spawn = top + F * 1.5f + U * .15f; spawnYaw = Yaw(D); warmSpot = P + D * 3; for (int i = -1; i <= 1; i += 2) { var at = P + D * 4.05f + F * (i < 0 ? a + .4f : b - .4f) + U * .93f; Props.Box(Put("lantern", at, Rf(0, 360), 1.5f)); Shine(at + U * .75f, "lantern", 1.5f, null); }
            Shine(top + U * 2.4f, "warm", .9f, null); Props.Box(Put("bench", top + F * (b - 2.6f) + D * .3f, Yaw(-D))); Put("trash", top + F * (a + 1.3f) + D * .5f, Rf(0, 360));
            if (c.Ground(P + D * 6.6f + F * 4.2f + U * 1.5f, out g)) Put("sign_station", g, Yaw(D) + 14); if (c.Ground(P + D * 6.8f - F * 4.4f + U * 1.5f, out g)) Put(T == CaveType.RustyVein ? "sign_cave" : T == CaveType.FungalHollow ? "sign_fung" : "sign_flood", g, Yaw(D) - 20); for (float x = a; x <= b; x += 3) taken.Add(new Vector4((P + D * 2.6f + F * x).x, (P + D * 2.6f + F * x).z, 4.4f, P.y));
        }
        /// Drobne kamyki na podlodze, scalone w jedna siatke na komore
        void Pebbles()
        {
            foreach (var r in cave.rooms) { var b = new Rubble(); int n = Mathf.Min(520, (int)(r.rx * r.rz * 1.5f)); Vector3 p; for (int i = 0; i < n; i++) if (cave.Spot(r, 0, 1.05f, out p)) b.Add(p, .02f + Mathf.Pow(Rf(0, 1), 3) * (r == cave.landmark ? .26f : .17f), cave.rnd); b.Flush(deco); }
            var c = new Rubble(); foreach (var t in cave.tunnels) { if (t.way == Way.Bridge) continue; for (int i = 1; i < t.pts.Count - 1; i++) for (int k = 0; k < 7; k++) { Vector3 p; if (cave.Ground(t.pts[i] + new Vector3(Rf(-1, 1), 0, Rf(-1, 1)) * t.width * .55f + Vector3.up * 1.6f, out p)) c.Add(p, .02f + Mathf.Pow(Rf(0, 1), 3) * .15f, cave.rnd); } if (c.v.Count > 9000) { c.Flush(deco); c = new Rubble(); } }
            c.Flush(deco);
        }
        /// Obly kamyk z dwoch pierscieni, z gladkimi normalnymi
        class Rubble
        {
            public List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); readonly List<Vector2> uv = new List<Vector2>(); readonly List<int> t = new List<int>();
            public void Add(Vector3 p, float s, System.Random r)
            {
                int o = v.Count, k = s > .07f ? 6 : 4; float a = (float)r.NextDouble() * 6.28f, h = s * (.55f + .5f * (float)r.NextDouble());
                for (int i = 0; i < k; i++) { float x = a + i * 6.283f / k, q = s * (.75f + .5f * (float)r.NextDouble()); var d = Dir(x); v.Add(p + d * q - Vector3.up * s * .2f); n.Add((d + Vector3.up * .2f).normalized); uv.Add(new Vector2(.45f, 0)); v.Add(p + d * q * .62f + Vector3.up * h * .72f); n.Add((d + Vector3.up * 1.1f).normalized); uv.Add(new Vector2(.95f, 0)); }
                v.Add(p + Vector3.up * h); n.Add(Vector3.up); uv.Add(new Vector2(1, 0));
                for (int i = 0; i < k; i++) { int a0 = o + i * 2, b0 = o + (i + 1) % k * 2; t.Add(a0); t.Add(a0 + 1); t.Add(b0); t.Add(a0 + 1); t.Add(b0 + 1); t.Add(b0); t.Add(a0 + 1); t.Add(o + 2 * k); t.Add(b0 + 1); }
            }
            public void Flush(Transform root) { if (v.Count == 0) return; var g = new GameObject("Kamyki") { layer = 28 }; g.transform.SetParent(root, false); g.AddComponent<MeshFilter>().sharedMesh = Props.Build("kamyki", v, n, uv, t.ToArray()); var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = Props.stone; r.shadowCastingMode = ShadowCastingMode.Off; }
        }

        // ---------- woda ----------
        const int WN = 48; const float WS = 3.2f;
        void WaterMesh()
        {
            var g = new GameObject("Woda"); waterT = g.transform; waterT.SetParent(transform, false); var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>(); var t = new List<int>(); float h = WN * WS * .5f;
            for (int j = 0; j <= WN; j++) for (int i = 0; i <= WN; i++) { v.Add(new Vector3(i * WS - h, 0, j * WS - h)); n.Add(Vector3.up); u.Add(Vector2.zero); if (i == WN || j == WN) continue; int a = i + j * (WN + 1); t.Add(a); t.Add(a + WN + 1); t.Add(a + WN + 2); t.Add(a); t.Add(a + WN + 2); t.Add(a + 1); }
            g.AddComponent<MeshFilter>().sharedMesh = Props.Build("woda", v, n, u, t.ToArray()); var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = Props.New("Water", Props.water); r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---------- co klatke ----------
        public void Power(bool on) { dark = !on; look.Power(on, T == CaveType.FungalHollow); look.Tick(game.player.cam.transform.position, true); }
        void Update()
        {
            var pl = game.player; var p = pl.transform.position; look.Tick(pl.cam.transform.position); Look.Weak(cave.secrets, p); Look.Water(water); foreach (var s in cave.secrets) if (!s.seen && (s.wall - p).sqrMagnitude < 60) s.seen = true;
            for (int i = 0; i < bouncers.Count; i++) { var d = p - bouncers[i]; if (d.y > .3f && d.y < 1.8f && d.x * d.x + d.z * d.z < 3.6f && pl.Grounded) { pl.Bounce(jumps[i] * bounceV / 14.5f); bounces++; } }
            // plomienie tancza
            for (int i = 0; i < flames.Count; i++) { var f = flames[i]; if (!f || (f.position - p).sqrMagnitude > 2500) continue; float k = Mathf.PerlinNoise(Time.time * 6, i * 7.3f), z = f.localScale.x; f.localScale = new Vector3(z, z * (.78f + .5f * k), z); f.localRotation = Quaternion.Euler((k - .5f) * 16, Time.time * 40 + i * 50, (Mathf.PerlinNoise(i * 3.1f, Time.time * 5) - .5f) * 16); }
            Falling(pl, p); Tinker();
            if (waterT) { water = Mathf.MoveTowards(water, waterTarget, Time.deltaTime * 1.1f); waterT.position = new Vector3(Mathf.Round(p.x / WS) * WS, water, Mathf.Round(p.z / WS) * WS); }
            if (Time.time > nextDrip) { nextDrip = Time.time + Random.Range(.25f, T == CaveType.FloodedShaft ? .7f : 2.2f); Drip(p + new Vector3(Random.Range(-9f, 9f), 1.6f, Random.Range(-9f, 9f))); }
            // ze slabej sciany co chwile sypie sie pyl, zeby bylo widac, gdzie podlozyc dynamit
            if (Time.time > nextDust && drips) { nextDust = Time.time + Random.Range(1.2f, 4); foreach (var s in cave.secrets) if (!s.open && (s.wall - p).sqrMagnitude < 500) Dust(s.wall - s.dir * .35f + Vector3.up * Random.Range(1.4f, 2.6f) + new Vector3(-s.dir.z, 0, s.dir.x) * Random.Range(-1.2f, 1.2f), Random.Range(8, 22)); }
        }
        Vector3 safe; float safeT, wetT;
        /// Kto spadnie w otchlan, tego ekipa wyciaga na ostatnia bezpieczna wyspe
        /// In the network game a fall into a chasm kills (Kuba, 31.12). The pull back up is left for the solo test game, for a body that slipped out under the cave and for god mode in the team menu
        void Falling(Player pl, Vector3 p)
        {
            if (!game.Alive) return; if (pl.Grounded && Time.time > safeT) { safeT = Time.time + .5f; if (cave.RoomAt(p) != null && p.y > water - .6f) safe = p; bool brink = false; foreach (var s in swings) if (Flat2(p, s.a) < 3 || Flat2(p, s.b) < 3) brink = true; foreach (var s in brinks) if (Flat2(p, s) < 2.4f) brink = true; if (brink && p.y > water - .6f) safe = p; } if (pl.locked || pl.fly) return; wetT = pl.swimming ? wetT + Time.deltaTime : 0; bool lost = p.y < cave.Lowest - 6; foreach (var q in pits) if ((p.y < q.y - 9 || pl.swimming && wetT > 3 && p.y < q.y - 1) && Flat2(p, new Vector3(q.x, 0, q.z)) < q.w) lost = true; if (plan == null && pl.swimming && wetT < 20 && !lost) return; foreach (var z in cave.zones) if ((!z.exit && p.y < z.floor + 7 || pl.swimming && !z.exit) && z.Q(p.x, p.z) < 1.15f) lost = true;
            if (plan != null && game.Net) { if (MineYourBusiness.Core.TeamPerks.Mine(MineYourBusiness.Core.TeamPerk.Fly)) return; if (Deadly(p, pl.Grounded)) { if (MineYourBusiness.Core.TeamPerks.Mine(MineYourBusiness.Core.TeamPerk.God)) Rescue(pl); else Kill(pl); } else if (p.y < cave.Lowest - 6) Rescue(pl); return; }
            // new caves: water is there to swim in, only a fall into the dry depth of a chasm costs something
            if (plan != null) lost = pl.swimming ? p.y < cave.Lowest - 6 || Fallen(p) : Abyss(p);
            if (lost) Rescue(pl);
        }
        /// The dry depth of a chasm, or under the cave: also for a body that tumbles
        public bool Abyss(Vector3 p) { if (p.y < cave.Lowest - 6 || Fallen(p)) return true; if (p.y > water) foreach (var z in cave.zones) if (!z.exit && p.y < z.floor + 7 && z.Q(p.x, p.z) < 1.15f) return true; return false; }
        /// The bottom of a chasm, or a hole under sinking caps
        public bool Deadly(Vector3 p, bool stands) { return Fallen(p) || p.y > water && cave.Deep(p, stands); }
        float killT;
        /// The host does the killing. Until its answer is here it is only asked again after a while
        void Kill(Player pl) { if (Time.time < killT) return; killT = Time.time + 1; pl.Kill(); game.Note("You fell into the abyss.", 4); }
        public void Rescue(Player pl)
        {
            if (safe == Vector3.zero) safe = spawn; float h = pl.health; pl.Teleport(safe + Vector3.up * .3f, spawnYaw); pl.health = Mathf.Max(10, h - 30); pl.Wound(Game.Bruise); game.Note(game.Net ? "You slipped out of the cave. The crew pulled you back in." : "You fell into the abyss. The crew pulled you back up.", 4);
        }
        void Dust(Vector3 c, int n) { var e = new ParticleSystem.EmitParams(); for (int i = 0; i < n; i++) { e.position = c + Random.insideUnitSphere * .16f; e.velocity = Vector3.down * Random.Range(.05f, .9f) + Random.insideUnitSphere * .12f; e.startSize = Random.Range(.018f, .06f); e.startLifetime = 1.5f; e.startColor = new Color(.78f, .68f, .54f, .75f); drips.Emit(e, 1); } }
        /// Ze stropu kapie woda albo sypie sie piach
        void Drip(Vector3 p)
        {
            Vector3 c; if (!events || !cave.Ceiling(p, out c)) return; if (!drips) { drips = events.Fx("Krople", Vector3.zero, Color.white, 0, 1.6f, .05f, 0, 1.1f, Vector3.one, true); var m = drips.main; m.maxParticles = 200; }
            bool wet = T != CaveType.RustyVein; var e = new ParticleSystem.EmitParams(); for (int i = 0, n = wet ? 1 : Random.Range(5, 14); i < n; i++) { e.position = c + Vector3.down * .1f + Random.insideUnitSphere * (wet ? .02f : .12f); e.velocity = Vector3.down * Random.Range(.1f, .8f); e.startSize = wet ? .05f : Random.Range(.02f, .06f); e.startLifetime = 1.6f; e.startColor = wet ? new Color(.75f, .9f, 1, .8f) : new Color(.75f, .62f, .46f, .7f); drips.Emit(e, 1); }
        }
    }
    /// Boje i tratwy na wodzie
    public class Floater : MonoBehaviour { public World w; float o, floor; void Start() { o = Random.value * 9; floor = transform.position.y - 6; } void Update() { var p = transform.position; p.y = Mathf.Max(floor, w.water - .12f + Mathf.Sin(Time.time * 1.3f + o) * .07f); transform.position = p; transform.rotation = Quaternion.Euler(Mathf.Sin(Time.time * .9f + o) * 4, o * 40 + Time.time * 2, Mathf.Sin(Time.time * 1.1f + o) * 4); } }
}
