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
        class Block { public Vector3 c, n, k, u, v, front; public float r, room, raise; public int q; public bool roof; public Grain g; public List<Vector2> poly; public List<int> some; public Vector2 lean; public System.Random dice; public Color dye; public Block beside; }

        Grain GrainOf(int cut, bool roof)
        {
            if (Fungal) return new Grain { small = .42f, large = 1.5f, flat = 1.2f, layer = 2.4f, lift = .16f, ledge = .10f, lean = .26f, split = .7f, vein = 0 };
            if (Flooded) return cut == 4 ? new Grain { small = .6f, large = 1.4f, flat = 1.5f, layer = 1.2f, lift = .12f, ledge = .08f, lean = .12f, split = .5f, vein = 0 } : new Grain { small = .32f, large = 1.6f, flat = roof ? 1.1f : 2.2f, layer = .85f, lift = .18f, ledge = .24f, lean = .20f, split = .6f, vein = .14f };
            return new Grain { small = .34f, large = 1.7f, flat = roof ? 1.1f : 1.75f, layer = 1.25f, lift = .22f, ledge = .20f, lean = .24f, split = .75f, vein = .15f };
        }

        const float Cellar = 1.6f, Roof = -.72f;
        /// Things sorted into cells of space, to find what lies near a point. Things in one cell are chained: head is the last one, next leads to the one before
        class Cells
        {
            readonly Vector3 low; readonly int nx, ny, nz; readonly int[] head, next;
            public Cells(Vector3 low, Vector3 high, int count) { this.low = low; nx = (int)((high.x - low.x) / Cellar) + 1; ny = (int)((high.y - low.y) / Cellar) + 1; nz = (int)((high.z - low.z) / Cellar) + 1; head = new int[nx * ny * nz]; next = new int[count]; for (int i = 0; i < head.Length; i++) head[i] = -1; }
            public void Of(Vector3 p, out int x, out int y, out int z) { x = Mathf.Clamp((int)((p.x - low.x) / Cellar), 0, nx - 1); y = Mathf.Clamp((int)((p.y - low.y) / Cellar), 0, ny - 1); z = Mathf.Clamp((int)((p.z - low.z) / Cellar), 0, nz - 1); }
            public void Add(int i, Vector3 p) { int x, y, z; Of(p, out x, out y, out z); x += nx * (y + ny * z); next[i] = head[x]; head[x] = i; }
            public int First(int x, int y, int z) { return x < 0 || y < 0 || z < 0 || x >= nx || y >= ny || z >= nz ? -1 : head[x + nx * (y + ny * z)]; }
            public int Next(int i) { return next[i]; }
        }

        struct Seed { public Vector3 c, n; public float r; public int q, cut; }
        struct Piece { public Vector3 a, b, d, n, m; public float area, r; }

        void Blocks(ChunkMesh[] o, Func<Vector3, float, bool> free)
        {
            // the rock that has to be covered: everything but the ground
            var pieces = new List<Piece>(1 << 17); var pieceOf = new List<int>(1 << 17); var seeds = new List<Seed>(1 << 18); Vector3 low = Vector3.one * 1e6f, high = -low; float widest = 0; var r = new System.Random(seed * 9176 + 41);
            foreach (var k in chunks)
            {
                if (k == null) continue;
                for (int t = 0; t < k.t.Count; t += 3)
                {
                    var p = new Piece { a = k.v[k.t[t]], b = k.v[k.t[t + 1]], d = k.v[k.t[t + 2]] }; p.n = Vector3.Cross(p.b - p.a, p.d - p.a); p.area = p.n.magnitude * .5f; if (p.area < 1e-5f) continue; p.n /= p.area * 2; if (p.n.y > .58f) continue; p.m = (p.a + p.b + p.d) / 3; p.r = Mathf.Max((p.a - p.m).magnitude, Mathf.Max((p.b - p.m).magnitude, (p.d - p.m).magnitude));
                    pieces.Add(p); pieceOf.Add(k.id); low = Vector3.Min(low, p.m); high = Vector3.Max(high, p.m); widest = Mathf.Max(widest, p.r);
                    float want = p.area * 5; for (int i = (int)want + (r.NextDouble() < want - (int)want ? 1 : 0); i > 0; i--)
                    {
                        float a = (float)r.NextDouble(), b = (float)r.NextDouble(); if (a + b > 1) { a = 1 - a; b = 1 - b; } var c = p.a + (p.b - p.a) * a + (p.d - p.a) * b; int cut = CutAt(c); var g = GrainOf(cut, p.n.y < Roof);
                        // big calm blocks and broken places take turns along the wall
                        float where = .5f + .5f * Noise(c.x * .16f, c.y * .22f + 90, c.z * .16f), big = Mathf.Pow((float)r.NextDouble(), Mathf.Lerp(3.4f, 1.1f, where)); seeds.Add(new Seed { c = c, n = p.n, r = Mathf.Lerp(g.small, g.large, big), q = k.id, cut = cut });
                    }
                }
            }
            var rock = pieces.ToArray(); if (rock.Length == 0) return; var near = new Cells(low, high, rock.Length); for (int i = 0; i < rock.Length; i++) near.Add(i, rock[i].m); var hidden = new bool[rock.Length];
            Block[] first; Cells round1; Lay(o, seeds, rock, near, widest, hidden, low, high, free, null, null, out first, out round1);
            // corners and hollows where no big block fits: smaller ones close them, so no dark gaps stay between the blocks
            for (int round = 0; round < 2; round++)
            {
                seeds.Clear(); for (int i = 0; i < rock.Length; i++) if (!hidden[i]) { var p = rock[i]; seeds.Add(new Seed { c = p.m, n = p.n, r = Mathf.Lerp(.3f, round == 0 ? .75f : .45f, (float)r.NextDouble()), q = pieceOf[i], cut = CutAt(p.m) }); }
                Block[] more; Cells them; Lay(o, seeds, rock, near, widest, hidden, low, high, free, first, round1, out more, out them);
            }
        }

        /// Fits blocks round these points against each other, biggest first, and builds them
        void Lay(ChunkMesh[] o, List<Seed> seeds, Piece[] rock, Cells near, float widest, bool[] hidden, Vector3 low, Vector3 high, Func<Vector3, float, bool> free, Block[] big, Cells where, out Block[] all, out Cells there)
        {
            var order = new int[seeds.Count]; var size = new float[seeds.Count]; for (int i = 0; i < order.Length; i++) { order[i] = i; size[i] = -seeds[i].r; } Array.Sort(size, order);
            var blocks = new List<Block>(); there = new Cells(low, high, seeds.Count); var dip = new Vector3(Hash(seed, 5, 1), 0, Hash(seed, 5, 2)) * .10f;
            foreach (int i in order)
            {
                var b = seeds[i]; bool roof = b.n.y < Roof; var g = GrainOf(b.cut, roof); var squash = new Vector3(1, g.flat, 1); bool ok = true; int cx, cy, cz; there.Of(b.c, out cx, out cy, out cz); int reach = Mathf.CeilToInt(b.r * 2 / Cellar);
                // most places are taken by a block close by, so the nearest cells are asked first
                for (int s = 0; s <= reach && ok; s++) for (int x = -s; x <= s && ok; x++) for (int y = -s; y <= s && ok; y++) for (int z = -s; z <= s && ok; z += s > 0 && x > -s && x < s && y > -s && y < s ? s * 2 : 1) for (int j = there.First(cx + x, cy + y, cz + z); j >= 0; j = there.Next(j)) { var e = blocks[j]; var way = Vector3.Scale(e.c - b.c, squash); float full = (e.r + b.r) * .86f; if (way.sqrMagnitude < full * full && Vector3.Dot(e.n, b.n) > .1f) { ok = false; break; } }
                if (!ok) continue; there.Add(blocks.Count, b.c); blocks.Add(new Block { c = b.c, n = b.n, r = b.r, k = squash, roof = roof, q = b.q, g = g });
            }
           
            // the outlines and heights only look at the rock, so they are worked out side by side. The result does not depend on the order
            all = blocks.ToArray(); var laid = all; var cells = there; Parallel.For(0, laid.Length, i => { if (big != null) laid[i].beside = Beside(laid[i], big, where); Outline(laid[i], rock, near, widest, laid, cells, hidden); }); blocks.RemoveAll(b => b.poly == null); foreach (var b in blocks) b.n = b.front;
            Parallel.For(0, blocks.Count, i => { var b = blocks[i]; Vector3 ground; float over = Smoothly(b.c + b.n * .6f, Vector3.down, 14, out ground) ? b.c.y - ground.y : 9; b.room = Mathf.Lerp(Out, .42f, Smooth(2.3f, 3.6f, over)); if (Sample(b.c + b.n * (b.room + .45f)) < .05f || !free(b.c, b.r * .8f)) b.room = .05f; });
            Parallel.For(0, blocks.Count, i => Raise(blocks[i], rock)); Base(Vector3.zero, Vector3.up, 0); // reads the colours once, before the parts share them
            // every part of the cave has its own mesh, so the parts can be built side by side
            var parts = new List<Block>[o.Length]; foreach (var b in blocks) if (b.raise > -5) { if (parts[b.q] == null) parts[b.q] = new List<Block>(); parts[b.q].Add(b); }
            Parallel.For(0, parts.Length, i => { if (parts[i] != null) foreach (var b in parts[i]) Finish(o, b, rock, dip); });
        }

        void Outline(Block b, Piece[] rock, Cells near, float widest, Block[] all, Cells there, bool[] hidden)
        {
            var some = new List<int>(64); var poly = new List<Vector2>(16); var spare = new List<Vector2>(16); int cx, cy, cz; float wide = b.r * 1.9f + .25f;
            // the rock round it and the way it looks there
            int reach = Mathf.CeilToInt((wide + widest) / Cellar); near.Of(b.c, out cx, out cy, out cz); var n = Vector3.zero;
            for (int x = -reach; x <= reach; x++) for (int y = -reach; y <= reach; y++) for (int z = -reach; z <= reach; z++) for (int i = near.First(cx + x, cy + y, cz + z); i >= 0; i = near.Next(i)) { ref var p = ref rock[i]; float d = wide + p.r; if ((p.m - b.c).sqrMagnitude > d * d || Vector3.Dot(p.n, b.n) < .1f ) continue; some.Add(i); d = (p.m - b.c).magnitude / (b.r * 1.2f + .3f); if (d < 1) n += p.n * (p.area * (1 - d * d)); }
            n = n.sqrMagnitude < 1e-6f ? b.n : n.normalized; Vector3 u, v; Axes(n, out u, out v);
            // its outline: the place that is nearer to it than to the blocks around
            for (int i = 0; i < 8; i++) { float a = (i + .5f) * .7854f; poly.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * wide); } var kk = Vector3.Scale(b.k, b.k); int far = Mathf.CeilToInt((wide + 1.6f) / Cellar); float size = Size(poly); there.Of(b.c, out cx, out cy, out cz);
            for (int x = -far; x <= far; x++) for (int y = -far; y <= far; y++) for (int z = -far; z <= far; z++)
                    {
                        for (int i = there.First(cx + x, cy + y, cz + z); i >= 0; i = there.Next(i))
                        {
                            var e = all[i]; if (e == b || Vector3.Dot(e.n, b.n) < .1f) continue; var way = Vector3.Scale(e.c - b.c, kk) * 2; float rhs = Vector3.Scale(e.c - b.c, b.k).sqrMagnitude - e.r * e.r + b.r * b.r; var side = new Vector2(Vector3.Dot(way, u), Vector3.Dot(way, v)); float len = side.magnitude; if (len < 1e-3f || rhs > len * size) continue;
                            Keep(poly, side / len, rhs / len, spare); var was = poly; poly = spare; spare = was; if (poly.Count < 3) return; size = Size(poly);
                        }
                    }
            for (int i = 0; i < 3; i++) { float before = Area(poly); if (!Trim(poly, rock, some, b.c, n, u, v)) return; if (Area(poly) > before * .985f) break; } Tidy(poly); if (poly.Count < 3 || Area(poly) < .03f) return;
            foreach (int i in some) { var q = rock[i].m - b.c; if (Mathf.Abs(Vector3.Dot(q, n)) < .7f && Inside(poly, new Vector2(Vector3.Dot(q, u), Vector3.Dot(q, v)))) hidden[i] = true; }
            size = Size(poly) + .1f; some.RemoveAll(i => { float d = size + rock[i].r; var q = rock[i].m - b.c; q -= n * Vector3.Dot(q, n); return q.sqrMagnitude > d * d; });
            b.front = n; b.u = u; b.v = v; // the others still ask for b.n, so it changes when all are done
            b.poly = poly; b.some = some;
        }

        /// The big block next to a small one, which takes its colour
        static Block Beside(Block b, Block[] big, Cells where)
        {
            Block o = null; float best = 4; int cx, cy, cz; where.Of(b.c, out cx, out cy, out cz);
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) for (int i = where.First(cx + x, cy + y, cz + z); i >= 0; i = where.Next(i)) { var e = big[i]; float d = (e.c - b.c).magnitude - e.r; if (e.raise > -5 && d < best && Vector3.Dot(e.n, b.n) > .1f) { best = d; o = e; } }
            return o;
        }

        /// How a front leans and how far it stands out: at least enough to cover the rock behind it
        static void Raise(Block b, Piece[] rock)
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

        void Finish(ChunkMesh[] o, Block b, Piece[] rock, Vector3 dip)
        {
            var g = b.g; var r = b.dice; Vector3 n = b.n, u = b.u, v = b.v; var poly = b.poly; var lean = b.lean; float room = b.room, raise = b.raise, y0 = Lie(b.c, dip); int layer = Mathf.FloorToInt(y0 / g.layer); bool vein = b.beside == null && !b.roof && Veined(layer, g) && y0 - layer * g.layer < .55f;
            float stands = b.roof ? 0 : g.ledge * (.5f + .5f * Hash(layer, 17, seed % 97));
            raise = Mathf.Min(raise + .015f, room) + Mathf.Max(0, room - Mathf.Max(0, raise)) * Mathf.Clamp01((stands + g.lift * (float)(r.NextDouble() * r.NextDouble()) * 1.6f) / .42f);
            float mo; var tint = (Color)Look(b.c, out mo); float open = Open(b.c + n * .1f, n), shade = (float)r.NextDouble() * 2 - 1; var c = vein ? Color.Lerp(Base(b.c, n, shade * .2f), dye[2], .85f) * 1.12f : b.beside != null ? b.beside.dye * (1 + .06f * shade) : Base(b.c, n, shade * .25f); b.dye = c; if (o[b.q] == null) o[b.q] = new ChunkMesh { id = b.q };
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
        void Front(ChunkMesh o, Vector3 c, Vector3 n, Vector3 u, Vector3 v, List<Vector2> outline, List<KeyValuePair<List<Vector2>, Vector3>> parts, Piece[] rock, List<int> some, Color32 col, float wet, float open)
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
            var dark = (Color)col * .92f; dark.a = wet; int k = rim.Count; var top = new Vector3[k]; var low = new Vector3[k]; for (int i = 0; i < k; i++) { var x = Vector2.Lerp(rim[i], mid, bevel); top[i] = c + u * x.x + v * x.y + n * high(x); var y = rim[i] + (rim[i] - mid).normalized * .14f; float h; if (!High(rock, some, c + u * y.x + v * y.y, n, out h)) h = high(x) - .3f; low[i] = c + u * y.x + v * y.y + n * (Mathf.Min(h, high(x)) - .16f); }
            for (int i = 0; i < k; i++)
            {
                int j = (i + 1) % k; if ((rim[i] - rim[j]).sqrMagnitude < 1e-4f) continue; var side = u * (rim[i].x + rim[j].x - mid.x * 2) + v * (rim[i].y + rim[j].y - mid.y * 2) + n * .2f; One(o, side, top[i], low[i], low[j], dark, open, 0, .3f, .3f, 0, .92f, .52f, .52f); One(o, side, top[i], low[j], top[j], dark, open, 0, .3f, 0, 0, .92f, .52f, .92f);
            }
        }

        /// Draws the corners in until there is rock behind them, so no block stands past an edge
        static bool Trim(List<Vector2> p, Piece[] rock, List<int> some, Vector3 c, Vector3 n, Vector3 u, Vector3 v)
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
        static bool High(Piece[] rock, List<int> some, Vector3 p, Vector3 n, out float h)
        {
            h = -9; bool any = false; foreach (int i in some)
            {
                ref var k = ref rock[i]; float d = Vector3.Dot(k.n, n); if (d < .05f) continue; var away = k.m - p; float up = Vector3.Dot(away, n); if (away.sqrMagnitude - up * up > k.r * k.r) continue; float s = Vector3.Dot(k.a - p, k.n) / d; if (s < -1.2f || s > 1.2f || s <= h) continue; var q = p + n * s; if (Vector3.Dot(Vector3.Cross(k.b - k.a, q - k.a), k.n) < -1e-4f || Vector3.Dot(Vector3.Cross(k.d - k.b, q - k.b), k.n) < -1e-4f || Vector3.Dot(Vector3.Cross(k.a - k.d, q - k.d), k.n) < -1e-4f) continue; h = s; any = true;
            }
            return any;
        }
        /// The part of an outline up to a line, like Split without the rest
        static void Keep(List<Vector2> p, Vector2 n, float at, List<Vector2> low)
        {
            low.Clear(); for (int i = 0; i < p.Count; i++) { var a = p[i]; var b = p[(i + 1) % p.Count]; float x = Vector2.Dot(a, n) - at, y = Vector2.Dot(b, n) - at; if (x <= 0) low.Add(a); if (x < 0 && y > 0 || x > 0 && y < 0) low.Add(a + (b - a) * (x / (x - y))); }
        }
        static float Size(List<Vector2> p) { float o = 0; foreach (var x in p) o = Mathf.Max(o, x.sqrMagnitude); return Mathf.Sqrt(o); }
        static bool Inside(List<Vector2> p, Vector2 x) { bool a = false, b = false; for (int i = 0; i < p.Count; i++) { if (Turned(p[i], p[(i + 1) % p.Count], x) < 0) a = true; else b = true; } return !(a && b); }
        /// Corners that lie nearly on each other become one
        static void Tidy(List<Vector2> p) { for (int i = p.Count - 1; i >= 0 && p.Count > 3; i--) if ((p[i] - p[(i + 1) % p.Count]).magnitude < .09f) p.RemoveAt(i); }
        static float Lie(Vector3 p, Vector3 dip) { return p.y + Vector3.Dot(p, dip) + .35f * Noise(p.x * .05f, 61, p.z * .05f); }
        bool Veined(int k, Grain g) { return Hash(k, 41, seed % 79) * .5f + .5f < g.vein; }
    }
}
