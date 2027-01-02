using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using MineYourBusiness.Economy;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Core
{
    // Automated runs of the built game. Does nothing unless the game was started with -netsmoke:
    //     -netsmoke host|client [-port <n>] [-out <folder>]
    //         Two instances on one computer test each other: both stand in the lobby, both go to known points and
    //         watch the other one do the same, the client leaves and comes back, the host quits.
    //     -netsmoke host|client -film <folder> [-shots <folder>]
    //         The same two instances play a short show instead and save what they see, frame by frame:
    //         menu, hosting, joining, both walk around (real walking, through a simulated keyboard and mouse),
    //         the client leaves and joins again, the host quits and the client is back in the menu.
    //         FilmEncoder (editor) turns the frames into a film.
    //     -netsmoke host|client -menu [-whole] [-out <folder>] [-shots <folder>] [-film <folder>]
    //         (-whole: the host clicks PLAY instead of HOST GAME, so there is no waiting room, and watches the intro to its end)
    //         The two instances use the crew terminal the way players do, through a simulated keyboard and mouse:
    //         the host clicks through the rows and clicks OPEN THE SHAFT, the client walks the rows with the keys,
    //         types the address and presses E, both open the panel with Esc, the host clicks LEAVE TO MENU, the client
    //         is told that it was disconnected and then calls with no host running. With -film the frames are saved
    //         too, with a drawn pointer and the pressed keys, because a film shows neither by itself.
    //     -netsmoke photo -shots <folder> [-places <file>]
    //         One instance hosts alone and saves screenshots: the menu, then each place listed in the file
    //         (one per line: name|x|y|z|yaw|pitch). With -shop also the shop, its goods and the four
    //         clerks, with -cart the cart, empty and loaded.
    //     -netsmoke manual [-port <n>] [-out <folder>]
    //         Nothing is driven. The instance only takes the test port and listens on this computer alone, so no
    //         firewall question appears, and writes its state once a second (connection, players, the row and the
    //         address field of the menu). A person plays it, or a test with real operating system input.
    //         It runs until the window is closed.
    //     -netsmoke world -selftest <name> [-out <folder>]
    //         One instance hosts alone and lets the world run one of its own self-tests: places, screens, lift, ores or pits.
    //     -netsmoke host|client -day [-shift <seconds>] [-days 1]   and   -netsmoke probe -day
    //         Whole working days with the train: see NetSmokeDay.cs. With -bill the quota counts too: the host pays it
    //         after day 3, as a crew has to.
    //     -netsmoke host|client -day -film <folder> [-shots <folder>] [-shift <seconds>]
    //         One working day played for the camera, cut down to a short film: see NetSmokeDayFilm.cs.
    //     -netsmoke host|client -day -monster [-shift <seconds>]
    //         Two working days in a cave with a monster: see NetSmokeMonster.cs. With -film <folder> the two days
    //         are played for the camera instead.
    //     -netsmoke host|client -shop [-shift <seconds>]
    //         Shopping for two and one trip with the goods: see NetSmokeShop.cs. With -film <folder> the same places
    //         are played for the camera: see NetSmokeShopFilm.cs.
    //     -netsmoke host|client -day -ores [-shift <seconds>]
    //         Two working days in a cave with ore: see NetSmokeOres.cs. All other runs have no ore in their caves,
    //         because they use the free spots themselves.
    //     -netsmoke host|client -model [-look <0 to 3>] [-shift <seconds>]
    //         The wardrobe miner on both players, posed for pictures: see NetSmokeModel.cs. With -ores -film <folder>
    //         one working day is played for the camera: see NetSmokeModelFilm.cs.
    //     -netsmoke host|client -quota [-shift <seconds>]
    //         Two quotas with three trips each: see NetSmokeQuota.cs. In all other runs nobody asks for a payment.
    //         With -film <folder> one quota is paid for the camera: see NetSmokeQuotaFilm.cs.
    //     -netsmoke host|client -cart [-shift <seconds>]
    //         A cart is pushed, loaded, taken to the cave and left there: see NetSmokeCart.cs. With -ores -film <folder>
    //         a day with the cart is played for the camera: see NetSmokeCartFilm.cs.
    //     -netsmoke host|client -pack -nomonster -shift 130
    //         The ore backpack: taken in the mine, filled, ridden home, poured out, left by a death: see NetSmokePack.cs.
    //     -netsmoke host|client -bay
    //         The ore bay in the lobby: see NetSmokeBay.cs.
    //     -netsmoke host|client -leave
    //         The host quits while both stand in the cave: see NetSmokeLeave.cs.
    //     -netsmoke host|client -day -spiders [-shift <seconds>]
    //         Two working days in a cave with a spider colony: see NetSmokeSpiders.cs. The runs above meet the monster.
    //     -netsmoke host|client -day -allmonsters -shift 240 [-cave <0 to 2>]
    //         Everything that lives in the cave comes in one shift: see NetSmokeAllMonsters.cs.
    //     -netsmoke host|client -day -gnomes [-cave <0 to 2>] [-shift <seconds>]
    //     -netsmoke host|client -day -petrified -shift 600
    //         A trip to Fungal Hollow with the ring of mushroom gnomes: see NetSmokeGnomes.cs.
    //     -netsmoke frames -seed <n> [-cave <0 to 2>] [-encounter vesper|spiders] [-nomonster]
    //         One window rides alone into the cave of that seed and measures its frames: see NetSmokeFrames.cs.
    //         With -film <folder> the looks around are recorded instead, so the numbers mean nothing.
    //     -runtimeprefab   with any of the runs above
    //         Takes Core's own network prefab off the list this build was made with and lets ConnectionManager
    //         register it again, the way it does on a machine whose list was made before that prefab existed.
    //     -netsmoke host|client -lift [-port <n>] [-out <folder>] [-film <folder>] [-shots <folder>]
    //         Pickaxes from the lobby, loose things of the world, the left hand and the lamp (NetSmokeLift.cs).
    //     -netsmoke host|client -quarters [-seat <1 to 3>] [-port <n>] [-out <folder>]
    //         Four windows, every client with its own seat: who comes back sees the same crew quarters open as the
    //         others (NetSmokeQuarters.cs).
    //     -netsmoke host|client -home [-seat <1 or 2>] [-shift <seconds>] [-port <n>] [-out <folder>]
    //         Three windows: who died on a trip wakes up in the quarters when somebody came home (NetSmokeHome.cs).
    //     -netsmoke host|client -shaft -nomonster [-port <n>] [-out <folder>]
    //         Nobody is stuck on the wrong side of the lift, and a ride down on a heap does not kill (NetSmokeShaft.cs).
    //     -netsmoke host|client -lever -nomonster [-port <n>] [-out <folder>]
    //         The lever in the train takes the whole living crew home early and nobody is left behind (NetSmokeLever.cs).
    //         Leave -shift out: the test needs a long shift.
    //     -netsmoke host|client -rig [-port <n>] [-out <folder>] [-shots <folder>]
    //         Ropes, a descent, the ore cart, a railing and water in an arena of their own (NetSmokeRig.cs). Works
    //         with -batchmode too, so no window opens. Not with -nographics: the lobby needs a graphics card.
    //     -netsmoke host|client -casino [-port <n>] [-out <folder>] [-shots <folder>]
    //         Drinks at the bar and bets at the roulette table (NetSmokeCasino.cs). Works with -batchmode too.
    //     -netsmoke host|client -upgrades [-port <n>] [-out <folder>] [-shots <folder>]
    //         Buys upgrades in the workshop and measures what they do (NetSmokeUpgrades.cs). Works with -batchmode too.
    //     -netsmoke host|client -voyage [-cave <0 to 2>]
    //         Two trips ordered at the terminal, drowning, a fall under the map: see NetSmokeVoyage.cs. -cave also
    //         sends the runs -day, -ores, -monster and -spiders to that cave.
    //     -netsmoke host|client -walls [-cave <0 to 2>] [-seed <n>] [-alone]
    //         Thousands of blows into bare cave walls (NetSmokeWalls.cs).
    //     -netsmoke host|client -online [-out <folder>]
    //         The only run that uses the internet: a game through a join code, and voice (NetSmokeOnline.cs). The real
    //         microphone stays closed, the client plays a sound file instead. Works with -batchmode.
    //     -netsmoke host -saves -nomonster -shift 60 [-out <folder>] [-shots <folder>]
    //         One window: the saved game and the list under PLAY (NetSmokeSaves.cs).
    //     -netsmoke host|client -crew <2 to 4> -nomonster -shift 60 [-seat <1 to 3>] [-out <folder>] [-shots <folder>]
    //         Up to four windows: friends join a saved game, one of them pays for the train, and the host saves between the
    //         payment and the departure (NetSmokeCrew.cs).
    //     -netsmoke host -tutorial -lessons -nomonster -shift 310 [-out <folder>] [-shots <folder>]
    //         One window: steps 9 to 16 of the tutorial, over three days (NetSmokeLessons.cs).
    //     -netsmoke host -skins -shots <folder> [-out <folder>]
    //         One window: the kitchen of the intro in seven outfits, ten frames in a row each (NetSmokeSkins.cs).
    //     -clean [-unfilmed]   with any run that has -film
    //         Clean pictures for a trailer: see NetSmokeClean.cs.
    //     -fps <n>   with any of the runs above
    //         Never draws faster than that. A window that nobody sees is not slowed down by the monitor.
    // Each run writes <folder>/<role>.txt. The last line is "END errors <n>".
    public sealed partial class NetSmoke : MonoBehaviour
    {
        // Frames per second of the saved film frames. FilmEncoder reads it too.
        public const int FilmFps = 20;

        private const string Address = "127.0.0.1";
        // Metres. How closely a player seen over the network must match the point it was sent to.
        private const float Near = .3f;
        // Steps away from the own lobby place in the test. The host steps to one side and the client to the other.
        private static readonly Vector3[] Moves = { new Vector3(0f, 0f, .9f), new Vector3(-.9f, 0f, .9f) };
        // Walks of the show, as steps away from lobby place 0. The host waits a few steps away from the place where
        // the second player appears, goes round it, then the client goes round, then both walk off side by side.
        private static readonly Vector2 HostWait = new Vector2(-3.6f, .8f);
        private static readonly Vector2[] HostRound = { new Vector2(-2.2f, -1.4f), new Vector2(.4f, -2f), new Vector2(2.4f, .2f), new Vector2(.6f, 4.4f) };
        private static readonly Vector2[] ClientRound = { new Vector2(2.2f, -.6f), new Vector2(.2f, -2.8f), new Vector2(-2.6f, -2.2f), new Vector2(-2.6f, 2f) };
        private static readonly Vector2 HostEnd = new Vector2(-5f, 2.6f), ClientEnd = new Vector2(-5f, -.6f);
        // The lines shown on top of the film, the same on both sides.
        private const string Starts = "Host starts a game", Joins = "Second player joins", Walks = "Both walk around the lobby",
            Leaves = "Client leaves, host keeps playing", Returns = "Client joins again", Quits = "Host quits, client returns to the menu";
        // Shown in the panel of the host instead of the real address of this computer, in tests, films and screenshots.
        private const string SampleAddress = "192.168.0.10";
        private const float TurnSpeed = 150f;        // degrees per second the simulated mouse turns the player
        private const float DegreesPerPixel = .115f; // only sets how fast the turn is; the turn itself is measured
        private static readonly CultureInfo Plain = CultureInfo.InvariantCulture;
        private static readonly DateTime Epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private string mode = "host";
        private bool failed, walking, recording, menuShow, runtimePrefab;
        private ushort port = 7791;
        private string folder, path, film, shots, places, selfTest, caption = "";
        private int errors;
        private float began;
        private ConnectionManager connection;
        private CaveTest.NetMenu menu;
        private bool wholeIntro;
        private Keyboard keys;
        private Mouse mouse;
        private Vector2 pointer = new Vector2(3f, 3f);
        private TermCanvas strip, arrow;
        private string stripText, lastKey = "";
        private float keyAt = -9f, clickAt = -9f;
        // A step that must fail writes a known error into the log. While this is set, that error is not counted.
        private string expected;
        private int expectedSeen;

        private bool Host => mode != "client";
        private static int Players => PlayerRegistry.All.Count;
        private static Transform Self => GameServices.LocalBody?.Root;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            string[] args = Environment.GetCommandLineArgs();
            string role = Arg(args, "-netsmoke");
            if (role == null) return;
            var smoke = new GameObject("NetSmoke").AddComponent<NetSmoke>();
            DontDestroyOnLoad(smoke.gameObject);
            smoke.mode = role;
            if (ushort.TryParse(Arg(args, "-port"), out ushort wanted)) smoke.port = wanted;
            smoke.film = Arg(args, "-film");
            smoke.CleanOptions(args);
            smoke.TrailerOptions(args);
            smoke.menuShow = Array.IndexOf(args, "-menu") >= 0;
            smoke.wholeIntro = Array.IndexOf(args, "-whole") >= 0;
            smoke.updateRun = Array.IndexOf(args, "-update") >= 0;
            smoke.reportRun = Array.IndexOf(args, "-report") >= 0 || Array.IndexOf(args, "-reportdead") >= 0;
            smoke.dayRun = Array.IndexOf(args, "-day") >= 0;
            smoke.shopRun = Array.IndexOf(args, "-shop") >= 0;
            smoke.runtimePrefab = Array.IndexOf(args, "-runtimeprefab") >= 0;
            smoke.monsterRun = Array.IndexOf(args, "-monster") >= 0;
            smoke.modelRun = Array.IndexOf(args, "-model") >= 0;
            smoke.oreRun = Array.IndexOf(args, "-ores") >= 0;
            if (smoke.oreRun) CaveOres.CrystalAlways = true;
            smoke.crystalRun = Array.IndexOf(args, "-crystal") >= 0;
            smoke.handsRun = Array.IndexOf(args, "-hands") >= 0;
            smoke.liftRun = Array.IndexOf(args, "-lift") >= 0;
            smoke.shaftRun = Array.IndexOf(args, "-shaft") >= 0;
            smoke.leverRun = Array.IndexOf(args, "-lever") >= 0;
            smoke.quartersRun = Array.IndexOf(args, "-quarters") >= 0;
            smoke.homeRun = Array.IndexOf(args, "-home") >= 0;
            smoke.sleepRun = Array.IndexOf(args, "-sleep") >= 0;
            smoke.savesRun = Array.IndexOf(args, "-saves") >= 0;
            smoke.crewRun = int.TryParse(Arg(args, "-crew"), out int crew);
            if (smoke.crewRun) smoke.crewSize = Mathf.Clamp(crew, 2, ConnectionManager.MaxPlayers);
            smoke.lessonsRun = Array.IndexOf(args, "-lessons") >= 0;
            smoke.skinsRun = Array.IndexOf(args, "-skins") >= 0;
            smoke.realLoss = Array.IndexOf(args, "-cutscene") >= 0;
            smoke.winRun = Array.IndexOf(args, "-win") >= 0;
            smoke.lossRun = smoke.winRun || Array.IndexOf(args, "-loss") >= 0;
            // Every other run is about something else: there an order after a trip brings a short night first.
            DayManager.SleepOnOrder = !smoke.sleepRun && !smoke.savesRun && !smoke.crewRun && !smoke.lessonsRun && role != "manual";
            DayManager.AllCavesOpen = DayManager.SleepOnOrder;
            if (int.TryParse(Arg(args, "-seat"), out int seat)) smoke.seat = seat;
            smoke.wallsRun = Array.IndexOf(args, "-walls") >= 0;
            smoke.casinoRun = Array.IndexOf(args, "-casino") >= 0;
            smoke.facesRun = Array.IndexOf(args, "-faces") >= 0;
            smoke.upgradesRun = Array.IndexOf(args, "-upgrades") >= 0;
            smoke.rigRun = Array.IndexOf(args, "-rig") >= 0;
            smoke.contactRun = Array.IndexOf(args, "-contact") >= 0;
            // Every other run is about something else and digs from the first second, so there each player gets a
            // pickaxe of its own in slot 1. In the game itself, and in this run, they lie in the lobby.
            MineYourBusiness.Player.PlayerCarry.BuiltInPickaxe = !smoke.liftRun && !smoke.savesRun && !smoke.crewRun && !smoke.shopRun && !smoke.casinoRun && !smoke.upgradesRun && role != "manual";
            smoke.onlineRun = Array.IndexOf(args, "-online") >= 0;
            smoke.quotaRun = Array.IndexOf(args, "-quota") >= 0;
            smoke.spiderRun = Array.IndexOf(args, "-spiders") >= 0;
            if (smoke.spiderRun)
            {
                CaveMonster.Wanted = CaveMonster.Encounter.Spiders;
                Player.PlayerLook.Unattended = Application.isBatchMode;
            }
            if (!smoke.trailerRun && !smoke.oreRun && !smoke.crystalRun && !smoke.wallsRun && !smoke.spiderRun && !smoke.teamRun && !smoke.adminRun && role != "frames" && role != "manual") CaveOres.Off = true;
            smoke.gnomeRun = Array.IndexOf(args, "-gnomes") >= 0;
            if (smoke.gnomeRun) CaveMonster.Wanted = CaveMonster.Encounter.Briars;
            smoke.allMonstersRun = Array.IndexOf(args, "-allmonsters") >= 0;
            if (smoke.allMonstersRun) CaveMonster.Wanted = CaveMonster.Encounter.Random;
            smoke.petrifiedRun = Array.IndexOf(args, "-petrified") >= 0;
            if (smoke.petrifiedRun)
            {
                CaveMonster.Wanted = CaveMonster.Encounter.Petrified;
                CaveMonster.WantedSecond = CaveMonster.Encounter.Spiders;
            }
            smoke.billRun = Array.IndexOf(args, "-bill") >= 0;
            smoke.cartRun = Array.IndexOf(args, "-cart") >= 0;
            smoke.trolleyRun = Array.IndexOf(args, "-trolley") >= 0;
            smoke.packRun = Array.IndexOf(args, "-pack") >= 0;
            smoke.bayRun = Array.IndexOf(args, "-bay") >= 0;
            smoke.teamRun = Array.IndexOf(args, "-team") >= 0;
            smoke.adminRun = Array.IndexOf(args, "-admin") >= 0;
            smoke.leaveRun = Array.IndexOf(args, "-leave") >= 0;
            smoke.voyageRun = Array.IndexOf(args, "-voyage") >= 0;
            if (!smoke.quotaRun && !smoke.billRun && !smoke.cartRun && !smoke.packRun && !smoke.trolleyRun && !smoke.sleepRun && !smoke.savesRun && !smoke.crewRun && !smoke.lessonsRun && !smoke.teamRun && !smoke.adminRun && role != "manual") QuotaManager.Off = true;
            // The sums in these runs were made for ore at five times the price: a few pieces pay a whole quota.
            if (smoke.quotaRun || smoke.billRun)
                for (int i = 0; i < OreCatalog.Main.types.Length; i++) OreCatalog.Main.types[i].pricePerKg *= 5f;
            if (int.TryParse(Arg(args, "-days"), out int days)) smoke.days = days;
            smoke.shots = Arg(args, "-shots");
            if (int.TryParse(Arg(args, "-fps"), out int fps) && fps > 0)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = fps;
                // The game's own settings (VSync) would undo it as soon as the lobby is built.
                CaveTest.Gfx.Forced = fps;
            }
            smoke.places = Arg(args, "-places");
            smoke.selfTest = Arg(args, "-selftest");
            smoke.folder = Arg(args, "-out") ?? smoke.film ?? smoke.shots ?? Path.Combine(Application.persistentDataPath, "NetSmoke");
        }

        private static string Arg(string[] args, string name)
        {
            int at = Array.IndexOf(args, name);
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        }

        private IEnumerator Start()
        {
            CaveTest.Cutscenes.Trial = new System.Collections.Generic.HashSet<string>(); // a player who has seen no cutscene yet
            // No test plays out loud, only a run that records the sound (-soundrec) looks after that by itself.
            CaveTest.Options.Silent = Array.IndexOf(Environment.GetCommandLineArgs(), "-soundrec") < 0;
            CaveTest.Options.Hear();
            Application.logMessageReceived += OnLog;
            Directory.CreateDirectory(folder);
            path = Path.Combine(folder, mode + (seat > 0 ? seat.ToString() : "") + ".txt");
            File.WriteAllText(path, "START " + mode + " port " + port + " Unity " + Application.unityVersion + " game " + Application.version + "\n");
            began = Time.realtimeSinceStartup;
            yield return Until(() => (connection = GameServices.Connection as ConnectionManager) != null, 20f,
                "the connection manager exists");
            if (!failed)
            {
                connection.Port = port;
                connection.ListenAddress = Address;
                // Nothing leaves this computer in a test: no online service, no voice.
                connection.DirectOnly = !onlineRun;
                StartCoroutine(Ticker());
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-arrival") >= 0) StartCoroutine(ArrivalFrames());
                if (runtimePrefab) yield return RuntimePrefab();
                if (trailerRun) yield return TrailerRun();
                else if (mode == "manual")
                {
                    menu = FindFirstObjectByType<CaveTest.NetMenu>();
                    Application.quitting += () => Write("END errors " + errors);
                    yield return new WaitUntil(() => false);
                }
                else if (reportRun) yield return ReportPage();
                else if (updateRun) yield return Host ? UpdateBefore() : UpdateAfter();
                else if (onlineRun) yield return Host ? OnlineHost() : OnlineClient();
                else if (mode == "photo") yield return PhotoScript();
                else if (mode == "probe") yield return ProbeScript();
                else if (mode == "frames")
                {
                    yield return FramesScript();
                    recording = false;
                }
                else if (mode == "world") yield return WorldScript();
                else if (modelRun && film == null) yield return Host ? ModelHost() : ModelClient();
                else if (modelRun)
                {
                    Devices();
                    StartFilm();
                    yield return Host ? ModelFilmHost() : ModelFilmClient();
                    recording = false;
                }
                else if (quotaRun)
                {
                    if (film != null)
                    {
                        Devices();
                        StartFilm();
                    }
                    if (film != null) yield return Host ? QuotaFilmHost() : QuotaFilmClient();
                    else yield return Host ? QuotaHost() : QuotaClient();
                    recording = false;
                }
                else if (voyageRun) yield return Host ? VoyageHost() : VoyageClient();
                else if (bayRun) yield return Host ? BayHost() : BayClient();
                else if (teamRun) yield return Host ? TeamHost() : TeamClient();
                else if (adminRun) yield return Host ? AdminHost() : AdminClient();
                else if (leaveRun) yield return Host ? LeaveHost() : LeaveClient();
                else if (cartRun && film == null) yield return Host ? CartHost() : CartClient();
                else if (cartRun)
                {
                    Devices();
                    StartFilm();
                    yield return Host ? CartFilmHost() : CartFilmClient();
                    recording = false;
                }
                else if (trolleyRun) yield return Host ? TrolleyHost() : TrolleyClient();
                else if (packRun) yield return Host ? PackHost() : PackClient();
                else if (quartersRun) yield return Host ? QuartersHost() : QuartersClient();
                else if (homeRun) yield return Host ? HomeHost() : HomeClient();
                else if (lossRun) yield return LossRun();
                else if (savesRun) yield return SavesHost();
                else if (crewRun) yield return Host ? CrewHost() : CrewClient();
                else if (skinsRun) yield return SkinsHost();
                else if (lessonsRun) yield return LessonsHost();
                else if (sleepRun) yield return Host ? SleepHost() : SleepClient();
                else if (shaftRun) yield return Host ? ShaftHost() : ShaftClient();
                else if (leverRun) yield return Host ? LeverHost() : LeverClient();
                else if (wallsRun) yield return Host ? WallsHost() : WallsClient();
                else if (casinoRun)
                {
                    if (film != null) StartFilm();
                    yield return Host ? CasinoHost() : CasinoClient();
                    recording = false;
                }
                else if (facesRun) yield return Host ? FacesHost() : FacesClient();
                else if (upgradesRun) yield return Host ? UpgradesHost() : UpgradesClient();
                else if (rigRun) yield return Host ? RigHost() : RigClient();
                else if (contactRun) yield return Host ? ContactHost() : ContactClient();
                else if (liftRun)
                {
                    yield return Host ? LiftHost() : LiftClient();
                    recording = false;
                }
                else if (handsRun)
                {
                    yield return Host ? HandsHost() : HandsClient();
                    recording = false;
                }
                else if (shopRun && film == null) yield return Host ? ShopHost() : ShopClient();
                else if (shopRun)
                {
                    Devices();
                    StartFilm();
                    yield return Host ? ShopFilmHost() : ShopFilmClient();
                    recording = false;
                }
                else if (spiderRun)
                {
                    Devices();
                    if (film != null) StartFilm();
                    yield return Host ? SpiderHost() : SpiderClient();
                    recording = false;
                }
                else if (gnomeRun)
                {
                    Devices();
                    if (film != null) StartFilm();
                    yield return Host ? GnomeHost() : GnomeClient();
                    recording = false;
                }
                else if (allMonstersRun) yield return Host ? AllMonstersHost() : AllMonstersClient();
                else if (petrifiedRun)
                {
                    Devices();
                    if (film != null) StartFilm();
                    yield return Host ? PetrifiedHost() : PetrifiedClient();
                    recording = false;
                }
                else if (dayRun && crystalRun)
                {
                    if (film != null) StartFilm();
                    yield return Host ? CrystalHost() : CrystalClient();
                    recording = false;
                }
                else if (dayRun && oreRun) yield return Host ? OreHost() : OreClient();
                else if (dayRun && monsterRun && film == null) yield return Host ? MonsterHost() : MonsterClient();
                else if (dayRun && film != null)
                {
                    Devices();
                    StartFilm();
                    if (monsterRun) yield return Host ? MonsterFilmHost() : MonsterFilmClient();
                    else yield return Host ? FilmHost() : FilmClient();
                    recording = false;
                }
                else if (dayRun) yield return Host ? DayHost() : DayClient();
                else if (menuShow)
                {
                    Devices();
                    if (film != null) StartFilm();
                    yield return Host ? MenuHost() : MenuClient();
                    recording = false;
                }
                else if (film != null)
                {
                    Devices();
                    StartFilm();
                    yield return Host ? HostShow() : ClientShow();
                    recording = false;
                }
                else yield return Host ? HostScript() : ClientScript();
            }
            yield return Wait(clean ? 3f : .5f);
            Write("END errors " + errors);
            yield return null;
            Application.Quit(errors == 0 ? 0 : 1);
        }

        // The list of network prefabs is an asset that Unity fills in by itself, and a machine may hold an older one.
        // This takes the day manager off the list in memory and asks ConnectionManager to register it, as it does
        // at start when it does not find it there. Both instances of a run have to do the same.
        private IEnumerator RuntimePrefab()
        {
            // ConnectionManager has had its Start by then.
            yield return null;
            var prefabs = Unity.Netcode.NetworkManager.Singleton.NetworkConfig.Prefabs;
            GameObject core = null;
            foreach (var list in prefabs.NetworkPrefabsLists)
                foreach (var entry in list.PrefabList)
                    if (entry.Prefab && entry.Prefab.GetComponent<DayManager>()) core = entry.Prefab;
            if (!core)
            {
                Step("prefabs: the list of this build does not hold the day manager, it is registered at run time already");
                yield break;
            }
            // Off the manager's own list first, which also forgets the prefab's id. Then off the asset in memory, or
            // the next start would take it from there again.
            prefabs.Remove(core);
            foreach (var list in prefabs.NetworkPrefabsLists)
                foreach (var entry in list.PrefabList.ToArray())
                    if (entry.Prefab == core) list.Remove(entry);
            Check(!prefabs.Contains(core), "prefabs: the day manager is off the list of network prefabs");
            var register = typeof(ConnectionManager).GetMethod("Register", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Check(register != null, "prefabs: ConnectionManager can register a prefab");
            if (register == null) yield break;
            register.Invoke(connection, new object[] { core.GetComponent<Unity.Netcode.NetworkObject>() });
            Check(prefabs.Contains(core), "prefabs: ConnectionManager registered the day manager at run time");
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            strip?.Free();
            arrow?.Free();
        }

        // ---------- the test: two instances check each other ----------

        // As many crew quarters are open as there are players, on every machine.
        private static CaveTest.Quarters Rooms => FindFirstObjectByType<CaveTest.Quarters>();

        private IEnumerator QuartersOpen(int count) =>
            Until(() => Rooms && Rooms.Open == count, 5f, "crew quarters open: " + count);

        private IEnumerator HostScript()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Until(() => Players == 2, 90f, "the host sees 2 players");
            if (failed) yield break;
            yield return QuartersOpen(2);
            yield return Duel(0, 1);
            if (failed) yield break;

            // The host waits in the second quarter: it must not close around somebody.
            GameServices.LocalBody.Teleport(new Vector3(25.5f, 4.4f, -4f), 90f);
            yield return Until(() => Players == 1, 60f, "the client left and the host sees 1 player");
            if (failed) yield break;
            yield return Wait(1.5f);
            Check(Rooms && Rooms.Open == 2, "the quarter the host stands in stays open");
            yield return Snap("host_3_quarter");
            GameServices.LocalBody.Teleport(Place(0), -90f);
            yield return QuartersOpen(1);
            int before = errors;
            yield return Wait(3f);
            Check(Players == 1 && InLobby() && errors == before, "the host keeps running alone, players " + Players);

            yield return Until(() => Players == 2, 60f, "the client is back and the host sees 2 players");
            if (failed) yield break;
            yield return QuartersOpen(2);
            yield return Wait(2f);
            Check(Flat(OtherPosition(), Place(1)) < Near, "the returning client stands on lobby place 1, seen at " + Text(OtherPosition()));
            yield return Shoot("host_2_rejoined");
            // The client finishes its own checks before the host goes away.
            yield return Wait(5f);
            Step("the host quits now");
        }

        private IEnumerator ClientScript()
        {
            yield return Join("first join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2, 30f, "the client stands in the lobby and sees 2 players");
            if (failed) yield break;
            yield return QuartersOpen(2);
            yield return Duel(1, 0);
            if (failed) yield break;
            // The host takes its own screenshot of this player first and walks up to the crew quarters.
            yield return Wait(3f);

            Step("the client leaves");
            connection.Leave();
            yield return Until(InMenu, 15f, "the client is back in the menu after leaving");
            Check(Players == 0, "no players are registered in the menu, players " + Players);
            Check(string.IsNullOrEmpty(connection.Message), "leaving on purpose shows no error, message \"" + connection.Message + "\"");
            // Long enough for the host to check that it goes on alone.
            yield return Wait(10f);

            yield return Join("second join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2, 30f, "the client is in the lobby again and sees 2 players");
            if (failed) yield break;
            yield return Wait(1.5f);
            Check(Self && Flat(Self.position, Place(1)) < Near, "the client got lobby place 1 again");
            yield return Shoot("client_2_rejoined");

            yield return Until(InMenu, 60f, "the host quit and the client is back in the menu");
            Check(connection.Message == ConnectionManager.Lost, "the menu says the connection was lost, message \"" + connection.Message + "\"");
            Check(Players == 0, "no players are registered after the host quit, players " + Players);
            // A late exception from the lost connection would still be counted.
            yield return Wait(1.5f);
        }

        private IEnumerator Join(string label)
        {
            for (int attempt = 1; attempt <= 6 && !failed; attempt++)
            {
                yield return Until(() => connection.State == ConnectionManager.Phase.Menu && !connection.Busy, 15f,
                    label + ": the menu is ready, attempt " + attempt);
                if (failed) yield break;
                var joining = connection.JoinAsync(Address);
                yield return new WaitUntil(() => joining.IsCompleted);
                if (joining.Result)
                {
                    Step("ok: " + label + " connected");
                    yield break;
                }
                Step(label + ": attempt " + attempt + " did not connect, message \"" + connection.Message + "\"");
                yield return Wait(2f);
            }
            if (!failed) Fail(label + " did not connect");
            failed = true;
        }

        // Both sides run this at the same time: go to two known points and watch the other one reach its points.
        // Nobody leaves a point before it has seen the other side arrive and has waited a moment, so the two
        // instances stay in step without a shared clock.
        private IEnumerator Duel(int mine, int theirs)
        {
            for (int i = 0; i < Moves.Length; i++)
            {
                yield return Wait(1.5f);
                var target = Place(mine) + Offset(mine, i);
                GameServices.LocalBody?.Teleport(target, -90f);
                Step("moved to point " + (i + 1) + " " + Text(target));
                var expected = Place(theirs) + Offset(theirs, i);
                yield return Until(() => Flat(OtherPosition(), expected) < Near, 30f,
                    "the other player is seen at its point " + (i + 1) + " " + Text(expected));
                if (failed) yield break;
            }
            yield return Wait(1f);
            var last = Place(mine) + Offset(mine, Moves.Length - 1);
            Check(Self && Flat(Self.position, last) < Near, "this player stands on its own last point " + Text(last));
            yield return Shoot(mode + "_1_other");
        }

        // Turns to the other player and saves what the camera sees.
        private IEnumerator Shoot(string name)
        {
            var body = GameServices.LocalBody;
            var other = Other();
            if (body == null || other == null || !body.Eyes)
            {
                Fail("nobody to look at for screenshot " + name);
                yield break;
            }
            Vector3 d = other.Body.position + Vector3.up - body.Eyes.transform.position;
            body.LookAt(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg);
            yield return Wait(.6f);
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return Wait(.6f);
            Step("screenshot " + name + ", the other player is " + d.magnitude.ToString("0.0", Plain) + " m away at " + Text(other.Body.position));
        }

        // ---------- the show: the same two instances, walking for real, saved frame by frame ----------

        // A keyboard and a mouse that only this script moves. The real ones are switched off for the run, so a hand
        // on the desk, or the pointer resting over the window, cannot disturb it.
        private void Devices()
        {
            // The window of one of the two instances is always in the background. Input must still reach it.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            foreach (var device in InputSystem.devices.ToArray())
                if (device is Keyboard || device is Mouse) InputSystem.DisableDevice(device);
            keys = InputSystem.AddDevice<Keyboard>("NetSmoke keyboard");
            mouse = InputSystem.AddDevice<Mouse>("NetSmoke mouse");
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer });
        }

        private void StartFilm()
        {
            if (unfilmed) return;
            recording = true;
            StartCoroutine(clean ? RecordClean() : Record());
        }

        private IEnumerator HostShow()
        {
            caption = Starts;
            yield return Wait(2.5f);
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Wait(1.2f);
            // Steps aside and looks at the place where the second player will appear.
            yield return WalkTo(At(HostWait));
            yield return Face(Place(1));
            yield return Until(() => Players == 2, 90f, "the host sees 2 players");
            if (failed) yield break;

            caption = Joins;
            yield return Watch(() => false, 3f);
            caption = Walks;
            foreach (var step in HostRound)
            {
                yield return WalkTo(At(step));
                yield return Watch(() => false, .4f);
            }
            // Now the client walks its round and the host turns after it.
            var clientDone = At(ClientRound[ClientRound.Length - 1]);
            yield return Watch(() => Flat(OtherPosition(), clientDone) < 1f, 40f);
            Check(Flat(OtherPosition(), clientDone) < 1f, "the host saw the client finish its round, client at " + Text(OtherPosition()));
            yield return Watch(() => false, .8f);
            yield return Snap("02_host_sees_client");
            yield return WalkTo(At(HostEnd));
            yield return Watch(() => Players < 2, 40f);
            Check(Players == 1, "the client left and the host sees 1 player");

            caption = Leaves;
            yield return Wait(.8f);
            yield return WalkTo(At(HostWait));
            yield return Face(Place(1));
            Check(InLobby() && Players == 1, "the host keeps playing alone, players " + Players);
            yield return Until(() => Players == 2, 60f, "the client is back and the host sees 2 players");
            if (failed) yield break;

            caption = Returns;
            yield return Watch(() => false, 3.5f);
            Check(Flat(OtherPosition(), Place(1)) < Near, "the returning client stands on lobby place 1, seen at " + Text(OtherPosition()));
            caption = Quits;
            yield return Wait(1.2f);
            connection.Leave();
            yield return Until(InMenu, 15f, "the host is back in the menu");
            yield return Wait(4f);
        }

        private IEnumerator ClientShow()
        {
            caption = Starts;
            // The menu stays on screen while the host starts its game and walks to its waiting place.
            yield return Wait(8.5f);
            caption = Joins;
            yield return Join("first join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2, 30f, "the client stands in the lobby and sees 2 players");
            if (failed) yield break;
            yield return Watch(() => false, 3f);

            caption = Walks;
            // The host walks first and the client turns after it.
            var hostDone = At(HostRound[HostRound.Length - 1]);
            yield return Watch(() => Flat(OtherPosition(), hostDone) < 1f, 40f);
            Check(Flat(OtherPosition(), hostDone) < 1f, "the client saw the host finish its round, host at " + Text(OtherPosition()));
            yield return Watch(() => false, .6f);
            foreach (var step in ClientRound)
            {
                yield return WalkTo(At(step));
                yield return Watch(() => false, .4f);
            }
            yield return Watch(() => false, .8f);
            yield return Snap("03_client_sees_host");
            yield return WalkTo(At(ClientEnd));
            var hostEnd = At(HostEnd);
            yield return Watch(() => Flat(OtherPosition(), hostEnd) < 1.2f, 20f);
            yield return Watch(() => false, 2.5f);

            caption = Leaves;
            yield return Wait(1f);
            connection.Leave();
            yield return Until(InMenu, 15f, "the client is back in the menu after leaving");
            Check(string.IsNullOrEmpty(connection.Message), "leaving on purpose shows no error, message \"" + connection.Message + "\"");
            // The menu stays on screen while the host walks on alone.
            yield return Wait(5.5f);

            caption = Returns;
            yield return Join("second join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2, 30f, "the client is in the lobby again and sees 2 players");
            if (failed) yield break;
            // Looks at the host until the host quits.
            yield return Watch(InMenu, 40f);
            caption = Quits;
            Check(InMenu(), "the host quit and the client is back in the menu");
            Check(connection.Message == ConnectionManager.Lost, "the menu says the connection was lost, message \"" + connection.Message + "\"");
            yield return Wait(4.5f);
        }

        // Walks to a point the way a player does: the mouse turns, W walks. Antek's movement code does the rest.
        private IEnumerator WalkTo(Vector3 point)
        {
            yield return Grab();
            float end = Time.realtimeSinceStartup + 10f;
            while (Self && Flat(Self.position, point) > .35f && Time.realtimeSinceStartup < end)
            {
                Vector3 d = point - Self.position;
                float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                Turn(yaw);
                Walk(Mathf.Abs(Mathf.DeltaAngle(Self.eulerAngles.y, yaw)) < 25f);
                yield return null;
            }
            Walk(false);
            Check(Self && Flat(Self.position, point) <= .7f, "walked to " + Text(point) + ", now at " + (Self ? Text(Self.position) : "nowhere"));
        }

        // Turns on the spot until the player looks towards a point.
        private IEnumerator Face(Vector3 point)
        {
            yield return Grab();
            float end = Time.realtimeSinceStartup + 4f;
            while (Self && Time.realtimeSinceStartup < end)
            {
                Vector3 d = point - Self.position;
                float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(Self.eulerAngles.y, yaw)) < 1.5f) break;
                Turn(yaw);
                yield return null;
            }
        }

        // Stands and keeps turning towards the other player.
        private IEnumerator Watch(Func<bool> until, float seconds)
        {
            yield return Grab();
            float end = Time.realtimeSinceStartup + seconds;
            while (!until() && Time.realtimeSinceStartup < end)
            {
                var other = Other();
                if (other != null && Self)
                {
                    Vector3 d = other.Body.position - Self.position;
                    if (d.sqrMagnitude > .04f) Turn(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
                }
                yield return null;
            }
        }

        // One frame of turning, through the simulated mouse.
        private void Turn(float yaw)
        {
            float step = Mathf.MoveTowardsAngle(0f, Mathf.DeltaAngle(Self.eulerAngles.y, yaw), TurnSpeed * Time.deltaTime);
            InputSystem.QueueDeltaStateEvent(mouse.delta, new Vector2(step / DegreesPerPixel, 0f));
        }

        private void Walk(bool on)
        {
            if (on == walking) return;
            walking = on;
            InputSystem.QueueStateEvent(keys, on ? new KeyboardState(Key.W) : new KeyboardState());
        }

        // A player clicks into the window before the game takes the mouse. Needed again whenever the window lost focus.
        private IEnumerator Grab()
        {
            if (Player.PlayerLook.Unattended || Cursor.lockState == CursorLockMode.Locked) yield break;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer }.WithButton(MouseButton.Left));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer });
            yield return null;
        }

        // Saves the picture of this window many times a second. The frame number comes from the clock of the
        // computer, so the frames of the two instances can be put side by side later.
        private IEnumerator Record()
        {
            string frames = Path.Combine(film, mode);
            Directory.CreateDirectory(frames);
            var endOfFrame = new WaitForEndOfFrame();
            long last = -1;
            while (recording)
            {
                yield return endOfFrame;
                long index = (long)((DateTime.UtcNow - Epoch).TotalSeconds * filmRate);
                if (index == last) continue;
                last = index;
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(frames, "f_" + index + ".jpg"), shot.EncodeToJPG(88));
                Destroy(shot);
            }
        }

        // The role and one line about the current step, so the film explains itself. Drawn in the terminal font, at
        // the bottom of the window: the caption in the middle, the role on the right. Film windows are a little
        // taller than 16:9, so the caption stands below a menu page and not on it.
        // A film shows neither the pointer nor the keyboard, so both are drawn too.
        private void OnGUI()
        {
            if (film == null || clean) return;
            // Set for every event, not only when drawing: the order of the scripts is decided before the repaint.
            GUI.depth = -200;
            if (Event.current.type != EventType.Repaint) return;
            strip ??= new TermCanvas("NetSmoke caption", 640, 16);
            var theme = TermTheme.Ice;
            string role = Host ? "HOST" : "CLIENT";
            string key = Time.unscaledTime - keyAt < .7f ? lastKey : "";
            string text = role + "|" + caption + "|" + key;
            if (text != stripText)
            {
                stripText = text;
                strip.Clear(new Color32(0, 0, 0, 0));
                int tag = TermCanvas.Wide(role) + 12;
                strip.Box(strip.W - tag, 1, tag, 15, theme.Warn);
                strip.Text(strip.W - tag + 6, 5, role, theme.Back);
                if (caption.Length > 0)
                {
                    int wide = TermCanvas.Wide(caption) + 16;
                    strip.Box((strip.W - wide) / 2, 1, wide, 15, theme.Back);
                    strip.Frame((strip.W - wide) / 2, 1, wide, 15, theme.Dark);
                    strip.Center(strip.W / 2, 5, caption, theme.Pale);
                }
                if (key.Length > 0)
                {
                    int wide = TermCanvas.Wide("KEY " + key) + 12, x = strip.W - tag - wide - 4;
                    strip.Box(x, 1, wide, 15, theme.Back);
                    strip.Frame(x, 1, wide, 15, theme.Ink);
                    strip.Text(x + 6, 5, "KEY " + key, theme.Ink);
                }
                strip.Send();
            }
            int k = Mathf.Max(1, Mathf.RoundToInt(Mathf.Min(Screen.width / 640f, Screen.height / 360f)));
            // In the game the tool slots are at the bottom of the window, so the line stands above them.
            int lift = GameServices.LocalBody is { InputLocked: false } ? 34 : 0;
            GUI.DrawTexture(new Rect((Screen.width - strip.W * k) / 2f, Screen.height - (strip.H + lift) * k, strip.W * k, strip.H * k), strip.tex);
            if (mouse == null || Cursor.lockState == CursorLockMode.Locked || !menuShow || !Host) return;
            if (arrow == null)
            {
                // A plain arrow, bright with a dark edge, so it shows on every background.
                arrow = new TermCanvas("NetSmoke pointer", 12, 18);
                arrow.Clear(new Color32(0, 0, 0, 0));
                for (int j = 0; j < 16; j++)
                {
                    int w = j < 11 ? j + 1 : 16 - j;
                    arrow.Box(0, j, w + 1, 1, theme.Back);
                    if (j > 0 && j < 15) arrow.Box(1, j, Mathf.Max(1, w - 1), 1, theme.Pale);
                }
                arrow.Send();
            }
            bool click = Time.unscaledTime - clickAt < .25f;
            GUI.color = click ? (Color)theme.Warn : Color.white;
            GUI.DrawTexture(new Rect(pointer.x, Screen.height - pointer.y, arrow.W * k, arrow.H * k), arrow.tex);
            GUI.color = Color.white;
        }

        // ---------- the main menu: both instances use it like players ----------

        // Mouse only on this side: the pointer chooses the plates, a click starts the host, a click in the pause menu leaves.
        private IEnumerator MenuHost()
        {
            caption = "The main menu, with the mouse";
            yield return MenuReady();
            if (failed) yield break;
            var front = menu.Front;
            if (film != null) Write("FRAME menu " + FrameNow);
            Check(front.Picked == "PLAY", "the menu starts on PLAY, it is on " + front.Picked);
            Check(menu.Stage && FindFirstObjectByType<CaveTest.MenuScene>() && !FindFirstObjectByType<CaveTest.Lobby>(), "the miner's train runs behind the menu and there is no lobby yet");
            yield return Wait(1.2f);
            yield return PointAt("JOIN GAME", .5f);
            Check(front.Picked == "JOIN GAME" && front.page == CaveTest.MainMenu.Page.Title, "the pointer chooses JOIN GAME and opens nothing, it is on " + front.Picked);
            yield return Click();
            Check(front.page == CaveTest.MainMenu.Page.Join, "a click on JOIN GAME opens the page with the address, page " + front.page);
            yield return Wait(.8f);
            yield return PointAt("BACK", .4f);
            yield return Click();
            Check(front.page == CaveTest.MainMenu.Page.Title && front.Picked == "JOIN GAME", "a click on BACK returns to the plates, page " + front.page + ", on " + front.Picked);
            yield return Wait(.6f);
            yield return PointAt("SETTINGS", .5f);
            yield return Click();
            yield return Wait(.3f);
            Check(front.page == CaveTest.MainMenu.Page.Settings && connection.State == ConnectionManager.Phase.Menu, "a click on SETTINGS opens the settings before there is a game");
            yield return Snap("menu_09_settings");
            // The page with the keys is the longest one: every key of the network game, above the line of help.
            for (int i = 0; i < 3; i++) yield return Tap(Key.E);
            yield return Wait(.4f);
            yield return Snap("menu_09b_controls");
            var names = front.Names;
            Check(CaveTest.Binds.Net.All(b => names.Contains(b.Value)), "settings: all " + CaveTest.Binds.Net.Length + " keys are on the page (" + string.Join(", ", names) + ")");
            Check(front.Bottom <= 1f - 92f / 900f, "settings: the last row ends above the help, at " + front.Bottom.ToString("0.000", Plain) + " of the height");
            // SAVE stands at the bottom of every page. A click stores the settings and the page stays open.
            float view = CaveTest.Options.Fov;
            CaveTest.Options.Fov = view > 90f ? 80f : view + 5f;
            float chosen = CaveTest.Options.Fov;
            yield return PointAt("SAVE", .4f);
            yield return Click();
            Check(front.page == CaveTest.MainMenu.Page.Settings && front.Saved && Mathf.Abs(PlayerPrefs.GetFloat("CaveTest.opt.fov", 0f) - chosen) < .01f, "a click on SAVE stores the settings, page " + front.page + ", on " + front.Picked);
            yield return Snap("menu_09c_saved");
            CaveTest.Options.Fov = view;
            for (int i = 0; i < 2; i++) yield return Tap(Key.Q);
            yield return Wait(1.8f);
            yield return Snap("menu_09d_graphics");
            yield return Tap(Key.Escape);
            Check(front.page == CaveTest.MainMenu.Page.Title && front.Picked == "SETTINGS", "Esc goes back from the settings, page " + front.page);
            yield return PointAt("EXIT", .5f);
            Check(front.Picked == "EXIT", "the pointer chooses EXIT, it is on " + front.Picked);
            yield return Wait(.9f);
            yield return Snap("menu_07_quit_row");
            string start = wholeIntro ? "PLAY" : "HOST GAME";
            yield return PointAt(start, .5f);
            Check(front.Picked == start, "the pointer chooses " + start + ", it is on " + front.Picked);
            yield return Wait(.6f);
            yield return Snap("menu_01_main_host");

            caption = "Host: a click on " + start;
            Check(connection.State == ConnectionManager.Phase.Menu, "nothing started before the click");
            yield return Click();
            yield return Until(() => connection.Hosting, 10f, "the click on " + start + " started the host on port " + port);
            if (failed) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            Mark("hosting");
            if (failed) yield break;

            if (!wholeIntro) yield return RoomHost(front);
            if (failed) yield break;

            caption = wholeIntro ? "PLAY: the intro at once" : "The intro plays for both";
            var game = FindFirstObjectByType<CaveTest.Game>();
            var home = GameServices.LocalBody.Root.position;
            float lift = GameServices.World.LiftLevel, moved = 0f, walked = 0f;
            yield return Until(() => game.cut && FindFirstObjectByType<CaveTest.IntroFilm>(), 5f, "the intro plays after " + start);
            if (film != null) Write("FRAME intro " + FrameNow);
            Check(menu.Address == SampleAddress, "the host shows the sample address, it shows " + menu.Address);
            Check(!front.On && GameServices.LocalBody.InputLocked, "the menu is closed and the player cannot walk during the intro");
            Check(Camera.allCameras.Count(c => c.targetTexture == null) == 1, "one camera draws the intro (" + string.Join(", ", Camera.allCameras.Select(c => c.name)) + ")");
            float until = Time.time + 6f;
            bool shot = false;
            while (Time.time < until || Players < 2 && Time.time < until + 60f)
            {
                moved = Mathf.Max(moved, Mathf.Abs(GameServices.World.LiftLevel - lift));
                walked = Mathf.Max(walked, Vector3.Distance(GameServices.LocalBody.Root.position, home));
                if (!shot && Time.time > until - 2f) { shot = true; yield return Snap("menu_10_intro"); }
                yield return null;
            }
            Check(game.cut && Players == 2, "both players are here during the intro, players " + Players);
            Check(moved < .001f && walked < .3f, "the intro moved neither the lift (" + moved.ToString("0.000", Plain) + ") nor the body of the host (" + walked.ToString("0.00", Plain) + " m)");
            if (wholeIntro)
            {
                float seen = Time.time;
                for (int i = 0; game.cut && Time.time < seen + 110f; i++)
                {
                    yield return Snap("intro_" + i.ToString("00"));
                    for (float next = Time.time + 3f; game.cut && Time.time < next;)
                    {
                        moved = Mathf.Max(moved, Mathf.Abs(GameServices.World.LiftLevel - lift));
                        yield return null;
                    }
                }
                Check(CaveTest.IntroFilm.Heard == CaveTest.IntroPlan.Voice.Length, "the narrator said every line (" + CaveTest.IntroFilm.Heard + " of " + CaveTest.IntroPlan.Voice.Length + ")");
                Check(CaveTest.IntroCrowd.Cut > 60 && CaveTest.IntroCrowd.Placed == CaveTest.IntroCrowd.Cut, "the city has real people instead of boxes (" + CaveTest.IntroCrowd.Placed + " of " + CaveTest.IntroCrowd.Cut + ")");
                Check(CaveTest.IntroSounds.Played == CaveTest.IntroSounds.All, "the intro played every sound (" + CaveTest.IntroSounds.Played + " of " + CaveTest.IntroSounds.All + ")");
                Check(CaveTest.Cutscenes.Seen(CaveTest.Cutscenes.Intro), "the intro counts as seen after its end");
                Check(!game.cut, "the intro ends by itself, " + (Time.time - until + 6f).ToString("0", Plain) + " s");
                Check(moved < .001f, "the real lift stood still during the ride of the intro (" + moved.ToString("0.000", Plain) + ")");
            }
            else
            {
                Pressed("SPACE");
                InputSystem.QueueStateEvent(keys, new KeyboardState(Key.Space));
                yield return Wait(1.5f);
                Check(game.cut && CaveTest.IntroFilm.Now && !CaveTest.Cutscenes.Seen(CaveTest.Cutscenes.Intro), "holding space does not skip an intro nobody has seen here yet");
                yield return Snap("menu_10_intro_locked");
                CaveTest.Cutscenes.Done(CaveTest.Cutscenes.Intro);
                yield return Until(() => !game.cut, 6f, "holding space skips the intro once it was seen");
                InputSystem.QueueStateEvent(keys, new KeyboardState());
            }
            yield return Wait(.5f);
            Check(!GameServices.LocalBody.InputLocked && Camera.main == GameServices.LocalBody.Eyes && GameServices.LocalBody.Eyes.enabled, "after the intro the player has its own eyes and can walk");
            Check(Vector3.Distance(GameServices.LocalBody.Root.position, home) < .5f, "after the intro the player stands at its place in the lobby");
            CheckOwnArms();
            var lifted = GameObject.Find("Platforma windy");
            Check(lifted && !GameObject.Find("Platforma windy (film)") && lifted.GetComponentsInChildren<Renderer>().Any(r => !r.forceRenderingOff), "the real lift is drawn again and the one of the intro is gone");
            var hanging = FindObjectsByType<Player.LooseItem>(FindObjectsSortMode.None).Where(i => i.IsPickaxe && i.IsPaid && i.IsStored).ToArray();
            Check(hanging.Length == CaveTest.PickaxeRack.Hooks && hanging.All(i => !GameServices.World.OnLift(i.transform.position)), "after the intro " + hanging.Length + " pickaxes hang on the rack in front of the lift");
            Check(hanging.All(i => i.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled && !r.forceRenderingOff)), "and they are drawn");
            yield return Snap("menu_11_lobby_address");
            Mark("intro_over");
            if (wholeIntro) yield return Until(() => Marked("client", "late_done"), 150f, "the client saw the intro from its start and came back after it");
            yield return Until(() => Players == 2, 90f, "the host sees 2 players");
            if (failed) yield break;
            caption = "Second player joins";
            yield return Watch(() => false, 3.5f);

            caption = "Esc: the pause menu";
            yield return Tap(Key.Escape);
            yield return Until(() => front.page == CaveTest.MainMenu.Page.Pause, 5f, "Esc opened the pause menu of the host");
            if (failed) yield break;
            Check(Cursor.lockState != CursorLockMode.Locked, "the mouse is free while the pause menu shows");
            Check(GameServices.LocalBody.InputLocked, "the player stands still while the pause menu shows");
            Check(connection.Hosting && PlayerRegistry.All.Count == 2, "the pause menu says host and 2 miners, it says " + PlayerRegistry.All.Count);
            Check(menu.Address == SampleAddress, "the pause menu shows the sample address, it shows " + menu.Address);
            yield return Wait(1.5f);
            yield return Snap("menu_05_pause_host");
            Mark("host_paused");
            yield return Until(() => Marked("client", "client_resumed"), 60f, "the client closed its own pause menu");
            if (failed) yield break;
            yield return Wait(.8f);

            caption = "Host: a click on MAIN MENU";
            yield return PointAt("MAIN MENU", .6f);
            Check(front.Picked == "MAIN MENU", "in the pause menu the pointer chooses MAIN MENU, it is on " + front.Picked);
            yield return Wait(.6f);
            yield return Click();
            yield return Until(InMenu, 15f, "the click on MAIN MENU brought the host back to the menu");
            Check(string.IsNullOrEmpty(connection.Message), "leaving on purpose shows no error, message \"" + connection.Message + "\"");
            Mark("host_left");
            caption = "Host is back in the menu";
            yield return Until(() => front.Live, 5f, "the main menu of the host is open again");
            Check(front.page == CaveTest.MainMenu.Page.Title && front.Error == null, "it opens on the plates without a red line, page " + front.page);
            yield return Wait(.5f);
            yield return PointAt("EXIT", .6f);
            Check(front.Picked == "EXIT", "back in the menu the pointer chooses EXIT, it is on " + front.Picked);
            yield return Snap("menu_12_back");
            // The host waits here while the client shows what a call without a host looks like.
            yield return Until(() => Marked("client", "client_done"), 60f, "the client finished its part");
            if (!wholeIntro && !failed) yield return RoomQuitHost(front);
            yield return Wait(1f);
        }

        // Keyboard only on this side: W, S and the arrows, typing the address, Enter, Esc.
        private IEnumerator MenuClient()
        {
            caption = "The main menu, with the keyboard";
            yield return MenuReady();
            if (failed) yield break;
            var front = menu.Front;
            yield return Wait(1f);
            yield return Tap(Key.S);
            Check(front.Picked == "HOST GAME", "S moves to HOST GAME, it is on " + front.Picked);
            yield return Wait(.7f);
            yield return Tap(Key.DownArrow);
            Check(front.Picked == "JOIN GAME", "arrow down moves to JOIN GAME, it is on " + front.Picked);
            yield return Wait(.7f);
            yield return Tap(Key.S);
            yield return Tap(Key.W);
            yield return Tap(Key.UpArrow);
            Check(front.Picked == "HOST GAME", "W and arrow up move back to HOST GAME, it is on " + front.Picked);
            yield return Tap(Key.S);
            yield return Tap(Key.Enter);
            Check(front.page == CaveTest.MainMenu.Page.Join && connection.State == ConnectionManager.Phase.Menu, "Enter on JOIN GAME opens the page with the address, page " + front.page);
            yield return Wait(.5f);

            caption = "Client types the address of the host";
            for (int i = front.Address.Text.Length; i > 0; i--) yield return Tap(Key.Backspace, 2);
            Check(front.Address.Text.Length == 0, "Backspace emptied the address field, it holds \"" + front.Address.Text + "\"");
            yield return Wait(.3f);
            // Letters belong to codes, other signs to nothing: the field ignores them.
            foreach (char ch in "-" + Address)
            {
                Pressed(ch.ToString());
                InputSystem.QueueTextEvent(keys, ch);
                yield return Wait(.13f);
            }
            Check(front.Address.Text == Address, "the typed address is in the field, it holds \"" + front.Address.Text + "\"");
            Check(front.Picked == "ADDRESS", "typing did not move the choice, it is on " + front.Picked);
            yield return Snap("menu_02_join_field");
            yield return Until(() => Marked("host", "hosting"), 90f, "the host says it is hosting");
            if (failed) yield break;
            yield return Wait(.5f);

            caption = "Client: Enter calls the host";
            yield return Tap(Key.Enter);
            yield return Until(() => connection.State != ConnectionManager.Phase.Menu, 3f, "Enter started the call");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2, 30f, "the client stands in the lobby and sees 2 players");
            if (failed) yield break;
            yield return wholeIntro ? LateClient() : RoomClient(front);
            if (failed) yield break;
            caption = "Both are in the lobby";
            yield return Watch(() => Marked("host", "host_paused"), 60f);
            yield return Wait(1f);

            caption = "Esc: the pause menu";
            yield return Tap(Key.Escape);
            yield return Until(() => front.page == CaveTest.MainMenu.Page.Pause, 5f, "Esc opened the pause menu of the client");
            if (failed) yield break;
            Check(!connection.Hosting && menu.Address == Address && PlayerRegistry.All.Count == 2,
                "the pause menu says where the client is connected and 2 miners: " + menu.Address + ", " + PlayerRegistry.All.Count);
            yield return Wait(1.2f);
            yield return Snap("menu_06_pause_client");
            yield return Tap(Key.S);
            yield return Tap(Key.S);
            Check(front.Picked == "MAIN MENU", "S moves to MAIN MENU in the pause menu, it is on " + front.Picked);
            yield return Wait(.5f);
            yield return Tap(Key.W);
            yield return Tap(Key.W);
            Check(front.Picked == "RESUME", "W moves back to RESUME, it is on " + front.Picked);
            yield return Wait(.4f);
            yield return Tap(Key.Enter);
            yield return Until(() => Cursor.lockState == CursorLockMode.Locked && !front.On, 3f,
                "Enter on RESUME gave the mouse back to the game and closed the pause menu");
            yield return Tap(Key.Escape);
            yield return Tap(Key.Escape);
            yield return Until(() => !front.On && !GameServices.LocalBody.InputLocked, 3f, "Esc opens the pause menu and the next Esc closes it");
            Check(InLobby() && Players == 2, "the client is still in the game after the pause menu");
            yield return SettingsWork();
            Mark("client_resumed");

            yield return Watch(InMenu, 60f);
            caption = "Host left: the client is told";
            Check(InMenu(), "the host left and the client is back in the menu");
            Check(connection.Message == ConnectionManager.Lost, "the connection says it was lost, message \"" + connection.Message + "\"");
            yield return Until(() => front.Live, 5f, "the main menu of the client is open again");
            yield return Wait(.3f);
            Check((front.Error ?? "").Contains("DISCONNECTED"), "the page shows the red line, it shows \"" + front.Error + "\"");
            Check(front.page == CaveTest.MainMenu.Page.Join && front.Address.Text == Address, "the page is on JOIN GAME with the address, page " + front.page);
            yield return Wait(2f);
            yield return Snap("menu_08_disconnected");

            caption = "Calling with no host: a clear error";
            // Four one-second attempts instead of ten, so the run does not wait long for the answer that never comes.
            connection.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>().MaxConnectAttempts = 4;
            expected = "Failed to connect to server";
            expectedSeen = 0;
            yield return Tap(Key.Enter);
            yield return Until(() => connection.State == ConnectionManager.Phase.Connecting, 3f, "Enter started a call with no host running");
            if (failed) yield break;
            yield return Wait(.3f);
            Check(front.Error == null, "the old red line is gone while calling, it shows \"" + front.Error + "\"");
            yield return Wait(1.3f);
            yield return Snap("menu_03_connecting");
            Check(front.page == CaveTest.MainMenu.Page.Join, "the page stays on JOIN GAME while calling");
            yield return Until(() => connection.State == ConnectionManager.Phase.Menu, 30f, "the call gave up");
            yield return Wait(.3f);
            Check(connection.Message == "Could not connect", "the connection says it could not connect, message \"" + connection.Message + "\"");
            Check((front.Error ?? "").Contains("COULD NOT CONNECT"), "the page shows the red line, it shows \"" + front.Error + "\"");
            Check(front.Live && GameServices.LocalBody == null, "the page stays usable after the error");
            Check(expectedSeen == 1, "Netcode reported the failed call once, it did " + expectedSeen + " times");
            expected = null;
            yield return Wait(1.5f);
            yield return Snap("menu_04_error");
            Mark("client_done");
            if (!wholeIntro && !failed) yield return RoomQuitClient(front);
            yield return Wait(1.5f);
        }

        // The first person arms are the wardrobe miner's. Nothing of the old block sleeves and gloves is drawn.
        private void CheckOwnArms()
        {
            var rig = Self.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.StartsWith("FirstPersonRig"));
            Check(rig, "the player has first person arms");
            if (!rig) return;
            bool Tool(Transform t) { for (; t && t != rig; t = t.parent) if (t.name == "Pickaxe") return true; return false; }
            var blocks = rig.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled && !r.forceRenderingOff && !Tool(r.transform) && !r.GetComponentInParent<CaveTest.Miner>()).Select(r => r.name).ToList();
            Check(blocks.Count == 0, "no block arms are drawn in front of the eyes (" + string.Join(" ", blocks) + ")");
            Check(rig.GetComponentsInChildren<CaveTest.Miner>().Any(m => m.parts.Any(p => p.enabled && !p.forceRenderingOff)), "the arms of the wardrobe miner are drawn");
        }

        // The settings of the menu reach the networked player. Nothing is saved, the old values come back.
        private IEnumerator SettingsWork()
        {
            var body = GameServices.LocalBody;
            float sense = CaveTest.Options.Sense, fov = CaveTest.Options.Fov;
            bool invert = CaveTest.Options.Invert;
            var back = CaveTest.Binds.Of(Key.S);
            CaveTest.Binds.Set(Key.S, Key.DownArrow);
            yield return null;
            yield return null;
            var from = body.Root.position;
            InputSystem.QueueStateEvent(keys, new KeyboardState(back));
            yield return Wait(.5f);
            float old = Vector3.Distance(body.Root.position, from);
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.DownArrow));
            yield return Wait(.6f);
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            float chosen = Vector3.Distance(body.Root.position, from);
            Check(old < .1f && chosen > .5f, "settings: the new key walks and the old one does not (" + chosen.ToString("0.00", Plain) + " m, " + old.ToString("0.00", Plain) + " m)");
            CaveTest.Binds.Set(Key.S, back);
            yield return Wait(.4f);

            var turns = new Vector2[3];
            for (int i = 0; i < 3; i++)
            {
                CaveTest.Options.Sense = i == 0 ? 1f : 2f;
                CaveTest.Options.Invert = i == 2;
                body.LookAt(0f, 0f);
                yield return Wait(.3f);
                var a = body.Eyes.transform.eulerAngles;
                for (int n = 0; n < 5; n++)
                {
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer, delta = new Vector2(30f, 20f) });
                    yield return null;
                }
                InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer });
                yield return Wait(.4f);
                var b = body.Eyes.transform.eulerAngles;
                turns[i] = new Vector2(Mathf.DeltaAngle(a.y, b.y), Mathf.DeltaAngle(a.x, b.x));
            }
            Check(turns[0].x > 1f && Mathf.Abs(turns[1].x / turns[0].x - 2f) < .3f, "settings: twice the sensitivity turns twice as far (" + turns[0].x.ToString("0.0", Plain) + " and " + turns[1].x.ToString("0.0", Plain) + " degrees)");
            Check(turns[1].y * turns[2].y < 0f, "settings: INVERT MOUSE Y turns the look around (" + turns[1].y.ToString("0.0", Plain) + " and " + turns[2].y.ToString("0.0", Plain) + " degrees)");
            CaveTest.Options.Sense = sense;
            CaveTest.Options.Invert = invert;
            CaveTest.Options.Fov = 95f;
            CaveTest.Options.Apply();
            yield return Wait(1f);
            Check(Mathf.Abs(body.Eyes.fieldOfView - 95f) < 1.5f, "settings: the field of view reaches the player's eyes (" + body.Eyes.fieldOfView.ToString("0.0", Plain) + ")");
            CaveTest.Options.Fov = fov;
            CaveTest.Options.Apply();
            yield return Wait(.3f);
        }

        private IEnumerator MenuReady()
        {
            yield return Until(() => (menu = FindFirstObjectByType<CaveTest.NetMenu>()) != null, 20f, "the scene has the main menu");
            if (failed) yield break;
            menu.SampleAddress = SampleAddress;
            yield return Until(() => menu.Front && menu.Front.Live, 10f, "the main menu is open");
        }

        // Moves the simulated pointer to the middle of a plate or a row of the menu, in a short glide.
        private IEnumerator PointAt(string part, float seconds)
        {
            if (!menu.Front.PointerAt(part, out var target))
            {
                Fail("the page has no part called " + part);
                yield break;
            }
            var from = pointer;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                pointer = Vector2.Lerp(from, target, k);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer });
                yield return null;
            }
            pointer = target;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer });
            yield return null;
            yield return null;
        }

        // One click of the simulated mouse where the pointer is.
        private IEnumerator Click()
        {
            clickAt = Time.unscaledTime;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer }.WithButton(MouseButton.Left));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer });
            yield return null;
            yield return null;
        }

        // One key of the simulated keyboard, pressed and let go.
        private IEnumerator Tap(Key key, int frames = 3)
        {
            Pressed(key == Key.Escape ? "ESC" : key == Key.UpArrow ? "UP" : key == Key.DownArrow ? "DOWN" : key.ToString().ToUpperInvariant());
            InputSystem.QueueStateEvent(keys, new KeyboardState(key));
            for (int i = 0; i < frames; i++) yield return null;
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            for (int i = 0; i < frames; i++) yield return null;
        }

        private void Pressed(string name)
        {
            lastKey = name;
            keyAt = Time.unscaledTime;
        }

        // The two instances tell each other where they are through their result files.
        private void Mark(string name) => Write("MARK " + name);

        private bool Marked(string role, string name)
        {
            try
            {
                using (var stream = new FileStream(Path.Combine(folder, role + ".txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream))
                    return reader.ReadToEnd().Contains("MARK " + name + "\n");
            }
            catch (IOException)
            {
                return false;
            }
        }

        // ---------- photos: one instance, the menu and a list of places ----------

        private IEnumerator PhotoScript()
        {
            yield return Wait(2f);
            yield return Snap("01_menu");
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Wait(2f);
            if (shopRun) yield return ShopPhotos();
            if (cartRun) yield return CartPhotos();
            if (places == null || !File.Exists(places)) yield break;
            foreach (string row in File.ReadAllLines(places))
            {
                string[] part = row.Split('|');
                if (part.Length != 6) continue;
                float Number(int i) => float.Parse(part[i], Plain);
                var from = new Vector3(Number(1), Number(2) + 1.5f, Number(3));
                bool floor = Physics.Raycast(from, Vector3.down, out var hit, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                GameServices.LocalBody.Teleport(floor ? hit.point + Vector3.up * .05f : from, Number(4));
                yield return Wait(.4f);
                GameServices.LocalBody.LookAt(Number(4), Number(5));
                yield return Wait(1.4f);
                yield return Snap(part[0]);
                Step("photo " + part[0] + " from " + Text(Self.position) + (floor ? "" : " (no floor found below the place)"));
            }
            connection.Leave();
        }

        // Saves a named screenshot next to the others, if a folder for them was given.
        private IEnumerator Snap(string name)
        {
            if (shots == null) yield break;
            Directory.CreateDirectory(shots);
            if (Application.isBatchMode) Render(Path.Combine(shots, name + ".png"));
            else ScreenCapture.CaptureScreenshot(Path.Combine(shots, name + ".png"));
            yield return Wait(.4f);
            Step("screenshot " + name);
        }

        // ---------- the world tests itself ----------

        // Core only asks for the test by name and reads the verdict from the world's own file.
        private IEnumerator WorldScript()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            if (failed) yield break;
            yield return Wait(1.5f);
            var world = GameObject.Find("World");
            Check(world, "the scene has the World object");
            if (!world) yield break;
            string file = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/CaveTest/net_" + selfTest + ".txt");
            if (File.Exists(file)) File.Delete(file);
            world.SendMessage("SelfTest", selfTest, SendMessageOptions.RequireReceiver);
            yield return Until(() => Shared(file).Contains("END errors"), selfTest == "ores" || selfTest == "pits" || selfTest == "routes" ? 7200f : 90f, "the world finished its self-test \"" + selfTest + "\"");
            string text = Shared(file);
            Check(text.Contains("END errors 0"), "the world's self-test \"" + selfTest + "\" ended with no errors");
            foreach (string line in text.Split('\n'))
                if (line.Contains("OK ") || line.Contains("FAIL") || line.Contains("candidates")) Step("  world: " + line.Trim());
            connection.Leave();
        }

        // A text file that another script may still hold open for writing.
        private static string Shared(string file)
        {
            try
            {
                if (!File.Exists(file)) return "";
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream))
                    return reader.ReadToEnd();
            }
            catch (IOException)
            {
                return "";
            }
        }

        // ---------- helpers ----------

        // Once per second: how many players this side knows and where it sees each of them.
        private IEnumerator Ticker()
        {
            while (true)
            {
                var self = Self;
                Write("t " + (Time.realtimeSinceStartup - began).ToString("0.0", Plain) + " state " + connection.State +
                      (connection.Hosting ? " hosting" : "") +
                      (mode == "manual" && menu ? " page " + menu.Front.page + " on " + menu.Front.Picked + " address \"" + menu.Front.Address.Text + "\"" : "") +
                      (dayRun ? DayText : "") +
                      " players " + Players + " " +
                      string.Join(" ", PlayerRegistry.All.Where(p => p.Body).Select(p =>
                          "[" + p.ClientId + (p.Body == self ? " me " : " ") + Text(p.Body.position) + "]")));
                yield return new WaitForSecondsRealtime(1f);
            }
        }

        private static bool InLobby() =>
            GameServices.LocalBody != null && GameServices.World != null && GameServices.World.Ready;

        private bool InMenu() =>
            GameServices.LocalBody == null && connection.State == ConnectionManager.Phase.Menu &&
            (GameServices.World == null || !GameServices.World.Ready);

        private static IPlayer Other()
        {
            var self = Self;
            return PlayerRegistry.All.FirstOrDefault(p => p.Body && p.Body != self);
        }

        private static Vector3 OtherPosition()
        {
            var other = Other();
            return other != null ? other.Body.position : new Vector3(0f, -9999f, 0f);
        }

        private static Vector3 Place(int slot)
        {
            var position = Vector3.zero;
            GameServices.World?.GetLobbySpawn(slot, out position, out _);
            return position;
        }

        // Where a dead player wakes up: the middle of that crew quarter.
        private static Vector3 Quarter(int room)
        {
            var position = Vector3.zero;
            GameServices.World?.GetQuarters(room, out position, out _);
            return position;
        }

        private static Vector3 Offset(int slot, int move) =>
            new Vector3(Moves[move].x, 0f, slot == 0 ? -Moves[move].z : Moves[move].z);

        // A point of the show: steps away from lobby place 0.
        private static Vector3 At(Vector2 step) => Place(0) + new Vector3(step.x, 0f, step.y);

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private static string Text(Vector3 v) =>
            "(" + v.x.ToString("0.00", Plain) + ", " + v.y.ToString("0.00", Plain) + ", " + v.z.ToString("0.00", Plain) + ")";

        private static IEnumerator Wait(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
        }

        private IEnumerator Until(Func<bool> condition, float timeout, string what)
        {
            float end = Time.realtimeSinceStartup + timeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end)
                {
                    Fail("timed out after " + timeout.ToString("0", Plain) + " s waiting until " + what);
                    failed = true;
                    yield break;
                }
                yield return null;
            }
            Step("ok: " + what);
        }

        private void Check(bool ok, string what)
        {
            if (ok) Step("ok: " + what);
            else Fail(what);
        }

        private void Fail(string what)
        {
            errors++;
            Step("FAIL " + what);
        }

        private void Step(string line) =>
            Write((Time.realtimeSinceStartup - began).ToString("0.0", Plain) + " " + line);

        private void OnLog(string message, string stack, LogType type)
        {
            if (dayRun || voyageRun) DayLog(message);
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (expected != null && message.Contains(expected))
            {
                expectedSeen++;
                Write("EXPECTED " + type + ": " + expected);
                return;
            }
            errors++;
            Write("ERROR " + type + ": " + message + "\n" + stack);
        }

        private void Write(string line)
        {
            if (path != null) File.AppendAllText(path, line + "\n");
        }
    }
}
