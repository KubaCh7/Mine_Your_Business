using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// Skleja nieruchome rzeczy w lobby w wieksze siatki, zeby procesor mial do narysowania kilkaset kawalkow zamiast poltora tysiaca. Obraz jest ten sam.
    /// Drobiazgi z fizyka tez sa sklejone, dopoki leza: gdy ktos ruszy choc jeden, cala jego grupa rysuje sie osobno, az wszystko wroci na miejsce.
    /// Kolizje i skrypty dalej uzywaja prawdziwych przedmiotow. Dziala na High; na Low i Medium dalekie rzeczy upraszcza Detail.
    [DefaultExecutionOrder(90)]
    public class Merge : MonoBehaviour
    {
        /// Bok kratki w metrach; wieksze i bogatsze modele zostaja osobno
        const float Cell = 8, Near = 14; const int Most = 4000;
        class Item { public MeshRenderer r; public Transform t; public Mesh mesh; public Loose loose; public Vector3 p; public Quaternion q; }
        class Group { public List<Item> items = new List<Item>(); public GameObject view; public Vector3 mid; public bool loose, whole; }
        static Merge me; static bool want; Player player; readonly List<Group> still = new List<Group>(), light = new List<Group>(); int turn; bool on;

        public static int Groups { get { return me ? me.still.Count + me.light.Count : 0; } }
        /// Wlacza albo wylacza sklejone siatki (jakosc grafiki i testy)
        public static void Use(bool k) { want = k; if (me) me.Switch(k); }

        /// found = przedmioty z modelu lobby bez wlasnego ruchu i drobiazgi (Loose). Trzeba wolac na koncu budowania lobby.
        public static void Create(Lobby l, List<GameObject> found)
        {
            var m = l.gameObject.AddComponent<Merge>(); me = m; m.player = l.game.player; var soft = new Dictionary<Mesh, bool>(); var cells = new Dictionary<(int, int, int, int, bool, ShadowCastingMode), Group>();
            foreach (var g in found)
            {
                // to, co winda albo inny skrypt zabral sobie pod spod, juz sie rusza
                if (!g || !g.activeInHierarchy || g.transform.parent != l.transform || g.name.EndsWith("Przeciwwaga")) continue; var r = g.GetComponent<MeshRenderer>(); var mesh = g.GetComponent<MeshFilter>().sharedMesh; var s = g.transform.localScale;
                if (!r || !r.enabled || r.sharedMaterial != Props.mat || !mesh || !mesh.isReadable || mesh.subMeshCount != 1 || mesh.GetIndexCount(0) > Most * 3 || s.x <= 0 || Mathf.Abs(s.x - s.y) > 1e-3f || Mathf.Abs(s.x - s.z) > 1e-3f) continue;
                bool k; if (!soft.TryGetValue(mesh, out k)) soft[mesh] = k = Soft(mesh); if (k) continue; var b = r.bounds; if (b.size.magnitude > Cell) continue; var c = b.center / Cell; var lo = g.GetComponent<Loose>();
                var id = (Mathf.FloorToInt(c.x), Mathf.FloorToInt(c.y), Mathf.FloorToInt(c.z), g.layer, (bool)lo, r.shadowCastingMode); Group x; if (!cells.TryGetValue(id, out x)) cells[id] = x = new Group { loose = lo };
                x.items.Add(new Item { r = r, t = g.transform, mesh = mesh, loose = lo, p = g.transform.localPosition, q = g.transform.localRotation });
            }
            foreach (var x in cells) if (x.Value.items.Count > 1) { m.Glue(x.Value, x.Key.Item4, x.Key.Item6); (x.Value.loose ? m.light : m.still).Add(x.Value); }
            m.Switch(want);
        }
        /// Niektore materialy maja odcien zalezny od polozenia przedmiotu; po sklejeniu zmienilyby kolor
        static bool Soft(Mesh m) { var t = (Texture2D)Props.mat.GetTexture("_Mg"); var uv = m.uv; if (uv.Length != m.vertexCount) return true; int last = -1; foreach (var u in uv) { int i = (int)(u.x * t.width); if (i == last) continue; last = i; if (t.GetPixel(i, 0).g > .15f) return true; } return false; }
        void Glue(Group g, int layer, ShadowCastingMode shadow)
        {
            var parts = new CombineInstance[g.items.Count]; int n = 0; for (int i = 0; i < parts.Length; i++) { var a = g.items[i]; n += a.mesh.vertexCount; parts[i] = new CombineInstance { mesh = a.mesh, transform = Matrix4x4.TRS(a.p, a.q, a.t.localScale) }; }
            var m = new Mesh { name = "sklejone", indexFormat = n > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; m.CombineMeshes(parts, true, true, false); m.RecalculateBounds(); g.mid = transform.TransformPoint(m.bounds.center); m.UploadMeshData(true);
            g.view = new GameObject("Sklejone " + g.items.Count) { layer = layer }; g.view.transform.SetParent(transform, false); g.view.AddComponent<MeshFilter>().sharedMesh = m; var r = g.view.AddComponent<MeshRenderer>(); r.sharedMaterial = Props.mat; r.shadowCastingMode = shadow; g.view.SetActive(false);
        }
        void OnDestroy() { foreach (var g in still) Drop(g); foreach (var g in light) Drop(g); if (me == this) me = null; }
        static void Drop(Group g) { if (g.view) Destroy(g.view.GetComponent<MeshFilter>().sharedMesh); }

        static void Show(Group g, bool whole) { if (g.whole == whole) return; g.whole = whole; g.view.SetActive(whole); foreach (var a in g.items) if (a.r) a.r.forceRenderingOff = whole; }
        void Switch(bool k) { on = k; foreach (var g in still) Show(g, k); foreach (var g in light) Show(g, k && Rest(g)); }
        /// Wszystkie drobiazgi z grupy leza nietkniete tam, gdzie na poczatku
        bool Rest(Group g)
        {
            foreach (var a in g.items) { var l = a.loose; if (!l || l.held || l.Gone || !l.rb.IsSleeping() || a.t.parent != transform || (a.t.localPosition - a.p).sqrMagnitude > 1e-6f || Quaternion.Dot(a.t.localRotation, a.q) < .99999f && Quaternion.Dot(a.t.localRotation, a.q) > -.99999f) return false; } return true;
        }
        void LateUpdate()
        {
            if (!on || light.Count == 0) return; var eye = player.transform.position; turn = (turn + 1) % light.Count;
            for (int i = 0; i < light.Count; i++) { var g = light[i]; if (i == turn || (g.mid - eye).sqrMagnitude < Near * Near) Show(g, Rest(g)); }
        }

        /// Dla testu: ktore sklejone rzeczy jednak ktos ruszyl albo podmienil. Puste = wszystko sie zgadza
        public static string Check()
        {
            if (!me) return "brak"; var s = new List<string>(); foreach (var g in me.still) foreach (var a in g.items) if (!a.r || !a.r.enabled || !a.t.gameObject.activeSelf || a.r.sharedMaterial != Props.mat || a.t.parent != me.transform || (a.t.localPosition - a.p).sqrMagnitude > 1e-6f || Quaternion.Angle(a.t.localRotation, a.q) > .1f) s.Add(a.r ? a.r.name : "?"); return string.Join(", ", s);
        }
    }
}
