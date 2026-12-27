// Uklad map. Kazdy typ jaskini ma wlasny sposob generowania:
//   RUSTY VEIN    - kopalnia: siatka ciasnych chodnikow, skrzyzowania, male wyrobiska, jedna wielka hala, jedna przepasc ze stalowymi kladkami
//   FUNGAL HOLLOW - nory: organiczne, zlepione z kilku kopul komory na roznych wysokosciach, szerokie krete gardziele, luki skalne, bez desek
//   FLOODED SHAFT - otwarta woda: kilka ogromnych hal z jeziorami, filarami i groblami, szerokie przejscia i male pompownie na obrzezach
// Glowne trasy to zawsze petle o szerokosci co najmniej 3 m (miejsce dla potworow). Przeszkody stoja tylko na skrotach i w bocznych komorach.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    public enum Shape { Dome, Box, Lobes }
    /// Przeszkoda na przejsciu. Kazda mapa ma wlasne, zadna sie nie powtarza:
    ///   Rusty: Gap zerwana kladka z lina, Climb prog z drabina, Ram zabite przejscie do rozbicia wozkiem, Steam para z rury
    ///   Fungal: Caps uginajace sie kapelusze nad rozpadlina, Spring wyskok z grzyba na polke, Puff spiace purchawki, Door zywe wrota
    ///   Flooded: Raft tratwa na linie, Sump nurkowanie, Gate brama na zawor
    public enum Bar { None, Gap, Climb, Ram, Steam, Caps, Spring, Puff, Door, Raft, Sump, Gate }
    /// Element wnetrza: filar do stropu, niska skala (oslona), podwyzszenie, jezioro
    public enum BumpKind { Pillar, Rock, Mesa, Lake }
    public class Bump { public BumpKind kind; public Vector3 p; public float a, b, h, turn; /// box = kanciasty, zostawiony przez gornikow
        public bool box; public float Q(float x, float z) { float dx = x - p.x, dz = z - p.z, c = Mathf.Cos(turn), s = Mathf.Sin(turn), u = (dx * c + dz * s) / a, v = (dz * c - dx * s) / b; if (box) return Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)); return Mathf.Sqrt(u * u + v * v); } }

    public partial class Cave
    {
        /// Poziom wody na starcie (tylko Flooded), kryjowki w scianach (x, z + kierunek) i komory najdalej od stacji
        public float waterline = -999; public readonly List<Vector3[]> hides = new List<Vector3[]>(); public readonly List<Room> lairs = new List<Room>();
        bool Rusty { get { return spec.type == CaveType.RustyVein; } } bool Fungal { get { return spec.type == CaveType.FungalHollow; } } bool Flooded { get { return spec.type == CaveType.FloodedShaft; } }
        /// Rozpadlina w poprzek przejscia, pionowy prog, zamkniete przejscie
        public static bool Pit(Bar b) { return b == Bar.Gap || b == Bar.Caps || b == Bar.Raft; } public static bool Ledge(Bar b) { return b == Bar.Climb || b == Bar.Spring; } public static bool Lock(Bar b) { return b == Bar.Ram || b == Bar.Door || b == Bar.Gate; }
        /// Polowa szerokosci rozpadliny i najkrotsze przejscie, w ktorym sie zmiesci
        static float Half(Bar b) { return b == Bar.Caps ? 7.4f : b == Bar.Raft ? 9 : 4.1f; } static float Need(Bar b) { return Pit(b) ? Half(b) * 2 + 9 : b == Bar.Sump ? 24 : b == Bar.Spring ? 13 : b == Bar.Climb || b == Bar.Steam ? 11 : b == Bar.Ram || b == Bar.Puff ? 15 : 9; }

        bool Layout()
        {
            zones.Clear(); rooms.Clear(); tunnels.Clear(); hides.Clear(); lairs.Clear(); station = landmark = vault = exit = null; bool ok = Rusty ? Mine() : Fungal ? Burrow() : Lakes(); if (!ok) return false;
            landmark.name = spec.hall; vault.name = spec.vaultName; Level(); Loops(ways); Bars(); Narrow(); Paths(); Fittings(); if (Chance(.5f)) Crevices(); return true;
        }
        Bag<Way> ways;

        // ---------- klocki ----------
        Room Hall(RoomKind k, Vector3 p, float rx, float rz, float h, Shape s, float yaw) { var r = new Room { id = rooms.Count, kind = k, pos = p, rx = rx, rz = rz, h = h, shape = s, yaw = yaw }; rooms.Add(r); return r; }
        /// Komora z kilku nachodzacych na siebie kopul: jedna glowna i mniejsze zatoki
        Room Blob(RoomKind k, Vector3 p, float R, float h)
        {
            var r = Hall(k, p, R, R, h, Shape.Lobes, 0); float m = R * Rf(.62f, .74f); r.lobes.Add(new Vector4(0, 0, m, h)); int n = Ri(2, 5); float a0 = Rf(0, 6.283f); for (int i = 0; i < n; i++) { float a = a0 + i * 6.283f / n + Rf(-.4f, .4f), q = R * Rf(.36f, .52f), d = R - q; r.lobes.Add(new Vector4(Mathf.Cos(a) * d, Mathf.Sin(a) * d, q, h * Rf(.5f, .85f))); } return r;
        }
        /// Czy na planie jest wolne miejsce? gap = grubosc skaly dookola
        bool Clear_(Vector3 p, float R, float gap, Room but = null)
        {
            float t; foreach (var z in zones) { var u = To(z.pos, p); if (D2(z.pos, p) - z.Ext(u) * 1.12f < R + gap) return false; } foreach (var o in rooms) if (o != but && !o.open && D2(o.pos, p) < o.R + R + gap) return false; foreach (var e in tunnels) if (e.way == Way.Gorge && e.a != but && e.b != but && SegD(p, e.a.pos, e.b.pos, out t) < R + gap * .6f + 2) return false; return true;
        }
        bool Within(Vector3 p, float R) { float x0 = p.x - R, x1 = p.x + R, y0 = p.z - R, y1 = p.z + R; foreach (var o in rooms) { x0 = Mathf.Min(x0, o.pos.x - o.R); x1 = Mathf.Max(x1, o.pos.x + o.R); y0 = Mathf.Min(y0, o.pos.z - o.R); y1 = Mathf.Max(y1, o.pos.z + o.R); } foreach (var o in zones) { x0 = Mathf.Min(x0, o.pos.x - o.a); x1 = Mathf.Max(x1, o.pos.x + o.a); y0 = Mathf.Min(y0, o.pos.z - o.a); y1 = Mathf.Max(y1, o.pos.z + o.a); } return x1 - x0 < spec.w && y1 - y0 < spec.d; }
        /// Chaotyczna przepasc: wyspy na roznych wysokosciach. Najwyzej jedna albo dwie na mapie.
        bool Chasm(Vector3 p, float a, float b, float turn, int want, Bottom bottom)
        {
            var z = new Zone { id = zones.Count, pos = p, a = a, b = b, turn = turn, sky = Rf(14, 21), bottom = bottom }; zones.Add(z); int rim = Mathf.Max(3, Mathf.RoundToInt(want * .6f)), got = 0;
            for (int k = 0; k < 500 && got < want; k++) { bool r0 = got < rim; var q = z.At(Rf(0, 6.283f), r0 ? Rf(.90f, 1.02f) : Rf(.05f, .66f)); float r = r0 ? Rf(5.2f, 7.6f) : Rf(4.6f, 8); bool ok = true; foreach (var o in z.rooms) if (D2(o.pos, q) < o.R + r + 7) ok = false; if (!ok) continue; Add(RoomKind.Medium, z, q, r, true); got++; }
            if (z.rooms.Count < 4) return false; var inn = new List<Room> { z.rooms[0] }; var outs = new List<Room>(z.rooms); outs.RemoveAt(0);
            while (outs.Count > 0) { Room ba = null, bb = null; float bc = 1e9f; foreach (var u in inn) foreach (var v in outs) { float c = Cost(u, v); if (c < bc) { bc = c; ba = u; bb = v; } } if (bc > 60) return false; Link(ba, bb, ways.Next(), false); inn.Add(bb); outs.Remove(bb); }
            return true;
        }
        int Unit(Room r) { return r.open ? 1000 + r.zone.id : r.id; }
        class Edge_ { public Room a, b; public float cost; }
        /// Czy prosta szczelina z a do b nie przecina niczego po drodze
        bool Straight(Room a, Room b)
        {
            float t; foreach (var o in rooms) if (o != a && o != b && SegD(o.pos, a.pos, b.pos, out t) < (o.open ? o.R + 3 : o.R * .96f + 3)) return false;
            foreach (var z in zones) { float lim = a.zone == z ? z.Q(a.pos.x, a.pos.z) - .03f : b.zone == z ? z.Q(b.pos.x, b.pos.z) - .03f : 1.2f; for (float k = 0; k <= 1; k += .04f) { var q = Vector3.Lerp(a.pos, b.pos, k); if (z.Q(q.x, q.z) < lim) return false; } }
            return !Tangled(a, b);
        }
        bool Tangled(Room a, Room b) { float t; foreach (var e in tunnels) { if (e.a == a && e.b == b || e.a == b && e.b == a) return true; if (e.way != Way.Gorge || e.a == a || e.b == a || e.a == b || e.b == b) continue; if (Crosses(a.pos, b.pos, e.a.pos, e.b.pos)) return true; if (SegD(a.pos, e.a.pos, e.b.pos, out t) < a.Ext(To(a.pos, e.a.pos)) + 2 || SegD(b.pos, e.a.pos, e.b.pos, out t) < b.Ext(To(b.pos, e.a.pos)) + 2) return true; } return false; }
        List<Edge_> Pairs(float max)
        {
            var l = new List<Edge_>(); for (int i = 0; i < rooms.Count; i++) for (int k = i + 1; k < rooms.Count; k++) { Room a = rooms[i], b = rooms[k]; if (a.open && b.open || a.open && a.zone.Q(a.pos.x, a.pos.z) < .8f || b.open && b.zone.Q(b.pos.x, b.pos.z) < .8f) continue; float g = Gap(a, b); if (g > max || g < 2.5f || !Straight(a, b)) continue; l.Add(new Edge_ { a = a, b = b, cost = g + Rf(0, 9) }); }
            l.Sort((x, y) => x.cost.CompareTo(y.cost)); return l;
        }
        /// Laczy wszystko najkrotsza siecia, a potem dodaje petle. Slepe konce dostaja drugie wyjscie w pierwszej kolejnosci.
        bool Web(List<Edge_> l, int loops, Func<float> width, Func<float> height)
        {
            var set = new Dictionary<int, int>(); foreach (var r in rooms) set[Unit(r)] = Unit(r); Func<int, int> root = null; root = x => set[x] == x ? x : set[x] = root(set[x]); int left = -1; foreach (var k in set) if (k.Key == k.Value) left++;
            foreach (var e in l) { if (left == 0) break; int a = root(Unit(e.a)), b = root(Unit(e.b)); if (a == b || Tangled(e.a, e.b)) continue; set[a] = b; left--; Bore(e.a, e.b, width(), height(), false); }
            if (left > 0) return false;
            for (int pass = 0; pass < 2; pass++) foreach (var e in l)
                {
                    if (loops <= 0) break; int da = Deg(e.a), db = Deg(e.b); if (pass == 0 && da > 1 && db > 1 || da > 4 || db > 4) continue; if (Tangled(e.a, e.b) || pass == 1 && Dist(e.a)[e.b.id] < 3 || Narrowly(e.a, e.b)) continue; Bore(e.a, e.b, width(), height(), true); loops--;
                }
            return true;
        }
        int Deg(Room r) { int n = 0; foreach (var e in tunnels) if (r.open ? (e.a.zone == r.zone && r.zone != null || e.b.zone == r.zone && r.zone != null) && e.way == Way.Gorge : e.a == r || e.b == r) n++; return n; }
        /// Dwa przejscia wychodzace z komory prawie w te sama strone zlalyby sie w jedno
        bool Narrowly(Room a, Room b) { foreach (var e in tunnels) { if (e.way != Way.Gorge) continue; foreach (var r in new[] { a, b }) { if (e.a != r && e.b != r) continue; var u = To(r.pos, r == a ? b.pos : a.pos); var v = To(r.pos, e.a == r ? e.b.pos : e.a.pos); if (Vector3.Dot(u, v) > .80f) return true; } } return false; }
        Tunnel Bore(Room a, Room b, float w, float h, bool loop) { var t = Link(a, b, Way.Gorge, loop); t.width = w; t.height = h; return t; }
        /// Boczna komora za sciana innej. min-max = dlugosc przejscia.
        Room Side(RoomKind k, Room host, float r, float min, float max, float gap = 4, bool rim = false)
        {
            for (int i = 0; i < 60; i++)
            {
                float an = Rf(0, 6.283f); var d = new Vector3(Mathf.Cos(an), 0, Mathf.Sin(an)); if (host.open) d = Quaternion.Euler(0, Rf(-50, 50), 0) * To(host.zone.pos, host.pos); float L = Rf(min, max); var p = host.pos + d * (E(host, d) + r + L); if (!Clear_(p, r, gap, host) || rim && !Within(p, r)) continue; float t; bool ok = true;
                foreach (var o in rooms) if (o != host && SegD(o.pos, host.pos, p, out t) < o.R + 3) ok = false; foreach (var e in tunnels) { if (e.way != Way.Gorge) continue; if (e.a != host && e.b != host) { if (Crosses(host.pos, p, e.a.pos, e.b.pos)) ok = false; } else if (Vector3.Dot(d, To(host.pos, e.a == host ? e.b.pos : e.a.pos)) > .72f) ok = false; } foreach (var z in zones) if (z != host.zone) for (float s = 0; s < 1; s += .1f) { var q = Vector3.Lerp(host.pos, p, s); if (z.Q(q.x, q.z) < 1.18f) ok = false; } if (!ok) continue;
                return Hall(k, p, r, r * Rf(.82f, 1), r * Rf(.9f, 1.15f), Rusty || Flooded ? Shape.Box : Shape.Dome, Mathf.Atan2(d.z, d.x));
            }
            return null;
        }
        static float E(Room r, Vector3 d) { return r.open ? r.R : r.Ext(d); }
        /// Stacja na obrzezu mapy, wyjscie awaryjne mozliwie daleko, skarbiec i boczne schowki za przeszkodami
        bool Ends(Func<float> width, float th, Bar[] pocket)
        {
            var h = rooms.FindAll(r => r != landmark && (!r.open || r.zone.Q(r.pos.x, r.pos.z) > .85f)); var mid = Vector3.zero; foreach (var r in rooms) mid += r.pos / rooms.Count; h.Sort((x, y) => (D2(y.pos, mid) - (y.open ? 60 : 0)).CompareTo(D2(x.pos, mid) - (x.open ? 60 : 0)));
            foreach (var r in h) { if (Deg(r) > 3) continue; station = Side(RoomKind.Station, r, 10, 7, 13, 7); if (station == null) continue; station.shape = Shape.Dome; station.yaw = 0; station.rz = 8.5f; station.h = 8; Bore(r, station, 7.5f, 7, false); break; } if (station == null) return false;
            var dist = Dist(station); h.Sort((x, y) => dist[y.id].CompareTo(dist[x.id])); foreach (var r in h) { exit = Side(RoomKind.Exit, r, 6.6f, 6, 12); if (exit != null) { Bore(r, exit, width(), th, false); break; } } if (exit == null) return false; Mix(h);
            // schowki: najpierw skarbiec (brama z dzwignia), potem reszta
            for (int i = 0; i < pocket.Length; i++) { var b = pocket[i]; float lo = Need(b); foreach (var r in h) { if (r == station || r.open && !Lock(b)) continue; var s = Side(i == 0 ? RoomKind.Vault : RoomKind.Small, r, i == 0 ? 6.2f : Rf(5, 7.2f), lo, lo + 5); if (s == null) continue; var t = Bore(r, s, Mathf.Clamp(width(), 3.6f, 5), Mathf.Clamp(th, 4, 6), false); t.bar = b; if (i == 0) vault = s; else s.pocket = true; h.Remove(r); break; } }
            return vault != null;
        }
        void Mix<T>(List<T> l) { for (int i = l.Count - 1; i > 0; i--) { int k = Ri(0, i + 1); var x = l[i]; l[i] = l[k]; l[k] = x; } }

        // ---------- RUSTY VEIN: kopalnia ----------
        bool Mine()
        {
            // co czwarta kopalnia w ogole nie ma kladek
            bool steel = Chance(.75f); ways = new Bag<Way>(rnd, steel ? new[] { Way.Bridge, Way.Bridge, Way.Bridge, Way.Ramp, Way.Bridge, Way.Ramp } : new[] { Way.Ramp, Way.Arch, Way.Ramp });
            const int GX = 7, GZ = 5; float sx = Rf(28, 31), sz = Rf(27, 30), turn = Rf(-.22f, .22f), ct = Mathf.Cos(turn), st = Mathf.Sin(turn); Func<float, float, Vector3> P = (x, z) => { x = (x - (GX - 1) * .5f) * sx; z = (z - (GZ - 1) * .5f) * sz; return new Vector3(x * ct - z * st, 0, x * st + z * ct); };
            var cell = new Room[GX, GZ]; var no = new int[GX, GZ]; int zx = Ri(0, GX - 2), zz = Ri(0, GZ - 1), hx = 0, hz = 0; bool ok = false; for (int i = 0; i < 40 && !ok; i++) { hx = Ri(0, GX - 1); hz = Ri(0, GZ - 1); ok = hx + 1 < zx || hx > zx + 2 || hz + 1 < zz || hz > zz + 1; } if (!ok) return false;
            for (int x = 0; x < 3; x++) for (int z = 0; z < 2; z++) no[zx + x, zz + z] = 1; for (int x = 0; x < 2; x++) for (int z = 0; z < 2; z++) no[hx + x, hz + z] = 2;
            if (!Chasm(P(zx + 1, zz + .5f), sx * 1.5f - 12.5f, sz - 9, turn, Ri(5, 7), Chance(.6f) ? Bottom.Abyss : Bottom.Basin)) return false;
            landmark = Hall(RoomKind.Landmark, P(hx + .5f, hz + .5f), sx * .5f + Rf(2, 5), sz * .5f + Rf(0, 3), Rf(17, 21), Shape.Box, turn); int drop = Ri(4, 7);
            for (int i = 0; i < drop; i++) { int x = Ri(0, GX), z = Ri(0, GZ); if (no[x, z] == 0) no[x, z] = 3; }
            for (int x = 0; x < GX; x++) for (int z = 0; z < GZ; z++) if (no[x, z] == 0) { float r = Rf(5.6f, 8.6f); cell[x, z] = Hall(RoomKind.Medium, P(x + Rf(-.09f, .09f), z + Rf(-.09f, .09f)), r, r * Rf(.6f, .9f), Rf(4.6f, 6.4f), Shape.Box, turn + (Chance(.5f) ? 1.5708f : 0)); }
            // chodniki tylko wzdluz osi siatki
            var l = new List<Edge_>(); Action<Room, Room> pair = (a, b) => { if (a != null && b != null && Straight(a, b)) l.Add(new Edge_ { a = a, b = b, cost = Rf(0, 1) + (a.open || b.open || a == landmark || b == landmark ? .3f : 0) }); };
            for (int x = 0; x < GX; x++) for (int z = 0; z < GZ; z++)
                {
                    var a = cell[x, z]; if (a == null) continue; for (int k = 0; k < 4; k++) { int dx = k == 0 ? 1 : k == 1 ? -1 : 0, dz = k == 2 ? 1 : k == 3 ? -1 : 0, u = x + dx, v = z + dz; if (u >= 0 && v >= 0 && u < GX && v < GZ && no[u, v] == 3) { u += dx; v += dz; } if (u < 0 || v < 0 || u >= GX || v >= GZ) continue; if (no[u, v] == 2) pair(a, landmark); else if (no[u, v] == 1) { Room best = null; float bd = 34; foreach (var r in zones[0].rooms) if (zones[0].Q(r.pos.x, r.pos.z) > .85f && D2(r.pos, a.pos) < bd) { bd = D2(r.pos, a.pos); best = r; } pair(a, best); } else if (k == 0 || k == 2) pair(a, cell[u, v]); }
                }
            l.Sort((x, y) => x.cost.CompareTo(y.cost)); if (!Web(l, Ri(7, 10), () => Rf(3.3f, 4.1f), () => Rf(3.3f, 4))) return false;
            foreach (var r in rooms) if (!r.open && r != landmark) { int n = Deg(r); if (n >= 3 && Chance(.5f)) { r.kind = RoomKind.Small; r.rx = Rf(3.8f, 4.8f); r.rz = r.rx * Rf(.9f, 1); r.h = Rf(4.2f, 5); } else if (Chance(.22f)) { r.rx = Rf(9, 10.5f); r.rz = Rf(4, 5); r.h = Rf(8, 11); } }
            return Ends(() => Rf(3.4f, 4), 3.9f, new[] { Bar.Ram, Bar.Climb, steel ? Bar.Steam : Bar.Gap });
        }

        /// Losuje kilka wolnych miejsc obok istniejacych komor i bierze to blizej srodka: mapa wychodzi zwarta i ma duzo petli
        bool Near_(float fit, float reach, float gap, float lo, float hi, out Vector3 best)
        {
            best = Vector3.zero; float bd = 1e9f; int got = 0; var mid = Vector3.zero; foreach (var r in rooms) mid += r.pos / rooms.Count;
            for (int k = 0; k < 300 && got < 9; k++)
            {
                float an = Rf(0, 6.283f); var d = new Vector3(Mathf.Cos(an), 0, Mathf.Sin(an)); var from = rooms[Ri(0, rooms.Count)]; if (from.open && from.zone.Q(from.pos.x, from.pos.z) < .85f) continue; if (from.open) d = To(from.zone.pos, from.pos); var p = from.pos + d * (E(from, d) + reach + Rf(lo, hi)); if (!Clear_(p, fit, gap) || !Within(p, reach)) continue; got++; float c = D2(p, mid) + Rf(0, 22); if (c < bd) { bd = c; best = p; }
            }
            return got > 0;
        }

        // ---------- FUNGAL HOLLOW: nory ----------
        bool Burrow()
        {
            ways = new Bag<Way>(rnd, Way.Arch, Way.Ramp, Way.Arch); landmark = Blob(RoomKind.Landmark, Vector3.zero, Rf(19, 22), Rf(27, 31)); int n = Ri(11, 14), second = Chance(.25f) ? Ri(6, 9) : -1, at = Ri(1, 4);
            for (int i = 0; i < n; i++)
            {
                bool pit = i == at || i == second; float R = pit ? 0 : Rf(10, 17), a = i == at ? Rf(32, 38) : Rf(26, 30), b = a * Rf(.7f, .8f); Vector3 p; bool ok = Near_(pit ? a * 1.1f : R, pit ? a : R, 2.5f, 3.5f, 9, out p); if (!ok && !pit) { R = Rf(8, 11); ok = Near_(R, R, 2.5f, 3.5f, 9, out p); }
                if (ok) { if (pit) { if (!Chasm(p, a, b, Rf(0, 3.14f), i == at ? Ri(5, 7) : 4, Chance(.5f) ? Bottom.Basin : Chance(.6f) ? Bottom.River : Bottom.Abyss)) return false; } else Blob(RoomKind.Medium, p, R, R * Rf(.72f, 1.05f) + 1); }
                if (!ok && pit && i == at) return false;
            }
            if (zones.Count == 0 || rooms.Count < 12 || !Web(Pairs(26), Ri(6, 10), () => Rf(4.6f, 6.4f), () => Rf(4.4f, 6.2f))) return false;
            return Ends(() => Rf(4.4f, 6), 5.2f, new[] { Bar.Door, Bar.Caps, Bar.Spring, Bar.Puff });
        }

        // ---------- FLOODED SHAFT: otwarte hale z woda ----------
        bool Lakes()
        {
            // jedna gigantyczna grota z jeziorem i niskimi wyspami zajmuje pol mapy, reszta to doczepione hale i pompownie z betonu
            ways = new Bag<Way>(rnd, Way.Ramp, Way.Ramp, Way.Arch); float A = Rf(54, 61), B = A * Rf(.72f, .80f); if (!Chasm(Vector3.zero, A, B, Rf(-.5f, .5f), Ri(10, 13), Bottom.Basin)) return false; Vector3 p;
            { bool ok = false; float R = Rf(20, 23); for (int k = 0; k < 40 && !ok; k++) { var d = Turned(Rf(0, 6.283f)); p = d * (zones[0].Ext(d) * 1.12f + R + Rf(5, 9)); if (!Clear_(p, R, 3) || !Within(p, R)) continue; landmark = Hall(RoomKind.Landmark, p, R, R * Rf(.72f, .85f), Rf(16, 19), Shape.Dome, Rf(0, 3.14f)); ok = true; } if (!ok) return false; }
            for (int i = 0, n = Ri(1, 3); i < n; i++) { float a = Rf(14, 18); if (Near_(a, a * .95f, 3, 5, 10, out p)) Hall(RoomKind.Medium, p, a, a * Rf(.7f, .88f), Rf(9, 12), Shape.Dome, Rf(0, 3.14f)); }
            // pompownie: male, kanciaste, wykute przez ludzi, miedzy halami albo z boku
            int small = Ri(6, 9); for (int i = 0; i < 40 && small > 0; i++) { var host = rooms[Ri(0, rooms.Count)]; if (host.open && host.zone.Q(host.pos.x, host.pos.z) < .85f || host.kind == RoomKind.Small) continue; var s = Side(RoomKind.Small, host, Rf(6, 8.4f), 6, 11, 4, true); if (s == null) continue; s.shape = Shape.Box; s.h = Rf(5, 6.5f); small--; }
            if (!Web(Pairs(30), Ri(4, 7), () => Rf(6, 8), () => Rf(5, 6.4f))) return false; foreach (var t in tunnels) if (t.way == Way.Gorge && (t.a.shape == Shape.Box || t.b.shape == Shape.Box)) { t.width = Rf(4, 5); t.height = Rf(3.8f, 4.6f); }
            return Ends(() => Rf(4.6f, 6), 4.6f, new[] { Bar.Gate, Bar.Raft, Bar.Sump });
        }

        // ---------- wysokosci ----------
        float Lim(Tunnel t) { float g = Mathf.Max(3, Gap(t.a, t.b)); return t.bar == Bar.Raft ? 1.6f : Pit(t.bar) ? Mathf.Max(1, (g - Half(t.bar) * 2 - 4) * .34f) : t.bar == Bar.Sump ? 2.5f : Ledge(t.bar) ? 1 : Mathf.Max(1.2f, g * Steep(t.way) * (Rusty && t.way == Way.Gorge ? .72f : .9f)); }
        /// Wysokosci plyna plynnie przez cala mape, potem kazde przejscie dociaga oba konce tak, zeby nie bylo za strome
        void Level()
        {
            float amp = Rusty ? 9 : Fungal ? 12 : .8f, isl = Rusty ? 8 : Fungal ? 8 : 1.5f, o = Rf(0, 500); foreach (var r in rooms) r.pos.y = amp * 1.6f * Noise(r.pos.x * .014f + o, .5f, r.pos.z * .014f) + (r.open ? Rf(Flooded ? -.3f : -isl, isl) : Flooded ? Rf(-.4f, .4f) : Rf(-1.2f, 1.2f)); if (Flooded) station.pos.y += 5;
            for (int i = 0; i < 400; i++) foreach (var t in tunnels) { float d = t.b.pos.y - t.a.pos.y, m = Lim(t); if (Mathf.Abs(d) <= m) continue; float c = (Mathf.Abs(d) - m) * .5f * Mathf.Sign(d); t.a.pos.y += c; t.b.pos.y -= c; }
            float s = station.pos.y; foreach (var r in rooms) r.pos.y -= s; foreach (var t in tunnels) if (Ledge(t.bar)) t.b.pos.y = t.a.pos.y + Rf(4.4f, 6.2f);
            floorMin = 1e9f; floorMax = -1e9f; foreach (var r in rooms) { floorMin = Mathf.Min(floorMin, r.pos.y); floorMax = Mathf.Max(floorMax, r.pos.y); } if (Flooded) waterline = floorMin - .55f;
            foreach (var z in zones) { float lo = 1e9f, hi = -1e9f; foreach (var r in z.rooms) { lo = Mathf.Min(lo, r.pos.y); hi = Mathf.Max(hi, r.pos.y); } z.floor = lo - (z.bottom == Bottom.Abyss ? Rf(18, 24) : z.bottom == Bottom.River ? Rf(9, 12) : Rf(7, 10)); z.top = hi + z.sky; z.pos.y = (lo + hi) * .5f; }
        }

        // ---------- przeszkody ----------
        /// Przeszkody na petlach (skroty). Glowna siec zostaje otwarta. W przepasci jedna kladka jest zerwana i wisi nad nia lina.
        void Bars()
        {
            // kazda przeszkoda najwyzej raz na mape, wyjatkiem sa pekniete rury i purchawki
            var l = tunnels.FindAll(t => t.loop && t.way == Way.Gorge && t.bar == Bar.None && t.a != station && t.b != station); Mix(l); var want = new List<Bar>(Rusty ? new[] { Bar.Steam, Bar.Climb, Bar.Ram } : Fungal ? new[] { Bar.Puff, Bar.Caps, Bar.Door } : new[] { Bar.Raft, Bar.Sump });
            foreach (var b in want) { if (Ledge(b) || b != Bar.Steam && b != Bar.Puff && tunnels.Exists(t => t.bar == b)) continue; foreach (var t in l) { float g = Gap(t.a, t.b), dy = Mathf.Abs(t.a.pos.y - t.b.pos.y); if (t.bar != Bar.None || g < Need(b) || Pit(b) && dy > (g - Half(b) * 2 - 4) * .3f || (b == Bar.Sump || b == Bar.Raft) && (t.a.open || t.b.open)) continue; t.bar = b; break; } }
            foreach (var t in tunnels) if (t.way == Way.Gorge) { if (Lock(t.bar)) { t.width = Mathf.Min(t.width, 4); t.height = Mathf.Min(t.height, 4.4f); } else if (Pit(t.bar) || Ledge(t.bar) || t.bar == Bar.Sump) { t.width = Mathf.Min(t.width, 5); t.height = Mathf.Min(t.height, 6); } }
            foreach (var t in tunnels) if (t.bar == Bar.Gate) { var d = Dist(station, t); var o = rooms.FindAll(r => !r.open && !r.pocket && r != station && r != t.a && r != t.b && r != landmark && d[r.id] < 90); o.Sort((x, y) => D2(x.pos, t.a.pos).CompareTo(D2(y.pos, t.a.pos))); t.lever = o.Count == 0 ? t.a : o[Ri(0, Mathf.Min(3, o.Count))]; }
            var br = tunnels.FindAll(t => t.way == Way.Bridge && Gap(t.a, t.b) > 9.5f && Mathf.Abs(t.a.pos.y - t.b.pos.y) < 3.2f); br.Sort((x, y) => (CanBlock(x) ? 0 : 1).CompareTo(CanBlock(y) ? 0 : 1)); if (Rusty && !tunnels.Exists(t => t.bar == Bar.Gap) && br.Count > 1 && CanBlock(br[0])) br[0].bar = Bar.Gap;
        }
        /// Wysokosc sciezki w miejscu s (0-1) dla przejsc z przeszkoda
        float Rise(Tunnel t, float s, float g)
        {
            float a = t.a.pos.y, b = t.b.pos.y; if (Ledge(t.bar)) return s < .5f ? a : b; if (t.bar == Bar.Raft) { float w = Mathf.Min(.42f, (Half(t.bar) + 2.2f) / g), k = s < .5f - w ? s / (.5f - w) : s > .5f + w ? (1 - s) / (.5f - w) : 1; return Mathf.Lerp(s < .5f ? a : b, waterline + .55f, k); } if (Pit(t.bar)) { float w = Mathf.Min(.42f, (Half(t.bar) + 2.1f) / g); return Mathf.Lerp(a, b, s < .5f - w ? s / (.5f - w) * .5f : s > .5f + w ? .5f + (s - .5f - w) / (.5f - w) * .5f : .5f); }
            if (t.bar == Bar.Sump) { float low = waterline - 3.7f, w = 3 / g, k = s < .5f - w ? s / (.5f - w) : s > .5f + w ? (1 - s) / (.5f - w) : 1; return Mathf.Lerp(s < .5f ? a : b, low, k); } return Mathf.Lerp(a, b, s);
        }
        /// Sciezki: Rusty prosto i pod katem, Fungal i Flooded krete
        void Paths()
        {
            foreach (var t in tunnels)
            {
                Vector3 a = t.a.pos, b = t.b.pos; var u = To(a, b); float ea = E(t.a, u) * .92f, eb = E(t.b, -u) * .92f, L = D2(a, b), g = Mathf.Max(3, L - ea - eb); var line = new List<Vector3> { a }; bool still = Pit(t.bar) || Ledge(t.bar) || t.bar == Bar.Sump || t.bar == Bar.Ram || t.way != Way.Gorge; var p = new Vector3(-u.z, 0, u.x);
                if (Rusty && t.way == Way.Gorge && !still && g > 9 && !t.a.open && !t.b.open)
                {
                    // zalamanie pod katem, jak w prawdziwym chodniku
                    var x = Turned(landmark.yaw); var z = new Vector3(-x.z, 0, x.x); var d = b - a; d.y = 0; float dx = Vector3.Dot(d, x), dz = Vector3.Dot(d, z); bool alongX = Mathf.Abs(dx) > Mathf.Abs(dz); var m = alongX ? x * dx : z * dz; var n = alongX ? z * dz : x * dx; float k = Rf(.38f, .62f); if (n.magnitude > 1.6f) { line.Add(a + m * (k - .06f)); line.Add(a + m * (k + .06f) + n); } else if (Chance(.4f)) { float w = Rf(1.6f, 2.8f) * (Chance(.5f) ? 1 : -1); line.Add(a + m * (k - .18f)); line.Add(a + m * (k - .10f) + p * w); line.Add(a + m * (k + .10f) + p * w); line.Add(a + m * (k + .18f)); }
                }
                line.Add(b); float o1 = still ? 0 : t.way == Way.Ramp ? Rf(-1, 1) * Mathf.Min(3, g * .15f) : Rusty ? 0 : Rf(-1, 1) * Mathf.Min(Fungal ? 9 : 4, g * (Fungal ? .34f : .22f)), full = 0; if (t.way == Way.Ramp) o1 = Rf(-1, 1) * Mathf.Min(3, g * .15f); for (int i = 1; i < line.Count; i++) full += D2(line[i - 1], line[i]); int N = Mathf.Max(6, Mathf.CeilToInt(full / 2)), j = 1; float run = 0; t.from = N; t.to = 0; t.pts.Clear(); float gg = full - ea - eb;
                for (int i = 0; i <= N; i++)
                {
                    float d = full * i / N; while (j < line.Count - 1 && run + D2(line[j - 1], line[j]) < d) { run += D2(line[j - 1], line[j]); j++; } var q = Vector3.Lerp(line[j - 1], line[j], (d - run) / Mathf.Max(.01f, D2(line[j - 1], line[j]))); float k = Mathf.Clamp01((d - ea) / gg); if (k > 0 && k < 1) { t.from = Mathf.Min(t.from, i); t.to = Mathf.Max(t.to, i); }
                    q += p * (Mathf.Sin(k * Mathf.PI) * o1 + (!still && !Rusty ? Mathf.Sin(k * Mathf.PI) * Mathf.Sin(d * .31f + t.a.id) * 1.3f : 0)); q.y = Rise(t, k, gg); if (Ledge(t.bar) && t.pts.Count > 0 && Mathf.Abs(q.y - t.pts[t.pts.Count - 1].y) > 2) { var e = t.pts[t.pts.Count - 1]; t.mid = e; t.pts.Add(new Vector3(e.x, q.y, e.z) + u * .3f); } t.pts.Add(q);
                }
                if (!Ledge(t.bar)) { float want = (ea + gg * .5f) / full * N; int k = Mathf.Clamp(Mathf.FloorToInt(want), 0, N - 1); t.mid = Vector3.Lerp(t.pts[k], t.pts[k + 1], want - k); } if (t.bar == Bar.Steam || t.bar == Bar.Puff || Lock(t.bar)) { int k = Lock(t.bar) ? Mathf.Clamp(t.to - (t.bar == Bar.Ram ? 1 : 2), t.from + 1, t.to) : (t.from + t.to) / 2; t.mid = t.pts[k]; }
            }
        }
        static Vector3 Turned(float a) { return new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); }

        // ---------- wnetrza ----------
        /// Filary, oslony, podwyzszenia i jeziora. Zawsze obok sciezek, wiec nie blokuja przejscia, a przerywaja linie wzroku.
        void Fittings()
        {
            foreach (var r in rooms)
            {
                if (r.open || r == station || r == exit) continue; float A = r.rx * r.rz;
                if (Flooded && r != vault && r.R > 13) { int n = r == landmark ? 3 : 2; for (int i = 0; i < n; i++) { float a = r.R * Rf(.46f, .72f), b = a * Rf(.55f, .85f); for (int k = 0; k < 40; k++) { var p = r.At(Rf(0, 6.283f), Rf(.25f, .7f)); bool ok = true; foreach (var o in r.bumps) if (D2(o.p, p) < (o.a + a) * .7f) ok = false; if (D2(p, r.pos) < b * .7f + 3 || !ok) continue; r.bumps.Add(new Bump { kind = BumpKind.Lake, p = p, a = a, b = b, turn = Rf(0, 3.14f), h = r.pos.y - waterline + Rf(1.6f, 4) }); break; } } }
                if (Fungal && r.R > 10) for (int i = 0, n = r == landmark ? 3 : Ri(1, 3); i < n; i++) Fitted(r, BumpKind.Mesa, Rf(3.6f, 6.5f), Rf(.7f, 1), Rf(1.6f, 3.4f), 1.2f, .5f, 1);
                if (Rusty && r == landmark) for (int i = 0; i < 2; i++) Fitted(r, BumpKind.Mesa, Rf(4, 6), Rf(.7f, 1), Rf(1.8f, 3), 1, .55f, .95f);
                int pillars = Rusty ? r == landmark ? Ri(2, 4) : A > 38 && Chance(.6f) ? 1 : 0 : Fungal ? r.R > 11 ? Ri(1, 3) : 0 : r.R > 13 ? Ri(1, 3) : 0; for (int i = 0; i < pillars; i++) Fitted(r, BumpKind.Pillar, Rusty ? Rf(1.3f, 2.1f) : Rf(1.8f, 3.4f), Rf(.75f, 1), 0, Rusty ? .9f : 1.4f, .3f, .74f);
                int rocks = Rusty ? 0 : Mathf.Clamp(Mathf.RoundToInt(A / 85), 0, 8); for (int i = 0; i < rocks; i++) Fitted(r, BumpKind.Rock, Rf(2.2f, 5), Rf(.3f, .6f), Rf(1.7f, 3.4f), .9f, .3f, .95f);
            }
            if (Rusty) foreach (var r in rooms) foreach (var b in r.bumps) if (b.kind == BumpKind.Pillar) { b.box = true; b.turn = r.yaw; }
            // wneki w dlugich chodnikach: kryjowka albo miejsce na graty
            foreach (var t in tunnels) if (t.way == Way.Gorge && t.bar == Bar.None && t.to - t.from > 7) for (int i = t.from + 2, last = -9; i < t.to - 1; i++) if (i - last > 5 && Chance(.3f)) { last = i; var d = To(t.pts[i - 1], t.pts[i + 1]); var s = new Vector3(-d.z, 0, d.x) * (Chance(.5f) ? 1 : -1); bool ok = true; var c = t.pts[i] + s * (t.width * .5f + 1.6f); foreach (var o in rooms) if (o.Q(c.x, c.z) < 1.35f) ok = false; float q; foreach (var e in tunnels) if (e != t && ok) for (int k = 1; k < e.pts.Count; k++) if (SegD(c, e.pts[k - 1], e.pts[k], out q) < e.width * .5f + 3.4f) ok = false; if (ok) hides.Add(new[] { t.pts[i] + s * (t.width * .5f - .4f), c, s }); }
            var dist = Dist(station); var far = rooms.FindAll(r => !r.open && !r.pocket && r != station && r != exit && r != vault && r.R > 5.5f); far.Sort((x, y) => dist[y.id].CompareTo(dist[x.id])); for (int i = 0; i < far.Count && i < 3; i++) lairs.Add(far[i]);
        }
        void Fitted(Room r, BumpKind k, float a, float ratio, float h, float path, float q0, float q1)
        {
            float b = a * ratio; if (a > Mathf.Min(r.rx, r.rz) * .6f) { b *= Mathf.Min(r.rx, r.rz) * .6f / a; a = Mathf.Min(r.rx, r.rz) * .6f; } for (int i = 0; i < 30; i++)
            {
                var p = r.At(Rf(0, 6.283f), Rf(q0, q1)); if (r.Q(p.x, p.z) > 1 || D2(p, r.pos) < a + 2.6f) continue; bool ok = true; foreach (var o in r.bumps) if (D2(o.p, p) < (o.kind == BumpKind.Lake ? k == BumpKind.Pillar ? 0 : o.b + a * .6f : o.a + a + 1.8f)) ok = false; float t; foreach (var e in tunnels) if (ok && (e.a == r || e.b == r)) for (int j = 1; j < e.pts.Count; j++) if (SegD(p, e.pts[j - 1], e.pts[j], out t) < a + e.width * .5f + path) { ok = false; break; } if (!ok) continue; r.bumps.Add(new Bump { kind = k, p = p, a = a, b = b, h = h, turn = Rf(0, 6.283f) }); return;
            }
        }
    }
}
