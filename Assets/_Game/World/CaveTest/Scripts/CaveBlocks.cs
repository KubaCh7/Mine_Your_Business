// Fifth part of the generator: the walls as natural rock. The whole surface is covered with broken blocks of very
// different sizes that fit against each other. Every block has one flat front that leans its own way, sometimes split by
// a cut, and slopes back into the rock at its sides. Blocks of one layer stand out together, which gives ledges.
// Nothing here has a peak in the middle: that is what made the walls look like a pattern of triangles.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace CaveTest
{
    public partial class Cave
    {
        /// How the rock of a wall breaks: smallest and largest block (half its width), how much flatter than wide, thickness of a layer,
        /// how far blocks and layers stand out, how much a front leans, share of blocks that are split
        struct Grain { public float small, large, flat, layer, lift, ledge, lean, split, vein; }
        class Block { public Vector3 c, n, k, u, v; public float r, room, raise; public int q; public bool roof; public Grain g; public List<Vector2> poly; public List<int> some; public Vector2 lean; public System.Random dice; }

        Grain GrainOf(int cut, bool roof)
        {
            if (Fungal) return new Grain { small = .42f, large = 1.5f, flat = 1.2f, layer = 2.4f, lift = .16f, ledge = .10f, lean = .26f, split = .7f, vein = 0 };
            if (Flooded) return cut == 4 ? new Grain { small = .6f, large = 1.4f, flat = 1.5f, layer = 1.2f, lift = .12f, ledge = .08f, lean = .12f, split = .5f, vein = 0 } : new Grain { small = .32f, large = 1.6f, flat = roof ? 1.1f : 2.2f, layer = .85f, lift = .18f, ledge = .24f, lean = .20f, split = .6f, vein = .14f };
            return new Grain { small = .34f, large = 1.7f, flat = roof ? 1.1f : 1.75f, layer = 1.25f, lift = .22f, ledge = .20f, lean = .24f, split = .75f, vein = .15f };
        }

        const float Cellar = 1.6f;
        static long At(Vector3 p) { return ((long)(Mathf.FloorToInt(p.x / Cellar) + 4096) << 40) | ((long)(Mathf.FloorToInt(p.y / Cellar) + 4096) << 20) | (uint)(Mathf.FloorToInt(p.z / Cellar) + 4096); }
        const long Dx = 1L << 40, Dy = 1L << 20;

        struct Piece { public Vector3 a, b, d, n, m; public float area, r; }

        void Blocks(ChunkMesh[] o, Func<Vector3, float, bool> free)
        {
            // the rock that has to be covered: everything but the ground
            var rock = new List<Piece>(); var near = new Dictionary<long, List<int>>(); var seeds = new List<Block>(); var r = new System.Random(seed * 9176 + 41);
            foreach (var k in chunks)
            {
                if (k == null) continue;
                for (int t = 0; t < k.t.Count; t += 3)
                {
                    var p = new Piece { a = k.v[k.t[t]], b = k.v[k.t[t + 1]], d = k.v[k.t[t + 2]] }; p.n = Vector3.Cross(p.b - p.a, p.d - p.a); p.area = p.n.magnitude * .5f; if (p.area < 1e-5f) continue; p.n /= p.area * 2; if (p.n.y > .58f) continue; p.m = (p.a + p.b + p.d) / 3; p.r = Mathf.Max((p.a - p.m).magnitude, Mathf.Max((p.b - p.m).magnitude, (p.d - p.m).magnitude));
                    int id = rock.Count; rock.Add(p); var lo = Vector3.Min(p.a, Vector3.Min(p.b, p.d)); var hi = Vector3.Max(p.a, Vector3.Max(p.b, p.d));
                    for (int x = Mathf.FloorToInt(lo.x / Cellar); x <= Mathf.FloorToInt(hi.x / Cellar); x++) for (int y = Mathf.FloorToInt(lo.y / Cellar); y <= Mathf.FloorToInt(hi.y / Cellar); y++) for (int z = Mathf.FloorToInt(lo.z / Cellar); z <= Mathf.FloorToInt(hi.z / Cellar); z++)
                            { long key = ((long)(x + 4096) << 40) | ((long)(y + 4096) << 20) | (uint)(z + 4096); List<int> l; if (!near.TryGetValue(key, out l)) near[key] = l = new List<int>(); l.Add(id); }
                    float want = p.area * 5; for (int i = (int)want + (r.NextDouble() < want - (int)want ? 1 : 0); i > 0; i--)
                    {
                        float a = (float)r.NextDouble(), b = (float)r.NextDouble(); if (a + b > 1) { a = 1 - a; b = 1 - b; } var c = p.a + (p.b - p.a) * a + (p.d - p.a) * b; bool roof = p.n.y < -.72f; var g = GrainOf(CutAt(c), roof);
                        // big calm blocks and broken places take turns along the wall
                        float where = .5f + .5f * Noise(c.x * .16f, c.y * .22f + 90, c.z * .16f), big = Mathf.Pow((float)r.NextDouble(), Mathf.Lerp(3.4f, 1.1f, where)); seeds.Add(new Block { c = c, n = p.n, r = Mathf.Lerp(g.small, g.large, big), k = new Vector3(1, g.flat, 1), roof = roof, q = k.id, g = g });
                    }
                }
            }
            var order = new int[seeds.Count]; var size = new float[seeds.Count]; for (int i = 0; i < order.Length; i++) { order[i] = i; size[i] = -seeds[i].r; } Array.Sort(size, order);
            var blocks = new List<Block>(); var there = new Dictionary<long, List<Block>>(); var dip = new Vector3(Hash(seed, 5, 1), 0, Hash(seed, 5, 2)) * .10f;
            foreach (int i in order)
            {
                var b = seeds[i]; bool ok = true; long at = At(b.c); int reach = Mathf.CeilToInt(b.r * 2 / Cellar);
                for (int x = -reach; x <= reach && ok; x++) for (int y = -reach; y <= reach && ok; y++) for (int z = -reach; z <= reach && ok; z++) { List<Block> l; if (!there.TryGetValue(at + x * Dx + y * Dy + z, out l)) continue; foreach (var e in l) if (Vector3.Dot(e.n, b.n) > .1f && Vector3.Scale(e.c - b.c, b.k).magnitude < (e.r + b.r) * .86f) { ok = false; break; } }
                if (!ok) continue; List<Block> m; if (!there.TryGetValue(at, out m)) there[at] = m = new List<Block>(); m.Add(b); blocks.Add(b);
            }
            // the outlines and heights only look at the rock, so they are worked out side by side. The result does not depend on the order
            Parallel.For(0, blocks.Count, i => Outline(blocks[i], rock, near, there)); blocks.RemoveAll(b => b.poly == null);
            foreach (var b in blocks) { Vector3 ground; float over = Ground(b.c + b.n * .6f, out ground) ? b.c.y - ground.y : 9; b.room = Mathf.Lerp(Out, .42f, Smooth(2.3f, 3.6f, over)); if (Sample(b.c + b.n * (b.room + .45f)) < .05f || !free(b.c, b.r * .8f)) b.room = .05f; }
            Parallel.For(0, blocks.Count, i => Raise(blocks[i], rock)); foreach (var b in blocks) if (b.raise > -5) Finish(o, b, rock, dip);
        }

        void Outline(Block b, List<Piece> rock, Dictionary<long, List<int>> near, Dictionary<long, List<Block>> there)
        {
            var some = new List<int>(); var seen = new HashSet<int>(); var poly = new List<Vector2>(); long at = At(b.c); float wide = b.r * 1.9f + .25f;
            // the rock round it and the way it looks there
            int reach = Mathf.CeilToInt(wide / Cellar); var n = Vector3.zero;
            for (int x = -reach; x <= reach; x++) for (int y = -reach; y <= reach; y++) for (int z = -reach; z <= reach; z++) { List<int> l; if (near.TryGetValue(at + x * Dx + y * Dy + z, out l)) foreach (int i in l) { var p = rock[i]; float d = wide + p.r; if ((p.m - b.c).sqrMagnitude > d * d || Vector3.Dot(p.n, b.n) < .1f || !seen.Add(i)) continue; some.Add(i); d = (p.m - b.c).magnitude / (b.r * 1.2f + .3f); if (d < 1) n += p.n * (p.area * (1 - d * d)); } }
            n = n.sqrMagnitude < 1e-6f ? b.n : n.normalized; Vector3 u, v; Axes(n, out u, out v);
            // its outline: the place that is nearer to it than to the blocks around
            for (int i = 0; i < 8; i++) { float a = (i + .5f) * .7854f; poly.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * wide); } var kk = Vector3.Scale(b.k, b.k); int far = Mathf.CeilToInt((wide + 1.6f) / Cellar);
            for (int x = -far; x <= far; x++) for (int y = -far; y <= far; y++) for (int z = -far; z <= far; z++)
                    {
                        List<Block> l; if (!there.TryGetValue(at + x * Dx + y * Dy + z, out l)) continue; foreach (var e in l)
                        {
                            if (e == b || Vector3.Dot(e.n, b.n) < .1f) continue; var way = Vector3.Scale(e.c - b.c, kk) * 2; float rhs = Vector3.Scale(e.c - b.c, b.k).sqrMagnitude - e.r * e.r + b.r * b.r; var side = new Vector2(Vector3.Dot(way, u), Vector3.Dot(way, v)); float len = side.magnitude; if (len < 1e-3f || rhs > len * wide * 1.09f) continue;
                            List<Vector2> low, high; Split(poly, side / len, rhs / len, out low, out high); poly = low; if (poly.Count < 3) return;
                        }
                    }
            for (int i = 0; i < 3; i++) { float before = Area(poly); if (!Trim(poly, rock, some, b.c, n, u, v)) return; if (Area(poly) > before * .985f) break; } Tidy(poly); if (poly.Count < 3 || Area(poly) < .03f) return;
            float size = 0; foreach (var p in poly) size = Mathf.Max(size, p.sqrMagnitude); size = Mathf.Sqrt(size) + .1f; some.RemoveAll(i => { float d = size + rock[i].r; var q = rock[i].m - b.c; q -= n * Vector3.Dot(q, n); return q.sqrMagnitude > d * d; });
            b.n = n; b.u = u; b.v = v; b.poly = poly; b.some = some;
        }

        /// How a front leans and how far it stands out: at least enough to cover the rock behind it
        static void Raise(Block b, List<Piece> rock)
        {
            var g = b.g; var r = b.dice = new System.Random(unchecked(Mathf.RoundToInt(b.c.x * 50) * 73856093 ^ Mathf.RoundToInt(b.c.y * 50) * 19349663 ^ Mathf.RoundToInt(b.c.z * 50) * 83492791)); Vector3 n = b.n, u = b.u, v = b.v; var poly = b.poly; var some = b.some; float room = b.room; b.raise = -9;
            var lean = new Vector2(((float)r.NextDouble() * 2 - 1) * g.lean, ((float)r.NextDouble() * 2 - 1) * g.lean * .8f - g.lean * .25f) / Mathf.Max(1, b.r / .8f); // a bit more often leaning over
            // high enough to cover the rock behind it
            float raise = 0; bool any = false; for (int pass = 0; pass < 2; pass++)
            {
                raise = -9; for (int i = 0; i < poly.Count; i++) for (int j = 0; j < 3; j++) { var p = j == 2 ? poly[i] * .5f : Vector2.Lerp(poly[i], poly[(i + 1) % poly.Count], j * .5f); float h; if (High(rock, some, b.c + u * p.x + v * p.y, n, out h)) { any = true; raise = Mathf.Max(raise, h - Vector2.Dot(p, lean)); } }
                foreach (int i in some) for (int j = 0; j < 3; j++) { var q = (j == 0 ? rock[i].a : j == 1 ? rock[i].b : rock[i].d) - b.c; var p = new Vector2(Vector3.Dot(q, u), Vector3.Dot(q, v)); if (Inside(poly, p)) raise = Mathf.Max(raise, Vector3.Dot(q, n) - Vector2.Dot(p, lean)); }
                if (!any) return; if (raise <= room) break; lean *= .25f;
            }
            b.lean = lean; b.raise = raise;
        }

        void Finish(ChunkMesh[] o, Block b, List<Piece> rock, Vector3 dip)
        {
            var g = b.g; var r = b.dice; Vector3 n = b.n, u = b.u, v = b.v; var poly = b.poly; var lean = b.lean; float room = b.room, raise = b.raise, y0 = Lie(b.c, dip); int layer = Mathf.FloorToInt(y0 / g.layer); bool vein = !b.roof && Veined(layer, g) && y0 - layer * g.layer < .55f;
            float stands = b.roof ? 0 : g.ledge * (.5f + .5f * Hash(layer, 17, seed % 97));
            raise = Mathf.Min(raise + .015f, room) + Mathf.Max(0, room - Mathf.Max(0, raise)) * Mathf.Clamp01((stands + g.lift * (float)(r.NextDouble() * r.NextDouble()) * 1.6f) / .42f);
            float mo; var tint = (Color)Look(b.c, out mo); float open = Open(b.c + n * .1f, n), shade = (float)r.NextDouble() * 2 - 1; var c = vein ? Color.Lerp(Base(b.c, n, shade * .2f), dye[2], .85f) * 1.12f : Base(b.c, n, shade * .25f); if (o[b.q] == null) o[b.q] = new ChunkMesh { id = b.q };
            // a cut through the front: the part beyond it falls back
            var parts = new List<KeyValuePair<List<Vector2>, Vector3>>(); var plane = new Vector3(lean.x, lean.y, raise); parts.Add(new KeyValuePair<List<Vector2>, Vector3>(new List<Vector2>(poly), plane));
            for (int cuts = b.r > .5f ? 1 + (r.NextDouble() < g.split ? 1 : 0) + (b.r > .85f ? 1 : 0) : 0; cuts > 0; cuts--)
            {
                float a = (float)r.NextDouble() * 6.283f; var side = new Vector2(Mathf.Cos(a), Mathf.Sin(a) / Mathf.Max(1, b.k.y * .7f)).normalized; float s = b.r * (.15f + .35f * (float)r.NextDouble()); var p = parts[0]; List<Vector2> low, high; Split(p.Key, side, s, out low, out high); if (low.Count < 3 || high.Count < 3 || Area(high) < .04f) continue;
                float fall = .14f + .38f * (float)r.NextDouble(); parts[0] = new KeyValuePair<List<Vector2>, Vector3>(low, p.Value); parts.Add(new KeyValuePair<List<Vector2>, Vector3>(high, new Vector3(p.Value.x - side.x * fall, p.Value.y - side.y * fall, p.Value.z + s * fall)));
            }
            int from = o[b.q].v.Count; Front(o[b.q], b.c, n, u, v, poly, parts, rock, b.some, Paint(c, tint, 1 + .10f * shade), tint.a, open); Moss(o[b.q], from, mo, n.y);
        }

        /// The flat parts of the front, and round them the sides that slope back into the rock
        void Front(ChunkMesh o, Vector3 c, Vector3 n, Vector3 u, Vector3 v, List<Vector2> outline, List<KeyValuePair<List<Vector2>, Vector3>> parts, List<Piece> rock, List<int> some, Color32 col, float wet, float open)
        {
            Vector2 mid = Vector2.zero; foreach (var p in outline) mid += p; mid /= outline.Count; float inner = Inner(outline, mid), bevel = -Mathf.Min(.09f, inner * .2f) / Mathf.Max(.05f, inner); int ring = 0;
            Func<Vector2, float> high = p => { float h = 9; foreach (var x in parts) h = Mathf.Min(h, x.Value.x * p.x + x.Value.y * p.y + x.Value.z); return h; };
            foreach (var part in parts)
            {
                var p = part.Key; var m = Vector2.zero; foreach (var x in p) m += x; m /= p.Count; var w = part.Value; var look = Vector3.Cross(u + n * w.x, v + n * w.y).normalized; if (Vector3.Dot(look, n) < 0) look = -look; Func<Vector2, Vector3> on = x => { x = Vector2.Lerp(x, mid, bevel); return c + u * x.x + v * x.y + n * (w.x * x.x + w.y * x.y + w.z); };
                var tone = ring++ == 0 ? (Color)col : (Color)col * (ring == 2 ? .93f : 1.06f); tone.a = wet; for (int i = 0; i < p.Count; i++) One(o, look, on(m), on(p[i]), on(p[(i + 1) % p.Count]), tone, open, Mathf.Min(.3f, inner), 0, 0, .10f);
            }
            // points on the outline where a cut meets it belong to both parts
            var rim = new List<Vector2>(); for (int i = 0; i < outline.Count; i++)
            {
                var a = outline[i]; var b = outline[(i + 1) % outline.Count]; rim.Add(a); var e = b - a; float l = e.sqrMagnitude; var on = new List<float>(); foreach (var part in parts) foreach (var x in part.Key) { float t = Vector2.Dot(x - a, e) / l; if (t > .01f && t < .99f && (a + e * t - x).sqrMagnitude < 1e-6f && !on.Exists(y => Mathf.Abs(y - t) < .004f)) on.Add(t); } on.Sort(); foreach (float t in on) rim.Add(a + e * t);
            }
            var dark = (Color)col * .86f; dark.a = wet; int k = rim.Count; var top = new Vector3[k]; var low = new Vector3[k]; for (int i = 0; i < k; i++) { var x = Vector2.Lerp(rim[i], mid, bevel); top[i] = c + u * x.x + v * x.y + n * high(x); var y = rim[i] + (rim[i] - mid).normalized * .14f; float h; if (!High(rock, some, c + u * y.x + v * y.y, n, out h)) h = high(x) - .3f; low[i] = c + u * y.x + v * y.y + n * (Mathf.Min(h, high(x)) - .16f); }
            for (int i = 0; i < k; i++)
            {
                int j = (i + 1) % k; if ((rim[i] - rim[j]).sqrMagnitude < 1e-4f) continue; var side = u * (rim[i].x + rim[j].x - mid.x * 2) + v * (rim[i].y + rim[j].y - mid.y * 2) + n * .2f; One(o, side, top[i], low[i], low[j], dark, open, 0, .3f, .3f, 0, .85f, .32f, .32f); One(o, side, top[i], low[j], top[j], dark, open, 0, .3f, 0, 0, .85f, .32f, .85f);
            }
        }

        /// Draws the corners in until there is rock behind them, so no block stands past an edge
        static bool Trim(List<Vector2> p, List<Piece> rock, List<int> some, Vector3 c, Vector3 n, Vector3 u, Vector3 v)
        {
            float h; if (!High(rock, some, c, n, out h)) return false;
            for (int i = p.Count - 1; i >= 0; i--) { var a = p[i]; var b = p[(i + 1) % p.Count]; if ((b - a).magnitude > .9f) p.Insert(i + 1, (a + b) * .5f); } // long sides follow the edge better in two halves
            for (int i = 0; i < p.Count; i++)
            {
                float t = 1; for (int k = 1; k <= 8; k++) { var q = p[i] * (k / 8f); if (High(rock, some, c + u * q.x + v * q.y, n, out h) && h > -.38f && h < .6f) continue; t = (k - 1) / 8f; break; } p[i] *= t;
            }
            for (int i = p.Count - 1; i >= 0 && p.Count > 3; i--) { var a = p[(i + p.Count - 1) % p.Count]; var b = p[(i + 1) % p.Count]; if (Mathf.Abs(Turned(a, p[i], b)) < .004f) p.RemoveAt(i); }
            // fronts are cut and filled as if they had no dents: make it so
            var x = new List<Vector2>(p); x.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y)); Round(x, p); return p.Count > 2;
        }

        static void Axes(Vector3 n, out Vector3 u, out Vector3 v) { u = Vector3.Cross(Vector3.up, n); u = u.magnitude < .2f ? Vector3.right - n * n.x : u; u = u.normalized; v = Vector3.Cross(n, u).normalized; if (v.y < 0) { v = -v; u = -u; } }
        /// Height of the rock along n over the plane through p
        static bool High(List<Piece> rock, List<int> some, Vector3 p, Vector3 n, out float h)
        {
            h = -9; bool any = false; foreach (int i in some)
            {
                var k = rock[i]; float d = Vector3.Dot(k.n, n); if (d < .05f) continue; var away = k.m - p; float up = Vector3.Dot(away, n); if (away.sqrMagnitude - up * up > k.r * k.r) continue; float s = Vector3.Dot(k.a - p, k.n) / d; if (s < -1.2f || s > 1.2f || s <= h) continue; var q = p + n * s; if (Vector3.Dot(Vector3.Cross(k.b - k.a, q - k.a), k.n) < -1e-4f || Vector3.Dot(Vector3.Cross(k.d - k.b, q - k.b), k.n) < -1e-4f || Vector3.Dot(Vector3.Cross(k.a - k.d, q - k.d), k.n) < -1e-4f) continue; h = s; any = true;
            }
            return any;
        }
        static bool Inside(List<Vector2> p, Vector2 x) { bool a = false, b = false; for (int i = 0; i < p.Count; i++) { if (Turned(p[i], p[(i + 1) % p.Count], x) < 0) a = true; else b = true; } return !(a && b); }
        /// Corners that lie nearly on each other become one
        static void Tidy(List<Vector2> p) { for (int i = p.Count - 1; i >= 0 && p.Count > 3; i--) if ((p[i] - p[(i + 1) % p.Count]).magnitude < .09f) p.RemoveAt(i); }
        static float Lie(Vector3 p, Vector3 dip) { return p.y + Vector3.Dot(p, dip) + .35f * Noise(p.x * .05f, 61, p.z * .05f); }
        bool Veined(int k, Grain g) { return Hash(k, 41, seed % 79) * .5f + .5f < g.vein; }
    }
}
