// Niszczenie: model naprawde peka na kawalki (ciecie siatki plaszczyznami), odlamki maja fizyke, do tego pyl, drzazgi i wstrzas kamery.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    public partial class World
    {
        const int MaxShards = 170; int shards;
        class Chunk { public List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public List<Vector2> u = new List<Vector2>(); public List<int> t = new List<int>(); public Vector3 Used() { var m = Vector3.zero; foreach (int i in t) m += v[i]; return m / t.Count; } public void Corner(Vector3 p, Vector3 q, Vector2 w) { t.Add(v.Count); v.Add(p); n.Add(q); u.Add(w); } public Bounds Box() { var b = new Bounds(v[0], Vector3.zero); foreach (var p in v) b.Encapsulate(p); return b; } }

        /// Rozbija model na kawalki. from = skad przyszlo uderzenie, power = predkosc odlamkow, cuts = ile ciec
        public void Smash(GameObject g, Vector3 from, float power, int cuts) { var e = Break(g, from, power, cuts, int.MaxValue); while (e.MoveNext()) { } }
        /// The same, but at most few cuts per frame, so that a model with many cuts does not stop the game
        IEnumerator Break(GameObject g, Vector3 from, float power, int cuts, int few)
        {
            if (!g) yield break; var f = g.GetComponent<MeshFilter>(); var r = g.GetComponent<MeshRenderer>(); if (!f || !r || !f.sharedMesh) { Destroy(g); yield break; } var m = f.sharedMesh; var tr = g.transform; var at = tr.position; var s = tr.lossyScale; var q = tr.rotation; var l = new List<Chunk>(); var c0 = new Chunk(); var v = m.vertices; var n = m.normals; var u = m.uv; var t = m.triangles;
            if (shards > MaxShards || t.Length > 12000 || t.Length < 3) { Destroy(g); yield break; } for (int i = 0; i < v.Length; i++) { c0.v.Add(q * Vector3.Scale(v[i], s)); c0.n.Add(n.Length > i ? q * n[i] : Vector3.up); c0.u.Add(u.Length > i ? u[i] : Vector2.zero); } c0.t.AddRange(t); l.Add(c0);
            for (int k = 0; k < cuts; k++)
            {
                if (k > 0 && k % few == 0) { yield return null; if (!g) yield break; }
                // zawsze peka najwiekszy kawalek, w poprzek najdluzszego boku i troche na ukos
                int big = 0; float bs = 0; for (int i = 0; i < l.Count; i++) { float z = l[i].Box().size.magnitude; if (z > bs) { bs = z; big = i; } } if (bs < .22f) break; var b = l[big].Box(); var e = b.size; var ax = e.x > e.y && e.x > e.z ? Vector3.right : e.y > e.z ? Vector3.up : Vector3.forward; var no = (ax + Random.insideUnitSphere * .55f).normalized; Chunk x, y; Cut(l[big], b.center + ax * (Vector3.Dot(e, ax) * Random.Range(-.18f, .18f)), no, out x, out y); if (x.t.Count == 0 || y.t.Count == 0) continue; l[big] = x; l.Add(y);
            }
            Color dust = r.sharedMaterial == Props.stone ? new Color(.5f, .46f, .42f, .5f) : new Color(.56f, .45f, .32f, .5f); var mat = r.sharedMaterial; var heart = at + q * Vector3.Scale(m.bounds.center, s); if (events && (heart - game.player.transform.position).sqrMagnitude < 1600) events.Crumbs(heart, Mathf.Min(2.4f, Vector3.Scale(m.bounds.size, s).magnitude), dust); Destroy(g); int made = 0; foreach (var c in l) { if (made++ >= few) { made = 1; yield return null; } Bit_(c, at, mat, from, power); }
        }
        void Bit_(Chunk c, Vector3 at, Material mat, Vector3 from, float power)
        {
            // zostaja tylko uzyte wierzcholki, srodek w srodku kawalka
            var map = new Dictionary<int, int>(); var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>(); var t = new int[c.t.Count]; var mid = Vector3.zero; foreach (int i in c.t) mid += c.v[i] / c.t.Count; for (int i = 0; i < c.t.Count; i++) { int k; if (!map.TryGetValue(c.t[i], out k)) { map[c.t[i]] = k = v.Count; v.Add(c.v[c.t[i]] - mid); n.Add(c.n[c.t[i]]); u.Add(c.u[c.t[i]]); } t[i] = k; }
            var g = new GameObject("Odlamek") { layer = Loose.Small }; g.transform.SetParent(transform, false); g.transform.position = at + mid; g.AddComponent<MeshFilter>().sharedMesh = Props.Build("odlamek", v, n, u, t); g.AddComponent<MeshRenderer>().sharedMaterial = mat; var b = g.GetComponent<MeshFilter>().sharedMesh.bounds; var x = g.AddComponent<BoxCollider>(); x.center = b.center; x.size = Vector3.Max(b.size * .86f, Vector3.one * .05f);
            var r = g.AddComponent<Rigidbody>(); r.mass = Mathf.Clamp(b.size.x * b.size.y * b.size.z * 60, .3f, 40); r.maxDepenetrationVelocity = 2; r.maxAngularVelocity = 16; r.angularDamping = .3f; var d = g.transform.position - from; float far = Mathf.Max(.6f, d.magnitude); r.linearVelocity = (d / far + Random.insideUnitSphere * .45f + Vector3.up * .3f) * (power * Random.Range(.45f, 1) / Mathf.Max(1, far * .35f)); r.angularVelocity = Random.insideUnitSphere * (3 + power); var s = g.AddComponent<Shard>(); s.w = this; s.life = Random.Range(7, 13f); shards++;
        }
        public void Swept() { shards--; }
        /// Przecina kawalek plaszczyzna i zakleja obie strony przekroju
        static void Cut(Chunk c, Vector3 o, Vector3 no, out Chunk a, out Chunk b)
        {
            a = new Chunk(); b = new Chunk(); a.v.AddRange(c.v); a.n.AddRange(c.n); a.u.AddRange(c.u); b.v.AddRange(c.v); b.n.AddRange(c.n); b.u.AddRange(c.u); var edge = new List<Vector3>(); var skin = new List<Vector2>(); var d = new float[c.v.Count]; for (int i = 0; i < d.Length; i++) d[i] = Vector3.Dot(c.v[i] - o, no);
            for (int i = 0; i < c.t.Count; i += 3)
            {
                int p = c.t[i], q = c.t[i + 1], r = c.t[i + 2]; int up = (d[p] >= 0 ? 1 : 0) + (d[q] >= 0 ? 1 : 0) + (d[r] >= 0 ? 1 : 0); if (up == 3) { a.t.Add(p); a.t.Add(q); a.t.Add(r); continue; } if (up == 0) { b.t.Add(p); b.t.Add(q); b.t.Add(r); continue; }
                // p = samotny rog po swojej stronie
                while (d[q] >= 0 == d[p] >= 0 || d[r] >= 0 == d[p] >= 0) { int z = p; p = q; q = r; r = z; } float k = d[p] / (d[p] - d[q]), l = d[p] / (d[p] - d[r]); Vector3 x = Vector3.Lerp(c.v[p], c.v[q], k), y = Vector3.Lerp(c.v[p], c.v[r], l), nn = c.n[p]; Vector2 u = c.u[p]; var one = d[p] >= 0 ? a : b; var two = d[p] >= 0 ? b : a; one.Corner(c.v[p], nn, u); one.Corner(x, nn, u); one.Corner(y, nn, u);
                two.Corner(x, nn, u); two.Corner(c.v[q], c.n[q], u); two.Corner(c.v[r], c.n[r], u); two.Corner(x, nn, u); two.Corner(c.v[r], c.n[r], u); two.Corner(y, nn, u); if (edge.Count < 240) { edge.Add(x); edge.Add(y); skin.Add(u); }
            }
            if (edge.Count == 0) return; var mid = Vector3.zero; foreach (var e in edge) mid += e / edge.Count; for (int i = 0; i < edge.Count; i += 2) { Vector3 x = edge[i], y = edge[i + 1]; if (Vector3.Dot(Vector3.Cross(x - mid, y - mid), no) < 0) { var z = x; x = y; y = z; } var u = skin[i / 2]; b.Corner(mid, no, u); b.Corner(x, no, u); b.Corner(y, no, u); a.Corner(mid, -no, u); a.Corner(y, -no, u); a.Corner(x, -no, u); }
        }
        /// Najpierw trzeszczy i drzy, dopiero potem peka
        public void Crack(GameObject g, float wait, Vector3 from, float power, int cuts) { if (g) StartCoroutine(Creak(g, wait, from, power, cuts)); }
        IEnumerator Creak(GameObject g, float wait, Vector3 from, float power, int cuts)
        {
            var p = g.transform.position; var q = g.transform.rotation; var rr = g.GetComponent<MeshRenderer>(); var c = rr ? rr.bounds.center : p; float t = 0; while (t < wait && g) { t += Time.deltaTime; float k = t / Mathf.Max(.01f, wait); var z = Quaternion.Euler(Random.insideUnitSphere * 1.6f * k); g.transform.rotation = z * q; g.transform.position = c + z * (p - c) + Random.insideUnitSphere * .035f * k; yield return null; } yield return Break(g, from, power, cuts, 3);
        }
        /// Most rozpina sie od srodka: przesla po kolei opadaja, obracaja sie i leca w dol
        public IEnumerator Unzip(Span s)
        {
            if (s.down) yield break; s.down = true; s.t.blocked = true; game.MapChanged(); if (s.parts.Count > 0) { yield return Fall(s); yield break; } var f = s.deck.GetComponent<MeshFilter>(); var mat = s.deck.GetComponent<MeshRenderer>().sharedMaterial; var m = f.sharedMesh; var d = (s.t.p1 - s.t.p0).normalized; float L = (s.t.p1 - s.t.p0).magnitude; int n = Mathf.Clamp(Mathf.RoundToInt(L / 1.7f), 4, 14); var rest = new Chunk(); rest.v.AddRange(m.vertices); rest.n.AddRange(m.normals); rest.u.AddRange(m.uv); rest.t.AddRange(m.triangles);
            var part = new List<GameObject>(); for (int i = 1; i <= n; i++)
            {
                Chunk far, near; if (i < n) { Cut(rest, s.t.p0 + d * (L * i / n + Random.Range(-.25f, .25f)), d, out far, out near); rest = far; } else near = rest; if (near.t.Count == 0) continue; var mid = near.Used(); var v = new List<Vector3>(); var no = new List<Vector3>(); var u = new List<Vector2>(); var t = new int[near.t.Count]; var map = new Dictionary<int, int>(); for (int j = 0; j < t.Length; j++) { int k, o = near.t[j]; if (!map.TryGetValue(o, out k)) { map[o] = k = v.Count; v.Add(near.v[o] - mid); no.Add(near.n[o]); u.Add(near.u[o]); } t[j] = k; }
                var g = new GameObject("Przeslo") { layer = Loose.Small }; g.transform.SetParent(transform, false); g.transform.position = mid; g.AddComponent<MeshFilter>().sharedMesh = Props.Build("przeslo", v, no, u, t); g.AddComponent<MeshRenderer>().sharedMaterial = mat; part.Add(g);
            }
            s.deck.SetActive(false); var c = s.t.Deck(.5f); part.Sort((a, b) => (a.transform.position - c).sqrMagnitude.CompareTo((b.transform.position - c).sqrMagnitude)); foreach (var o in s.extra) if (o) { Rigidbody r; if (!o.TryGetComponent(out r)) r = o.AddComponent<Rigidbody>(); if (!r) continue; r.isKinematic = false; r.useGravity = true; r.mass = 3; r.angularVelocity = Random.insideUnitSphere * 4; o.layer = Loose.Small; } foreach (var b in s.bulbs) if (b != null) { b.on = false; b.power = false; b.alive = false; }
            float wait = .34f; foreach (var g in part)
            {
                var p = g.transform.position; for (float a = 0; a < wait; a += Time.deltaTime) { g.transform.position = p + Vector3.down * (a / wait * .16f) + Random.insideUnitSphere * .02f; yield return null; }
                var r = g.AddComponent<Rigidbody>(); r.mass = 25; r.angularVelocity = Vector3.Cross(Vector3.up, d) * Random.Range(-1.6f, 1.6f) + Random.insideUnitSphere * .7f; r.linearVelocity = Vector3.down * 1.5f; var x = g.AddComponent<Shard>(); x.w = this; x.life = Random.Range(9, 14f); shards++; Rumble(p, .55f, 28); if (events) events.Crumbs(p, .55f, new Color(.56f, .45f, .32f, .3f)); wait = Mathf.Max(.09f, wait * .82f);
            }
        }
        /// Po wybuchu i zawale jeszcze przez chwile sypie sie ze stropu. Nie nad pociagiem: kamienie przelecialyby przez dach wagonu
        public IEnumerator After(Vector3 c, float r, float time)
        {
            float t = 0; while (t < time) { float w = Random.Range(.05f, .16f) * (1 + t); t += w; yield return new WaitForSeconds(w); Vector3 a, u = c + new Vector3(Random.Range(-r, r), .8f, Random.Range(-r, r)); if (game.train && game.train.Beside(u, .3f) != u) continue; if (cave.Sample(u) < .4f || !cave.Ceiling(u, out a) || a.y - c.y > 16) continue; var o = Props.Put("boulder" + Random.Range(0, 4), a + Vector3.down * .3f, Random.rotation, Vector3.one * Random.Range(.05f, .2f), transform); EventRunner.Darken(o); Fling.Add(o, this, a + Vector3.up, .8f); if (drips) Dust(a, 6); }
        }
        /// Elementy wystroju o danej nazwie w poblizu punktu
        public List<GameObject> Near(string name, Vector3 p, float r) { var l = new List<GameObject>(); foreach (Transform t in deco) if (t.name == name || name == "Stemple" && t.name.StartsWith("rv_frame")) { var m = t.GetComponent<MeshRenderer>(); if (m && (m.bounds.center - p).sqrMagnitude < r * r) l.Add(t.gameObject); } return l; }
        /// Ladunek wysypuje sie z rozbitego wozka
        public void Spill(Vector3 c, Vector3 go, int n) { for (int i = 0; i < n; i++) { var o = Props.Put("boulder" + Random.Range(0, 4), c + Random.insideUnitSphere * .5f, Random.rotation, Vector3.one * Random.Range(.09f, .2f), transform); Props.Solid(o, true); o.layer = Loose.Small; var r = o.AddComponent<Rigidbody>(); r.mass = 4; r.maxDepenetrationVelocity = 2; r.linearVelocity = go * Random.Range(1, 5f) + Random.insideUnitSphere * 2 + Vector3.up * 2; var s = o.AddComponent<Bury>(); s.life = Random.Range(12, 20f); } }
        /// Wstrzas zalezny od odleglosci
        public void Rumble(Vector3 p, float power, float reach) { var pl = game.player; pl.shake = Mathf.Max(pl.shake, power * Mathf.Clamp01(1 - (pl.transform.position - p).magnitude / reach)); }
        static readonly HashSet<string> Brittle = new HashSet<string> { "barrel", "crate", "pallet", "planks", "spool", "bench", "Deska", "Stemple", "support", "support_b", "table", "logs", "ladder", "rack", "outhouse", "planter", "chest1", "cart", "Resztki kladki", "Drabina", "Pomost" };
    }
    public partial class EventRunner
    {
        /// Klab pylu i drzazgi z rozbitej rzeczy
        public void Crumbs(Vector3 p, float size, Color dust) { Puff(Fx("Pyl z rozbicia", p, dust, 26 + 22 * size, 1.7f, .5f + size * .55f, .7f, -.01f, Vector3.one * size * .5f), .16f, 3); dust.a = 1; Puff(Fx("Drzazgi", p, dust, 160 + 160 * size, .9f, .055f, 3.6f, 1, Vector3.one * size * .35f), .1f, 2); }
        /// Fala pylu rozchodzaca sie po ziemi od wybuchu
        public void Ring(Vector3 c, float r)
        {
            var ps = Fx("Fala pylu", c, new Color(.56f, .49f, .42f, .4f), 0, 1.5f, 2.2f, 0, 0, Vector3.one * .1f); var e = new ParticleSystem.EmitParams(); for (int i = 0; i < 44; i++) { float a = i * .1428f; var d = new Vector3(Mathf.Cos(a), .04f, Mathf.Sin(a)); e.position = c + d * .6f; e.velocity = d * r * Random.Range(2.2f, 3.4f); e.startSize = Random.Range(1.2f, 2.8f); e.startLifetime = Random.Range(.8f, 1.7f); e.startColor = new Color(.56f, .49f, .42f, .4f); ps.Emit(e, 1); } Stop(ps, 2.4f);
        }
        /// Ogon dymu za lecacym kamieniem
        public void Tail(Transform t) { var p = Fx("Smuga", t.position, new Color(.45f, .4f, .36f, .45f), 34, 1.1f, .55f, .1f, -.02f, Vector3.one * .1f); p.gameObject.AddComponent<Trail>().t = t; }
    }
    public class Trail : MonoBehaviour { public Transform t; float a; void LateUpdate() { a += Time.deltaTime; if (t && a < 1.3f) { transform.position = t.position; return; } t = null; var p = GetComponent<ParticleSystem>(); if (p) { var e = p.emission; e.rateOverTime = 0; } if (a > 3.5f) Destroy(gameObject); } }
    /// Znika po czasie, siatka jest wspolna, wiec zostaje
    public class Bury : MonoBehaviour { public float life; float t; void Update() { t += Time.deltaTime; if (t < life) return; transform.localScale *= Mathf.Max(0, 1 - Time.deltaTime * 4); if (t > life + 1) Destroy(gameObject); } }
    /// Odlamek z fizyka: po chwili zapada sie i znika
    public class Shard : MonoBehaviour { public World w; public float life; float t; void Update() { t += Time.deltaTime; if (t < life && transform.position.y > w.cave.Lowest - 14) return; transform.localScale *= Mathf.Max(0, 1 - Time.deltaTime * 4); if (t < life + 1 && transform.position.y > w.cave.Lowest - 14) return; Destroy(gameObject); } void OnDestroy() { if (w) w.Swept(); var f = GetComponent<MeshFilter>(); if (f && f.sharedMesh) Destroy(f.sharedMesh); } }
}
