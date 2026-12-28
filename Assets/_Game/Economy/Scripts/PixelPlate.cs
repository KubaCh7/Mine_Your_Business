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

        private TermCanvas canvas;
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
            if (!material) material = GetComponent<MeshRenderer>().material;
            material.mainTexture = C.tex;
        }

        private void OnDestroy()
        {
            canvas?.Free();
            if (material) Destroy(material);
        }
    }
}
