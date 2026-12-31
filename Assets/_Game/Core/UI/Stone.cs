using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The stone look of the menus and of the drawings over the game: pictures from Core/UI/Resources/Stone and the two
    // fonts. The pictures are PNG files with the ending .bytes, so no import setting can shrink or squash them. They are
    // drawn at twice the size of the layout. The layout counts in units: the window is always 900 units high.
    // For OnGUI, on Repaint: Begin() sets the scale, End() puts the old one back.
    public static class Stone
    {
        public const float High = 900f;
        public static readonly Color Cream = new(.984f, .953f, .886f), Amber = new(1f, .66f, .24f), Soft = new(.83f, .77f, .65f),
            Ink = new(.169f, .102f, .031f), Gold = new(.91f, .53f, .12f), Red = new(.85f, .27f, .17f), Dark = new(.12f, .115f, .13f);

        // Everything is drawn this much visible. Panels use it to come and go.
        public static float Fade = 1f;

        private static readonly Dictionary<string, Texture2D> pictures = new();
        private static readonly Dictionary<int, GUIStyle> styles = new();
        private static Font title, text;
        private static Matrix4x4 matrix;
        private static Color colour;
        private static bool ready;

        // Screen pixels in one unit. A window narrower than 16:10 makes everything smaller, so panels do not collide.
        public static float Unit => Mathf.Min(Screen.height / High, Screen.width / 1440f);

        public static void Begin(float x, float y, float unit, float fade = 1f)
        {
            matrix = GUI.matrix;
            colour = GUI.color;
            Fade = fade;
            GUI.matrix = Matrix4x4.TRS(new Vector3(Mathf.Round(x), Mathf.Round(y), 0f), Quaternion.identity, new Vector3(unit, unit, 1f));
        }

        public static void End()
        {
            GUI.matrix = matrix;
            GUI.color = colour;
            Fade = 1f;
        }

        // A picture by its name, read when it is first needed. A missing one is reported once and drawn as nothing.
        public static Texture2D Get(string name)
        {
            if (pictures.TryGetValue(name, out var picture) && picture) return picture;
            bool sheet = IsSheet(name);
            picture = new Texture2D(2, 2, TextureFormat.RGBA32, !sheet) { name = "Stone " + name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            var file = Resources.Load<TextAsset>("Stone/" + name);
            if (!file || !picture.LoadImage(file.bytes, false))
            {
                Debug.LogError("Stone: there is no picture " + name);
                picture.Reinitialize(1, 1);
                picture.SetPixel(0, 0, Color.clear);
                picture.Apply();
            }
            // The breaking stones are on the screen for half a second: a quarter of the memory is enough for them.
            else if (sheet) picture.Compress(false);
            if (file) Resources.UnloadAsset(file);
            if (picture.width > 1) picture.Apply(false, true);
            pictures[name] = picture;
            return picture;
        }

        private static bool IsSheet(string name) => name.EndsWith("_sheet", System.StringComparison.Ordinal);

        // Reads every picture at once, about a second of work, so call it where nothing moves yet. They stay for the
        // whole game (about 80 MB): reading them when a page opens costs a frame of 50 ms or more each time.
        public static void Ready()
        {
            if (ready) return;
            ready = true;
            var names = new List<string>();
            foreach (var file in Resources.LoadAll<TextAsset>("Stone"))
                if (file.name != StoneBreak.List) names.Add(file.name);
            foreach (string name in names) Get(name);
        }

        public static void Picture(string name, Rect at, float alpha = 1f)
        {
            GUI.color = new Color(1f, 1f, 1f, alpha * Fade);
            GUI.DrawTexture(at, Get(name));
            GUI.color = Color.white;
        }

        // Part of a picture. uv counts from the bottom left corner, like all texture coordinates.
        public static void Part(string name, Rect at, Rect uv, float alpha = 1f)
        {
            GUI.color = new Color(1f, 1f, 1f, alpha * Fade);
            GUI.DrawTextureWithTexCoords(at, Get(name), uv);
            GUI.color = Color.white;
        }

        public static void Fill(Rect at, Color c)
        {
            c.a *= Fade;
            GUI.color = c;
            GUI.DrawTexture(at, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        // A clean stone of any width: slab, slab_dark or slab_gold. The two ends keep their shape, the middle stretches.
        public static void Slab(Rect at, string kind = "slab_dark", float alpha = 1f)
        {
            const float cap = 60f / 676f;
            float end = Mathf.Min(at.height * 60f / 116f, at.width / 2f);
            // The three parts meet on whole screen pixels. Between two pixels a thin line of the world would shine through.
            float left = Whole(at.x + end), right = Whole(at.xMax - end);
            Part(kind, new Rect(at.x, at.y, left - at.x, at.height), new Rect(0f, 0f, cap, 1f), alpha);
            Part(kind, new Rect(left, at.y, right - left, at.height), new Rect(cap, 0f, 1f - 2f * cap, 1f), alpha);
            Part(kind, new Rect(right, at.y, at.xMax - right, at.height), new Rect(1f - cap, 0f, cap, 1f), alpha);
        }

        // The place in the layout that lies on the nearest edge between two screen pixels.
        private static float Whole(float x)
        {
            float scale = GUI.matrix.m00, shift = GUI.matrix.m03;
            return scale > 0f ? (Mathf.Round(x * scale + shift) - shift) / scale : x;
        }

        // k: 0 to 1.
        public static void Meter(Rect at, float k, Color c)
        {
            Fill(at, Dark);
            Fill(new Rect(at.x, at.y, at.width * Mathf.Clamp01(k), at.height), c);
        }

        public static GUIStyle Style(int size, bool big = false, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            int key = size * 32 + (int)anchor * 2 + (big ? 1 : 0);
            if (styles.TryGetValue(key, out var style) && style.font) return style;
            if (!title) title = Resources.Load<Font>("CaveTest/MapTitle");
            if (!text) text = Resources.Load<Font>("CaveTest/MapFont");
            style = new GUIStyle { font = big ? title : text, fontSize = size, alignment = anchor, wordWrap = false, clipping = TextClipping.Overflow };
            style.normal.textColor = Color.white;
            styles[key] = style;
            return style;
        }

        private static readonly GUIContent line = new();

        public static float Wide(string say, int size, bool big = false)
        {
            line.text = say;
            return Style(size, big).CalcSize(line).x;
        }

        // Light letters get a dark edge below, dark ones on gold do not.
        public static void Text(Rect at, string say, int size, Color c, bool big = false, TextAnchor anchor = TextAnchor.MiddleLeft, bool edge = true)
        {
            if (string.IsNullOrEmpty(say) || Event.current.type != EventType.Repaint) return;
            var style = Style(size, big, anchor);
            line.text = say;
            if (edge)
            {
                GUI.color = new Color(.1f, .095f, .11f, .9f * c.a * Fade);
                float down = size > 34 ? 3f : size > 21 ? 2f : 1.5f;
                style.Draw(new Rect(at.x, at.y + down, at.width, at.height), line, false, false, false, false);
            }
            c.a *= Fade;
            GUI.color = c;
            style.Draw(at, line, false, false, false, false);
            GUI.color = Color.white;
        }

        public static Color Mood(TermTone tone, Color normal) =>
            tone == TermTone.Bad ? new Color(1f, .45f, .33f) : tone == TermTone.Warn ? Amber : normal;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            pictures.Clear();
            styles.Clear();
            title = text = null;
            ready = false;
            Fade = 1f;
        }
    }
}
