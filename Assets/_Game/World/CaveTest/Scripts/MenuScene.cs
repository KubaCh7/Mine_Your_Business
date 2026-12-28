using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Ruchoma scenka za menu glownym: Janusz z kilofem siedzi na wagonie z ruda i jedzie tunelem.
    /// Stoi daleko pod lobby, wiec kamera menu nie rysuje lobby. Pociag stoi w miejscu, a w tyl ucieka tunel, dlatego jazda nie ma konca.
    /// Uklad jak w Train.cs: x = kierunek jazdy, y nad szyna, z = lewa strona pociagu.
    [DefaultExecutionOrder(30)]
    public class MenuScene : MonoBehaviour
    {
        /// Z dala od toru w lobby (tam CaveCommon.hlsl dodaje mgle tunelu) i ponizej wszystkiego
        static readonly Vector3 Place = new Vector3(300, -600, 0);
        /// Predkosc (m/s), dlugosc pary kawalkow tunelu i odstep miedzy stukami na zlaczach szyn (s)
        const float Speed = 8, Pair = 16, Joint = 1.25f; const int Lamps = 6; const float Behind = -70;
        /// Kamera przed wagonem patrzy w tyl. Po lewej stronie obrazu zostaje ciemne miejsce na napisy
        static readonly Vector3 Eye = new Vector3(8.5f, 2.95f, -.75f), Target = new Vector3(3.6f, 2.8f, -1.1f), Seat = new Vector3(4.86f, 2.95f, .35f); const float Fov = 42;

        class Passing { public Lamp lamp; public float x; }
        Game game; Transform tunnel, cars; Miner miner; Transform pick; Quaternion[] rest; AudioSource voice; AudioClip clack; Mesh mesh; readonly List<Passing> passing = new List<Passing>(); float way, bump, next; bool second;

        public static MenuScene Create(Game g)
        {
            var o = new GameObject("Scenka menu"); o.transform.position = Place; var m = o.AddComponent<MenuScene>(); m.game = g; m.Build(); return m;
        }
        void OnDestroy() { if (mesh) Destroy(mesh); if (clack) Destroy(clack); }

        void Build()
        {
            tunnel = new GameObject("Tunel").transform; tunnel.SetParent(transform, false); for (int i = 0; i < 14; i++) Props.Put(i % 2 == 0 ? "tunel1" : "tunel2", new Vector3(20 - 8 * i, 0, 0), Quaternion.identity, Vector3.one, tunnel);
            Props.Put("zaslepka", new Vector3(-82, 0, 0), Quaternion.identity, Vector3.one, transform, false);
            for (int i = 0; i < Lamps; i++) passing.Add(new Passing { x = 23 - Pair * i, lamp = Lit(transform, new Vector3(0, 3.35f, 2.35f), new Color(1, .64f, .34f), 5, 10, .7f) });

            cars = new GameObject("Wagony").transform; cars.SetParent(transform, false); var set = new[] { "t2_ore", "t2_ore", "t2_box", "t2_ore", "t2_loco" }; for (int i = 0; i < set.Length; i++) Train.Part(set[i], cars, new Vector3(-FreightTrain.Gap * i, 0, 0));
            Crystal("crysa1", 3.7f, -.75f, 20, .75f); Crystal("crysa3", 4.2f, -1.05f, 120, 1.1f); Crystal("crysb1", 2.2f, .9f, 70, .8f); Crystal("crysa1", .9f, -.5f, 200, .9f); Crystal("crysb3", 3.3f, -.2f, 10, 1.1f); Crystal("crysa0", -1.5f, .4f, 40, .55f);
            Props.Put("lantern", new Vector3(4.86f, 2.85f, 1.02f), Quaternion.Euler(0, 20, 0), Vector3.one * 1.15f, cars, false);
            Lit(cars, new Vector3(5.05f, 3.17f, 1.02f), new Color(1, .66f, .30f), 1.8f, 6, 1, Flick.Fire); Lit(cars, new Vector3(3.7f, 3.6f, -.8f), new Color(.45f, .38f, 1), 1.4f, 5, .5f);
            // swiatlo na twarz, spoza kadru
            Lit(transform, new Vector3(9.5f, 4.6f, 3), new Color(1, .76f, .50f), 10, 14, 0);

            miner = Miner.Create("Janusz", cars); if (miner)
            {
                miner.Apply(MinerLook.Default); miner.transform.localRotation = Quaternion.Euler(0, 90, 0); var b = miner.pose; rest = new Quaternion[12]; for (int i = 0; i < 12; i++) rest[i] = Limb(b, i).localRotation;
                pick = new GameObject("Kilof").transform; pick.SetParent(cars, false); pick.localScale = Vector3.one * 1.25f; pick.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh = Pickaxe(); pick.gameObject.AddComponent<MeshRenderer>().sharedMaterial = Props.mat;
            }
            voice = gameObject.AddComponent<AudioSource>(); voice.playOnAwake = false; clack = Synth.Knock("Zlacze szyn", 95, .07f, .5f);
        }
        void Crystal(string n, float x, float z, float yaw, float size) { Props.Put(n, new Vector3(x, 2.85f, z), Quaternion.Euler(0, yaw, 0), Vector3.one * size, cars, false); }
        Lamp Lit(Transform t, Vector3 at, Color c, float power, float range, float glow, Flick f = Flick.Steady)
        {
            var l = new GameObject("Swiatlo").AddComponent<Light>(); l.transform.SetParent(t, false); l.transform.localPosition = at; l.type = LightType.Point; l.color = c; l.intensity = power; l.range = range; l.shadows = LightShadows.None; l.shadowBias = .06f; l.shadowNormalBias = .5f; l.enabled = false;
            var a = new Lamp { l = l, i = power, p = l.transform.position, glow = glow, f = f, phase = at.x * 3.1f }; game.lobby.look.lamps.Add(a); return a;
        }
        static Transform Limb(MinerPose b, int i) { return (i < 2 ? b.ua : i < 4 ? b.la : i < 6 ? b.ha : i < 8 ? b.th : i < 10 ? b.sh : b.ft)[i % 2]; }

        void Update()
        {
            float dt = Time.deltaTime, t = Time.time; way = Mathf.Repeat(way + Speed * dt, Pair * Lamps); tunnel.localPosition = new Vector3(-Mathf.Repeat(way, Pair), 0, 0);
            foreach (var a in passing) { var l = a.lamp.l.transform; l.localPosition = new Vector3(Behind + Mathf.Repeat(a.x - way - Behind, Pair * Lamps), 3.35f, 2.35f); a.lamp.p = l.position; }
            // dwa stuki na kazdym zlaczu i lekkie podskoki wagonu
            next -= dt; if (next <= 0) { bump = second ? .6f : 1; next = second ? Joint - .16f : .16f; second = !second; voice.PlayOneShot(clack, .16f * bump * Options.Effects); }
            bump = Mathf.MoveTowards(bump, 0, dt * 4); cars.localPosition = new Vector3(0, .012f * bump * Mathf.Sin(t * 42), 0); cars.localRotation = Quaternion.Euler(Mathf.Sin(t * 1.7f) * .35f + Mathf.Sin(t * 2.9f) * .15f, 0, 0);
        }
        /// Po animacji (Miner ma wczesniejsza kolejnosc): siedzi na krawedzi, macha nogami, prawa reka trzyma kilof na ramieniu
        void LateUpdate()
        {
            if (!miner) return; var b = miner.pose; var r = miner.transform; float t = Time.time; r.position += cars.TransformPoint(Seat) - b.hips.position; for (int i = 0; i < 12; i++) Limb(b, i).localRotation = rest[i];
            Turn(b.spine, r.right, -6 + Mathf.Sin(t * 1.7f) * 1.5f); Turn(b.chest, r.right, -4 + bump * 2); Turn(b.chest, r.forward, Mathf.Sin(t * 1.7f + .6f) * 1.5f);
            for (int i = 0; i < 2; i++) { float s = i == 0 ? 1 : -1, k = Mathf.Sin(t * 2.3f + i * 2.6f); Aim(b.th[i], b.sh[i], r.TransformDirection(new Vector3(s * .34f, -.06f, .94f))); Aim(b.sh[i], b.ft[i], r.TransformDirection(new Vector3(s * .02f, -.97f, .06f + .24f * k))); }
            Reach(b.ua[1], b.la[1], b.ha[1], r.TransformPoint(new Vector3(-.30f, .93f, .36f)), r.TransformDirection(new Vector3(-.9f, -.5f, -.1f))); Reach(b.ua[0], b.la[0], b.ha[0], r.TransformPoint(new Vector3(.20f, 1.02f + bump * .012f, .42f)), r.TransformDirection(new Vector3(.9f, -.6f, -.1f)));
            // glowa: patrzy przed siebie, a co kilkanascie sekund zerka na bok i w kamere
            float look = 10 + 14 * Mathf.Sin(t * .37f) + 16 * Mathf.Max(0, Mathf.Sin(t * .23f + 1)); Turn(b.neck, r.up, look * .35f); Turn(b.head, r.up, look * .65f); Turn(b.head, r.right, 4 + Mathf.Sin(t * .9f) * 3 + bump * 2);
            var up = r.TransformDirection(new Vector3(.42f, .62f, -.66f)).normalized; var side = r.TransformDirection(new Vector3(.8f, -.5f, .1f)); pick.SetPositionAndRotation(b.ha[0].position + r.TransformDirection(new Vector3(-.02f, -.02f, .05f)), Quaternion.LookRotation(Vector3.ProjectOnPlane(side, up), up));
        }
        static void Turn(Transform b, Vector3 axis, float deg) { b.rotation = Quaternion.AngleAxis(deg, axis) * b.rotation; }
        static void Aim(Transform b, Transform end, Vector3 d) { b.rotation = Quaternion.FromToRotation(end.position - b.position, d) * b.rotation; }
        /// Zgina ramie i lokiec tak, zeby dlon trafila w punkt
        static void Reach(Transform upper, Transform lower, Transform hand, Vector3 to, Vector3 elbow)
        {
            var o = upper.position; float a = (lower.position - o).magnitude, b = (hand.position - lower.position).magnitude; var d = to - o; float l = Mathf.Clamp(d.magnitude, Mathf.Abs(a - b) + .01f, a + b - .01f); d.Normalize(); float x = (a * a - b * b + l * l) / (2 * l), h = Mathf.Sqrt(Mathf.Max(0, a * a - x * x));
            Aim(upper, lower, d * x + Vector3.ProjectOnPlane(elbow, d).normalized * h); Aim(lower, hand, o + d * l - lower.position);
        }

        /// Ustawia kamere menu: stoi prawie w miejscu i lekko plywa
        public void View(Camera c)
        {
            float t = Time.time; var p = Eye + new Vector3(Mathf.Sin(t * .21f) * .12f, Mathf.Sin(t * .33f) * .05f, Mathf.Sin(t * .17f) * .14f); c.transform.SetPositionAndRotation(transform.TransformPoint(p), Quaternion.LookRotation(Target - p) * Quaternion.Euler(0, 0, Mathf.Sin(t * 1.7f - .4f) * .25f)); c.fieldOfView = Fov;
        }

        // ---------- kilof: te same wymiary co Models/Tools/Pickaxe.fbx, ktorego nie da sie wczytac w grze bez prefabu ----------
        static readonly float[] Shaft = { -.16f, .021f, -.13f, .022f, -.05f, .0215f, .07f, .0205f, .62f, .017f };
        /// Pol glowicy: odleglosc od trzonka, gora, dol, pol grubosci przy ostrzu plaskim i przy szpicu
        static readonly float[] Head = { .03f, .622f, .562f, .024f, .024f, .09f, .612f, .562f, .025f, .020f, .15f, .594f, .553f, .026f, .017f, .21f, .567f, .535f, .028f, .013f, .27f, .529f, .507f, .029f, .010f, .33f, .483f, .471f, .030f, .006f };
        static Mesh Pickaxe()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            // czworokat z normalna na zewnatrz od punktu in
            System.Action<Vector3, Vector3, Vector3, Vector3, Vector3, string> quad = (a, b, c, d, inside, m) => { var no = Vector3.Cross(b - a, c - a).normalized; if (Vector3.Dot(no, (a + b + c + d) / 4 - inside) < 0) { var x = b; b = d; d = x; no = -no; } int k = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d); var u = Props.Uv(m); for (int i = 0; i < 4; i++) { n.Add(no); uv.Add(u); } tri.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 }); };
            System.Action<Vector3[], Vector3[], string> skin = (p, q, m) => { Vector3 mid = Vector3.zero; for (int i = 0; i < p.Length; i++) mid += (p[i] + q[i]) / (2 * p.Length); for (int i = 0; i < p.Length; i++) { int j = (i + 1) % p.Length; quad(p[i], p[j], q[j], q[i], mid, m); } };
            for (int i = 0; i + 3 < Shaft.Length; i += 2) skin(Ring(Shaft[i], Shaft[i + 1]), Ring(Shaft[i + 2], Shaft[i + 3]), i == 4 ? "brown" : "wood");
            var foot = Ring(Shaft[0], Shaft[1]); for (int i = 0; i < 6; i += 2) quad(foot[0], foot[i + 1], foot[i + 2], foot[(i + 3) % 8], new Vector3(0, .1f, 0), "wood");
            // obejma
            Vector3[] lo = Slab(-.034f, .623f, .547f, .031f), hi = Slab(.034f, .623f, .547f, .031f); skin(lo, hi, "iron"); quad(lo[0], lo[1], lo[2], lo[3], new Vector3(0, .585f, 0), "iron"); quad(hi[0], hi[1], hi[2], hi[3], new Vector3(0, .585f, 0), "iron");
            for (int s = -1; s <= 1; s += 2) for (int i = 0; i + 5 < Head.Length; i += 5)
                {
                    int w = s < 0 ? 3 : 4; var p = Slab(s * Head[i], Head[i + 1], Head[i + 2], Head[i + w]); var q = Slab(s * Head[i + 5], Head[i + 6], Head[i + 7], Head[i + 5 + w]); skin(p, q, i < 15 ? "iron" : "steel"); if (i + 10 >= Head.Length) quad(q[0], q[1], q[2], q[3], (p[0] + p[2]) / 2, "steel");
                }
            return Props.Build("kilof", v, n, uv, tri.ToArray());
        }
        static Vector3[] Ring(float y, float r) { var p = new Vector3[8]; for (int i = 0; i < 8; i++) p[i] = new Vector3(Mathf.Cos(i * Mathf.PI / 4) * r, y, Mathf.Sin(i * Mathf.PI / 4) * r); return p; }
        static Vector3[] Slab(float z, float top, float low, float w) { return new[] { new Vector3(w, top, z), new Vector3(-w, top, z), new Vector3(-w, low, z), new Vector3(w, low, z) }; }
    }
}
