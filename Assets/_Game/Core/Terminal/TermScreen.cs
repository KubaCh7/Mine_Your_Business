using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // Puts a page on the window and gives it the keys and the mouse.
    //   Full page: a dark backdrop and the page as large as it fits, in the middle of the window.
    //   Panel: the page in a corner, every page pixel a whole number of screen pixels. The game stays visible.
    // Both open like an old tube: a bright line that widens and then grows in height. Scanlines and a faint band of
    // light run over the picture.
    // Use: set Open, call Tick() from Update or LateUpdate and Draw() from OnGUI. Call Free() when the owner goes away.
    // Keys and mouse are read from the Input System (Keyboard.current, Mouse.current), the same way the game reads
    // them everywhere else. OnGUI is used for drawing only, so a page never depends on IMGUI input events.
    public sealed class TermScreen
    {
        // Every screen that exists right now. Tests find a screen here by the name of its page.
        public static IReadOnlyList<TermScreen> All => all;

        public readonly TermPage Page;
        // What the owner wants. The screen opens and closes by itself, with the tube animation.
        public bool Open;

        // 0 = hidden, 1 = fully open.
        public float Shown { get; private set; }
        // Fully open: the page takes keys and clicks.
        public bool Live => Open && Shown > .9f;
        // Where the page is on the window, in pixels from the top left corner.
        public Rect Area { get; private set; }

        private readonly bool panel;
        private TextAnchor corner;
        private int marginX, marginY;
        private Texture2D lines;
        private byte linesScan;
        private RenderTexture fitted;
        private float drawn = -1f, eraseAt;
        private long seen;

        // A full page.
        public TermScreen(TermPage page)
        {
            Page = page;
            all.Add(this);
            Hook();
        }

        // A panel in a corner of the window. margin is the distance from the window edges in page pixels;
        // give marginY as well when the distance from the top or bottom edge is a different one.
        public TermScreen(TermPage page, TextAnchor corner, int margin = 6, int marginY = -1) : this(page)
        {
            panel = true;
            this.corner = corner;
            marginX = margin;
            this.marginY = marginY < 0 ? margin : marginY;
        }

        // Another place for a panel, in the same numbers as above.
        public void Move(TextAnchor corner, int marginX, int marginY)
        {
            this.corner = corner;
            this.marginX = marginX;
            this.marginY = marginY;
        }

        // Once per frame: animation, input, and a new picture 25 times a second.
        public void Tick()
        {
            Place();
            float was = Shown;
            Shown = Mathf.MoveTowards(Shown, Open ? 1f : 0f, Time.unscaledDeltaTime * (Open ? 2.2f : 4f));
            if (Shown <= 0f)
            {
                seen = count;
                return;
            }
            if (was <= 0f) Page.Wake();
            if (Live) Page.Keys(Read());
            else seen = count;
            float t = Time.unscaledTime;
            if (Page.Slab.x > 0f)
            {
                Page.Beat(t);
                drawn = t;
                return;
            }
            if (t >= drawn && t < drawn + .04f) return;
            Page.Paint(t, Mathf.Clamp(t - drawn, 0f, .1f));
            Page.C.Send();
            drawn = t;
            Fit();
        }

        // The trailer has no boxes in the corners.
        internal static bool Hidden;

        // From OnGUI. Only the repaint draws; input events are not used.
        public void Draw()
        {
            if (Hidden) return;
            if (Shown <= 0f || drawn < 0f || Event.current == null || Event.current.type != EventType.Repaint) return;
            if (Page.Slab.x > 0f)
            {
                // Stone fades in and settles by a few units, away from its edge of the window.
                float k = Mathf.SmoothStep(0f, 1f, Shown), side = (int)corner / 3 == 0 ? -1f : 1f;
                Stone.Begin(Area.x, Area.y + side * (1f - k) * 14f * Stone.Unit, Stone.Unit, k);
                Page.Carve();
                Stone.End();
                return;
            }
            var matrix = GUI.matrix;
            var colour = GUI.color;
            GUI.matrix = Matrix4x4.identity;
            var theme = Page.T;
            float ox = Mathf.Clamp01(Shown * 2.4f), oy = Mathf.Clamp01((Shown - .38f) / .62f);
            oy = oy * oy * (3f - 2f * oy);
            if (!panel)
            {
                var back = theme.Backdrop;
                back.a = Mathf.Clamp01(Shown * 3f);
                Fill(new Rect(0f, 0f, Screen.width, Screen.height), back);
            }
            float tall = Mathf.Max(oy, .006f);
            var r = new Rect(Area.x + Area.width * (1f - ox) / 2f, Area.y + Area.height * (1f - tall) / 2f, Area.width * ox, Area.height * tall);
            if (oy < .02f) Fill(r, theme.Flash);
            else
            {
                GUI.DrawTexture(r, fitted ? (Texture)fitted : Page.C.tex);
                GUI.DrawTextureWithTexCoords(r, Lines(theme.Scan), new Rect(0f, 0f, 1f, Page.H / 2f));
                float band = Mathf.Repeat(Time.unscaledTime * .13f, 1.3f) - .15f;
                Fill(new Rect(r.x, r.y + r.height * Mathf.Clamp01(band), r.width, r.height * .11f * Mathf.Clamp01((1f - band) * 9f)),
                    new Color(1f, 1f, 1f, .02f));
            }
            GUI.color = colour;
            GUI.matrix = matrix;
        }

        public void Free()
        {
            all.Remove(this);
            if (lines) Object.Destroy(lines);
            if (fitted)
            {
                fitted.Release();
                Object.Destroy(fitted);
            }
            Page.Free();
        }

        // Input System pointer position (pixels from the bottom left corner of the window) to page pixels.
        public Vector2 ToPage(Vector2 pointer)
        {
            if (Area.width < 1f) return -Vector2.one;
            return new Vector2((pointer.x - Area.x) / Area.width * Page.W, (Screen.height - pointer.y - Area.y) / Area.height * Page.H);
        }

        // The middle of a named part of the page (see TermPage.Find) as an Input System pointer position.
        // Tests aim a simulated mouse with it.
        public bool PointerAt(string name, out Vector2 pointer)
        {
            pointer = default;
            if (Area.width < 1f || !Page.Find(name, out var part)) return false;
            float x = Area.x + (part.x + part.width / 2f) / Page.W * Area.width;
            float y = Area.y + (part.y + part.height / 2f) / Page.H * Area.height;
            pointer = new Vector2(x, Screen.height - y);
            return true;
        }

        private void Place()
        {
            float sw = Screen.width, sh = Screen.height;
            if (!panel)
            {
                float w = Mathf.Min(sw, sh * Page.W / Page.H), h = w * Page.H / Page.W;
                Area = new Rect(Mathf.Round((sw - w) / 2f), Mathf.Round((sh - h) / 2f), w, h);
                return;
            }
            // About the pixel size a full page has in this window, as a whole number. In between it leans to the larger
            // one: a panel that is a little big reads better than one that is too small.
            // Stone panels scale freely; their margins count in the same page pixels, 2.5 units each.
            bool stone = Page.Slab.x > 0f;
            int k = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(sw / TermPage.FullW, sh / TermPage.FullH) + .6f));
            float pw = stone ? Page.Slab.x * Stone.Unit : Page.W * k, ph = stone ? Page.Slab.y * Stone.Unit : Page.H * k;
            float mx = marginX * (stone ? 2.5f * Stone.Unit : k), my = marginY * (stone ? 2.5f * Stone.Unit : k);
            int column = (int)corner % 3, line = (int)corner / 3;
            float x = column == 0 ? mx : column == 1 ? (sw - pw) / 2f : sw - pw - mx;
            float y = line == 0 ? my : line == 1 ? (sh - ph) / 2f : sh - ph - my;
            Area = new Rect(Mathf.Round(x), Mathf.Round(y), pw, ph);
        }

        private TermKeys Read()
        {
            var k = new TermKeys { Pointer = -Vector2.one, Typed = Take() };
            var mouse = Mouse.current;
            if (mouse != null)
            {
                k.Pointer = ToPage(mouse.position.ReadValue());
                k.Click = mouse.leftButton.wasPressedThisFrame;
            }
            var keys = Keyboard.current;
            if (keys == null) return k;
            k.UpArrow = keys.upArrowKey.wasPressedThisFrame;
            k.DownArrow = keys.downArrowKey.wasPressedThisFrame;
            k.LeftArrow = keys.leftArrowKey.wasPressedThisFrame;
            k.RightArrow = keys.rightArrowKey.wasPressedThisFrame;
            k.Enter = keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame;
            k.Esc = keys.escapeKey.wasPressedThisFrame;
            k.Delete = keys.deleteKey.wasPressedThisFrame;
            // Backspace repeats while it is held.
            float t = Time.unscaledTime;
            if (keys.backspaceKey.wasPressedThisFrame)
            {
                k.Backspace = true;
                eraseAt = t + .4f;
            }
            else if (keys.backspaceKey.isPressed && t >= eraseAt)
            {
                k.Backspace = true;
                eraseAt = t + .05f;
            }
            bool command = keys.leftCtrlKey.isPressed || keys.rightCtrlKey.isPressed || keys.leftMetaKey.isPressed || keys.rightMetaKey.isPressed;
            if (command)
            {
                // Ctrl with a letter is a shortcut, not a move on the page.
                if (keys.vKey.wasPressedThisFrame) k.Pasted = GUIUtility.systemCopyBuffer;
                return k;
            }
            k.W = keys.wKey.wasPressedThisFrame;
            k.S = keys.sKey.wasPressedThisFrame;
            k.A = keys.aKey.wasPressedThisFrame;
            k.D = keys.dKey.wasPressedThisFrame;
            k.E = keys.eKey.wasPressedThisFrame;
            return k;
        }

        // Where a page pixel is not a whole number of screen pixels, the page is first enlarged by a whole number
        // and that picture is then fitted smoothly. The letters keep even strokes at every window size.
        private void Fit()
        {
            float scale = Area.width / Page.W;
            bool whole = scale >= 1f && Mathf.Abs(scale - Mathf.Round(scale)) < .01f;
            int k = Mathf.Clamp(Mathf.CeilToInt(scale - .01f), 1, 4);
            if (fitted && (whole || fitted.width != Page.W * k))
            {
                fitted.Release();
                Object.Destroy(fitted);
                fitted = null;
            }
            if (whole) return;
            if (!fitted)
                fitted = new RenderTexture(Page.W * k, Page.H * k, 0, RenderTextureFormat.ARGB32)
                {
                    name = Page.C.tex.name + " (fitted)", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
            var active = RenderTexture.active;
            Graphics.Blit(Page.C.tex, fitted);
            RenderTexture.active = active;
        }

        private Texture2D Lines(byte scan)
        {
            if (lines && linesScan == scan) return lines;
            if (lines) Object.Destroy(lines);
            linesScan = scan;
            lines = new Texture2D(1, 4, TextureFormat.RGBA32, false) { name = "Terminal scanlines", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat };
            lines.SetPixels32(new[] { new Color32(0, 0, 0, scan), new Color32(0, 0, 0, scan), new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0) });
            lines.Apply(false);
            return lines;
        }

        private static void Fill(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        // ---------- typed characters ----------
        // Every keyboard reports the characters it types. They are kept in a small ring; each screen takes the ones
        // that arrived since it last looked, and skips what was typed while it was closed.

        private static readonly List<TermScreen> all = new List<TermScreen>();
        private static readonly char[] ring = new char[64];
        private static long count;
        private static bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            hooked = false;
            all.Clear();
        }

        private static void Hook()
        {
            if (hooked) return;
            hooked = true;
            InputSystem.onDeviceChange -= OnDevice;
            InputSystem.onDeviceChange += OnDevice;
            foreach (var device in InputSystem.devices)
                if (device is Keyboard keyboard)
                {
                    keyboard.onTextInput -= OnText;
                    keyboard.onTextInput += OnText;
                }
        }

        private static void OnDevice(InputDevice device, InputDeviceChange change)
        {
            if (!(device is Keyboard keyboard)) return;
            keyboard.onTextInput -= OnText;
            if (change != InputDeviceChange.Removed) keyboard.onTextInput += OnText;
        }

        private static void OnText(char ch)
        {
            ring[count++ & 63] = ch;
        }

        private string Take()
        {
            if (seen == count) return null;
            var text = new StringBuilder();
            for (long i = System.Math.Max(seen, count - ring.Length); i < count; i++) text.Append(ring[i & 63]);
            seen = count;
            return text.ToString();
        }
    }
}
