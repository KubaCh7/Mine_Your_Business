using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The hint under the crosshair ("E  PICK UP ORE") in the look of the game's terminals: a key and a line of text.
    // As wide as its text and without the opening animation of a panel, because it comes and goes all the time.
    internal sealed class PromptPlate
    {
        private const int Tall = 19;
        private readonly TermCanvas canvas = new TermCanvas("Prompt", 360, Tall);
        private string shown;
        private int wide;

        // Call it from OnGUI on Repaint. top is the distance from the top of the window in pixels.
        // done: how much of a held key is through, a line that fills up along the bottom. Below zero there is no line.
        internal void Draw(string key, string text, float top, float done = -1f)
        {
            string line = key + "\n" + text;
            if (line != shown)
            {
                shown = line;
                Paint(key, text);
            }
            // The same pixel size as the panels of the terminal kit.
            int k = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(Screen.width / (float)TermPage.FullW, Screen.height / (float)TermPage.FullH) + .6f));
            var area = new Rect(Mathf.Round((Screen.width - wide * k) / 2f), Mathf.Round(Mathf.Min(top, Screen.height - (Tall + 4) * k)), wide * k, Tall * k);
            var matrix = GUI.matrix;
            var colour = GUI.color;
            GUI.matrix = Matrix4x4.identity;
            GUI.color = Color.white;
            GUI.DrawTextureWithTexCoords(area, canvas.tex, new Rect(0, 0, wide / (float)canvas.W, 1));
            if (done >= 0f)
            {
                GUI.color = TermTheme.Ice.Ink;
                GUI.DrawTexture(new Rect(area.x + k, area.yMax - 2 * k, Mathf.Round((wide - 2) * Mathf.Clamp01(done)) * k, k), Texture2D.whiteTexture);
            }
            GUI.color = colour;
            GUI.matrix = matrix;
        }

        // The strength of a throw while it is wound up, at the place of the hint.
        internal void Meter(float level, float top)
        {
            int k = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(Screen.width / (float)TermPage.FullW, Screen.height / (float)TermPage.FullH) + .6f));
            const int width = 84, height = 8;
            var theme = TermTheme.Ice;
            float x = Mathf.Round((Screen.width - width * k) / 2f), y = Mathf.Round(top);
            var colour = GUI.color;
            void Fill(int left, int up, float w, int h, Color c)
            {
                GUI.color = c;
                GUI.DrawTexture(new Rect(x + left * k, y + up * k, w * k, h * k), Texture2D.whiteTexture);
            }
            Fill(0, 0, width, height, theme.Mid);
            Fill(1, 1, width - 2, height - 2, theme.Back);
            Fill(2, 2, (width - 4) * Mathf.Clamp01(level), height - 4, level >= 1f ? theme.Warn : theme.Ink);
            GUI.color = colour;
        }

        internal void Free() => canvas.Free();

        private void Paint(string key, string text)
        {
            var theme = TermTheme.Ice;
            int cap = TermCanvas.Wide(key) + 8;
            wide = Mathf.Min(canvas.W, cap + TermCanvas.Wide(text) + 19);
            canvas.Clear(theme.Back);
            canvas.Frame(0, 0, wide, Tall, theme.Mid);
            canvas.Box(3, 3, cap, Tall - 6, theme.Warn);
            canvas.Text(7, 6, key, theme.Back);
            canvas.Text(cap + 10, 6, text, theme.Pale);
            canvas.Send();
        }
    }
}
