using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // A breaking stone button, drawn live: for a moment the whole stone shakes with cracks in it, then every shard and
    // nugget flies along its own path. The picture "<name>_sheet" holds the cracked stone and all pieces, the list
    // "pieces" says where they are in it and how they fly. For OnGUI, on Repaint.
    public static class StoneBreak
    {
        internal const string List = "pieces";

        private sealed class Piece
        {
            // Its place in the picture, in pixels from the top left corner.
            public Rect On;
            // From the point it turns around to its top left corner, and that point on the button.
            public Vector2 Corner, Middle;
            // How far it gets, how high it jumps first, how far it turns.
            public float Dx, Dy, Up, Turn;
            public bool Nugget;
        }

        private sealed class Button
        {
            public Vector2 Size;
            public Rect Whole;
            public readonly List<Piece> Pieces = new();
        }

        private static Dictionary<string, Button> buttons;

        // Pixels of the picture in one unit, and the room around a still stone in units.
        private const float Dense = 2f, Room = 4f;

        // at: the button, of any size. since: seconds after the click.
        public static void Draw(string sheet, Rect at, float since, float cracks, float falls)
        {
            buttons ??= Read();
            float p = (since - cracks) / falls;
            if (p >= 1f || !buttons.TryGetValue(sheet, out var button)) return;
            var picture = Stone.Get(sheet);
            float kx = at.width / button.Size.x, ky = at.height / button.Size.y;
            if (p < 0f)
            {
                float t = since / cracks;
                var place = new Rect(at.x + (Mathf.Sin(t * 9f) * 1.6f - Room) * kx, at.y + (Mathf.Cos(t * 7f) * .8f - Room) * ky,
                    button.Whole.width / Dense * kx, button.Whole.height / Dense * ky);
                Stone.Part(sheet, place, Uv(button.Whole, picture));
                return;
            }
            var before = GUI.matrix;
            foreach (var piece in button.Pieces)
            {
                // Out and up quickly, then down faster and faster.
                float turn = piece.Nugget ? .42f : .3f, fade = piece.Nugget ? .8f : .7f;
                bool rising = p < turn;
                float k = rising ? 1f - Cube(1f - p / turn) : Square((p - turn) / (1f - turn));
                float x = Way(piece.Dx * (piece.Nugget ? .6f : .55f), piece.Dx), y = Way(piece.Up, piece.Dy);
                float angle = Way(piece.Turn * (piece.Nugget ? .5f : .35f), piece.Turn);
                float size = !piece.Nugget ? 1f : rising ? Mathf.Lerp(1f, 1.25f, k) : Mathf.Lerp(1.25f, .9f, k);
                float Way(float half, float end) => rising ? half * k : half + (end - half) * k;

                var middle = new Vector3(at.x + (piece.Middle.x + x) * kx, at.y + (piece.Middle.y + y) * ky, 0f);
                GUI.matrix = before * Matrix4x4.TRS(middle, Quaternion.Euler(0f, 0f, angle), new Vector3(size * kx, size * ky, 1f));
                Stone.Part(sheet, new Rect(piece.Corner.x, piece.Corner.y, piece.On.width / Dense, piece.On.height / Dense),
                    Uv(piece.On, picture), p < fade ? 1f : 1f - (p - fade) / (1f - fade));
            }
            GUI.matrix = before;
        }

        private static float Square(float x) => x * x;
        private static float Cube(float x) => x * x * x;

        private static Rect Uv(Rect on, Texture2D picture) =>
            new(on.x / picture.width, 1f - on.yMax / picture.height, on.width / picture.width, on.height / picture.height);

        // A line with three words begins a button: name, width, height. The lines after it are its pieces: w the whole
        // stone, s a shard, n a nugget; place in the picture (4), top left corner (2), middle (2), dx, dy, up, turn.
        private static Dictionary<string, Button> Read()
        {
            var all = new Dictionary<string, Button>();
            var file = Resources.Load<TextAsset>("Stone/" + List);
            if (!file)
            {
                Debug.LogError("StoneBreak: there is no list of pieces");
                return all;
            }
            Button button = null;
            foreach (string line in file.text.Split('\n'))
            {
                var words = line.Trim().Split(' ');
                if (words.Length == 3) all[words[0] + "_sheet"] = button = new Button { Size = new Vector2(Number(words[1]), Number(words[2])) };
                if (words.Length != 13 || button == null) continue;
                var on = new Rect(Number(words[1]), Number(words[2]), Number(words[3]), Number(words[4]));
                if (words[0] == "w")
                {
                    button.Whole = on;
                    continue;
                }
                var middle = new Vector2(Number(words[7]), Number(words[8]));
                button.Pieces.Add(new Piece
                {
                    On = on, Middle = middle, Corner = new Vector2(Number(words[5]) - middle.x, Number(words[6]) - middle.y),
                    Dx = Number(words[9]), Dy = Number(words[10]), Up = Number(words[11]), Turn = Number(words[12]), Nugget = words[0] == "n"
                });
            }
            return all;
        }

        private static float Number(string word) => float.Parse(word, CultureInfo.InvariantCulture);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => buttons = null;
    }
}
