using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Ruchoma scenka za menu glownym: Janusz z kilofem siedzi w wagonie, ktory jedzie tunelem.
    /// Stoi daleko pod lobby, wiec kamera menu nie rysuje lobby. Pociag stoi w miejscu, a w tyl ucieka tunel, dlatego jazda nie ma konca.
    /// Uklad jak w Train.cs: x = kierunek jazdy, y nad szyna, z = lewa strona pociagu.
    [DefaultExecutionOrder(30)]
    public class MenuScene : MonoBehaviour
    {
        /// Z dala od toru w lobby (tam CaveCommon.hlsl dodaje mgle tunelu) i ponizej wszystkiego
        static readonly Vector3 Place = new Vector3(300, -600, 0);
        /// Predkosc (m/s), dlugosc pary kawalkow tunelu i odstep miedzy stukami na zlaczach szyn (s)
        const float Speed = 11, Pair = 16, Joint = 1.25f; const int Lamps = 6; const float Behind = -70;
        /// Kamera w srodku wagonu patrzy w tyl, na otwarte przejscie, za ktorym uciekaja szyny. Po lewej zostaje miejsce na napisy
        static readonly Vector3 Eye = new Vector3(-1, 2.25f, -.35f), Target = new Vector3(-5.2f, 1.85f, .22f); const float Fov = 50;
        /// Podloga wagonu, miejsce Janusza na skrzyni, jego obrot, wysokosc bioder i punkt pod sufitem, na ktorym wisi lampa
        const float Deck = 1.07f, Yaw = 135, Hips = .53f; static readonly Vector3 Seat = new Vector3(-3.75f, Deck, 1.62f), Hook = new Vector3(-4.7f, 3.96f, .25f);
        /// Co ile sekund Janusz przysypia
        const float Doze = 21;

        class Passing { public Lamp lamp; public float x; }
        Game game; Transform tunnel, car, hang; Lamp lantern; Miner miner; Transform pick; Quaternion[] rest; AudioSource voice; AudioClip clack; readonly List<Mesh> made = new List<Mesh>(); readonly List<Passing> passing = new List<Passing>();
        float way, bump, next, nod, nodV, swing, swingV, age; bool second;

        public static MenuScene Create(Game g)
        {
            var o = new GameObject("Scenka menu"); o.transform.position = Place; var m = o.AddComponent<MenuScene>(); m.game = g; m.Build(); return m;
        }
        void OnDestroy() { foreach (var m in made) Destroy(m); if (clack) Destroy(clack); }

        void Build()
        {
            tunnel = new GameObject("Tunel").transform; tunnel.SetParent(transform, false); for (int i = 0; i < 14; i++) Props.Put(i % 2 == 0 ? "tunel1" : "tunel2", new Vector3(20 - 8 * i, 0, 0), Quaternion.identity, Vector3.one, tunnel);
            Props.Put("zaslepka", new Vector3(-82, 0, 0), Quaternion.identity, Vector3.one, transform, false);
            for (int i = 0; i < Lamps; i++) passing.Add(new Passing { x = 23 - Pair * i, lamp = Lit(transform, new Vector3(0, 3.35f, 2.35f), new Color(1, .64f, .34f), 9, 11, .7f) });

            // wagon osobowy: drzwi zamkniete, tylko te przy prawej krawedzi kadru zostaly otwarte
            car = new GameObject("Wagon").transform; car.SetParent(transform, false); Train.Part("t2_front", car, Vector3.zero);
            foreach (float d in new[] { -6f, -1.6f }) for (int z = -1; z <= 1; z += 2) if (d < -2 || z < 0) for (int i = -1; i <= 1; i += 2) Train.Part(i < 0 ? "t2_leafL" : "t2_leafR", car, new Vector3(d - z * i * .425f, Deck, z * 2.21f), z < 0 ? 0 : 180);
            Thing("crate", -3.70f, 0, 1.74f, 180, new Vector3(1, .62f, 1)); Thing("crate", -5, 0, 1.72f, 185, Vector3.one * .8f); Thing("crysa1", -5, .5f, 1.7f, 30, Vector3.one * .5f); Thing("crysb3", -4.75f, .5f, 1.6f, 80, Vector3.one * .8f); Thing("crate", -7.5f, 0, -1.5f, 15, Vector3.one); Thing("barrel", -7.6f, 0, 1.55f, 40, Vector3.one);
            // latarnia na precie, buja sie razem z wagonem
            hang = new GameObject("Latarnia").transform; hang.SetParent(car, false); hang.localPosition = Hook; Props.Put("lantern", new Vector3(0, -1.21f, 0), Quaternion.Euler(0, 20, 0), Vector3.one, hang, false); Shape("Pret", Rod(), hang);
            lantern = Lit(hang, new Vector3(0, -.93f, 0), new Color(1, .66f, .30f), 7, 10, .8f, Flick.Fire); Lit(car, new Vector3(-3.2f, 3.3f, 0), new Color(1, .70f, .42f), 5, 9.5f, 0); Lit(car, new Vector3(-5, 2, 1.4f), new Color(.45f, .38f, 1), 1, 3, .4f);
            // swiatlo na twarz, spoza kadru
            Lit(car, new Vector3(-1.2f, 2.7f, -1), new Color(1, .76f, .50f), 4.5f, 6.5f, 0);

            miner = Miner.Create("Janusz", car); if (miner)
            {
                miner.Apply(MinerLook.Default); miner.transform.localRotation = Quaternion.Euler(0, Yaw, 0); var b = miner.pose; rest = new Quaternion[Bones]; for (int i = 0; i < Bones; i++) rest[i] = Bone(b, i).localRotation;
                pick = Shape("Kilof", Pickaxe(), car); pick.localScale = Vector3.one * 1.25f;
            }
            voice = gameObject.AddComponent<AudioSource>(); voice.playOnAwake = false; clack = Synth.Knock("Zlacze szyn", 95, .07f, .5f);
        }
        void Thing(string n, float x, float y, float z, float yaw, Vector3 size) { Props.Put(n, new Vector3(x, Deck + y, z), Quaternion.Euler(0, yaw, 0), size, car, false); }
        Transform Shape(string n, Mesh m, Transform t) { made.Add(m); var g = new GameObject(n); g.transform.SetParent(t, false); g.AddComponent<MeshFilter>().sharedMesh = m; g.AddComponent<MeshRenderer>().sharedMaterial = Props.mat; return g.transform; }
        Lamp Lit(Transform t, Vector3 at, Color c, float power, float range, float glow, Flick f = Flick.Steady)
        {
            var l = new GameObject("Swiatlo").AddComponent<Light>(); l.transform.SetParent(t, false); l.transform.localPosition = at; l.type = LightType.Point; l.color = c; l.intensity = power; l.range = range; l.shadows = LightShadows.None; l.shadowBias = .06f; l.shadowNormalBias = .5f; l.enabled = false;
            var a = new Lamp { l = l, i = power, p = l.transform.position, glow = glow, f = f, phase = at.x * 3.1f }; game.lobby.look.lamps.Add(a); return a;
        }
        /// Kosci, ktore scenka ustawia sama. Co klatke wracaja do pozy z modelu, bo nie kazda rusza animacja (szyi zadna) i obroty by sie dodawaly
        const int Bones = 17; static Transform Bone(MinerPose b, int i) { return i == 16 ? b.hips : i == 12 ? b.spine : i == 13 ? b.chest : i == 14 ? b.neck : i == 15 ? b.head : (i < 2 ? b.ua : i < 4 ? b.la : i < 6 ? b.ha : i < 8 ? b.th : i < 10 ? b.sh : b.ft)[i % 2]; }

        /// Przechyl wagonu w stopniach
        static float Roll(float t) { return Mathf.Sin(t * 1.7f) * .55f + Mathf.Sin(t * 2.9f + 1) * .25f; }
        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f), t = age += dt; way = Mathf.Repeat(way + Speed * dt, Pair * Lamps); tunnel.localPosition = new Vector3(-Mathf.Repeat(way, Pair), 0, 0);
            foreach (var a in passing) { var l = a.lamp.l.transform; l.localPosition = new Vector3(Behind + Mathf.Repeat(a.x - way - Behind, Pair * Lamps), 3.35f, 2.35f); a.lamp.p = l.position; }
            // dwa stuki na kazdym zlaczu: podskakuje wagon, a glowa Janusza i latarnia dostaja szturchniecie
            next -= dt; if (next <= 0) { bump = second ? .6f : 1; next = second ? Joint - .16f : .16f; second = !second; nodV += 34 * bump; swingV += (second ? 9 : -6); voice.PlayOneShot(clack, .16f * bump * Options.Effects); }
            bump = Mathf.MoveTowards(bump, 0, dt * 4); car.localPosition = new Vector3(0, .014f * bump * Mathf.Sin(t * 42), 0); car.localRotation = Quaternion.Euler(Roll(t), 0, Mathf.Sin(t * 1.1f) * .15f);
            nodV += (-150 * nod - 7 * nodV) * dt; nod += nodV * dt; swingV += (-14 * (swing + Roll(t) * 9) - .9f * swingV) * dt; swing += swingV * dt; hang.localRotation = Quaternion.Euler(swing, 0, swing * .3f); lantern.p = lantern.l.transform.position;
        }
        /// Po animacji (Miner ma wczesniejsza kolejnosc): siedzi na skrzyni ze stopami na podlodze, prawa reka trzyma kilof na ramieniu, a cialo buja sie z opoznieniem za wagonem
        void LateUpdate()
        {
            if (!miner) return; var b = miner.pose; var r = miner.transform; float t = age; for (int i = 0; i < Bones; i++) Bone(b, i).localRotation = rest[i];
            // drzemka: glowa powoli opada, a na koncu Janusz budzi sie z szarpnieciem i rozglada
            float nap = Mathf.Repeat(t, Doze), sleep = Mathf.SmoothStep(0, 1, (nap - 9) / 5) * (1 - Mathf.SmoothStep(0, 1, (nap - 17) / .25f)), wake = nap > 17 ? Mathf.Exp(-(nap - 17) * 1.6f) : 0;
            float side = -Roll(t - .22f) * 8, late = -Roll(t - .45f) * 7, fore = Mathf.Sin(t * 1.1f - .5f) * 1.5f, breath = Mathf.Sin(t * (1.9f - .5f * sleep)); var rail = car.right; var across = car.forward;
            r.position += car.TransformPoint(Seat + Vector3.up * (Hips - .008f * bump)) - b.hips.position; Quaternion right = b.ft[0].rotation, left = b.ft[1].rotation;
            Turn(b.spine, rail, side * .6f); Turn(b.spine, across, fore); Turn(b.spine, r.right, -6 + sleep * 7 + nod * .15f + breath * .6f - wake * 5); Turn(b.chest, rail, side * .4f); Turn(b.chest, r.right, -4 + sleep * 5 + breath * .8f);
            Step(b, 0, right, new Vector3(.19f, .12f, .42f)); Step(b, 1, left, new Vector3(-.20f, .12f, .36f));
            // rece ida za klatka piersiowa: lewa lezy na udzie, prawa trzyma trzonek
            var sway = b.chest.position - (r.position + r.up * 1.03f); Reach(b.ua[1], b.la[1], b.ha[1], r.TransformPoint(new Vector3(-.30f, .93f, .36f)) + sway * .3f, r.TransformDirection(new Vector3(-.9f, -.5f, -.1f))); Reach(b.ua[0], b.la[0], b.ha[0], r.TransformPoint(new Vector3(.20f, 1.02f + bump * .012f, .42f)) + sway, r.TransformDirection(new Vector3(.9f, -.6f, -.1f)));
            float look = (8 + 16 * Mathf.Sin(t * .37f)) * (1 - sleep) + 26 * wake * Mathf.Sin((nap - 17) * 5); Turn(b.neck, r.up, look * .35f); Turn(b.head, r.up, look * .65f); Turn(b.neck, rail, -late * .5f); Turn(b.head, rail, -late * .6f + side * .3f); Turn(b.neck, r.right, sleep * 12); Turn(b.head, r.right, 3 + nod + sleep * 20 - wake * 9);
            var up = r.TransformDirection(new Vector3(.42f, .62f, -.66f)).normalized; var flat = r.TransformDirection(new Vector3(.35f, -.15f, .9f)); pick.SetPositionAndRotation(b.ha[0].position + r.TransformDirection(new Vector3(-.02f, -.02f, .05f)), Quaternion.LookRotation(Vector3.ProjectOnPlane(flat, up), up));
        }
        /// Noga zgieta tak, zeby stopa stala plasko w miejscu at (wzgledem Janusza, y od podlogi)
        void Step(MinerPose b, int i, Quaternion flat, Vector3 at) { var r = miner.transform; Reach(b.th[i], b.sh[i], b.ft[i], car.TransformPoint(Seat) + r.TransformDirection(at), r.TransformDirection(new Vector3(i == 0 ? .25f : -.25f, .6f, 1))); b.ft[i].rotation = flat; }
        static void Turn(Transform b, Vector3 axis, float deg) { b.rotation = Quaternion.AngleAxis(deg, axis) * b.rotation; }
        static void Aim(Transform b, Transform end, Vector3 d) { b.rotation = Quaternion.FromToRotation(end.position - b.position, d) * b.rotation; }
        /// Zgina konczyne tak, zeby jej koniec trafil w punkt
        static void Reach(Transform upper, Transform lower, Transform hand, Vector3 to, Vector3 elbow)
        {
            var o = upper.position; float a = (lower.position - o).magnitude, b = (hand.position - lower.position).magnitude; var d = to - o; float l = Mathf.Clamp(d.magnitude, Mathf.Abs(a - b) + .01f, a + b - .01f); d.Normalize(); float x = (a * a - b * b + l * l) / (2 * l), h = Mathf.Sqrt(Mathf.Max(0, a * a - x * x));
            Aim(upper, lower, d * x + Vector3.ProjectOnPlane(elbow, d).normalized * h); Aim(lower, hand, o + d * l - lower.position);
        }

        /// Ustawia kamere menu. W wezszym oknie obraca sie w prawo, zeby Janusz zostal w kadrze. Trzyma sie wagonu tylko w polowie, dzieki temu widac, jak wagon sie kolysze
        public void View(Camera c)
        {
            float t = age, right = Mathf.Clamp((1.72f - c.aspect) * 20, 0, 14); var p = Eye + new Vector3(Mathf.Sin(t * .21f) * .08f, Mathf.Sin(t * .33f) * .04f + .005f * bump, Mathf.Sin(t * .17f) * .10f); c.transform.SetPositionAndRotation(transform.TransformPoint(p), Quaternion.LookRotation(Target - p) * Quaternion.Euler(0, right, -Roll(t - .1f) * .5f)); c.fieldOfView = Fov;
        }

        // ---------- kilof: te same wymiary co Models/Tools/Pickaxe.fbx, ktorego nie da sie wczytac w grze bez prefabu ----------
        static readonly float[] Shaft = { -.16f, .021f, -.13f, .022f, -.05f, .0215f, .07f, .0205f, .62f, .017f };
        /// Pol glowicy: odleglosc od trzonka, gora, dol, pol grubosci przy ostrzu plaskim i przy szpicu
        static readonly float[] Head = { .03f, .622f, .562f, .024f, .024f, .09f, .612f, .562f, .025f, .020f, .15f, .594f, .553f, .026f, .017f, .21f, .567f, .535f, .028f, .013f, .27f, .529f, .507f, .029f, .010f, .33f, .483f, .471f, .030f, .006f };
        static Mesh Rod() { return Solid("pret", (quad, skin) => skin(Ring(-.68f, .012f), Ring(.02f, .012f), "iron")); }
        delegate void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, string m); delegate void Skin(Vector3[] p, Vector3[] q, string m);
        static Mesh Solid(string name, System.Action<Quad, Skin> draw)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            // czworokat z normalna na zewnatrz od punktu in
            Quad quad = (a, b, c, d, inside, m) => { var no = Vector3.Cross(b - a, c - a).normalized; if (Vector3.Dot(no, (a + b + c + d) / 4 - inside) < 0) { var x = b; b = d; d = x; no = -no; } int k = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d); var u = Props.Uv(m); for (int i = 0; i < 4; i++) { n.Add(no); uv.Add(u); } tri.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 }); };
            Skin skin = (p, q, m) => { Vector3 mid = Vector3.zero; for (int i = 0; i < p.Length; i++) mid += (p[i] + q[i]) / (2 * p.Length); for (int i = 0; i < p.Length; i++) { int j = (i + 1) % p.Length; quad(p[i], p[j], q[j], q[i], mid, m); } };
            draw(quad, skin); return Props.Build(name, v, n, uv, tri.ToArray());
        }
        static Mesh Pickaxe() { return Solid("kilof", Pickaxe); }
        static void Pickaxe(Quad quad, Skin skin)
        {
            for (int i = 0; i + 3 < Shaft.Length; i += 2) skin(Ring(Shaft[i], Shaft[i + 1]), Ring(Shaft[i + 2], Shaft[i + 3]), i == 4 ? "brown" : "wood");
            var foot = Ring(Shaft[0], Shaft[1]); for (int i = 0; i < 6; i += 2) quad(foot[0], foot[i + 1], foot[i + 2], foot[(i + 3) % 8], new Vector3(0, .1f, 0), "wood");
            // obejma
            Vector3[] lo = Slab(-.034f, .623f, .547f, .031f), hi = Slab(.034f, .623f, .547f, .031f); skin(lo, hi, "iron"); quad(lo[0], lo[1], lo[2], lo[3], new Vector3(0, .585f, 0), "iron"); quad(hi[0], hi[1], hi[2], hi[3], new Vector3(0, .585f, 0), "iron");
            for (int s = -1; s <= 1; s += 2) for (int i = 0; i + 5 < Head.Length; i += 5)
                {
                    int w = s < 0 ? 3 : 4; var p = Slab(s * Head[i], Head[i + 1], Head[i + 2], Head[i + w]); var q = Slab(s * Head[i + 5], Head[i + 6], Head[i + 7], Head[i + 5 + w]); skin(p, q, i < 15 ? "iron" : "steel"); if (i + 10 >= Head.Length) quad(q[0], q[1], q[2], q[3], (p[0] + p[2]) / 2, "steel");
                }
        }
        static Vector3[] Ring(float y, float r) { var p = new Vector3[8]; for (int i = 0; i < 8; i++) p[i] = new Vector3(Mathf.Cos(i * Mathf.PI / 4) * r, y, Mathf.Sin(i * Mathf.PI / 4) * r); return p; }
        static Vector3[] Slab(float z, float top, float low, float w) { return new[] { new Vector3(w, top, z), new Vector3(-w, top, z), new Vector3(-w, low, z), new Vector3(w, low, z) }; }
    }
}
