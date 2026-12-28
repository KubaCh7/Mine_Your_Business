using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // A sign or a small screen on an object: big pixels and the font of the game's terminals (see docs/UI_STYLE.md).
    // Sits on a Quad with an unlit material. Draw on C, then call Show(). A sign with a fixed text needs no code.
    [RequireComponent(typeof(MeshRenderer))]
    public sealed class PixelPlate : MonoBehaviour
    {
        [SerializeField] private int width = 64, height = 24;
        [SerializeField] private string sign = "";
        [SerializeField] private int signSize = 2;

        // Every pixel becomes a square of this size in the picture the player sees.
        private const int Dot = 4;
        private TermCanvas canvas;
        private Texture2D picture;
        private Material material;

        public TermCanvas C => canvas ??= new TermCanvas(name, width, height);

        private void Start()
        {
            if (sign == "") return;
            var theme = TermTheme.Ice;
            C.Clear(theme.Back);
            C.Frame(0, 0, C.W, C.H, theme.Mid);
            C.Mid((C.H - 7 * signSize) / 2, sign, theme.Pale, signSize);
            Show();
        }

        // A new canvas of another size, for a plate that has to fit its text.
        public void Resize(int w, int h)
        {
            if (canvas != null && canvas.W == w && canvas.H == h) return;
            canvas?.Free();
            canvas = null;
            width = w;
            height = h;
        }

        public void Show()
        {
            C.Send();
            int w = C.W * Dot, h = C.H * Dot;
            if (!picture || picture.width != w || picture.height != h)
            {
                if (picture) Destroy(picture);
                // The canvas has no smaller copies of itself, so from afar its letters would fall apart.
                // This one has them, and close up the squares are large enough to keep sharp edges.
                picture = new Texture2D(w, h, TextureFormat.RGBA32, true)
                    { name = name, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
            }
            var from = C.tex.GetPixels32();
            var to = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    to[x + y * w] = from[x / Dot + y / Dot * C.W];
            picture.SetPixels32(to);
            picture.Apply(true);
            if (!material) material = GetComponent<MeshRenderer>().material;
            material.mainTexture = picture;
        }

        private void OnDestroy()
        {
            canvas?.Free();
            if (picture) Destroy(picture);
            if (material) Destroy(material);
        }
    }
}
