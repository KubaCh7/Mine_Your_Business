using UnityEngine;

namespace CaveTest
{
    /// Powieki gracza: dwa czarne pasy z zaokraglonym brzegiem. Bez rozmycia i efektow, wiec nic nie kosztuja.
    public class Eyelids
    {
        /// 0 = oczy otwarte, 1 = zamkniete
        public float shut; float open = -1; static Texture2D edge; const float Curve = 120;
        /// Smierc: najpierw ciezkie mrugniecie, potem oczy zamykaja sie na dobre. t = sekundy od uderzenia
        public void Dying(float t)
        {
            open = -1; float blink = t < 1.75f ? Ease((t - 1.3f) / .3f) * .72f : Mathf.Lerp(.72f, .22f, Ease((t - 1.75f) / .3f)); shut = t < 2.15f ? blink : Mathf.Lerp(.22f, 1, Ease((t - 2.15f) / .75f));
        }
        public const float Dead = 3.1f;
        /// Przebudzenie w lobby
        public void Wake() { shut = 1; open = 0; }
        public void Clear() { shut = 0; open = -1; }
        public void Tick(float dt) { if (open < 0) return; open += dt; shut = open < 1 ? Mathf.Lerp(1, .45f, Ease((open - .25f) / .5f)) : Mathf.Lerp(.45f, 0, Ease((open - 1) / .7f)); if (open > 1.7f) Clear(); }
        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

        /// true = oczy sa prawie zamkniete, wiec nie ma co rysowac napisow
        public bool Draw(float W, float H)
        {
            if (shut <= .003f) return false; if (!edge) Make(); float y = Mathf.Lerp(-Curve, H / 2 + 2, shut); var was = GUI.color; GUI.color = Color.black;
            if (y > 0) { GUI.DrawTexture(new Rect(0, 0, W, y), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(0, H - y, W, y), Texture2D.whiteTexture); }
            GUI.DrawTextureWithTexCoords(new Rect(0, y, W, Curve), edge, new Rect(0, 0, 1, 1)); GUI.DrawTextureWithTexCoords(new Rect(0, H - y - Curve, W, Curve), edge, new Rect(0, 1, 1, -1)); GUI.color = was; return shut > .8f;
        }
        /// Brzeg powieki: po bokach nizej, na srodku wyzej, z miekkim przejsciem
        static void Make()
        {
            const int w = 128, h = 32; edge = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave }; var c = new Color32[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { float u = (x + .5f) / w * 2 - 1, down = 1 - (y + .5f) / h, lid = .12f + .7f * u * u; c[y * w + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01((lid - down) / .12f + .5f))); }
            edge.SetPixels32(c); edge.Apply(false, true);
        }
    }
}
