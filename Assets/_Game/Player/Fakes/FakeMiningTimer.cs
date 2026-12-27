using UnityEngine;

namespace MineYourBusiness.Player.Fakes
{
    // Test_Antek starts one expedition per session. Server time also covers late joins.
    internal sealed class FakeMiningTimer
    {
        private const int Size = 72;
        private readonly Color32[] pixels = new Color32[Size * Size];
        private Texture2D dial;
        private GUIStyle digits;
        private int lastSecond = -1;
        private string label;

        internal void Tick(double serverTime, int duration)
        {
            duration = Mathf.Max(1, duration);
            int seconds = Mathf.CeilToInt((float)System.Math.Clamp(duration - serverTime, 0, duration));
            if (seconds == lastSecond) return;
            lastSecond = seconds;
            label = $"{seconds / 60:00}:{seconds % 60:00}";
            UpdateDial(seconds / (float)duration);
        }

        internal void Draw()
        {
            if (!dial || Event.current.type != EventType.Repaint) return;
            digits ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold,
                padding = new RectOffset(), normal = { textColor = Color.white }
            };
            float scale = Mathf.Clamp(Screen.height / 900f, .9f, 1.6f);
            digits.fontSize = Mathf.RoundToInt(19 * scale);
            float x = Mathf.Round(Screen.width * .5f - 54 * scale);
            float y = Mathf.Round(16 * scale);
            GUI.DrawTexture(new Rect(x, y, 108 * scale, 38 * scale), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0, new Color(.035f, .065f, .095f, .87f), 0, 9 * scale);
            GUI.DrawTexture(new Rect(x + 9 * scale, y + 5 * scale, 27 * scale, 27 * scale), dial);
            GUI.Label(new Rect(x + 38 * scale, y, 62 * scale, 38 * scale), label, digits);
        }

        private void UpdateDial(float fraction)
        {
            if (!dial)
                dial = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
                    { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };

            float angle = (1 - fraction) * 2 * Mathf.PI;
            var hand = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            Color32 amber = new(255, 190, 60, 255);
            Color32 track = new(77, 93, 103, 255);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var p = new Vector2(x - 35.5f, y - 30.5f);
                float radius = p.magnitude;
                Color32 color = default;
                if (radius <= 29)
                {
                    float a = Mathf.Atan2(p.x, p.y);
                    if (a < 0) a += 2 * Mathf.PI;
                    if (radius >= 24) color = a >= angle ? amber : track;
                    else if (radius <= 20) color = a >= angle
                        ? new Color32(255, 184, 45, 80) : new Color32(35, 48, 59, 255);
                    if (radius <= 4 || (radius <= 18 && Vector2.Dot(p, hand) > 0 &&
                        Mathf.Abs(p.x * hand.y - p.y * hand.x) < 2)) color = Color.white;
                }
                bool crown = (p.y >= 28 && Mathf.Abs(p.x) < 4) ||
                             (p.y >= 34 && Mathf.Abs(p.x) < 10);
                bool button = Mathf.Abs(p.x - p.y) < 8 && p.x + p.y >= 40 && p.x + p.y < 49;
                pixels[y * Size + x] = crown || button ? amber : color;
            }
            dial.SetPixels32(pixels);
            dial.Apply(false);
        }

        internal void Dispose()
        {
            if (dial) Object.Destroy(dial);
        }
    }
}
