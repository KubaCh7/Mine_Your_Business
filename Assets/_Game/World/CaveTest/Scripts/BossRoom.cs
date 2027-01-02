using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CaveTest
{
    /// Pokoj pracodawcy na dnie szybu windy: gladki, ciemny i bogaty, zupelnie inny niz reszta kopalni.
    /// Przy ladzie oddaje sie urobek (BossPlan.Tray, norma: IQuotaState), a reszta wypada z rury za winda.
    [DefaultExecutionOrder(50)]
    public class BossRoom : MonoBehaviour
    {
        /// Wysokosc podlogi pokoju w lobby
        public const float Floor = -52;
        const string Boss = "Eyes_Angry,Mouth_Grumpy,Hair_Balding,Beard_Mustache,,,Top_Suit,,Bottom_TrackPants,Shoes_DressShoes,,,,Neck_GoldChain;B9BDC2;E2A27C;0.5||0";
        public Miner boss; public BossPlan plan; Lobby lobby; Volume post; Material solid, mirror, glass, pane; Transform holo, holo2, lid; GameObject under; readonly List<Transform> heads = new List<Transform>(); readonly List<Lamp> lamps = new List<Lamp>(); readonly List<Lamp> shaft = new List<Lamp>(); readonly List<Object> made = new List<Object>(); ParticleSystem mist;
        class Screen_ { public string name; public Canvas c; public Material m; public Vector3 p; public float next; } readonly List<Screen_> screens = new List<Screen_>(); bool on = true, tinted, met; float gaze, nod, asked = -99;
        /// Czy pracodawca wodzi glowa za kamera. Film wylacza to, gdy on patrzy na cos innego; po wlaczeniu podnosi wzrok powoli
        public bool Stare = true;

        public static BossRoom Create(Lobby l)
        {
            var o = new GameObject("Pokoj pracodawcy"); o.transform.SetParent(l.transform, false); o.transform.localPosition = new Vector3(0, Floor, 0); var r = o.AddComponent<BossRoom>(); r.lobby = l; r.Build(); r.Wake(false); return r;
        }
        T Keep<T>(T x) where T : Object { made.Add(x); return x; }
        GameObject Put(string n, Mesh m, Material mat, Transform parent, Vector3 p, bool shadow)
        {
            var g = new GameObject(n); g.transform.SetParent(parent, false); g.transform.localPosition = p; g.AddComponent<MeshFilter>().sharedMesh = m; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off; return g;
        }
        void Build()
        {
            var b = plan = new BossPlan(); var t = transform; solid = Keep(Props.New("Boss", null)); mirror = Keep(Props.New("Boss", null)); mirror.SetFloat("_Mirror", 1); glass = Keep(Props.New("BossGlass", null)); pane = Keep(Props.New("BossGlass", null)); pane.SetFloat("_Pane", 1); foreach (var m in new[] { solid, mirror, glass, pane }) m.SetFloat("_FloorY", t.position.y);
            Mesh room = Keep(b.room.Build("Pokoj pracodawcy")), floor = Keep(b.floor.Build("Podloga")), pit = Keep(b.pit.Build("Studzienka")), gem = Keep(b.holo.Build("Hologram")), head = Keep(b.head.Build("Glowa straznika"));
            Put("Sciany", room, solid, t, Vector3.zero, true); Props.Solid(Put("Studzienka", pit, solid, t, Vector3.zero, false), false); Props.Solid(Put("Podloga", floor, glass, t, Vector3.zero, false), false); Put("Gabloty", Keep(b.glass.Build("Szyby")), pane, t, Vector3.zero, false);
            // odbicie: ten sam pokoj do gory nogami pod szklana podloga
            under = new GameObject("Odbicie"); under.transform.SetParent(t, false); under.transform.localScale = new Vector3(1, -1, 1); Put("Sciany", room, mirror, under.transform, Vector3.zero, false); holo2 = Put("Hologram", gem, mirror, under.transform, BossPlan.Holo, false).transform; holo = Put("Hologram", gem, solid, t, BossPlan.Holo, false).transform; foreach (var p in b.heads) { heads.Add(Put("Glowa straznika", head, solid, t, p, true).transform); Put("Glowa straznika", head, mirror, under.transform, p, false); }
            var walls = new GameObject("Kolizje"); walls.transform.SetParent(t, false); foreach (var s in b.solid) { var c = walls.AddComponent<BoxCollider>(); c.center = s.p; c.size = s.s; }
            Mesh duck; if (Props.mesh.TryGetValue("L_N9.P_gduck", out duck)) { float k = .92f / duck.bounds.size.y; var q = Quaternion.Euler(0, 45, 0); var c = duck.bounds.center; c.y = duck.bounds.min.y; Props.Put("L_N9.P_gduck", b.duck - q * c * k, q, Vector3.one * k, t, false).layer = 0; }
            lid = Put("Pokrywa", Keep(b.lid.Build("Pokrywa")), solid, t, BossPlan.LidShut, false).transform; lid.gameObject.AddComponent<BoxCollider>(); lid.gameObject.AddComponent<Rigidbody>().isKinematic = true;
            foreach (var p in b.panel) Panel(p); Lights(); Person(); Post();
            foreach (var a in lobby.look.lamps) if (a.p.x * a.p.x + a.p.z * a.p.z < BossPlan.Shaft * BossPlan.Shaft && a.p.y < -20) shaft.Add(a); foreach (var x in lobby.GetComponentsInChildren<ParticleSystem>()) if (x.name == "Mgielka przy ziemi") mist = x;
        }
        void Panel(BossPlan.Panel p)
        {
            var c = new Canvas("Panel " + p.name, p.pw, p.ph, FilterMode.Bilinear); var m = Keep(Props.New("BossScreen", c.tex)); Keep(c.tex); var x = p.right * p.w / 2; var y = p.up * p.h / 2; var n = Vector3.Cross(p.up, p.right).normalized; var me = Keep(Props.Build("Panel " + p.name, new List<Vector3> { p.p - x - y, p.p - x + y, p.p + x + y, p.p + x - y }, new List<Vector3> { n, n, n, n }, new List<Vector2> { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) }, new[] { 0, 1, 2, 0, 2, 3 }));
            Put("Panel " + p.name, me, m, transform, Vector3.zero, false); BossArt.Draw(c, p.name, 0); c.Send(); screens.Add(new Screen_ { name = p.name, c = c, m = m, p = transform.TransformPoint(p.p) });
        }
        void Lights()
        {
            const int N = 24; var P = new Vector4[N]; var C = new Vector4[N]; int n = 0;
            foreach (var q in plan.bulb)
            {
                var l = new GameObject("Swiatlo").AddComponent<Light>(); l.transform.SetParent(transform, false); l.transform.localPosition = q.p; l.type = q.spot ? LightType.Spot : LightType.Point; l.color = q.c; l.intensity = q.i; l.range = q.r; l.shadows = LightShadows.None; l.shadowBias = .05f; l.shadowNormalBias = .4f; l.enabled = false; if (q.spot) { l.transform.localRotation = Quaternion.LookRotation(q.to - q.p, Vector3.forward); l.spotAngle = 38; l.innerSpotAngle = 20; }
                var a = new Lamp { l = l, i = q.i, p = l.transform.position, glow = q.glow, on = false, power = false }; lamps.Add(a); lobby.look.lamps.Add(a); if (n < N && !q.spot) { var c = q.c.linear * q.i; P[n] = new Vector4(a.p.x, a.p.y, a.p.z, q.r); C[n++] = new Vector4(c.r, c.g, c.b, 0); }
            }
            Shader.SetGlobalVectorArray("_BossLampP", P); Shader.SetGlobalVectorArray("_BossLampC", C); Shader.SetGlobalFloat("_BossLampN", n);
        }
        void Person()
        {
            boss = Miner.Create("Pracodawca", transform); if (!boss) return; boss.Apply(Boss); var t = boss.transform; t.localPosition = BossPlan.Seat; t.localRotation = Quaternion.Euler(0, 180, 0); t.localScale = Vector3.one * 1.9f; foreach (var r in boss.parts) r.updateWhenOffscreen = true;
        }
        /// Chlodniejszy, szary obraz i czystsze powietrze tylko tu na dole
        void Post()
        {
            var o = new GameObject("Post"); o.transform.SetParent(transform, false); post = o.AddComponent<Volume>(); post.isGlobal = true; post.priority = 60; post.weight = 0; var p = Keep(ScriptableObject.CreateInstance<VolumeProfile>()); post.profile = p; var a = p.Add<ColorAdjustments>(false); bool st = Look.Stylized; a.saturation.Override(st ? -10 : -22); a.contrast.Override(st ? 2 : 16); a.postExposure.Override(st ? .82f : .28f); var b = p.Add<Bloom>(false); b.intensity.Override(st ? 1.15f : .75f); b.threshold.Override(st ? .86f : .95f); var g = p.Add<FilmGrain>(false); g.intensity.Override(.05f);
        }
        void OnDestroy() { foreach (var x in made) if (x) Destroy(x); }

        /// Pokrywa jest otwarta, dopoki szuflada przyjmuje urobek. Rusza sie takze wtedy, gdy na tej maszynie nikogo tu nie ma: na niej moga lezec rudy.
        void Update()
        {
            var q = MineYourBusiness.Core.GameServices.Quota; var to = q != null && q.Open ? BossPlan.LidOpen : BossPlan.LidShut; if (lid && lid.localPosition != to) lid.localPosition = Vector3.MoveTowards(lid.localPosition, to, Time.deltaTime * .9f);
        }
        /// Podpowiedz przy szufladzie, gdy przyjmuje urobek
        public string Hint(out System.Action act)
        {
            act = null; var q = MineYourBusiness.Core.GameServices.Quota; if (q == null || !q.Open) return null; var pl = lobby.game.player; var d = transform.TransformPoint(BossPlan.Tray) - pl.cam.transform.position; if (new Vector2(d.x, d.z).sqrMagnitude > 5 || Mathf.Abs(d.y) > 2.2f || Vector3.Dot(pl.cam.transform.forward, d.normalized) < .6f) return null;
            if (q.Earned < q.Target)
            {
                // za malo: pierwsze E tylko pyta, drugie konczy gre calej ekipie, wiec chwile po pierwszym jeszcze nie dziala
                int miss = q.Target - q.Earned; float since = Time.time - asked; if (since > 6) { act = () => asked = Time.time; return "$" + miss + " short. Drop ore into the intake, or [E] settle with what is there"; }
                act = () => { if (Time.time - asked < .6f) return; asked = -99; q.HandOver(); }; return q.Stash >= miss ? "There is still enough ore in the lobby!  [E] Settle anyway and LOSE" : "$" + miss + " short means GAME OVER.  [E] Settle anyway";
            }
            act = q.Settle; return "[E] Pay the quota" + (q.Earned > q.Target ? "  (change $" + (q.Earned - q.Target) + ")" : "");
        }
        /// Czy ten punkt jest w pokoju (albo w czarnym szybie nad nim)
        public static bool Inside(Vector3 p) { return p.y < Floor + BossPlan.Top && p.y > Floor - 4 && Mathf.Abs(p.x) < BossPlan.X + 1 && p.z > BossPlan.Z0 - 1 && p.z < BossPlan.Z1 + 1; }
        void Wake(bool k)
        {
            if (on == k) return; on = k; under.SetActive(k); foreach (var a in lamps) a.on = k; if (boss) boss.gameObject.SetActive(k); if (k) met = false; if (post) post.weight = 0;
        }
        void LateUpdate()
        {
            var pl = lobby.game.player; var eye = pl.cam.transform.position; float dt = Time.deltaTime, t = Time.time, k = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(Floor + 20, Floor + 12, eye.y)); if (!Inside(new Vector3(eye.x, Floor, eye.z))) k = 0; Wake(eye.y < Floor + 34 && eye.y > Floor - 4 && Mathf.Abs(eye.x) < 30); Air(k); if (!on) return;
            post.weight = k; holo.localRotation = holo2.localRotation = Quaternion.Euler(0, t * 16, 0); var p = pl.Spot;
            // straznicy odwracaja glowy za graczem, powoli i razem
            for (int i = 0; i < heads.Count; i++) { var d = transform.InverseTransformPoint(p) - heads[i].localPosition; float a = Mathf.Clamp(Mathf.DeltaAngle(180, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg), -75, 75); var q = Quaternion.Euler(0, a, 0); heads[i].localRotation = Quaternion.RotateTowards(heads[i].localRotation, q, dt * 55); under.transform.GetChild(i + 2).localRotation = heads[i].localRotation; }
            foreach (var s in screens) if (BossArt.Live(s.name) && t > s.next && (s.p - eye).sqrMagnitude < 1600) { s.next = t + .1f; BossArt.Draw(s.c, s.name, t); s.c.Send(); }
            // pracodawca patrzy na pracownika z gory; przy pierwszym podejsciu odzywa sie raz
            if (!Stare) gaze = nod = 0; else if (boss) { var h = boss.pose.head; var d = pl.cam.transform.position - h.position; float yaw = Mathf.Clamp(Mathf.DeltaAngle(180, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg), -50, 50), pitch = Mathf.Clamp(Mathf.Atan2(-d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, -10, 28); float e = 1 - Mathf.Exp(-dt * 2.2f); gaze = Mathf.Lerp(gaze, yaw, e); nod = Mathf.Lerp(nod, pitch, e); h.rotation = Quaternion.AngleAxis(gaze, Vector3.up) * Quaternion.AngleAxis(-nod, Vector3.right) * h.rotation; }
            var m = transform.TransformPoint(BossPlan.Mark) - p; m.y = 0; if (!met && m.sqrMagnitude < 2.2f && p.y < Floor + 1) { met = true; lobby.game.Note("\"Yes? Make it quick.\"", 4); }
        }
        /// k: 0 = powietrze lobby, 1 = powietrze pokoju
        void Air(float k)
        {
            if (k <= 0) { if (!tinted) return; tinted = false; lobby.look.Apply(lobby.spec); lobby.game.player.cam.backgroundColor = Look.Back(lobby.spec.fog); Dim(0); return; }
            tinted = true; var s = lobby.spec; var fog = Color.Lerp(s.fog, new Color(.010f, .011f, .013f), k); Look.Air(fog, Color.Lerp(s.ambTop, new Color(.115f, .120f, .128f), k), Color.Lerp(s.ambLow, new Color(.050f, .053f, .058f), k), Mathf.Lerp(s.fogDensity, .0045f, k), Color.Lerp(World.Hex(s.rock[3]), new Color(.30f, .31f, .33f), k)); Shader.SetGlobalVector("_CaveAmbSide", Vector4.Lerp(s.ambSide, new Vector4(.010f, .006f, .002f, 0), k)); lobby.game.player.cam.backgroundColor = Look.Back(fog); Dim(k);
        }
        /// Cieple lampy i mgielka z szybu nie zagladaja do pokoju
        void Dim(float k) { foreach (var a in shaft) a.on = k < .5f; if (mist) { var e = mist.emission; if (e.enabled != k < .3f) { e.enabled = k < .3f; if (k >= .3f) mist.Clear(); } } }
        void OnDisable() { if (tinted) { tinted = false; Dim(0); } }
    }
}
