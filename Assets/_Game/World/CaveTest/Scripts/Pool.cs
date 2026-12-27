using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Bilard bez grafiki: ruch bil i zasady osemki. Nie zna sceny ani klawiszy, wiec w multiplayerze moze go liczyc sam host.
    /// Gracz wysyla tylko Shot, a host odsyla stan stolu (Pack, Unpack).
    /// Uklad: x wzdluz stolu, y w poprzek, srodek stolu w zerze, metry. Wymiary musza pasowac do modelu (parlor_models.py).
    public class Pool
    {
        public const float A = 1.465f, B = .75f, R = .035f, Mouth = .11f, Side = .078f, Back = .05f;
        /// Najmocniejsze uderzenie (m/s) i jeden krok liczenia ruchu (s)
        public const float Top = 7.5f, Step = 1 / 480f;
        const float Grip = 2.2f, Roll = .20f, Bounce = .94f, Cushion = .74f;
        public enum Phase { Aim, Place, Rolling, Over }
        public enum Sound { Hit, Rail, Pocket }
        public struct Ball { public Vector2 p, v, w; public bool sunk; public int hole; }
        /// angle w radianach (0 = wzdluz +x), power 0-1, spin od -1 (cofka) do 1 (dokretka)
        public struct Shot { public float angle, power, spin; }

        public readonly Ball[] balls = new Ball[16]; public Phase phase; public int turn, winner = -1; public bool open = true, broken; public string news = "";
        /// Ktora druzyna gra pelnymi (1-7); licza sie tylko, gdy open = false
        public int solids; public Action<Sound, Vector2, float> heard;
        int first = -1; readonly List<int> down = new List<int>(); float left; readonly System.Random dice;

        struct Seg { public Vector2 a, b; } static readonly Seg[] rails = Rails();
        public static readonly Vector3[] Holes = { new Vector3(-A - .01f, -B - .01f, .080f), new Vector3(A + .01f, -B - .01f, .080f), new Vector3(-A - .01f, B + .01f, .080f), new Vector3(A + .01f, B + .01f, .080f), new Vector3(0, -B - .045f, .074f), new Vector3(0, B + .045f, .074f) };

        public Pool(int seed) { dice = new System.Random(seed); Rack(); }
        static Seg[] Rails()
        {
            var l = new List<Seg>(); for (int s = -1; s <= 1; s += 2)
            {
                Action<Vector2[]> add = q => { for (int i = 0; i + 1 < q.Length; i++) l.Add(new Seg { a = q[i], b = q[i + 1] }); };
                for (int t = -1; t <= 1; t += 2) add(new[] { new Vector2(s * (Side - .01f), t * (B + Back)), new Vector2(s * Side, t * B), new Vector2(s * (A - Mouth), t * B), new Vector2(s * (A - Mouth + Back), t * (B + Back)) });
                add(new[] { new Vector2(s * (A + Back), -B + Mouth - Back), new Vector2(s * A, -B + Mouth), new Vector2(s * A, B - Mouth), new Vector2(s * (A + Back), B - Mouth + Back) });
            }
            return l.ToArray();
        }

        // ---------- ustawienie ----------
        /// Nowa partia: osemka w srodku trojkata, w tylnych rogach jedna pelna i jedna polowka
        public void Rack()
        {
            var o = new List<int>(); for (int i = 1; i < 16; i++) if (i != 8) o.Add(i); for (int i = o.Count - 1; i > 0; i--) { int j = dice.Next(i + 1), x = o[i]; o[i] = o[j]; o[j] = x; }
            o.Insert(4, 8); if (Solid(o[10]) == Solid(o[14])) for (int i = 0; i < 15; i++) if (i != 4 && i != 10 && Solid(o[i]) != Solid(o[14])) { int x = o[14]; o[14] = o[i]; o[i] = x; break; }
            int n = 0; for (int r = 0; r < 5; r++) for (int k = 0; k <= r; k++) balls[o[n++]] = new Ball { p = new Vector2(A / 2 + r * R * 1.745f, (k - r / 2f) * R * 2.012f) };
            balls[0] = new Ball { p = new Vector2(-A / 2, 0) }; phase = Phase.Aim; winner = -1; open = true; broken = false; news = ""; left = 0; down.Clear();
        }
        public static bool Solid(int i) { return i > 0 && i < 8; }
        /// Bile, ktore druzyna ma jeszcze wbic (bez osemki)
        public int Rest(int team) { int n = 0; for (int i = 1; i < 16; i++) if (i != 8 && !balls[i].sunk && Solid(i) == (team == solids)) n++; return n; }
        public bool Mine(int i, int team) { if (i == 8) return !open && Rest(team) == 0; return open || Solid(i) == (team == solids); }

        /// Biala bila w rece: kladzie ja w poblizu p. false = nie ma tam miejsca
        public bool Put(Vector2 p, bool drop)
        {
            if (phase != Phase.Place) return false; p = Clamp(p); balls[0] = new Ball { p = p }; if (!Free(p, 0)) return false; if (drop) phase = Phase.Aim; return true;
        }
        static Vector2 Clamp(Vector2 p) { float x = A - R * 1.6f, y = B - R * 1.6f; return new Vector2(Mathf.Clamp(p.x, -x, x), Mathf.Clamp(p.y, -y, y)); }
        bool Free(Vector2 p, int me) { for (int i = 0; i < 16; i++) if (i != me && !balls[i].sunk && (balls[i].p - p).sqrMagnitude < 4.1f * R * R) return false; return true; }

        // ---------- uderzenie ----------
        public bool Shoot(Shot s)
        {
            if (phase != Phase.Aim || !(s.power > .01f) || float.IsNaN(s.angle) || float.IsInfinity(s.angle)) return false; var d = new Vector2(Mathf.Cos(s.angle), Mathf.Sin(s.angle)); float v = Mathf.Clamp01(s.power) * Top;
            // uderzenie w srodek sunie, wysokie od razu sie toczy, niskie kreci sie do tylu
            balls[0].v = d * v; balls[0].w = d * (v * Mathf.Clamp(s.spin, -1, 1) * .95f); first = -1; down.Clear(); left = 0; news = ""; phase = Phase.Rolling; return true;
        }
        /// Przesuwa bile o dt sekund. Nic nie robi, gdy wszystkie stoja
        public void Tick(float dt) { if (phase != Phase.Rolling) return; left = Mathf.Min(left + dt, .1f); while (left >= Step && phase == Phase.Rolling) { left -= Step; if (!Move()) Judge(); } }
        bool Move()
        {
            bool any = false; for (int i = 0; i < 16; i++)
            {
                if (balls[i].sunk) continue; var b = balls[i]; if (b.v.x == 0 && b.v.y == 0 && b.w.x == 0 && b.w.y == 0) continue; any = true;
                // poslizg miedzy bila a suknem wyrownuje predkosc i obrot, potem bila sie toczy i zwalnia
                var s = b.v - b.w; float k = s.magnitude, g = Grip * Step; if (k > g * 3.5f) { s *= g / k; b.v -= s; b.w += s * 2.5f; } else { var m = b.v * (5 / 7f) + b.w * (2 / 7f); float q = m.magnitude, f = Roll * Step * (1 + q * .35f); b.v = b.w = q <= f + .004f ? Vector2.zero : m * ((q - f) / q); }
                b.p += b.v * Step; balls[i] = b;
            }
            if (!any) return false;
            for (int i = 0; i < 16; i++)
            {
                if (balls[i].sunk) continue; for (int j = i + 1; j < 16; j++)
                {
                    if (balls[j].sunk) continue; var d = balls[j].p - balls[i].p; float q = d.sqrMagnitude; if (q >= 4 * R * R || q < 1e-12f) continue; q = Mathf.Sqrt(q); d *= 1 / q; float over = (2 * R - q) / 2; balls[i].p -= d * over; balls[j].p += d * over;
                    float v = Vector2.Dot(balls[i].v - balls[j].v, d); if (v <= 0) continue; var u = d * (v * (1 + Bounce) / 2); balls[i].v -= u; balls[j].v += u; if (i == 0 && first < 0) first = j; Hear(Sound.Hit, balls[i].p + d * R, v / Top);
                }
            }
            for (int i = 0; i < 16; i++)
            {
                if (balls[i].sunk) continue; var b = balls[i]; float ax = Mathf.Abs(b.p.x), ay = Mathf.Abs(b.p.y); if (ax < A - R && ay < B - R) continue; bool sunk = false;
                for (int h = 0; h < 6; h++) { float x = b.p.x - Holes[h].x, y = b.p.y - Holes[h].y; if (x * x + y * y < Holes[h].z * Holes[h].z) { Hear(Sound.Pocket, b.p, b.v.magnitude / Top); b.sunk = sunk = true; b.hole = h; b.v = b.w = Vector2.zero; down.Add(i); break; } }
                if (!sunk) foreach (var r in rails)
                {
                    var e = r.b - r.a; float k = Mathf.Clamp01(Vector2.Dot(b.p - r.a, e) / e.sqrMagnitude); var n = b.p - (r.a + e * k); float q = n.magnitude; if (q >= R || q < 1e-6f) continue; n *= 1 / q; b.p += n * (R - q);
                    float v = Vector2.Dot(b.v, n); if (v >= 0) continue; b.v -= n * (v * (1 + Cushion)); b.v *= .985f; float w = Vector2.Dot(b.w, n); b.w -= n * (w * 1.35f); Hear(Sound.Rail, b.p, -v / Top);
                }
                // zabezpieczenie: nic nie ma prawa wyleciec poza stol
                if (!b.sunk && (Mathf.Abs(b.p.x) > A + .12f || Mathf.Abs(b.p.y) > B + .12f)) { b.p = Clamp(b.p); b.v = b.w = Vector2.zero; } balls[i] = b;
            }
            return true;
        }
        void Hear(Sound s, Vector2 p, float k) { if (heard != null && k > .004f) heard(s, p, Mathf.Clamp01(k)); }

        // ---------- sedzia ----------
        /// Uproszczona osemka: bez zapowiadania luz i bez obowiazku dojscia do bandy
        void Judge()
        {
            int foe = 1 - turn; bool cue = down.Contains(0), black = down.Contains(8), start = !broken; broken = true;
            // czy przed uderzeniem druzyna miala juz tylko czarna
            int had = 0; if (!open) for (int i = 1; i < 16; i++) if (i != 8 && Solid(i) == (turn == solids) && (!balls[i].sunk || down.Contains(i))) had++; bool last = !open && had == 0;
            string foul = cue ? "Scratch!" : first < 0 ? "Missed everything." : first == 8 && !last && !start ? "Hit the 8 first." : !open && first != 8 && Solid(first) != (turn == solids) ? "Wrong ball first." : last && first != 8 ? "Hit the 8 first, nothing else." : null;
            if (black && start) { Spot(); black = false; news = "8 on the break. It goes back."; }
            if (black) { winner = last && foul == null ? turn : foe; phase = Phase.Over; news = winner == turn ? "Black ball down. Clean." : last ? foul + " And the 8 went in." : "The 8 went in too early."; return; }
            bool good = false; if (foul == null) foreach (int i in down) { if (i == 0 || i == 8) continue; if (open && !start) { open = false; solids = Solid(i) ? turn : foe; news = Name(turn) + " plays " + (Solid(i) ? "solids" : "stripes") + "."; } if (open || Solid(i) == (turn == solids)) good = true; }
            if (foul != null) { turn = foe; news = foul + " Ball in hand."; phase = Phase.Place; if (cue) balls[0] = new Ball { p = Near(new Vector2(-A / 2, 0), 0) }; return; }
            if (!good) turn = foe; phase = Phase.Aim;
        }
        public static string Name(int team) { return "Player " + (team + 1); }
        Vector2 Near(Vector2 p, int me) { for (int i = 0; i < 400; i++) { float a = i * 2.4f, r = R * .5f * Mathf.Sqrt(i); var q = Clamp(p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r); if (Free(q, me)) return q; } return p; }
        void Spot() { balls[8] = new Ball { p = Near(new Vector2(A / 2, 0), 8) }; }

        // ---------- linia celowania ----------
        /// Dokad doleci biala bila: srodek bili w chwili pierwszego zderzenia. Zwraca numer trafionej bili albo -1
        public int Trace(float angle, out Vector2 end)
        {
            var p = balls[0].p; var d = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)); int hit = -1; float t = 9;
            if (d.x != 0) t = Mathf.Min(t, ((d.x > 0 ? A - R : R - A) - p.x) / d.x); if (d.y != 0) t = Mathf.Min(t, ((d.y > 0 ? B - R : R - B) - p.y) / d.y); t = Mathf.Max(0, t);
            for (int i = 1; i < 16; i++) { if (balls[i].sunk) continue; var o = balls[i].p - p; float a = Vector2.Dot(o, d), q = 4 * R * R - (o.sqrMagnitude - a * a); if (a <= 0 || q <= 0) continue; float k = a - Mathf.Sqrt(q); if (k < t) { t = Mathf.Max(0, k); hit = i; } }
            end = p + d * t; return hit;
        }

        // ---------- stan dla innych graczy ----------
        const int Size = 5 + 16 * 5;
        /// Caly stol w 85 bajtach: pozycje z dokladnoscia do 0,06 mm
        public byte[] Pack()
        {
            var b = new byte[Size]; b[0] = (byte)phase; b[1] = (byte)turn; b[2] = (byte)(winner + 1); b[3] = (byte)((open ? 1 : 0) | (broken ? 2 : 0)); b[4] = (byte)solids;
            for (int i = 0, k = 5; i < 16; i++, k += 5) { int x = Mathf.RoundToInt((balls[i].p.x + 2) * 16000), y = Mathf.RoundToInt((balls[i].p.y + 2) * 16000); b[k] = (byte)x; b[k + 1] = (byte)(x >> 8); b[k + 2] = (byte)y; b[k + 3] = (byte)(y >> 8); b[k + 4] = (byte)(balls[i].sunk ? 1 + balls[i].hole : 0); }
            return b;
        }
        public bool Unpack(byte[] b)
        {
            if (b == null || b.Length != Size || b[0] > 3 || b[1] > 1 || b[2] > 2 || b[4] > 1) return false; phase = (Phase)b[0]; turn = b[1]; winner = b[2] - 1; open = (b[3] & 1) != 0; broken = (b[3] & 2) != 0; solids = b[4]; left = 0;
            for (int i = 0, k = 5; i < 16; i++, k += 5) balls[i] = new Ball { p = new Vector2((b[k] | b[k + 1] << 8) / 16000f - 2, (b[k + 2] | b[k + 3] << 8) / 16000f - 2), sunk = b[k + 4] > 0, hole = Mathf.Clamp(b[k + 4] - 1, 0, 5) }; return true;
        }
    }
}
