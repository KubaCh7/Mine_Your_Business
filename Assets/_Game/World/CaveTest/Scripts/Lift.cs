using System;
using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// Winda na srodku placu. Komputer na platformie otwiera cyfrowy ekran (LiftPage), a platforma zjezdza razem z graczem do pokoju pracodawcy.
    [DefaultExecutionOrder(-40)]
    public class Lift : MonoBehaviour
    {
        const float Speed = 5.2f, Acc = 1.7f, R = 5.6f; const string N = "L_N9.WINDA_";
        public BossRoom room; public LiftPage page; public bool open; public float Full { get { return full; } } public bool Busy { get { return open || full > 0 || zoom > 0; } }
        /// Ile metrow pod lobby jest platforma (liczba ujemna) i w ktora strone jedzie: 1 = w dol, -1 = w gore, 0 = stoi
        public float Y { get { return y; } } public int Moving { get { return go ? (goal < y ? 1 : -1) : 0; } } public bool Down { get { return !go && y < -1; } }
        Lobby lobby; Crt crt; Transform deck, glass; float y, v, goal, zoom, full, wait = -1, bars, next; bool go; Vector3 p0; Quaternion q0; Vector2 last; readonly List<Transform> weights = new List<Transform>(); readonly List<Vector3> home = new List<Vector3>(); GameObject cage; Transform beams; Texture2D lines; Rect at; readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
        Player pl { get { return lobby.game.player; } }

        public static Lift Create(Lobby l)
        {
            var o = new GameObject("Winda"); o.transform.SetParent(l.transform, false); var x = o.AddComponent<Lift>(); x.lobby = l; if (!x.Build()) { Debug.LogError("CaveTest: brak modelu windy w lobby"); Destroy(o); return null; } x.room = BossRoom.Create(l); return x;
        }
        bool Build()
        {
            // platforma i jej szklo jezdza razem, przeciwwagi w druga strone
            Transform body = null, shaft = null, pane = null; foreach (Transform c in lobby.transform) { if (c.name == N + "Platforma") body = c; else if (c.name == N + "Szyb") shaft = c; else if (c.name == N + "Szyb~g") pane = c; else if (c.name == N + "Przeciwwaga") { weights.Add(c); home.Add(c.localPosition); } } if (!body || !shaft) return false;
            deck = new GameObject("Platforma windy").transform; deck.SetParent(transform, false); if (lobby.game.Net) Platforms.Set(Platforms.Lift, deck); deck.gameObject.AddComponent<Rigidbody>().isKinematic = true; body.SetParent(deck, true); foreach (Transform c in lobby.transform) if (c.name == N + "Platforma~g") { c.SetParent(deck, true); break; }
            Open(shaft); if (pane) Open(pane); Lamps();
            // ekran: szyba wklejona w istniejacy monitor na pulpicie
            var d = new Vector3(1, 0, 1).normalized; var side = new Vector3(1, 0, -1).normalized; glass = new GameObject("Ekran windy", typeof(MeshFilter), typeof(MeshRenderer)).transform; glass.SetParent(deck, false); glass.localPosition = d * 4.447f + side * -.22f + Vector3.up * 1.315f; glass.localRotation = Quaternion.LookRotation(d); crt = new Crt("lift", null); crt.Glass(glass.gameObject, .405f, .285f, .012f); LiftPage.Monitor(crt, 0, 0, 0, 0); crt.Send();
            Grate(); page = new LiftPage(new Canvas("Winda", LiftPage.W, LiftPage.H, FilterMode.Point)) { go = k => wait = .95f, exit = () => open = false }; made.Add(page.c.tex); lines = new Texture2D(1, 4, TextureFormat.RGBA32, false) { name = "linie", wrapMode = TextureWrapMode.Repeat }; lines.SetPixels32(new[] { new Color32(0, 0, 0, 55), new Color32(0, 0, 0, 55), new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0) }); lines.Apply(false); made.Add(lines); Cage(); return true;
        }
        /// Wycina dno szybu (posadzke, sprezyny i gruz), zeby platforma mogla jechac dalej
        void Open(Transform s)
        {
            var f = s.GetComponent<MeshFilter>(); var m = Instantiate(f.sharedMesh); m.name = f.sharedMesh.name + " (otwarty)"; made.Add(m); var p = m.vertices; var t = m.triangles; var k = new List<int>(t.Length);
            for (int i = 0; i < t.Length; i += 3) { bool low = true, mid = true; for (int j = 0; j < 3; j++) { var q = p[t[i + j]]; if (q.y > -33.7f) low = false; if (q.y > -31.4f || q.x * q.x + q.z * q.z > 5.62f * 5.62f) mid = false; } if (low || mid) continue; k.Add(t[i]); k.Add(t[i + 1]); k.Add(t[i + 2]); }
            m.triangles = k.ToArray(); f.sharedMesh = m; var c = s.GetComponent<MeshCollider>(); if (c) c.sharedMesh = m;
        }
        /// Lights of lobby.bytes that hang on the axis of the shaft with no lamp around them: balls of light in mid air. Lamps() stands in for them
        public static bool Bare(Vector3 p) { return p.x * p.x + p.z * p.z < 1 && p.y < 0; }
        /// Lamps on the wall of the shaft: a housing around each of the 32 bulbs of the model (4 on every ring), and the light comes from them. Two bulbs opposite each other really shine on every ring, the next ring has the other two.
        /// The light itself stands a metre in front of its bulb, or it would burn a white patch into the wall. No glow in the dust: it would read as a ball again
        void Lamps()
        {
            const float Wall = 5.9f, Out = 4.9f, Top = -3.48f, Step = 4, Power = 5, Range = 14; var cream = new Color(1, .81f, .64f); var iron = new Mt(0x2C2E31, .5f, .3f); var s = new Slab();
            for (int j = 0; j < 8; j++) for (int k = 0; k < 4; k++)
                {
                    float a = 20 + 90 * k, y = Top - Step * j; var d = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), 0, Mathf.Sin(a * Mathf.Deg2Rad)); s.At(Vector3.up * y, 90 - a); // +Z = towards the wall
                    s.Box(new Vector3(0, -.01f, 5.93f), new Vector3(.32f, .44f, .10f), iron, .012f); s.Box(new Vector3(0, .15f, 5.865f), new Vector3(.26f, .05f, .25f), iron, .01f); s.Box(new Vector3(0, -.155f, 5.865f), new Vector3(.22f, .035f, .23f), iron, .008f);
                    s.Box(new Vector3(0, 0, 5.755f), new Vector3(.018f, .30f, .018f), iron); for (int e = -1; e <= 1; e += 2) { s.Box(new Vector3(e * .095f, 0, 5.765f), new Vector3(.018f, .30f, .018f), iron); s.Box(new Vector3(e * .11f, 0, 5.86f), new Vector3(.018f, .30f, .018f), iron); }
                    if ((j + k) % 2 != 0) continue;
                    var l = new GameObject("Swiatlo").AddComponent<Light>(); l.transform.SetParent(transform, false); l.transform.localPosition = d * Out + Vector3.up * y; l.type = LightType.Point; l.color = cream; l.intensity = Power; l.range = Range; l.shadows = LightShadows.None; l.shadowBias = .06f; l.shadowNormalBias = .5f; l.enabled = false;
                    lobby.look.lamps.Add(new Lamp { l = l, i = Power, p = d * Wall + Vector3.up * y, glow = 0 });
                }
            var me = s.Build("Oprawy lamp w szybie"); made.Add(me); var mat = Props.New("Boss", null); mat.SetFloat("_FloorY", BossRoom.Floor); made.Add(mat); var o = new GameObject("Oprawy lamp w szybie", typeof(MeshFilter), typeof(MeshRenderer)); o.transform.SetParent(transform, false); o.GetComponent<MeshFilter>().sharedMesh = me; var r = o.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        /// Krata dookola platformy ma w siatce prawdziwe dziury (do 28 cm), przez ktore spadaly male rudy. Pod jej wierzchem lezy wiec niewidzialne, pelne dno
        void Grate()
        {
            const float In = 3.2f, Out = 5.4f, Top = .06f, Thick = .24f; const int N = 24; float wide = 2 * Out * Mathf.Tan(Mathf.PI / N) + .02f; var o = new GameObject("Dno kraty").transform; o.SetParent(deck, false);
            for (int i = 0; i < N; i++) { var g = new GameObject("Dno"); g.transform.SetParent(o, false); var q = Quaternion.Euler(0, i * 360f / N, 0); g.transform.localRotation = q; g.transform.localPosition = q * new Vector3(0, Top - Thick / 2, (In + Out) / 2); g.AddComponent<BoxCollider>().size = new Vector3(wide, Thick, Out - In); }
        }
        /// Na czas jazdy: niewidzialna obrecz i swietlne szlabany w czterech wejsciach
        void Cage()
        {
            cage = new GameObject("Oslona"); cage.transform.SetParent(deck, false); for (int i = 0; i < 24; i++) { var g = new GameObject("Bok"); g.transform.SetParent(cage.transform, false); var q = Quaternion.Euler(0, i * 15, 0); g.transform.localRotation = q; g.transform.localPosition = q * new Vector3(0, 1.6f, R); g.AddComponent<BoxCollider>().size = new Vector3(1.6f, 3.2f, .2f); } cage.SetActive(false);
            var s = new Slab(); var lit = new Mt(0xFFA83C, .5f, 0, 2.4f); var post = new Mt(0x2C2E31, .6f, .4f); for (int i = 0; i < 4; i++) { s.At(Vector3.zero, i * 90); for (int j = 0; j < 3; j++) s.Box(new Vector3(0, .35f + j * .33f, 5.42f), new Vector3(3.5f, .035f, .035f), lit); for (int e = -1; e <= 1; e += 2) s.Box(new Vector3(e * 1.77f, .62f, 5.42f), new Vector3(.09f, 1.1f, .09f), post, .015f); }
            var me = s.Build("Szlabany swietlne"); made.Add(me); var mat = Props.New("Boss", null); mat.SetFloat("_FloorY", BossRoom.Floor); made.Add(mat); beams = new GameObject("Szlabany", typeof(MeshFilter), typeof(MeshRenderer)).transform; beams.SetParent(deck, false); beams.GetComponent<MeshFilter>().sharedMesh = me; var r = beams.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; beams.gameObject.SetActive(false);
        }
        void OnDestroy() { if (crt != null) crt.Free(); foreach (var x in made) if (x) Destroy(x); }

        // ---------- pytania z zewnatrz ----------
        public bool On(Vector3 p) { return p.x * p.x + p.z * p.z < (R + .15f) * (R + .15f) && p.y - y > -.7f && p.y - y < 4.5f; }
        /// Czy punkt jest w szybie pod platforma. W pokoju pracodawcy szyb to tylko okragly otwor w podlodze
        public bool Under(Vector3 p) { float r = p.y > BossRoom.Floor + BossPlan.Top ? BossPlan.Shaft : BossPlan.Hole; return p.y - y < -.3f && p.x * p.x + p.z * p.z < r * r; }
        /// Gracz jest gleboko, ale nie spadl: jedzie winda albo jest u pracodawcy
        public bool Keeps(Vector3 p) { return On(p) || BossRoom.Inside(p); }
        /// Czy gracz stoi przed komputerem windy i na niego patrzy
        public bool Near() { if (go || open || full > 0 || zoom > 0 || wait >= 0) return false; var f = glass.forward; var d = pl.transform.position - (glass.position - f * 1.15f); float up = d.y; d.y = 0; return d.sqrMagnitude < 1.5f && up < 0 && up > -2.6f && Vector3.Dot(pl.cam.transform.forward, f) > .55f; }
        public string Hint(out Action act) { act = null; if (!Near()) return null; act = Use; return "[E] Lift controls"; }
        /// Network mode: whoever stands at the edge without the platform calls it, upstairs and in the boss's room. So nobody waits for the mercy of those on the other side
        public string Call(out Action act)
        {
            act = null; if (!lobby.game.Net) return null; var p = pl.transform.position; bool up = p.y > -2 && p.y < 3, low = BossRoom.Inside(p) && p.y < BossRoom.Floor + 3; if (!up && !low || On(p)) return null;
            float to = up ? 0 : BossRoom.Floor, r = new Vector2(p.x, p.z).magnitude; if (r > 8.8f || !go && Mathf.Abs(y - to) < .01f) return null; var f = pl.cam.transform.forward; if (new Vector2(f.x, f.z).sqrMagnitude > .01f && -(f.x * p.x + f.z * p.z) < .3f * r * new Vector2(f.x, f.z).magnitude) return null;
            if (go) return goal == to ? "The lift is coming" : "The lift is moving"; act = () => Send(!up); return "[E] Call the lift";
        }
        public void Use() { page.Reset(y < -1 ? 1 : 0); open = true; last = Inp.Point; }
        /// Rusza platforme: true = na dol
        public void Send(bool down)
        {
            // network mode: the host decides and every machine hears about it through ILift
            if (lobby.game.Net) { var l = GameServices.Lift; if (l != null) l.Send(down ? BossRoom.Floor : 0); return; }
            goal = down ? BossRoom.Floor : 0; go = Mathf.Abs(goal - y) > .01f;
        }

        // ---------- jazda ----------
        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f); var p = pl.transform.position; bool on = On(p) && lobby.game.Alive; if (wait >= 0) { wait -= dt; if (wait < 0) open = false; }
            // rusza dopiero, gdy kamera wroci na miejsce po zamknieciu ekranu
            if (page.sent >= 0 && !open && full <= 0 && zoom <= 0) { page.sent = -1; Send(page.row > 0); }
            if (lobby.game.Net) Shared(on); else Alone(dt, p, on);
            bars = Mathf.MoveTowards(bars, go ? 1 : 0, dt * 2.5f); if (cage.activeSelf != go) cage.SetActive(go); if (beams.gameObject.activeSelf != bars > 0) beams.gameObject.SetActive(bars > 0); beams.localScale = new Vector3(1, Mathf.Max(.02f, bars), 1);
            if (Time.time > next && (glass.position - pl.cam.transform.position).sqrMagnitude < 400) { next = Time.time + (go ? .05f : .15f); LiftPage.Monitor(crt, Time.time, y / BossRoom.Floor, Moving, -y); crt.Send(); }
        }
        void Alone(float dt, Vector3 p, bool on)
        {
            // nikt nie zostaje bez windy: gracz przeniesiony do lobby wraca na pelny plac, gracz w pokoju dostaje platforme z powrotem
            if (!on && !go && !open) { if (y < -1 && p.y > -9) Place(0); else if (y > -1 && BossRoom.Inside(p) && p.y < BossRoom.Floor + 6) Send(true); } if (!on && go && goal < 0 && p.y > -9) Place(0);
            if (go)
            {
                float left = Mathf.Abs(goal - y); v = Mathf.Min(Mathf.MoveTowards(v, Speed, Acc * dt), Mathf.Max(.12f, Mathf.Sqrt(2 * Acc * left))); Ride(on); float step = Mathf.Min(left, v * dt); Set(y + Mathf.Sign(goal - y) * step); if (left - step < .001f) { Set(goal); go = false; v = 0; Free(); pl.shake = Mathf.Max(pl.shake, .22f); if (on) lobby.game.Note(goal < 0 ? "Management floor. Wipe your boots." : "Main square.", 3.5f); }
            }
            else Free();
        }
        // ---------- network mode ----------
        float ruleT, still;
        /// So long an empty platform waits for those who called it before it goes to fetch somebody on the other side
        const float Patience = 15;
        /// One lift for everybody: the host keeps where the platform is going and since when (ILift), and every machine works out its level from the time that has passed.
        void Shared(bool on)
        {
            var l = GameServices.Lift; if (l == null) { Free(); return; } float from = l.From, to = l.Goal, D = Mathf.Abs(to - from), d = Travel(D, Mathf.Max(0, (float)(l.Now - l.Start)), out v); bool was = go; goal = to; go = d < D - .0005f;
            // a platform that stands is left alone: nothing is moved and physics is not asked to catch up
            float level = go ? from + Mathf.Sign(to - from) * d : to; if (level != y) Set(level);
            // whoever stands on the platform counts as riding it, also while it stands: the other machines then keep drawing the body on their own platform when it stops, instead of on a position that is still on its way
            if (on && !pl.fly) { if (pl.Mount != deck) pl.Ride(deck); } else Free();
            if (was && !go) { pl.shake = Mathf.Max(pl.shake, .22f); if (on) lobby.game.Note(goal < 0 ? "Management floor. Wipe your boots." : "Main square.", 3.5f); }
            if (go) still = Time.time; if (Time.time > ruleT) { ruleT = Time.time + .5f; Rules(l); }
        }
        /// Metres travelled after t seconds of a ride of D metres: speeding up, full speed, slowing down to a stop
        static float Travel(float D, float t, out float speed)
        {
            float ta = Speed / Acc, da = .5f * Acc * ta * ta; speed = 0; if (D <= 0) return 0;
            if (D < 2 * da) { float th = Mathf.Sqrt(D / Acc); if (t >= 2 * th) return D; if (t < th) { speed = Acc * t; return .5f * Acc * t * t; } float u = 2 * th - t; speed = Acc * u; return D - .5f * Acc * u * u; }
            float tc = (D - 2 * da) / Speed; if (t < ta) { speed = Acc * t; return .5f * Acc * t * t; } if (t < ta + tc) { speed = Speed; return da + Speed * (t - ta); } float r = 2 * ta + tc - t; if (r <= 0) return D; speed = Acc * r; return D - .5f * Acc * r * r;
        }
        /// Nobody is left without the lift. The solo game looks at its one player; here the host looks at all of them (ILift.Force does nothing on the other machines).
        void Rules(ILift l)
        {
            bool aboard = false, below = false, above = false; var all = PlayerRegistry.All;
            for (int i = 0; i < all.Count; i++) { var o = all[i]; if (!o.IsAlive || !o.Body) continue; var q = o.Body.position; if (On(q)) aboard = true; else if (BossRoom.Inside(q) && q.y < BossRoom.Floor + 6) below = true; else if (q.y > -9) above = true; }
            if (aboard) return;
            // the platform waits below (or is on its way down) and everybody is upstairs: it comes back. Somebody is in the room without it: it goes down.
            if (!below && above && (go ? goal < 0 : y < -1)) l.Force(0); else if (below && !go && y > -1 && (!above || Time.time - still > Patience)) l.Force(BossRoom.Floor);
        }

        /// Network mode: the platform of the intro. It exists only on the machine that plays the film and only as a picture; the real one, which the host moves for everybody, is hidden there meanwhile.
        public class Twin
        {
            readonly Lift lift; readonly List<Renderer> veiled = new List<Renderer>(); Transform beams; float v, goal, bars; bool go; public Transform deck; public float Y { get; private set; } public int Moving { get { return go ? (goal < Y ? 1 : -1) : 0; } }
            public Twin(Lift l)
            {
                lift = l; deck = Instantiate(l.deck.gameObject, l.transform).transform; deck.name = "Platforma windy (film)"; foreach (var c in deck.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c); foreach (var b in deck.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(b); beams = deck.Find(l.beams.name);
                foreach (var r in l.deck.GetComponentsInChildren<Renderer>(true)) if (!r.forceRenderingOff) { r.forceRenderingOff = true; veiled.Add(r); } Carried = 0; Put(false);
            }
            public void Put(bool down) { go = false; v = 0; Y = down ? BossRoom.Floor : 0; Set(Y); }
            public void Send(bool down) { goal = down ? BossRoom.Floor : 0; go = Mathf.Abs(goal - Y) > .01f; }
            public void Tick(float dt)
            {
                if (go) { float left = Mathf.Abs(goal - Y); v = Mathf.Min(Mathf.MoveTowards(v, Speed, Acc * dt), Mathf.Max(.12f, Mathf.Sqrt(2 * Acc * left))); float step = Mathf.Min(left, v * dt); Y += Mathf.Sign(goal - Y) * step; if (left - step < .001f) { Y = goal; go = false; v = 0; } }
                bars = Mathf.MoveTowards(bars, go ? 1 : 0, dt * 2.5f); if (beams) { beams.gameObject.SetActive(bars > 0); beams.localScale = new Vector3(1, Mathf.Max(.02f, bars), 1); } Set(Y); Load();
            }
            void Set(float at) { deck.localPosition = new Vector3(0, at, 0); lift.Hang(at); }
            // What lies on the real platform (ore, cash, a pickaxe somebody put down) belongs to the network and is no part of the deck. Without the deck it would hang in the air, so the film
            // draws it on its own platform instead. Nothing is moved: when the film ends, everything is seen where it always was.
            static readonly Collider[] near = new Collider[256]; readonly Dictionary<Component, MeshRenderer[]> load = new Dictionary<Component, MeshRenderer[]>(); readonly HashSet<Component> seen = new HashSet<Component>(); readonly List<Component> left = new List<Component>();
            /// How many things rode along in the last film at most. For the test
            public static int Carried { get; private set; }
            readonly MaterialPropertyBlock props = new MaterialPropertyBlock();
            void Load()
            {
                if (!lift || !lift.deck) return; seen.Clear(); int n = Physics.OverlapBoxNonAlloc(lift.deck.position + Vector3.up * 1.1f, new Vector3(R, 1.3f, R), near, lift.deck.rotation, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var c = near[i].GetComponentInParent<ILoose>() as Component; if (!c) c = near[i].GetComponentInParent<ICargo>() as Component; near[i] = null; if (!c || c is ILoose l && l.IsCarried || c is ICargo o && o.IsCarried) continue;
                    var q = lift.deck.InverseTransformPoint(c.transform.position); if (q.x * q.x + q.z * q.z > R * R || !seen.Add(c) || load.ContainsKey(c)) continue;
                    var own = Array.FindAll(c.GetComponentsInChildren<MeshRenderer>(true), r => !r.forceRenderingOff); foreach (var r in own) r.forceRenderingOff = true; load.Add(c, own);
                }
                left.Clear(); foreach (var c in load.Keys) if (!c || !seen.Contains(c)) left.Add(c); foreach (var c in left) { Show(load[c]); load.Remove(c); }
                Carried = Mathf.Max(Carried, load.Count); var by = Matrix4x4.Translate(deck.position - lift.deck.position);
                foreach (var own in load.Values) foreach (var r in own)
                    {
                        if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue; var f = r.GetComponent<MeshFilter>(); var m = f ? f.sharedMesh : null; if (!m) continue; var mats = r.sharedMaterials; r.GetPropertyBlock(props);
                        for (int k = 0; k < m.subMeshCount && k < mats.Length; k++) if (mats[k]) Graphics.DrawMesh(m, by * r.localToWorldMatrix, mats[k], r.gameObject.layer, null, k, props, r.shadowCastingMode, r.receiveShadows);
                    }
            }
            static void Show(MeshRenderer[] own) { foreach (var r in own) if (r) r.forceRenderingOff = false; }
            public void Free() { foreach (var own in load.Values) Show(own); load.Clear(); if (deck) Destroy(deck.gameObject); if (!lift) return; foreach (var r in veiled) if (r) r.forceRenderingOff = false; lift.Hang(lift.y); }
        }
        void Hang(float at) { for (int i = 0; i < weights.Count; i++) if (weights[i]) weights[i].localPosition = home[i] + Vector3.up * -at * .5f; }

        /// Gracz jest dzieckiem platformy, wiec moze chodzic i skakac w czasie jazdy
        void Ride(bool on) { if (on && !pl.Mount && !pl.fly) pl.Ride(deck); else if (!on || pl.fly) Free(); }
        void Free() { if (pl.Mount == deck) pl.Ride(null); }
        void Set(float to) { y = to; deck.localPosition = new Vector3(0, y, 0); Hang(y); Physics.SyncTransforms(); }
        /// Stawia platforme od razu na dole albo na gorze (intro)
        public void Put(bool down) { Place(down ? BossRoom.Floor : 0); }
        void Place(float to) { Free(); go = false; v = 0; wait = -1; page.sent = -1; Set(to); }
        void OnDisable() { if (!deck || !lobby) return; if (lobby.game && pl && pl.Mount == deck) pl.Ride(null); go = false; v = 0; wait = -1; open = false; zoom = full = 0; if (page != null) page.sent = -1; y = 0; deck.localPosition = Vector3.zero; for (int i = 0; i < weights.Count; i++) if (weights[i]) weights[i].localPosition = home[i]; }

        // ---------- ekran ----------
        void LateUpdate()
        {
            if (lobby.game.busy) { if (zoom > 0 || full > 0) { zoom = full = 0; pl.locked = false; Game.Lock(true); } open = false; return; }
            if (open && full > .9f) { page.mouse = Pixel(Inp.Point); if (Inp.Esc) open = page.sent >= 0; else { if (Inp.Up) page.Row(-1); if (Inp.Down) page.Row(1); if (Inp.Use || Inp.Enter) page.Press(); if (Inp.Click) page.Click(); } } if (!open && zoom <= 0) return;
            float was = full; full = Mathf.MoveTowards(full, open && zoom >= 1 ? 1 : 0, Time.deltaTime * (open ? 2.2f : 4)); if (was <= 0 && full > 0) Game.Lock(false); if (was > 0 && full <= 0) Game.Lock(true); var c = pl.cam.transform; if (zoom <= 0) { p0 = c.localPosition; q0 = c.localRotation; } zoom = Mathf.MoveTowards(zoom, open || full > 0 ? 1 : 0, Time.deltaTime * 2.4f); pl.locked = true; float k = zoom * zoom * (3 - 2 * zoom);
            c.position = Vector3.Lerp(c.parent.TransformPoint(p0), glass.position - glass.forward * .36f, k); c.rotation = Quaternion.Slerp(c.parent.rotation * q0, glass.rotation, k); if (zoom <= 0) { c.localPosition = p0; c.localRotation = q0; pl.locked = false; }
        }
        Vector2 Pixel(Vector2 m) { if (at.width < 1) return -Vector2.one; float k = Screen.height / 900f; return new Vector2((m.x / k - at.x) / at.width * LiftPage.W, ((Screen.height - m.y) / k - at.y) / at.height * LiftPage.H); }
        float drawn;
        /// Ekran windy na cale okno. true = zaslania gre
        public bool Gui(float sw, float sh)
        {
            if (full <= 0) return false; float t = Time.time, w = Mathf.Min(sw, sh * 16 / 9), h = w * 9 / 16; at = new Rect((sw - w) / 2, (sh - h) / 2, w, h); float ox = Mathf.Clamp01(full * 2.4f), oy = Mathf.Clamp01((full - .38f) / .62f); oy = oy * oy * (3 - 2 * oy); Fill(new Rect(0, 0, sw, sh), new Color(.014f, .017f, .020f, Mathf.Clamp01(full * 3)));
            var r = new Rect(at.x + w * (1 - ox) / 2, at.y + h * (1 - Mathf.Max(oy, .006f)) / 2, w * ox, h * Mathf.Max(oy, .006f)); if (oy < .02f) { Fill(r, new Color(.88f, .95f, 1)); return true; }
            if (t > drawn + .04f || t < drawn) { page.Paint(t, Mathf.Min(.1f, t - drawn)); page.c.Send(); drawn = t; } GUI.DrawTexture(r, page.c.tex); GUI.DrawTextureWithTexCoords(r, lines, new Rect(0, 0, 1, 180)); float band = Mathf.Repeat(t * .13f, 1.3f) - .15f; Fill(new Rect(r.x, r.y + r.height * Mathf.Clamp01(band), r.width, r.height * .11f * Mathf.Clamp01((1 - band) * 9)), new Color(1, 1, 1, .02f)); return true;
        }
        static void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
    }
}
