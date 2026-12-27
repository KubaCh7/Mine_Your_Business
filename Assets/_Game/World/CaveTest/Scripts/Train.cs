using System.Collections.Generic;
using System.Threading.Tasks;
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
        /// Uklad pociagu w metrach od srodka pierwszego wagonu: x do przodu, y nad szyna, z w lewo. Modele: Resources/CaveTest/train.bytes (zrodlo w Blenderze: Pociag.blend).
        /// Wagon z kabina ma x od -8.5 do 4.7, za nim jada dwa towarowe po 11.2 m
        const float Deck = 1.07f, Half = 2.25f, Nose = 4.7f, Rear = 32.95f, Cab = 1.5f, Brake = 1.7f, Top = 12, RunUp = 88, Floor0 = -32.6f;
        static readonly float[] CarX = { 0, -15, -27.1f };
        Vector3 origin, dir; public float inside; float mouthBack, mouthFront, ride, sway, blink, power = 1, raise, raiseTo, mist, lamp1; int side = -1; Task<Cave> job; int seed;
        class Door { public Transform l, r; public MeshRenderer lit; public BoxCollider wall; public float x, w; public int side; public bool use; public float open; public Vector3 l0, r0; }
        readonly List<Door> all = new List<Door>(); readonly List<Transform> wheels = new List<Transform>(), cars = new List<Transform>(); readonly List<Light> inner = new List<Light>(); Transform panto, lever, body, cabDoor; Light head; ParticleSystem sparks; float leverT, cabT; bool cabOpen; BoxCollider cabWall;
        public TrainCargo cargo; public Driver driver; public Vector3 LeverAt { get { return lever ? lever.position : Vector3.zero; } }

        // ---------- budowa ----------
        public static Train Create(Game g)
        {
            Props.Load(); var o = new GameObject("Pociag"); var t = o.AddComponent<Train>(); t.game = g; var rb = o.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false; rb.interpolation = RigidbodyInterpolation.None; t.Build(); t.cargo = new TrainCargo(t); t.Park(Lobby.Track, Lobby.Dir, false); t.gameObject.SetActive(true); t.Show(false); g.freight = FreightTrain.Create(g); return t;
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
                    for (int z = -1; z <= 1; z += 2) Box(c, Cab, 2.5f, z * 1.36f, .12f, 3, 1.74f); Box(c, Cab, 3.83f, 0, .12f, .46f, 1); Box(c, 3.32f, 1.55f, 0, .72f, 1, 3.2f); Box(c, 4.1f, 2.5f, 0, .5f, 3.2f, 4.4f);
                    cabDoor = Part("t2_cabdoor", c, new Vector3(Cab, Deck, -.45f)).transform; cabWall = Box(c, Cab, 2.35f, 0, .08f, 2.5f, .9f);
                    Part("tr_lbox", c, new Vector3(Cab - .10f, 1.80f, -1.33f)); lever = Part("tr_lever", c, new Vector3(Cab - .13f, 1.83f, -1.33f)).transform; driver = Driver.Create(this, c, new Vector3(2.62f, Deck, .95f));
                    head = Lit(c, new Vector3(4.6f, 1.5f, 0), new Color(1, .90f, .70f), 230, 46); head.type = LightType.Spot; head.spotAngle = 74; head.innerSpotAngle = 30; head.transform.localRotation = Quaternion.Euler(4, 90, 0); head.enabled = false;
                }
                if (i == CarX.Length - 1) { Part("t2_tail", c, new Vector3(x0, 0, 0)); Box(c, x0, 2.2f, 0, .14f, 2.4f, 1.8f); }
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
            panto = Part("tr_panto", cars[1], new Vector3(0, 4.28f, 0)).transform;
            sparks = EventRunner.Spray(cars[1], "Iskry z pantografu", Vector3.zero, new Color(.85f, .92f, 1, 1), 0, .5f, .05f, 3.4f, .9f, new Vector3(.2f, .1f, 1.2f), true, 1); sparks.transform.localPosition = new Vector3(0, 5.2f, 0);
        }
        static void Wall(Transform c, float a, float b, int z) { if (b - a > .05f) Box(c, (a + b) / 2, 2.5f, z * 2.2f, b - a, 3.1f, .16f); }
        static void End(Transform c, float x, int z) { Box(c, x, 2.5f, z * 1.55f, .12f, 3.1f, 1.4f); }
        static Light Lit(Transform p, Vector3 at, Color c, float i, float r) { var l = new GameObject("Swiatlo").AddComponent<Light>(); l.transform.SetParent(p, false); l.transform.localPosition = at; l.type = LightType.Point; l.color = c; l.intensity = i; l.range = r; l.shadows = LightShadows.None; return l; }

        // ---------- ustawianie ----------
        /// Miejsce postoju (srodek pierwszego wagonu na torze) i kierunek jazdy
        void Rail(Vector3 o, Vector3 d) { origin = o; dir = d; transform.rotation = Quaternion.LookRotation(Vector3.Cross(d, Vector3.up), Vector3.up); Place(); }
        void Place() { transform.position = origin + dir * s; }
        /// Pociag stoi w lobby po tej stronie, po ktorej jest peron
        public void Park(Vector3 track, Vector3 d, bool open) { inCave = false; side = -1; s = 0; v = 0; float mid = (Rear - Nose) / 2; Rail(track + d * mid, d); mouthFront = Lobby.Mouth - mid; mouthBack = -Lobby.Mouth - mid; foreach (var q in all) q.use = q.side == side; doors = open ? 1 : 0; raiseTo = 1; cabOpen = false; cabT = 0; Pose(true); }
        /// Pociag na stacji w jaskini
        public void Station(World w, bool arriving)
        {
            var c = w.cave; inCave = true; side = Vector3.Dot(Vector3.Cross(Vector3.up, c.railF), c.railD) > 0 ? -1 : 1; mouthBack = -(c.railB - World.Buffer) - c.railA; mouthFront = 99; s = arriving ? mouthBack - Nose - 22 : 0; v = 0; Rail(w.TrainStop, c.railF); foreach (var q in all) q.use = q.side == side && q.x > mouthBack + 1.4f; doors = arriving ? 0 : 1; raiseTo = .30f; stage = arriving ? Stage.Arriving : Stage.Open; hasGoal = false; Show(true); Pose(true);
        }
        public void Show(bool on) { body.gameObject.SetActive(on); }
        public void Away() { Drop(); cargo.Clear(); stage = Stage.Away; hasGoal = false; job = null; Park(Lobby.Track, Lobby.Dir, false); Show(false); }

        // ---------- zamawianie ----------
        /// Zamowienie z terminala. Jaskinia zaczyna sie liczyc od razu, zeby ekran wczytywania byl krotki.
        public void Order(CaveType t)
        {
            if (stage != Stage.Away && stage != Stage.Open) return; goal = t; hasGoal = true; seed = Random.Range(1, 99999); int sd = seed; job = Task.Run(() => Cave.Make(t, sd)); inside = 0;
            if (stage == Stage.Away) { stage = Stage.Ordered; timer = Wait; }
        }
        /// Klakson: prosba do odtwarzacza dzwiekow. Bez niego (sama scena CaveTest) jest cicho.
        public void Horn() { MineYourBusiness.Core.LocalSounds.Play(MineYourBusiness.Core.SoundId.TrainHorn, transform.position); }
        /// Sekundy od startu z tunelu do zatrzymania na peronie
        static float Approach { get { float b = Top * Top / (2 * Brake); return (RunUp - b) / Top + Top / Brake; } }
        public string Status
        {
            get
            {
                string n = hasGoal ? CaveSpec.Get(goal).title : ""; if (stage == Stage.Ordered || stage == Stage.Coming) return "Train to " + n + " arrives in " + Mathf.CeilToInt(Mathf.Max(0, timer)) + " s";
                if (stage == Stage.Open && hasGoal && !inCave) return (Aboard ? "Doors closing in " : "All aboard! Leaving in ") + Mathf.CeilToInt(Mathf.Max(0, Board - inside)) + " s"; return null;
            }
        }
        /// Czy gracz stoi w srodku wagonu (nie w drzwiach)
        public bool Aboard { get { var p = Local(game.player.transform.position); return p.y > .7f && p.y < 4 && Mathf.Abs(p.z) < Half - .1f && p.x < 4.2f && p.x > Floor0; } }
        /// Czy punkt jest w srodku wagonu (na przedmioty)
        public bool Holds(Vector3 p) { var q = Local(p); return body.gameObject.activeSelf && q.y > .9f && q.y < 4.1f && Mathf.Abs(q.z) < Half && q.x < 4.2f && q.x > Floor0; }
        Vector3 Local(Vector3 p) { return transform.InverseTransformPoint(p); }
        public string Hint(Vector3 p, out System.Action act)
        {
            act = null; var c = game.player.cam.transform; if (cabDoor && body.gameObject.activeSelf) { var d = cars[0].TransformPoint(new Vector3(Cab, 2.1f, 0)) - c.position; if (d.magnitude < 1.9f && Vector3.Dot(d.normalized, c.forward) > .75f) { act = () => cabOpen = !cabOpen; return cabOpen ? "[E] Close the cab door" : "[E] Driver's cab"; } }
            if (stage != Stage.Open || !inCave || !lever || (p + Vector3.up * 1.3f - lever.position).magnitude > 1.9f) return null; act = () => { leverT = 1; inside = Board; hasGoal = true; }; return "[E] Pull the lever: back to the lobby";
        }

        // ---------- jazda ----------
        void Update()
        {
            if (stage == Stage.Away) { Look.Mist(mist = 0); Look.Beam(Vector3.zero, Color.black); return; } // nic nie jedzie, nic nie liczymy
            float dt = Mathf.Min(Time.deltaTime, .05f); if (stage == Stage.Loading) return; var pl = game.player; float acc = 0; bool ab = body.gameObject.activeSelf && Aboard;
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
        /// Gracz na torach zostaje potracony, a stojacego na krawedzi peronu wagon tylko odsuwa (pociag jest szerszy niz tor)
        void Bump(Player pl, float dt)
        {
            var p = Local(pl.transform.position); float go = Mathf.Sign(v), z = Mathf.Abs(p.z), far = Half + .42f; if (p.x > Nose + (go > 0 ? 2.5f : .3f) || p.x < -Rear - (go < 0 ? 2.5f : .3f) || z > far || p.y < -.9f || p.y > 4) return;
            if (p.y < .5f || z < 1.45f) { if (p.x < Nose + .3f && p.x > -Rear - .3f && pl.body) pl.body.Struck(dir * (go * Mathf.Clamp(Mathf.Abs(v) * 1.25f, 5, 15)) + transform.forward * (side * 2.5f) + Vector3.up * 3.5f, "You met the train. The train won."); return; }
            if (pl.cc.enabled && !pl.locked) pl.cc.Move(transform.forward * (Mathf.Sign(p.z) * Mathf.Min(far - z, dt * 5)));
        }
        /// Przenosi spoznialskiego do wagonu: na srodek przejscia, najblizej drzwi, przy ktorych stoi
        void Pull(Player p)
        {
            float x = Local(p.transform.position).x, best = -1e9f; foreach (var d in all) if (d.use && Mathf.Abs(d.x - x) < Mathf.Abs(best - x)) best = d.x; if (best < -1e8f) best = -1.6f; game.fade = .85f; p.Carry(transform.TransformPoint(new Vector3(best, Deck + .06f, 0)), 0); p.Settle(); Board_(p); game.Note("Too slow. The crew pulled you in.", 3);
        }
        /// Gracz jedzie razem z wagonem
        void Board_(Player p) { if (p.transform.parent != transform) p.transform.SetParent(transform, true); }
        void Drop() { var p = game.player; if (p && p.transform.parent == transform) p.transform.SetParent(null, true); }
        /// Przenosi pociag z graczem w srodku na inny tor. Gracz zostaje w tym samym miejscu wagonu.
        public void Move(System.Action place) { var p = game.player; var l = Local(p.transform.position); float a = transform.eulerAngles.y; Drop(); place(); p.Carry(transform.TransformPoint(l), Mathf.DeltaAngle(a, transform.eulerAngles.y)); Board_(p); game.fade = 1; }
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
            // nadwozie lekko kolysze sie na resorach
            sway += sp * dt; float k = Mathf.Clamp01(sp / 7); for (int i = 0; i < cars.Count; i++) { float ph = sway * .55f - i * 1.3f; cars[i].localRotation = Quaternion.Euler(Mathf.Sin(ph) * .40f * k, 0, Mathf.Sin(ph * .71f + 1) * .10f * k); cars[i].localPosition = new Vector3(CarX[i], Mathf.Sin(ph * 2.3f) * .010f * k, 0); }
            // drzwi kabiny otwieraja sie do srodka kabiny; w ruchu nie blokuja gracza
            cabT = Mathf.MoveTowards(cabT, cabOpen ? 1 : 0, dt * 2.2f); if (cabDoor) { cabDoor.localRotation = Quaternion.Euler(0, 96 * Ease(cabT), 0); cabWall.enabled = cabT < .15f; }
            if (ab && sp > .5f) game.player.shake = Mathf.Max(game.player.shake, .07f + .07f * k);
            // drzwi: czerwone lampki mrugaja, kiedy drzwi sie zamykaja
            blink += dt; bool lamp = stage == Stage.Closing ? Mathf.Repeat(blink, .3f) < .15f : stage == Stage.Open && Mathf.Repeat(blink, 1.2f) < .8f; foreach (var d in all) d.lit.sharedMaterial = d.use && lamp ? Props.mat : Props.matOff;
            // pantograf sklada sie przed tunelem
            float nose = s + 0; bool low = inCave || (stage != Stage.Open && stage != Stage.Closing) && (nose > mouthFront - 12 || nose < -8); raise = Mathf.MoveTowards(raise, low ? inCave && stage == Stage.Open ? raiseTo : .15f : raiseTo, dt * .8f); panto.localScale = new Vector3(1, raise * (1 + .02f * Mathf.Sin(t * 31) * k), 1);
            // przy ruszaniu przygasa prad
            bool dip = stage == Stage.Leaving && sp < 5 && Mathf.PerlinNoise(t * 9, 7) > .56f || go && Mathf.PerlinNoise(t * 2.2f, 1) > .86f; power = Mathf.MoveTowards(power, dip ? .15f : 1, dt * 14); foreach (var l in inner) l.intensity = 9 * power;
            // reflektory rozjasniaja mgle, zanim widac sam pociag; swiatlo narasta, wiec nic nie zapala sie nagle
            lamp1 = Mathf.MoveTowards(lamp1, go ? 1 : 0, dt * .8f); head.enabled = lamp1 > .01f; head.intensity = 230 * lamp1; Look.Beam(cars[0].TransformPoint(new Vector3(4.6f, 1.6f, 0)), new Color(1.1f, .92f, .66f) * (ab ? 0 : lamp1)); mist = Mathf.MoveTowards(mist, ab ? 1 : 0, dt); Look.Mist(mist);
            float zap = go && raise > .1f && Mathf.PerlinNoise(t * 7, 5) > .70f ? 1 : 0; sparks.transform.localPosition = new Vector3(0, 4.3f + 1.9f * raise, 0); var e = sparks.emission; e.rateOverTime = zap * 90;
            leverT = Mathf.MoveTowards(leverT, 0, dt * .5f); lever.localRotation = Quaternion.Euler(0, 0, 28 - 62 * Ease(leverT > .8f ? (1 - leverT) * 5 : leverT / .8f));
        }
    }
}
