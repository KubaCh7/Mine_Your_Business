using UnityEngine;

namespace CaveTest
{
    /// One small picture that takes the plastic look off every surface: angular dabs of paint, grit, scratches and stains.
    /// It is drawn once at the start, so there is no file to download, and every shader reads the same one (CaveGrain.hlsl).
    public static class Grain
    {
        const int N = 512; static Texture2D tex;
        /// Safe to call many times; the first call takes a fraction of a second
        public static void Load()
        {
            if (!tex)
            {
                tex = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "grain", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.HideAndDontSave };
                tex.SetPixels32(Draw(N)); tex.Apply(true, true);
            }
            Shader.SetGlobalTexture("_CaveGrain", tex);
        }
        /// R dabs, G grit, B scratches (1 = none), A stains. The picture repeats without a seam
        public static Color32[] Draw(int n)
        {
            uint r = 90210; var dab = new float[n * n]; var grit = new float[n * n]; var cut = new float[n * n]; var stain = new float[n * n];
            Dabs(dab, n, 15, 26, ref r, 1); Dabs(dab, n, 34, 52, ref r, .55f);
            Clouds(grit, n, 128, 1, ref r); Clouds(grit, n, 256, .9f, ref r); Clouds(grit, n, 48, .5f, ref r);
            Clouds(stain, n, 3, 1, ref r); Clouds(stain, n, 7, .6f, ref r); Clouds(stain, n, 17, .35f, ref r); Clouds(stain, n, 41, .18f, ref r);
            for (int i = 0; i < 70; i++) Scratch(cut, n, ref r);
            Level(dab, .20f); Level(grit, .17f); Level(stain, .20f);
            var c = new Color32[n * n]; for (int i = 0; i < c.Length; i++) c[i] = new Color32(B(dab[i]), B(grit[i]), B(1 - cut[i]), B(stain[i])); return c;
        }
        /// Average .5 and the same strength every time, so the shaders never get lighter or darker
        static void Level(float[] a, float spread) { double s = 0, q = 0; foreach (var x in a) { s += x; q += x * (double)x; } s /= a.Length; float k = spread / Mathf.Sqrt(Mathf.Max(1e-6f, (float)(q / a.Length - s * s))); for (int i = 0; i < a.Length; i++) a[i] = .5f + (a[i] - (float)s) * k; }
        /// Straight-edged patches, wider than high, each with its own tone and a slight slope of the brush
        static void Dabs(float[] o, int n, int w, int h, ref uint r, float power)
        {
            var p = new Vector4[w * h]; for (int i = 0; i < p.Length; i++) p[i] = new Vector4(Rnd(ref r), Rnd(ref r), Rnd(ref r) - .5f, (Rnd(ref r) - .5f) * .9f);
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    float u = x * w / (float)n, v = y * h / (float)n, best = 99, t = 0; int cx = (int)u, cy = (int)v;
                    for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) { var q = p[(cy + j + h) % h * w + (cx + i + w) % w]; float dx = cx + i + q.x - u, dy = cy + j + q.y - v, d = dx * dx + dy * dy; if (d < best) { best = d; t = q.z + (dx + dy) * q.w * .5f; } }
                    o[y * n + x] += t * power;
                }
        }
        static void Clouds(float[] o, int n, int cells, float power, ref uint r)
        {
            var p = new float[cells * cells]; for (int i = 0; i < p.Length; i++) p[i] = Rnd(ref r) - .5f; float k = cells / (float)n;
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    float u = x * k, v = y * k; int a = (int)u, b = (int)v, a1 = (a + 1) % cells, b1 = (b + 1) % cells; u -= a; v -= b; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v);
                    o[y * n + x] += power * Mathf.Lerp(Mathf.Lerp(p[b * cells + a], p[b * cells + a1], u), Mathf.Lerp(p[b1 * cells + a], p[b1 * cells + a1], u), v);
                }
        }
        /// A thin broken line that gets weaker towards its end
        static void Scratch(float[] o, int n, ref uint r)
        {
            float x = Rnd(ref r) * n, y = Rnd(ref r) * n, a = Rnd(ref r) * 6.283f, deep = .35f + .65f * Rnd(ref r); int parts = 2 + (int)(Rnd(ref r) * 4), len = 8 + (int)(Rnd(ref r) * 22), all = parts * len, at = 0;
            for (int i = 0; i < parts; i++)
            {
                a += (Rnd(ref r) - .5f) * 1.5f; float dx = Mathf.Cos(a), dy = Mathf.Sin(a);
                for (int k = 0; k < len; k++, at++, x += dx, y += dy) { float s = deep * (1 - at / (float)all); Dot(o, n, x, y, s); if (at < all / 3) Dot(o, n, x - dy, y + dx, s * .5f); }
            }
        }
        static void Dot(float[] o, int n, float x, float y, float s) { int i = ((int)Mathf.Floor(y) % n + n) % n * n + ((int)Mathf.Floor(x) % n + n) % n; if (o[i] < s) o[i] = s; }
        static byte B(float v) { return (byte)(Mathf.Clamp01(v) * 255 + .5f); }
        static float Rnd(ref uint r) { r ^= r << 13; r ^= r >> 17; r ^= r << 5; return (r & 0xFFFFFF) / 16777216f; }
    }
}
