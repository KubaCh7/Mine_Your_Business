using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// Wydarzenia w jaskiniach. Kiedy i co, ustala HazardPlan.cs (u hosta), jak to wyglada, HazardShow.cs. W grze solo takze klawisze 1, 2, 3.
    /// Sa nieodwracalne: zawal, zerwany most, ciemnosc, zarodniki i woda zostaja do konca wyprawy. Droga do pociagu zawsze zostaje wolna.
    public partial class EventRunner : MonoBehaviour
    {
        public string[] names; public string banner = "", sub = ""; public float next, rise; public int done; public bool[] busy = new bool[3];
        /// Dla testu i innych systemow: gdzie wlasnie cos sie dzieje
        public Vector3 cloud, caveAt, caveDir; public Transform cart; public float cloudR;
        World w; Transform fx; float bannerEnd; readonly List<Vector4> clouds = new List<Vector4>();
        CaveType T { get { return w.cave.spec.type; } }
        Vector3 P { get { return w.game.player.transform.position; } }
        /// Orders of the host, the sounds and the choice of what comes next. The plays of the single events are in HazardShow.cs
        HazardNet net; HazardSound sound; HazardPicker picker; List<float> beats; int beat; float shift, born;
        HazardKind[] keys;

        public void Init(World world)
        {
            w = world; fx = new GameObject("Efekty").transform; fx.SetParent(w.transform, false); born = Time.time; rise = T == CaveType.FloodedShaft ? .0027f : 0; w.cave.FindHazards();
            keys = T == CaveType.RustyVein ? new[] { HazardKind.CeilingFall, HazardKind.Blackout, HazardKind.RunawayCart } : T == CaveType.FungalHollow ? new[] { HazardKind.Spores, HazardKind.Blackout, HazardKind.SuperBounce } : new[] { HazardKind.Surge, HazardKind.Blackout, HazardKind.CeilingFall };
            names = System.Array.ConvertAll(keys, k => k.ToString()); picker = new HazardPicker(w.cave, w.cave.seed);
            sound = new GameObject("Dzwieki eventow").AddComponent<HazardSound>(); sound.transform.SetParent(w.transform, false); sound.Init(w.game.player.cam.transform);
            if (w.game.Net) net = new HazardNet(w.cave.Checksum(), w.cave.hazards.Count, Play); Air();
        }
        void OnDestroy() { if (net != null) net.Dispose(); }
        /// Napis po tym, co zrobil sam gracz (otwarta brama, ukryta komora). Eventow nie podpisujemy: maja byc widoczne i slyszalne
        public void Say(string a, string b, float t) { banner = a; sub = b; bannerEnd = Time.time + t; }
        void Update()
        {
            if (Time.time > bannerEnd) banner = sub = ""; Choke(); if (rise > 0) w.waterTarget = Mathf.Min(w.waterTarget + rise * Time.deltaTime, Top); Conduct(); CaveIn();
        }
        /// Only the host (or the solo game) decides. next = no events before that time (tests hold them back with it)
        void Conduct()
        {
            float past; if (net != null) { var d = MineYourBusiness.Core.GameServices.Day; if (!net.Host || d == null || d.Phase != MineYourBusiness.Core.DayPhase.Expedition || d.SecondsLeft <= 0) return; if (shift <= 0) shift = d.SecondsLeft; past = shift - d.SecondsLeft; } else { shift = 900; past = Time.time - born; }
            if (beats == null) beats = HazardClock.Beats(w.cave.seed, shift, T); if (beat >= beats.Count || past < beats[beat] || Time.time < next) return;
            picker.parked = Parked(); double start = HazardNet.Now + Lead; float share = past / shift; var crew = Crew(); if (crew.Count > 0) Give(beat == 0 ? picker.Arrival(start) : picker.Next(share, shift - past, crew, w.track, start)); beat++;
        }
        /// Head start of an order, so that every machine has it before it begins
        const double Lead = .5;
        List<Vector3> Crew()
        {
            var l = new List<Vector3>(); if (net == null) { l.Add(P); return l; } foreach (var p in MineYourBusiness.Core.PlayerRegistry.All) if (p.IsAlive && p.Body) l.Add(p.Body.position); return l;
        }
        void Give(HazardOrder o) { Debug.Log("Cave events: " + o.kind + " at place " + o.site); if (net != null) net.Send(o); else Play(o); }
        /// Where on the rails the crew's own cart stands
        public int Parked() { int at = -1; if (!w.cart) return at; float near = 25; var p = w.cart.transform.position; for (int i = 0; i < w.track.Count; i++) { float d = (w.track[i] - p).sqrMagnitude; if (d < near) { near = d; at = i; } } return at; }
        /// For tests: that event now, at the best place near the player. Host or solo
        public void Force(HazardKind k) { picker.parked = Parked(); if (net == null || net.Host) Give(picker.Force(k, P, w.track, HazardNet.Now + (net == null ? 0 : Lead))); }
        /// Najwyzszy poziom wody: hale da sie jeszcze przejsc w brod albo przeplynac
        float Top { get { return Mathf.Min(w.cave.waterline + 2.3f, w.cave.station.pos.y - 1.2f); } }
        /// Klawisze 1, 2, 3 w grze solo i test automatyczny
        public void Fire(int i) { if (i >= 0 && i < keys.Length && !busy[i]) Force(keys[i]); }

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

        // ---------- zarodniki ----------
        float choke, lungs;
        void Choke()
        {
            bool inside = false; foreach (var c in clouds) if (c.w > .5f && (P - new Vector3(c.x, c.y, c.z)).magnitude < c.w)
            {
                w.game.haze = Mathf.MoveTowards(w.game.haze, 1, Time.deltaTime * .8f); inside = true; lungs += Time.deltaTime;
                // too long in it: the legs give way, and the fall carries the body towards the edge of the cloud
                if (lungs > 5) { lungs = 0; var off = P - new Vector3(c.x, c.y, c.z); off.y = 0; w.game.Hit((off.sqrMagnitude < .1f ? Vector3.forward : off.normalized) * 5 + Vector3.up * 2, 6, false, ""); }
                if (!w.game.Net) { w.game.player.Hurt(Time.deltaTime * 4.5f, Vector3.zero); return; }
                // in the network game health is whole points and belongs to the body; this never kills
                choke += Time.deltaTime * 4.5f; if (choke >= 4) { choke -= 4; if (w.game.Alive) w.game.player.Wound(4); } return;
            }
            if (!inside) lungs = Mathf.Max(0, lungs - Time.deltaTime * .5f);
        }
    }
    /// Efekt podaza za graczem; z ground trzyma sie podlogi
    public class Follow : MonoBehaviour { public Transform t; public float up = 2; public World ground; void LateUpdate() { if (!t) return; Vector3 g, p = t.position; if (ground && ground.cave.Ground(p + Vector3.up, out g)) p = g; transform.position = Vector3.Lerp(transform.position, p + Vector3.up * up, (transform.position - p).sqrMagnitude > 900 ? 1 : Time.deltaTime * 4); } }
}
