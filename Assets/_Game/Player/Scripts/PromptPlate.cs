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
        internal void Draw(string key, string text, float top)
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
            GUI.color = colour;
            GUI.matrix = matrix;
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
