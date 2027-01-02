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
        /// Uklad pociagu w metrach od srodka pierwszego wagonu: x do przodu, y nad szyna, z w lewo. Modele: Resources/CaveTest/train.bytes (zrodlo w Blenderze: Pociag.blend).
        /// Wagon z kabina ma x od -8.5 do 4.7, za nim jada dwa towarowe po 11.2 m
        const float Deck = 1.07f, Half = 2.25f, Nose = 4.7f, Rear = 32.95f, Cab = 1.5f, Brake = 1.7f, Top = 12, RunUp = 88, Floor0 = -32.6f;
        static readonly float[] CarX = { 0, -15, -27.1f };
        Vector3 origin, dir; public float inside; float mouthBack, mouthFront, ride, sway, calm, blink, power = 1, raise, raiseTo, mist, lamp1; int side = -1; Task<Cave> job; int seed; CaveType jobType; bool packed;
        class Door { public Transform l, r; public MeshRenderer lit; public BoxCollider wall; public float x, w; public int side; public bool use; public float open; public Vector3 l0, r0; }
        readonly List<Door> all = new List<Door>(); readonly List<Transform> wheels = new List<Transform>(), cars = new List<Transform>(); readonly List<Light> inner = new List<Light>(); Transform panto, lever, body, cabDoor; Light head; ParticleSystem sparks; float leverT, cabT; bool cabOpen; BoxCollider cabWall; TrainInside fittings;
        public TrainCargo cargo; public Driver driver; public Vector3 LeverAt { get { return lever ? lever.position : Vector3.zero; } }

        // ---------- budowa ----------
        public static Train Create(Game g)
        {
            Props.Load(); var o = new GameObject("Pociag"); var t = o.AddComponent<Train>(); t.game = g; if (g.Net) Platforms.Set(Platforms.Train, o.transform); var rb = o.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false; rb.interpolation = RigidbodyInterpolation.None; t.Build(); t.cargo = new TrainCargo(t); t.Park(Lobby.Track, Lobby.Dir, false); t.gameObject.SetActive(true); t.Show(false); g.freight = FreightTrain.Create(g); return t;
        }
        /// Czesc modelu razem z szybami (siatka z dopiskiem ~g)
        public static GameObject Part(string n, Transform p, Vector3 at, float yaw = 0)
        {
            var g = Props.Put(n, at, Quaternion.Euler(0, yaw, 0), Vector3.one, p); g.layer = 0; if (Props.mesh.ContainsKey(n + "~g")) { var w = Props.Put(n + "~g", Vector3.zero, Quaternion.identity, Vector3.one, g.transform, false); w.layer = 0; w.GetComponent<MeshRenderer>().sharedMaterial = Props.glass; } return g;
        }
        public static BoxCollider Box(Transform p, float x, float y, float z, float sx, float sy, float sz) { var g = new GameObject("Kolizja"); g.transform.SetParent(p, false); var c = g.AddComponent<BoxCollider>(); c.center = new Vector3(x, y, z); c.size = new Vector3(sx, sy, sz); return c; }
        void Build()
        {
            body = new GameObject("Wagony").transform; body.SetParent(transform, false);
            for (int i = 0; i < CarX.Length; i++)
            {
                bool front = i == 0; var c = new GameObject("Wagon " + (i + 1)).transform; c.SetParent(body, false); c.localPosition = new Vector3(CarX[i], 0, 0); cars.Add(c); Part(front ? "t2_front" : "t2_cargo", c, Vector3.zero);
                foreach (float b in front ? new[] { -6.2f, 1.9f } : new[] { -3.6f, 3.6f }) for (int d = -1; d <= 1; d += 2) wheels.Add(Part("t2_wheel", c, new Vector3(b + d * .72f, .46f, 0)).transform);
                // kolizje: podloga, dach i sciany z przerwami na drzwi. Nadproza zaczynaja sie dopiero na 3.6 m (model ma 3.07), bo CharacterController
                // przy kazdym kroku sprawdza miejsce o stepOffset (0.5 m) wyzej i pod nizsza belka gracz stawal w drzwiach
                float x0 = front ? -8.5f : -5.6f, x1 = front ? 4.2f : 5.6f, m = (x0 + x1) / 2, L = x1 - x0, w = front ? 1.7f : 3.2f; Box(c, m, .97f, 0, L, .2f, 4.4f); Box(c, m, 4.12f, 0, L, .12f, 4.4f); var ds = front ? new[] { -6f, -1.6f } : new[] { 0f };
                for (int z = -1; z <= 1; z += 2) { float a = x0; foreach (float d in ds) { Wall(c, a, d - w / 2, z); a = d + w / 2; Box(c, d, 3.83f, z * 2.2f, w, .46f, .16f); } Wall(c, a, x1, z); End(c, x0 + .05f, z); if (!front) End(c, x1 - .05f, z); }
                Box(c, x0 + .05f, 3.87f, 0, .12f, .5f, 1.8f); if (!front) Box(c, x1 - .05f, 3.87f, 0, .12f, .5f, 1.8f);
                if (front)
                {
                    // kabina: sciana z drzwiami na srodku, pulpit i czolo
                    for (int z = -1; z <= 1; z += 2) Box(c, Cab, 2.5f, z * 1.36f, .12f, 3, 1.74f); Box(c, Cab, 3.83f, 0, .12f, .46f, 1); Box(c, 3.32f, 1.55f, 0, .72f, 1, 3.2f); Box(c, 4.28f, 2.5f, 0, .86f, 3.2f, 4.4f);
                    cabDoor = Part("t2_cabdoor", c, new Vector3(Cab, Deck, -.45f)).transform; cabWall = Box(c, Cab, 2.35f, 0, .08f, 2.5f, .9f);
                    Part("tr_lbox", c, new Vector3(Cab - .10f, 1.80f, -1.33f)); lever = Part("tr_lever", c, new Vector3(Cab - .13f, 1.83f, -1.33f)).transform; driver = Driver.Create(this, c, new Vector3(2.62f, Deck, .95f));
                    head = Lit(c, new Vector3(4.6f, 1.5f, 0), new Color(1, .90f, .70f), 230, 46); head.type = LightType.Spot; head.spotAngle = 74; head.innerSpotAngle = 30; head.transform.localRotation = Quaternion.Euler(4, 90, 0); head.enabled = false;
                }
                if (i == CarX.Length - 1) { Part("t2_tail", c, new Vector3(x0, 0, 0)); Box(c, x0 - .085f, 2.2f, 0, .31f, 2.4f, 1.8f); }
                else { float j = (CarX[i] + x0 + CarX[i + 1] + 5.6f) / 2; Part("t2_bellow", body, new Vector3(j, 0, 0)); Box(body, j, .97f, 0, 1.1f, .2f, 2); for (int z = -1; z <= 1; z += 2) Box(body, j, 2.2f, z * 1.04f, 1.1f, 2.6f, .14f); Box(body, j, 3.70f, 0, 1.1f, .14f, 2); }
                foreach (float d in ds) for (int z = -1; z <= 1; z += 2)
                    {
                        // z = -1 to prawa strona pociagu; skrzydla najpierw odsuwaja sie na zewnatrz, potem jada w boki
                        string n = front ? "t2_leaf" : "t2_wide"; var h = new GameObject("Drzwi").transform; h.SetParent(c, false); h.localPosition = new Vector3(d, Deck, z * 2.21f); h.localRotation = Quaternion.Euler(0, z < 0 ? 0 : 180, 0); var o = new Door { x = CarX[i] + d, w = w, side = z, l0 = new Vector3(-w / 4, 0, 0), r0 = new Vector3(w / 4, 0, 0) };
                        o.l = Part(n + "L", h, o.l0).transform; o.r = Part(n + "R", h, o.r0).transform; o.lit = Part("t2_dlamp", h, new Vector3(0, 2.10f, -.09f)).GetComponent<MeshRenderer>(); o.wall = Box(h, 0, 1.28f, 0, w, 2.56f, .16f); all.Add(o);
                    }
                // jedno swiatlo na wagon, bez cieni: ma dzialac tez na slabych komputerach
                inner.Add(Lit(c, new Vector3(front ? -3.2f : 0, 3.3f, 0), new Color(1, .70f, .42f), 9, 9.5f));
            }
            fittings = TrainInside.Create(this, cars);
            panto = Part("tr_panto", cars[1], new Vector3(0, 4.28f, 0)).transform;
            sparks = EventRunner.Spray(cars[1], "Iskry z pantografu", Vector3.zero, new Color(.85f, .92f, 1, 1), 0, .5f, .05f, 3.4f, .9f, new Vector3(.2f, .1f, 1.2f), true, 1); sparks.transform.localPosition = new Vector3(0, 5.2f, 0);
        }
        static void Wall(Transform c, float a, float b, int z) { if (b - a > .05f) Box(c, (a + b) / 2, 2.5f, z * 2.2f, b - a, 3.1f, .16f); }
        static void End(Transform c, float x, int z) { Box(c, x, 2.5f, z * 1.55f, .12f, 3.1f, 1.4f); }
        static Light Lit(Transform p, Vector3 at, Color c, float i, float r) { var l = new GameObject("Swiatlo").AddComponent<Light>(); l.transform.SetParent(p, false); l.transform.localPosition = at; l.type = LightType.Point; l.color = c; l.intensity = i; l.range = r; l.shadows = LightShadows.None; return l; }

        // ---------- ustawianie ----------
        /// Miejsce postoju (srodek pierwszego wagonu na torze) i kierunek jazdy
        void Rail(Vector3 o, Vector3 d) { origin = o; dir = d; transform.rotation = Quaternion.LookRotation(Vector3.Cross(d, Vector3.up), Vector3.up); Place(); }
        void Place() { transform.position = origin + dir * s; if (body.gameObject.activeSelf) Look.Dry(transform.position, dir, Floor0 - .15f, 4.3f); }
        /// Pociag stoi w lobby po tej stronie, po ktorej jest peron
        public void Park(Vector3 track, Vector3 d, bool open) { inCave = false; side = -1; s = 0; v = 0; float mid = (Rear - Nose) / 2; Rail(track + d * mid, d); mouthFront = Lobby.Mouth - mid; mouthBack = -Lobby.Mouth - mid; foreach (var q in all) q.use = q.side == side; doors = open ? 1 : 0; raiseTo = 1; cabOpen = false; cabT = 0; Pose(true); }
        /// Pociag na stacji w jaskini
        public void Station(World w, bool arriving)
        {
            var c = w.cave; inCave = true; side = Vector3.Dot(Vector3.Cross(Vector3.up, c.railF), c.railD) > 0 ? -1 : 1; mouthBack = -(c.railB - World.Buffer) - c.railA; mouthFront = 99; s = arriving ? mouthBack - Nose - 22 : 0; v = 0; Rail(w.TrainStop, c.railF); foreach (var q in all) q.use = q.side == side && q.x > mouthBack + 1.4f; doors = arriving ? 0 : 1; raiseTo = .30f; stage = arriving ? Stage.Arriving : Stage.Open; hasGoal = false; Show(true); Pose(true);
        }
        public void Show(bool on) { body.gameObject.SetActive(on); if (!on) Look.Dry(Vector3.zero, Vector3.right, 0, 0); }
        void OnDestroy() { Look.Dry(Vector3.zero, Vector3.right, 0, 0); }
        public void Away() { Drop(); packed = false; cargo.Clear(); stage = Stage.Away; hasGoal = false; job = null; Park(Lobby.Track, Lobby.Dir, false); Show(false); }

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
        /// The day from which on the train goes there, 0 = never
        public int OpensOn(CaveType t) { if (!game.Net) return 1; var l = Line; return l != null ? l.OpensOn((int)t) : 0; }
        /// Network mode: dollars for one ride, and what this player can pay with right now
        public int Fare(CaveType t) { var l = Line; return game.Net && l != null ? l.FareTo((int)t) : 0; }
        public int Cash { get { var l = Line; return game.Net && l != null ? l.CashAtHand : 0; } }
        public bool CanPay(CaveType t) { int f = Fare(t); return f == 0 || Cash >= f; }
        public static string Price(int fare) { return fare > 0 ? "$" + fare : "FREE"; }
        public static string Opens(int day) { return day > 0 ? "OPENS ON DAY " + day : "NO TRAINS YET"; }
        /// Klakson: prosba do odtwarzacza dzwiekow. Bez niego (sama scena CaveTest) jest cicho.
        public void Horn() { MineYourBusiness.Core.LocalSounds.Play(MineYourBusiness.Core.SoundId.TrainHorn, transform.position); }
        /// Sekundy od startu z tunelu do zatrzymania na peronie
        static float Approach { get { float b = Top * Top / (2 * Brake); return (RunUp - b) / Top + Top / Brake; } }
        public string Status
        {
            get
            {
                string n = hasGoal ? CaveSpec.Get(goal).title : ""; if (stage == Stage.Ordered || stage == Stage.Coming) return "Train to " + n + " arrives in " + Mathf.CeilToInt(Mathf.Max(0, timer)) + " s";
                if (stage == Stage.Open && hasGoal && !inCave) return (Aboard ? "Doors closing in " : "All aboard! Leaving in ") + Mathf.CeilToInt(Mathf.Max(0, BoardTime - inside)) + " s";
                if (game.Net && inCave && stage == Stage.Open) { float left = Soon; if (left > 0 && left <= 60) return "The train leaves in " + Mathf.CeilToInt(left) + " s"; }
                return null;
            }
        }
        /// Network mode: somebody pulled the lever and the train is about to leave before the shift is over
        static bool Pulled { get { var line = GameServices.Train; return line != null && line.LeverLeft >= 0; } }
        /// Network mode: seconds until the doors close in the cave, by the shift clock or by the lever
        internal static float Soon { get { return Pulled ? Mathf.Min(Left, GameServices.Train.LeverLeft) : Left; } }
        /// Czy gracz stoi w srodku wagonu (nie w drzwiach)
        public bool Aboard { get { return Inside(game.player.transform.position); } }
        /// The nearest place where a thing of that radius leaves the way of the train free. Only along the rails, not above the roof
        public Vector3 Beside(Vector3 at, float radius)
        {
            var p = Local(at); float room = Half + .1f + radius; if (Mathf.Abs(p.z) >= room || p.x > Nose + radius || p.x < -Rear - RunUp || p.y < -3 || p.y > 4) return at;
            p.z = p.z < 0 ? -room : room; return transform.TransformPoint(p);
        }
        /// Czy punkt lezy w srodku wagonow
        public bool Inside(Vector3 at) { var p = Local(at); return p.y > .7f && p.y < 4 && Mathf.Abs(p.z) < Half - .1f && p.x < 4.2f && p.x > Floor0; }
        /// Czy punkt jest w srodku wagonu (na przedmioty)
        public bool Holds(Vector3 p) { var q = Local(p); return body.gameObject.activeSelf && q.y > .9f && q.y < 4.1f && Mathf.Abs(q.z) < Half && q.x < 4.2f && q.x > Floor0; }
        /// Does a thing lie on the step of a door in use, where the closing leaves would push it out. inside = the place next to it in the car, a metre above the floor
        public bool OnStep(Vector3 at, out Vector3 inside)
        {
            inside = at; if (!body.gameObject.activeSelf) return false; var p = Local(at); float z = Mathf.Abs(p.z); if (p.y < .7f || p.y > 3.6f || z < 1.75f || z > 2.5f) return false;
            foreach (var d in all) if (d.use && d.side == (p.z < 0 ? -1 : 1) && Mathf.Abs(d.x - p.x) < d.w / 2 + .05f) { float half = d.w / 2 - .35f; inside = transform.TransformPoint(new Vector3(Mathf.Clamp(p.x, d.x - half, d.x + half), Deck + 1, d.side * 1.4f)); return true; }
            return false;
        }
        Vector3 Local(Vector3 p) { return transform.InverseTransformPoint(p); }
        /// Network mode: seconds until the doors close in the cave, 0 without a shift clock
        internal static float Left { get { var d = GameServices.Day; return d != null ? d.SecondsLeft : 0; } }
        /// The ore backpacks on their hooks. They are handed out in the mine only, one to each player
        public Vector3 PackHooks { get { return cars[0].TransformPoint(TrainInsidePlan.PackSpot); } }
        string Packs(Transform eyes, out System.Action act)
        {
            act = null; if (!game.Net || !body.gameObject.activeSelf || Backpacks.Hanging == 0) return null; var d = PackHooks - eyes.position; if (d.magnitude > 2 || Vector3.Dot(d.normalized, eyes.forward) < .8f) return null;
            var mine = Backpacks.Mine; if (mine == null || !mine.CanTakeBackpack) return null; if (!inCave || stage != Stage.Open) return "Backpacks for ore. Take one at the mine"; act = mine.TakeBackpack; return "[E] Take a backpack";
        }
        public string Hint(Vector3 p, out System.Action act)
        {
            act = null; var c = game.player.cam.transform; if (cabDoor && body.gameObject.activeSelf) { var d = cars[0].TransformPoint(new Vector3(Cab, 2.1f, 0)) - c.position; if (d.magnitude < 1.9f && Vector3.Dot(d.normalized, c.forward) > .75f) { act = () => cabOpen = !cabOpen; return cabOpen ? "[E] Close the cab door" : "[E] Driver's cab"; } }
            string pack = Packs(c, out act); if (pack != null) return pack;
            if (stage != Stage.Open || !inCave || !lever || (p + Vector3.up * 1.3f - lever.position).magnitude > 1.9f) return null;
            // network mode: the lever asks the host, which sends the train only with the whole living crew aboard
            if (game.Net)
            {
                int left = Mathf.CeilToInt(Soon); string when = "The train leaves in " + left / 60 + ":" + (left % 60).ToString("00"); var line = Line; if (line == null) return when;
                // the hooks with the backpacks are right beside it, so E belongs to the lever only while the player looks at it
                bool aims = Vector3.Dot((lever.position - c.position).normalized, c.forward) > .75f;
                if (Pulled) { if (!aims) return when; act = line.PullLever; return "[E] Pull the lever back: the train waits"; }
                if (line.LeverSeconds <= 0 || Left <= line.LeverSeconds) return when;
                int away = line.Outside; if (away > 0) return when + ". To leave sooner, get everybody in (" + away + " outside)";
                if (!aims) return when; act = line.PullLever; return "[E] Pull the lever: leave now (" + left / 60 + ":" + (left % 60).ToString("00") + " left)";
            }
            act = () => { leverT = 1; inside = Board; hasGoal = true; }; return "[E] Pull the lever: back to the lobby";
        }

        // ---------- jazda ----------
        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f); if (game.Net) { Timetable(dt); return; }
            if (stage == Stage.Away) { Dark(); return; } // nic nie jedzie, nic nie liczymy
            if (stage == Stage.Loading) return; var pl = game.player; float acc = 0; bool ab = body.gameObject.activeSelf && Aboard;
            if (stage == Stage.Ordered || stage == Stage.Coming) timer -= dt;
            switch (stage)
            {
                case Stage.Ordered: if (timer <= Approach) { stage = Stage.Coming; s = -RunUp; v = Top; doors = 0; lamp1 = 0; Show(true); Horn(); Pose(true); } break;
                case Stage.Coming: case Stage.Arriving:
                    float w = Mathf.Min(Top, Mathf.Sqrt(2 * Brake * Mathf.Max(0, -s)) + .05f); acc = (w - v) / Mathf.Max(dt, .001f); v = w; s += v * dt; if (s >= -.004f) { s = 0; v = 0; stage = Stage.Open; inside = 0; cargo.Release(); pl.shake = Mathf.Max(pl.shake, ab ? .28f : .1f); } break;
                case Stage.Open:
                    doors = Mathf.MoveTowards(doors, 1, dt / 1.1f); bool leverPulled = inCave && hasGoal; inside = hasGoal ? inside + dt : 0; if (leverPulled) inside = Board; if (inside >= Board) { if (!ab) Pull(pl); stage = Stage.Closing; blink = 0; } break;
                case Stage.Closing:
                    // drzwi sie zamykaja; kto w ostatniej chwili wyskoczy, wraca do srodka
                    if (!ab && doors > .02f) Pull(pl); doors = Mathf.MoveTowards(doors, 0, dt / 1.5f); if (doors <= 0) { ride += dt; if (ride > .7f) { ride = 0; stage = Stage.Leaving; Board_(pl); cargo.Pin(); } } break;
                case Stage.Leaving:
                    acc = 1.5f; float g = inCave ? -1 : 1; v = Mathf.MoveTowards(v, g * Top, acc * dt); s += v * dt; float at = Local(pl.transform.position).x + s; bool deep = inCave ? at < mouthBack - 1 : at > mouthFront + 1; ride = deep ? ride + dt : 0; game.fade = Mathf.Clamp01((ride - 2.6f) / .8f); if (ride > 3.5f) { stage = Stage.Loading; ride = 0; game.Travel(job, seed); } acc *= g; break;
            }
            Place(); Pose(false); Anim(dt, acc, ab); if (stage == Stage.Arriving) Board_(pl); else if (stage == Stage.Open && !ab) Drop(); else if (stage == Stage.Open && ab) Board_(pl);
            if (Mathf.Abs(v) > 1.5f && !ab && body.gameObject.activeSelf) Bump(pl, dt);
            if (Mathf.Abs(v) > 0 || doors > 0 && doors < 1) Physics.SyncTransforms();
        }
        /// Pociagu nie ma: ani mgly w wagonie, ani swiatla reflektorow
        void Dark() { Look.Mist(mist = 0); Look.Beam(Vector3.zero, Color.black); }
        /// Gracz na torach zostaje potracony, a stojacego na krawedzi peronu wagon tylko odsuwa (pociag jest szerszy niz tor)
        void Bump(Player pl, float dt)
        {
            var p = Local(pl.transform.position); float go = Mathf.Sign(v), z = Mathf.Abs(p.z), far = Half + .42f; if (p.x > Nose + (go > 0 ? 2.5f : .3f) || p.x < -Rear - (go < 0 ? 2.5f : .3f) || z > far || p.y < -.9f || p.y > 4) return;
            if (p.y < .5f || z < 1.45f) { if (p.x < Nose + .3f && p.x > -Rear - .3f) game.Struck(dir * (go * Mathf.Clamp(Mathf.Abs(v) * 1.25f, 5, 15)) + transform.forward * (side * 2.5f) + Vector3.up * 3.5f, "You met the train. The train won."); return; }
            if (pl.cc.enabled && !pl.locked) pl.cc.Move(transform.forward * (Mathf.Sign(p.z) * Mathf.Min(far - z, dt * 5)));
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
            if (want == TrainStage.Away) { if (stage != Stage.Away) Away(); Dark(); return; }
            if (!cave && inCave) { Drop(); Park(Lobby.Track, Lobby.Dir, false); }
            bool ab = body.gameObject.activeSelf && live && Aboard;
            switch (want)
            {
                case TrainStage.Coming:
                    Ticket(line); timer = line.WaitSeconds - e;
                    if (timer > Approach) { if (stage != Stage.Ordered) { Drop(); Park(Lobby.Track, Lobby.Dir, false); Show(false); stage = Stage.Ordered; } Dark(); return; }
                    if (stage != Stage.Coming) { if (stage != Stage.Ordered) { Drop(); Park(Lobby.Track, Lobby.Dir, false); } stage = Stage.Coming; doors = 0; lamp1 = 0; Show(true); Horn(); Pose(true); }
                    Roll(RunUp, Approach - timer); break;
                case TrainStage.Boarding: case TrainStage.Waiting:
                    if (want == TrainStage.Boarding) { Ticket(line); inside = e; } else { hasGoal = false; inside = 0; if (pulled != Pulled) { pulled = Pulled; leverT = 1; } }
                    if (stage != Stage.Open) { if (!body.gameObject.activeSelf) { Show(true); Pose(true); } if (stage == Stage.Coming || stage == Stage.Arriving) pl.shake = Mathf.Max(pl.shake, ab ? .28f : .1f); if (packed) { packed = false; cargo.Release(); } stage = Stage.Open; }
                    s = 0; v = 0; doors = Mathf.MoveTowards(doors, 1, dt / 1.1f); if (ab) Board_(pl); else Drop(); break;
                case TrainStage.Closing:
                    // lobby: who is late is pulled in, as in the solo game. Cave: only somebody standing in a doorway is, the others stay behind
                    if (stage != Stage.Closing) { stage = Stage.Closing; blink = 0; if (!toCave && !pulled) leverT = 1; pulled = false; if (live && !ab && (toCave || Doorway(pl))) { Pull(pl); ab = true; } }
                    else if (toCave && live && !ab && doors > .02f) { Pull(pl); ab = true; }
                    s = 0; v = 0; doors = Mathf.MoveTowards(doors, 0, dt / 1.5f); if (ab) Board_(pl); else Drop(); if (doors <= 0) Pack(); break;
                case TrainStage.Leaving:
                    if (stage != Stage.Leaving) { stage = Stage.Leaving; ride = 0; halt = 0; doors = 0; if (toCave && live && !ab) { Pull(pl); ab = true; } if (ab) Board_(pl); else Drop(); Pack(); }
                    // the host hangs while it builds the next place, and until its word arrives the train waits in the dark where the ride ends, instead of rolling on through the rock
                    if (halt <= 0) { float end = Seconds(TrainStage.Leaving); if (e > end) halt = end; } float on = halt > 0 ? halt : e;
                    float g = toCave ? 1 : -1, t1 = Top / Pace; v = halt > 0 ? 0 : g * Mathf.Min(Top, Pace * on); s = g * (on < t1 ? .5f * Pace * on * on : .5f * Pace * t1 * t1 + Top * (on - t1)); acc = halt > 0 ? 0 : g * Pace;
                    if (ab) { float at = Local(pl.transform.position).x + s; bool deep = toCave ? at > mouthFront + 1 : at < mouthBack - 1; ride = deep ? ride + dt : 0; }
                    // black before the world is swapped: for a rider once it is deep in the tunnel, for everybody at the end
                    game.fade = Mathf.Max(ab ? Mathf.Clamp01((ride - 2.6f) / .8f) : 0, Mathf.Clamp01((e - (Seconds(TrainStage.Leaving) - .9f)) / .8f)); break;
                case TrainStage.Arriving:
                    if (stage != Stage.Arriving) { stage = Stage.Arriving; doors = 0; Show(true); Pose(true); if (ab) Board_(pl); else Drop(); }
                    Roll(cave ? Nose + 22 - mouthBack : Home, e); break;
            }
            ab = Hold(pl, want == TrainStage.Leaving || want == TrainStage.Arriving, live, ab);
            Place(); Pose(false); Anim(dt, acc, ab);
            if (Mathf.Abs(v) > 1.5f && !ab && live && body.gameObject.activeSelf) Bump(pl, dt);
            Physics.SyncTransforms();
        }
        /// On the move a rider stays a rider. A teleport or a fall takes a body off the floor of the car, which would then slide away under it, so it is put back on it in the same frame. Whoever slips out of the car all the same is pulled back in.
        bool Hold(Player pl, bool moving, bool live, bool ab)
        {
            if (!moving || !live) { rider = false; return ab; }
            if (ab) { rider = true; Board_(pl); return true; }
            if (!rider || pl.fly || pl.Fallen) return ab;
            Pull(pl, "Mind the tunnel. The crew pulled you back in."); return true;
        }
        bool rider; // was in the car on this ride
        bool pulled; // the lever was pulled, as this machine has shown it
        float halt; // seconds into the ride at which the train stopped to wait for the next place, 0 while it runs
        /// Doors shut: the loose things in the cars ride along, once per run
        void Pack() { if (packed) return; packed = true; cargo.Pin(); }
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
            if (!any) far = inCave ? 4.2f - (mouthBack - 1) : mouthFront + 1; far = Mathf.Max(0, far); float t1 = Top / Pace, d1 = .5f * Pace * t1 * t1; return (far < d1 ? Mathf.Sqrt(2 * far / Pace) : t1 + (far - d1) / Top) + 3.5f;
        }
        /// The cave the train is heading for is counted in the background from the moment of the order, so the loading screen stays short
        public Task<Cave> Job(CaveType t, int sd) { if (job == null || seed != sd || jobType != t) { seed = sd; jobType = t; job = Task.Run(() => Cave.Make(t, sd)); } return job; }
        void Ticket(ITrain line) { goal = (CaveType)line.CaveType; hasGoal = true; Job(goal, line.Seed); }
        /// Does the player stand on a door step, half in and half out
        bool Doorway(Player p) { var q = Local(p.transform.position); if (q.y < .5f || q.y > 4 || Mathf.Abs(q.z) > Half + .4f) return false; foreach (var d in all) if (d.use && Mathf.Abs(d.x - q.x) < d.w / 2) return true; return false; }

        /// Przenosi spoznialskiego do wagonu: na srodek przejscia, najblizej drzwi, przy ktorych stoi
        void Pull(Player p, string note = "Too slow. The crew pulled you in.")
        {
            float x = Local(p.transform.position).x, best = -1e9f; foreach (var d in all) if (d.use && Mathf.Abs(d.x - x) < Mathf.Abs(best - x)) best = d.x; if (best < -1e8f) best = -1.6f; game.fade = .85f; if (game.Net) game.CloseScreens(); p.Carry(transform.TransformPoint(new Vector3(best, Deck + .06f, 0)), 0); p.Settle(); Board_(p); game.Note(note, 3);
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
                float want = d.use ? doors : 0; if (!now && Mathf.Abs(want - d.open) < 1e-5f) continue; d.open = want; float a = Ease(want / .22f) * -.17f, b = Ease((want - .18f) / .82f) * d.w * .47f; d.l.localPosition = d.l0 + new Vector3(-b, 0, a); d.r.localPosition = d.r0 + new Vector3(b, 0, a); d.wall.enabled = want < .55f;
            }
            Place();
        }
        void Anim(float dt, float acc, bool ab)
        {
            if (!body.gameObject.activeSelf) return; float t = Time.time, sp = Mathf.Abs(v); bool go = stage == Stage.Leaving || stage == Stage.Arriving || stage == Stage.Coming;
            if (sp > 0) for (int i = 0; i < wheels.Count; i++) wheels[i].localRotation = Quaternion.Euler(0, 0, -s / .46f * Mathf.Rad2Deg);
            // nadwozie lekko kolysze sie na resorach. Whoever rides inside stands on the train itself and not on the rocking cars, so for him walls, floor and passages would shake and slip against each other: then the cars keep almost still, and only what hangs in them swings
            sway += sp * dt; float k = Mathf.Clamp01(sp / 7); calm = Mathf.MoveTowards(calm, ab ? 1 : 0, dt * 1.5f); float rock = k * Mathf.Lerp(1, .1f, calm); for (int i = 0; i < cars.Count; i++) { float ph = sway * .55f - i * 1.3f; cars[i].localRotation = Quaternion.Euler(Mathf.Sin(ph) * .40f * rock, 0, Mathf.Sin(ph * .71f + 1) * .10f * rock); cars[i].localPosition = new Vector3(CarX[i], Mathf.Sin(ph * 2.3f) * .010f * rock, 0); }
            // drzwi kabiny otwieraja sie do srodka kabiny; w ruchu nie blokuja gracza
            cabT = Mathf.MoveTowards(cabT, cabOpen ? 1 : 0, dt * 2.2f); if (cabDoor) { cabDoor.localRotation = Quaternion.Euler(0, 96 * Ease(cabT), 0); cabWall.enabled = cabT < .15f; }
            if (ab && sp > .5f) game.player.shake = Mathf.Max(game.player.shake, .07f + .07f * k);
            // drzwi: czerwone lampki mrugaja, kiedy drzwi sie zamykaja
            blink += dt; bool lamp = stage == Stage.Closing ? Mathf.Repeat(blink, .3f) < .15f : stage == Stage.Open && Mathf.Repeat(blink, 1.2f) < .8f; foreach (var d in all) d.lit.sharedMaterial = d.use && lamp ? Props.mat : Props.matOff;
            // pantograf sklada sie przed tunelem
            float nose = s + 0; bool low = inCave || (stage != Stage.Open && stage != Stage.Closing) && (nose > mouthFront - 12 || nose < -8); raise = Mathf.MoveTowards(raise, low ? inCave && stage == Stage.Open ? raiseTo : .15f : raiseTo, dt * .8f); panto.localScale = new Vector3(1, raise * (1 + .02f * Mathf.Sin(t * 31) * k), 1);
            // przy ruszaniu przygasa prad
            bool dip = stage == Stage.Leaving && sp < 5 && Mathf.PerlinNoise(t * 9, 7) > .56f || go && Mathf.PerlinNoise(t * 2.2f, 1) > .86f; power = Mathf.MoveTowards(power, dip ? .15f : 1, dt * 14); foreach (var l in inner) l.intensity = 9 * power; fittings.Tick(dt, power);
            // reflektory rozjasniaja mgle, zanim widac sam pociag; swiatlo narasta, wiec nic nie zapala sie nagle
            lamp1 = Mathf.MoveTowards(lamp1, go ? 1 : 0, dt * .8f); head.enabled = lamp1 > .01f; head.intensity = 230 * lamp1; Look.Beam(cars[0].TransformPoint(new Vector3(4.6f, 1.6f, 0)), new Color(1.1f, .92f, .66f) * (ab ? 0 : lamp1)); mist = Mathf.MoveTowards(mist, ab ? 1 : 0, dt); Look.Mist(mist);
            float zap = go && raise > .1f && Mathf.PerlinNoise(t * 7, 5) > .70f ? 1 : 0; sparks.transform.localPosition = new Vector3(0, 4.3f + 1.9f * raise, 0); var e = sparks.emission; e.rateOverTime = zap * 90;
            leverT = Mathf.MoveTowards(leverT, 0, dt * .5f); lever.localRotation = Quaternion.Euler(0, 0, 28 - 62 * Ease(leverT > .8f ? (1 - leverT) * 5 : leverT / .8f));
        }
    }
}
