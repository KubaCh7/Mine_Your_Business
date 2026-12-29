using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Dynamit i ukryte komory. W grze sieciowej wystarczy wyslac graczom punkt wybuchu: dziura wyjdzie u wszystkich taka sama.
    public partial class World
    {
        static readonly HashSet<string> Tough = new HashSet<string> { "wagon", "platf", "headframe", "motherm", "dam", "genset", "fusebox", "pump", "fan", "exitlift", "chest0", "chest1", "gduck", "dynabox", "Kable", "Kamyki", "sign_station" };
        readonly List<Dynamite> armed = new List<Dynamite>();
        const float Power_ = 3.6f;

        // ---------- co jest za sciana ----------
        void Hideouts()
        {
            foreach (var s in cave.secrets)
            {
                var r = s.room; Vector3 c, g, at; if (!cave.Ground(r.pos + Vector3.up * 1.7f, out c)) c = r.pos; float yaw = Yaw(s.dir); int first = look.lamps.Count; GameObject o;
                var side = new Vector3(-s.dir.z, 0, s.dir.x); if (cave.Ground(s.wall - s.dir * .8f + Vector3.up * 1.4f, out g)) { Put("rubble1", g + side * .5f, Rf(0, 360), .55f, 8); if (s.sign && cave.Ground(s.wall - s.dir * 1.1f + side * (P(.5f) ? 2.1f : -2.1f) + Vector3.up * 1.4f, out g) && cave.PathDist(g) > .2f) Put("sign_hollow", g, yaw + Rf(-15, 15)); }
                Foot(r); Ceil(r, Rust ? "web" : Fung ? "roots" : "spikes"); var back = c + s.dir * r.rx * .35f; string n;
                if (s.loot < 26) { n = "Stash"; o = Drop("chest0", back, yaw, 1, -99, false); if (o) Chest(o, r, cave.Ri(12, 45) * 10); Drop("crate", back + side * 1.7f, yaw + 20, 1, -99); Drop("lantern", back - side * 1.2f, 0, 1.2f, -99); }
                else if (s.loot < 40) { n = "Golden duck"; o = Drop("gduck", back, yaw, 1, -99, false); Shine(back - s.dir * 1.3f + Vector3.up * 2.2f, "warm", .8f, null); for (int i = 0; i < 5; i++) { var q = back + Dir(i * 1.256f) * 1.7f; if (cave.Ground(q + Vector3.up, out g)) Shine(g + Vector3.up * .5f, "candle", .7f, null); } if (o) { Use u = null; var d = o; u = Add(back - s.dir, "star", r, () => "[E] Take the golden duck", () => { u.gone = true; game.Note("The golden duck! +$" + game.Earn(500), 4); Destroy(d); }); } }
                else if (s.loot < 62) { n = "Gary"; Drop("skeleton", back + s.dir * .4f, yaw, 1, -99, false); Drop("bones", back - side * 1.5f, 40, 1, -99); Drop("lantern", back + side * 1.1f, 0, 1.2f, -99); Use u = null; u = Add(back - s.dir * .4f, "tnt", r, () => "[E] Search the miner", () => { u.gone = true; game.sticks += 2; game.Note("+2 dynamite and a note: \"I owe you $5\"", 4); }); }
                else if (s.loot < 76) { n = "Powder room"; for (int i = 0; i < 2; i++) { o = Drop("dynabox", back + side * (i * 1.6f - .8f), yaw + Rf(-20, 20), 1, -99, false); if (!o) continue; Use u = null; var box = o; u = Add(o.transform.position - s.dir * .8f, "tnt", r, () => "[E] Take 2 dynamite", () => { u.gone = true; game.sticks += 2; game.Note("+2 dynamite", 2.5f); Destroy(box); }); } Drop("barrel", back + side * 2.3f, 0, 1, -99); Shine(c + Vector3.up * 2.4f, "red", .8f, null).power = false; }
                else if (s.loot < 88) { n = "Glow pocket"; for (int i = 0; i < 9; i++) if (cave.Spot(r, .2f, .95f, out at)) Drop(i % 3 == 0 ? "moss" : "mclus", at, Rf(0, 360), Rf(.5f, 1.3f), -99); var l = Shine(c + Vector3.up * 1.5f, "glow", 2.4f, null); l.l.color = new Color(.45f, 1, .8f); Drop("bones", back, 0, 1, -99); }
                else { n = "Nothing"; Drop("sign_empty", back, yaw, 1, -99, false); if (cave.Ground(back - s.dir * .9f + side * .8f + Vector3.up, out g)) { Drop("candles", g, yaw, .8f, -99, false); } Drop("bones", back + side * 1.4f, 90, 1, -99); }
                r.name = n; for (int i = first; i < look.lamps.Count; i++) { look.lamps[i].alive = false; hidden.Add(new KeyValuePair<Secret, Lamp>(s, look.lamps[i])); }
            }
        }
        readonly List<KeyValuePair<Secret, Lamp>> hidden = new List<KeyValuePair<Secret, Lamp>>();

        // ---------- podkladanie ----------
        public void Plant()
        {
            var pl = game.player; if (game.sticks <= 0) { game.Note("No dynamite left. Look for a BOOM crate", 3); return; } if ((pl.transform.position - warmSpot).magnitude < 13) { game.Note("Not next to the train!", 2.5f); return; }
            var cam = pl.cam.transform; RaycastHit h; Vector3 p, g; var q = Quaternion.Euler(0, Random.Range(0, 360), 0); if (Physics.Raycast(cam.position, cam.forward, out h, 3.4f)) p = h.point + h.normal * .14f; else p = cam.position + cam.forward * 1.3f; if (cave.Ground(p + Vector3.up * .25f, out g) && p.y - g.y < 1.5f) p = g;
            game.sticks--; Arm(p, q);
        }
        public Dynamite Arm(Vector3 p, Quaternion q) { var o = Props.Put("dyna", p, q, Vector3.one, transform); var d = o.AddComponent<Dynamite>(); d.w = this; armed.Add(d); return d; }

        // ---------- wybuch ----------
        public void Explode(Vector3 p, float r = Power_)
        {
            Vector3 g, h; float floor = cave.Ground(p + Vector3.up * .5f, out g) ? g.y : p.y - 1; var c = new Vector3(p.x, Mathf.Max(p.y, floor) + .9f, p.z); foreach (int i in cave.Blast(c, r, floor)) Piece(i); Physics.SyncTransforms();
            // co stalo za blisko, wylatuje w powietrze
            for (int i = bits.Count - 1; i >= 0; i--) { var b = bits[i]; if (!b.l || !Brittle.Contains(b.l.name) || (b.l.rb.worldCenterOfMass - c).magnitude > r * .95f) continue; if (hand == b.l) hand = null; Smash(b.l.gameObject, c, 11, 4); bits.RemoveAt(i); } var gone = new List<Transform>(); foreach (Transform t in deco) if (!Tough.Contains(t.name) && !t.GetComponent<Loose>() && t.name != "rail" && (t.position - c).magnitude < r + .9f) gone.Add(t); int fly = 0, broke = 0; gone.Sort((a, b) => (a.position - c).sqrMagnitude.CompareTo((b.position - c).sqrMagnitude));
            foreach (var t in gone) { if (t.name == "gaspair" && r >= Power_) StartCoroutine(Again(t.position, .25f)); if (broke < 9 && (Brittle.Contains(t.name) || Props.rocky.Contains(t.name))) { broke++; Smash(t.gameObject, c, 12, Brittle.Contains(t.name) ? 4 : 2); continue; } foreach (var k in t.GetComponents<Collider>()) Destroy(k); if (fly++ > 26) { Destroy(t.gameObject); continue; } t.SetParent(transform, true); Fling.Add(t.gameObject, this, c, 9); }
            Blow(c, r);
            foreach (var l in look.lamps) if ((l.p - c).magnitude < r + .4f) { if (l.l) Destroy(l.l.gameObject); l.alive = false; }
            for (int i = 0; i < 16; i++) { var o = Props.Put("boulder" + Random.Range(0, 4), c + Random.insideUnitSphere * r * .5f, Random.rotation, Vector3.one * Random.Range(.12f, .42f), transform); Fling.Add(o, this, c, 13); if (i < 5) events.Tail(o.transform); } events.Ring(new Vector3(c.x, floor + .5f, c.z), r); StartCoroutine(After(c, r + 4, 2.6f));
            foreach (var d in armed) if (d && (d.transform.position - c).magnitude < 7) d.left = Mathf.Min(d.left, Random.Range(.08f, .25f));
            Shake(c);
            // widowisko
            var f = new GameObject("Blysk"); f.transform.SetParent(transform, false); f.transform.position = c + Vector3.up * .6f; var li = f.AddComponent<Light>(); li.type = LightType.Point; li.color = new Color(1, .72f, .38f); li.range = 46; li.intensity = 900; f.AddComponent<Flash>(); events.Boom(c, r);
            var pl = game.player; float dist = (pl.transform.position + Vector3.up - c).magnitude; pl.shake = Mathf.Max(pl.shake, Mathf.Clamp01(1.4f - dist / 45)); bool wall = cave.March(c, (pl.transform.position + Vector3.up - c).normalized, Mathf.Max(.1f, dist - .4f), out h); if (dist < 9.5f) game.Hit((pl.transform.position + Vector3.up - c).normalized * (13 - dist) + Vector3.up * 3, Mathf.RoundToInt(Mathf.Clamp01(1 - dist / 9.5f) * (wall ? 40 : 125)), true, "Four seconds. That is how long you had.");
            bool dug = false; foreach (var s in cave.secrets) if (!s.open && cave.Pierced(s)) { s.open = s.seen = true; foreach (var k in hidden) if (k.Key == s) k.Value.alive = true; events.Say("HIDDEN ROOM!", "Something was behind that wall", 5); dug = true; } if (!dug && r >= Power_) game.Note("Boom.", 1.5f); game.MapChanged(); look.Tick(pl.cam.transform.position, true);
        }
        IEnumerator Again(Vector3 p, float t) { yield return new WaitForSeconds(t); Explode(p, 2.4f); }
    }

    /// Podlozony ladunek: 4 sekundy, iskry i coraz szybsze mruganie
    public class Dynamite : MonoBehaviour
    {
        public World w; public float left = 4; Light l; ParticleSystem s; float blink;
        void Start() { var g = new GameObject("Lont"); g.transform.SetParent(transform, false); g.transform.localPosition = new Vector3(.18f, .63f, 0); l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = new Color(1, .55f, .2f); l.range = 7; s = w.events.Fx("Iskry", g.transform.position, new Color(1, .75f, .35f, 1), 70, .5f, .035f, 1.4f, .5f, Vector3.one * .04f, true, 1); s.transform.SetParent(transform, true); }
        void Update() { left -= Time.deltaTime; blink += Time.deltaTime * Mathf.Lerp(16, 5, left / 4); l.intensity = 3 + 7 * Mathf.Abs(Mathf.Sin(blink)); if (left > 0) return; var p = transform.position; Destroy(gameObject); enabled = false; w.Explode(p); }
    }
    /// Szybko gasnacy blysk
    public class Flash : MonoBehaviour { Light l; float t; void Start() { l = GetComponent<Light>(); } void Update() { t += Time.deltaTime; l.intensity = 900 * Mathf.Exp(-t * 11) + 60 * Mathf.Exp(-t * 2.4f); if (t > 1.8f) Destroy(gameObject); } }
    /// Odlamek: leci, odbija sie od skaly i znika
    public class Fling : MonoBehaviour
    {
        World w; Vector3 v, spin; float t, life, size;
        public static void Add(GameObject g, World w, Vector3 from, float power) { var f = g.AddComponent<Fling>(); f.w = w; var d = g.transform.position - from; f.v = (d.normalized + Random.insideUnitSphere * .6f + Vector3.up * .5f) * power * Random.Range(.35f, 1); f.spin = Random.insideUnitSphere * 420; f.life = Random.Range(3, 6f); f.size = g.transform.localScale.x; }
        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f); t += dt; v += Vector3.down * 15 * dt; var p = transform.position; var q = p + v * dt; if (v.sqrMagnitude > .2f) { if (w.cave.Sample(q) < .12f) { var n = w.cave.Normal(q); float d = Vector3.Dot(v, n); if (d < 0) v -= n * d * 1.35f; v *= .55f; spin *= .4f; q = p; } transform.position = q; transform.rotation = Quaternion.Euler(spin * dt) * transform.rotation; }
            if (t > life) transform.localScale = transform.localScale * (1 - dt * 5); if (t > life + 1) Destroy(gameObject);
        }
    }
}
