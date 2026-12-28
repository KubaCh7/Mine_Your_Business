using System.Collections.Generic;
using System.Threading.Tasks;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// Pociag: zamowienie, przyjazd, drzwi, jazda z graczem w srodku, zmiana sceny w tunelu i powrot.
    /// Ruch jest liczony wzdluz jednej osi (s = metry od miejsca postoju), wiec w grze sieciowej wystarczy przeslac etap i czas.
    [DefaultExecutionOrder(-20)]
    public class Train : MonoBehaviour
    {
        public enum Stage { Away, Ordered, Coming, Open, Closing, Leaving, Loading, Arriving }
        public Stage stage = Stage.Away; public Game game; public CaveType goal; public bool hasGoal, inCave; public float s, v, timer, doors;
        /// Ile sekund od zamowienia do przyjazdu i ile od wejscia gracza do zamkniecia drzwi
        public const float Wait = 15, Board = 5;
        /// Network mode: both times come from the host's timetable (ITrain). Solo: the two constants above.
        public float WaitTime { get { var l = Line; return l != null ? l.WaitSeconds : Wait; } } public float BoardTime { get { var l = Line; return l != null ? l.BoardSeconds : Board; } }
        ITrain Line { get { return game.Net ? GameServices.Train : null; } }
        /// Model byl rysowany mniejszy; te mnozniki (dlugosc, szerokosc, wysokosc nad podloga) sa juz wpieczone w siatki
        const float SX = 1.15f, SZ = 1.30f, SY = 1.30f, Deck = 1.07f; static float Up(float y) { return y < Deck ? y : Deck + (y - Deck) * SY; } static Vector3 M(float x, float y, float z) { return new Vector3(x * SX, Up(y), z * SZ); }
        const float Step = 8.1f * SX, Nose = 4.7f, Rear = Step * 3 + 4.7f, Brake = 1.7f, Top = 12, RunUp = 75; Vector3 origin, dir; public float inside; float mouthBack, mouthFront, ride, sway, blink, power = 1, raise, raiseTo; int side = -1; Task<Cave> job; int seed; CaveType jobType;
        class Door { public Transform l, r, step, lamp; public MeshRenderer lit; public BoxCollider wall; public float x; public int side; public bool use; public float open; public Vector3 l0, r0, s0; }
        readonly List<Door> all = new List<Door>(); readonly List<Transform> wheels = new List<Transform>(), straps = new List<Transform>(), cars = new List<Transform>(); readonly List<Light> inner = new List<Light>(); Transform panto, lever, body; Light head, tail, spark; ParticleSystem smoke, sparks; float swing, swingV, leverT; public Vector3 LeverAt { get { return lever ? lever.position : Vector3.zero; } }

        // ---------- budowa ----------
        public static Train Create(Game g)
        {
            Props.Load(); var o = new GameObject("Pociag"); var t = o.AddComponent<Train>(); t.game = g; if (g.Net) Platforms.Set(Platforms.Train, o.transform); var rb = o.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false; rb.interpolation = RigidbodyInterpolation.None; t.Build(); t.Park(Lobby.Track, Lobby.Dir, false); t.gameObject.SetActive(true); t.Show(false); return t;
        }
        static readonly string[] Names = { "tr_front", "tr_mid1", "tr_mid2", "tr_tail" };
        GameObject Part(string n, Transform p, Vector3 at, float yaw = 0)
        {
            var g = Props.Put(n, at, Quaternion.Euler(0, yaw, 0), Vector3.one, p); g.layer = 0; if (Props.mesh.ContainsKey(n + "~g")) { var w = Props.Put(n + "~g", Vector3.zero, Quaternion.identity, Vector3.one, g.transform, false); w.layer = 0; w.GetComponent<MeshRenderer>().sharedMaterial = Props.glass; } return g;
        }
        static BoxCollider Box(Transform p, float x, float y, float z, float sx, float sy, float sz) { float a = Up(y - sy / 2), b = Up(y + sy / 2); return Raw(p, new Vector3(x * SX, (a + b) / 2, z * SZ), new Vector3(sx * SX, b - a, sz * SZ)); }
        static BoxCollider Raw(Transform p, Vector3 at, Vector3 size) { var g = new GameObject("Kolizja"); g.transform.SetParent(p, false); var c = g.AddComponent<BoxCollider>(); c.center = at; c.size = size; return c; }
        void Build()
        {
            body = new GameObject("Wagony").transform; body.SetParent(transform, false);
            for (int i = 0; i < 4; i++)
            {
                var c = new GameObject("Wagon " + (i + 1)).transform; c.SetParent(body, false); c.localPosition = new Vector3(-Step * i, 0, 0); if (i == 3) c.localRotation = Quaternion.Euler(0, 180, 0); cars.Add(c); Part(Names[i], c, Vector3.zero); bool cab = i == 0 || i == 3;
                foreach (var k in new[] { "R", "L" }) straps.Add(Part(Names[i] + "_strap" + k, c, M(0, 2.98f, k == "R" ? -.42f : .42f)).transform);
                foreach (float b in cab ? new[] { -2.35f, 2 } : new[] { -2.35f, 2.35f }) for (int d = -1; d <= 1; d += 2) wheels.Add(Part("tr_wheel", c, new Vector3(b * SX + d * .72f, .47f, 0)).transform);
                // kolizje: podloga, dach, sciany z przerwami na drzwi, siedzenia
                float x0 = -3.6f, x1 = cab ? 3.0f : 3.6f, m = (x0 + x1) / 2, L = x1 - x0; Box(c, m, .97f, 0, L, .2f, 2.7f); Box(c, m, 3.42f, 0, L, .12f, 2.7f); var ds = cab ? new[] { -1.95f } : new[] { -1.95f, 1.95f };
                for (int z = -1; z <= 1; z += 2) { float a = x0; foreach (float d in ds) { Wall(c, a, d - .75f, z); a = d + .75f; Box(c, d, 3.15f, z * 1.36f, 1.5f, .45f, .14f); } Wall(c, a, x1, z); foreach (float x in cab ? new[] { -3.1f, -.77f, .4f } : new[] { -3.1f, 0, 3.1f }) Box(c, x, 1.5f, z * .86f, .60f, .9f, .92f); }
                for (int e = 0; e < (cab ? 1 : 2); e++) for (int z = -1; z <= 1; z += 2) Box(c, e == 0 ? x0 + .05f : x1 - .05f, 2.1f, z * .93f, .14f, 2.4f, .94f);
                if (cab) { for (int z = -1; z <= 1; z += 2) Box(c, 1.02f, 2.1f, z * .88f, .1f, 2.4f, .92f); Box(c, 3.05f, 2.1f, 0, .5f, 2.4f, 2.7f); Box(c, 2.65f, 1.5f, 0, .5f, .9f, 2.1f); Box(c, 1.6f, 1.6f, .45f, .8f, 1.1f, .64f); }
                if (i < 3) { Part("tr_bellow", body, new Vector3(-Step * i - Step / 2, 0, 0)); float j = -8.1f * i - 4.05f; Box(body, j, .97f, 0, 1.3f, .2f, 1.2f); for (int z = -1; z <= 1; z += 2) Box(body, j, 2.1f, z * .62f, 1.0f, 2.4f, .14f); Box(body, j, 3.3f, 0, 1.1f, .14f, 1.2f); }
                foreach (float d in ds) for (int z = -1; z <= 1; z += 2)
                    {
                        // z = -1 to prawa strona pociagu
                        var h = new GameObject("Drzwi").transform; h.SetParent(c, false); h.localPosition = M(d, 1.92f, z * 1.41f); h.localRotation = Quaternion.Euler(0, z < 0 ? 0 : 180, 0); var o = new Door { x = c.localPosition.x + (i == 3 ? -d : d) * SX, side = i == 3 ? -z : z }; o.l0 = new Vector3(-.375f * SX, 0, .04f); o.r0 = new Vector3(.375f * SX, 0, .04f); o.s0 = new Vector3(0, 1.02f - Up(1.92f), 0);
                        o.l = Part("tr_leafL", h, o.l0).transform; o.r = Part("tr_leafR", h, o.r0).transform; o.step = Part("tr_step", h, o.s0).transform; o.lamp = Part("tr_dlamp", h, new Vector3(.70f * SX, 1.02f * SY, -.14f)).transform; o.lit = o.lamp.GetComponent<MeshRenderer>(); var st = o.step.gameObject.AddComponent<BoxCollider>(); st.center = new Vector3(0, 0, -.27f); st.size = new Vector3(1.8f, .08f, .46f); o.wall = Raw(h, new Vector3(0, 0, .04f), new Vector3(1.74f, 2.7f, .16f)); all.Add(o);
                    }
                for (int k = 0; k < 2; k++) inner.Add(Lit(c, M(k == 0 ? -1.9f : cab ? .3f : 1.9f, 2.95f, 0), new Color(1, .70f, .42f), 5, 6.5f));
            }
            panto = Part("tr_panto", cars[1], M(0, 3.85f, 0)).transform; Part("tr_lbox", cars[0], M(.93f, 1.85f, -.74f)); lever = Part("tr_lever", cars[0], M(.905f, 1.88f, -.74f)).transform;
            head = Lit(cars[0], M(3.9f, 1.36f, 0), new Color(1, .90f, .70f), 230, 46); head.type = LightType.Spot; head.spotAngle = 74; head.innerSpotAngle = 30; head.transform.localRotation = Quaternion.Euler(4, 90, 0); tail = Lit(cars[3], M(3.9f, 1.4f, 0), new Color(1, .16f, .08f), 5, 8); spark = Lit(cars[1], new Vector3(0, 5.2f, 0), new Color(.65f, .80f, 1), 0, 12);
            smoke = EventRunner.Spray(cars[0], "Dym z kominow", Vector3.zero, new Color(.42f, .40f, .38f, .34f), 0, 3.2f, 1.1f, 1.2f, -.03f, new Vector3(.3f, .1f, .5f), true, 0); smoke.transform.localPosition = M(.1f, 3.95f, .47f); smoke.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            sparks = EventRunner.Spray(cars[1], "Iskry z pantografu", Vector3.zero, new Color(.85f, .92f, 1, 1), 0, .5f, .05f, 3.4f, .9f, new Vector3(.2f, .1f, 1.2f), true, 1); sparks.transform.localPosition = new Vector3(0, 5.2f, 0);
        }
        void Wall(Transform c, float a, float b, int z) { if (b - a > .05f) Box(c, (a + b) / 2, 2.1f, z * 1.36f, b - a, 2.5f, .16f); }
        Light Lit(Transform p, Vector3 at, Color c, float i, float r) { var l = new GameObject("Swiatlo").AddComponent<Light>(); l.transform.SetParent(p, false); l.transform.localPosition = at; l.type = LightType.Point; l.color = c; l.intensity = i; l.range = r; l.shadows = LightShadows.None; return l; }

        // ---------- ustawianie ----------
        /// Miejsce postoju (srodek pierwszego wagonu na torze) i kierunek jazdy
        void Rail(Vector3 o, Vector3 d) { origin = o; dir = d; transform.rotation = Quaternion.LookRotation(Vector3.Cross(d, Vector3.up), Vector3.up); Place(); }
        void Place() { transform.position = origin + dir * s; }
        /// Pociag stoi w lobby po tej stronie, po ktorej jest peron
        public void Park(Vector3 track, Vector3 d, bool open) { inCave = false; side = -1; s = 0; v = 0; float mid = (Rear - Nose) / 2; Rail(track + d * mid, d); mouthFront = Lobby.Mouth - mid; mouthBack = -Lobby.Mouth - mid; foreach (var q in all) q.use = q.side == side; doors = open ? 1 : 0; raiseTo = 1; Pose(true); }
        /// Pociag na stacji w jaskini
        public void Station(World w, bool arriving)
        {
            var c = w.cave; inCave = true; side = Vector3.Dot(Vector3.Cross(Vector3.up, c.railF), c.railD) > 0 ? -1 : 1; mouthBack = -(c.railB - World.Buffer) - c.railA; mouthFront = 99; s = arriving ? mouthBack - Nose - 22 : 0; v = 0; Rail(w.TrainStop, c.railF); foreach (var q in all) q.use = q.side == side && q.x > mouthBack + 1.4f; doors = arriving ? 0 : 1; raiseTo = .30f; stage = arriving ? Stage.Arriving : Stage.Open; hasGoal = false; Show(true); Pose(true);
        }
        public void Show(bool on) { body.gameObject.SetActive(on); }
        public void Away() { Drop(); stage = Stage.Away; hasGoal = false; job = null; Park(Lobby.Track, Lobby.Dir, false); Show(false); }

        // ---------- zamawianie ----------
        /// Zamowienie z terminala. Jaskinia zaczyna sie liczyc od razu, zeby ekran wczytywania byl krotki.
        public void Order(CaveType t)
        {
            // network mode: the host decides and every machine hears about it through the timetable
            if (game.Net) { var l = Line; if (l != null) l.Order((int)t); return; }
            if (stage != Stage.Away && stage != Stage.Open) return; goal = t; hasGoal = true; seed = Random.Range(1, 99999); int sd = seed; job = Task.Run(() => Cave.Make(t, sd)); inside = 0;
            if (stage == Stage.Away) { stage = Stage.Ordered; timer = Wait; }
        }
        /// Network mode: only some caves sell tickets
        public bool CanOrder(CaveType t) { if (!game.Net) return true; var l = Line; return l != null && l.CanOrder((int)t); }
        /// Sekundy od startu z tunelu do zatrzymania na peronie
        static float Approach { get { float b = Top * Top / (2 * Brake); return (RunUp - b) / Top + Top / Brake; } }
        public string Status
        {
            get
            {
                string n = hasGoal ? CaveSpec.Get(goal).title : ""; if (stage == Stage.Ordered || stage == Stage.Coming) return "Train to " + n + " arrives in " + Mathf.CeilToInt(Mathf.Max(0, timer)) + " s";
                if (stage == Stage.Open && hasGoal && !inCave) return (Aboard ? "Doors closing in " : "All aboard! Leaving in ") + Mathf.CeilToInt(Mathf.Max(0, BoardTime - inside)) + " s";
                if (game.Net && inCave && stage == Stage.Open) { float left = Left; if (left > 0 && left <= 60) return "The train leaves in " + Mathf.CeilToInt(left) + " s"; }
                return null;
            }
        }
        /// Czy gracz stoi w srodku wagonu (nie w drzwiach)
        public bool Aboard { get { return Inside(game.player.transform.position); } }
        /// Czy punkt lezy w srodku wagonow
        public bool Inside(Vector3 at) { var p = Local(at); return p.y > .7f && p.y < 4 && Mathf.Abs(p.z) < 1.42f && p.x < 3.4f && p.x > -Step * 3 - 3.4f; }
        Vector3 Local(Vector3 p) { return transform.InverseTransformPoint(p); }
        /// Network mode: seconds until the doors close in the cave, 0 without a shift clock
        static float Left { get { var d = GameServices.Day; return d != null ? d.SecondsLeft : 0; } }
        public string Hint(Vector3 p, out System.Action act)
        {
            act = null; if (stage != Stage.Open || !inCave || !lever || (p + Vector3.up * 1.3f - lever.position).magnitude > 1.9f) return null;
            // network mode: the train keeps to the shift clock, so the lever only tells the time
            if (game.Net) { int left = Mathf.CeilToInt(Left); return "The train leaves in " + left / 60 + ":" + (left % 60).ToString("00"); }
            act = () => { leverT = 1; inside = Board; hasGoal = true; }; return "[E] Pull the lever: back to the lobby";
        }

        // ---------- jazda ----------
        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f); if (game.Net) { Timetable(dt); return; } if (stage == Stage.Loading) return; var pl = game.player; float acc = 0; bool ab = body.gameObject.activeSelf && Aboard;
            if (stage == Stage.Ordered || stage == Stage.Coming) timer -= dt;
            switch (stage)
            {
                case Stage.Ordered: if (timer <= Approach) { stage = Stage.Coming; s = -RunUp; v = Top; doors = 0; Show(true); Pose(true); } break;
                case Stage.Coming: case Stage.Arriving:
                    float w = Mathf.Min(Top, Mathf.Sqrt(2 * Brake * Mathf.Max(0, -s)) + .05f); acc = (w - v) / Mathf.Max(dt, .001f); v = w; s += v * dt; if (s >= -.004f) { s = 0; v = 0; stage = Stage.Open; inside = 0; swingV += 1.1f; pl.shake = Mathf.Max(pl.shake, ab ? .28f : .1f); } break;
                case Stage.Open:
                    doors = Mathf.MoveTowards(doors, 1, dt / 1.1f); bool leverPulled = inCave && hasGoal; inside = hasGoal ? inside + dt : 0; if (leverPulled) inside = Board; if (inside >= Board) { if (!ab) Pull(pl); stage = Stage.Closing; blink = 0; } break;
                case Stage.Closing:
                    // drzwi sie zamykaja; kto w ostatniej chwili wyskoczy, wraca do srodka
                    if (!ab && doors > .02f) Pull(pl); doors = Mathf.MoveTowards(doors, 0, dt / 1.5f); if (doors <= 0) { ride += dt; if (ride > .7f) { ride = 0; stage = Stage.Leaving; Board_(pl); } } break;
                case Stage.Leaving:
                    acc = 1.5f; float g = inCave ? -1 : 1; v = Mathf.MoveTowards(v, g * Top, acc * dt); s += v * dt; float at = Local(pl.transform.position).x + s; bool deep = inCave ? at < mouthBack - 1 : at > mouthFront + 1; ride = deep ? ride + dt : 0; game.fade = Mathf.Clamp01((ride - 2.6f) / .8f); if (ride > 3.5f) { stage = Stage.Loading; ride = 0; game.Travel(job, seed); } acc *= g; break;
            }
            Place(); Pose(false); Anim(dt, acc, ab); if (stage == Stage.Arriving) Board_(pl); else if (stage == Stage.Open && !ab) Drop(); else if (stage == Stage.Open && ab) Board_(pl);
            if (Mathf.Abs(v) > 1.5f && !ab && body.gameObject.activeSelf) { var p = Local(pl.transform.position); if (p.x < Nose + .2f && p.x > -Rear && Mathf.Abs(p.z) < 1.7f && p.y > -.8f && p.y < 4) { game.Faint("You met the train. The train won."); return; } }
            Physics.SyncTransforms();
        }
        // ---------- network mode ----------
        const float Pace = 1.5f, Home = 45;
        /// The host's timetable (ITrain) says which stage the run is in and when it began. The place on the rail is worked out from the time that has passed, so every machine sees the same train. Doors, pulling in and the fade to black stay on this machine.
        void Timetable(float dt)
        {
            var line = Line; var pl = game.player; if (game.busy) return; float acc = 0; bool live = game.Alive;
            var want = line != null ? line.Stage : TrainStage.Away; bool toCave = line != null && line.ToCave; float e = line != null ? Mathf.Max(0, (float)(line.Now - line.StageStart)) : 0;
            // where the crew is by the timetable; while this machine still stands in the other place, Game swaps the world first
            bool cave = toCave ? want >= TrainStage.Loading : want == TrainStage.Closing || want == TrainStage.Leaving;
            if (want == TrainStage.Loading) { stage = Stage.Loading; return; } if (cave != (bool)game.world) return;
            if (want == TrainStage.Away) { if (stage != Stage.Away) Away(); return; }
            if (!cave && inCave) { Drop(); Park(Lobby.Track, Lobby.Dir, false); }
            bool ab = body.gameObject.activeSelf && live && Aboard;
            switch (want)
            {
                case TrainStage.Coming:
                    Ticket(line); timer = line.WaitSeconds - e;
                    if (timer > Approach) { if (stage != Stage.Ordered) { Drop(); Park(Lobby.Track, Lobby.Dir, false); Show(false); stage = Stage.Ordered; } return; }
                    if (stage != Stage.Coming) { if (stage != Stage.Ordered) { Drop(); Park(Lobby.Track, Lobby.Dir, false); } stage = Stage.Coming; doors = 0; Show(true); Pose(true); }
                    Roll(RunUp, Approach - timer); break;
                case TrainStage.Boarding: case TrainStage.Waiting:
                    if (want == TrainStage.Boarding) { Ticket(line); inside = e; } else { hasGoal = false; inside = 0; }
                    if (stage != Stage.Open) { if (!body.gameObject.activeSelf) { Show(true); Pose(true); } if (stage == Stage.Coming || stage == Stage.Arriving) { swingV += 1.1f; pl.shake = Mathf.Max(pl.shake, ab ? .28f : .1f); } stage = Stage.Open; }
                    s = 0; v = 0; doors = Mathf.MoveTowards(doors, 1, dt / 1.1f); if (ab) Board_(pl); else Drop(); break;
                case TrainStage.Closing:
                    // lobby: who is late is pulled in, as in the solo game. Cave: only somebody standing in a doorway is, the others stay behind
                    if (stage != Stage.Closing) { stage = Stage.Closing; blink = 0; if (!toCave) leverT = 1; if (live && !ab && (toCave || Doorway(pl))) { Pull(pl); ab = true; } }
                    else if (toCave && live && !ab && doors > .02f) { Pull(pl); ab = true; }
                    s = 0; v = 0; doors = Mathf.MoveTowards(doors, 0, dt / 1.5f); if (ab) Board_(pl); else Drop(); break;
                case TrainStage.Leaving:
                    if (stage != Stage.Leaving) { stage = Stage.Leaving; ride = 0; doors = 0; if (toCave && live && !ab) { Pull(pl); ab = true; } if (ab) Board_(pl); else Drop(); }
                    float g = toCave ? 1 : -1, t1 = Top / Pace; v = g * Mathf.Min(Top, Pace * e); s = g * (e < t1 ? .5f * Pace * e * e : .5f * Pace * t1 * t1 + Top * (e - t1)); acc = g * Pace;
                    if (ab) { float at = Local(pl.transform.position).x + s; bool deep = toCave ? at > mouthFront + 1 : at < mouthBack - 1; ride = deep ? ride + dt : 0; }
                    // black before the world is swapped: for a rider once it is deep in the tunnel, for everybody at the end
                    game.fade = Mathf.Max(ab ? Mathf.Clamp01((ride - 2.6f) / .8f) : 0, Mathf.Clamp01((e - (Seconds(TrainStage.Leaving) - .9f)) / .8f)); break;
                case TrainStage.Arriving:
                    if (stage != Stage.Arriving) { stage = Stage.Arriving; doors = 0; Show(true); Pose(true); if (ab) Board_(pl); else Drop(); }
                    Roll(cave ? Nose + 22 - mouthBack : Home, e); break;
            }
            Place(); Pose(false); Anim(dt, acc, ab);
            if (Mathf.Abs(v) > 1.5f && !ab && live) { var p = Local(pl.transform.position); if (p.x < Nose + .2f && p.x > -Rear && Mathf.Abs(p.z) < 1.7f && p.y > -.8f && p.y < 4) { game.Rescue("You met the train. The train won."); return; } }
            Physics.SyncTransforms();
        }
        /// Coming to a stop at s = 0: full speed first, then braking. d = metres to go at the start, t = seconds since then
        void Roll(float d, float t)
        {
            float b = Top * Top / (2 * Brake); if (d > b) { float cruise = (d - b) / Top; if (t < cruise) { s = -d + Top * t; v = Top; return; } t -= cruise; d = b; }
            float v0 = Mathf.Sqrt(2 * Brake * d); if (t >= v0 / Brake) { s = 0; v = 0; return; } v = v0 - Brake * t; s = -d + v0 * t - .5f * Brake * t * t;
        }
        static float RollSeconds(float d) { float b = Top * Top / (2 * Brake); return d > b ? (d - b) / Top + Top / Brake : Mathf.Sqrt(2 * d / Brake); }
        /// How long the train needs for a stage on the rail it stands on; the host's timetable asks. Leaving lasts until the last rider has been in the dark tunnel for a moment, as in the solo ride.
        public float Seconds(TrainStage st)
        {
            if (st == TrainStage.Closing) return 1.5f + .7f; if (st == TrainStage.Arriving) return RollSeconds(inCave ? Nose + 22 - mouthBack : Home); if (st != TrainStage.Leaving) return 0;
            float far = 0; bool any = false; var all_ = PlayerRegistry.All; for (int i = 0; i < all_.Count; i++) { var o = all_[i]; if (!o.IsAlive || !o.Body || !Inside(o.Body.position)) continue; var q = Local(o.Body.position); float need = inCave ? q.x - (mouthBack - 1) : mouthFront + 1 - q.x; far = any ? Mathf.Max(far, need) : need; any = true; }
            if (!any) far = inCave ? 3.4f - (mouthBack - 1) : mouthFront + 1; far = Mathf.Max(0, far); float t1 = Top / Pace, d1 = .5f * Pace * t1 * t1; return (far < d1 ? Mathf.Sqrt(2 * far / Pace) : t1 + (far - d1) / Top) + 3.5f;
        }
        /// The cave the train is heading for is counted in the background from the moment of the order, so the loading screen stays short
        public Task<Cave> Job(CaveType t, int sd) { if (job == null || seed != sd || jobType != t) { seed = sd; jobType = t; job = Task.Run(() => Cave.Make(t, sd)); } return job; }
        void Ticket(ITrain line) { goal = (CaveType)line.CaveType; hasGoal = true; Job(goal, line.Seed); }
        /// Does the player stand on a door step, half in and half out
        bool Doorway(Player p) { var q = Local(p.transform.position); if (q.y < .5f || q.y > 4 || Mathf.Abs(q.z) > 2.05f) return false; foreach (var d in all) if (d.use && Mathf.Abs(d.x - q.x) < 1) return true; return false; }

        /// Przenosi spoznialskiego do wagonu: na srodek przejscia, najblizej drzwi, przy ktorych stoi
        void Pull(Player p)
        {
            float x = Local(p.transform.position).x, best = -1e9f; foreach (var d in all) if (d.use && Mathf.Abs(d.x - x) < Mathf.Abs(best - x)) best = d.x; if (best < -1e8f) best = -Step; game.fade = .85f; if (game.Net) game.CloseScreens(); p.Carry(transform.TransformPoint(new Vector3(best, Deck + .06f, 0)), 0); p.Settle(); Board_(p); game.Note("Too slow. The crew pulled you in.", 3);
        }
        /// Gracz jedzie razem z wagonem
        void Board_(Player p) { if (p.Mount != transform) p.Ride(transform); }
        void Drop() { var p = game.player; if (p && p.Mount == transform) p.Ride(null); }
        /// Przenosi pociag z graczem w srodku na inny tor. Gracz zostaje w tym samym miejscu wagonu.
        public void Move(System.Action place, bool ride = true) { var p = game.player; var l = Local(p.transform.position); float a = transform.eulerAngles.y; Drop(); place(); if (ride) { p.Carry(transform.TransformPoint(l), Mathf.DeltaAngle(a, transform.eulerAngles.y)); Board_(p); } game.fade = 1; }
        public void Return() { Park(Lobby.Track, Lobby.Dir, false); s = -45; v = 8; stage = Stage.Arriving; hasGoal = false; Show(true); Place(); }

        // ---------- animacje ----------
        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }
        void Pose(bool now)
        {
            foreach (var d in all)
            {
                float want = d.use ? doors : 0; if (!now && Mathf.Abs(want - d.open) < 1e-5f && !d.use) continue; d.open = want; float a = Ease(want / .22f) * .13f, b = Ease((want - .18f) / .82f) * .62f * SX; d.l.localPosition = d.l0 + new Vector3(-b, 0, a); d.r.localPosition = d.r0 + new Vector3(b, 0, a); d.step.localPosition = d.s0 + new Vector3(0, 0, .40f * (1 - Ease(want / .5f))); d.wall.enabled = want < .55f;
            }
            Place();
        }
        void Anim(float dt, float acc, bool ab)
        {
            if (!body.gameObject.activeSelf) return; float t = Time.time, sp = Mathf.Abs(v); bool go = stage == Stage.Leaving || stage == Stage.Arriving || stage == Stage.Coming;
            for (int i = 0; i < wheels.Count; i++) wheels[i].localRotation = Quaternion.Euler(0, 0, -(i / 4 == 3 ? -1 : 1) * s / .41f * Mathf.Rad2Deg);
            // nadwozie kolysze sie na resorach, uchwyty bujaja sie z opoznieniem
            sway += sp * dt; float k = Mathf.Clamp01(sp / 7); for (int i = 0; i < cars.Count; i++) { float ph = sway * .55f - i * 1.3f; cars[i].localRotation = Quaternion.Euler(Mathf.Sin(ph) * .55f * k, i == 3 ? 180 : 0, Mathf.Sin(ph * .71f + 1) * .16f * k); cars[i].localPosition = new Vector3(-Step * i, Mathf.Sin(ph * 2.3f) * .010f * k, 0); }
            float pull = Mathf.Sin(sway * .55f) * 5.5f * k + (Mathf.PerlinNoise(t * 1.1f, 3) - .5f) * 3 * k; swingV += ((pull - swing) * 22 - swingV * 2.2f) * dt; swing += swingV * dt; for (int i = 0; i < straps.Count; i++) straps[i].localRotation = Quaternion.Euler(swing + Mathf.Sin(t * 2.1f + i) * (.5f + 1.5f * k), 0, 0);
            if (ab && sp > .5f) game.player.shake = Mathf.Max(game.player.shake, .07f + .07f * k);
            // drzwi: czerwone lampki mrugaja, kiedy drzwi sie zamykaja
            blink += dt; bool lamp = stage == Stage.Closing ? Mathf.Repeat(blink, .3f) < .15f : stage == Stage.Open && Mathf.Repeat(blink, 1.2f) < .8f; foreach (var d in all) d.lit.sharedMaterial = d.use && lamp ? Props.mat : Props.matOff;
            // pantograf sklada sie przed tunelem
            float nose = s + 0; bool low = inCave || (stage != Stage.Open && stage != Stage.Closing) && (nose > mouthFront - 12 || nose < -8); raise = Mathf.MoveTowards(raise, low ? inCave && stage == Stage.Open ? raiseTo : .15f : raiseTo, dt * .8f); panto.localScale = new Vector3(1, raise * (1 + .02f * Mathf.Sin(t * 31) * k), 1);
            // przy ruszaniu przygasa prad
            bool dip = stage == Stage.Leaving && sp < 5 && Mathf.PerlinNoise(t * 9, 7) > .56f || go && Mathf.PerlinNoise(t * 2.2f, 1) > .86f; power = Mathf.MoveTowards(power, dip ? .15f : 1, dt * 14); foreach (var l in inner) l.intensity = 5 * power; head.enabled = go; tail.intensity = 4 + Mathf.Sin(t * 5) * 1.5f;
            float zap = go && raise > .1f && Mathf.PerlinNoise(t * 7, 5) > .70f ? 1 : 0; spark.intensity = zap * Random.Range(4f, 22f); spark.transform.localPosition = new Vector3(0, Up(3.9f) + 1.9f * raise, 0); sparks.transform.localPosition = spark.transform.localPosition; var e = sparks.emission; e.rateOverTime = zap * 90; var f = smoke.emission; f.rateOverTime = stage == Stage.Open ? 5 : stage == Stage.Leaving && sp < 7 ? 26 : 12;
            leverT = Mathf.MoveTowards(leverT, 0, dt * .5f); lever.localRotation = Quaternion.Euler(0, 0, 28 - 62 * Ease(leverT > .8f ? (1 - leverT) * 5 : leverT / .8f));
        }
    }
}
