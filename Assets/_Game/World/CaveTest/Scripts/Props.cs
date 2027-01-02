using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// Wczytuje modele z Blendera (Resources/CaveTest/props.bytes), tekstury i materialy.
    /// Wszystkie przedmioty dziela jeden material z paleta kolorow, wiec karta graficzna rysuje je hurtem.
    public static class Props
    {
        public static Dictionary<string, Mesh> mesh; public static HashSet<string> rocky = new HashSet<string>();
        public static Material mat, matOff, stone, glass; public static Texture2D water, icons, cookie;
        static Dictionary<string, int> index; const int N = 512;
        /// Ustawienie lobby: obiekt, miejsce, kolizja (1 pudelko, 2 dokladna, 4 daleki pociag), etykieta ruchu albo fizyki
        public struct Item { public string mesh, tag; public Vector3 p, s; public Quaternion q; public int flags; } public struct Bulb { public Vector3 p; public Color c; public float w, area, kind; }
        public static readonly List<Item> scene = new List<Item>(); public static readonly List<Bulb> lights = new List<Bulb>();

        /// Rodzaj brudu: .33 rdza i starta farba, .67 drewno, 1 lekkie przybrudzenie, 0 czyste (szklo, swiatla, krysztaly)
        static float Dirt(string m)
        {
            switch (m) { case "rust": case "steel": case "iron": case "yellow": case "copper": case "red": case "blue": case "teal": case "dteal": case "orange": case "grey": case "lgrey": case "dark": case "dred": case "navy": case "chrome": case "dgreen": return .33f; case "plank1": case "plank2": case "plank3": case "wood": case "dwood": case "lwood": case "brown": case "board": return .67f; case "glass": case "screen": case "wax": case "white": case "gold": case "cash": return 0; default: return 1; }
        }
        static string Str(BinaryReader r) { return Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16())); }
        static byte[] Bytes(string n) { var t = Resources.Load<TextAsset>("CaveTest/" + n); if (t == null) { Debug.LogError("CaveTest: brak pliku " + n + ".bytes"); return null; } return t.bytes; }
        static Texture2D Image(string n, bool linear, bool tile)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, tile, linear) { name = n }; var b = Bytes(n); if (b != null) t.LoadImage(b);
            t.wrapMode = tile ? TextureWrapMode.Repeat : TextureWrapMode.Clamp; t.filterMode = tile ? FilterMode.Trilinear : FilterMode.Bilinear; t.anisoLevel = tile ? 8 : 1; return t;
        }
        public static Texture2D Photo(string n) { return Image(n, false, false); }
        /// A picture hung somewhere in the world: seen from afar and from the side, so with mipmaps, and packed on the graphics card
        public static Texture2D Print(string n) { var t = Image(n, false, true); t.Compress(true); return t; }
        static Shader Find(string n) { var s = Resources.Load<Shader>("CaveTest/" + n); if (s == null) s = Shader.Find("CaveTest/" + n); if (s == null) Debug.LogError("CaveTest: brak shadera " + n); return s; }
        public static Material New(string shader, Texture2D tex) { var m = new Material(Find(shader)) { name = "CaveTest " + shader }; if (tex) m.SetTexture("_Tex", tex); return m; }
        public static Texture2D Strip(Color[] c, bool linear, string name) { var t = new Texture2D(c.Length, 1, TextureFormat.RGBA32, false, linear) { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp }; t.SetPixels(c); t.Apply(); return t; }

        public static void Load()
        {
            Grain.Load(); if (mesh != null && mat) return;
            water = Image("water", true, true); icons = Image("icons", false, false); cookie = Image("cookie", false, false);
            mesh = new Dictionary<string, Mesh>(); index = new Dictionary<string, int>(); rocky.Clear(); var data = Bytes("props"); if (data == null) return;
            var r = new BinaryReader(new MemoryStream(data)); r.ReadBytes(4); int m = r.ReadUInt16();
            var col = new Color[N]; var em = new Color[N]; var ms = new Color[N]; for (int i = 0; i < N; i++) { col[i] = Color.white; em[i] = Color.black; ms[i] = Color.black; }
            for (int i = 0; i < m; i++)
            {
                string id = Str(r); index[id] = i; float a = r.ReadSingle(), g = r.ReadSingle(), b = r.ReadSingle(), smooth = r.ReadSingle(), metal = r.ReadSingle(), glow = r.ReadSingle(), kind = r.ReadSingle();
                col[i] = new Color(a, g, b); float k = Mathf.Pow(Mathf.Clamp01(glow / 3), 1 / 2.2f); em[i] = new Color(a * k, g * k, b * k); ms[i] = new Color(metal * .8f, kind / 3, glow > .25f ? 0 : Dirt(id), smooth * .8f);
            }
            int n = r.ReadUInt16();
            for (int i = 0; i < n; i++)
            {
                string name = Str(r); if (r.ReadByte() == 1) rocky.Add(name); int nv = (int)r.ReadUInt32(), ni = (int)r.ReadUInt32();
                var v = new List<Vector3>(nv); var no = new List<Vector3>(nv); var uv = new List<Vector2>(nv); var uv4 = new List<Vector4>(nv);
                for (int k = 0; k < nv; k++) v.Add(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                for (int k = 0; k < nv; k++) no.Add(new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()).normalized);
                var mt = r.ReadBytes(nv); var ao = r.ReadBytes(nv); bool stone = rocky.Contains(name);
                // skala: zakamarek, odcien scianki (3 bity), odleglosc od krawedzi (5 bitow, do 1 m), krawedz wypukla
                if (stone) for (int k = 0; k < nv; k++) uv4.Add(new Vector4(ao[k] / 255f, ((mt[k] >> 5) + .5f) / 8, (mt[k] & 31) / 31f, .8f)); else for (int k = 0; k < nv; k++) uv.Add(new Vector2((mt[k] + .5f) / N, ao[k] / 255f));
                var t = new int[ni]; for (int k = 0; k < ni; k++) t[k] = nv < 65536 ? r.ReadUInt16() : (int)r.ReadUInt32();
                var me = mesh[name] = Build(name, v, no, stone ? null : uv, t); if (stone) me.SetUVs(0, uv4);
            }
            Scene(col, em, ms, m); var tr = Unzip("train"); if (tr != null) Packed(tr, m); // train.bytes: nowe pociagi, w kolorach z palety lobby
            mat = New("Prop", null); mat.SetTexture("_Pal", Strip(col, false, "paleta")); mat.SetTexture("_Emi", Strip(em, false, "swiecenie")); mat.SetTexture("_Mg", Strip(ms, true, "metal")); mat.SetFloat("_Glow", 2.4f);
            matOff = new Material(mat) { name = "CaveTest Prop (off)" }; matOff.SetFloat("_Glow", .05f);
            glass = New("Glass", null); glass.SetTexture("_Pal", mat.GetTexture("_Pal")); glass.SetTexture("_Emi", mat.GetTexture("_Emi")); CaveModels.Load(); // cave.bytes: modele jaskin
        }
        static Vector3 V3(BinaryReader r) { return new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); }
        internal static BinaryReader Unzip(string file) { var data = Bytes(file); if (data == null) return null; var mem = new MemoryStream(); using (var z = new GZipStream(new MemoryStream(data), CompressionMode.Decompress)) z.CopyTo(mem); mem.Position = 0; var r = new BinaryReader(mem); r.ReadBytes(4); return r; }
        /// Siatki zapisane jak w lobby.bytes: wierzcholki, normalne, numer koloru i cien w zakamarkach
        static void Packed(BinaryReader r, int off)
        {
            int n = r.ReadUInt16(); for (int i = 0; i < n; i++)
            {
                string name = Str(r); int nv = (int)r.ReadUInt32(), ni = (int)r.ReadUInt32(); Vector3 lo = V3(r), ex = V3(r) / 65535f; var b = r.ReadBytes(nv * 12); var v = new Vector3[nv]; var no = new Vector3[nv]; var uv = new Vector2[nv]; int q = nv * 6, c = nv * 9, a = nv * 11;
                for (int k = 0, o = 0; k < nv; k++, o += 6) { v[k] = new Vector3(lo.x + (b[o] | b[o + 1] << 8) * ex.x, lo.y + (b[o + 2] | b[o + 3] << 8) * ex.y, lo.z + (b[o + 4] | b[o + 5] << 8) * ex.z); no[k] = new Vector3((sbyte)b[q + k * 3], (sbyte)b[q + k * 3 + 1], (sbyte)b[q + k * 3 + 2]).normalized; uv[k] = new Vector2((off + (b[c + k * 2] | b[c + k * 2 + 1] << 8) + .5f) / N, b[a + k] / 255f); }
                var t = new int[ni]; if (nv < 65536) { var x = r.ReadBytes(ni * 2); for (int k = 0; k < ni; k++) t[k] = x[k * 2] | x[k * 2 + 1] << 8; } else for (int k = 0; k < ni; k++) t[k] = (int)r.ReadUInt32();
                var me = new Mesh { name = name, indexFormat = nv > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; me.vertices = v; me.normals = no; me.uv = uv; me.triangles = t; me.RecalculateBounds(); mesh[name] = me;
            }
        }
        /// Lobby i czesci pociagu (lobby.bytes, spakowane). Paleta idzie za paleta przedmiotow.
        static void Scene(Color[] col, Color[] em, Color[] ms, int off)
        {
            scene.Clear(); lights.Clear(); var data = Bytes("lobby"); if (data == null) return; var mem = new MemoryStream(); using (var z = new GZipStream(new MemoryStream(data), CompressionMode.Decompress)) z.CopyTo(mem); mem.Position = 0; var r = new BinaryReader(mem); r.ReadBytes(4); int m = r.ReadUInt16();
            for (int i = 0; i < m; i++) { Str(r); int k = off + i; col[k] = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); float sm = r.ReadSingle(), me = r.ReadSingle(); var e = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); float g = Mathf.Pow(Mathf.Clamp01(r.ReadSingle() / 3), 1 / 2.2f); em[k] = new Color(e.r * g, e.g * g, e.b * g); ms[k] = new Color(me * .8f, 0, 0, sm * .8f); }
            Packed(r, off); int n;
            var names = new string[r.ReadUInt16()]; for (int i = 0; i < names.Length; i++) names[i] = Str(r); n = r.ReadUInt16();
            for (int i = 0; i < n; i++) { var x = new Item { mesh = names[r.ReadUInt16()], p = V3(r) }; x.q = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); x.s = V3(r); x.flags = r.ReadByte(); x.tag = Str(r); scene.Add(x); }
            n = r.ReadUInt16(); for (int i = 0; i < n; i++) { var x = new Bulb { p = V3(r) }; x.c = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); x.w = r.ReadSingle(); x.area = r.ReadSingle(); x.kind = r.ReadSingle(); lights.Add(x); }
        }
        /// Skala lobby z tego samego generatora co jaskinie, policzona wczesniej (lobbyrock.bytes)
        public static List<Mesh> Stone(string file)
        {
            var l = new List<Mesh>(); var data = Bytes(file); if (data == null) return l; var mem = new MemoryStream(); using (var z = new GZipStream(new MemoryStream(data), CompressionMode.Decompress)) z.CopyTo(mem); mem.Position = 0; var r = new BinaryReader(mem); r.ReadBytes(4); int m = r.ReadUInt16();
            for (int i = 0; i < m; i++)
            {
                int nv = r.ReadUInt16(), ni = r.ReadInt32(); int ox = r.ReadInt32(), oy = r.ReadInt32(), oz = r.ReadInt32(); const float U = 1 / 512f; var v = new List<Vector3>(nv); var n = new List<Vector3>(nv); var uv = new List<Vector4>(nv); var c = new List<Color32>(nv); var t = new int[ni];
                for (int k = 0; k < nv; k++) v.Add(new Vector3((ox + r.ReadUInt16()) * U, (oy + r.ReadUInt16()) * U, (oz + r.ReadUInt16()) * U)); for (int k = 0; k < nv; k++) n.Add(new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()).normalized);
                for (int k = 0; k < nv; k++) uv.Add(new Vector4(r.ReadByte() / 255f, r.ReadByte() / 255f, r.ReadByte() / 255f, r.ReadSByte() / 127f)); for (int k = 0; k < nv; k++) c.Add(new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte())); for (int k = 0; k < ni; k++) t[k] = r.ReadUInt16();
                var me = Build("skala lobby " + i, v, n, null, t); me.SetUVs(0, uv); me.SetColors(c); l.Add(me);
            }
            return l;
        }
        /// Zmienia kolor w palecie (np. krysztaly, inne w kazdej jaskini). glow 0-3
        public static void Dye(string material, Color c, float glow)
        {
            int i; if (!index.TryGetValue(material, out i)) return; float k = Mathf.Pow(Mathf.Clamp01(glow / 3), 1 / 2.2f); var a = (Texture2D)mat.GetTexture("_Pal"); a.SetPixel(i, 0, c); a.Apply(); a = (Texture2D)mat.GetTexture("_Emi"); a.SetPixel(i, 0, new Color(c.r * k, c.g * k, c.b * k)); a.Apply();
        }
        /// Kolor z palety jako UV (dla siatek robionych w kodzie, np. kabli)
        public static Vector2 Uv(string material, float ao = .9f) { int i; if (!index.TryGetValue(material, out i)) i = 0; return new Vector2((i + .5f) / N, ao); }
        public static Mesh Build(string name, List<Vector3> v, List<Vector3> n, List<Vector2> uv, int[] t)
        {
            var me = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; me.SetVertices(v); me.SetNormals(n); if (uv != null) me.SetUVs(0, uv); me.SetTriangles(t, 0); me.RecalculateBounds(); return me;
        }
        /// Material skaly w kolorach danej jaskini. loose = luzne kamienie (glazy, sople, gruz)
        public static Material Rock(CaveSpec s, bool loose)
        {
            var m = New("Rock", water); for (int i = 0; i < 5; i++) m.SetColor("_C" + i, World.Hex(s.rock[i])); m.SetFloat("_Loose", loose ? 1 : 0); return m;
        }
        public static GameObject Put(string name, Vector3 p, Quaternion q, Vector3 s, Transform parent, bool shadow = true)
        {
            Mesh m; if (!mesh.TryGetValue(name, out m)) { Debug.LogError("CaveTest: brak modelu " + name); m = mesh["crate"]; }
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.localPosition = p; g.transform.localRotation = q; g.transform.localScale = s;
            g.AddComponent<MeshFilter>().sharedMesh = m; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = rocky.Contains(name) && stone ? stone : mat; if (!shadow) r.shadowCastingMode = ShadowCastingMode.Off;
            // drobiazgi znikaja z daleka (odleglosci ustawia Player), mgla i tak je zaslania
            float size = m.bounds.size.magnitude * Mathf.Max(s.x, s.z); g.layer = size < 1.3f ? 28 : size < 4.5f ? 29 : 0; Gfx.Small(r); return g;
        }
        public static GameObject Box(GameObject g) { var b = g.GetComponent<MeshFilter>().sharedMesh.bounds; var c = g.AddComponent<BoxCollider>(); c.center = b.center; c.size = b.size; return g; }
        public static GameObject Solid(GameObject g, bool convex) { var c = g.AddComponent<MeshCollider>(); c.convex = convex; c.sharedMesh = g.GetComponent<MeshFilter>().sharedMesh; return g; }
    }
}
