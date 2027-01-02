using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// Oszczedza na tym, czego nie widac: dalekie przedmioty dostaja prostsza siatke (roznica do ok. 1 piksela), a rzeczy mniejsze niz 2 piksele znikaja.
    /// Dziala na niskiej i sredniej jakosci. Prostsze siatki licza sie w tle, po jednej, dopiero gdy sa potrzebne. Kolizje zawsze uzywaja pelnych modeli.
    public class Detail : MonoBehaviour
    {
        class Item { public Renderer r; public MeshFilter f; public Transform t; public Mesh full, shown; public int step; public bool muted, hidden; }
        class Set { public Mesh near, far; public bool ready; }
        class Raw { public Vector3[] v, n; public Vector2[] uv; public int[] t; }

        /// Rozmiar oczka siatki w metrach i odleglosc, od ktorej wolno jej uzyc (przy ekranie 1080 linii)
        const float Near = .03f, Far = .08f, NearFrom = 20, FarFrom = 50; const int Slices = 12, Least = 150;
        /// Rozmiar / odleglosc: ponizej pierwszej liczby rzecz ma mniej niz 2 piksele, ponizej drugiej jej cien ma kilka pikseli
        const float Dot = .0025f, Speck = .012f;
        static readonly List<Item> items = new List<Item>(); static readonly Dictionary<Mesh, Set> sets = new Dictionary<Mesh, Set>();
        Camera cam; int slice; bool active; Task<Raw[]> job; Set target; Mesh source;

        public static void Add(Renderer r) { items.Add(new Item { r = r, f = r.GetComponent<MeshFilter>(), t = r.transform }); }
        public static Detail Create(GameObject g, Camera c) { var d = g.AddComponent<Detail>(); d.cam = c; return d; }
        public void Watch(Camera c) { cam = c; }
        public void Use(bool on) { if (active && !on) foreach (var a in items) if (a.r) Restore(a); active = on; }
        /// Zbyt prosty model nie ma wersji na daleko i w Set stoi on sam. Nalezy do Props, wiec go nie usuwamy: bez niego nie powstanie menu ani kopalnia
        void OnDestroy()
        {
            foreach (var a in items) if (a.r) Restore(a); items.Clear(); foreach (var k in sets) { var full = k.Key; var s = k.Value; if (s.near && s.near != full) Destroy(s.near); if (s.far && s.far != s.near && s.far != full) Destroy(s.far); } sets.Clear();
        }
        static void Restore(Item a)
        {
            if (a.f && a.full && a.f.sharedMesh == a.shown) a.f.sharedMesh = a.full; a.shown = a.full; a.step = 0;
            if (a.hidden) a.r.forceRenderingOff = false; if (a.muted) a.r.shadowCastingMode = ShadowCastingMode.On; a.hidden = a.muted = false;
        }

        void LateUpdate()
        {
            if (!active || !cam) return; Finish(); var eye = cam.transform.position; float sharp = Mathf.Max(.8f, Screen.height * Gfx.Sharpness / 1080f);
            if (++slice >= Slices) { slice = 0; items.RemoveAll(a => !a.r); }
            for (int i = slice; i < items.Count; i += Slices) if (items[i].r) Look(items[i], eye, sharp);
        }
        void Look(Item a, Vector3 eye, float sharp)
        {
            // ktos podmienil siatke (np. rozbita kladka): traktujemy ja jak nowy, pelny model
            var now = a.f.sharedMesh; if (!now) return; if (now != a.shown) { a.full = a.shown = now; a.step = 0; }
            var b = a.full.bounds; var s = a.t.lossyScale; float k = Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z))), size = b.size.magnitude * k, d = (a.t.TransformPoint(b.center) - eye).magnitude, gap = d - size * .5f, part = size * sharp / Mathf.Max(d, .1f);
            bool hide = part < (a.hidden ? Dot * 1.1f : Dot); if (hide != a.hidden) { a.hidden = hide; a.r.forceRenderingOff = hide; }
            bool mute = part < (a.muted ? Speck * 1.1f : Speck); if (mute && !a.muted && a.r.shadowCastingMode == ShadowCastingMode.On) { a.muted = true; a.r.shadowCastingMode = ShadowCastingMode.Off; } else if (!mute && a.muted) { a.muted = false; a.r.shadowCastingMode = ShadowCastingMode.On; }
            // maly zapas przy powrocie, zeby siatka nie przeskakiwala tam i z powrotem na granicy
            float n = NearFrom * k * sharp, f = FarFrom * k * sharp; int step = gap > (a.step == 2 ? f * .94f : f) ? 2 : gap > (a.step >= 1 ? n * .94f : n) ? 1 : 0; Mesh want = a.full;
            if (step > 0) { var set = Find(a); if (set == null || !set.ready) step = 0; else want = step == 2 ? set.far : set.near; }
            a.step = step; if (want != a.shown) { a.f.sharedMesh = want; a.shown = want; }
        }
        Set Find(Item a)
        {
            Set s; if (sets.TryGetValue(a.full, out s)) return s; if (job != null) return null; var m = a.r.sharedMaterial;
            // tylko modele z paleta kolorow; skala i ekrany trzymaja w siatce inne dane
            if (m != Props.mat && m != Props.matOff && m != Props.glass || !a.full.isReadable || a.full.subMeshCount != 1 || a.full.GetVertexAttributeDimension(VertexAttribute.TexCoord0) != 2) return null;
            sets[a.full] = s = new Set { near = a.full, far = a.full }; if (a.full.GetIndexCount(0) < Least * 3) { s.ready = true; return s; }
            var raw = new Raw { v = a.full.vertices, n = a.full.normals, uv = a.full.uv, t = a.full.triangles }; if (raw.n.Length != raw.v.Length || raw.uv.Length != raw.v.Length) { s.ready = true; return s; }
            target = s; source = a.full; job = Task.Run(() => { lock (where) return new[] { Simplify(raw, Near), Simplify(raw, Far) }; }); return s;
        }
        void Finish()
        {
            if (job == null || !job.IsCompleted) return; var j = job; job = null; if (j.IsFaulted) { Debug.LogWarning("CaveTest: nie udalo sie uproscic modelu " + j.Exception.InnerException); target.ready = true; return; } if (!source) return;
            int all = (int)source.GetIndexCount(0); target.near = j.Result[0].t.Length < all * .8f ? Build(j.Result[0], source.name) : source; target.far = j.Result[1].t.Length < all * .65f ? Build(j.Result[1], source.name) : target.near; target.ready = true;
        }
        static Mesh Build(Raw r, string name)
        {
            var m = new Mesh { name = name + " (daleko)", indexFormat = r.v.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; m.vertices = r.v; m.normals = r.n; m.uv = r.uv; m.triangles = r.t; m.RecalculateBounds(); return m;
        }
        /// Punkty z jednego oczka siatki schodza sie w jeden. Kolor i kierunek scianki zostaja osobne, wiec krawedzie i barwy sie nie rozmywaja.
        // jedno liczenie naraz, wiec robocze listy sa wspolne: nowe za kazdym razem zasmiecaly pamiec i sprzatanie przycinalo gre
        static readonly Dictionary<long, int> where = new Dictionary<long, int>(), kind = new Dictionary<long, int>(); static readonly List<Vector3> spot = new List<Vector3>(), nor = new List<Vector3>(); static readonly List<Vector2> uv = new List<Vector2>(); static readonly List<int> hits = new List<int>(), home = new List<int>(), sum = new List<int>(), t = new List<int>(); static readonly HashSet<(int, int, int)> done = new HashSet<(int, int, int)>();
        static Raw Simplify(Raw r, float cell)
        {
            int N = r.v.Length; where.Clear(); spot.Clear(); hits.Clear(); kind.Clear(); home.Clear(); nor.Clear(); uv.Clear(); sum.Clear(); t.Clear(); done.Clear(); var at = new int[N];
            for (int i = 0; i < N; i++)
            {
                var p = r.v[i] / cell; long key = Bits(p.x) | Bits(p.y) << 21 | Bits(p.z) << 42; int c; if (!where.TryGetValue(key, out c)) { where[key] = c = spot.Count; spot.Add(Vector3.zero); hits.Add(0); }
                at[i] = c; spot[c] += r.v[i]; hits[c]++;
            }
            for (int c = 0; c < spot.Count; c++) spot[c] /= hits[c];
            var to = new int[N];
            for (int i = 0; i < N; i++)
            {
                var n = r.n[i]; int face = Side(n.x) + 3 * Side(n.y) + 9 * Side(n.z); long key = (long)at[i] << 24 | (long)(int)(r.uv[i].x * 8192) << 5 | (long)face; int k; if (!kind.TryGetValue(key, out k)) { kind[key] = k = home.Count; home.Add(at[i]); nor.Add(Vector3.zero); uv.Add(new Vector2(r.uv[i].x, 0)); sum.Add(0); }
                to[i] = k; nor[k] += n; uv[k] += new Vector2(0, r.uv[i].y); sum[k]++;
            }
            var v = new Vector3[home.Count]; for (int k = 0; k < v.Length; k++) { v[k] = spot[home[k]]; nor[k] = nor[k].normalized; uv[k] = new Vector2(uv[k].x, uv[k].y / sum[k]); }
            for (int i = 0; i + 2 < r.t.Length; i += 3)
            {
                int a = r.t[i], b = r.t[i + 1], c = r.t[i + 2], x = at[a], y = at[b], z = at[c]; if (x == y || y == z || x == z) continue;
                // ta sama scianka drugi raz odpada, ale jej druga strona zostaje
                var id = x < y && x < z ? (x, y, z) : y < z ? (y, z, x) : (z, x, y); if (!done.Add(id)) continue; t.Add(to[a]); t.Add(to[b]); t.Add(to[c]);
            }
            return new Raw { v = v, n = nor.ToArray(), uv = uv.ToArray(), t = t.ToArray() };
        }
        static long Bits(float x) { return (long)(Mathf.RoundToInt(x) + 1048576) & 0x1FFFFF; }
        static int Side(float x) { return x > .5f ? 2 : x < -.5f ? 1 : 0; }
    }
}
