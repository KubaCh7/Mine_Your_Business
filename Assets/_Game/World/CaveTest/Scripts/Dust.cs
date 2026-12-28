using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// Pyl na skalnej ziemi: kolor, slady butow, ktore znikaja, wystajace ziarenka i obloczki spod nog.
    /// Dziala w lobby i w jaskiniach. Poziom jakosci bierze z Gfx.Level. Slad innego gracza dodaje Dust.Print(...).
    public class Dust : MonoBehaviour
    {
        /// Ile sekund slad jest wyrazny, a potem ile znika
        public const float Clear = 40, Fade = 20; const int Max = 320; const float Cell = .5f, Dry = 1.1f;
        struct Mark { public Vector3 p; public Vector2 f; public float born, power; }
        struct Vert { public Vector3 p, n; public Vector4 c; }
        struct Spot { public int x, z; public float eye, y; public bool full; }

        static Dust me; Game game; CaveSpec spec; Material track, grain; Shader rock; Texture2D tex; RenderTexture rt; CommandBuffer cmd; Mesh prints, crumbs; GameObject view; ParticleSystem puff;
        readonly List<Mark> marks = new List<Mark>(); readonly List<Vector3> pv = new List<Vector3>(); readonly List<Vector4> pu = new List<Vector4>(); readonly List<int> pt = new List<int>();
        Vector2 corner; float size, texel, baseY, next, walked, air, reach; bool dirty, left, moving, on = true; Vector3 was; int level = -1, side, per, tris, roll, cx, cz; bool scan; Vector3[][] shapes; Spot[] spots; Vert[] verts;

        public static Dust Create(Game g) { var d = new GameObject("Pyl na ziemi").AddComponent<Dust>(); d.game = g; me = d; return d; }
        /// Wlacza albo wylacza caly pyl (do pomiaru wydajnosci)
        public bool On { get { return on; } set { on = value; spec = null; if (view) view.SetActive(value); if (!value) Shader.SetGlobalVector("_DustCol", Vector4.zero); } }
        public int Count { get { return marks.Count; } } public int Grains { get { int n = 0; if (spots != null) foreach (var s in spots) if (s.full) n += per; return n; } }
        /// Slad buta w tym miejscu. f = kierunek stopy, power 0-1 = jak gleboki
        public static void Print(Vector3 p, Vector3 f, float power)
        {
            if (!me || !me.on) return; f.y = 0; if (f.sqrMagnitude < 1e-4f) return; f.Normalize(); if (me.marks.Count >= Max) me.marks.RemoveAt(0); me.marks.Add(new Mark { p = p, f = new Vector2(f.x, f.z), born = Time.time, power = Mathf.Clamp01(power) }); me.dirty = true;
        }

        void Awake()
        {
            track = Props.New("Track", null); grain = Props.New("Dust", null); rock = Props.Rock(CaveSpec.Get(CaveType.RustyVein), false).shader; cmd = new CommandBuffer { name = "Slady w pyle" }; prints = new Mesh { name = "slady" }; prints.MarkDynamic();
            const int N = 512; tex = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "pyl", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 }; tex.SetPixels32(Sand(N)); tex.Apply(true, true); Shader.SetGlobalTexture("_DustTex", tex);
            var a = Resources.Load<TextAsset>("CaveTest/dustgrains"); var l = new List<Vector3[]>(); if (a) foreach (var row in a.text.Split('\n')) { var w = row.Trim().Split(' '); if (w.Length < 9) continue; var v = new Vector3[w.Length / 3]; for (int i = 0; i < v.Length; i++) v[i] = new Vector3(Num(w[i * 3]), Num(w[i * 3 + 1]), Num(w[i * 3 + 2])); l.Add(v); tris = Mathf.Max(tris, v.Length / 3); }
            shapes = l.ToArray(); if (shapes.Length == 0) Debug.LogError("CaveTest: brak ziarenek pylu dustgrains");
        }
        static float Num(string s) { return float.Parse(s, System.Globalization.CultureInfo.InvariantCulture); }
        void OnDestroy() { Shader.SetGlobalVector("_DustCol", Vector4.zero); Free(); if (cmd != null) cmd.Release(); foreach (var o in new Object[] { track, grain, tex, prints }) if (o) Destroy(o); if (me == this) me = null; }
        void Free() { if (rt) { rt.Release(); Destroy(rt); } rt = null; if (view) Destroy(view); view = null; if (crumbs) Destroy(crumbs); crumbs = null; if (puff) Destroy(puff.gameObject); puff = null; spots = null; verts = null; }

        /// Tekstura pylu: drobne ziarenka na lagodnych falach, bez widocznych brzegow. RG nachylenie, B wysokosc, A odcien
        public static Color32[] Sand(int n)
        {
            var h = new float[n * n]; var tone = new float[n * n]; float k = 2 * Mathf.PI / n; uint r = 12345; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { h[y * n + x] = 1.7f * (Mathf.Sin(k * (2 * x + 3 * y) + 1.7f * Mathf.Sin(k * (x - 2 * y))) + .7f * Mathf.Sin(k * (5 * x - 3 * y) + 2 * Mathf.Sin(k * 3 * y)) + .5f * Mathf.Sin(k * (4 * x + 7 * y) + 1.3f * Mathf.Sin(k * 5 * x))); tone[y * n + x] = .5f; }
            for (int i = 0; i < n * n / 14; i++)
            {
                float a = Rnd(ref r), s = 1.0f + 2.3f * a * a * a, px = Rnd(ref r) * n, py = Rnd(ref r) * n, t = .5f + (Rnd(ref r) - .5f) * .9f; int m = Mathf.CeilToInt(s), ix = (int)px, iy = (int)py; float lift = h[iy % n * n + ix % n];
                for (int y = -m; y <= m; y++) for (int x = -m; x <= m; x++) { float dx = ix + x - px, dy = iy + y - py, q = 1 - (dx * dx + dy * dy) / (s * s); if (q <= 0) continue; int j = ((iy + y) % n + n) % n * n + ((ix + x) % n + n) % n; float z = lift + Mathf.Sqrt(q) * s * .75f; if (z > h[j]) { h[j] = z; tone[j] = t; } }
            }
            var c = new Color32[n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { int j = y * n + x; float sx = h[y * n + (x + 1) % n] - h[y * n + (x + n - 1) % n], sy = h[(y + 1) % n * n + x] - h[(y + n - 1) % n * n + x]; c[j] = new Color32(B(.5f + sx * .22f), B(.5f + sy * .22f), B(.5f + h[j] * .085f), B(tone[j])); } return c;
        }
        static byte B(float v) { return (byte)(Mathf.Clamp01(v) * 255 + .5f); }
        static float Rnd(ref uint r) { r ^= r << 13; r ^= r >> 17; r ^= r << 5; return (r & 0xFFFFFF) / 16777216f; }

        /// Troche ciemniejszy niz srednia skala w tej jaskini, z odcieniem jej podlogi
        public static Vector4 Tint(CaveSpec s)
        {
            Color a = World.Hex(s.rock[0]).linear, b = World.Hex(s.rock[1]).linear, f = World.Hex(s.rock[3]).linear, m = (a + b) * .5f; var c = Color.Lerp(m, f * (Lum(m) / Lum(f)), .5f) * .62f; return new Vector4(c.r, c.g, c.b, Lum(Color.Lerp(m, f, .75f)));
        }
        static float Lum(Color c) { return Mathf.Max(.001f, c.r * .30f + c.g * .59f + c.b * .11f); }

        void Build(int l)
        {
            Free(); level = l; int px = l == 0 ? 1024 : 2048; size = l == 0 ? 16 : 24; texel = size / px;
            rt = new RenderTexture(px, px, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { name = "slady", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, useMipMap = false }; rt.Create(); Shader.SetGlobalTexture("_DustTrack", rt); dirty = true; corner = Vector2.one * 1e6f;
            if (tris == 0) return; reach = 3 + l; per = 4 + 2 * l; side = Mathf.CeilToInt(reach / Cell) * 2 + 1; spots = new Spot[side * side]; verts = new Vert[spots.Length * per * tris * 3];
            crumbs = new Mesh { name = "ziarenka" }; crumbs.MarkDynamic(); crumbs.SetVertexBufferParams(verts.Length, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4));
            var ix = new int[verts.Length]; for (int i = 0; i < ix.Length; i++) ix[i] = i; crumbs.indexFormat = IndexFormat.UInt32; crumbs.SetIndices(ix, MeshTopology.Triangles, 0, false); crumbs.bounds = new Bounds(Vector3.zero, Vector3.one * 4000);
            view = new GameObject("Ziarenka"); view.transform.SetParent(transform, false); view.AddComponent<MeshFilter>().sharedMesh = crumbs; var r = view.AddComponent<MeshRenderer>(); r.sharedMaterial = grain; r.shadowCastingMode = ShadowCastingMode.Off; view.SetActive(on); Forget();
            puff = EventRunner.Spray(transform, "Pyl spod nog", Vector3.zero, Color.white, 0, .9f, .30f + .04f * l, .22f, -.01f, Vector3.one * .12f); var m = puff.main; m.maxParticles = l == 0 ? 16 : l == 1 ? 32 : 60;
        }
        void Forget() { if (spots == null) return; for (int i = 0; i < spots.Length; i++) spots[i] = new Spot { x = int.MinValue }; changed.Clear(); System.Array.Clear(verts, 0, verts.Length); crumbs.SetVertexBufferData(verts, 0, 0, verts.Length, 0, Quick); scan = true; }
        const MeshUpdateFlags Quick = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers;

        void LateUpdate()
        {
            if (!on || game.busy) return; var p = game.player.transform.position; var s = game.world ? game.world.cave.spec : game.lobby.spec; if (level != (int)Gfx.Level) Build((int)Gfx.Level);
            if (s != spec) { spec = s; marks.Clear(); dirty = true; was = p; walked = air = 0; moving = false; Forget(); Shader.SetGlobalVector("_DustCol", Tint(s)); }
            Walk(p); Draw(p); if (spots != null) Scatter(p);
        }

        // ---------- slady ----------
        static readonly int Under = ~((1 << 2) | (1 << Loose.Small) | (1 << Loose.Man));
        /// Skala pod tym punktem, na ktorej lezy pyl. Deski, peron, pociag i mokra ziemia odpadaja
        bool Ground(Vector3 from, float deep, out RaycastHit h)
        {
            if (!Physics.Raycast(from, Vector3.down, out h, deep, Under, QueryTriggerInteraction.Ignore) || h.normal.y < .78f || h.point.y < game.WaterY + Dry) return false; MeshRenderer r; if (!h.collider.TryGetComponent(out r)) return false; var m = r.sharedMaterial; return m && m.shader == rock && m.GetFloat("_Loose") < .5f;
        }
        /// Czy w tym miejscu lezy pyl (dla testu)
        public bool Rocky(Vector3 p, out Vector3 at) { RaycastHit h; bool ok = Ground(p + Vector3.up * 2, 6, out h); at = h.point; return ok; }
        int steps;
        void Walk(Vector3 p)
        {
            var pl = game.player; var d = p - was; was = p; d.y = 0; float step = d.magnitude, v = step / Mathf.Max(Time.deltaTime, .001f); if (step > 1.5f || pl.fly || pl.swimming || !pl.Free_ || pl.transform.parent) { air = walked = 0; moving = false; return; }
            if (!pl.Grounded) { air += Time.deltaTime; return; } var f = pl.transform.forward; bool land = air > .3f; air = 0;
            if (land) { Foot(p, f, true, 1); Foot(p, f, false, 1); Puff(p, 5 + 4 * level, d * 0); walked = 0; moving = false; return; }
            if (v < .3f) { if (moving && walked > .2f) { Foot(p, f, left, .7f); Foot(p, f, !left, .7f); } moving = false; walked = 0; return; }
            bool run = v > 5.6f; moving = true; var legs = pl.body ? pl.body.miner.pose.walk : null;
            // slad zostaje dokladnie tam, gdzie postac postawila but
            if (legs != null && legs.On > .5f) { if (legs.Steps == steps) return; steps = legs.Steps; walked = 1; left = legs.Left; if (Foot(legs.Mark - Vector3.Cross(Vector3.up, f) * (left ? -.11f : .11f), f, left, run ? 1 : .8f) && run) Puff(legs.Mark, 2 + level, d.normalized * -.5f); return; }
            walked += step; if (walked < (run ? 1.15f : .72f)) return; walked = 0; left = !left; if (Foot(p + d.normalized * .12f, f, left, run ? 1 : .8f) && run) Puff(p, 2 + level, d.normalized * -.5f);
        }
        bool Foot(Vector3 p, Vector3 f, bool l, float power)
        {
            var r = Vector3.Cross(Vector3.up, f); RaycastHit h; if (!Ground(p + r * (l ? -.11f : .11f) + Vector3.up * .5f, 1.1f, out h)) return false; Print(h.point, f + r * (l ? -.10f : .10f), power * Random.Range(.88f, 1)); return true;
        }
        void Puff(Vector3 p, int n, Vector3 push)
        {
            RaycastHit h; if (!puff || !Ground(p + Vector3.up * .5f, 1.1f, out h)) return; var c = Tint(spec); var k = new Color(c.x, c.y, c.z).gamma; k.a = .24f; var e = new ParticleSystem.EmitParams { startColor = k };
            for (int i = 0; i < n; i++) { float a = Random.value * 6.283f; var o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); e.position = h.point + o * .10f + Vector3.up * .06f; e.velocity = push + o * Random.Range(.2f, .7f) + Vector3.up * Random.Range(.1f, .35f); puff.Emit(e, 1); }
        }
        /// Tekstura powstaje od nowa tylko wtedy, gdy doszedl slad, gracz odszedl dalej albo ktorys slad wlasnie znika
        void Draw(Vector3 p)
        {
            float now = Time.time; int dead = 0; while (dead < marks.Count && now - marks[dead].born > Clear + Fade) dead++; if (dead > 0) { marks.RemoveRange(0, dead); dirty = true; }
            var mid = corner + Vector2.one * size * .5f; if (Mathf.Abs(p.x - mid.x) > 2 || Mathf.Abs(p.z - mid.y) > 2 || Mathf.Abs(p.y - baseY) > 6) { float g = texel * 64; corner = new Vector2(Mathf.Round((p.x - size * .5f) / g) * g, Mathf.Round((p.z - size * .5f) / g) * g); baseY = p.y; dirty = true; }
            if (now > next && marks.Count > 0 && now - marks[0].born > Clear) dirty = true; if (!rt.IsCreated()) { rt.Create(); dirty = true; } if (!dirty) return; dirty = false; next = now + .25f;
            pv.Clear(); pu.Clear(); pt.Clear(); foreach (var m in marks)
            {
                float hy = (m.p.y - baseY) / 32 + .5f; if (hy < .02f || hy > .98f || Mathf.Abs(m.p.x - corner.x - size * .5f) > size * .5f + .3f || Mathf.Abs(m.p.z - corner.y - size * .5f) > size * .5f + .3f) continue; float w = m.power * Mathf.Clamp01(1 - (now - m.born - Clear) / Fade); int b = pv.Count; const float X = .11f, Y = .20f;
                for (int i = 0; i < 4; i++) { float x = i == 0 || i == 3 ? -X : X, y = i < 2 ? -Y : Y; pv.Add(new Vector3(m.p.x + m.f.y * x + m.f.x * y, 0, m.p.z - m.f.x * x + m.f.y * y)); pu.Add(new Vector4(x, y, w, hy)); } pt.Add(b); pt.Add(b + 1); pt.Add(b + 2); pt.Add(b); pt.Add(b + 2); pt.Add(b + 3);
            }
            Shader.SetGlobalVector("_DustArea", new Vector4(corner.x, corner.y, 1 / size, texel)); Shader.SetGlobalFloat("_DustBase", baseY); prints.Clear(); prints.SetVertices(pv); prints.SetUVs(0, pu); prints.SetTriangles(pt, 0, false);
            cmd.Clear(); cmd.SetRenderTarget(rt); cmd.ClearRenderTarget(false, true, Color.clear); if (pt.Count > 0) cmd.DrawMesh(prints, Matrix4x4.identity, track, 0, 0); Graphics.ExecuteCommandBuffer(cmd);
        }

        // ---------- ziarenka ----------
        /// Ziemia wokol gracza jest podzielona na kratki. Nowa kratka to jeden promien w dol; reszta zostaje, jak byla
        void Scatter(Vector3 p)
        {
            Shader.SetGlobalVector("_DustNear", new Vector4(p.x, p.y, p.z, reach)); int x = Mathf.FloorToInt(p.x / Cell), z = Mathf.FloorToInt(p.z / Cell); if (x != cx || z != cz) { cx = x; cz = z; scan = true; }
            int h = side / 2, budget = 16; if (scan) { scan = false; for (int j = z - h; j <= z + h && budget > 0; j++) for (int i = x - h; i <= x + h; i++) { var s = spots[Slot(i, j)]; if (s.x == i && s.z == j && Mathf.Abs(s.eye - p.y) < 1.6f) continue; if (budget-- <= 0) { scan = true; break; } Fill(i, j, p.y); } if (budget <= 0) scan = true; }
            // jedna kratka na klatke jest sprawdzana jeszcze raz, bo wybuch mogl zmienic ziemie
            roll = (roll + 1) % spots.Length; var o = spots[roll]; if (Mathf.Abs(o.x - x) <= h && Mathf.Abs(o.z - z) <= h) Fill(o.x, o.z, p.y); Upload();
        }
        /// Zmienione kratki ida do karty razem, sasiednie jednym kawalkiem
        void Upload()
        {
            if (changed.Count == 0) return; changed.Sort(); int n = per * tris * 3, a = changed[0], b = a; for (int i = 1; i <= changed.Count; i++) { if (i < changed.Count && changed[i] <= b + 3) { b = changed[i]; continue; } crumbs.SetVertexBufferData(verts, a * n, a * n, (b - a + 1) * n, 0, Quick); if (i < changed.Count) a = b = changed[i]; } changed.Clear();
        }
        readonly List<int> changed = new List<int>();
        int Slot(int x, int z) { return ((z % side + side) % side) * side + (x % side + side) % side; }
        void Fill(int x, int z, float eye)
        {
            int k = Slot(x, z); var old = spots[k]; RaycastHit h; bool full = Ground(new Vector3((x + .5f) * Cell, eye + 1.4f, (z + .5f) * Cell), 4.5f, out h); spots[k] = new Spot { x = x, z = z, eye = eye, y = h.point.y, full = full }; if (old.x == x && old.z == z && old.full == full && (!full || Mathf.Abs(old.y - h.point.y) < .01f) || !full && !old.full) return;
            int n = per * tris * 3, a = k * n; System.Array.Clear(verts, a, n); if (full)
            {
                uint r = (uint)(x * 73856093 ^ z * 19349663) | 1; for (int i = 0; i < 4; i++) Rnd(ref r); var m = h.normal;
                for (int g = 0; g < per; g++)
                {
                    float dx = (Rnd(ref r) - .5f) * Cell, dz = (Rnd(ref r) - .5f) * Cell, q = Rnd(ref r), s = .007f + .017f * q * q, t = .85f + .60f * Rnd(ref r), y = h.point.y - (m.x * dx + m.z * dz) / m.y - s * .05f; var c = new Vector4((x + .5f) * Cell + dx, y, (z + .5f) * Cell + dz, t); var turn = Quaternion.FromToRotation(Vector3.up, m) * Quaternion.Euler(0, Rnd(ref r) * 360, 0); var v = shapes[(int)(Rnd(ref r) * shapes.Length)]; int b = a + g * tris * 3;
                    for (int i = 0; i < v.Length; i += 3) { Vector3 A = turn * v[i] * s, C = turn * v[i + 1] * s, D = turn * v[i + 2] * s, u = Vector3.Cross(C - A, D - A).normalized; verts[b + i] = new Vert { p = A, n = u, c = c }; verts[b + i + 1] = new Vert { p = C, n = u, c = c }; verts[b + i + 2] = new Vert { p = D, n = u, c = c }; }
                }
            }
            changed.Add(k);
        }
    }
}
