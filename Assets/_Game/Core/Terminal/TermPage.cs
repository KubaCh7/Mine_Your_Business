using System;
using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Core
{
    public enum TermTone { Normal, Warn, Bad }

    // Ready: bright and blinking, E or a click presses it. Busy: a bar that fills. Off: only a frame. Sealed: off, in red.
    public enum TermButton { Ready, Busy, Off, Sealed }

    // One frame of input for a page. TermScreen reads it from the Input System.
    public struct TermKeys
    {
        public Vector2 Pointer;   // page pixels, (-1, -1) when there is no mouse
        public bool Click;
        public bool W, S, A, D, E;
        public bool UpArrow, DownArrow, LeftArrow, RightArrow, Enter, Esc;
        public bool Backspace, Delete;
        public string Typed;      // characters typed in this frame, or null
        public string Pasted;     // the clipboard when Ctrl+V was pressed, or null
    }

    // A line of text the player types. By default it takes digits and dots, so W, S and E keep moving the page.
    public sealed class TermField
    {
        public string Text = "";
        public int Max = 15;
        // The characters the field takes. null = everything the font can draw.
        public string Allowed = "0123456789.";

        // True when letters can be typed. The page then moves with the arrows and Enter only.
        public bool Letters
        {
            get
            {
                if (Allowed == null) return true;
                foreach (char ch in Allowed)
                    if (char.IsLetter(ch)) return true;
                return false;
            }
        }

        public bool Type(char ch)
        {
            ch = char.ToUpperInvariant(ch);
            // The number pad of many keyboard layouts types a comma where a dot is meant.
            if (ch == ',' && Allowed != null && Allowed.IndexOf(',') < 0 && Allowed.IndexOf('.') >= 0) ch = '.';
            if (ch < ' ' || ch > 'Z' || Text.Length >= Max) return false;
            if (Allowed != null && Allowed.IndexOf(ch) < 0) return false;
            Text += ch;
            return true;
        }

        public void Erase()
        {
            if (Text.Length > 0) Text = Text.Substring(0, Text.Length - 1);
        }

        public void Clear()
        {
            Text = "";
        }

        // Pasting replaces the text. A clipboard with nothing usable in it changes nothing.
        public void Paste(string clipboard)
        {
            if (string.IsNullOrEmpty(clipboard)) return;
            string old = Text;
            Text = "";
            foreach (char ch in clipboard) Type(ch);
            if (Text.Length == 0) Text = old;
        }
    }

    // One page of a terminal, drawn in pixels on its own canvas. A full page is 640 x 360 and uses the layout of the
    // lift computer: a list of rows on the left, the chosen row on the right (big title, picture, a few lines, one
    // big button), a header bar and a footer with the keys. A page can also be small, for a panel in a corner.
    // Write Draw() with the ready parts below; TermScreen shows the page and passes it the keys and the mouse.
    // Everything that can be clicked gives its rectangle to Zone(), so the mouse and the picture always agree.
    public abstract class TermPage
    {
        public const int FullW = 640, FullH = 360;
        // Lift layout: the list column and the pane on the right.
        public const int ListX = 16, ListW = 186, RowH = 27, RowStep = 37, PaneX = 340, PaneW = 284;

        public readonly string Name;
        public readonly TermCanvas C;
        public readonly int W, H;
        public TermTheme T;
        // Pointer in page pixels. TermScreen sets it.
        public Vector2 Mouse = -Vector2.one;
        // How many rows the list has. W, S and the arrows stay inside 0 .. Rows - 1.
        public int Rows = 1;
        // Esc and a click on the exit label in the footer.
        public Action Exit;

        public int Row { get; private set; }

        // Time of this paint, seconds since the row changed, and the shared blink (on for .6 of every second).
        protected float Now, Since;
        protected bool Blink;
        // Margins and bar heights. A small page is tighter.
        protected readonly int Pad, HeadH, FootH;

        private struct Spot
        {
            public RectInt area;
            public Action act, hover;
            public string name;
        }

        private readonly List<Spot> spots = new List<Spot>();
        private Action primary;
        private TermField field;
        private bool fresh = true;
        private Vector2 rest;

        protected TermPage(string name, TermTheme theme, int w = FullW, int h = FullH)
        {
            Name = name;
            C = new TermCanvas(name, w, h);
            W = w;
            H = h;
            T = theme;
            bool small = w < 400;
            Pad = small ? 8 : 16;
            HeadH = small ? 17 : 21;
            FootH = small ? 16 : 26;
        }

        protected abstract void Draw();

        // A panel of stone instead of pixels (see Core/UI/Stone.cs) gives its size here, in units of a window 900 high,
        // and draws itself in Carve(). It has no canvas picture, so its Draw() is never called.
        public virtual Vector2 Slab => Vector2.zero;
        public virtual void Carve() { }

        internal void Beat(float t)
        {
            Now = t;
            Blink = Mathf.Repeat(t, 1f) < .6f;
        }

        // Called once when the row changed.
        protected virtual void OnSelect() { }

        // False keeps the chosen row where it is, for example while the page is busy.
        protected virtual bool CanSelect(int row)
        {
            return true;
        }

        // A and D, or the left and right arrows.
        protected virtual void Side(int direction) { }

        // Draws the page into its canvas. t is a running clock, dt the time since the last paint.
        public void Paint(float t, float dt)
        {
            spots.Clear();
            primary = null;
            field = null;
            Now = t;
            Since += dt;
            Blink = Mathf.Repeat(t, 1f) < .6f;
            C.Clip();
            Draw();
            C.Clip();
        }

        // The page was just opened: titles and lines type themselves again, and a pointer that happens to rest on a
        // row does not choose it until it moves.
        public void Wake()
        {
            Since = 0f;
            fresh = true;
        }

        public void Free()
        {
            C.Free();
        }

        // ---------- input ----------

        public void Keys(TermKeys k)
        {
            Mouse = k.Pointer;
            // The pointer chooses only when it has really moved since it last did, however slowly.
            if (fresh) rest = Mouse;
            else if ((Mouse - rest).sqrMagnitude > 1f)
            {
                rest = Mouse;
                Hover();
            }
            fresh = false;
            bool letters = field != null && field.Letters;
            if (k.UpArrow || (k.W && !letters)) Step(-1);
            if (k.DownArrow || (k.S && !letters)) Step(1);
            if (k.LeftArrow || (k.A && !letters)) Side(-1);
            if (k.RightArrow || (k.D && !letters)) Side(1);
            if (field != null)
            {
                if (k.Typed != null)
                    foreach (char ch in k.Typed) field.Type(ch);
                if (k.Backspace) field.Erase();
                if (k.Delete) field.Clear();
                if (k.Pasted != null) field.Paste(k.Pasted);
            }
            if (k.Enter || (k.E && !letters)) Press();
            if (k.Esc) Leave();
            if (k.Click) Click();
        }

        public void Select(int row)
        {
            row = Mathf.Clamp(row, 0, Mathf.Max(0, Rows - 1));
            if (row == Row || !CanSelect(row)) return;
            Row = row;
            Since = 0f;
            OnSelect();
        }

        public void Step(int direction)
        {
            Select(Row + direction);
        }

        // E or Enter: the big button, when it is ready.
        public void Press()
        {
            primary?.Invoke();
        }

        public void Leave()
        {
            Exit?.Invoke();
        }

        // The mouse button: whatever is under the pointer.
        public void Click()
        {
            for (int i = spots.Count - 1; i >= 0; i--)
            {
                if (!Over(spots[i].area)) continue;
                spots[i].act?.Invoke();
                return;
            }
        }

        // Where a named part was drawn in the last paint, in page pixels. Rows are "row0", "row1"..., the big button
        // is "button", the exit label "exit", a field "field". Tests use it to aim a simulated pointer.
        public bool Find(string name, out RectInt area)
        {
            for (int i = spots.Count - 1; i >= 0; i--)
            {
                if (spots[i].name != name) continue;
                area = spots[i].area;
                return true;
            }
            area = default;
            return false;
        }

        private void Hover()
        {
            for (int i = spots.Count - 1; i >= 0; i--)
            {
                if (!Over(spots[i].area)) continue;
                spots[i].hover?.Invoke();
                return;
            }
        }

        protected bool Over(RectInt r)
        {
            return Mouse.x >= r.x && Mouse.x < r.xMax && Mouse.y >= r.y && Mouse.y < r.yMax;
        }

        // Registers a rectangle that reacts to a click and says whether the pointer is over it right now.
        // hover runs when the pointer moves onto it or inside it.
        protected bool Zone(int x, int y, int w, int h, Action act, string name = null, Action hover = null)
        {
            var area = new RectInt(x, y, w, h);
            spots.Add(new Spot { area = area, act = act, name = name, hover = hover });
            return Over(area);
        }

        // ---------- colours ----------

        protected Color32 Tone(TermTone tone, Color32 normal)
        {
            return tone == TermTone.Warn ? T.Warn : tone == TermTone.Bad ? T.Bad : normal;
        }

        protected static Color32 Shade(Color32 c, float k)
        {
            return TermTheme.Shade(c, k);
        }

        // ---------- parts of the lift look ----------

        // Dark background with the dot grid.
        protected void Background()
        {
            C.Clear(T.Back);
            for (int y = 8; y < H; y += 16)
                for (int x = 8; x < W; x += 16)
                    C.Dot(x, y, T.Grid);
        }

        // Bar at the top: name of the terminal on the left, status in the middle, a short fact on the right.
        protected void Header(string left, string middle = null, string right = null, TermTone tone = TermTone.Normal)
        {
            C.Box(0, 0, W, HeadH, T.Deep);
            C.Box(0, HeadH, W, 1, T.Mid);
            int y = (HeadH - 7) / 2;
            C.Text(Pad, y, left, T.Ink);
            if (middle != null) C.Mid(y, middle, Tone(tone, T.Pale));
            if (right != null) C.Right(W - Pad, y, right, T.Ink);
        }

        // Line at the bottom: the keys on the left, the way out on the right (it can be clicked).
        protected void Footer(string hints, string exit = "ESC EXIT")
        {
            C.Box(Pad, H - FootH, W - 2 * Pad, 1, T.Dark);
            int y = H - FootH + (FootH - 7) / 2 - 1;
            if (hints != null) C.Text(Pad, y, hints, T.Mid);
            if (exit == null) return;
            int wide = TermCanvas.Wide(exit);
            bool hover = Zone(W - Pad - wide - 10, H - FootH + 2, wide + 10 + Pad, FootH - 2, Leave, "exit");
            C.Text(W - Pad - wide, y, exit, hover ? T.Pale : T.Mid);
        }

        // Where row number index of the list starts.
        public static int RowTop(int index)
        {
            return 45 + index * RowStep;
        }

        // A row of the list on the left. tag is a short word on the right of the row: with tone Warn it blinks
        // (like HERE on the lift), with tone Bad the row is sealed. True when this row is the chosen one.
        // Without press a click chooses the row and the big button of the page does the work. The pointer alone
        // only lights the row up, so it can cross other rows on its way to the button.
        // With press the row is its own button: the pointer chooses it, a click or E runs press.
        protected bool ListRow(int index, string name, string sub = null, string tag = null, TermTone tone = TermTone.Normal,
            Action press = null)
        {
            return RowAt(index, ListX, RowTop(index), ListW, RowH, name, sub, tag, tone, press);
        }

        protected bool RowAt(int index, int x, int y, int w, int h, string name, string sub = null, string tag = null,
            TermTone tone = TermTone.Normal, Action press = null)
        {
            bool on = index == Row;
            Action choose = () => Select(index);
            bool hover = press == null
                ? Zone(x, y, w, h, choose, "row" + index)
                : Zone(x, y, w, h, () => { Select(index); press(); }, "row" + index, choose);
            if (on && press != null) primary = press;
            if (on)
            {
                C.Box(x, y, w, h, T.Dark);
                C.Box(x, y, 3, h, tone == TermTone.Bad ? T.Bad : T.Pale);
            }
            else if (hover) C.Box(x, y, w, h, T.Deep);
            bool two = sub != null && h >= 24;
            int top = two ? y + (h - 17) / 2 : y + (h - 7) / 2;
            C.Text(x + 10, top, name, on ? T.Pale : tone == TermTone.Bad ? T.Mid : T.Ink);
            if (two) C.Text(x + 10, top + 11, sub, T.Mid);
            if (tag != null)
            {
                Color32 ink = tone == TermTone.Bad ? (on ? T.Bad : Shade(T.Bad, .5f))
                    : tone == TermTone.Warn ? (Blink ? T.Warn : Shade(T.Warn, .54f))
                    : on ? T.Ink : T.Mid;
                C.Right(x + w - 8, y + (h - 7) / 2, tag, ink);
            }
            return on;
        }

        // Big title of the pane on the right. It types itself, letter by letter, after the row changed.
        protected void Title(string title, string sub = null, TermTone tone = TermTone.Normal)
        {
            int n = Mathf.Min(title.Length, (int)(Since * 40f));
            C.Text(PaneX, 34, title.Substring(0, n), tone == TermTone.Bad ? T.Mid : T.Pale, 3);
            if (sub != null) C.Text(PaneX, 62, sub, tone == TermTone.Bad ? T.Bad : T.Mid);
            C.Box(PaneX, 74, PaneW, 1, T.Mid);
        }

        // Framed place for a small picture, with corner marks. Draw the picture inside the returned rectangle;
        // C.Clip(r.x, r.y, r.width, r.height) keeps moving things inside it.
        protected RectInt Picture(TermTone tone = TermTone.Normal)
        {
            return PictureAt(PaneX, 84, PaneW, 114, tone);
        }

        protected RectInt PictureAt(int x, int y, int w, int h, TermTone tone = TermTone.Normal)
        {
            C.Frame(x - 1, y - 1, w + 2, h + 2, T.Dark);
            C.Box(x, y, w, h, Shade(T.Back, .55f));
            Corner(x - 3, y - 3, w + 6, h + 6, Tone(tone, T.Ink));
            return new RectInt(x, y, w, h);
        }

        // A few short lines under the picture. They appear one after another; the first is brighter.
        protected void Lines(params string[] text)
        {
            LinesAt(PaneX, 210, text);
        }

        protected void LinesAt(int x, int y, params string[] text)
        {
            for (int i = 0; i < text.Length; i++)
                if (Since > .15f + i * .06f)
                    C.Text(x, y + i * 12, text[i], i == 0 ? T.Ink : T.Mid);
        }

        // One line above the big button. Bad is the red error line.
        protected void Message(string text, TermTone tone = TermTone.Bad)
        {
            MessageAt(PaneX, 264, PaneW, text, tone);
        }

        protected void MessageAt(int x, int y, int w, string text, TermTone tone = TermTone.Bad)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (tone == TermTone.Bad)
            {
                C.Box(x, y, w, 13, T.Bad);
                C.Text(x + 6, y + 3, text, T.Back);
            }
            else if (tone == TermTone.Warn)
            {
                C.Frame(x, y, w, 13, T.Warn);
                C.Text(x + 6, y + 3, text, T.Warn);
            }
            else C.Text(x, y + 3, text, T.Mid);
        }

        // The one big button of the page. E and Enter press it while it is ready. fill is 0-1 for a busy button,
        // note is a small second line, key the letter shown on the left. True when the pointer is over it.
        protected bool Button(string label, Action act, TermButton state = TermButton.Ready, float fill = 0f, string note = null,
            string key = "E")
        {
            return ButtonAt(PaneX, 282, PaneW, 38, label, act, state, fill, note, key);
        }

        protected bool ButtonAt(int x, int y, int w, int h, string label, Action act, TermButton state = TermButton.Ready,
            float fill = 0f, string note = null, string key = "E", string name = "button")
        {
            bool live = state == TermButton.Ready || state == TermButton.Busy;
            bool hover = Zone(x, y, w, h, live ? act : null, name);
            int z = h >= 30 ? 2 : 1;
            bool two = note != null && z == 2;
            int labelX = x + (w - TermCanvas.Wide(label, z)) / 2;
            int labelY = two ? y + 6 : y + (h - 7 * z) / 2;
            if (state == TermButton.Ready)
            {
                C.Box(x, y, w, h, hover ? T.Pale : Blink ? T.Ink : Shade(T.Ink, .82f));
                C.Text(labelX, labelY, label, T.Back, z);
                if (two) C.Center(x + w / 2, y + h - 12, note, T.Back);
                if (key != null) C.Text(x + 8, y + (h - 6) / 2, key, T.Back);
                primary = act;
            }
            else if (state == TermButton.Busy)
            {
                int done = (int)(w * Mathf.Clamp01(fill));
                C.Box(x, y, w, h, Shade(T.Warn, .23f));
                C.Box(x, y, done, h, T.Warn);
                // Dark letters on the filled part, bright ones on the rest: the label can be read the whole time.
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 0) C.Clip(x, y, done, h);
                    else C.Clip(x + done, y, w - done, h);
                    Color32 ink = pass == 0 ? T.Back : T.Warn;
                    C.Text(labelX, labelY, label, ink, z);
                    if (two) C.Center(x + w / 2, y + h - 12, note, ink);
                }
                C.Clip();
            }
            else
            {
                C.Frame(x, y, w, h, T.Dark);
                C.Text(labelX, labelY, label, state == TermButton.Sealed ? T.Bad : T.Mid, z);
                if (two) C.Center(x + w / 2, y + h - 12, note, T.Mid);
            }
            return hover;
        }

        // A text field with its label above. While live it takes the typing of this frame and shows the caret.
        protected bool Field(TermField f, string label, bool live = true)
        {
            return FieldAt(PaneX, 206, PaneW, f, label, live);
        }

        protected bool FieldAt(int x, int y, int w, TermField f, string label, bool live = true, string name = "field")
        {
            if (label != null)
            {
                C.Text(x, y, label, T.Mid);
                y += 10;
            }
            bool hover = Zone(x, y, w, 22, null, name);
            C.Box(x, y, w, 22, T.Deep);
            C.Frame(x, y, w, 22, live ? T.Ink : hover ? T.Mid : T.Dark);
            C.Text(x + 7, y + 4, f.Text, live ? T.Pale : T.Ink, 2);
            string room = f.Text.Length + "/" + f.Max;
            if (x + 7 + f.Text.Length * 12 + 14 < x + w - 8 - TermCanvas.Wide(room)) C.Right(x + w - 7, y + 8, room, T.Mid);
            if (!live) return hover;
            if (Blink) C.Box(x + 7 + f.Text.Length * 12, y + 4, 9, 14, T.Ink);
            field = f;
            return hover;
        }

        // A meter: k is 0-1.
        protected void BarAt(int x, int y, int w, int h, float k, TermTone tone = TermTone.Normal)
        {
            C.Frame(x, y, w, h, T.Dark);
            C.Box(x + 2, y + 2, (int)((w - 4) * Mathf.Clamp01(k)), h - 4, Tone(tone, T.Ink));
        }

        // Four corner marks around a rectangle.
        protected void Corner(int x, int y, int w, int h, Color32 c)
        {
            for (int a = 0; a < 2; a++)
                for (int b = 0; b < 2; b++)
                {
                    C.Box(a == 0 ? x : x + w - 9, b == 0 ? y : y + h - 2, 9, 2, c);
                    C.Box(a == 0 ? x : x + w - 2, b == 0 ? y : y + h - 9, 2, 9, c);
                }
        }
    }
}
