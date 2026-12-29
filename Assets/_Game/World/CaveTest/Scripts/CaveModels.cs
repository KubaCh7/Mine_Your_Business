using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// Modele jaskin z Blendera (Resources/CaveTest/cave.bytes): siatki, kolizje i gniazda.
    /// Przedrostki: rv_ Rusty Vein, fh_ Fungal Hollow, fs_ Flooded Shaft, cv_ wspolne. Przod modelu to -Z.
    /// Stojace maja y=0 na podlodze, scienne z=0 na scianie (sciana jest po stronie +Z), wiszace y=0 w zaczepie.
    public static class CaveModels
    {
        /// Bryla kolizji. kind: 0 pudelko (b = wymiary), 1 kapsula od a do b o promieniu r, 2 bryla wypukla, 3 cala siatka modelu
        public struct Shape { public int kind; public Vector3 a, b; public Quaternion q; public float r; public Mesh mesh; }
        public class Model
        {
            public string name; public Mesh mesh, rock; public Bounds bounds;
            /// Promien na podlodze liczony od punktu zaczepienia, do sprawdzania, czy rzeczy na siebie nie wchodza
            public float radius;
            /// hang: wisi od gory. wall: na scianie. soft: drobiazg, przez ktory sie przechodzi. stretch: os (x, y, z), w ktorej mozna rozciagac
            public bool hang, wall, soft; public string stretch;
            public readonly List<Shape> shapes = new List<Shape>(); public readonly Dictionary<string, Pose> sockets = new Dictionary<string, Pose>();
            public Vector3 Size { get { return bounds.size; } }
            public bool Solid { get { return shapes.Count > 0; } }
        }

        const int N = 256; static Dictionary<string, Model> all; static Dictionary<string, int> index;
        /// mat: zwykly. matOff: ten sam ze zgaszonym swiatlem (np. brak pradu)
        public static Material mat, matOff;

        public static bool Has(string name) { Load(); return all.ContainsKey(name); }
        public static Model Get(string name) { Load(); Model m; if (!all.TryGetValue(name, out m)) Debug.LogError("CaveTest: brak modelu jaskini " + name); return m; }
        public static IEnumerable<string> Names { get { Load(); return all.Keys; } }
        /// Warianty modelu, zawsze w tej samej kolejnosci: Set("cv_boulder") daje cv_boulder_a, cv_boulder_b...
        public static List<string> Set(string prefix)
        {
            Load(); var l = new List<string>(); foreach (var k in all.Keys) if (k == prefix || k.Length == prefix.Length + 2 && k[prefix.Length] == '_' && k.StartsWith(prefix, System.StringComparison.Ordinal)) l.Add(k);
            l.Sort(System.StringComparer.Ordinal); return l;
        }

        public static GameObject Put(string name, Vector3 p, Quaternion q, Vector3 s, Transform parent, bool collide = true, bool shadow = true)
        {
            var m = Get(name); if (m == null) return null;
            var g = new GameObject(name); var t = g.transform; t.SetParent(parent, false); t.localPosition = p; t.localRotation = q; t.localScale = s;
            float size = m.bounds.size.magnitude * Mathf.Max(s.x, s.z); int layer = size < 1.3f ? 28 : size < 4.5f ? 29 : 0; // drobiazgi znikaja z daleka, jak w Props.Put
            if (m.mesh) Draw(g, m.mesh, mat, layer, shadow);
            if (m.rock) { var o = g; if (m.mesh) { o = new GameObject("skala"); o.transform.SetParent(t, false); } Draw(o, m.rock, Props.stone ? Props.stone : mat, layer, shadow); }
            if (collide) Collide(g, m); return g;
        }
        public static GameObject Put(string name, Vector3 p, float yaw, Transform parent) { return Put(name, p, Quaternion.Euler(0, yaw, 0), Vector3.one, parent); }
        static void Draw(GameObject g, Mesh mesh, Material material, int layer, bool shadow)
        {
            g.layer = layer; g.AddComponent<MeshFilter>().sharedMesh = mesh; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = material; if (!shadow) r.shadowCastingMode = ShadowCastingMode.Off; Gfx.Small(r);
        }
        /// Dodaje kolizje modelu. Obrocone bryly dostaja wlasny obiekt pod spodem, wiec dziala to tez z Rigidbody
        public static void Collide(GameObject g, Model m)
        {
            foreach (var c in m.shapes)
            {
                if (c.kind == 0) { bool turned = Quaternion.Angle(c.q, Quaternion.identity) > .05f; var b = (turned ? Child(g, c.a, c.q) : g).AddComponent<BoxCollider>(); b.center = turned ? Vector3.zero : c.a; b.size = c.b; }
                else if (c.kind == 1) { var d = c.b - c.a; var k = Child(g, (c.a + c.b) * .5f, d.sqrMagnitude < 1e-8f ? Quaternion.identity : Quaternion.FromToRotation(Vector3.up, d)).AddComponent<CapsuleCollider>(); k.direction = 1; k.radius = c.r; k.height = d.magnitude + c.r * 2; }
                else { var k = g.AddComponent<MeshCollider>(); k.convex = c.kind == 2; k.sharedMesh = c.kind == 2 ? c.mesh : m.mesh ? m.mesh : m.rock; }
            }
        }
        static GameObject Child(GameObject g, Vector3 p, Quaternion q) { var o = new GameObject("kolizja") { layer = g.layer }; o.transform.SetParent(g.transform, false); o.transform.localPosition = p; o.transform.localRotation = q; return o; }
        /// Miejsce gniazda w swiecie, np. "lamp", "rope", "axle0". Bez takiego gniazda: srodek obiektu
        public static Pose Socket(GameObject g, string socket)
        {
            var m = Get(g.name); Pose s; var t = g.transform; if (m == null || !m.sockets.TryGetValue(socket, out s)) return new Pose(t.position, t.rotation); return new Pose(t.TransformPoint(s.position), t.rotation * s.rotation);
        }

        /// Przemalowuje kolor w calej palecie. glow 0-3
        public static void Dye(string material, Color c, float glow)
        {
            Load(); int i; if (!index.TryGetValue(material, out i)) return; float k = Mathf.Pow(Mathf.Clamp01(glow / 3), 1 / 2.2f);
            var a = (Texture2D)mat.GetTexture("_Pal"); a.SetPixel(i, 0, c); a.Apply(); a = (Texture2D)mat.GetTexture("_Emi"); a.SetPixel(i, 0, new Color(c.r * k, c.g * k, c.b * k)); a.Apply();
        }
        /// Krysztaly cv_crystal w kolorze tej jaskini
        public static void Dye(CaveSpec s) { var c = s.crysA; Dye("cry1", Color.Lerp(c, Color.black, .45f), .5f); Dye("cry2", c, .9f); Dye("cry3", Color.Lerp(c, Color.white, .45f), 1.5f); }
        /// Kolor z palety jako UV, dla siatek robionych w kodzie (np. liny: "ro1", "ro2")
        public static Vector2 Uv(string material, float ao = .9f) { Load(); int i; if (!index.TryGetValue(material, out i)) i = 0; return new Vector2((i + .5f) / N, ao); }

        // ---------- wczytanie ----------
        static string Str(BinaryReader r) { return Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16())); }
        static Vector3 V3(BinaryReader r) { return new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); }
        static Quaternion Q4(BinaryReader r) { return new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); }
        public static void Load()
        {
            if (all != null && mat) return; all = new Dictionary<string, Model>(); index = new Dictionary<string, int>();
            var col = new Color[N]; var em = new Color[N]; var ms = new Color[N]; for (int i = 0; i < N; i++) { col[i] = Color.white; em[i] = Color.black; ms[i] = Color.black; }
            var r = Props.Unzip("cave"); if (r != null) Read(r, col, em, ms);
            mat = Props.New("Prop", null); mat.name = "CaveTest Cave"; mat.SetTexture("_Pal", Props.Strip(col, false, "paleta jaskin")); mat.SetTexture("_Emi", Props.Strip(em, false, "swiecenie jaskin")); mat.SetTexture("_Mg", Props.Strip(ms, true, "metal jaskin")); mat.SetFloat("_Glow", 2.4f);
            matOff = new Material(mat) { name = "CaveTest Cave (off)" }; matOff.SetFloat("_Glow", .05f);
        }
        static void Read(BinaryReader r, Color[] col, Color[] em, Color[] ms)
        {
            int n = r.ReadUInt16(); if (n > N) { Debug.LogError("CaveTest: za duzo kolorow w cave.bytes"); return; }
            for (int i = 0; i < n; i++)
            {
                index[Str(r)] = i; var c = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); float smooth = r.ReadSingle(), metal = r.ReadSingle(), glow = r.ReadSingle(), k = Mathf.Pow(Mathf.Clamp01(glow / 3), 1 / 2.2f);
                col[i] = c; em[i] = new Color(c.r * k, c.g * k, c.b * k); ms[i] = new Color(metal * .8f, glow > .25f ? 0 : 1, 0, smooth * .8f); // B = 0: bez szumu brudu, zuzycie jest w kolorach scianek
            }
            var meshes = new Dictionary<string, Mesh>(); n = r.ReadUInt16(); for (int i = 0; i < n; i++) { bool rock = r.ReadByte() == 1; string name; var m = Siatka(r, rock, out name); meshes[name] = m; }
            n = r.ReadUInt16();
            for (int i = 0; i < n; i++)
            {
                var m = new Model { name = Str(r) }; int f = r.ReadByte(); m.stretch = Str(r); m.hang = (f & 4) != 0; m.wall = (f & 8) != 0; m.soft = (f & 16) != 0;
                if ((f & 1) != 0) m.mesh = meshes[m.name]; if ((f & 2) != 0) m.rock = meshes[m.mesh ? m.name + "#r" : m.name];
                var b = m.mesh ? m.mesh.bounds : m.rock.bounds; if (m.mesh && m.rock) b.Encapsulate(m.rock.bounds); m.bounds = b;
                m.radius = new Vector2(Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)), Mathf.Max(Mathf.Abs(b.min.z), Mathf.Abs(b.max.z))).magnitude;
                for (int k = r.ReadUInt16(); k > 0; k--)
                {
                    var s = new Shape { kind = r.ReadByte(), q = Quaternion.identity };
                    if (s.kind == 0) { s.a = V3(r); s.b = V3(r); s.q = Q4(r); }
                    else if (s.kind == 1) { s.a = V3(r); s.b = V3(r); s.r = r.ReadSingle(); }
                    else if (s.kind == 2) { int nv = r.ReadUInt16(), nf = r.ReadUInt16(); var v = new Vector3[nv]; for (int x = 0; x < nv; x++) v[x] = V3(r); var t = new int[nf * 3]; for (int x = 0; x < t.Length; x++) t[x] = r.ReadUInt16(); s.mesh = new Mesh { name = m.name + " kolizja", vertices = v, triangles = t }; }
                    m.shapes.Add(s);
                }
                for (int k = r.ReadUInt16(); k > 0; k--) { string s = Str(r); var p = V3(r); m.sockets[s] = new Pose(p, Q4(r)); }
                all[m.name] = m;
            }
        }
        static Mesh Siatka(BinaryReader r, bool rock, out string name)
        {
            name = Str(r); int nv = (int)r.ReadUInt32(), ni = (int)r.ReadUInt32(); Vector3 lo = V3(r), ex = V3(r) / 65535f; var b = r.ReadBytes(nv * 12); int q = nv * 6, c = nv * 9, a = nv * 11;
            var v = new Vector3[nv]; var no = new Vector3[nv]; var uv = rock ? null : new Vector2[nv]; var uv4 = rock ? new List<Vector4>(nv) : null;
            for (int k = 0, o = 0; k < nv; k++, o += 6)
            {
                v[k] = new Vector3(lo.x + (b[o] | b[o + 1] << 8) * ex.x, lo.y + (b[o + 2] | b[o + 3] << 8) * ex.y, lo.z + (b[o + 4] | b[o + 5] << 8) * ex.z); no[k] = new Vector3((sbyte)b[q + k * 3], (sbyte)b[q + k * 3 + 1], (sbyte)b[q + k * 3 + 2]).normalized;
                int m = b[c + k * 2] | b[c + k * 2 + 1] << 8; float ao = b[a + k] / 255f;
                if (rock) uv4.Add(new Vector4(ao, ((m >> 5) + .5f) / 8, (m & 31) / 31f, .8f)); else uv[k] = new Vector2((m + .5f) / N, ao); // skala: tak samo jak luzne kamienie w Props
            }
            var t = new int[ni]; for (int k = 0; k < ni; k++) t[k] = nv < 65536 ? r.ReadUInt16() : (int)r.ReadUInt32();
            var me = new Mesh { name = name, indexFormat = nv > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, vertices = v, normals = no }; if (rock) me.SetUVs(0, uv4); else me.uv = uv; me.triangles = t; me.RecalculateBounds(); return me;
        }
    }
}
