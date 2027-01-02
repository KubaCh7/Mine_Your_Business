using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Mapa pod klawiszem M. Przepasci, wyspy, mosty i dziury po dynamicie sa zmierzone w wylosowanej jaskini. Przy nazwach stoi wysokosc.
    public class MapView
    {
        const float Cell = .5f; const int Px = 4; // dokladnosc pola odleglosci i liczba pikseli na metr
        internal static readonly Color Back = World.Hex("33281F"), Rock = World.Hex("574536"), Floor = World.Hex("E2CFA8"), Wet = World.Hex("7FAFC0"), Ink = World.Hex("1A1310"), Route = World.Hex("E5281C"), Deep_ = World.Hex("2F3040"), Hatch = World.Hex("3C3F54"), Plank = World.Hex("BE8E54"), Line = World.Hex("6A4427");
        World w; Cave c; Color River { get { return Color.Lerp(c.spec.river, World.Hex("8FA09A"), .35f); } } Texture2D tex; float[] d, h, v, b, bk, lv; int nx, ny; Vector2 org; float wetAt = -9999, pathT; bool dirty = true;
        // dwa pietra: 0 gora (wyspy i mosty), 1 dno przepasci. Kazde ma wlasny obrazek.
        int floor; readonly bool[] stale = { true, true }; readonly Texture2D[] texs = new Texture2D[2]; readonly float[] wets = { -9999, -9999 }; readonly float[][][] keep_ = new float[2][][]; readonly List<bool> low = new List<bool>(); readonly List<Vector2> path = new List<Vector2>(); GUIStyle label, title, note;
        static readonly string[] Icons = { "train", "exit", "vault", "hazard", "tnt", "crack", "star", "caved", "swing", "bounce", "you", "valve", "ladder", "chest", "drop", "dash" };

        public MapView(World world) { w = world; c = w.cave; }
        public void Changed() { stale[0] = stale[1] = dirty = true; pathT = 0; }
        /// Czy punkt lezy na dnie przepasci, wyraznie pod wszystkimi wyspami?
        public bool Deep(Vector3 p) { foreach (var z in c.zones) { if (z.Q(p.x, p.z) > 1.3f) continue; float lo = 1e9f; foreach (var r in z.rooms) lo = Mathf.Min(lo, r.pos.y); if (p.y < lo - 2.4f && p.y > z.floor - 6) return true; } return false; }
        public int Level { get { return floor; } }
        /// Po otwarciu mapa sama pokazuje pietro, na ktorym stoisz
        public void Auto() { Set(Deep(w.game.player.transform.position) ? 1 : 0); }
        public void Switch() { Set(1 - floor); }
        public void Set(int f) { if (f == floor) return; texs[floor] = tex; wets[floor] = wetAt; keep_[floor] = new[] { d, h, v, b, bk, lv }; stale[floor] = dirty; floor = f; tex = texs[f]; wetAt = wets[f]; dirty = stale[f] || keep_[f] == null; if (keep_[f] != null) { d = keep_[f][0]; h = keep_[f][1]; v = keep_[f][2]; b = keep_[f][3]; bk = keep_[f][4]; lv = keep_[f][5]; } }

        // ---------- rysowanie ksztaltow ----------
        void Poly(List<Vector2> p, float y)
        {
            Vector2 a = p[0], b = a; foreach (var q in p) { a = new Vector2(Mathf.Min(a.x, q.x), Mathf.Min(a.y, q.y)); b = new Vector2(Mathf.Max(b.x, q.x), Mathf.Max(b.y, q.y)); } int x0 = X(a.x - 5), x1 = X(b.x + 5), y0 = Y(a.y - 5), y1 = Y(b.y + 5);
            for (int j = y0; j <= y1; j++) for (int i = x0; i <= x1; i++)
                {
                    var q = org + new Vector2(i, j) * Cell; float m = 1e9f; bool inside = false;
                    for (int k = 0, l = p.Count - 1; k < p.Count; l = k++) { Vector2 u = p[k], v = p[l]; float ex = v.x - u.x, ey = v.y - u.y, fx = q.x - u.x, fy = q.y - u.y, t = Mathf.Clamp01((fx * ex + fy * ey) / Mathf.Max(1e-6f, ex * ex + ey * ey)); fx -= ex * t; fy -= ey * t; m = Mathf.Min(m, fx * fx + fy * fy); if (u.y > q.y != v.y > q.y && q.x < (v.x - u.x) * (q.y - u.y) / (v.y - u.y) + u.x) inside = !inside; }
                    Mark(i, j, inside ? -Mathf.Sqrt(m) : Mathf.Sqrt(m), y);
                }
        }
        void Seg(Vector3 a, Vector3 b, float half, Vector3? hole = null)
        {
            int x0 = X(Mathf.Min(a.x, b.x) - half - 5), x1 = X(Mathf.Max(a.x, b.x) + half + 5), y0 = Y(Mathf.Min(a.z, b.z) - half - 5), y1 = Y(Mathf.Max(a.z, b.z) + half + 5); float ex = b.x - a.x, ez = b.z - a.z, l = Mathf.Max(1e-6f, ex * ex + ez * ez);
            for (int j = y0; j <= y1; j++) for (int i = x0; i <= x1; i++) { float px = org.x + i * Cell - a.x, pz = org.y + j * Cell - a.z, t = Mathf.Clamp01((px * ex + pz * ez) / l), qx = px - ex * t, qz = pz - ez * t; float m = Mathf.Sqrt(qx * qx + qz * qz) - half; if (hole != null) { float hx = org.x + i * Cell - hole.Value.x, hz = org.y + j * Cell - hole.Value.z; m = Mathf.Max(m, 3.6f - Mathf.Sqrt(hx * hx + hz * hz)); } Mark(i, j, m, Mathf.Lerp(a.y, b.y, t)); }
        }
        int X(float v) { return Mathf.Clamp(Mathf.RoundToInt((v - org.x) / Cell), 0, nx - 1); }
        int Y(float v) { return Mathf.Clamp(Mathf.RoundToInt((v - org.y) / Cell), 0, ny - 1); }
        void Mark(int i, int j, float v, float y) { int k = i + j * nx; if (v >= d[k]) return; d[k] = v; h[k] = y; }

        void Shapes()
        {
            Vector2 lo = new Vector2(1e9f, 1e9f), hi = -lo; System.Action<Vector3, float> fit = (p, r) => { lo = new Vector2(Mathf.Min(lo.x, p.x - r), Mathf.Min(lo.y, p.z - r)); hi = new Vector2(Mathf.Max(hi.x, p.x + r), Mathf.Max(hi.y, p.z + r)); };
            foreach (var z in c.zones) for (int i = 0; i < 24; i++) fit(z.At(i * .2618f, 1.12f), 2); foreach (var r in c.rooms) fit(r.pos, r.R * 1.2f); foreach (var s in c.secrets) fit(s.room.pos, s.room.R * 1.3f); org = lo - Vector2.one * 7; nx = Mathf.CeilToInt((hi.x - lo.x + 14) / Cell); ny = Mathf.CeilToInt((hi.y - lo.y + 14) / Cell); int n = nx * ny; d = new float[n]; h = new float[n]; v = new float[n]; b = new float[n]; bk = new float[n]; lv = new float[n]; for (int i = 0; i < n; i++) { d[i] = v[i] = b[i] = 99; lv[i] = -999; } if (floor == 1) { Below(); return; }
            // przepasci: prawdziwy obrys scian na wysokosci wysp
            foreach (var z in c.zones)
            {
                float top = -1e9f; foreach (var r in z.rooms) top = Mathf.Max(top, r.pos.y); float m = z.a * 1.4f; int x0 = X(z.pos.x - m), x1 = X(z.pos.x + m), y0 = Y(z.pos.z - m), y1 = Y(z.pos.z + m);
                for (int j = y0; j <= y1; j++) for (int i = x0; i <= x1; i++) { float px = org.x + i * Cell, pz = org.y + j * Cell; if (z.Q(px, pz) > 1.6f) continue; float q = -Mathf.Max(c.Sample(new Vector3(px, top + 3, pz)), c.Sample(new Vector3(px, z.pos.y, pz))); if (q > 1.9f) continue; int k = i + j * nx; if (q < v[k]) v[k] = q; }
            }
            foreach (var t in c.tunnels) if (t.way != Way.Bridge) for (int i = 1; i < t.pts.Count; i++) Seg(t.pts[i - 1], t.pts[i], Mathf.Max(1.7f, t.width * .46f), Cave.Pit(t.bar) ? t.mid : (Vector3?)null); foreach (var p in c.descents) for (int i = 1; i < p.Count; i++) Seg(p[i - 1], p[i], 1.7f); foreach (var q in c.stones) { var o = new Vector3(q.x, q.y, q.z); Seg(o, o + Vector3.right * .01f, q.w); }
            foreach (var r in c.rooms) Poly(c.Outline(r, r.R > 12 ? 40 : r.open ? 22 : r.shape == Shape.Box ? 20 : 15), r.pos.y);
            foreach (var s in c.secrets) if (s.open) { Poly(c.Outline(s.room, 11), s.room.pos.y); Seg(s.wall - s.dir * 2, s.room.pos, 1.8f); }
            foreach (var q in c.holes) { var o = new Vector3(q.x, q.y, q.z); if (!c.Hidden(o)) Seg(o, o + Vector3.right * .01f, q.w * .8f); }
            foreach (var t in c.tunnels) if (t.way == Way.Bridge) Span(t.p0, t.p1, 1.5f, t.blocked || t.bar == Bar.Gap);
            // jeziora w halach: tam, gdzie pod lustrem wody jest powietrze
            if (c.waterline > -900) for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++) { int k = i + j * nx; if (d[k] < 0 && c.Sample(new Vector3(org.x + i * Cell, c.waterline - .3f, org.y + j * Cell)) > 0) h[k] = Mathf.Min(h[k], c.waterline - 1.5f); }
        }
        /// Pietro na dnie: podloga przepasci, rzeka, filary wysp jako skala; otchlan zostaje ciemna
        void Below()
        {
            foreach (var z in c.zones)
            {
                float m = z.a * 1.4f, rv = Cave.River(z); int x0 = X(z.pos.x - m), x1 = X(z.pos.x + m), y0 = Y(z.pos.z - m), y1 = Y(z.pos.z + m); bool walk = z.bottom != Bottom.Abyss || w.water > -900;
                for (int j = y0; j <= y1; j++) for (int i = x0; i <= x1; i++) { float px = org.x + i * Cell, pz = org.y + j * Cell; if (z.Q(px, pz) > 1.6f) continue; float g = c.BedAt(z, px, pz), q = -c.Sample(new Vector3(px, g + 1.7f, pz)) ; if (q > 1.9f) continue; int k = i + j * nx; if (walk) { if (q < d[k]) { d[k] = q; h[k] = g; lv[k] = rv; } } else if (q < v[k]) v[k] = q; }
            }
            foreach (var p in c.descents) for (int i = 1; i < p.Count; i++) Seg(p[i - 1], p[i], 1.7f); foreach (var q in c.holes) { var o = new Vector3(q.x, q.y, q.z); if (Deep(o)) Seg(o, o + Vector3.right * .01f, q.w * .8f); }
        }
        /// Most: deski w poprzek; zerwany ma dziure na srodku
        void Span(Vector3 p, Vector3 q, float half, bool broken)
        {
            int x0 = X(Mathf.Min(p.x, q.x) - half - 2), x1 = X(Mathf.Max(p.x, q.x) + half + 2), y0 = Y(Mathf.Min(p.z, q.z) - half - 2), y1 = Y(Mathf.Max(p.z, q.z) + half + 2); float ex = q.x - p.x, ez = q.z - p.z, l = Mathf.Max(.1f, Mathf.Sqrt(ex * ex + ez * ez)); ex /= l; ez /= l;
            for (int j = y0; j <= y1; j++) for (int i = x0; i <= x1; i++) { float px = org.x + i * Cell - p.x, pz = org.y + j * Cell - p.z, u = px * ex + pz * ez, w = Mathf.Abs(pz * ex - px * ez), m = Mathf.Max(w - half, Mathf.Max(-u - .8f, u - l - .8f)); if (broken) m = Mathf.Max(m, 2.2f - Mathf.Abs(u - l * .5f)); int k = i + j * nx; if (m < b[k]) { b[k] = m; bk[k] = u; } }
        }
        static float At(float[] f, int k, int nx, float u, float w) { return (f[k] * (1 - u) + f[k + 1] * u) * (1 - w) + (f[k + nx] * (1 - u) + f[k + nx + 1] * u) * w; }
        void Paint()
        {
            int W = nx * 2, H = ny * 2; if (!tex || tex.width != W || tex.height != H) { if (tex) Object.Destroy(tex); tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "mapa", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp }; } var o = new Color32[W * H]; float wl = w.water; wetAt = wl; bool wet = wl > -900;
            for (int j = 0; j < H; j++) for (int i = 0; i < W; i++)
                {
                    float x = Mathf.Min(i * .5f, nx - 1.001f), y = Mathf.Min(j * .5f, ny - 1.001f); int a = (int)x, e = (int)y, k = a + e * nx; float u = x - a, t = y - e, q = At(d, k, nx, u, t), c = At(v, k, nx, u, t), m = Mathf.Min(q, c); if (m > 4) { o[i + j * W] = new Color32(0, 0, 0, 0); continue; }
                    var f = Rock; float into = Mathf.Clamp01(.5f - c / .5f);
                    if (into > 0) { var p = wet ? Color.Lerp(Deep_, Wet, .55f) : Deep_; if ((i + j) % 26 < 2) p = Color.Lerp(p, wet ? Color.white : Hatch, wet ? .16f : 1); p = Color.Lerp(Color.Lerp(p, Color.black, .30f), p, Mathf.Clamp01(-c / 4)); f = Color.Lerp(f, p, into); f = Color.Lerp(f, Rock, Mathf.Clamp01((1.3f - q) / .3f)); }
                    float fl = Mathf.Clamp01(.5f - q / .3f); if (fl > 0) { var p = Floor; float wy = Mathf.Max(wet ? wl : -999, lv[k]); if (wy > -900) { float s = Mathf.Clamp01((wy - h[k] + .2f) * 2); if (s > 0) { p = Color.Lerp(p, lv[k] > -900 && !wet ? River : Wet, s * .9f); if (((j + (int)(Mathf.Sin(i * .12f) * 2.5f)) % 15 + 15) % 15 == 0) p = Color.Lerp(p, Color.white, s * .28f); } } if (q > -1.1f) p = Color.Lerp(p, Rock, .16f * Mathf.Clamp01((q + 1.1f) / .5f)); f = Color.Lerp(f, p, fl); }
                    float r = At(b, k, nx, u, t); if (r < .7f) { float s = Mathf.Repeat(bk[k] + u * .5f, 1.5f); var p = r > -.25f || s < .32f ? Line : Plank; f = Color.Lerp(f, p, Mathf.Clamp01((.55f - r) / .2f)); }
                    f.a = Mathf.Clamp01((3.4f - m) / .3f); o[i + j * W] = f;
                }
            tex.SetPixels32(o); tex.Apply(false);
        }

        // ---------- droga do pociagu ----------
        void FindPath(Vector3 p)
        {
            path.Clear(); low.Clear(); System.Action<Vector3, bool> add = (q, b) => { path.Add(new Vector2(q.x, q.z)); low.Add(b); }; bool deep = Deep(p); add(p, deep); var dist = c.Dist(c.station);
            if (deep)
            {
                // z dna: najpierw rampa na gore
                List<Vector3> way = null; float bd = 1e9f; foreach (var q in c.descents) { float l = (q[q.Count - 1] - p).sqrMagnitude; if (l < bd) { bd = l; way = q; } } if (way == null) return; int near = way.Count - 1; for (int i = 0; i < way.Count; i++) if ((way[i] - p).sqrMagnitude < (way[near] - p).sqrMagnitude) near = i; for (int i = near; i >= 0; i--) add(way[i], i > 0); p = way[0]; low[low.Count - 1] = false;
            }
            var pts = new List<Vector3>(); float al; Room at = c.RoomAt(p); if (at != null && !c.rooms.Contains(at)) at = null; Tunnel t = at == null ? c.TunnelAt(p, out al) : null;
            if (at == null && t != null) { bool a = dist[t.a.id] <= dist[t.b.id]; int near = 0; for (int i = 0; i < t.pts.Count; i++) if ((t.pts[i] - p).sqrMagnitude < (t.pts[near] - p).sqrMagnitude) near = i; for (int i = near; i >= 0 && i < t.pts.Count; i += a ? -1 : 1) pts.Add(t.pts[i]); at = a ? t.a : t.b; }
            if (at == null) { float b = 1e9f; foreach (var r in c.rooms) if ((r.pos - p).sqrMagnitude < b) { b = (r.pos - p).sqrMagnitude; at = r; } }
            var goal = at == c.station ? c.landmark : c.station; foreach (var k in c.Route(at, goal)) { if (k.a == at) { pts.AddRange(k.pts); at = k.b; } else { for (int i = k.pts.Count - 1; i >= 0; i--) pts.Add(k.pts[i]); at = k.a; } } foreach (var q in pts) add(q, false);
        }

        // ---------- ekran ----------
        static Rect Uv(string icon) { int i = System.Array.IndexOf(Icons, icon); return new Rect((i % 4) * .25f, 1 - (i / 4 + 1) * .25f, .25f, .25f); }
        public static void Icon(string n, Rect r) { GUI.DrawTextureWithTexCoords(r, Props.icons, Uv(n)); }
        /// Obrot wokol punktu w jednostkach GUI (gotowa funkcja Unity liczy w pikselach ekranu i psuje sie przy skalowaniu)
        internal static void Spin(float angle, Vector2 p) { GUI.matrix = GUI.matrix * Matrix4x4.TRS(p, Quaternion.Euler(0, 0, angle), Vector3.one) * Matrix4x4.TRS(-p, Quaternion.identity, Vector3.one); }
        internal static void Fill(Rect r, Color k) { GUI.color = k; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
        internal static void Text(Rect r, string s, GUIStyle g, Color ink, Color halo)
        {
            g.normal.textColor = halo; for (int i = 0; i < 8; i++) { float a = i * .785f; GUI.Label(new Rect(r.x + Mathf.Cos(a) * 1.7f, r.y + Mathf.Sin(a) * 1.7f, r.width, r.height), s, g); } g.normal.textColor = ink; GUI.Label(r, s, g);
        }
        /// Rysuje mape na ekranie o rozmiarze W x H (jednostki GUI)
        public void Draw(float W, float H, Font font, Font big)
        {
            if (dirty) { Shapes(); dirty = false; wetAt = -9999; } if (!tex || wetAt < -9000 || Mathf.Abs(w.water - wetAt) > .6f) Paint(); var pl = w.game.player.transform; if (Time.time > pathT) { pathT = Time.time + .4f; FindPath(pl.position); }
            if (label == null) { label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 15, alignment = TextAnchor.UpperCenter }; title = new GUIStyle(label) { font = big, fontSize = 30, alignment = TextAnchor.MiddleLeft }; note = new GUIStyle(label) { fontSize = 16, alignment = TextAnchor.MiddleLeft }; }
            Fill(new Rect(0, 0, W, H), new Color(.05f, .035f, .025f, .82f)); float mw = nx * Cell, mh = ny * Cell, s = Mathf.Min((W - 120) / mw, (H - 190) / mh), pw = mw * s, ph = mh * s; var box = new Rect((W - pw) * .5f, 84 + (H - 190 - ph) * .5f, pw, ph); float pl0 = Mathf.Min(box.x, W * .5f - 480), pr0 = Mathf.Max(box.xMax, W * .5f + 480); Fill(new Rect(pl0 - 24, box.y - 58, pr0 - pl0 + 48, box.height + 140), Back); GUI.DrawTexture(box, tex);
            System.Func<Vector2, Vector2> M = q => new Vector2(box.x + (q.x - org.x) * s, box.y + ph - (q.y - org.y) * s);
            Text(new Rect(pl0, box.y - 50, 700, 40), c.spec.title, title, World.Hex("FFD9A0"), Back); note.alignment = TextAnchor.MiddleRight; Text(new Rect(pr0 - 400, box.y - 50, 400, 40), "layout #" + c.seed, note, new Color(1, 1, 1, .6f), Back); note.alignment = TextAnchor.MiddleLeft;
            // czerwona przerywana trasa, kreski plyna w strone celu. W pociagu jej nie ma: kto w nim stoi, nie potrzebuje drogi
            var keep = GUI.matrix; float gap = 15, dash = 9, run = -(Time.time * 14 % gap); for (int i = 1; i < path.Count && !Riding; i++) { if (low[i] != (floor == 1) && low[i - 1] != (floor == 1)) continue; Vector2 a = M(path[i - 1]), b = M(path[i]), v = b - a; float L = v.magnitude; if (L < .01f) continue; v = v / L; float ang = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg; while (run < L) { float x0 = Mathf.Max(run, 0), x1 = Mathf.Min(run + dash, L); if (x1 > x0 + .5f) { var m = a + v * (x0 + x1) * .5f; Spin(ang, m); Fill(new Rect(m.x - (x1 - x0) * .5f - .4f, m.y - 2, x1 - x0 + .8f, 4), Route); GUI.matrix = keep; } if (run + dash > L) break; run += gap; } run -= L; }
            // ikony i nazwy
            var rects = new List<Rect>(); bool top = floor == 0; if (!top) Bottoms(M); if (top) foreach (var r in c.rooms) Place(r, M, rects); if (top) foreach (var k in c.secrets) if (k.open) Place(k.room, M, rects); else if (k.seen) { var q = M(new Vector2(k.wall.x, k.wall.z)); Icon("crack", new Rect(q.x - 11, q.y - 11, 22, 22)); }
            if (top) foreach (var t in c.tunnels) { string ic = t.blocked ? "caved" : t.shut ? "hazard" : t.bar == Bar.Gap || t.bar == Bar.Raft ? "swing" : t.bar == Bar.Caps || t.bar == Bar.Spring ? "bounce" : t.bar == Bar.Climb ? "ladder" : t.bar == Bar.Sump ? "drop" : null; if (ic == null) continue; var q = t.blocked ? t.pts[t.pts.Count / 2] : t.mid; var m = M(new Vector2(q.x, q.z)); Icon(ic, new Rect(m.x - 12, m.y - 12, 24, 24)); }
            System.Func<Vector3, bool> here_ = q => Deep(q) == (floor == 1); System.Func<Vector3, string> level = q => Deep(q) ? "BOTTOM" : "UPPER LEVEL"; tags.Clear(); Cash(M, box, label, tags, here_, level); Crew(M, box, pl, label, tags, here_, level);
            { bool here = Deep(pl.position) != top; var m = M(new Vector2(pl.position.x, pl.position.z)); if (!here) GUI.color = new Color(1, 1, 1, .4f); Spin(pl.rotation.eulerAngles.y, m); Icon("you", new Rect(m.x - 14, m.y - 14, 28, 28)); GUI.matrix = keep; GUI.color = Color.white; Tabs(box, top == here ? 0 : 1); }
            // legenda i skala
            float lx = pl0, ly = box.yMax + 18; var seen = new List<string> { "you" }; foreach (var u in w.uses) if (!u.gone && !u.hidden && u.icon != "caved" && !seen.Contains(u.icon) && (u.room == null || c.rooms.Contains(u.room))) seen.Add(u.icon); if (w.bouncers.Count > 0) seen.Add("bounce"); foreach (var k in c.secrets) if (!k.open && k.seen) { seen.Add("crack"); break; } foreach (var t in c.tunnels) if (t.blocked) { seen.Add("caved"); break; } if (w.water > -900) seen.Add("drop");
            foreach (var n in seen) { string q = n == "valve" && c.spec.type == CaveType.FungalHollow ? "glowing bulb" : Name(n); float tw = note.CalcSize(new GUIContent(q)).x; if (lx + tw + 36 > pr0) { lx = pl0; ly += 28; } Icon(n, new Rect(lx, ly, 24, 24)); Text(new Rect(lx + 29, ly - 2, tw + 12, 28), q, note, new Color(.96f, .92f, .84f), Back); lx += tw + 46; }
            if (AnyCash) { float tw = note.CalcSize(new GUIContent("cash")).x; if (lx + tw + 36 > pr0) { lx = pl0; ly += 28; } Dot(new Vector2(lx + 12, ly + 12), 20, 1); Text(new Rect(lx + 29, ly - 2, tw + 12, 28), "cash", note, new Color(.96f, .92f, .84f), Back); }
            ly = box.y - 26; float bar = 50 * s; Fill(new Rect(pr0 - bar, ly + 12, bar, 2), World.Hex("FFD9A0")); Fill(new Rect(pr0 - bar, ly + 7, 2, 12), World.Hex("FFD9A0")); Fill(new Rect(pr0 - 2, ly + 7, 2, 12), World.Hex("FFD9A0")); note.alignment = TextAnchor.MiddleRight; Text(new Rect(pr0 - bar - 70, ly - 2, 62, 28), "50 m", note, World.Hex("FFD9A0"), Back); note.alignment = TextAnchor.MiddleLeft;
        }
        bool Riding { get { return w.game.train && w.game.train.Aboard; } }

        // ---------- the crew ----------
        // None of them is red: red is the local player and the route
        static readonly Color[] CrewInks = { World.Hex("4DA3FF"), World.Hex("FFC928"), World.Hex("F06BD0"), World.Hex("7BE04A") };
        static readonly Color CrewBack = new Color(.07f, .055f, .045f, .9f);
        static Texture2D arrow, cross; readonly List<Rect> tags = new List<Rect>();

        /// Every other player: an arrow in their own colour with the name below. Somebody on another level is faint and says which level.
        /// here = is that point on the level the map shows, level = the name of the level a point is on. Shared with the map of the lobby (LobbyMap)
        internal static void Crew(System.Func<Vector2, Vector2> M, Rect box, Transform self, GUIStyle label, List<Rect> tags, System.Func<Vector3, bool> here, System.Func<Vector3, string> level)
        {
            var all = MineYourBusiness.Core.PlayerRegistry.All; if (all.Count < 2) return;
            if (!arrow) arrow = Sign(false); if (!cross) cross = Sign(true);
            var keep = GUI.matrix;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i]; if (!p.Body || p.Body == self) continue;
                // the colour goes by the order of ids, so it is the same on every computer and never used twice
                int rank = 0; for (int k = 0; k < all.Count; k++) if (all[k].ClientId < p.ClientId) rank++;
                var at = p.Body.position; bool near = here(at); var ink = CrewInks[rank % CrewInks.Length]; float a = near ? 1 : .65f; var m = Inside(M(new Vector2(at.x, at.z)), box);
                if (p.IsAlive) Spin(p.Body.eulerAngles.y, m); GUI.color = new Color(ink.r, ink.g, ink.b, a); GUI.DrawTexture(new Rect(m.x - 14, m.y - 14, 28, 28), p.IsAlive ? arrow : cross); GUI.matrix = keep; GUI.color = Color.white;
                Tag(m, 15, NameOf(p.ClientId) + (p.IsAlive ? "" : "  DEAD") + (near ? "" : "  " + level(at)), new Color(ink.r, ink.g, ink.b, near ? 1 : .85f), label, tags);
            }
        }
        static Vector2 Inside(Vector2 m, Rect box) { return new Vector2(Mathf.Clamp(m.x, box.x, box.xMax), Mathf.Clamp(m.y, box.y, box.yMax)); }
        /// Words on a dark plate under a sign. Signs that stand together: the plates go one under another
        static void Tag(Vector2 m, float below, string s, Color ink, GUIStyle label, List<Rect> tags)
        {
            float tw = label.CalcSize(new GUIContent(s)).x + 12; var q = new Rect(m.x - tw * .5f, m.y + below, tw, 21);
            for (int k = 0; k < tags.Count; k++) if (tags[k].Overlaps(q)) { q.y = tags[k].yMax + 1; k = -1; } tags.Add(q);
            Fill(q, CrewBack); label.normal.textColor = ink; GUI.Label(new Rect(q.x, q.y, q.width, q.height), s, label);
        }

        // ---------- cash ----------
        internal static readonly Color Gold = World.Hex("FFDC1F"); static Texture2D dot; const float Near = 20;
        class Pile { public Vector2 sum; public int n, dollars; public bool here; public string level; public Vector2 Mid { get { return sum / n; } } }
        static readonly List<Pile> piles = new List<Pile>();
        /// A yellow dot with the amount for all money that lies around or in a cart. Stacks that lie together are one dot with their sum
        internal static void Cash(System.Func<Vector2, Vector2> M, Rect box, GUIStyle label, List<Rect> tags, System.Func<Vector3, bool> here, System.Func<Vector3, string> level)
        {
            var all = MineYourBusiness.Core.CashMarks.All; piles.Clear();
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i]; if (!c.Shown) continue; var at = c.Point; bool near = here(at); string on = near ? null : level(at); var m = Inside(M(new Vector2(at.x, at.z)), box); Pile p = null;
                foreach (var o in piles) if (o.here == near && o.level == on && (o.Mid - m).sqrMagnitude < Near * Near) { p = o; break; }
                if (p == null) piles.Add(p = new Pile { here = near, level = on }); p.sum += m; p.n++; p.dollars += c.Dollars;
            }
            foreach (var p in piles) { var m = p.Mid; Dot(m, 20, p.here ? 1 : .6f); Tag(m, 11, "$" + p.dollars + (p.here ? "" : "  " + p.level), new Color(Gold.r, Gold.g, Gold.b, p.here ? 1 : .85f), label, tags); }
        }
        internal static bool AnyCash { get { return piles.Count > 0; } }
        internal static void Dot(Vector2 m, float size, float a)
        {
            if (!dot)
            {
                const int N = 48; var px = new Color32[N * N]; for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) { float x = (i + .5f) / N * 2 - 1, y = (j + .5f) / N * 2 - 1, r = Mathf.Sqrt(x * x + y * y), c = Mathf.Lerp(.06f, 1, Mathf.Clamp01(.5f - (r - .74f) * N * .5f)); px[i + j * N] = new Color(c, c, c, Mathf.Clamp01(.5f - (r - .95f) * N * .5f)); }
                dot = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "cash dot", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave }; dot.SetPixels32(px); dot.Apply(false);
            }
            GUI.color = new Color(Gold.r, Gold.g, Gold.b, a); GUI.DrawTexture(new Rect(m.x - size / 2, m.y - size / 2, size, size), dot); GUI.color = Color.white;
        }
        /// The name from the waiting room
        static string NameOf(ulong id)
        {
            var room = MineYourBusiness.Core.GameServices.Room; ulong seated; string name;
            for (int i = 0; room != null && i < CrewInks.Length; i++) if (room.Seat(i, out seated, out name) && seated == id && !string.IsNullOrEmpty(name)) return name;
            return "MINER " + (id + 1);
        }
        /// White arrow (or the cross of a dead player) with a dark edge, the colour comes from GUI.color
        static Texture2D Sign(bool dead)
        {
            const int N = 64; var px = new Color32[N * N]; Vector2[] side = { new Vector2(0, .80f), new Vector2(.58f, -.66f), new Vector2(0, -.36f) };
            for (int j = 0; j < N; j++) for (int i = 0; i < N; i++)
                {
                    float x = Mathf.Abs((i + .5f) / N * 2 - 1), y = (j + .5f) / N * 2 - 1, d;
                    if (dead) { float u = (x + Mathf.Abs(y)) * .7071f, v = Mathf.Abs(x - Mathf.Abs(y)) * .7071f; d = Mathf.Max(v - .13f, u - .74f); }
                    else
                    {
                        // the right half is enough, x is mirrored: below the edge tip-wing and above the edge wing-notch
                        Vector2 e = (side[1] - side[0]).normalized, g = (side[2] - side[1]).normalized; d = Mathf.Max(-(x - side[0].x) * e.y + (y - side[0].y) * e.x, -(x - side[1].x) * g.y + (y - side[1].y) * g.x);
                    }
                    float white = Mathf.Clamp01(.5f - (d + .02f) * N * .5f), body = Mathf.Clamp01(.5f - (d - .13f) * N * .5f), c = Mathf.Lerp(.06f, 1, white); px[i + j * N] = new Color(c, c, c, body);
                }
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "crew sign", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave }; t.SetPixels32(px); t.Apply(false); return t;
        }
        /// Zakladki pieter u gory mapy; ikona gracza stoi przy pietrze, na ktorym jestes
        void Tabs(Rect box, int here)
        {
            string[] n = { "UPPER LEVEL", "BOTTOM" }; float x = box.center.x - 150; note.alignment = TextAnchor.MiddleCenter; for (int i = 0; i < 2; i++) { bool on = i == floor; var r = new Rect(x + i * 150, box.y - 46, 142, 32); Fill(r, on ? Floor : World.Hex("4A3A2D")); Text(r, n[i], note, on ? Ink : new Color(1, 1, 1, .7f), on ? Floor : World.Hex("4A3A2D")); if (i == here) Icon("you", new Rect(r.x - 12, r.y + 3, 26, 26)); } Text(new Rect(x + 306, box.y - 46, 110, 32), "[Q] switch", note, new Color(1, 1, 1, .75f), Back); note.alignment = TextAnchor.MiddleLeft;
        }
        /// Napisy na dnie: rodzaj dna, rampy na gore i grzyby-trampoliny
        void Bottoms(System.Func<Vector2, Vector2> M)
        {
            foreach (var z in c.zones) { var m = M(new Vector2(z.pos.x, z.pos.z)); bool lake = w.water > z.floor; string s = lake ? "Lake" : z.bottom == Bottom.Abyss ? "Abyss" : z.bottom == Bottom.River ? "River" : "Lower ground"; int up = Mathf.RoundToInt(z.floor - c.station.pos.y); Text(new Rect(m.x - 120, m.y - 12, 240, 24), s + "  " + up, label, z.bottom == Bottom.Abyss && !lake ? new Color(.8f, .82f, .95f) : Ink, z.bottom == Bottom.Abyss && !lake ? Deep_ : lake ? Color.Lerp(Floor, Wet, .9f) : Floor); }
            foreach (var p in c.descents) { var q = p[p.Count - 1]; var m = M(new Vector2(q.x, q.z)); Text(new Rect(m.x - 60, m.y - 30, 120, 24), "way up", label, Ink, Floor); } foreach (var b in w.bouncers) if (Deep(b)) { var m = M(new Vector2(b.x, b.z)); Icon("bounce", new Rect(m.x - 12, m.y - 12, 24, 24)); }
        }
        static string Name(string i) { switch (i) { case "you": return "you"; case "tnt": return "dynamite"; case "hazard": return "blocked"; case "swing": return "rope"; case "ladder": return "ladder"; case "valve": return "gate valve"; case "exit": return "way out"; case "chest": return "chest"; case "bounce": return "jump cap"; case "crack": return "hollow wall"; case "caved": return "cave-in"; case "drop": return "under water"; case "star": return "treasure"; } return i; }
        void Place(Room r, System.Func<Vector2, Vector2> M, List<Rect> rects)
        {
            var ic = new List<string>(); if (r == c.station) ic.Add("train"); if (r == c.exit) ic.Add("exit"); foreach (var u in w.uses) if (u.room == r && !u.gone && !ic.Contains(u.icon)) ic.Add(u.icon); if (r == c.vault && ic.Count == 0) ic.Add("vault"); foreach (var b in w.bouncers) if (c.RoomAt(b) == r) { ic.Add("bounce"); break; }
            var m = M(new Vector2(r.pos.x, r.pos.z)); int up = Mathf.RoundToInt(r.pos.y - c.station.pos.y); string s = r.Name + (r == c.station || up == 0 ? "" : up > 0 ? "  +" + up : "  " + up); float tw = label.CalcSize(new GUIContent(s)).x, tall = ic.Count > 0 ? 44 : 20; var q = new Rect(m.x - Mathf.Max(tw, ic.Count * 25) * .5f, m.y - tall * .5f, Mathf.Max(tw, ic.Count * 25), tall);
            for (int i = 0; i < 6; i++) { bool hit = false; foreach (var o in rects) if (o.x < q.xMax && q.x < o.xMax && o.y < q.yMax && q.y < o.yMax) hit = true; if (!hit) break; q.y += (i % 2 == 0 ? 1 : -1) * (i + 1) * 13; } foreach (var o in rects) if (ic.Count == 0 && o.x < q.xMax && q.x < o.xMax && o.y < q.yMax && q.y < o.yMax) return; rects.Add(q);
            for (int i = 0; i < ic.Count; i++) Icon(ic[i], new Rect(q.center.x - ic.Count * 12.5f + i * 25, q.y, 24, 24)); Text(new Rect(q.center.x - 120, q.yMax - 21, 240, 24), s, label, Ink, r.pos.y < w.water ? Color.Lerp(Floor, Wet, .9f) : Floor);
        }
        public Texture2D Picture { get { return tex; } }
        public void Free() { if (tex) Object.Destroy(tex); foreach (var t in texs) if (t) Object.Destroy(t); }
    }
}
