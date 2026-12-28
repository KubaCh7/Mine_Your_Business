using System;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // A picture made of pixels, drawn from code, with its own 5 x 7 font. Every terminal screen of the game is
    // drawn on one. y counts from the top, like on a screen. The font has capital letters, digits and punctuation
    // (characters from space to 'Z'); small letters are drawn as capitals, anything else leaves a gap.
    // Draw, then call Send() once: the picture is then in tex, ready for a screen in the window or for a material.
    public sealed class TermCanvas
    {
        public readonly int W, H;
        public readonly Texture2D tex;

        private const string Font = "0000000000 00005F0000 0007000700 147F147F14 242A7F2A12 2313086462 3649552250 0005030000 001C224100 0041221C00 14083E0814 08083E0808 0050300000 0808080808 0060600000 2010080402 3E5149453E 00427F4000 4261514946 2141454B31 1814127F10 2745454539 3C4A494930 0171090503 3649494936 064949291E 0036360000 0056360000 0814224100 1414141414 0041221408 0201510906 324979413E 7E1111117E 7F49494936 3E41414122 7F4141221C 7F49494941 7F09090901 3E4149497A 7F0808087F 00417F4100 2040413F01 7F08142241 7F40404040 7F020C027F 7F0408107F 3E4141413E 7F09090906 3E4151215E 7F09192946 4649494931 01017F0101 3F4040403F 1F2040201F 3F4038403F 6314081463 0708700807 6151494543";
        private static byte[] glyph;

        private readonly Color32[] px;
        private int left, top, right, bottom;

        public TermCanvas(string name, int w, int h, FilterMode filter = FilterMode.Point)
        {
            W = w;
            H = h;
            px = new Color32[w * h];
            tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = name, filterMode = filter, wrapMode = TextureWrapMode.Clamp };
            Clip();
            if (glyph != null) return;
            string[] parts = Font.Split(' ');
            glyph = new byte[parts.Length * 5];
            for (int i = 0; i < parts.Length; i++)
                for (int k = 0; k < 5; k++)
                    glyph[i * 5 + k] = Convert.ToByte(parts[i].Substring(k * 2, 2), 16);
        }

        // From now on nothing is drawn outside this rectangle. Without arguments: the whole canvas again.
        public void Clip(int x, int y, int w, int h)
        {
            left = Mathf.Max(0, x);
            top = Mathf.Max(0, y);
            right = Mathf.Min(W, x + w);
            bottom = Mathf.Min(H, y + h);
        }

        public void Clip()
        {
            left = top = 0;
            right = W;
            bottom = H;
        }

        public void Clear(Color32 c)
        {
            for (int i = 0; i < px.Length; i++) px[i] = c;
        }

        public void Dot(int x, int y, Color32 c)
        {
            if (x >= left && x < right && y >= top && y < bottom) px[x + (H - 1 - y) * W] = c;
        }

        public void Box(int x, int y, int w, int h, Color32 c)
        {
            int x0 = Mathf.Max(left, x), x1 = Mathf.Min(right, x + w);
            int y0 = Mathf.Max(top, y), y1 = Mathf.Min(bottom, y + h);
            for (int j = y0; j < y1; j++)
            {
                int row = (H - 1 - j) * W;
                for (int i = x0; i < x1; i++) px[row + i] = c;
            }
        }

        public void Frame(int x, int y, int w, int h, Color32 c)
        {
            Box(x, y, w, 1, c);
            Box(x, y + h - 1, w, 1, c);
            Box(x, y, 1, h, c);
            Box(x + w - 1, y, 1, h, c);
        }

        // A filled ellipse: centre and the two radii.
        public void Disc(float x, float y, float rx, float ry, Color32 c)
        {
            for (int j = (int)(y - ry); j <= y + ry; j++)
                for (int i = (int)(x - rx); i <= x + rx; i++)
                {
                    float a = (i + .5f - x) / rx, b = (j + .5f - y) / ry;
                    if (a * a + b * b <= 1f) Dot(i, j, c);
                }
        }

        public void Line(float x0, float y0, float x1, float y1, Color32 c)
        {
            int n = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)));
            for (int i = 0; i <= n; i++)
            {
                float k = n == 0 ? 0f : i / (float)n;
                Dot(Mathf.RoundToInt(Mathf.Lerp(x0, x1, k)), Mathf.RoundToInt(Mathf.Lerp(y0, y1, k)), c);
            }
        }

        // Width of a text in pixels. z is the size: 1 = letters 5 x 7, 2 = 10 x 14 and so on.
        public static int Wide(string s, int z = 1)
        {
            return s.Length * 6 * z - z;
        }

        public void Text(int x, int y, string s, Color32 c, int z = 1)
        {
            foreach (char q in s)
            {
                int g = char.ToUpperInvariant(q) - 32;
                if (g >= 0 && g * 5 < glyph.Length)
                    for (int i = 0; i < 5; i++)
                        for (int j = 0; j < 7; j++)
                            if ((glyph[g * 5 + i] >> j & 1) != 0) Box(x + i * z, y + j * z, z, z, c);
                x += 6 * z;
            }
        }

        // Text in the middle of the canvas.
        public void Mid(int y, string s, Color32 c, int z = 1)
        {
            Text((W - Wide(s, z)) / 2, y, s, c, z);
        }

        // Text with its middle at x.
        public void Center(int x, int y, string s, Color32 c, int z = 1)
        {
            Text(x - Wide(s, z) / 2, y, s, c, z);
        }

        // Text that ends at x.
        public void Right(int x, int y, string s, Color32 c, int z = 1)
        {
            Text(x - Wide(s, z), y, s, c, z);
        }

        // Pastes a ready picture (rows from the bottom, as in a texture).
        public void Paste(int x, int y, Color32[] p, int w, int h)
        {
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                    Dot(x + i, y + h - 1 - j, p[i + j * w]);
        }

        public void Send()
        {
            tex.SetPixels32(px);
            tex.Apply(false);
        }

        public void Free()
        {
            UnityEngine.Object.Destroy(tex);
        }
    }
}
