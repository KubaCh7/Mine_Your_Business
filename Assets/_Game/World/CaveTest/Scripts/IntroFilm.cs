using System;
using System.Collections;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CaveTest
{
    /// Intro po kliknieciu Play: Janusz dostaje list o czynszu, podpisuje umowe u pracodawcy i jedzie winda na gore, gdzie zaczyna sie gra.
    /// Czasy, kamery i pozy sa w IntroPlan, tresc kartek w IntroPaper, mieszkanie w IntroSet. Menu uruchamia film przez Game.Intro.
    /// Przytrzymana spacja pomija calosc, E przewija kartke.
    [DefaultExecutionOrder(60)]
    public class IntroFilm : MonoBehaviour
    {
        const float Hold = .7f, Bars = 62;
        /// Trwajace intro albo null. Stan dla testu
        public static IntroFilm Now { get; private set; } public Shot shot { get; private set; } public float t { get; private set; } public bool Ready { get; private set; }
        Game g; Action done; Player pl; Lobby lobby; Lift lift; IntroSet set; Miner actor; public Miner Actor { get { return actor; } } float fov, dark = 1, held, leaveAt = -1, topAt = -1, clock; bool lamp, spill, ended, fresh; Light front; readonly System.Collections.Generic.List<Lamp> haze = new System.Collections.Generic.List<Lamp>(); readonly System.Collections.Generic.List<float> was = new System.Collections.Generic.List<float>(); AudioSource voice; IntroSounds fx; AudioClip[] says; MinerFace face, bossFace; int cue, talk = -1; float said;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() { Now = null; Game.Intro = Play; }
        /// Wejscie z menu. done oddaje sterowanie graczowi i jest wolane dokladnie raz
        public static void Play(Game g, Action done)
        {
            if (Now) return; var x = new GameObject("Intro").AddComponent<IntroFilm>(); Now = x; x.g = g; x.done = done; Heard = 0; x.pl = g.player; x.lobby = g.lobby; x.lift = g.lobby.lift; x.fov = x.pl.cam.fieldOfView; x.lamp = x.pl.lamp.enabled; x.spill = x.pl.spill.enabled; x.pl.lamp.enabled = x.pl.spill.enabled = false; if (g.Net) x.Part();
        }

        // ---------- gra sieciowa ----------
        // Winda i cialo gracza naleza tam do wszystkich, wiec film ich nie rusza: ma wlasna platforme (Lift.Twin), wlasne miejsce aktora i wlasna kamere, a cialo czeka w lobby.
        Lift.Twin twin; Transform stand; Camera real; readonly System.Collections.Generic.List<Renderer> veiled = new System.Collections.Generic.List<Renderer>(), all = new System.Collections.Generic.List<Renderer>();
        Transform Body { get { return stand ? stand : pl.transform; } } float LiftY { get { return twin != null ? twin.Y : lift.Y; } } int LiftMoving { get { return twin != null ? twin.Moving : lift.Moving; } }
        void Part()
        {
            transform.SetParent(g.transform, false); stand = pl.stand = new GameObject("Miejsce aktora").transform; stand.SetParent(transform, false); if (lift) twin = new Lift.Twin(lift);
            real = pl.cam; var c = new GameObject("Kamera filmu") { tag = "MainCamera" }.AddComponent<Camera>(); c.CopyFrom(real); c.layerCullDistances = real.layerCullDistances; c.transform.SetParent(transform, true); var d = c.GetUniversalAdditionalCameraData(); d.renderPostProcessing = true; d.requiresDepthTexture = true; real.enabled = false; pl.cam = c; Gfx.Watch(c);
            RenderPipelineManager.beginCameraRendering += Veil; RenderPipelineManager.endCameraRendering += Unveil;
        }
        /// Rece przed oczami i wlasne cialo gracza nie wchodza w kadr. Chowa je tylko na czas rysowania filmu, bo kod gracza tez wlacza i wylacza swoje czesci
        void Veil(ScriptableRenderContext x, Camera c) { if (!pl || c != pl.cam || c == real) return; pl.GetComponentsInChildren(true, all); foreach (var r in all) if (!r.forceRenderingOff) { r.forceRenderingOff = true; veiled.Add(r); } }
        void Unveil(ScriptableRenderContext x, Camera c) { if (veiled.Count == 0) return; foreach (var r in veiled) if (r) r.forceRenderingOff = false; veiled.Clear(); }
        /// Oddaje graczowi jego kamere i cialo, a wszystkim prawdziwa winde
        void Rejoin()
        {
            if (!stand) return; RenderPipelineManager.beginCameraRendering -= Veil; RenderPipelineManager.endCameraRendering -= Unveil; if (twin != null) twin.Free(); twin = null; if (pl) { if (pl.cam && pl.cam != real) Destroy(pl.cam.gameObject); pl.stand = null; if (real) { real.enabled = true; pl.cam = real; Gfx.Watch(real); } } Destroy(stand.gameObject); stand = null;
        }
        void OnDisable() { Rejoin(); }
        void Move(Vector3 p, float yaw) { if (stand) { stand.SetParent(transform, true); stand.SetPositionAndRotation(p, Quaternion.Euler(0, yaw, 0)); } else pl.Teleport(p, yaw); }
        void Lower() { if (twin != null) twin.Put(true); else lift.Put(true); }
        void Raise() { if (twin != null) { stand.SetParent(twin.deck, true); twin.Send(false); } else lift.Send(false); }
        IEnumerator Start()
        {
            // jedna klatka czerni, zanim wczytaja sie modele
            yield return null; if (!lift || !lift.room || !lift.room.boss) { Finish(true); yield break; } set = IntroSet.Create(lobby); actor = set ? Miner.Create("Janusz", set.transform) : null; if (!actor) { Finish(true); yield break; }
            foreach (var r in actor.parts) r.updateWhenOffscreen = true; face = new MinerFace(actor); bossFace = new MinerFace(lift.room.boss); Seat(set.transform, IntroPlan.Seat, 180); set.part["umowa"].gameObject.SetActive(false); set.part["dlugopis"].gameObject.SetActive(false);
            var o = new GameObject("Dzwiek"); o.transform.SetParent(transform, false); voice = o.AddComponent<AudioSource>(); voice.spatialBlend = 0; voice.playOnAwake = false; says = new AudioClip[IntroPlan.Voice.Length]; for (int i = 0; i < says.Length; i++) { says[i] = Resources.Load<AudioClip>("CaveTest/Intro/" + IntroPlan.Voice[i].clip); if (!says[i]) Debug.LogError("CaveTest: brak nagrania lektora " + IntroPlan.Voice[i].clip + " (git lfs pull?), zostaje sam napis"); }
            fx = new IntroSounds(o); yield return StartCoroutine(set.People());
            yield return null; Ready = fresh = true;
        }
        void OnDestroy() { if (set) Destroy(set.gameObject); if (actor) Destroy(actor.gameObject); if (Now == this) Now = null; }

        // ---------- przebieg ----------
        void Seat(Transform parent, Vector3 p, float yaw) { var a = actor.transform; a.SetParent(parent, false); a.localPosition = p; a.localRotation = Quaternion.Euler(0, yaw, 0); }
        void Next() { shot++; t = 0; fresh = true; Cut(); }
        /// Ile nagran lektora zagralo w ostatnim filmie. Dla testu
        public static int Heard { get; private set; }
        /// Lektor: puszcza nagrania po kolei. Te z ujecia, ktore gracz przewinal, przepadaja
        void Talk(float dt)
        {
            if (talk >= 0) said += dt; var all = IntroPlan.Voice;
            while (cue < all.Length && (all[cue].shot < shot || all[cue].shot == shot && t >= all[cue].at)) { if (all[cue].shot == shot) { talk = cue; said = 0; voice.Stop(); if (says[cue]) { voice.clip = says[cue]; voice.Play(); Heard++; } } cue++; }
            float open = leaveAt < 0 ? 1 : 1 - Mathf.Clamp01(dark); voice.volume = Options.Effects * open; fx.Tick(shot, t, dt, talk >= 0 && said < all[talk].length, LiftMoving != 0, open);
        }
        /// Urywa zdanie, gdy gracz przewinal kartke, i pomija reszte zdan o tej kartce
        void Hush() { talk = -1; voice.Stop(); fx.Hush(); while (cue < IntroPlan.Voice.Length && IntroPlan.Voice[cue].shot == shot) cue++; }
        /// Pominac film albo przewinac kartke moze tylko ten, kto widzial juz cale intro
        static bool Free { get { return Cutscenes.Seen(Cutscenes.Intro); } }
        /// Pomija reszte filmu (spacja, test)
        public void Skip() { if (leaveAt < 0) leaveAt = 0; }
        /// Zmiana miejsca akcji na poczatku ujecia
        void Cut()
        {
            if (shot == Shot.Office) { Move(lift.room.transform.TransformPoint(BossPlan.Mark) + Vector3.up * .03f, 0); Lower(); Seat(lift.room.transform, BossPlan.Mark, 0); set.gameObject.SetActive(false); }
            else if (shot == Shot.Leave) { Move(new Vector3(0, BossRoom.Floor + .05f, 0), 0); Seat(Body, Vector3.zero, 0); Raise(); Shaft(); }
            // na platformie odwraca sie w strone, w ktora bedzie patrzyl gracz
            else if (shot == Shot.Ride) { if (!stand) pl.Face(Vector3.left); Body.rotation = Quaternion.Euler(0, -90, 0); front.intensity = 2; }
        }
        /// Jazda winda: lampka z przodu, zeby Janusza bylo widac, i bez poswiaty lamp na osi szybu, bo kamera przejezdza prosto przez nie
        void Shaft()
        {
            front = new GameObject("Swiatlo filmowe").AddComponent<Light>(); front.transform.SetParent(Body, false); front.transform.localPosition = new Vector3(-1.1f, 2.5f, 2.6f); front.type = LightType.Point; front.color = new Color(1, .90f, .76f); front.intensity = 5; front.range = 6; front.shadows = LightShadows.None;
            foreach (var a in lobby.look.lamps) if (a.p.x * a.p.x + a.p.z * a.p.z < 1 && a.p.y < 0 && a.p.y > BossRoom.Floor + 6) { haze.Add(a); was.Add(a.glow); a.glow = 0; }
        }
        void LateUpdate()
        {
            // siec: pociag odjechal z ekipa albo cos stalo sie z cialem, wiec film sie konczy
            if (!ended && stand && (g.busy || g.world || !g.Alive)) { Finish(true); return; }
            if (ended || !Ready) return; float dt = Mathf.Min(Time.deltaTime, .05f); clock += dt; t += dt; if (twin != null) twin.Tick(dt);
            held = Inp.Jump ? held + dt : 0; if (held > Hold && Free) Skip(); if (leaveAt >= 0) { leaveAt += dt; dark = Mathf.Max(dark, leaveAt / .35f); if (leaveAt > .45f) { Finish(true); return; } }
            else Fade(dt);
            float end = IntroPlan.Length(shot); if (IntroPlan.Paper(shot) && t > 1.2f && t < end - .35f && Free && Inp.Use) { t = end - .35f; Hush(); } Talk(dt);
            if (shot == Shot.Eyes) { if (LiftMoving == 0) { if (topAt < 0) topAt = 0; topAt += dt; if (topAt > .25f && t > IntroPlan.IntoEyes) { Cutscenes.Done(Cutscenes.Intro); /* cialo z sieci stoi w lobby, nie na windzie: krotka czern zamiast plynnego przejscia */ if (stand) Skip(); else { Finish(false); return; } } } if (t > end) { Cutscenes.Done(Cutscenes.Intro); Finish(true); return; } } else if (t >= end) Next();
            Shoot(); Faces(dt); if (fresh) { fresh = false; lobby.look.Tick(pl.cam.transform.position, true); }
        }
        /// Czern miedzy miejscami akcji: na starcie, przed pokojem pracodawcy i przed winda
        void Fade(float dt)
        {
            float left = IntroPlan.Length(shot) - t; bool blind = (shot == Shot.Dark || shot == Shot.Order) && left < .45f, open = t < .12f && (shot == Shot.Office || shot == Shot.Leave); dark = Mathf.MoveTowards(dark, blind || open ? 1 : 0, dt * (blind ? 3.2f : shot == Shot.Home ? .9f : 2.4f)); if (open) dark = 1;
        }

        // ---------- kadr ----------
        void Shoot()
        {
            var cam = pl.cam; bool home = IntroPlan.AtHome(shot); float up = LiftY - BossRoom.Floor; var v = IntroPlan.Camera(shot, t, up); Vector3 zero = home ? set.transform.position : IntroPlan.InOffice(shot) || shot == Shot.Leave ? lift.room.transform.position : new Vector3(0, LiftY, 0);
            if (shot == Shot.Eyes) Enter(cam); else { cam.fieldOfView = v.fov; cam.transform.position = zero + v.p; cam.transform.rotation = Quaternion.LookRotation(v.at - v.p); }
            if (home)
            {
                set.Air(cam); set.Live(clock); set.Power(IntroPlan.Lit(shot, t)); set.Set("herbata", IntroPlan.Tea(shot, t)); set.Set("list", IntroPlan.List(shot, t)); set.Set("koperta", IntroPlan.Mail(shot, t)); set.part["klapka"].localRotation = Quaternion.Euler(0, 0, shot == Shot.Door ? -IntroPlan.Flap(t) : 0);
            }
            if (actor && actor.gameObject.activeSelf) Act(actor, home ? IntroPlan.Sit(shot, t) : IntroPlan.Stand(shot, t)); if (shot == Shot.Order) Act(lift.room.boss, IntroPlan.Point(t));
        }
        /// Miny, te same co u graczy w grze. Pracodawca rusza ustami, gdy lektor mowi jego kwestie
        void Faces(float dt)
        {
            face.Tick(IntroPlan.Mood(shot, t), 0, dt); if (!IntroPlan.InOffice(shot)) return; bool says = talk >= 0 && said < IntroPlan.Voice[talk].length && IntroPlan.BossSays(IntroPlan.Voice[talk]); bossFace.Tick(IntroPlan.BossMood(shot, t), says ? .8f : 0, dt);
        }
        /// Kamera wchodzi zza plecow do glowy gracza i juz tam zostaje
        void Enter(Camera cam)
        {
            float k = IntroPlan.Ease(t / IntroPlan.IntoEyes); var eye = Body.position + Vector3.up * 1.62f; var from = Body.position + IntroPlan.Behind; cam.fieldOfView = Mathf.Lerp(50, fov, k); if (k >= 1 && stand) cam.transform.SetPositionAndRotation(eye, stand.rotation); else if (k >= 1) { cam.transform.localPosition = new Vector3(0, 1.62f, 0); cam.transform.localRotation = Quaternion.identity; } else { cam.transform.position = Vector3.Lerp(from, eye, k); cam.transform.rotation = Quaternion.Slerp(Quaternion.LookRotation(new Vector3(-1.75f, -.35f, .55f)), Body.rotation, k); }
            // zanim kamera dotknie wlosow, znika aktor, a zostaje cialo gracza bez glowy
            front.intensity = 2 * (1 - k); if (actor.gameObject.activeSelf && (cam.transform.position - eye).magnitude < .75f) { actor.gameObject.SetActive(false); if (!stand) { pl.lamp.enabled = lamp; pl.spill.enabled = spill; } }
        }

        // ---------- pozy ----------
        /// Naklada poze na animacje stania. Kierunki sa w ukladzie postaci, wiec dziala tez dla wiekszego pracodawcy
        public static void Act(Miner m, IntroPlan.Pose p)
        {
            var b = m.pose; var r = b.root; if (p.sit) b.hips.position = r.TransformPoint(p.hips); if (p.lean != 0) { float a = p.lean * Mathf.Deg2Rad; Turn(b.spine, b.neck, r.TransformDirection(new Vector3(0, Mathf.Cos(a), Mathf.Sin(a)))); }
            if (p.sit) for (int i = 0; i < 2; i++) { float k = i == 0 ? 1 : -1; Turn(b.th[i], b.sh[i], r.TransformDirection(new Vector3(.16f * k, -.2f, 1))); Turn(b.sh[i], b.ft[i], r.TransformDirection(new Vector3(.03f * k, -1, -.05f))); Turn(b.ft[i], b.toe[i], r.TransformDirection(new Vector3(.1f * k, -.72f, 1))); }
            b.head.rotation = Quaternion.AngleAxis(p.yaw, r.up) * Quaternion.AngleAxis(p.pitch, r.right) * b.head.rotation; if (p.arms <= 0) return;
            for (int i = 0; i < 2; i++)
            {
                var to = i == 0 ? p.right : p.left; if (to == Vector3.zero) continue; float k = i == 0 ? 1 : -1; var h = b.ha[i]; var was = h.rotation; Driver.Reach(b.ua[i], b.la[i], h, Vector3.Lerp(h.position, r.TransformPoint(to), p.arms), r.TransformDirection(new Vector3(.7f * k, -1, 0)));
                // dlon jest przedluzeniem przedramienia; obracamy ja tak, zeby palce wskazywaly kierunek z planu
                var palm = r.TransformDirection(i == 0 ? p.palmR : p.palmL).normalized; var now = (h.position - b.la[i].position).normalized; h.localRotation = Quaternion.identity; var straight = h.rotation; h.rotation = Quaternion.Slerp(was, Quaternion.FromToRotation(now, palm) * straight, p.arms);
            }
        }
        static void Turn(Transform bone, Transform end, Vector3 dir) { bone.rotation = Quaternion.FromToRotation(end.position - bone.position, dir) * bone.rotation; }

        // ---------- koniec ----------
        /// cut = film przerwany: gracz staje na zwyklym miejscu startu. Inaczej stoi na windzie i gra plynnie przejmuje jego oczy
        void Finish(bool cut)
        {
            if (ended) return; ended = true; bool shared = stand; Rejoin(); /* pracodawca zostaje w grze, wiec dostaje z powrotem spokojna twarz */ if (bossFace != null && lift && lift.room && lift.room.boss) bossFace.Tick(FaceMood.Calm, 0, 10); if (front) Destroy(front.gameObject); for (int i = 0; i < haze.Count; i++) haze[i].glow = was[i]; var c = pl.cam.transform; if (actor) actor.gameObject.SetActive(false); if (set) set.gameObject.SetActive(false); if (!shared && lift && (cut || lift.Moving != 0)) { cut = true; lift.Put(false); } pl.cam.fieldOfView = fov; pl.lamp.enabled = lamp; pl.spill.enabled = spill;
            if (shared) { if (!g.world && !g.busy) g.fade = 1; } else { if (cut) { pl.Teleport(Lobby.Spawn, -90); g.fade = 1; } c.localPosition = new Vector3(0, 1.62f, 0); c.localRotation = Quaternion.identity; } if (!g.world) { lobby.look.Apply(lobby.spec); pl.cam.backgroundColor = Look.Back(lobby.spec.fog); lobby.look.Tick(c.position, true); } var f = done; done = null; Destroy(gameObject); if (f != null) f();
        }

        // ---------- ekran ----------
        GUIStyle say, small, left, line, head;
        void OnGUI()
        {
            if (ended || Event.current.type != EventType.Repaint) return; float k = Screen.height / 900f, W = Screen.width / k; const float H = 900; var scale = Matrix4x4.Scale(new Vector3(k, k, 1)); GUI.matrix = scale;
            if (say == null) { var a = Resources.Load<Font>("CaveTest/MapFont"); var b = Resources.Load<Font>("CaveTest/MapTitle"); say = new GUIStyle(GUI.skin.label) { font = a, fontSize = 27, alignment = TextAnchor.MiddleCenter, wordWrap = false }; small = new GUIStyle(say) { fontSize = 17, alignment = TextAnchor.MiddleRight }; left = new GUIStyle(small) { alignment = TextAnchor.MiddleLeft }; line = new GUIStyle(say) { padding = new RectOffset(), clipping = TextClipping.Overflow }; head = new GUIStyle(line) { font = b }; }
            // pasy jak w kinie; pod koniec odjezdzaja, bo zaczyna sie gra
            float bar = Bars * (shot == Shot.Eyes ? 1 - IntroPlan.Ease((t - 1) / 1.6f) : 1); if (IntroPlan.Paper(shot)) { Box(new Rect(0, 0, W, H), new Color(.02f, .018f, .016f, .55f * Slide())); Sheet(W, scale); GUI.matrix = scale; }
            Box(new Rect(0, 0, W, bar), Color.black); Box(new Rect(0, H - bar, W, bar), Color.black); if (Ready) { string s = talk < 0 ? "" : IntroPlan.Line(IntroPlan.Voice[talk], said); /* przy kartce napis schodzi na dolny pas, zeby jej nie zaslanial */ if (s != "") { Put(new Rect(0, IntroPlan.Paper(shot) ? H - 53 : H - Bars - 62, W, 44), s, say, Parlor.Cream); } }
            if (dark > .003f) Box(new Rect(0, 0, W, H), new Color(0, 0, 0, Mathf.Clamp01(dark)));
            if (Ready && shot != Shot.Eyes && leaveAt < 0 && !Free) { if (held > .15f) { /* gorny pas: na dolnym stoja napisy */ small.fontSize = 24; Put(new Rect(W - 630, 12, 600, 38), Cutscenes.Locked, small, Parlor.Cream); small.fontSize = 17; } }
            else if (Ready && shot != Shot.Eyes && leaveAt < 0) { Put(new Rect(W - 400, H - 50, 370, 30), "[Space] Hold to skip", small, Parlor.Faint); if (held > 0) Box(new Rect(W - 30 - 160 * Mathf.Clamp01(held / Hold), H - 18, 160 * Mathf.Clamp01(held / Hold), 3), Parlor.Amber); if (IntroPlan.Paper(shot) && t > 1.2f) Put(new Rect(30, H - 50, 370, 30), "[E] Continue", left, Parlor.Cream); }
        }
        /// Kartka wjezdza z dolu i na koncu odjezdza
        float Slide() { return Mathf.Min(IntroPlan.Ease(t / .45f), IntroPlan.Ease((IntroPlan.Length(shot) - t) / .35f)); }
        void Sheet(float W, Matrix4x4 scale)
        {
            float on = Slide(), z = 760 / IntroPaper.H; bool letter = shot == Shot.Letter; float shake = !letter && t > IntroPaper.Hit ? Mathf.Sin((t - IntroPaper.Hit) * 60) * 5 * Mathf.Exp(-(t - IntroPaper.Hit) * 14) : 0;
            var at = new Vector3(W / 2 + shake, 450 + 900 * (1 - on), 0); var m = scale * Matrix4x4.TRS(at, Quaternion.Euler(0, 0, letter ? -1.6f : 1.2f), new Vector3(z, z, 1)) * Matrix4x4.Translate(new Vector3(-IntroPaper.W / 2, -IntroPaper.H / 2, 0)); GUI.matrix = m;
            Box(new Rect(9, 12, IntroPaper.W, IntroPaper.H), new Color(0, 0, 0, .45f)); Box(new Rect(0, 0, IntroPaper.W, IntroPaper.H), IntroPaper.Sheet); for (int i = 1; i < 3; i++) { Box(new Rect(0, IntroPaper.H * i / 3, IntroPaper.W, 2), new Color(.55f, .48f, .36f, .35f)); Box(new Rect(0, IntroPaper.H * i / 3 + 2, IntroPaper.W, 5), new Color(1, 1, 1, .22f)); }
            if (items == null || itemsOf != shot) { itemsOf = shot; items = letter ? IntroPaper.Letter() : IntroPaper.Contract(); }
            foreach (var i in items)
            {
                if (t < i.from) continue; if (i.kind == IntroPaper.Kind.Box) { Box(new Rect(i.x, i.y, i.w, i.h), i.c); continue; }
                var s = i.kind == IntroPaper.Kind.Text ? line : head; s.fontSize = i.size;
                if (i.kind != IntroPaper.Kind.Stamp) { s.alignment = i.align < 0 ? TextAnchor.MiddleLeft : i.align > 0 ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter; Ink(new Rect(i.x, i.y, i.w, i.h), i.text, s, i.c); continue; }
                // pieczatka spada z gory: najpierw duza, potem przybita
                float big = i.from > 0 ? 1 + 1.4f * Mathf.Pow(1 - Mathf.Clamp01((t - i.from) / .09f), 2) : 1; GUI.matrix = m * Matrix4x4.TRS(new Vector3(i.x, i.y, 0), Quaternion.Euler(0, 0, -11), new Vector3(big, big, 1)); s.alignment = TextAnchor.MiddleCenter; float w = s.CalcSize(new GUIContent(i.text)).x / 2 + 14, h = i.size * .8f; Ink(new Rect(-w, -h, w * 2, h * 2), i.text, s, i.c); Box(new Rect(-w, -h, w * 2, 4), i.c); Box(new Rect(-w, h - 4, w * 2, 4), i.c); Box(new Rect(-w, -h, 4, h * 2), i.c); Box(new Rect(w - 4, -h, 4, h * 2), i.c); GUI.matrix = m;
            }
            if (letter) return; int n = (int)(Mathf.Clamp01((t - IntroPaper.Sign0) / (IntroPaper.Sign1 - IntroPaper.Sign0)) * 260); for (int i = 0; i < n; i++) { var p = IntroPaper.Pen(i / 260f); Box(new Rect(p.x - 1.5f, p.y - 1.5f, 3, 3), IntroPaper.Blue); }
        }
        System.Collections.Generic.List<IntroPaper.Item> items; Shot itemsOf;
        static void Ink(Rect r, string s, GUIStyle g, Color c) { GUI.color = c; GUI.Label(r, s, g); GUI.color = Color.white; }
        static void Put(Rect r, string s, GUIStyle g, Color c) { Ink(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), s, g, new Color(0, 0, 0, .8f * c.a)); Ink(r, s, g, c); }
        static void Box(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
    }
}
