using TMPro;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The green digital lettering of holograms and screens. Font: VT323, Open Font License.
    public static class GameFont
    {
        public static readonly Color Green = new(.06f, 1f, .20f);
        private static readonly Color Edge = new(0f, .16f, .05f);
        private static Font source;
        private static TMP_FontAsset digital;

        // For OnGUI screens: style.font = GameFont.Source.
        public static Font Source => source ? source : source = Resources.Load<Font>("Fonts/VT323-Regular");

        // Built from the font file when first needed. Letters are added to it as texts use them.
        public static TMP_FontAsset Digital
        {
            get
            {
                if (digital || !Source) return digital;
                digital = TMP_FontAsset.CreateFontAsset(Source);
                digital.name = "VT323 digital";
                // A dark edge keeps the letters readable without a panel behind them.
                var material = digital.material;
                material.SetColor(ShaderUtilities.ID_OutlineColor, Edge);
                material.SetFloat(ShaderUtilities.ID_OutlineWidth, .28f);
                material.SetFloat(ShaderUtilities.ID_FaceDilate, .24f);
                // Above 1, so the letters glow instead of going grey in the colour grading.
                material.SetColor(ShaderUtilities.ID_FaceColor, new Color(1.35f, 1.35f, 1.35f, 1f));
                material.EnableKeyword("OUTLINE_ON");
                return digital;
            }
        }

        public static void Apply(TMP_Text text)
        {
            if (Digital) text.font = Digital;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            source = null;
            digital = null;
        }
    }
}
