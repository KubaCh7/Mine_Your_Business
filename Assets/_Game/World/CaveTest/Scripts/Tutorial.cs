using System;
using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CaveTest
{
    /// The tutorial of the network game. The narrator of the intro says a line when the player gets to the thing it is about,
    /// a stone card on the left shows it with the goal and its keys, and a mark shows where to go. Every machine plays it for its
    /// own player: nothing goes over the network, no monster hears it, and nobody waits for it. It plays in
    /// every new game. A step that was heard or skipped does not come back in the same game, also when its save goes on
    /// (Options.Lessons, IDayState.GameId). Holding N skips the step on the screen, TUTORIAL in the settings switches all of it off.
    public class Tutorial : MonoBehaviour
    {
        /// Seconds before the train leaves, from which the way back is all that counts
        public const float Late = 240;
        const float Hold = .8f, Gap = 1.4f;
        /// The card, and the room it keeps on every side: the ends of the stone are slanted, and letters must not hang over them
        const float Wide = 432, Side = 58, Top = 24, Foot = 26, ThinSide = 6, ThinTop = 8;

        public Game game;
        /// The running one, for tests
        public static Tutorial Now { get; private set; }
        /// The step on the screen, -1 = none
        public int At { get; private set; } = -1;
        public int Heard { get; private set; }
        /// The game whose steps are in Options.Lessons, null = none
        public string Of { get; private set; }
        /// Missing recordings, for tests
        public int Mute { get; private set; }

        readonly AudioClip[] clips = new AudioClip[TutorialPlan.Count]; readonly List<string> goal = new List<string>();
        AudioSource voice; bool ready, trial, done, near, ore, let, cart, pushes; float t, rest = Gap, doneAt, held, shown, walked, down, look; Vector3 last, spot, lump, cartAt; int stamp = -1, floored = -1, cartOres; string goalSaid;

        static ITrain Line { get { return GameServices.Train; } }
        static ILocalHands Hands { get { return LocalHands.Mine; } }

        void Awake()
        {
            useGUILayout = false; Now = this; voice = gameObject.AddComponent<AudioSource>(); voice.playOnAwake = false; voice.spatialBlend = 0; voice.bypassReverbZones = true; voice.priority = 10;
            // automatic runs drive the player themselves: no tutorial there, unless they ask for it, and then it leaves the saved steps alone
            var args = Environment.GetCommandLineArgs(); bool smoke = Array.IndexOf(args, "-netsmoke") >= 0; trial = smoke && Array.IndexOf(args, "-tutorial") >= 0; if (smoke && !trial) enabled = false; if (trial) Options.Tutorial = true; Options.Lessons = 0;
        }
        void OnDestroy() { if (Now == this) Now = null; }

        /// From the settings. Turned on again, it starts from the beginning.
        public static void Set(bool on)
        {
            bool again = on && !Options.Tutorial; Options.Tutorial = on; if (again) Options.Lessons = 0; if (again && Now) Now.Keep(); if (!on && Now) Now.Quiet();
        }
        void Quiet() { At = -1; rest = Gap; held = 0; if (voice) voice.Stop(); }
        void Keep() { if (trial || Of == null) return; Options.Remember(Of, Options.Lessons); Options.Save(); }
        /// Only the step on the screen, the next ones still come
        public void Skip() { if (At < 0) return; Debug.Log("Tutorial: skipped step " + (At + 1)); Learn(); Quiet(); let = true; }
        /// Another game: a new one starts from the first step, a saved one goes on where this player was
        void Enter(string game)
        {
            if (game == Of) return; Of = game; Quiet(); shown = 0; Options.Lessons = trial || game == null ? 0 : Options.HeardIn(game);
        }

        // ---------- which step ----------
        bool Has(Lesson l) { return (Options.Lessons & 1 << (int)l) != 0; }
        bool Cave { get { return game.world && !game.busy; } }
        bool Aboard { get { var w = GameServices.World; return w != null && w.InTrain(game.player.transform.position); } }
        /// In the cave, outside the train, with time left to dig
        bool Digging { get { var d = GameServices.Day; return Cave && Line != null && Line.Stage == TrainStage.Waiting && d != null && d.SecondsLeft > Late && !Aboard; } }
        /// In the lobby before the trip of the day. After the first trip the train stays at the platform over night.
        bool Free { get { var d = GameServices.Day; return !game.world && Line != null && !Line.ToCave && (Line.Stage == TrainStage.Away || Line.Stage == TrainStage.Waiting) && d != null && d.Phase == DayPhase.Lobby; } }
        bool Home { get { var d = GameServices.Day; return !game.world && d != null && d.Phase == DayPhase.Settlement; } }

        /// Is this the moment for that step. A step whose moment is over ends as soon as its line is said.
        bool When(Lesson l)
        {
            var day = GameServices.Day; var bill = GameServices.Quota; var night = GameServices.Night;
            switch (l)
            {
                case Lesson.Welcome: case Lesson.Train: return Free;
                case Lesson.Quota: return Free && day.DayInQuota <= 1;
                case Lesson.Pickaxe: return Free && !Hands.HasPickaxe;
                case Lesson.Board: return !game.world && Line != null && Line.ToCave && (Line.Stage == TrainStage.Coming || Line.Stage == TrainStage.Boarding) && !Aboard;
                case Lesson.Pack: return Cave && Aboard && Line != null && Line.Stage == TrainStage.Waiting && !Hands.HasPack && Backpacks.Hanging > 0 && day != null && day.SecondsLeft > Late;
                case Lesson.Dig: return Digging && Hands.HasPickaxe && !Hands.HoldsOre;
                case Lesson.Carry: return Digging && (Hands.HoldsOre || ore);
                case Lesson.Left: return Hands.LeftBusy;
                case Lesson.Load: return Digging && Hands.HasPack && Hands.HoldsOre;
                case Lesson.Full: return Cave && Line != null && Line.Stage == TrainStage.Waiting && day != null && day.SecondsLeft > Late && Hands.PackFull;
                case Lesson.Noise: return Digging && (Has(Lesson.Carry) || down > 90);
                case Lesson.Back: return Cave && Line != null && Line.Stage == TrainStage.Waiting && day != null && day.SecondsLeft > 0 && day.SecondsLeft <= Late && !Aboard;
                case Lesson.Trolley: return Home && cart;
                // once the player has nothing more to put into it
                case Lesson.Lift: return Home && cartOres > 0 && Hands.PackedOres == 0 && !Hands.HoldsOre;
                case Lesson.Sleep: return Home && night != null && night.Tired && (bill == null || !bill.Open);
                case Lesson.Morning: return Free && day.DayNumber >= 2;
                case Lesson.Pay: return Home && bill != null && bill.Open;
                default: return bill != null && bill.Paid && !game.world && Has(Lesson.Pay);
            }
        }
        /// Did the player do what the step asks for
        bool Did(Lesson l)
        {
            switch (l)
            {
                case Lesson.Welcome: return walked > 4;
                case Lesson.Pickaxe: return Hands.HasPickaxe;
                case Lesson.Train: return Line != null && Line.ToCave;
                case Lesson.Board: case Lesson.Back: return Aboard;
                case Lesson.Pack: return Hands.HasPack;
                case Lesson.Dig: return Hands.HoldsOre || ore;
                case Lesson.Carry: return Hands.HoldsOre;
                case Lesson.Left: return !Hands.LeftBusy;
                case Lesson.Load: return Hands.PackedOres > 0 || floored > 0;
                case Lesson.Full: return Hands.PackedOres == 0 && floored <= 0;
                case Lesson.Trolley: return cartOres > 0 && Hands.PackedOres == 0 && !Hands.HoldsOre;
                case Lesson.Lift: return cartOres == 0;
                case Lesson.Sleep: { var n = GameServices.Night; var me = Me; return n != null && me != null && n.BedOf(me.ClientId) >= 0; }
                case Lesson.Pay: { var b = GameServices.Quota; return b != null && b.Paid; }
                default: return false;
            }
        }
        /// Does the step still make sense. Digging and loading go on while the hands fill and empty, which is no longer their first moment.
        bool Holds(Lesson l) { return l == Lesson.Dig || l == Lesson.Carry ? Digging : l == Lesson.Load ? Digging && (Hands.HasPack || floored >= 0) : l == Lesson.Full ? Cave && Line != null && Line.Stage == TrainStage.Waiting && GameServices.Day.SecondsLeft > Late : l == Lesson.Lift ? Home : When(l); }
        IPlayer Me { get { foreach (var p in PlayerRegistry.All) if (p.Body == game.player.transform) return p; return null; } }

        // ---------- time ----------
        /// Something covers the game or takes the player out of it: the voice stops and goes on afterwards
        bool Off { get { var n = GameServices.Night; return game.cut || game.busy || Hud.Hidden || !game.Alive || n != null && n.Part != NightPart.None; } }

        void Update()
        {
            var now = GameServices.Day; var id = now == null ? null : now.GameId; Enter(string.IsNullOrEmpty(id) ? null : id);
            if (Of == null || !Options.Tutorial || !game || !game.Net || !game.player || Hands == null || GameServices.Day == null) { if (At >= 0) Quiet(); shown = 0; return; }
            // a loading screen ends the step: what it was about lies behind it
            if (Off) { if (voice.isPlaying) voice.Pause(); rest = Mathf.Max(rest, Gap); shown = 0; held = 0; if (!game.Alive) Quiet(); else if (game.busy && At >= 0) { if (t > TutorialPlan.Steps[At].length * .6f) Learn(); Quiet(); } return; }
            float dt = Time.deltaTime; Read(); voice.volume = Options.Effects; var p = game.player.transform.position; if ((p - last).magnitude < 1) walked += Flat(p - last).magnitude; last = p; down = Digging ? down + dt : game.world ? down : 0;
            look -= dt; if (look <= 0) { look = .4f; ore = game.world && Hands.OreOnFloor(4, out lump); floored = game.world ? Hands.OresInPackNear(4) : -1; cart = Hands.Trolley(out cartAt, out cartOres, out pushes) && !game.world; if (!cart) cartOres = 0; if (At >= 0) near = Spot((Lesson)At, out spot); }
            var body = GameServices.LocalBody; bool typing = body == null || body.InputLocked; // one press skips one step
            if (!Inp.Skip) let = false; held = At >= 0 && !typing && !let && Inp.Skip ? held + dt : 0; if (held > Hold) { Skip(); return; }
            if (At < 0) { shown = 0; rest -= dt; if (rest <= 0) Next(); return; }
            shown = Mathf.MoveTowards(shown, done && doneAt > .5f ? 0 : 1, dt * 4); Go(dt);
        }
        void Learn() { if (Has((Lesson)At)) return; Options.Lessons |= 1 << At; Keep(); }
        void Next()
        {
            // the train does not wait, so what is about it comes before everything else
            int to = -1; if (Fits(Lesson.Board)) to = (int)Lesson.Board; else if (Fits(Lesson.Back)) to = (int)Lesson.Back; else for (int i = 0; i < TutorialPlan.Count && to < 0; i++) if (Fits((Lesson)i)) to = i;
            if (to < 0) { rest = .3f; return; }
            At = to; t = doneAt = 0; done = false; stamp = -1; goal.Clear(); goalSaid = null; near = Spot((Lesson)to, out spot); voice.Stop(); voice.clip = clips[to]; if (voice.clip) voice.Play(); Heard++;
        }
        bool Fits(Lesson l)
        {
            if (Has(l) || !When(l)) return false;
            // who has done it already does not hear how, except for the two lines that say more than their goal
            return !Did(l) || l == Lesson.Carry || l == Lesson.Welcome;
        }
        void Go(float dt)
        {
            var l = (Lesson)At; var s = TutorialPlan.Steps[At]; if (voice.clip && !voice.isPlaying && t < s.length - .1f) voice.UnPause(); t += dt; if (t < s.length) return;
            // the line is said, so it does not come back in this game
            Learn();
            if (!done && (Did(l) || !Holds(l) || t > s.length + Mathf.Max(1.5f, s.wait))) { done = true; doneAt = 0; } if (!done) return;
            doneAt += dt; if (doneAt >= .9f) { At = -1; rest = Gap; }
        }
        /// For the self-test: the recording of a step (null = missing) and the place its mark shows
        public AudioClip Clip(int i) { Read(); return clips[i]; }
        public bool Where(Lesson l, out Vector3 p) { return Spot(l, out p); }
        /// The recordings, when the tutorial is really needed
        void Read()
        {
            if (ready) return; ready = true; for (int i = 0; i < clips.Length; i++) { clips[i] = Resources.Load<AudioClip>(TutorialPlan.Folder + TutorialPlan.Steps[i].clip); if (!clips[i]) Mute++; }
            if (Mute > 0) Debug.LogWarning("Tutorial: " + Mute + " recordings are missing, the subtitles stay"); last = game.player.transform.position;
        }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        // ---------- what to do and where ----------
        static string K(Key k) { return "[" + Binds.Name(k) + "]"; }
        /// The line with the keys. Short: it stands on the card in one or two rows.
        public static string Goal(Lesson l)
        {
            switch (l)
            {
                case Lesson.Welcome: return "Walk with " + K(Key.W) + " " + K(Key.A) + " " + K(Key.S) + " " + K(Key.D);
                case Lesson.Pickaxe: return "Hold RIGHT MOUSE on one, press " + K(Key.Digit1);
                case Lesson.Quota: return "Look at the screen above the houses";
                case Lesson.Train: return "Use the computer with " + K(Key.E) + " and order a cave";
                case Lesson.Board: return "Get in when the doors open";
                case Lesson.Pack: return "Take a backpack with " + K(Key.E);
                case Lesson.Dig: return "Hold LEFT MOUSE on the stone around an ore";
                case Lesson.Carry: return "Hold RIGHT MOUSE to pick up the ore";
                case Lesson.Load: return "Empty hands: " + K(Key.G) + " backpack off, " + K(Key.Q) + " put it down. Then drop ore into it";
                case Lesson.Left: return "Hold " + K(Key.F) + ", press " + K(Key.Q) + " and let it go";
                case Lesson.Full: return "In the train: " + K(Key.G) + " backpack off, hold LEFT MOUSE to pour";
                case Lesson.Noise: return "Crouch with " + K(Key.LeftCtrl) + " to be quiet";
                case Lesson.Back: return "Get back on the train";
                case Lesson.Trolley: return "Backpack off with " + K(Key.G) + ", hold LEFT MOUSE over the trolley";
                case Lesson.Lift: return "Hold RIGHT MOUSE to push, LEFT MOUSE to tip it out";
                case Lesson.Sleep: return "Lie down in a free bed with " + K(Key.E);
                case Lesson.Pay: return "Drop ore into the intake until it is enough, then pay";
                default: return null;
            }
        }
        /// Where the step happens. False: nowhere in particular.
        bool Spot(Lesson l, out Vector3 p)
        {
            Vector3 size; float yaw, front; p = Vector3.zero; var world = GameServices.World;
            switch (l)
            {
                case Lesson.Pickaxe: if (!Lobby.Place(LobbyPlaces.PickaxeRack, out p, out yaw, out size, out front)) return false; p.y += 1.5f; return true;
                case Lesson.Quota: if (!Lobby.Place(LobbyPlaces.QuotaBoard, out p, out yaw, out size, out front)) return false; p.y += 2.9f; return true;
                case Lesson.Trolley: p = cartAt + Vector3.up * 1.4f; return cart;
                // the trolley, and with it in the hands the middle of the lift
                case Lesson.Lift: p = pushes ? Vector3.up * (1.2f + (world == null ? 0 : world.LiftLevel)) : cartAt + Vector3.up * 1.4f; return cart;
                case Lesson.Train: p = Lobby.Desk + Vector3.up * 1.4f; return true;
                case Lesson.Pack: p = game.train.PackHooks; return true;
                case Lesson.Dig: return Hands.OreInWall(45, out p);
                case Lesson.Carry: p = lump + Vector3.up * .3f; return ore && !Hands.HoldsOre;
                case Lesson.Full: case Lesson.Back: p = game.train.LeverAt; return p != Vector3.zero;
                case Lesson.Pay: if (world == null) return false; p = world.Intake; return true;
                case Lesson.Sleep: return Bed(world, out p);
                default: return false;
            }
        }
        /// The nearest bed nobody lies in. As many quarters are open as there are players.
        bool Bed(IWorldService world, out Vector3 p)
        {
            p = Vector3.zero; var night = GameServices.Night; if (world == null || night == null) return false; float best = float.MaxValue; var all = PlayerRegistry.All;
            for (int i = 0; i < Mathf.Min(4, all.Count); i++)
            {
                bool taken = false; for (int k = 0; k < all.Count; k++) taken |= night.BedOf(all[k].ClientId) == i; if (taken) continue;
                Vector3 b; float yaw; world.GetBed(i, out b, out yaw); float d = (b - game.player.transform.position).magnitude; if (d < best) { best = d; p = b + Vector3.up * .5f; }
            }
            return best < float.MaxValue;
        }

        // ---------- the picture ----------
        void OnGUI()
        {
            if (At < 0 || shown <= .01f || Event.current.type != EventType.Repaint || Off || game.map) return; var body = GameServices.LocalBody; if (body == null || body.InputLocked) return;
            var l = (Lesson)At; if (near && !done) Mark(); if (stamp != Binds.Stamp || goalSaid == null || goalThin != Hud.Thin) { goalThin = Hud.Thin; stamp = Binds.Stamp; goalSaid = Goal(l) ?? ""; Wrap(goalSaid, goalThin ? 11 : 18, Room, goal); }
            float unit = Stone.Unit; Stone.Begin(26 * unit, 176 * Screen.height / 900f, unit, shown); Card(At, TutorialPlan.Line(TutorialPlan.Steps[At], t), goal, Mathf.Clamp01(held / Hold)); Stone.End();
        }
        static readonly List<string> said = new List<string>(); static string saidOf; static bool saidThin; bool goalThin; static float Room { get { return Hud.Thin ? Wide - 2 * ThinSide : Wide - 2 * Side; } }
        /// A key with a long name leaves no room for the whole sentence
        static string SkipLine { get { var k = K(Key.N); return "Hold " + k + (k.Length > 7 ? " to skip" : " to skip this part"); } }
        /// Without the state of the game, so a picture of it can be made anywhere
        public static void Card(int step, string line, List<string> goal, float skip)
        {
            if (saidOf != line || saidThin != Hud.Thin) { saidOf = line; saidThin = Hud.Thin; Wrap(line, saidThin ? 12.5f : 21, Room, said); }
            if (saidThin) { Letters(step, goal, skip); return; }
            float high = Top + 32 + said.Count * 26 + (goal.Count > 0 ? 12 + goal.Count * 23 : 0) + Foot; Stone.Slab(new Rect(0, 0, Wide, high));
            Stone.Text(new Rect(Side, Top, 200, 24), "TUTORIAL " + (step + 1) + "/" + TutorialPlan.Count, 14, Stone.Amber, true); Stone.Text(new Rect(Side, Top, Wide - 2 * Side, 24), SkipLine, 15, Stone.Soft, anchor: TextAnchor.MiddleRight);
            if (skip > 0) Stone.Fill(new Rect(Wide - Side - 110 * skip, Top + 24, 110 * skip, 3), Stone.Amber); float y = Top + 32; foreach (var s in said) { Stone.Text(new Rect(Side, y, Wide - 2 * Side, 26), s, 21, Stone.Cream); y += 26; }
            if (goal.Count == 0) return; y += 5; Stone.Fill(new Rect(Side, y, Wide - 2 * Side, 1.5f), new Color(1, 1, 1, .16f)); y += 7; foreach (var s in goal) { Stone.Text(new Rect(Side, y, Wide - 2 * Side, 23), s, 18, Stone.Amber); y += 23; }
        }
        static void Letters(int step, List<string> goal, float skip)
        {
            Sketch.Text(new Rect(ThinSide, ThinTop, 200, 24), "TUTORIAL " + (step + 1) + "/" + TutorialPlan.Count, 10, Sketch.Amber); Sketch.Text(new Rect(ThinSide, ThinTop, Wide - 2 * ThinSide, 24), SkipLine, 9, Sketch.Soft, TextAnchor.MiddleRight);
            if (skip > 0) Stone.Fill(new Rect(Wide - ThinSide - 110 * skip, ThinTop + 24, 110 * skip, 3), Stone.Amber); float y = ThinTop + 32; foreach (var s in said) { Sketch.Text(new Rect(ThinSide, y, Wide - 2 * ThinSide, 26), s, 12.5f, Sketch.White); y += 26; }
            if (goal.Count == 0) return; y += 5; Sketch.Stroke("line", new Rect(ThinSide, y - 3, 180, 8)); y += 7; foreach (var s in goal) { Sketch.Text(new Rect(ThinSide, y, Wide - 2 * ThinSide, 23), s, 11, Sketch.Amber); y += 23; }
        }
        /// A diamond over the place with the metres to it. Beside or behind the player it waits at the edge of the picture.
        void Mark()
        {
            var cam = game.player.cam; if (!cam) return; float unit = Stone.Unit, W = Screen.width, H = Screen.height, edge = 60 * unit; var v = cam.WorldToViewportPoint(spot); float x = v.x * W, y = (1 - v.y) * H; bool behind = v.z < .1f;
            if (behind) { x = v.x < .5f ? W : 0; y = H * .5f; } x = Mathf.Clamp(x, edge, W - edge); y = Mathf.Clamp(y, edge * 1.6f, H - edge * 3); float far = (spot - cam.transform.position).magnitude; if (far < 1.6f) return;
            float bob = Mathf.Sin(Time.unscaledTime * 3.2f) * 3; Stone.Begin(x, y, unit, shown * Mathf.Clamp01((far - 1.6f) / 1.2f));
            if (Hud.Thin) { Sketch.Picture("mark", new Rect(-18, bob - 40, 36, 36)); Sketch.Text(new Rect(-50, -8, 100, 22), Mathf.RoundToInt(far) + " m", 10, Sketch.White, TextAnchor.MiddleCenter); Stone.End(); return; }
            var was = GUI.matrix; GUI.matrix = was * Matrix4x4.TRS(new Vector3(0, bob - 22, 0), Quaternion.Euler(0, 0, 45), Vector3.one); Stone.Fill(new Rect(-9, -9, 18, 18), Stone.Dark); Stone.Fill(new Rect(-6.5f, -6.5f, 13, 13), Stone.Amber); GUI.matrix = was;
            Stone.Text(new Rect(-50, -8, 100, 22), Mathf.RoundToInt(far) + " m", 17, Stone.Cream, anchor: TextAnchor.MiddleCenter); Stone.End();
        }
        /// Breaks a text at its spaces
        static void Wrap(string s, float size, float wide, List<string> rows)
        {
            rows.Clear(); if (string.IsNullOrEmpty(s)) return; string row = ""; foreach (var word in s.Split(' ')) { string more = row == "" ? word : row + " " + word; if (row != "" && (Hud.Thin ? Sketch.Wide(more, size) : Stone.Wide(more, (int)size)) > wide) { rows.Add(row); row = word; } else row = more; } rows.Add(row);
        }
    }
}
