using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Sklada z czesci jedna siatke: rury z obejmami, dwuteowniki, bale, deski ze scietymi krawedziami, skrecone liny i liscie
    public class Boards
    {
        readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); readonly List<Vector2> u = new List<Vector2>(); readonly List<int> t = new List<int>(); int seed;
        static readonly HashSet<string> Metal = new HashSet<string> { "rust", "steel", "iron", "yellow", "copper", "red", "black", "dark", "grey", "lgrey", "chrome" }, Timber = new HashSet<string> { "plank1", "plank2", "plank3", "wood", "dwood", "lwood", "twig" }, Green = new HashSet<string> { "leaf3", "dry1", "dry2", "dry3", "stalk", "stem", "twig2", "sea1", "sea2", "sea3" };
        /// Staly szum -1..1: ta sama mapa zawsze wyglada tak samo
        float J() { uint x = (uint)(++seed) * 2654435761u; x ^= x >> 15; x *= 2246822519u; x ^= x >> 13; return (x & 65535) / 32767.5f - 1; }
        int V(Vector3 p, Vector3 no, Vector2 uv) { v.Add(p); n.Add(no); u.Add(uv); return v.Count - 1; }
        void T(int a, int b, int c) { t.Add(a); t.Add(b); t.Add(c); }
        /// Trojkat odwrocony tak, zeby patrzyl od srodka bryly
        void Out(int a, int b, int c, Vector3 mid) { if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), v[a] + v[b] + v[c] - mid * 3) < 0) T(a, c, b); else T(a, b, c); }

        static readonly int[] F = { 0, 2, 3, 1, 5, 7, 6, 4, 4, 6, 2, 0, 1, 3, 7, 5, 2, 6, 7, 3, 4, 0, 1, 5 };
        /// Pudelko, h = polowa wymiarow. Grubsze ma sciete krawedzie, drewno jest lekko krzywe.
        public void Box(Vector3 c, Quaternion q, Vector3 h, string m)
        {
            float th = Mathf.Min(h.x, Mathf.Min(h.y, h.z)); var uv = Props.Uv(m, .97f); var lo = Props.Uv(m, .62f); bool wood = Timber.Contains(m);
            if (th < .024f) { for (int f = 0; f < 6; f++) { int o = v.Count; for (int k = 0; k < 4; k++) { int i = F[f * 4 + k]; v.Add(c + q * new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z)); } var no = Vector3.Cross(v[o + 1] - v[o], v[o + 2] - v[o]).normalized; for (int k = 0; k < 4; k++) { n.Add(no); u.Add(no.y < -.5f ? lo : uv); } T(o, o + 1, o + 2); T(o, o + 2, o + 3); } return; }
            // kazdy rog ma 3 punkty, po jednym na sciane, miedzy nimi fazka
            float b = Mathf.Min(th * (wood ? .42f : .3f), .05f); int s = v.Count; for (int i = 0; i < 8; i++)
            {
                var g = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1); var e = Vector3.Scale(g, h); if (wood) e += new Vector3(J(), J(), J()) * Mathf.Min(th * .28f, .035f);
                for (int a = 0; a < 3; a++) { var p = e - g * b; p[a] = e[a]; var no = Vector3.zero; no[a] = g[a]; no = q * no; V(c + q * p, no, no.y < -.5f ? lo : uv); }
            }
            for (int a = 0; a < 3; a++)
            {
                int x = 1 << a, y = 1 << (a + 1) % 3, z = 1 << (a + 2) % 3, a2 = (a + 1) % 3, a3 = (a + 2) % 3;
                for (int e = 0; e < 2; e++) { int o = e * x; Quad(s + o * 3 + a, s + (o | y) * 3 + a, s + (o | y | z) * 3 + a, s + (o | z) * 3 + a, c); }
                // krawedzie wzdluz osi a
                for (int e = 0; e < 4; e++) { int o = (e & 1) * y + (e >> 1) * z; Quad(s + o * 3 + a2, s + (o | x) * 3 + a2, s + (o | x) * 3 + a3, s + o * 3 + a3, c); }
            }
            for (int i = 0; i < 8; i++) Out(s + i * 3, s + i * 3 + 1, s + i * 3 + 2, c);
        }
        void Quad(int a, int b, int c, int d, Vector3 mid) { Out(a, b, c, mid); Out(a, c, d, mid); }
        static Quaternion Along(Vector3 d) { return Quaternion.LookRotation(d, Mathf.Abs(d.normalized.y) > .95f ? Vector3.right : Vector3.up); }

        /// Belka: ksztalt zalezy od materialu i grubosci
        public void Beam(Vector3 a, Vector3 b, float w, string m)
        {
            var d = b - a; if (d.sqrMagnitude < .001f) return;
            if (m == "rope" || m == "straw") Rope(a, b, w * .5f, m);
            else if (m == "leaf1" || m == "leaf2") Leaf(a, d, Vector3.up, d.magnitude * 1.5f, Mathf.Max(w * 1.6f, d.magnitude * .7f), m);
            else if (Green.Contains(m)) Organic(a, b, w * .5f, m);
            else if (Metal.Contains(m)) { if (w < .125f) Pipe(a, b, w, m); else if (m == "rust") Girder(a, b, w); else Box((a + b) * .5f, Along(d), new Vector3(w * .5f, w * .5f, d.magnitude * .5f), m); }
            else if (Timber.Contains(m) && (w > .205f || w < .12f)) Log(a, b, w, m);
            else Box((a + b) * .5f, Along(d), new Vector3(w * .5f, w * .5f, d.magnitude * .5f), m);
        }
        public void Plank(Vector3 a, Vector3 b, float w, float th, Vector3 up, string m) { var d = b - a; Box((a + b) * .5f, Quaternion.LookRotation(d, up), new Vector3(w * .5f, th * .5f, d.magnitude * .5f), m); }

        /// Rura wzdluz lamanej; r0-r1 grubosc na koncach, wob = nierownosc
        public void Tube(Vector3[] p, float r0, float r1, string m, int K, float wob = 0, string cap = null)
        {
            var uv = Props.Uv(m, .95f); var dk = Props.Uv(m, .7f); int L = p.Length, first = v.Count; Vector3 s = Vector3.zero; for (int i = 0; i < L; i++)
            {
                var d = (p[Mathf.Min(i + 1, L - 1)] - p[Mathf.Max(i - 1, 0)]).normalized; if (i == 0) s = Vector3.Cross(Mathf.Abs(d.y) > .9f ? Vector3.right : Vector3.up, d); s = (s - d * Vector3.Dot(s, d)).normalized; var o = Vector3.Cross(d, s); float r = Mathf.Lerp(r0, r1, i / (L - 1f)); if (wob > 0) r *= 1 + J() * wob;
                for (int k = 0; k < K; k++) { float a = k * 6.28319f / K; var q = s * Mathf.Cos(a) + o * Mathf.Sin(a); int c = V(p[i] + q * (r * (wob > 0 ? 1 + J() * wob * .8f : 1)), q, q.y < -.6f ? dk : uv); if (i == 0) continue; int e = c - k + (k + 1) % K; T(c - K, e - K, c); T(c, e - K, e); }
            }
            for (int e = 0; e < 2; e++) { int o = e == 0 ? first : v.Count - K; var no = (e == 0 ? p[0] - p[1] : p[L - 1] - p[L - 2]).normalized; if ((e == 0 ? r0 : r1) < .006f) continue; if (e == 1) o = first + (L - 1) * K; var cu = Props.Uv(cap ?? m, .9f); int s0 = v.Count; for (int k = 0; k < K; k++) V(v[o + k], no, cu); var mid = p[e == 0 ? 0 : L - 1] - no; for (int k = 2; k < K; k++) Out(s0, s0 + k - 1, s0 + k, mid); }
        }
        public void Pipe(Vector3 a, Vector3 b, float w, string m) { Tube(new[] { a, b }, w * .5f, w * .5f, m, w < .05f ? 6 : w < .1f ? 8 : 12); }
        /// Bal: okragly, zwezony, z lekkimi garbami i jasnym przekrojem
        public void Log(Vector3 a, Vector3 b, float w, string m)
        {
            float L = (b - a).magnitude; int k = Mathf.Clamp(Mathf.CeilToInt(L / .7f), 1, 8) + 1; var p = new Vector3[k]; var j = w * .09f; for (int i = 0; i < k; i++) { p[i] = Vector3.Lerp(a, b, i / (k - 1f)); if (i > 0 && i < k - 1) p[i] += new Vector3(J(), J(), J()) * j; }
            Tube(p, w * .53f, w * .47f, m, w > .15f ? 9 : 7, .05f, "lwood"); if (w > .2f && L > 1) for (int i = 0; i < 2; i++) { var d = (b - a) / L; var s = Vector3.Cross(d, new Vector3(J(), J(), J())).normalized; var c = Vector3.Lerp(a, b, .5f + J() * .35f); Tube(new[] { c + s * w * .3f, c + s * w * (.62f + J() * .08f) }, w * .17f, w * .10f, m, 6, 0, "lwood"); }
        }
        /// Dwuteownik z zebrami
        public void Girder(Vector3 a, Vector3 b, float w)
        {
            var d = b - a; float L = d.magnitude; var q = Along(d); var c = (a + b) * .5f; float f = w * .075f; Vector3 up = q * Vector3.up; for (int e = -1; e <= 1; e += 2) Box(c + up * ((w * .5f - f) * e), q, new Vector3(w * .5f, f, L * .5f), "rust"); Box(c, q, new Vector3(w * .07f, w * .43f, L * .5f), "rust");
            int k = Mathf.FloorToInt(L / .8f); for (int i = 0; i <= k; i++) { var p = Vector3.Lerp(a, b, k == 0 ? .5f : Mathf.Lerp(.06f, .94f, i / (float)k)); Box(p, q, new Vector3(w * .44f, w * .43f, .008f), "iron"); }
        }
        void Organic(Vector3 a, Vector3 b, float r, string m) { var p = new Vector3[4]; float j = r * .7f; for (int i = 0; i < 4; i++) { p[i] = Vector3.Lerp(a, b, i / 3f); if (i == 1 || i == 2) p[i] += new Vector3(J(), J(), J()) * j; } Tube(p, r * 1.05f, r * .95f, m, r > .12f ? 10 : 7, .08f); }
        /// Lina skrecona z trzech splotow. stretch = ile razy zostanie potem wydluzona
        public void Rope(Vector3 a, Vector3 b, float r, string m, float stretch = 1) { Rope(new[] { a, b }, r, m, stretch); }
        public void Rope(Vector3[] p, float r, string m, float stretch = 1) { Twist(p, r, m, stretch, v, n, u, t); }
        public static void Twist(Vector3[] p, float r, string m, float stretch, List<Vector3> v, List<Vector3> n, List<Vector2> u, List<int> t)
        {
            float len = 0; for (int i = 1; i < p.Length; i++) len += (p[i] - p[i - 1]).magnitude; int N = Mathf.Clamp(Mathf.CeilToInt(len * stretch / (r * 1.9f)), 2, 220); const int K = 9; Vector2 hi = Props.Uv(m, .98f), lo = Props.Uv(m, .38f); int seg = 1; float at = 0; Vector3 s = Vector3.zero;
            for (int i = 0; i <= N; i++)
            {
                float x = len * i / N; while (seg < p.Length - 1 && at + (p[seg] - p[seg - 1]).magnitude < x) { at += (p[seg] - p[seg - 1]).magnitude; seg++; } var e = p[seg] - p[seg - 1]; float el = e.magnitude; var d = e / el; var c = p[seg - 1] + d * (x - at); if (i == 0) s = Vector3.Cross(Mathf.Abs(d.y) > .9f ? Vector3.right : Vector3.up, d); s = (s - d * Vector3.Dot(s, d)).normalized; var o = Vector3.Cross(d, s);
                for (int k = 0; k < K; k++) { float g = k * 6.28319f / K + i * .62f; bool top = k % 3 == 0; var q = s * Mathf.Cos(g) + o * Mathf.Sin(g); v.Add(c + q * (r * (top ? 1.1f : .82f))); n.Add(q); u.Add(top ? hi : lo); if (i == 0) continue; int w = v.Count - 1, z = w - k + (k + 1) % K; t.Add(w - K); t.Add(z - K); t.Add(w); t.Add(w); t.Add(z - K); t.Add(z); }
            }
        }

        // ---------- drobne czesci ----------
        /// Sruba z szescienna glowka
        public void Bolt(Vector3 p, Vector3 no, float r, string m = "steel") { Tube(new[] { p - no * r * .3f, p + no * r * .8f }, r, r * .85f, m, 6); }
        /// Obejma na rurze ze sruba z boku
        public void Clamp(Vector3 p, Vector3 axis, float w, Vector3 side) { axis.Normalize(); Tube(new[] { p - axis * w * .55f, p + axis * w * .55f }, w * .74f, w * .74f, "iron", 8); side = (side - axis * Vector3.Dot(side, axis)).normalized; Box(p + side * w * .85f, Quaternion.LookRotation(axis, side), new Vector3(w * .22f, w * .32f, w * .42f), "iron"); Bolt(p + side * w * 1.15f, side, w * .2f); }
        /// Blacha ze srubami w rogach; z = przod
        public void Plate(Vector3 c, Quaternion q, float w, float h, string m = "iron") { Box(c, q, new Vector3(w * .5f, h * .5f, .011f), m); for (int i = 0; i < 4; i++) Bolt(c + q * new Vector3((i % 2 * 2 - 1) * (w * .5f - .035f), (i / 2 * 2 - 1) * (h * .5f - .035f), .01f), q * Vector3.forward, .016f); }
        /// Rura albo listwa w zolto-czarne pasy
        public void Hazard(Vector3 a, Vector3 b, float w) { int k = Mathf.Max(2, Mathf.RoundToInt((b - a).magnitude / .22f)); for (int i = 0; i < k; i++) Pipe(Vector3.Lerp(a, b, i / (float)k), Vector3.Lerp(a, b, (i + 1f) / k), w, i % 2 == 0 ? "yellow" : "black"); }
        /// Zwisajacy kabel albo lina
        public void Sag(Vector3 a, Vector3 b, float drop, float r, string m) { var p = new Vector3[9]; for (int i = 0; i < 9; i++) { float k = i / 8f; p[i] = Vector3.Lerp(a, b, k) + Vector3.down * drop * 4 * k * (1 - k); } if (m == "rope") Rope(p, r, m); else Tube(p, r, r, m, 6); }
        /// Kilka zwojow liny owinietych wokol belki
        public void Lash(Vector3 p, Vector3 axis, float r, int turns, string m = "rope") { axis.Normalize(); var s = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.right : Vector3.up).normalized; var o = Vector3.Cross(axis, s); int k = turns * 8 + 1; var q = new Vector3[k]; for (int i = 0; i < k; i++) { float a = i * .7854f; q[i] = p + (s * Mathf.Cos(a) + o * Mathf.Sin(a)) * r + axis * ((i / 8f - turns * .5f) * .042f); } Tube(q, .022f, .022f, m, 5); }
        /// Obrecz: luk o promieniu r w plaszczyznie x-y
        public void Arc(Vector3 c, Vector3 x, Vector3 y, float r, float from, float to, float w, string m) { int k = Mathf.Max(3, Mathf.CeilToInt(Mathf.Abs(to - from) / .45f)); var p = new Vector3[k + 1]; for (int i = 0; i <= k; i++) { float a = Mathf.Lerp(from, to, i / (float)k); p[i] = c + (x * Mathf.Cos(a) + y * Mathf.Sin(a)) * r; } Tube(p, w * .5f, w * .5f, m, w < .06f ? 6 : 8); }

        // ---------- rosliny ----------
        static readonly float[] Lw = { .06f, .72f, 1, .74f, 0 }, Lt = { 0, .2f, .46f, .74f, 1 };
        /// Lisc zlozony wzdluz nerwu, opada ku koncowi, widoczny z obu stron
        public void Leaf(Vector3 p, Vector3 dir, Vector3 up, float len, float w, string m, float droop = .35f)
        {
            dir.Normalize(); var s = Vector3.Cross(up, dir); s = s.sqrMagnitude < .01f ? Vector3.right : s.normalized; up = Vector3.Cross(dir, s); for (int f = 0; f < 2; f++)
            {
                int o = v.Count; float g = f == 0 ? 1 : -1; for (int i = 0; i < 5; i++) { float x = Lt[i]; var c = p + dir * (x * len) - up * (droop * len * x * x); var no = (up + dir * droop * 2 * x).normalized * g; float h = w * .5f * Lw[i]; for (int k = -1; k <= 1; k++) V(c + s * (h * k) + up * (Mathf.Abs(k) * h * .42f), (no - s * (k * .45f * g)).normalized, Props.Uv(m, (k == 0 ? .62f : .98f) * (f == 0 ? 1 : .8f) * Mathf.Lerp(.72f, 1, x))); }
                for (int i = 0; i < 4; i++) for (int k = 0; k < 2; k++) { int a = o + i * 3 + k, b = a + 1, c = a + 3, d = a + 4; if (f == 0) { T(a, c, b); T(b, c, d); } else { T(a, b, c); T(b, d, c); } }
            }
        }
        /// Zdzblo: waska, wygieta wstega z dwoch stron
        public void Blade(Vector3 p, Vector3 dir, float len, float w, float droop, string m, int seg = 4)
        {
            var fl = new Vector3(dir.x, 0, dir.z).normalized; var s = Vector3.Cross(Vector3.up, fl); for (int f = 0; f < 2; f++) { int o = v.Count; for (int i = 0; i <= seg; i++) { float x = i / (float)seg; var c = p + dir * (x * len) + Vector3.down * (droop * len * x * x); var tg = (dir - Vector3.up * (2 * droop * x)).normalized; var no = Vector3.Cross(tg, s) * (f == 0 ? 1 : -1); float h = w * .5f * Mathf.Sin(Mathf.Lerp(.6f, 3.14f, x)); for (int k = -1; k <= 1; k += 2) V(c + s * (h * k), no, Props.Uv(m, Mathf.Lerp(.5f, 1, x))); } for (int i = 0; i < seg; i++) { int a = o + i * 2; if (f == 0) { T(a, a + 2, a + 1); T(a + 1, a + 2, a + 3); } else { T(a, a + 1, a + 2); T(a + 1, a + 3, a + 2); } } }
        }

        public void Copy(string mesh, Vector3 p, Quaternion q, float s) { var m = Props.mesh[mesh]; int o = v.Count; foreach (var x in m.vertices) v.Add(p + q * (x * s)); foreach (var x in m.normals) n.Add(q * x); u.AddRange(m.uv); foreach (int i in m.triangles) t.Add(o + i); }
        public Mesh Mesh(string name) { return Props.Build(name, v, n, u, t.ToArray()); }
        public GameObject Flush(string name, Transform root, int layer) { var g = new GameObject(name) { layer = layer }; g.transform.SetParent(root, false); g.AddComponent<MeshFilter>().sharedMesh = Mesh(name); g.AddComponent<MeshRenderer>().sharedMaterial = Props.mat; return g; }
    }
}
