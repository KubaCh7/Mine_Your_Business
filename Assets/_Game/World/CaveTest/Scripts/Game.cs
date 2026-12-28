using System.Collections;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CaveTest
{
    /// Start: lobby (Szyb 09). Na peronie jest komputer, z ktorego zamawia sie pociag do jaskini.
    /// Zeby podpiac jaskinie do gry, wystarczy: var c = Cave.Make(typ, seed); var w = World.Create(game, c);
    public class Game : MonoBehaviour
    {
        public Player player; public World world; public float haze; public bool menu, map, busy;
        /// Menu glowne, ustawienia i menu pod Esc. post = efekty obrazu, z ktorych korzystaja ustawienia
        public MainMenu front; public VolumeProfile post;
        /// Trwa menu startowe albo intro: gra nie czyta klawiszy i nie rysuje napisow
        public bool cut;
        /// Intro po kliknieciu Play. Dostaje gre i funkcje, ktora ma wywolac raz na koncu. Gdy puste, gra zaczyna sie od razu
        public static System.Action<Game, System.Action> Intro;
        public int seed = 1, runs, sticks = 3, cash;
        public Lobby lobby; public Train train; public FreightTrain freight; public float fade; CaveType loadType; bool loadHome; string note = ""; float noteT; Bloom bloom; ColorAdjustments ca; Vignette vig; MapView view; Color tint = Color.white; Font font, big;
        public float WaterY { get { return world ? world.water : -999; } }

        void Awake()
        {
            Application.runInBackground = true; useGUILayout = false; Props.Load(); font = Resources.Load<Font>("CaveTest/MapFont"); big = Resources.Load<Font>("CaveTest/MapTitle");
            foreach (var c in FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) c.gameObject.SetActive(false); foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) l.gameObject.SetActive(false);
            player = Player.Create(this); var cd = player.cam.gameObject.AddComponent<UniversalAdditionalCameraData>(); cd.renderPostProcessing = true; cd.requiresDepthTexture = true; cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            // nasycone kolory, poswiata wokol swiatel, ciemne brzegi kadru
            var v = new GameObject("Post").AddComponent<Volume>(); v.isGlobal = true; v.priority = 50; var p = ScriptableObject.CreateInstance<VolumeProfile>(); v.profile = post = p;
            bloom = p.Add<Bloom>(true); bloom.intensity.Override(.9f); bloom.threshold.Override(.85f); bloom.scatter.Override(.72f); var tm = p.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.Neutral); vig = p.Add<Vignette>(true); vig.intensity.Override(.42f); vig.smoothness.Override(.45f);
            ca = p.Add<ColorAdjustments>(true); ca.postExposure.Override(.20f); ca.contrast.Override(10); ca.saturation.Override(10); var fg = p.Add<FilmGrain>(true); fg.type.Override(FilmGrainLookup.Medium2); fg.intensity.Override(.12f); fg.response.Override(.75f); p.Add<ChromaticAberration>(true).intensity.Override(.10f); p.Add<MotionBlur>(true).intensity.Override(0); Gfx.Begin(this, p, cd);
            RenderSettings.skybox = null; RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.reflectionIntensity = 0; seed = Random.Range(1, 99999); lobby = Lobby.Create(this); Dust.Create(this); train = Train.Create(this); Hub(); Lock(true); front = MainMenu.Create(this); front.Title();
        }
        public static void Lock(bool on) { Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !on; }

        // ---------- lobby ----------
        public void Hub() { StopAllCoroutines(); busy = false; fade = 0; Clear(); Home(); train.Away(); player.Teleport(Lobby.Spawn, -90); player.locked = false; }
        void Home() { lobby.gameObject.SetActive(true); lobby.look.Apply(lobby.spec); Look.Water(-999); player.cam.backgroundColor = lobby.spec.fog; tint = Color.white; menu = map = false; lobby.look.Tick(player.cam.transform.position, true); }
        void Clear() { if (world) { world.gameObject.SetActive(false); Destroy(world.gameObject); world = null; } if (view != null) { view.Free(); view = null; } haze = 0; }

        // ---------- przejscia ----------
        public void Faint(string why = null) { Respawn(why); }
        /// Gracz budzi sie w lobby. W lobby przenosimy tylko jego (zamowiony pociag jedzie dalej), z jaskini wracamy cala scena
        public void Respawn(string why = null) { if (busy) return; if (world) Hub(); else { menu = map = false; player.Teleport(Lobby.Spawn, -90); player.locked = false; } Note(why ?? "You passed out. The crew dragged you back.", 5); }
        /// Lup z jaskini razy mnoznik tej jaskini. Zwraca, ile naprawde wpadlo
        public int Earn(int n) { n = Mathf.RoundToInt(n * (world ? world.cave.spec.pay : 1)); cash += n; return n; }
        public void Note(string s, float t) { note = s; noteT = Time.time + t; }
        public void MapChanged() { if (view != null) view.Changed(); }
        public MapView View { get { return view; } }
        /// Skok prosto do jaskini, bez jazdy (klawisz R i testy). Pociag juz czeka na stacji.
        public void Go(CaveType t, int s) { if (!busy) StartCoroutine(Load(t, s, null, false)); }
        /// Zmiana sceny w tunelu: gracz siedzi w pociagu, a pod oslona ekranu wczytywania podmieniamy swiat
        public void Travel(Task<Cave> job, int s) { if (busy) return; if (train.inCave) StartCoroutine(Back()); else StartCoroutine(Load(train.goal, s, job, true)); }
        IEnumerator Load(CaveType t, int s, Task<Cave> job, bool ride)
        {
            // liczenie jaskini idzie w tle, wiec ekran ladowania nie zamarza
            busy = true; loadType = t; loadHome = false; loadT = Time.unscaledTime; menu = map = false; player.locked = true; yield return null; var sw = System.Diagnostics.Stopwatch.StartNew(); if (job == null) job = Task.Run(() => Cave.Make(t, s)); while (!job.IsCompleted || ride && Time.unscaledTime - loadT < 2.6f) yield return null;
            if (job.IsFaulted) { Debug.LogError("CaveTest: nie udalo sie zbudowac jaskini " + job.Exception); Hub(); yield break; }
            long gen = sw.ElapsedMilliseconds; Clear(); yield return null; lobby.gameObject.SetActive(false); sw.Restart(); seed = s; runs++; sticks = 3; world = World.Create(this, job.Result); view = new MapView(world); var c = world.cave.spec; tint = c.tint; player.cam.backgroundColor = c.fog;
            if (ride) train.Move(() => train.Station(world, true)); else { train.Away(); train.Station(world, false); player.Teleport(world.spawn, world.spawnYaw); } Physics.SyncTransforms(); yield return null; Resources.UnloadUnusedAssets(); yield return null; yield return Gfx.Warm(player.cam.transform.position); player.locked = false; busy = false; if (!ride) fade = 0; Note(c.title + "   #" + s, 5);
            Debug.Log("CaveTest: " + t + " seed " + s + " skala " + gen + " ms + wystroj " + sw.ElapsedMilliseconds + " ms, komory " + world.cave.rooms.Count + ", tunele " + world.cave.tunnels.Count + ", ukryte " + world.cave.secrets.Count + ", trojkaty skaly " + world.cave.triangles + ", rzeczy " + world.props + ", lampy " + world.look.lamps.Count + ", zadania " + world.uses.Count);
        }
        IEnumerator Back()
        {
            busy = true; loadHome = true; loadT = Time.unscaledTime; menu = map = false; player.locked = true; yield return null; Clear(); yield return null; Home(); train.cargo.Strays(); lobby.life.Tidy(); train.Move(() => train.Return()); lobby.look.Tick(player.cam.transform.position, true); Physics.SyncTransforms(); while (Time.unscaledTime - loadT < 2.2f) yield return null;
            player.locked = false; busy = false; Note("Back in Shaft 09. You brought $" + cash + ".", 5);
        }

        System.Action act; string hint;
        void Update()
        {
            if (cut) return;
            haze = Mathf.MoveTowards(haze, 0, Time.deltaTime * .25f); if (Inp.Esc) { if (menu || map) menu = map = false; else Lock(false); } if (Inp.Click && !menu && !lobby.screens.dress && !(lobby.lift && lobby.lift.Busy) && Cursor.lockState != CursorLockMode.Locked) Lock(true); if (busy) return; if (train.stage != Train.Stage.Leaving) fade = Mathf.MoveTowards(fade, 0, Time.deltaTime * .8f); var p = player.transform.position; act = null; hint = null;
            if (!world)
            {
                if (lobby.Lost(p) && !train.Aboard && !player.fly) { player.Teleport(Lobby.Spawn, -90); Note("That was close. Mind the gap.", 3); }
                bool near = (p - Lobby.Desk).magnitude < 2.9f, ask = train.stage == Train.Stage.Away || train.stage == Train.Stage.Open && !train.hasGoal; if (near && ask) { hint = "[E] Order a train"; act = () => { menu = true; }; if (menu) hint = null; } else { menu = false; if (near) hint = train.Status; }
                if (act == null && !menu && !lobby.screens.dress && !train.Aboard && !(lobby.lift && lobby.lift.Busy) && !(lobby.parlor && lobby.parlor.Busy)) { string x = lobby.lift ? lobby.lift.Hint(out act) : null; if (x == null && lobby.parlor && !lobby.life.hand) x = lobby.parlor.Hint(out act); if (x == null) x = lobby.life.Hint(out act); if (x != null) hint = x; }
                if (menu) { act = null; hint = null; int k = lobby.screens.Keys(); if (k >= 0) { menu = false; train.Order((CaveType)k); } }
                if (act == null && !menu && train.Aboard) { string y = train.Hint(p, out act) ?? lobby.life.Hint(out act); if (y != null) hint = y; }
            }
            else { hint = train.Hint(p, out act) ?? world.Hint(p, out act); int k = Inp.Num; if (k > 0) world.events.Fire(k - 1); if (Inp.Dynamite) world.Plant(); if (Inp.New) Go(world.cave.spec.type, Random.Range(1, 99999)); if (Inp.Home) { Hub(); return; } if (Inp.Map) { map = !map; if (map) view.Auto(); } if (map && Inp.Floor) view.Switch(); }
            if (Inp.Use && act != null) act(); if (world) Mist(); ca.colorFilter.Override(tint); vig.intensity.Override(.42f + .30f * (1 - player.health / 100));
        }
        /// Zarodniki i woda zmieniaja powietrze
        void Mist()
        {
            var c = world.cave.spec; bool u = player.underwater; float d = u ? .10f : Mathf.Lerp(c.fogDensity, .11f, haze); var f = u ? new Color(.006f, .030f, .036f) : Color.Lerp(c.fog, new Color(.07f, .11f, .04f), haze);
            Look.Air(f, c.ambTop, c.ambLow, d, World.Hex(c.rock[3])); player.cam.backgroundColor = f; tint = u ? new Color(.5f, .85f, 1) : Color.Lerp(c.tint, new Color(.8f, 1, .65f), haze);
        }

        // ---------- ekran ----------
        GUIStyle title, mid, small, tiny;
        void OnGUI()
        {
            if (cut || front.On && !busy) return;
            float k = Screen.height / 900f; GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1)); float W = Screen.width / k, H = 900; var cream = new Color(.96f, .90f, .78f); var dim = new Color(.96f, .90f, .78f, .62f);
            if (title == null) { title = new GUIStyle(GUI.skin.label) { font = big, fontSize = 38, alignment = TextAnchor.MiddleCenter }; mid = new GUIStyle(title) { font = font, fontSize = 23 }; small = new GUIStyle(mid) { fontSize = 18, alignment = TextAnchor.UpperLeft, richText = true }; tiny = new GUIStyle(small) { fontSize = 15 }; }
            if (!busy && !world && lobby.parlor && lobby.parlor.Gui(W, H)) return;
            if (busy) { Loading(W, H, cream, dim); return; } if (!world && (lobby.screens.Gui(W, H) || lobby.lift && lobby.lift.Gui(W, H))) return; if (fade > .003f) Box(new Rect(0, 0, W, H), new Color(0, 0, 0, fade));
            if (lobby.body && lobby.body.lids.Draw(W, H)) return;
            if (map && view != null) { view.Draw(W, H, font, big); return; }
            Box(new Rect(W / 2 - 1.5f, H / 2 - 1.5f, 3, 3), new Color(1, 1, 1, .6f)); if (hint != null && !menu) { hint = Binds.Fix(hint); float w = Wide(hint) + 44; Box(new Rect(W / 2 - w / 2, H - 214, w, 44), new Color(.05f, .04f, .035f, .78f)); Txt(new Rect(W / 2 - w / 2, H - 214, w, 44), hint, mid, cream); } if (Time.time < noteT) Txt(new Rect(0, H - 290, W, 50), note, mid, cream);
            float hints = Gfx.Counter ? Mathf.Min(900, W / 2 - 150) : 900; // podpowiedzi zawijaja sie przed licznikiem FPS
            string st = train.Status; if (st != null && !menu) Txt(new Rect(0, 58, W, 40), st, mid, new Color(1, .80f, .46f)); if (!world) { if (Options.Hints) { Keys(); Txt(new Rect(26, 22, hints, 120), keysHome, small, dim); } return; }
            var ev = world.events; Txt(new Rect(26, 20, 640, 30), "<b>" + world.cave.spec.title + "</b>   #" + seed, small, cream); if (Options.Hints) { Keys(); Txt(new Rect(26, 46, hints, 170), keysCave + "\nTest events:   <b>1</b> " + ev.names[0] + "   <b>2</b> " + ev.names[1] + "   <b>3</b> " + ev.names[2], tiny, dim); }
            Box(new Rect(26, H - 46, 224, 14), new Color(0, 0, 0, .55f)); Box(new Rect(28, H - 44, 220 * Mathf.Clamp01(player.health / 100), 10), new Color(.72f, .24f, .17f)); if (player.air < .99f) { Box(new Rect(26, H - 66, 224, 12), new Color(0, 0, 0, .55f)); Box(new Rect(28, H - 64, 220 * player.air, 8), new Color(.4f, .75f, .95f)); }
            MapView.Icon("tnt", new Rect(W - 86, H - 104, 48, 48)); Txt(new Rect(W - 132, H - 98, 44, 40), sticks.ToString(), mid, sticks > 0 ? cream : dim); if (cash > 0) Txt(new Rect(W - 330, 20, 304, 30), "$" + cash, new GUIStyle(small) { alignment = TextAnchor.UpperRight }, new Color(1, .82f, .45f));
            if (world.duckTotal > 0) Txt(new Rect(W - 330, H - 44, 304, 26), "Ducks " + world.ducks + "/" + world.duckTotal, new GUIStyle(tiny) { alignment = TextAnchor.UpperRight }, dim);
            if (WaterY > -900 && !player.underwater) Txt(new Rect(W - 330, cash > 0 ? 46 : 20, 304, 30), "Water " + Mathf.Max(0, player.transform.position.y - WaterY).ToString("0") + " m below you", new GUIStyle(tiny) { alignment = TextAnchor.UpperRight }, new Color(.62f, .85f, .95f));
            if (ev.banner != "") { Txt(new Rect(0, 150, W, 58), ev.banner, title, new Color(1, .74f, .32f)); Txt(new Rect(0, 206, W, 38), ev.sub, mid, cream); }
        }
        /// Ekran wczytywania: pociag jedzie po torze przez ciemny tunel, nad nim nazwa miejsca
        float loadT;
        void Loading(float W, float H, Color cream, Color dim)
        {
            float t = Time.unscaledTime, y = H / 2 + 96, x = W / 2 - 235; var c = CaveSpec.Get(loadType); var ink = new Color(.020f, .017f, .016f, 1); Box(new Rect(0, 0, W, H), ink); Txt(new Rect(0, H / 2 - 178, W, 70), loadHome ? "SHAFT 09" : c.title, title, cream); Txt(new Rect(0, H / 2 - 112, W, 40), loadHome ? "Heading home" : c.blurb, mid, dim);
            float off = Mathf.Repeat(t * 330, 46); for (float q = -46; q < W + 46; q += 46) Box(new Rect(q - off, y + 13, 24, 6), new Color(.16f, .105f, .07f)); Box(new Rect(0, y + 8, W, 4), new Color(.30f, .26f, .23f)); float o2 = Mathf.Repeat(t * 210, 260); for (float q = -260; q < W + 260; q += 260) { Box(new Rect(q - o2, y - 124, 14, 134), new Color(.055f, .042f, .036f)); Box(new Rect(q - o2 + 90, y - 112, 10, 8), new Color(.95f, .62f, .28f, .9f)); }
            var green = new Color(.30f, .345f, .20f); var iron = new Color(.105f, .10f, .098f); var glow = new Color(1, .70f, .36f); for (int i = 0; i < 4; i++)
            {
                float cx = x + i * 118, bob = Mathf.Sin(t * 13 + i * 1.7f) * 1.3f, w = 112; Box(new Rect(cx, y - 52 + bob, w, 46), green); Box(new Rect(cx, y - 55 + bob, w, 4), new Color(.50f, .27f, .15f)); Box(new Rect(cx, y - 22 + bob, w, 6), iron); for (int k = 0; k < 4; k++) { Box(new Rect(cx + 9 + k * 25, y - 45 + bob, 18, 18), iron); Box(new Rect(cx + 11 + k * 25, y - 43 + bob, 14, 14), glow * (.75f + .25f * Mathf.PerlinNoise(t * 4 + i, k))); Box(new Rect(cx + 17 + k * 25, y - 43 + bob, 2, 14), iron); } if (i < 3) Box(new Rect(cx + w, y - 44 + bob, 6, 36), iron);
                for (int k = 0; k < 4; k++) Box(new Rect(cx + 12 + k * 24, y - 6, 13, 13), iron);
            }
            Box(new Rect(x + 466, y - 30, 7, 9), new Color(1, .95f, .8f)); for (int i = 0; i < 9; i++) Box(new Rect(x + 474 + i * 22, y - 32 - i * 2.2f, 22, 13 + i * 4.4f), new Color(1, .84f, .55f, .16f * (1 - i / 9f)));
        }
        /// Lista klawiszy w rogu ekranu, skladana od nowa tylko po zmianie klawiszy w ustawieniach
        string keysHome, keysCave; int keysFor = -1;
        void Keys()
        {
            if (keysFor == Binds.Stamp) return; keysFor = Binds.Stamp; string a = Binds.Name(Key.W), b = Binds.Name(Key.A), c = Binds.Name(Key.S), d = Binds.Name(Key.D), gap = (a + b + c + d).Length > 4 ? " " : "";
            keysHome = "<b>SHAFT 09</b>\n" + a + gap + b + gap + c + gap + d + " walk   " + Binds.Name(Key.LeftShift) + " run   " + Binds.Name(Key.Space) + " jump   " + Binds.Name(Key.F) + " lamp   " + Binds.Name(Key.E) + " use, pick up   ESC menu";
            keysCave = "<b>" + Binds.Name(Key.M) + "</b> map   <b>" + Binds.Name(Key.G) + "</b> dynamite   <b>" + Binds.Name(Key.F) + "</b> lamp   <b>" + Binds.Name(Key.R) + "</b> new cave   <b>" + Binds.Name(Key.H) + "</b> leave   <b>" + Binds.Name(Key.V) + "</b> fly   <b>ESC</b> menu";
        }
        void Txt(Rect r, string s, GUIStyle st, Color c) { GUI.color = new Color(0, 0, 0, .75f * c.a); GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), s, st); GUI.color = c; GUI.Label(r, s, st); GUI.color = Color.white; }
        readonly GUIContent said = new GUIContent(); float saidW;
        float Wide(string s) { if (said.text != s) { said.text = s; saidW = mid.CalcSize(said).x; } return saidW; }
        void Box(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
    }
}
