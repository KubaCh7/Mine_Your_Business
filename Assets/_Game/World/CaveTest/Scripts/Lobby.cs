using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// Lobby (Szyb 09) wczytane z Resources/CaveTest/lobby.bytes, razem z torem i tunelami, do ktorych wjezdza pociag.
    /// Model powstal w Blenderze; tu tylko ustawiamy siatki, kolizje i swiatla.
    public class Lobby : MonoBehaviour
    {
        public Screens screens; public LobbyLife life; public MinerBody body; public Mirrors mirrors; public Lift lift; public Parlor parlor; public Quarters quarters; public Look look = new Look(); public CaveSpec spec; public Game game; Transform far;
        /// Terminal na peronie, miejsce startu gracza i tor: srodek toru przy peronie, kierunek jazdy, konce tuneli
        public static readonly Vector3 Desk = new Vector3(-35.9f, 0, 3.8f), Spawn = new Vector3(-19, .25f, 0), Track = new Vector3(-40, -.71f, 0), Dir = new Vector3(0, 0, 1); public const float Mouth = 20.5f, Deep = 40;

        /// Network game: floor kept free for things other systems stand in the lobby (MineYourBusiness.Core.LobbyPlaces). The shop stands inside Zed's Gear, against the back wall, and faces the door. The rack stands the same way in the STORAGE hall. The quota board is no floor place: it hangs above the balcony of the bar, its point is the middle of its lower edge. To move one, run the "places" self-test with -placesearch: it lists every spot where a thing of that size fits. For each name: the middle of the footprint on the floor (x, y, z), the way the thing faces in degrees, the footprint along its own x and z, its height, and the depth of free floor kept in front of its -Z side.
        static readonly Dictionary<string, float[]> Kept = new Dictionary<string, float[]> {
            { MineYourBusiness.Core.LobbyPlaces.Shop, new[] { 21.85f, .05f, 21.85f, 45f, 6.3f, 1.9f, 2.9f, 1.6f } },
            { MineYourBusiness.Core.LobbyPlaces.Upgrades, new[] { 4.8f, .05f, 29.24f, 0f, 4.5f, 1.08f, 2.45f, 1.1f } },
            { MineYourBusiness.Core.LobbyPlaces.LostOre, new[] { -24.75f, .02f, 4.7f, 0f, 6f, 3f, 2.7f, 1.6f } },
            { MineYourBusiness.Core.LobbyPlaces.PickaxeRack, new[] { -11f, .06f, 3.2f, 0f, 3.1f, .45f, 2.1f, 1.4f } },
            { MineYourBusiness.Core.LobbyPlaces.Trolley, new[] { -20.3f, .02f, 4.5f, 12f, .8f, 1.45f, 1.35f, 1.6f } },
            { MineYourBusiness.Core.LobbyPlaces.QuotaBoard, new[] { 19.1f, 8.45f, 0f, 90f, 13.8f, .3f, 5.8f, 2f } },
            { MineYourBusiness.Core.LobbyPlaces.StorageRack, new[] { -22.4f, .05f, 22.4f, 315f, 3.46f, .45f, 2.29f, 1f } },
            { MineYourBusiness.Core.LobbyPlaces.Bar, new[] { 19.87f, .05f, -19.87f, 135f, 17f, 7.6f, 2.9f, 1f } },
            { MineYourBusiness.Core.LobbyPlaces.Casino, new[] { 0f, .05f, -27.19f, 180f, 12f, 5.3f, 2.7f, 1.5f } } };
        public static IEnumerable<string> Places { get { return Kept.Keys; } }
        /// size = footprint x, height, footprint z; front = metres of free floor in front of the -Z side
        public static bool Place(string name, out Vector3 p, out float yaw, out Vector3 size, out float front)
        {
            float[] k; p = size = Vector3.zero; yaw = front = 0; if (name == null || !Kept.TryGetValue(name, out k)) return false; p = new Vector3(k[0], k[1], k[2]); yaw = k[3]; size = new Vector3(k[4], k[6], k[5]); front = k[7]; return true;
        }

        /// Powietrze lobby; to samo ma scenka menu
        public static CaveSpec Weather() { var s = CaveSpec.Get(CaveType.RustyVein); s.Skin(1); s.fog = new Color(.004f, .013f, .014f); s.fogDensity = .0042f; s.ambTop = new Color(.105f, .118f, .108f); s.ambLow = new Color(.062f, .048f, .036f); s.ambSide = new Color(.024f, .008f, -.008f); return s; }
        public static Lobby Create(Game g)
        {
            Props.Load(); LobbyLife life; var o = new GameObject("Lobby"); var l = o.AddComponent<Lobby>(); l.game = g; var t = o.transform;
            // powietrze: chlodny, ciemny turkus z oddali i cieple lampy na placu
            var s = l.spec = Weather();
            // skala: te same scianki i kolory co w jaskiniach
            var stone = Props.Rock(s, false); Props.stone = Props.Rock(s, true); foreach (var m in Props.Stone("lobbyrock")) { var k = new GameObject("Skala"); k.transform.SetParent(t, false); k.AddComponent<MeshFilter>().sharedMesh = m; k.AddComponent<MeshRenderer>().sharedMaterial = stone; k.AddComponent<MeshCollider>().sharedMesh = m; }
            l.screens = o.AddComponent<Screens>(); l.screens.game = g; if (!g.Net) l.body = MinerBody.Create(g.player); l.screens.closet = Wardrobe.Create(t); life = LobbyLife.Create(l, g.player); l.life = life; Transform last = null;
            // sople pod sklepieniem: ciemniejsze i chlodniejsze niz glazy, zeby nie swiecily na tle stropu
            var tite = Props.Rock(s, true); for (int i = 0; i < 5; i++) { var c = World.Hex(s.rock[i]); tite.SetColor("_C" + i, new Color(c.r * .50f, c.g * .54f, c.b * .66f)); }
            var same = new List<GameObject>(); // rzeczy, ktore da sie skleic (Merge)
            var rooms = new List<KeyValuePair<int, GameObject>>(); bool gone = false; // rzeczy w kwaterach, z numerem kwatery
            foreach (var i in Parlor.Clear(Props.scene))
            {
                // szklana czesc znika razem ze swoim przedmiotem
                if (gone && i.tag.StartsWith("+")) continue; gone = LobbyNew.Skip(i); if (gone) continue; bool gl = i.mesh.EndsWith("~g"); string tag = i.tag; var p = Props.Put(i.mesh, i.p, i.q, i.s, t, !gl); if (gl) p.GetComponent<MeshRenderer>().sharedMaterial = Props.glass; if (i.mesh.StartsWith("tite")) p.GetComponent<MeshRenderer>().sharedMaterial = tite; if ((i.flags & 2) != 0) { Props.Solid(p, false); if (p.layer == 28) p.layer = 29; } else if ((i.flags & 1) != 0) Props.Box(p); if ((i.flags & 4) != 0) l.far = p.transform;
                // szklana czesc jezdzi razem z reszta przedmiotu
                if (tag.StartsWith("+")) { if (last) p.transform.SetParent(last, true); continue; } last = p.transform; if (tag.Length > 0) life.Tag(p, tag); int room = Quarters.Holds(i.mesh, LobbyNew.Middle(i)); if (room >= 0) rooms.Add(new KeyValuePair<int, GameObject>(room, p)); else if (!gl && (i.flags & 4) == 0 && (tag.Length == 0 || tag.StartsWith("loose:"))) same.Add(p);
            }
            l.mirrors = Mirrors.Create(l); foreach (var q in Props.lights) if (!LobbyNew.Skip(q)) l.Lamp(q); life.Air(); l.lift = Lift.Create(l); if (g.Net) { QuotaBoard.Create(l); PickaxeRack.Create(l); } l.look.lit = 85; /* 72 and the 13 lamps the shaft has more than the model, so that none goes out on the square */
            LobbyNew.Build(l);
            StoryProps.Lobby(l);
            // tunele dalej niz w modelu lobby, zeby pociag mial dokad jechac
            for (int d = -1; d <= 1; d += 2) for (int k = 0; k < 9; k++) Tube(t, Track + Dir * d * (Deep + 8 * k), Dir * d, k, l.look);
            l.look.Tunnel(Track, Dir, Mouth, true); // koniec tunelu zaslania mgla
            for (int d = -1; d <= 1; d += 2) { var q = Quaternion.LookRotation(Vector3.Cross(Dir * d, Vector3.up), Vector3.up); Props.Put("kolnierz", Track + Dir * d * Deep, q, Vector3.one, t); Props.Put("zaslepka", Track + Dir * d * (Deep + 72), q, Vector3.one, t); }
            for (int d = -1; d <= 1; d += 2) { var w = new GameObject("Koniec tunelu").AddComponent<BoxCollider>(); w.transform.SetParent(t, false); w.transform.localPosition = Track + Dir * d * (Deep + 72.5f) + Vector3.up * 2; w.size = new Vector3(8, 8, 1); }
            l.parlor = Parlor.Create(l); l.quarters = Quarters.Create(l, rooms); Merge.Create(l, same); return l;
        }
        /// Kawalek tunelu 8 m. dir = w ktora strone biegnie. Uzywany tez w jaskini.
        public static void Tube(Transform t, Vector3 p, Vector3 dir, int k, Look look)
        {
            var q = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up), Vector3.up); var g = Props.Put(k % 2 == 0 ? "tunel1" : "tunel2", p, q, Vector3.one, t); Props.Solid(g, false); if (k % 2 != 0) return;
            var l = new GameObject("Swiatlo").AddComponent<Light>(); l.transform.SetParent(t, false); var at = p + q * new Vector3(3, 3.35f, 2.35f); l.transform.position = at; l.type = LightType.Point; l.color = new Color(1, .64f, .34f); l.intensity = 5; l.range = 10; l.enabled = false; look.lamps.Add(new Lamp { l = l, i = 5, p = at, f = k % 4 == 0 ? Flick.Broken : Flick.Steady, phase = k * 7.3f, glow = .7f });
        }
        /// kind: 0 zwykla, 1 ogien, 2 poswiata bez widocznej kuli, 3 kogut, 7 spawanie, 8 cewka
        void Lamp(Props.Bulb q)
        {
            float i = q.area > 0 ? q.w / 39.5f * 1.1f : q.w / 39.5f * 3.4f; int k = (int)q.kind; var l = new GameObject("Swiatlo").AddComponent<Light>(); l.transform.SetParent(transform, false); l.transform.localPosition = q.p; l.type = LightType.Point; l.color = q.c; l.intensity = i; l.range = q.area > 0 ? 24 : Mathf.Clamp(Mathf.Sqrt(i / .04f), 6, 24); l.shadows = LightShadows.None; l.shadowBias = .06f; l.shadowNormalBias = .5f; l.enabled = false; float oct = Mathf.Max(Mathf.Abs(q.p.x), Mathf.Max(Mathf.Abs(q.p.z), (Mathf.Abs(q.p.x) + Mathf.Abs(q.p.z)) * .7071f));
            look.lamps.Add(new Lamp { l = l, i = i, p = q.p, phase = q.p.x * 3.1f + q.p.z * 1.7f, f = k == 1 ? Flick.Fire : k == 3 ? Flick.Beacon : k == 7 ? Flick.Weld : k == 8 ? Flick.Arc : Flick.Steady, glow = k == 2 ? 0 : 1, room = oct > 22.6f && q.p.x > -30 ? 9 : 0 });
        }
        void Update()
        {
            look.Tick(game.player.cam.transform.position); if (far) far.localPosition = new Vector3(0, 0, Mathf.Repeat(Time.time * 9 + 170, 340) - 170); // daleki pociag na wiadukcie
        }
        /// Kto wypadnie z peronu w przepasc, wraca na plac
        public bool Lost(Vector3 p) { if (lift && lift.Keeps(p)) return false; return p.y < -14 || p.y < -3 && Mathf.Abs(p.x) > 9; }
    }
}
