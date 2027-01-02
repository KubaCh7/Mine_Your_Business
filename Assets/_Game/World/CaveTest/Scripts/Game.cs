using System.Collections;
using System.Threading.Tasks;
using MineYourBusiness.Core;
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
        /// Cutscene of a crew that did not pay the quota, or that paid the last one (NightPart.Win) or the first one (NightPart.Paid), or that settled with too little (NightPart.Short, right before NightPart.Loss). Called once on every machine, with a black screen and the player in bed. The function given to it ends it on this machine alone; the new game starts for all at once (INight.LossSeconds). Empty: a black screen that says GAME OVER
        public static System.Action<Game, System.Action> Loss;
        public int seed = 1, runs, sticks = 3, cash;
        public Lobby lobby; public Train train; public FreightTrain freight; public float fade; CaveType loadType; bool loadHome; string note = ""; float noteT; Bloom bloom; ColorAdjustments ca; Vignette vig; MapView view; Color tint = Color.white; Font font, big;
        public float WaterY { get { return world ? world.water : -999; } }
        /// Woda w tym miejscu: osobne zbiorniki z CaveRig, a poza nimi wspolne lustro jaskini
        public float WaterAt(Vector3 p) { return CaveRig.WaterAt(p, world ? world.water : -999); }
        /// Network mode (scene Main): the player is the networked body given by NetWorld, everything this game creates hangs under its own object, and home is the spawn place that body got from the host. Solo: net is null and home is Lobby.Spawn.
        MineYourBusiness.Core.ILocalBody net; Vector3 home = Lobby.Spawn; float homeYaw = -90; public bool Net { get { return net != null; } }
        /// Network mode: is the local player alive. The dead stay where they fell and watch the others, but their machine still travels with the crew.
        public bool Alive { get { if (net == null) return true; var all = PlayerRegistry.All; for (int i = 0; i < all.Count; i++) if (all[i].Body == net.Root) return all[i].IsAlive; return true; } }

        void Awake()
        {
            Application.runInBackground = true; useGUILayout = false; Props.Load(); font = Resources.Load<Font>("CaveTest/MapFont"); big = Resources.Load<Font>("CaveTest/MapTitle"); net = NetWorld.Body;
            // other players have their own cameras and lights, so the scene is only cleared in the solo game
            if (net == null) { foreach (var c in FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) c.gameObject.SetActive(false); foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) l.gameObject.SetActive(false); }
            if (net != null) { player = Player.Attach(this, net); home = net.Root.position; homeYaw = net.Root.eulerAngles.y; } else player = Player.Create(this); var cd = net != null ? player.cam.GetUniversalAdditionalCameraData() : player.cam.gameObject.AddComponent<UniversalAdditionalCameraData>(); cd.renderPostProcessing = true; cd.requiresDepthTexture = true; cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            // nasycone kolory, poswiata wokol swiatel, ciemne brzegi kadru
            var p = post = Post(net != null ? transform : null); p.TryGet(out bloom); p.TryGet(out vig); p.TryGet(out ca); Gfx.Begin(gameObject, this, player.cam, cd); if (net != null) Options.Begin(p, player.cam);
            RenderSettings.skybox = null; RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.reflectionIntensity = 0; seed = Random.Range(1, 99999); lobby = Lobby.Create(this); var dust = Dust.Create(this); train = Train.Create(this); if (net != null) { lobby.transform.SetParent(transform, false); train.transform.SetParent(transform, false); freight.transform.SetParent(transform, false); dust.transform.SetParent(transform, false); gameObject.AddComponent<CrewLamps>().game = this; gameObject.AddComponent<Tutorial>().game = this; } Hub(); Lock(true); if (net == null) { front = MainMenu.Create(this); front.Title(); }
        }
        /// Efekty obrazu, te same w grze i w menu przed polaczeniem
        public static VolumeProfile Post(Transform parent)
        {
            var v = new GameObject("Post").AddComponent<Volume>(); if (parent) v.transform.SetParent(parent, false); v.isGlobal = true; v.priority = 50; var p = ScriptableObject.CreateInstance<VolumeProfile>(); v.profile = p;
            var bloom = p.Add<Bloom>(true); bloom.intensity.Override(.75f); bloom.threshold.Override(.95f); bloom.tint.Override(new Color(1, .93f, .84f)); bloom.scatter.Override(.72f); var tm = p.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.Neutral); var vig = p.Add<Vignette>(true); vig.intensity.Override(.42f); vig.smoothness.Override(.45f);
            var ca = p.Add<ColorAdjustments>(true); ca.postExposure.Override(.20f); ca.contrast.Override(14); ca.saturation.Override(-6); var st = p.Add<SplitToning>(true); st.shadows.Override(new Color(.42f, .50f, .60f)); st.highlights.Override(new Color(.56f, .50f, .43f)); st.balance.Override(-20); /* cold shadows, warm light */ var fg = p.Add<FilmGrain>(true); fg.type.Override(FilmGrainLookup.Medium2); fg.intensity.Override(.18f); fg.response.Override(.75f); p.Add<ChromaticAberration>(true).intensity.Override(.05f); p.Add<MotionBlur>(true).intensity.Override(0);
            // the stylized look: more glow, violet shadows, warm light. The numbers were fitted so that the picture comes out like the preview Kuba accepted
            if (Look.Stylized) { bloom.intensity.Override(1.15f); bloom.threshold.Override(.86f); ca.postExposure.Override(.77f); ca.contrast.Override(-1.3f); ca.saturation.Override(15); st.shadows.Override(new Color(.156f, .044f, .207f)); st.highlights.Override(new Color(.50f, .60f, .49f)); st.balance.Override(5.8f); fg.intensity.Override(.05f); }
            return p;
        }
        public static void Lock(bool on) { Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !on; }

        // ---------- lobby ----------
        public void Hub() { StopAllCoroutines(); busy = false; fade = 0; Clear(); Home(); train.Away(); player.Teleport(home, homeYaw); player.locked = false; }
        void Home() { lobby.gameObject.SetActive(true); lobby.look.Apply(lobby.spec); Look.Water(-999); player.cam.backgroundColor = Look.Back(lobby.spec.fog); tint = Color.white; menu = map = false; lobby.look.Tick(player.cam.transform.position, true); }
        public void Clear() { if (world) { world.gameObject.SetActive(false); Destroy(world.gameObject); world = null; } if (view != null) { view.Free(); view = null; } haze = 0; }

        // ---------- przejscia ----------
        public void Faint(string why = null) { if (net == null) Respawn(why); else if (!busy) Rescue(why ?? "You passed out. The crew dragged you back."); }
        /// Gracz budzi sie w lobby. W lobby przenosimy tylko jego (zamowiony pociag jedzie dalej), z jaskini wracamy cala scena
        public void Respawn(string why = null) { if (net != null) { Faint(why); return; } if (busy) return; if (world) Hub(); else { menu = map = false; player.Teleport(home, homeYaw); player.locked = false; } Note(why ?? "You passed out. The crew dragged you back.", 5); }
        /// Pociag uderzyl gracza. v = predkosc, z jaka odlatuje cialo
        public void Struck(Vector3 v, string why) { if (net != null) { if (!busy && Alive) net.Struck(v, () => Rescue(why)); } else if (player.body) player.body.Struck(v, why); }
        /// A danger of the cave hits the local player: slabs, a runaway cart, a blast. Physics takes the body, also when it dies of it. v = how fast it is thrown (m/s, at most 18). canKill false always leaves some health. why = the note after waking up (solo only: in the network game the body stays there and the player watches the others).
        /// False: nothing happens, because the player is travelling, dead, or lies there already and this would not kill it.
        public bool Hit(Vector3 v, int damage, bool canKill, string why)
        {
            if (busy || !Alive) return false; bool hit = net != null ? net.Hit(v, damage, canKill) : player.body && player.body.Hit(v, damage, canKill, why);
            if (hit) player.shake = Mathf.Max(player.shake, .8f); return hit;
        }
        /// Network mode: the crew puts the player back on safe ground, the lobby place or the cave platform, a little worse for wear. The world stays as it is for everybody.
        public void Rescue(string why) { if (!Alive) return; CloseScreens(); if (world) player.Teleport(world.spawn, world.spawnYaw); else player.Teleport(home, homeYaw); player.Wound(Bruise); Note(why, 5); }
        /// Network mode: a ladder. The body's movement belongs to the player code, so instead of climbing rung by rung the player is set down at the other end behind a short blink.
        public void Hop(Vector3 to, Vector3 facing) { if (busy || hopping) return; StartCoroutine(Hopping(to, facing)); }
        bool hopping;
        IEnumerator Hopping(Vector3 to, Vector3 facing)
        {
            hopping = true; player.locked = true; for (float t = 0; t < .22f; t += Time.deltaTime) { fade = Mathf.Max(fade, t / .22f); yield return null; }
            facing.y = 0; fade = 1; player.Teleport(to + Vector3.up * .1f, facing.sqrMagnitude > .01f ? Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg : player.transform.eulerAngles.y); yield return null; player.locked = false; hopping = false;
        }
        /// Health lost in the network game by a player the crew had to pull out of trouble (the abyss, the train). It never kills.
        public const int Bruise = 30;
        /// Network mode: shuts the terminal, the wardrobe and the lift screen when the player is moved away from them
        public void CloseScreens() { menu = map = false; if (!lobby) return; if (lobby.screens.dress) lobby.screens.Leave(); if (lobby.lift) lobby.lift.open = false; }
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
            long gen = sw.ElapsedMilliseconds; Clear(); yield return null; lobby.gameObject.SetActive(false); sw.Restart(); seed = s; runs++; sticks = 3; world = World.Create(this, job.Result); view = new MapView(world); var c = world.cave.spec; tint = c.tint; player.cam.backgroundColor = Look.Back(c.fog);
            if (ride) train.Move(() => train.Station(world, true)); else { train.Away(); train.Station(world, false); player.Teleport(world.spawn, world.spawnYaw); } Physics.SyncTransforms(); yield return null; Resources.UnloadUnusedAssets(); yield return null; yield return Gfx.Warm(player.cam.transform.position); player.locked = false; busy = false; if (!ride) fade = 0; Note(c.title + "   #" + s, 5);
            Debug.Log("CaveTest: " + t + " seed " + s + " skala " + gen + " ms + wystroj " + sw.ElapsedMilliseconds + " ms, komory " + world.cave.rooms.Count + ", tunele " + world.cave.tunnels.Count + ", ukryte " + world.cave.secrets.Count + ", trojkaty skaly " + world.cave.triangles + ", rzeczy " + world.props + ", lampy " + world.look.lamps.Count + ", zadania " + world.uses.Count);
        }
        IEnumerator Back()
        {
            busy = true; loadHome = true; loadT = Time.unscaledTime; menu = map = false; player.locked = true; yield return null; Clear(); yield return null; Home(); train.cargo.Strays(); lobby.life.Tidy(); train.Move(() => train.Return()); lobby.look.Tick(player.cam.transform.position, true); Physics.SyncTransforms(); while (Time.unscaledTime - loadT < 2.2f) yield return null;
            player.locked = false; busy = false; Note("Back in the Debt Hole. You brought $" + cash + ".", 5);
        }

        // ---------- network mode: the whole crew travels together ----------
        /// The lobby and the cave are built at the same coordinates and only one of them stands on a machine. The host's timetable (ITrain) says where the crew is; when this machine stands in the other place, it swaps the world behind the loading screen and tells the host when it is done.
        bool Swap()
        {
            var line = GameServices.Train; if (line == null) return false; var st = line.Stage; bool cave = line.ToCave ? st >= TrainStage.Loading : st == TrainStage.Closing || st == TrainStage.Leaving;
            if (cave && !world && line.Seed != broken) { StartCoroutine(NetLoad((CaveType)line.CaveType, line.Seed)); return true; } if (!cave && world) { StartCoroutine(NetBack()); return true; } return false;
        }
        /// Seed of a cave this machine could not build. It is not tried again.
        int broken;
        /// Is the train still held in the tunnel by the host, waiting for every machine to build the place it is heading for
        static bool Held(bool toCave) { var line = GameServices.Train; return line != null && line.Stage == TrainStage.Loading && line.ToCave == toCave; }
        /// Building a place stops this machine for seconds, and a host that hangs sends nothing. So the word that the train is held goes out to the others first.
        IEnumerator Word() { yield return null; while (Time.unscaledTime - loadT < .2f) yield return null; }
        IEnumerator NetLoad(CaveType t, int s)
        {
            busy = true; loadType = t; loadHome = false; loadT = Time.unscaledTime; CloseScreens(); player.locked = true; yield return Word(); var sw = System.Diagnostics.Stopwatch.StartNew(); var job = train.Job(t, s); while (!job.IsCompleted) yield return null;
            if (job.IsFaulted) { Debug.LogError("CaveTest: nie udalo sie zbudowac jaskini " + job.Exception); broken = s; var l = GameServices.Train; if (l != null) l.WorldReady(-1); while (Held(true)) yield return null; player.locked = false; busy = false; yield break; }
            long gen = sw.ElapsedMilliseconds; Clear(); yield return null; lobby.gameObject.SetActive(false); sw.Restart(); seed = s; runs++; world = World.Create(this, job.Result); view = new MapView(world); var c = world.cave.spec; tint = c.tint; player.cam.backgroundColor = Look.Back(c.fog);
            // riders keep their place in the car; anybody else alive is put on the platform, the dead stay where they are
            bool live = Alive, ride = live && train.Aboard; train.Move(() => train.Station(world, true), ride); if (live && !ride) player.Teleport(world.spawn, world.spawnYaw); Physics.SyncTransforms(); yield return null; Resources.UnloadUnusedAssets(); yield return null; yield return Gfx.Warm(player.cam.transform.position);
            Debug.Log("CaveTest: " + t + " seed " + s + " skala " + gen + " ms + wystroj " + sw.ElapsedMilliseconds + " ms, komory " + world.cave.rooms.Count + ", tunele " + world.cave.tunnels.Count + ", trojkaty skaly " + world.cave.triangles + ", rzeczy " + world.props + ", lampy " + world.look.lamps.Count + ", " + world.Walk + ", miejsca " + world.Spots.Count + ", suma " + world.cave.Checksum() + ", wczytywanie " + (Time.unscaledTime - loadT).ToString("0.0") + " s");
            // the host needs the places for ore in a moment. Searching the walls takes long, so it is done behind the loading screen
            if (RigNet.Host) { var seams = world.WallSpots; Debug.Log("CaveTest: " + seams.Count + " places for ore in the walls"); }
            var line = GameServices.Train; if (line != null) line.WorldReady(world.cave.Checksum()); while (Held(true)) yield return null; player.locked = false; busy = false; Note(c.title + "   #" + s, 5);
        }
        IEnumerator NetBack()
        {
            busy = true; loadHome = true; loadT = Time.unscaledTime; CloseScreens(); player.locked = true; yield return Word(); bool live = Alive, ride = live && train.Aboard; Clear(); yield return null; Home(); train.cargo.Strays(); lobby.life.Tidy(); train.Move(() => train.Return(), ride); if (live && !ride) player.Teleport(home, homeYaw);
            lobby.look.Tick(player.cam.transform.position, true); Physics.SyncTransforms(); var line = GameServices.Train; if (line != null) line.WorldReady(0); while (Time.unscaledTime - loadT < 2.2f || Held(false)) yield return null; player.locked = false; busy = false; Note("Back in the Debt Hole.", 5);
        }

        System.Action act; string hint;
        void Update()
        {
            if (net != null) Night();
            // network mode: the train does not wait for a film or a menu, the world is swapped with the crew anyway
            if (cut) { if (net != null && !busy) Swap(); return; }
            haze = Mathf.MoveTowards(haze, 0, Time.deltaTime * .25f); if (Inp.Esc) { if (menu || map) menu = map = false; else if (net == null) Lock(false); } if (net == null && Inp.Click && !menu && !lobby.screens.dress && !(lobby.lift && lobby.lift.Busy) && Cursor.lockState != CursorLockMode.Locked) Lock(true); if (busy) return; if (net != null && Swap()) return; if (train.stage != Train.Stage.Leaving) fade = Mathf.MoveTowards(fade, 0, Time.deltaTime * .8f); var p = player.transform.position; act = null; hint = null; bool live = Alive;
            if (!world)
            {
                if (live && lobby.Lost(p) && !train.Aboard && !player.fly) { player.Teleport(home, homeYaw); Note(net != null && lobby.lift ? "That was close. Press [E] at the edge to call the lift." : "That was close. Mind the gap.", 4); }
                // network mode: the order goes to the host, and until its timetable has arrived on this machine the desk stays quiet
                bool near = live && (p - Lobby.Desk).magnitude < 2.9f, ask = (train.stage == Train.Stage.Away || train.stage == Train.Stage.Open && !train.hasGoal) && (net == null || GameServices.Train != null); bool tired = net != null && GameServices.Night != null && (GameServices.Night.Tired || abed); if (near && ask && !tired) { hint = "[E] Order a train"; act = () => { menu = true; }; if (menu) hint = null; } else { menu = false; if (near) hint = tired ? "One ride a day. Sleep in the crew quarters above the bar" : train.Status; }
                if (net != null && live && !abed && act == null && !menu && !lobby.screens.dress && lobby.quarters) { string x = lobby.quarters.Hint(p, player.cam.transform, out act); if (x != null) hint = x; }
                if (act == null && !menu && !lobby.screens.dress && !train.Aboard && !(lobby.lift && lobby.lift.Busy) && !(lobby.parlor && lobby.parlor.Busy)) { string x = lobby.lift ? lobby.lift.Hint(out act) : null; if (x == null && lobby.parlor && !lobby.life.hand) x = lobby.parlor.Hint(out act); if (x == null && lobby.lift) x = lobby.lift.room.Hint(out act); if (x == null) x = lobby.life.Hint(out act); if (x == null && lobby.lift) x = lobby.lift.Call(out act); if (x != null) hint = x; }
                if (act == null && !menu) { System.Action rig; string y = CaveRig.Hint(p, out rig); if (y != null) { hint = y; act = rig; } }
                if (menu) { act = null; hint = null; int k = lobby.screens.Keys(); if (k >= 0 && train.CanOrder((CaveType)k) && train.CanPay((CaveType)k)) { menu = false; train.Order((CaveType)k); } }
                if (act == null && !menu && train.Aboard) { string y = train.Hint(p, out act) ?? lobby.life.Hint(out act); if (y != null) hint = y; }
            }
            else
            {
                hint = train.Hint(p, out act) ?? CaveRig.Hint(p, out act) ?? world.Hint(p, out act);
                // the test keys of the solo game (events, dynamite, new cave, home) stay out of the network game
                if (net == null) { int k = Inp.Num; if (k > 0) world.events.Fire(k - 1); if (Inp.Dynamite) world.Plant(); if (Inp.New) Go(world.cave.spec.type, Random.Range(1, 99999)); if (Inp.Home) { Hub(); return; } }
                if (Inp.Map) { map = !map; if (map) view.Auto(); } if (map && Inp.Floor) view.Switch();
            }
            if (!live || Inp.watching) { act = null; hint = null; menu = map = false; }
            if (abed) { var n = GameServices.Night; bool up = n.Part == NightPart.None; menu = map = false; act = null; hint = null; if (up) { act = n.GetUp; hint = "[E] Get up      IN BED " + n.InBed + "/" + PlayerRegistry.All.Count + (n.Countdown >= 0 ? "      NIGHT IN " + Mathf.CeilToInt(n.Countdown) + " S" : ""); } }
            if (net != null) { net.UseTaken = act != null; net.ClickTaken = world ? world.hand : lobby.life.hand; net.ThrowTaken = map; } if (Inp.Use && act != null) act(); if (world) Mist(); ca.colorFilter.Override(tint); vig.intensity.Override(.42f + .30f * (1 - player.health / 100));
        }
        /// Network mode: the player lies in a bed of the crew quarters
        bool abed, settled; NightPart losing; readonly Eyelids sleep = new Eyelids();
        /// Network mode, every frame, also under a film: beds, closed eyes and the cutscene of a lost game (INight). The body goes to the bed by itself (PlayerMovement).
        void Night()
        {
            var n = GameServices.Night; int bed = -1; if (n != null) foreach (var o in PlayerRegistry.All) if (o.Body == net.Root) bed = n.BedOf(o.ClientId); bool was = abed; abed = bed >= 0;
            if (abed && !was) { CloseScreens(); if (lobby && lobby.parlor) lobby.parlor.Leave(); fade = 1; }
            if (abed && !cut) player.locked = true; else if (was && !abed) { if (!cut && !busy) player.locked = false; fade = 1; }
            var part = n != null ? n.Part : NightPart.None; float t = n != null ? n.PartAge : 0;
            // too little for the boss: everybody stands still wherever they are, until the beds take over
            bool held = part == NightPart.Short && !abed; if (held && !settled) { CloseScreens(); if (lobby && lobby.parlor) lobby.parlor.Leave(); } if (held) player.locked = true; else if (settled && !abed && !cut && !busy) player.locked = false; settled = held;
            sleep.shut = part == NightPart.Loss || part == NightPart.Win || part == NightPart.Paid ? 1 : part == NightPart.Short ? Mathf.Clamp01(t / .5f) : part == NightPart.Falling ? Mathf.Lerp(.16f, 1, Shut(t / Mathf.Max(.1f, n.FallSeconds - .6f))) : part == NightPart.Rising ? 1 - Shut((t - .4f) / 1.8f) : abed ? .16f : 0;
            var now = (part == NightPart.Loss || part == NightPart.Win || part == NightPart.Paid) && abed || part == NightPart.Short && t > .5f ? part : NightPart.None; if (now == losing) return; losing = now;
            if (film) Over(); if (now == NightPart.None || Loss == null) return; film = cut = true;
            int turn = ++filmed; try { Loss(this, () => { if (turn == filmed && film) Over(); }); } catch (System.Exception e) { Debug.LogException(e); Over(); }
        }
        bool film; int filmed;
        void Over() { film = cut = false; filmed++; player.locked = abed || settled; Lock(true); }
        /// Eyes that get heavy: one long blink, then they stay shut
        static float Shut(float k) { k = Mathf.Clamp01(k); float s = k < .35f ? Mathf.Sin(k / .35f * Mathf.PI) * .6f : (k - .35f) / .65f; s = Mathf.Clamp01(s); return s * s * (3 - 2 * s); }
        /// Zarodniki i woda zmieniaja powietrze
        public static readonly Color Murk = new Color(.006f, .046f, .054f);
        void Mist()
        {
            var c = world.cave.spec; bool u = player.underwater; float d = u ? .085f : Mathf.Lerp(c.fogDensity, .11f, haze); var f = u ? Murk : Color.Lerp(c.fog, new Color(.07f, .11f, .04f), haze);
            Look.Air(f, c.ambTop, c.ambLow, d, World.Hex(c.rock[3])); player.cam.backgroundColor = Look.Back(f); tint = u ? new Color(.5f, .85f, 1) : Color.Lerp(c.tint, new Color(.8f, 1, .65f), haze);
        }

        // ---------- ekran ----------
        GUIStyle title, mid, small, tiny; string caveName; int nameFor; object nameOf; static bool Thin { get { return MineYourBusiness.Core.Hud.Thin; } }
        void OnGUI()
        {
            if (cut || front && front.On && !busy) return;
            float k = Screen.height / 900f; GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1)); float W = Screen.width / k, H = 900; var cream = new Color(.96f, .90f, .78f); var dim = new Color(.96f, .90f, .78f, .62f);
            if (title == null) { title = new GUIStyle(GUI.skin.label) { font = big, fontSize = 38, alignment = TextAnchor.MiddleCenter }; mid = new GUIStyle(title) { font = font, fontSize = 23 }; small = new GUIStyle(mid) { fontSize = 18, alignment = TextAnchor.UpperLeft, richText = true }; tiny = new GUIStyle(small) { fontSize = 15 }; }
            if (!busy && !world && lobby.parlor && lobby.parlor.Gui(W, H)) return;
            if (busy) { Loading(W, H, cream, dim); return; } if (!world && (lobby.screens.Gui(W, H) || lobby.lift && lobby.lift.Gui(W, H))) return; if (fade > .003f) Box(new Rect(0, 0, W, H), new Color(0, 0, 0, fade));
            if (sleep.Draw(W, H)) { if (losing != NightPart.None && Loss == null && GameServices.Night is { Part: NightPart.Loss }) { Txt(new Rect(0, H / 2 - 60, W, 60), "GAME OVER", title, new Color(1, .42f, .30f)); Txt(new Rect(0, H / 2, W, 40), "The quota was not paid.", mid, cream); } return; }
            if (lobby.body && lobby.body.lids.Draw(W, H)) return;
            if (map && view != null) { view.Draw(W, H, font, big); return; } if (net != null && !Alive) return;
            Box(new Rect(W / 2 - 1.5f, H / 2 - 1.5f, 3, 3), new Color(1, 1, 1, .6f)); if (hint != null && !menu) { hint = Binds.Fix(hint); if (Thin) Line(H - 232, hint, 13, Color.white); else { float w = Wide(hint) + 44; MineYourBusiness.Core.Stone.Slab(new Rect(W / 2 - w / 2 - 12, H - 216, w + 24, 48)); Txt(new Rect(W / 2 - w / 2, H - 214, w, 44), hint, mid, cream); } } if (Time.time < noteT) if (Thin) Line(H - 290, note, 13, Color.white); else Txt(new Rect(0, H - 290, W, 50), note, mid, cream);
            float hints = Thin ? Mathf.Min(620, W / 2 - 60) : Gfx.Counter ? Mathf.Min(900, W / 2 - 150) : 900; // podpowiedzi zawijaja sie przed licznikiem FPS
            string st = net == null ? train.Status : null; if (st != null && !menu) if (Thin) Line(58, st, 13, MineYourBusiness.Core.Sketch.Amber); else Txt(new Rect(0, 58, W, 40), st, mid, new Color(1, .80f, .46f)); if (!world) { if (Options.Hints) { Keys(); if (Thin) Few(34, hints, keysHome, 9.5f); else Txt(new Rect(26, 22, hints, 120), keysHome, small, dim); } return; }
            var ev = world.events; if (Thin) { if (nameFor != seed || !ReferenceEquals(nameOf, world)) { nameFor = seed; nameOf = world; caveName = "<b>" + world.cave.spec.title + "</b>  #" + seed; } Few(34, 640, caveName, 13); } else Txt(new Rect(26, 20, 640, 30), "<b>" + world.cave.spec.title + "</b>   #" + seed, small, cream);
            // network mode: health, dynamite and cash belong to other systems there, so the solo bars and counters stay away
            if (net != null) { if (Options.Hints) { Keys(); if (Thin) Few(60, hints, keysCave, 9.5f); else Txt(new Rect(26, 46, hints, 40), keysCave, tiny, dim); } }
            else
            {
                if (Options.Hints) { Keys(); Txt(new Rect(26, Thin ? 56 : 46, hints, 170), keysCave + "\nTest events:   <b>1</b> " + ev.names[0] + "   <b>2</b> " + ev.names[1] + "   <b>3</b> " + ev.names[2], tiny, dim); }
                Box(new Rect(26, H - 46, 224, 14), new Color(0, 0, 0, .55f)); Box(new Rect(28, H - 44, 220 * Mathf.Clamp01(player.health / 100), 10), new Color(.72f, .24f, .17f)); if (player.air < .99f) { Box(new Rect(26, H - 66, 224, 12), new Color(0, 0, 0, .55f)); Box(new Rect(28, H - 64, 220 * player.air, 8), new Color(.4f, .75f, .95f)); }
                MapView.Icon("tnt", new Rect(W - 86, H - 104, 48, 48)); Txt(new Rect(W - 132, H - 98, 44, 40), sticks.ToString(), mid, sticks > 0 ? cream : dim); if (cash > 0) Txt(new Rect(W - 330, Thin ? 62 : 20, 304, 30), "$" + cash, new GUIStyle(small) { alignment = TextAnchor.UpperRight }, new Color(1, .82f, .45f));
            }
            if (world.duckTotal > 0) Txt(new Rect(W - 330, H - 44, 304, 26), "Ducks " + world.ducks + "/" + world.duckTotal, new GUIStyle(tiny) { alignment = TextAnchor.UpperRight }, dim);
            if (WaterY > -900 && !player.underwater) Txt(new Rect(W - 330, (cash > 0 ? 46 : 20) + (!Thin ? 0 : net != null ? 92 : 42), 304, 30), "Water " + Mathf.Max(0, player.transform.position.y - WaterY).ToString("0") + " m below you", new GUIStyle(tiny) { alignment = TextAnchor.UpperRight }, new Color(.62f, .85f, .95f));
            if (ev.banner != "" && Thin) { Line(166, ev.banner, 26, MineYourBusiness.Core.Sketch.Amber); Line(206, ev.sub, 13, Color.white); } else if (ev.banner != "") { Txt(new Rect(0, 150, W, 58), ev.banner, title, new Color(1, .74f, .32f)); Txt(new Rect(0, 206, W, 38), ev.sub, mid, cream); }
        }
        /// Ekran wczytywania: pociag jedzie po torze przez ciemny tunel, nad nim nazwa miejsca
        float loadT;
        void Loading(float W, float H, Color cream, Color dim)
        {
            float t = Time.unscaledTime, y = H / 2 + 96, x = W / 2 - 235; var c = CaveSpec.Get(loadType); var ink = new Color(.020f, .017f, .016f, 1); Box(new Rect(0, 0, W, H), ink); Txt(new Rect(0, H / 2 - 178, W, 70), loadHome ? "DEBT HOLE" : c.title, title, cream); Txt(new Rect(0, H / 2 - 112, W, 40), loadHome ? "Heading home" : c.blurb, mid, dim);
            float off = Mathf.Repeat(t * 330, 46); for (float q = -46; q < W + 46; q += 46) Box(new Rect(q - off, y + 13, 24, 6), new Color(.16f, .105f, .07f)); Box(new Rect(0, y + 8, W, 4), new Color(.30f, .26f, .23f)); float o2 = Mathf.Repeat(t * 210, 260); for (float q = -260; q < W + 260; q += 260) { Box(new Rect(q - o2, y - 124, 14, 134), new Color(.055f, .042f, .036f)); Box(new Rect(q - o2 + 90, y - 112, 10, 8), new Color(.95f, .62f, .28f, .9f)); }
            var green = new Color(.30f, .345f, .20f); var iron = new Color(.105f, .10f, .098f); var glow = new Color(1, .70f, .36f); for (int i = 0; i < 4; i++)
            {
                float cx = x + i * 118, bob = Mathf.Sin(t * 13 + i * 1.7f) * 1.3f, w = 112; Box(new Rect(cx, y - 52 + bob, w, 46), green); Box(new Rect(cx, y - 55 + bob, w, 4), new Color(.50f, .27f, .15f)); Box(new Rect(cx, y - 22 + bob, w, 6), iron); for (int k = 0; k < 4; k++) { Box(new Rect(cx + 9 + k * 25, y - 45 + bob, 18, 18), iron); Box(new Rect(cx + 11 + k * 25, y - 43 + bob, 14, 14), glow * (.75f + .25f * Mathf.PerlinNoise(t * 4 + i, k))); Box(new Rect(cx + 17 + k * 25, y - 43 + bob, 2, 14), iron); } if (i < 3) Box(new Rect(cx + w, y - 44 + bob, 6, 36), iron);
                for (int k = 0; k < 4; k++) Box(new Rect(cx + 12 + k * 24, y - 6, 13, 13), iron);
            }
            Box(new Rect(x + 466, y - 30, 7, 9), new Color(1, .95f, .8f)); for (int i = 0; i < 9; i++) Box(new Rect(x + 474 + i * 22, y - 32 - i * 2.2f, 22, 13 + i * 4.4f), new Color(1, .84f, .55f, .16f * (1 - i / 9f)));
        }
        /// Rzeczy z fizyka po numerze: w lobby i w jaskini o tym ziarnie. null = nie ma jej teraz na tym komputerze
        public Loose FindLoose(int place, int index, int seed)
        {
            if (place == Loose.InLobby) { var all = lobby && lobby.life ? lobby.life.loose : null; return all != null && index >= 0 && index < all.Count ? all[index] : null; }
            return world && this.seed == seed ? world.BitAt(index) : null;
        }
        /// Rzeczy z miejsca, w ktorym teraz jest ekipa
        public System.Collections.Generic.IEnumerable<Loose> AllLoose()
        {
            if (world) for (int i = 0; i < world.BitCount; i++) yield return world.BitAt(i); else if (lobby && lobby.life) for (int i = 0; i < lobby.life.loose.Count; i++) yield return lobby.life.loose[i];
        }
        /// Rzecz spadla poza swiat i nikt jej juz nie znajdzie
        public bool Fallen(Vector3 p) { return p.y < (world ? world.cave.Lowest - 12 : BossRoom.Floor - 6); }
        public void Shards(Vector3 p) { if (lobby && lobby.life) lobby.life.Shards(p); }
        /// Lista klawiszy w rogu ekranu, skladana od nowa tylko po zmianie klawiszy w ustawieniach
        string keysHome, keysCave; int keysFor = -1;
        void Keys()
        {
            if (keysFor == Binds.Stamp) return; keysFor = Binds.Stamp; string a = Binds.Name(Key.W), b = Binds.Name(Key.A), c = Binds.Name(Key.S), d = Binds.Name(Key.D), gap = (a + b + c + d).Length > 4 ? " " : "";
            keysHome = "<b>DEBT HOLE</b>\n" + a + gap + b + gap + c + gap + d + " walk   " + Binds.Name(Key.LeftShift) + " run   " + Binds.Name(Key.Space) + " jump   " + Binds.Name(Key.T) + " lamp   " + Binds.Name(Key.E) + " use, pick up   ESC menu"; if (Net) { string hands = "RMB hold   " + Binds.Name(Key.Q) + " throw   " + Binds.Name(Key.Digit1) + " " + Binds.Name(Key.Digit2) + " " + Binds.Name(Key.Digit3) + " tools   " + Binds.Name(Key.F) + " left hand"; keysHome = keysHome.Replace(" run   ", " run   " + Binds.Name(Key.LeftCtrl) + " crouch   ").Replace(" use, pick up   ", " use   " + hands + "   "); keysCave = "<b>" + Binds.Name(Key.M) + "</b> map   <b>" + Binds.Name(Key.T) + "</b> lamp   <b>RMB</b> hold   <b>" + Binds.Name(Key.Q) + "</b> throw   <b>ESC</b> menu"; return; }
            keysCave = "<b>" + Binds.Name(Key.M) + "</b> map   <b>" + Binds.Name(Key.G) + "</b> dynamite   <b>" + Binds.Name(Key.T) + "</b> lamp   <b>" + Binds.Name(Key.R) + "</b> new cave   <b>" + Binds.Name(Key.H) + "</b> leave   <b>" + Binds.Name(Key.V) + "</b> fly   <b>ESC</b> menu";
        }
        void Txt(Rect r, string s, GUIStyle st, Color c) { GUI.color = new Color(0, 0, 0, .75f * c.a); GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), s, st); GUI.color = c; GUI.Label(r, s, st); GUI.color = Color.white; }
        /// Cienki wyglad: jedna linijka na srodku i pare slow w lewym gornym rogu
        static void Line(float y, string s, float size, Color c) { float W = Screen.width * 900f / Screen.height; MineYourBusiness.Core.Sketch.Text(new Rect(0, y, W, 30), s, MineYourBusiness.Core.Sketch.Fit(s, size, W - 40), c, TextAnchor.MiddleCenter); }
        static void Few(float y, float wide, string s, float size) { MineYourBusiness.Core.Sketch.Block(new Rect(32, y, wide, 120), s, size, new Color(1, 1, 1, .72f), Color.white); }
        readonly GUIContent said = new GUIContent(); float saidW;
        float Wide(string s) { if (said.text != s) { said.text = s; saidW = mid.CalcSize(said).x; } return saidW; }
        void Box(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
    }
}
