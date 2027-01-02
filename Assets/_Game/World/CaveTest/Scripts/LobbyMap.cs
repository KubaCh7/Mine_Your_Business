using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// The map of the Debt Hole under the same key as the map of a cave. Nothing is drawn by hand: every level is measured once with physics
    /// (where there is floor, furniture or a wall) the first time it is looked at, a few rows a frame, so opening it costs no hitch.
    public class LobbyMap
    {
        class Floor_ { public string name; public float y; public Rect area; public Texture2D tex; public Color32[] px; public int nx, ny, row; public bool Done { get { return tex && row >= ny; } } }
        /// Metres of one pixel, how high above the floor the plan is cut, and the milliseconds a frame may spend on measuring
        const float Cell = .3f, Cut = 1.8f, Budget = 2.5f;
        static readonly Color32 None = new Color32(0, 0, 0, 0), Floor = World.Hex("E2CFA8"), Thing = World.Hex("B99C72"), Low = World.Hex("8C7757"), Wall = World.Hex("574536"); static readonly Color Ink = World.Hex("1A1310"), Cream = new Color(.96f, .92f, .84f);
        readonly Floor_[] floors = {
            new Floor_ { name = "SQUARE", y = 0, area = new Rect(-43, -34, 76, 68) },
            new Floor_ { name = "UPSTAIRS", y = 4.3f, area = new Rect(-43, -34, 76, 68) },
            new Floor_ { name = "BOSS", y = BossRoom.Floor, area = new Rect(-16, -12, 32, 59) } };
        readonly Game game; readonly List<Rect> tags = new List<Rect>(); static readonly Collider[] near = new Collider[32]; int floor; GUIStyle label, title, note;

        public LobbyMap(Game g) { game = g; }
        /// The level a point of the lobby is on
        public static int LevelOf(Vector3 p) { return p.y < -20 ? 2 : p.y > 3.2f ? 1 : 0; }
        public int Level { get { return floor; } }
        public bool Ready { get { return floors[floor].Done; } }
        public Texture2D Picture { get { return floors[floor].tex; } }
        public void Auto() { floor = LevelOf(game.player.transform.position); }
        public void Switch() { floor = (floor + 1) % floors.Length; }
        public void Free() { foreach (var f in floors) { if (f.tex) Object.Destroy(f.tex); f.tex = null; f.row = 0; } }

        /// Every frame while the map is open: measures the level it shows
        public void Tick()
        {
            var f = floors[floor]; if (f.Done) return;
            if (!f.tex)
            {
                f.nx = Mathf.CeilToInt(f.area.width / Cell); f.ny = Mathf.CeilToInt(f.area.height / Cell); f.px = new Color32[f.nx * f.ny]; f.row = 0;
                f.tex = new Texture2D(f.nx, f.ny, TextureFormat.RGBA32, false) { name = "lobby map", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            }
            float end = Time.realtimeSinceStartup + Budget / 1000;
            do { for (int i = 0; i < f.nx; i++) f.px[i + f.row * f.nx] = Look(f, f.area.x + (i + .5f) * Cell, f.area.y + (f.row + .5f) * Cell); f.row++; } while (f.row < f.ny && Time.realtimeSinceStartup < end);
            f.tex.SetPixels32(f.px); f.tex.Apply(false);
        }
        static Color32 Look(Floor_ f, float x, float z)
        {
            // the train and the lift come and go, so the track and the platform are not measured. Upstairs the tunnels would show their roofs
            if (f.y > 1 && x < -33) return None; if (x < -38.2f) return x > -41.6f ? Low : None; if (f.y < 1 && x * x + z * z < 25) return Floor;
            int n = Physics.OverlapSphereNonAlloc(new Vector3(x, f.y + 1.1f, z), .2f, near, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (Stands(near[i])) return Wall;
            RaycastHit hit; if (!Physics.Raycast(new Vector3(x, f.y + Cut, z), Vector3.down, out hit, Cut + 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return None;
            float up = hit.point.y - f.y; if (!Stands(hit.collider)) return Floor; return up > .55f ? Thing : up > -.35f ? Floor : f.y > 1 ? None : Low;
        }
        /// Players and everything that can be moved are no part of the building
        static bool Stands(Collider c) { return !(c is CharacterController) && (!c.attachedRigidbody || c.attachedRigidbody.isKinematic && c.GetComponentInParent<MineYourBusiness.Core.IInteractable>() == null); }

        static readonly KeyValuePair<string, string>[] Names = {
            new KeyValuePair<string, string>("Zed's Gear", MineYourBusiness.Core.LobbyPlaces.Shop), new KeyValuePair<string, string>("Upgrades", MineYourBusiness.Core.LobbyPlaces.Upgrades), new KeyValuePair<string, string>("Storage", MineYourBusiness.Core.LobbyPlaces.StorageRack),
            new KeyValuePair<string, string>("Bar", MineYourBusiness.Core.LobbyPlaces.Bar), new KeyValuePair<string, string>("Casino", MineYourBusiness.Core.LobbyPlaces.Casino) };

        public void Draw(float W, float H, Font font, Font big)
        {
            if (label == null) { label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 15, alignment = TextAnchor.UpperCenter }; title = new GUIStyle(label) { font = big, fontSize = 30, alignment = TextAnchor.MiddleLeft }; note = new GUIStyle(label) { fontSize = 16, alignment = TextAnchor.MiddleLeft }; }
            var f = floors[floor]; var back = MapView.Back; float s = Mathf.Min((W - 120) / f.area.width, (H - 190) / f.area.height), pw = f.area.width * s, ph = f.area.height * s; var box = new Rect((W - pw) * .5f, 84 + (H - 190 - ph) * .5f, pw, ph); float x0 = Mathf.Min(box.x, W * .5f - 480), x1 = Mathf.Max(box.xMax, W * .5f + 480);
            MapView.Fill(new Rect(0, 0, W, H), new Color(.05f, .035f, .025f, .82f)); MapView.Fill(new Rect(x0 - 24, box.y - 58, x1 - x0 + 48, box.height + 110), back); if (f.tex) GUI.DrawTexture(box, f.tex);
            System.Func<Vector2, Vector2> M = q => new Vector2(box.x + (q.x - f.area.x) * s, box.y + ph - (q.y - f.area.y) * s);
            MapView.Text(new Rect(x0, box.y - 50, 400, 40), "Debt Hole", title, World.Hex("FFD9A0"), back);
            // names of the places
            if (floor == 0) { foreach (var n in Names) { Vector3 p, size; float yaw, front; if (Lobby.Place(n.Value, out p, out yaw, out size, out front)) Word(M, p.x, p.z, n.Key); } Word(M, 0, 0, "Lift"); Word(M, Lobby.Desk.x + 2.5f, Lobby.Desk.z - 3, "Train"); }
            else if (floor == 1) for (int i = 0; i < Quarters.Count; i++) { Vector3 p; float yaw; if (game.lobby.quarters && !game.lobby.quarters.IsOpen(i)) continue; Quarters.Middle(i, out p, out yaw); Word(M, p.x, p.z, "Beds"); }
            else { Word(M, 0, 0, "Lift"); Word(M, BossPlan.Tray.x, BossPlan.Tray.z + 3, "Ore intake"); }
            System.Func<Vector3, bool> here = q => LevelOf(q) == floor; System.Func<Vector3, string> level = q => floors[LevelOf(q)].name; var pl = game.player.transform; var keep = GUI.matrix; tags.Clear();
            MapView.Cash(M, box, label, tags, here, level); MapView.Crew(M, box, pl, label, tags, here, level);
            { int on = LevelOf(pl.position); var m = M(new Vector2(pl.position.x, pl.position.z)); if (on == floor) { MapView.Spin(pl.rotation.eulerAngles.y, m); MapView.Icon("you", new Rect(m.x - 14, m.y - 14, 28, 28)); GUI.matrix = keep; } Tabs(box, on, x1); }
            float ly = box.yMax + 12; MapView.Icon("you", new Rect(x0, ly, 24, 24)); MapView.Text(new Rect(x0 + 29, ly - 2, 60, 28), "you", note, Cream, back); MapView.Dot(new Vector2(x0 + 92, ly + 12), 20, 1); MapView.Text(new Rect(x0 + 109, ly - 2, 80, 28), "cash", note, Cream, back);
        }
        void Word(System.Func<Vector2, Vector2> M, float x, float z, string s) { var m = M(new Vector2(x, z)); MapView.Text(new Rect(m.x - 90, m.y - 12, 180, 24), s, label, Ink, Floor); }
        void Tabs(Rect box, int on, float right)
        {
            float x = box.center.x - 222; note.alignment = TextAnchor.MiddleCenter; for (int i = 0; i < floors.Length; i++) { bool here = i == floor; var r = new Rect(x + i * 150, box.y - 46, 142, 32); var back = here ? (Color)Floor : World.Hex("4A3A2D"); MapView.Fill(r, back); MapView.Text(r, floors[i].name, note, here ? Ink : new Color(1, 1, 1, .7f), back); if (i == on) MapView.Icon("you", new Rect(r.x - 12, r.y + 3, 26, 26)); }
            MapView.Text(new Rect(x + 456, box.y - 46, 110, 32), "[Q] switch", note, new Color(1, 1, 1, .75f), MapView.Back); note.alignment = TextAnchor.MiddleLeft;
        }
    }
}
