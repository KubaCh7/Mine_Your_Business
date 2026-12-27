using UnityEngine;

namespace MineYourBusiness.Player
{
    // One host-generated recipe travels from the table to the hands and the local camera.
    internal static class MysteryMix
    {
        private static readonly Color32[] Palette =
        {
            new(255, 48, 73, 255), new(255, 120, 25, 255), new(255, 217, 29, 255),
            new(171, 249, 19, 255), new(35, 229, 89, 255), new(12, 229, 166, 255),
            new(23, 218, 253, 255), new(30, 136, 255, 255), new(81, 61, 255, 255),
            new(157, 56, 254, 255), new(236, 54, 248, 255), new(255, 28, 145, 255)
        };

        internal static Color Bottom(int mix) => Palette[mix & 15];
        internal static Color Top(int mix) => Palette[(mix >> 4) & 15];

        internal static int Roll(ref int used)
        {
            // Reserve both colours. The three servings never repeat a colour on one table.
            int Pick(int excluded)
            {
                int start = Random.Range(0, Palette.Length);
                for (int i = 0; i < Palette.Length; i++)
                {
                    int index = (start + i) % Palette.Length;
                    if ((excluded & (1 << index)) == 0) return index;
                }
                throw new System.InvalidOperationException("No free drink colours");
            }
            int a = Pick(used);
            int nearby = 0;
            for (int i = -2; i <= 2; i++) nearby |= 1 << ((a + i + Palette.Length) % Palette.Length);
            int b = Pick(used | nearby);
            used |= (1 << a) | (1 << b);
            return (Random.Range(1, 1 << 22) << 8) | (b << 4) | a;
        }
    }

    // Only the drinking player's HUD draws this overlay. Apparitions have no world objects or AI.
    internal sealed class MysteryVision
    {
        private const int W = 192, H = 108;
        private readonly Color32[] pixels = new Color32[W * H];
        private readonly Texture2D overlay = new Texture2D(W, H, TextureFormat.RGBA32, false)
            { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        private int lastTick = -1, lastMix;
        private bool lastMonochrome;

        internal void Tick(int mix, float age, bool monochrome)
        {
            int tick = Mathf.FloorToInt(age * 30);
            if (tick != lastTick || mix != lastMix || monochrome != lastMonochrome)
            {
                lastTick = tick;
                lastMix = mix;
                lastMonochrome = monochrome;
                Paint(mix, age, monochrome);
                overlay.SetPixels32(pixels);
                overlay.Apply(false);
            }
        }

        internal void Draw(float age, float strength)
        {
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, strength * Mathf.SmoothStep(0, 1, age * 2));
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), overlay);
            GUI.color = old;
        }

        private void Paint(int mix, float age, bool monochrome)
        {
            Color bottom = MysteryMix.Bottom(mix), top = MysteryMix.Top(mix);
            float cycle = Mathf.Repeat(age, 5.4f);
            float blink = Mathf.SmoothStep(0, 1, 1f - Mathf.Abs(cycle - 3.9f) / .97f);
            float ghost = Mathf.SmoothStep(0, 1, 1f - Mathf.Abs(cycle - 1.8f) / 1.05f);
            float side = ((Mathf.FloorToInt(age / 5.4f) + mix) & 1) == 0 ? 1f : -1f;
            float eyeX = side * (.72f - .135f * ghost);
            float eyeY = .14f * Mathf.Sin(age * 1.5f);
            float tilt = .32f * Mathf.Sin(age * 1.1f);
            float aperture = 1.25f - 1.13f * blink;
            float squeeze = .65f + .47f * blink;
            for (int y = 0; y < H; y++)
            {
                float v = (y + .5f) * (2f / H) - 1f;
                float gradient = .5f + .63f * v + .12f * Mathf.Sin(v * 5 + age * 1.8f);
                for (int x = 0; x < W; x++)
                {
                    float u = (x + .5f) * (2f / W) - 1f;
                    Color tint = Color.Lerp(bottom, top, gradient + u * tilt);
                    float radius = Mathf.Sqrt(v * v + u * u * squeeze);
                    float dim = .94f * Mathf.SmoothStep(0, 1, (radius - aperture + .17f) / .38f);
                    float alpha = .19f + .09f * radius;
                    float dx = u - eyeX, dy = v - eyeY;
                    if (ghost > 0 && Mathf.Abs(dx) < .21f && Mathf.Abs(dy) < .36f)
                    {
                        // A shadow with a briefly visible pair of eyes at the edge of vision.
                        float shadow = Mathf.Clamp01(1f - dx * dx * 25f - dy * dy * 8f);
                        dim = Mathf.Max(dim, .68f * ghost * shadow * shadow);
                        float pupil = (Mathf.Abs(dx) - .049f) * 38f;
                        float lid = (dy - .28f * Mathf.Abs(dx)) * 40f;
                        float glint = ghost * Mathf.Clamp01(1f - pupil * pupil - lid * lid);
                        tint = Color.Lerp(tint, Color.white, glint);
                        alpha += glint * .6f;
                        dim *= 1f - glint;
                    }
                    float opacity = dim + alpha * (1f - dim);
                    Color c = tint * (alpha * (1f - dim) / opacity);
                    if (monochrome) c = Color.white * c.grayscale;
                    c.a = opacity;
                    pixels[y * W + x] = c;
                }
            }
        }

        internal void Dispose() => Object.Destroy(overlay);
    }
}
