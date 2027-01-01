using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Plotno z pikseli rysowane w kodzie, z wlasna mala czcionka
    public class Canvas
    {
        public readonly int W, H; public readonly Texture2D tex; readonly Color32[] px;
        const string Font = "0000000000 00005F0000 0007000700 147F147F14 242A7F2A12 2313086462 3649552250 0005030000 001C224100 0041221C00 14083E0814 08083E0808 0050300000 0808080808 0060600000 2010080402 3E5149453E 00427F4000 4261514946 2141454B31 1814127F10 2745454539 3C4A494930 0171090503 3649494936 064949291E 0036360000 0056360000 0814224100 1414141414 0041221408 0201510906 324979413E 7E1111117E 7F49494936 3E41414122 7F4141221C 7F49494941 7F09090901 3E4149497A 7F0808087F 00417F4100 2040413F01 7F08142241 7F40404040 7F020C027F 7F0408107F 3E4141413E 7F09090906 3E4151215E 7F09192946 4649494931 01017F0101 3F4040403F 1F2040201F 3F4038403F 6314081463 0708700807 6151494543";
        static byte[] glyph;
        public Canvas(string name, int w, int h, FilterMode f)
        {
            W = w; H = h; px = new Color32[w * h]; tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = name, filterMode = f, wrapMode = TextureWrapMode.Clamp };
            Glyphs();
        }
        static void Glyphs() { if (glyph != null) return; var p = Font.Split(' '); glyph = new byte[p.Length * 5]; for (int i = 0; i < p.Length; i++) for (int k = 0; k < 5; k++) glyph[i * 5 + k] = Convert.ToByte(p[i].Substring(k * 2, 2), 16); }
        /// Is the pixel of a letter lit (column 0-4, row 0-6 from the top). For letters built from geometry
        public static bool Lit(char q, int x, int y) { Glyphs(); int g = char.ToUpperInvariant(q) - 32; return g >= 0 && g * 5 < glyph.Length && (glyph[g * 5 + x] >> y & 1) != 0; }
        public void Clear(Color32 c) { for (int i = 0; i < px.Length; i++) px[i] = c; }
        /// y liczone od gory, jak na ekranie
        public void Dot(int x, int y, Color32 c) { if ((uint)x < W && (uint)y < H) px[x + (H - 1 - y) * W] = c; }
        public void Box(int x, int y, int w, int h, Color32 c) { for (int j = Mathf.Max(0, y); j < Mathf.Min(H, y + h); j++) for (int i = Mathf.Max(0, x); i < Mathf.Min(W, x + w); i++) px[i + (H - 1 - j) * W] = c; }
        public void Frame(int x, int y, int w, int h, Color32 c) { Box(x, y, w, 1, c); Box(x, y + h - 1, w, 1, c); Box(x, y, 1, h, c); Box(x + w - 1, y, 1, h, c); }
        public void Disc(float x, float y, float rx, float ry, Color32 c) { for (int j = (int)(y - ry); j <= y + ry; j++) for (int i = (int)(x - rx); i <= x + rx; i++) { float a = (i + .5f - x) / rx, b = (j + .5f - y) / ry; if (a * a + b * b <= 1) Dot(i, j, c); } }
        public void Line(float x0, float y0, float x1, float y1, Color32 c) { int n = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0))); for (int i = 0; i <= n; i++) { float k = n == 0 ? 0 : i / (float)n; Dot(Mathf.RoundToInt(Mathf.Lerp(x0, x1, k)), Mathf.RoundToInt(Mathf.Lerp(y0, y1, k)), c); } }
        public static int Wide(string s, int z = 1) { return s.Length * 6 * z - z; }
        public void Text(int x, int y, string s, Color32 c, int z = 1) { foreach (char q in s) { int g = char.ToUpperInvariant(q) - 32; if (g >= 0 && g * 5 < glyph.Length) for (int i = 0; i < 5; i++) for (int j = 0; j < 7; j++) if ((glyph[g * 5 + i] >> j & 1) != 0) Box(x + i * z, y + j * z, z, z, c); x += 6 * z; } }
        public void Mid(int y, string s, Color32 c, int z = 1) { Text((W - Wide(s, z)) / 2, y, s, c, z); }
        /// Wkleja gotowy obrazek (wiersze od dolu, jak w teksturze)
        public void Paste(int x, int y, Color32[] p, int w, int h) { for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) Dot(x + i, y + h - 1 - j, p[i + j * w]); }
        public void Send() { tex.SetPixels32(px); tex.Apply(false); }

    }
    /// Obraz na monitorze: 192 x 144 piksele. Wszystkie monitory jednego rodzaju dziela jeden obraz.
    public class Crt : Canvas
    {
        public new const int W = 192, H = 144; public readonly Material mat; public readonly List<Transform> at = new List<Transform>(); public float next; public Action<Crt, float> draw;
        public Crt(string name, Action<Crt, float> d) : base("Ekran " + name, W, H, FilterMode.Bilinear) { draw = d; mat = Props.New("Screen", tex); }
        /// Wypukla szyba w miejscu znacznika z Blendera: crt:rodzaj:szerokosc:wysokosc:wypuklosc
        public void Glass(GameObject g, float w, float h, float bulge)
        {
            const int N = 10; var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int j = 0; j <= N; j++) for (int i = 0; i <= N; i++) { float a = i * 2f / N - 1, b = j * 2f / N - 1; v.Add(new Vector3(a * w / 2, b * h / 2, -bulge * (1 - a * a * .5f - b * b * .5f))); n.Add(new Vector3(a * bulge * 2 / w, b * bulge * 2 / h, -1).normalized); uv.Add(new Vector2(i / (float)N, j / (float)N)); }
            for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) { int q = j * (N + 1) + i; t.Add(q); t.Add(q + N + 1); t.Add(q + 1); t.Add(q + 1); t.Add(q + N + 1); t.Add(q + N + 2); }
            g.GetComponent<MeshFilter>().sharedMesh = Props.Build("Szyba ekranu", v, n, uv, t.ToArray()); var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; at.Add(g.transform);
        }
        public void Free() { UnityEngine.Object.Destroy(tex); UnityEngine.Object.Destroy(mat); }
    }

    /// Co widac na ekranach. Na komputerze z peronu wybiera sie jaskinie: kamera podjezdza do szyby, a menu jest na samym ekranie.
    public class Screens : MonoBehaviour
    {
        public Game game; public int pick; float zoom, full, picked; Board board; Vector2 mouse; Vector3 p0; Quaternion q0; readonly Dictionary<string, Crt> all = new Dictionary<string, Crt>(); Transform desk, seat;
        /// Garderoba: otwarta albo nie, i ekran, przy ktorym stoi gracz
        public bool dress; public Wardrobe closet; bool suit; Transform front;
        public float Full { get { return full; } }
        public List<Transform> Closets { get { return all.ContainsKey("skin") ? all["skin"].at : new List<Transform>(); } }
        static Color32 C(int hex, float k = 1) { return new Color32((byte)((hex >> 16 & 255) * k), (byte)((hex >> 8 & 255) * k), (byte)((hex & 255) * k), 255); }
        static readonly Color32 Amber = C(0xFFA83C), Dim = C(0x8A5520), Deep = C(0x2A1708), Pick = C(0x6B3A10), Back = C(0x0B0704), Pale = C(0xFFE2B0), Red = C(0xFF5030), Mint = C(0x6FE0AE), MintD = C(0x2F7059), MintB = C(0x050D0A);

        public void Tag(GameObject g, string[] a)
        {
            Crt c; if (!all.TryGetValue(a[1], out c)) all[a[1]] = c = new Crt(a[1], a[1] == "train" ? (Action<Crt, float>)Train_ : a[1] == "skin" ? (Action<Crt, float>)Skin : a[1] == "shop" ? (Action<Crt, float>)Shop : Pc);
            Func<int, float> f = i => float.Parse(a[i], System.Globalization.CultureInfo.InvariantCulture); c.Glass(g, f(2), f(3), f(4)); if (a[1] == "train") desk = g.transform; c.draw(c, 0); c.Send();
        }
        void OnDestroy() { foreach (var c in all.Values) c.Free(); if (board != null) board.Free(); }
        void Update()
        {
            // rysowany jest tylko ekran, ktory gracz ma szanse zobaczyc
            var eye = game.player.cam.transform.position; float t = Time.time; foreach (var c in all.Values) { if (t < c.next) continue; float d = 1e9f; bool seen = false; foreach (var x in c.at) { d = Mathf.Min(d, (x.position - eye).sqrMagnitude); seen |= Gfx.Sees(x.position, 1); } if (!seen) continue; if (d > 900) { c.next = t + .5f; continue; } c.next = t + (d < 36 ? .066f : .2f); c.draw(c, t); c.Send(); }
        }
        // ---------- garderoba ----------
        /// Czy gracz stoi przed komputerem w kwaterze i na niego patrzy
        public bool Near()
        {
            front = null; if (!closet || full > 0 || zoom > 0) return false; var p = game.player.transform.position; var look = game.player.cam.transform.forward; foreach (var s in Closets) { var f = s.forward; f.y = 0; f.Normalize(); var d = p - (s.position - f * 1.15f); float up = d.y; d.y = 0; if (d.sqrMagnitude < 1.2f && up < 0 && up > -2.6f && Vector3.Dot(look, s.forward) > .55f) front = s; } return front;
        }
        public void Dress() { if (!front) return; seat = front; suit = dress = true; closet.Open(); closet.page.done = Leave; }
        public void Leave() { dress = false; closet.Close(game.lobby.body); }
        /// Wybor na komputerze: W/S, 1-3, mysz. Zwraca numer jaskini, gdy gracz zamawia pociag, inaczej -1
        public int Keys()
        {
            int was = pick, n = Inp.Num; if (n > 0) pick = n - 1; if (Inp.Up) pick = (pick + 2) % 3; if (Inp.Down) pick = (pick + 1) % 3; int go = full > .9f && (Inp.Use || Inp.Enter) ? pick : -1;
            if (board != null && full > .9f) { var m = Inp.Point; int hit = board.Hit(m); if (hit >= 0 && hit < 3 && ((m - mouse).sqrMagnitude > 1 || Inp.Click)) pick = hit; if (Inp.Click && hit == 3) go = pick; mouse = m; } if (pick != was) picked = Time.time; return go;
        }
        /// Cyfrowe menu na caly ekran. true = zaslania gre, reszty napisow nie trzeba rysowac
        public bool Gui(float w, float h) { if (full <= 0) return false; if (suit) { closet.Draw(w, h, full, Time.time); return true; } if (board == null) return false; board.Draw(w, h, full, pick, Time.time - picked, Time.time, game); return true; }
        void LateUpdate()
        {
            var pl = game.player; if (!desk || game.world || game.busy) { if (dress) Leave(); zoom = full = 0; return; }
            if (dress && full > .9f) { if (Inp.Esc || Inp.Use || Inp.Enter) Leave(); else closet.Keys(); }
            bool on = game.menu || dress; if (!on && zoom <= 0) { suit = false; return; } if (game.menu) suit = false; var to = suit ? seat : desk; if (!suit && board == null) board = new Board();
            float was = full; full = Mathf.MoveTowards(full, on && zoom >= 1 ? 1 : 0, Time.deltaTime * (on ? 2.2f : 4)); if (was <= 0 && full > 0) { picked = Time.time; mouse = Inp.Point; Game.Lock(false); } if (was > 0 && full <= 0) Game.Lock(true); var c = pl.cam.transform;
            if (zoom <= 0) { p0 = c.localPosition; q0 = c.localRotation; } zoom = Mathf.MoveTowards(zoom, on || full > 0 ? 1 : 0, Time.deltaTime * 2.4f); pl.locked = true; float k = zoom * zoom * (3 - 2 * zoom);
            c.position = Vector3.Lerp(c.parent.TransformPoint(p0), to.position - to.forward * .74f, k); c.rotation = Quaternion.Slerp(c.parent.rotation * q0, Quaternion.LookRotation(to.forward, to.up), k); if (zoom <= 0) { c.localPosition = p0; c.localRotation = q0; pl.locked = false; }
        }

        // ---------- peron ----------
        static readonly string[] Info = { "CAVE-INS. POWER CUTS.", "GIANT MUSHROOMS. SPORES.", "RISING WATER. NO WAY BACK." };
        void Train_(Crt c, float t)
        {
            c.Clear(Back); var tr = game.train; bool blink = Mathf.Repeat(t, 1) < .55f; c.Box(0, 0, Crt.W, 17, Deep); c.Text(16, 6, "DEBT HOLE TRANSIT", Amber); string clock = ((int)(t / 60) % 24).ToString("00") + (blink ? ":" : " ") + ((int)t % 60).ToString("00"); c.Text(Crt.W - 16 - Crt.Wide(clock), 6, clock, Dim);
            var st = tr ? tr.stage : Train.Stage.Away;
            if (game.menu)
            {
                string wait = (tr ? (int)tr.WaitTime : (int)Train.Wait) + " S WAIT"; c.Text(8, 22, "WHERE TO?", Pale); c.Text(Crt.W - 8 - Crt.Wide(wait), 22, wait, Dim);
                // network mode: a cave that sells no tickets yet shows the day it opens
                for (int i = 0; i < 3; i++) { int y = 32 + i * 32; bool s = i == pick, shut = tr && !tr.CanOrder((CaveType)i); if (s) c.Box(5, y, Crt.W - 10, 29, shut ? Deep : Pick); c.Frame(5, y, Crt.W - 10, 29, s ? Pale : Dim); var ink = shut ? Dim : s ? Pale : Amber; Icon(c, i, 20, y + 14, ink, t, s); c.Text(38, y + 5, (i + 1) + " " + CaveSpec.Get((CaveType)i).title, ink); if (tr && game.Net) { int fare = tr.Fare((CaveType)i); string f = Train.Price(fare); c.Text(Crt.W - 12 - Crt.Wide(f), y + 5, f, !shut && s && !tr.CanPay((CaveType)i) ? Red : ink); } c.Text(38, y + 17, shut ? Train.Opens(tr.OpensOn((CaveType)i)) : Info[i], shut ? Red : s ? Amber : Dim); }
                c.Mid(132, "W/S CHOOSE   E GO   ESC BACK", Dim); return;
            }
            if (st == Train.Stage.Ordered || st == Train.Stage.Coming)
            {
                string n = CaveSpec.Get(tr.goal).title; c.Mid(24, "TRAIN TO", Dim); c.Mid(35, n, Pale); int left = Mathf.CeilToInt(Mathf.Max(0, tr.timer)); c.Mid(52, left.ToString("00"), left < 5 && blink ? Pale : Amber, 6);
                float k = Mathf.Clamp01(1 - tr.timer / tr.WaitTime); Route(c, 112, k, t); c.Mid(130, left < 5 ? "STAND BACK FROM THE EDGE" : "ON ITS WAY", left < 5 ? Red : Dim); return;
            }
            if (st == Train.Stage.Open && tr.hasGoal) { c.Mid(34, "ALL ABOARD", blink ? Pale : Amber, 2); c.Mid(60, CaveSpec.Get(tr.goal).title, Dim); Cars(c, 20, 96, t, false); c.Box(0, 100, Crt.W, 1, Dim); c.Mid(116, "DOORS CLOSE IN " + Mathf.CeilToInt(Mathf.Max(0, tr.BoardTime - tr.inside)) + " S", Red); return; }
            if (st == Train.Stage.Closing || st == Train.Stage.Leaving) { c.Mid(40, "DEPARTED", Amber, 2); Cars(c, 20 - (int)Mathf.Repeat(t * 40, 60), 92, t, true); c.Box(0, 96, Crt.W, 1, Dim); c.Mid(116, "TRY NOT TO DIE", Dim); return; }
            if (st == Train.Stage.Arriving || st == Train.Stage.Open) { c.Mid(40, "WELCOME HOME", Pale, 2); Cars(c, 20, 92, t, false); c.Box(0, 96, Crt.W, 1, Dim); c.Mid(116, blink ? "PRESS E TO GO AGAIN" : "", Amber); return; }
            // nic nie jedzie: mapa linii i przejezdzajacy pociag
            c.Mid(24, "NO TRAIN ON PLATFORM", Dim); for (int i = 0; i < 3; i++) { int x = 34 + i * 62; c.Line(96, 92, x, 58, Dim); Icon(c, i, x, 48, Amber, t); } c.Disc(96, 92, 4, 4, Pale); c.Disc(96, 92, 2, 2, Back); float u = Mathf.Repeat(t * .22f, 3); int l = (int)u; float w = Mathf.PingPong((u - l) * 2, 1); c.Disc(Mathf.Lerp(96, 34 + l * 62, w), Mathf.Lerp(92, 58, w), 2.4f, 2.4f, Red); c.Mid(101, "DEBT HOLE", Dim);
            if (blink) c.Box(38, 116, 116, 15, Amber); else c.Frame(38, 116, 116, 15, Amber); c.Mid(120, "PRESS E TO CALL", blink ? Back : Amber);
        }
        static void Route(Crt c, int y, float k, float t) { c.Box(14, y, 164, 1, Dim); for (int i = 0; i <= 8; i++) c.Box(14 + i * 20, y - 2, 1, 5, Dim); c.Disc(176, y, 4, 4, Amber); int x = (int)Mathf.Lerp(16, 160, k); c.Box(x, y - 5, 12, 5, Pale); c.Box(x + 12, y - 4, 2, 4, Pale); c.Box(x + 14, y - 3, (int)(3 + 2 * Mathf.Sin(t * 9)), 1, Red); }
        static void Cars(Crt c, int x, int y, float t, bool go) { for (int i = 0; i < 4; i++) { int a = x + i * 40, b = go ? (int)(Mathf.Sin(t * 14 + i * 2) * 1.2f) : 0; c.Box(a, y - 19 + b, 37, 15, Amber); c.Box(a, y - 21 + b, 37, 2, Dim); for (int k = 0; k < 3; k++) c.Box(a + 4 + k * 11, y - 16 + b, 8, 6, k == 1 && !go ? Pale : Back); c.Box(a + 5, y - 4, 5, 5, Dim); c.Box(a + 26, y - 4, 5, 5, Dim); if (i < 3) c.Box(a + 37, y - 9 + b, 3, 2, Dim); } }
        static void Icon(Crt c, int i, int x, int y, Color32 k, float t, bool dark = false)
        {
            if (i == 0) { for (int a = -7; a <= 7; a++) c.Box(x + a, y - 7 + a * a / 12, 1, 3, k); for (int a = 0; a < 15; a++) c.Box(x - 1, y - 6 + a, 2, 1, k); }
            else if (i == 1) { c.Disc(x, y - 1, 8, 6, k); c.Box(x - 9, y, 19, 8, dark ? Pick : Back); c.Box(x - 2, y, 4, 8, k); }
            else for (int r = 0; r < 3; r++) for (int a = -8; a <= 8; a++) c.Box(x + a, y - 5 + r * 5 + Mathf.RoundToInt(Mathf.Sin(a * .75f + t * 3 + r) * 1.5f), 1, 2, k);
        }

        // ---------- stroje ----------
        static readonly int[] Suit = { 0xC98A2C, 0x4F7D8E, 0x8E3B30, 0x5E7A46, 0x7A5A8A }, Hat = { 0xE0A83A, 0xD86A2C, 0xB8B4A6, 0xC4483A, 0x4FA08E };
        void Skin(Crt c, float t)
        {
            c.Clear(MintB); c.Box(0, 0, Crt.W, 17, C(0x0E2A20)); c.Text(16, 6, "WARDROBE", Mint); int s = (int)(t / 5) % 5; string n = "OUTFIT " + (s + 1) + "/5"; c.Text(Crt.W - 16 - Crt.Wide(n), 6, n, MintD); for (int i = 0; i < 9; i++) c.Line(96, 100, i * 24, 143, MintD); for (int i = 0; i < 4; i++) c.Box(0, 108 + i * i * 3 + i * 3, Crt.W, 1, MintD);
            // gornik gracza z garderoby obraca sie w miejscu; rysunek zastepczy, zanim zrobia sie miniatury
            var pic = closet ? closet.turn[(int)Mathf.Repeat(t * 5, Wardrobe.Turns)] : null; if (pic != null) { MyLook(c, pic, t); return; }
            float a = t * 1.4f, w = Mathf.Abs(Mathf.Cos(a)) * .55f + .45f; bool front = Mathf.Cos(a) > 0; int face = (int)(Mathf.Sin(a) * 7); Color32 u = C(Suit[s]), u2 = C(Suit[s], .62f), h = C(Hat[s]), h2 = C(Hat[s], .65f), skin = C(0xD9A070), boot = C(0x3A2A20); int m = 96, y = 26 + (int)(Mathf.Sin(t * 2) * 1.2f); Action<float, int, float, int, Color32> B = (x, yy, ww, hh, q) => c.Box(m + Mathf.RoundToInt(x * w - ww * w / 2), yy, Mathf.Max(2, Mathf.RoundToInt(ww * w)), hh, q);
            c.Disc(96, 121, 27, 6, C(0x14382B)); B(-8, 92, 12, 24, u2); B(8, 92, 12, 24, u); B(-8, 112, 14, 8, boot); B(8, 112, 14, 8, boot); B(0, 56, 34, 38, u); B(0, 86, 34, 4, boot); B(-21, 58, 8, 28, u2); B(21, 58, 8, 28, u2); B(-21, 86, 8, 6, skin); B(21, 86, 8, 6, skin); if (front) { B(-9, 56, 4, 30, C(0xCFC4AC)); B(9, 56, 4, 30, C(0xCFC4AC)); } else B(0, 60, 24, 22, boot);
            c.Disc(96, y + 20, 14, 13, skin); if (front) { c.Box(96 + face - 6, y + 17, 3, 4, Back); c.Box(96 + face + 4, y + 17, 3, 4, Back); c.Disc(96 + face, y + 28, 9, 6, C(0x7A4A2C)); } else c.Disc(96, y + 22, 13, 11, C(0x7A4A2C)); c.Disc(96, y + 9, 16, 10, h); c.Box(78, y + 11, 37, 4, h2); if (front) { c.Disc(96 + face, y + 5, 4, 4, C(0xFFF2C8)); }
            for (int i = 0; i < 5; i++) { int yy = 30 + i * 17; c.Box(12, yy, 12, 12, C(Suit[i])); c.Box(12, yy, 12, 4, C(Hat[i])); if (i == s) c.Frame(9, yy - 3, 18, 18, Mint); } c.Text(142, 40, "HAT", MintD); c.Text(142, 50, "HARD", Mint); c.Text(142, 68, "LUCK", MintD); c.Text(142, 78, "LOW", Mint); c.Text(142, 96, "SMELL", MintD); c.Text(142, 106, "YES", Mint);
        }

        void MyLook(Crt c, Color32[] pic, float t)
        {
            c.Box(0, 0, Crt.W, 17, C(0x0E2A20)); c.Text(16, 6, "WARDROBE", Mint); c.Text(Crt.W - 16 - Crt.Wide("CREW FILE"), 6, "CREW FILE", MintD); c.Paste((Crt.W - Wardrobe.TW) / 2, 20, pic, Wardrobe.TW, Wardrobe.TH);
            c.Text(12, 40, "HAT", MintD); c.Text(12, 50, "HARD", Mint); c.Text(12, 68, "LUCK", MintD); c.Text(12, 78, "LOW", Mint); c.Text(142, 40, "SMELL", MintD); c.Text(142, 50, "YES", Mint); c.Text(142, 68, "PAY", MintD); c.Text(142, 78, "SOON", Mint);
            if (Mathf.Repeat(t, 1) < .55f) { c.Box(28, 126, 136, 14, Mint); c.Mid(130, "E - CHANGE YOUR LOOK", MintB); } else { c.Frame(28, 126, 136, 14, Mint); c.Mid(130, "E - CHANGE YOUR LOOK", Mint); }
        }

        // ---------- monitor w pokoju: wygaszacz z kaczka, co jakis czas poczta ----------
        void Pc(Crt c, float t)
        {
            float q = Mathf.Repeat(t, 40); if (q > 26)
            {
                c.Clear(MintB); c.Text(14, 8, "INBOX (1)", Mint); c.Box(8, 18, 176, 1, MintD); string[] s = { "FROM: GARY", "", "WHO ATE MY SANDWICH?", "IT HAD MY NAME ON IT.", "", "THIS IS NOT OVER.", "", "- GARY" }; int left = (int)((q - 26) * 18); for (int i = 0; i < s.Length; i++) { int n = Mathf.Clamp(left, 0, s[i].Length); c.Text(8, 26 + i * 12, s[i].Substring(0, n), i == 0 ? MintD : Mint); if (left <= s[i].Length) { if (left >= 0) c.Box(8 + n * 6, 26 + i * 12, 5, 7, Mint); break; } left -= s[i].Length; } return;
            }
            c.Clear(C(0x04070B)); for (int i = 0; i < 40; i++) c.Dot((int)Mathf.Repeat(i * 53 - t * (4 + i % 3 * 5), Crt.W), i * 37 % Crt.H, C(0x5A6E88, .4f + .3f * (i % 3))); int x = (int)Mathf.PingPong(t * 23, Crt.W - 46), y = (int)Mathf.PingPong(t * 17, Crt.H - 40); Duck(c, x, y, Mathf.Repeat(t * 23, 2 * (Crt.W - 46)) < Crt.W - 46);
        }
        static void Duck(Crt c, int x, int y, bool r) { Color32 b = C(0xF0B838), d = C(0xB07A20), h = C(0xC8482E); Func<float, float> X = a => x + (r ? a : 46 - a); c.Disc(X(19), y + 28, 18, 11, b); c.Disc(X(16), y + 27, 9, 6, d); c.Disc(X(33), y + 15, 10, 9, b); c.Disc(X(43), y + 17, 5, 2.4f, C(0xE07028)); c.Disc(X(36), y + 14, 1.8f, 2, Back); c.Disc(X(33), y + 7, 10, 6, h); c.Box((int)X(33) - 11, y + 9, 23, 2, C(0x6A2418)); c.Disc(X(39), y + 5, 3, 3, C(0xFFF2C8)); }

        // ---------- warsztat: obracajacy sie rysunek wiertla ----------
        void Shop(Crt c, float t)
        {
            c.Clear(MintB); c.Text(16, 6, "DRILL MK.2", Mint); c.Box(8, 16, 176, 1, MintD); var p = new List<Vector2>(); const int S = 8; float a = t * .9f; for (int r = 0; r < 5; r++) for (int i = 0; i < S; i++) { float R = new[] { 30, 34, 27, 15, 1 }[r], z = new[] { -34, -20, 2, 26, 44 }[r], b = a + i * Mathf.PI * 2 / S + r * .35f; float X = z, Y = R * Mathf.Cos(b), Z = R * Mathf.Sin(b); float cs = Mathf.Cos(.5f), sn = Mathf.Sin(.5f); p.Add(new Vector2(70 + X * cs - Z * sn, 78 + Y + (X * sn + Z * cs) * .25f)); }
            for (int r = 0; r < 5; r++) for (int i = 0; i < S; i++) { var A = p[r * S + i]; var B = p[r * S + (i + 1) % S]; c.Line(A.x, A.y, B.x, B.y, r < 2 ? MintD : Mint); if (r < 4) { var D = p[r * S + S + i]; c.Line(A.x, A.y, D.x, D.y, MintD); } }
            string[] n = { "SPEED", "HEAT", "NOISE" }; float[] v = { .62f + .1f * Mathf.Sin(t * 1.3f), .45f + .2f * Mathf.Sin(t * .7f), .93f + .06f * Mathf.Sin(t * 9) }; for (int i = 0; i < 3; i++) { c.Text(134, 36 + i * 26, n[i], MintD); c.Frame(134, 46 + i * 26, 50, 8, MintD); c.Box(136, 48 + i * 26, (int)(46 * v[i]), 4, v[i] > .9f ? Red : Mint); } c.Text(16, 128, Mathf.Repeat(t, 6) < 3 ? "WARRANTY: NO" : "STATUS: PROBABLY FINE", Mint);
        }
    }
}
