using System;
using System.Collections;
using System.Collections.Generic;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CaveTest
{
    /// Film po splaconej normie (pierwszej, drugiej, trzeciej albo czwartej): pracodawca liczy pieniadze i podnosi norme, a gracz spi. Uruchamia go LossFilm.Play w nocy NightPart.Paid, gdy ekran jest juz czarny.
    /// Czasy, kamery, pozy i kwestie sa w PaidPlan. Obraz zalezy tylko od wieku filmu (INight.LossAge, zegar hosta), wiec wszyscy widza to samo w tej samej chwili.
    /// Pracodawca i jego pokoj sa prawdziwe (BossRoom), film ma tylko wlasna kamere, spiacego i pieniadze. Nic nie idzie do sieci.
    /// Przytrzymana spacja pomija film u siebie, jesli ten komputer juz raz go obejrzal (Cutscenes); ta maszyna czeka wtedy w ciemnosci na reszte.
    [DefaultExecutionOrder(60)]
    public class PaidFilm : MonoBehaviour
    {
        const float Hold = .7f, Bars = 62;
        /// Trwajacy film albo null. Stan dla testu
        public static PaidFilm Now { get; private set; } public PaidShot shot { get; private set; } public float t { get; private set; } public bool Ready { get; private set; } public Camera Eye => cam;
        /// Ile kwestii i efektow zagralo w ostatnim filmie. Dla testu
        public static int Heard { get; private set; } public static int Played { get; private set; }
        /// Klatki calego filmu i najdluzsza z nich po czerni z poczatku, w sekundach. Dla testu
        public static int Frames { get; private set; } public static float Longest { get; private set; }

        Game g; Action done; Player pl; Lobby lobby; BossRoom room; Camera real, cam; Miner sleeper; LossSleeper lying; MinerFace face, bossFace; GameObject held, rest, note, phone; readonly List<GameObject> piles = new List<GameObject>(); readonly GameObject[] lids = new GameObject[2];
        readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>(); readonly List<Lamp> mine = new List<Lamp>(), out_ = new List<Lamp>(); readonly List<LossPlan.Bulb> bulbs = new List<LossPlan.Bulb>(); readonly List<Renderer> veiled = new List<Renderer>(), all = new List<Renderer>();
        AudioSource voice, ear, office, clock; AudioClip[] says, hits; int cue, hit, talk = -1, next; float said, age, hold, from = -1, leaveAt = -1; bool ended, night, lamp, spill;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() { Now = null; Heard = Played = Frames = 0; Longest = 0; }
        /// done oddaje ta maszyne grze i jest wolane najwyzej raz
        public static void Play(Game g, Action done, int film = 1)
        {
            var n = GameServices.Night; bool real = n != null && n.Part == NightPart.Paid; if (!Now) PaidPlan.Film = Mathf.Clamp(real ? n.PaidFilm : film, 1, PaidPlan.Films); var lift = g.lobby ? g.lobby.lift : null;
            if (Now || g.world || !lift || !lift.room || !lift.room.boss || real && n.LossSeconds < PaidPlan.Seconds * .5f) { done(); return; }
            var x = new GameObject("Film po normie").AddComponent<PaidFilm>(); Now = x; x.g = g; x.done = done; x.pl = g.player; x.lobby = g.lobby; x.room = lift.room; x.night = real; Heard = Played = Frames = 0; Longest = 0; x.transform.SetParent(g.lobby.transform, false); var q = GameServices.Quota; if (q != null) x.next = q.Target; x.Begin();
        }

        // ---------- przygotowanie ----------
        void Begin()
        {
            real = pl.cam; lamp = pl.lamp.enabled; spill = pl.spill.enabled; pl.lamp.enabled = pl.spill.enabled = false; var c = new GameObject("Kamera filmu") { tag = "MainCamera" }.AddComponent<Camera>(); c.CopyFrom(real); c.layerCullDistances = real.layerCullDistances; c.transform.SetParent(transform, false); c.nearClipPlane = .03f; var d = c.GetUniversalAdditionalCameraData(); d.renderPostProcessing = true; d.requiresDepthTexture = true; real.enabled = false; pl.cam = cam = c; Gfx.Watch(c);
            RenderPipelineManager.beginCameraRendering += Veil; RenderPipelineManager.endCameraRendering += Unveil;
        }
        /// Prawdziwi gracze leza w lozkach: w kadrze ich nie ma
        void Veil(ScriptableRenderContext x, Camera c) { if (c != cam) return; Hide(pl.transform); foreach (var p in PlayerRegistry.All) if (p != null && p.Body) Hide(p.Body); }
        void Hide(Transform body) { body.GetComponentsInChildren(true, all); foreach (var r in all) if (!r.forceRenderingOff) { r.forceRenderingOff = true; veiled.Add(r); } }
        void Unveil(ScriptableRenderContext x, Camera c) { if (veiled.Count == 0) return; foreach (var r in veiled) if (r) r.forceRenderingOff = false; veiled.Clear(); }

        IEnumerator Start()
        {
            // po jednej rzeczy na klatke, pod czernia z poczatku filmu
            Sounds(); Lights(); yield return null;
            sleeper = Miner.Create("Spiacy", transform); if (!sleeper) { Finish(); yield break; } sleeper.SetBigHead(false); LossFilm.Rest(sleeper); LossFilm.Place(sleeper.transform, LossPlan.Bed, LossPlan.BedAhead, LossPlan.BedUp); LossFilm.Lids(sleeper, lids, made); lying = new LossSleeper(sleeper); face = new MinerFace(sleeper); face.Tick(FaceMood.Calm, 0, 10); yield return null;
            bossFace = new MinerFace(room.boss); held = Cash("Stos w rekach", room.boss.transform); held.transform.localScale = Vector3.one * (PaidPlan.CashSize / PaidPlan.BossSize); rest = Cash("Stos na biurku", room.transform); rest.transform.localPosition = PaidPlan.Rest; rest.transform.localRotation = Quaternion.Euler(0, 14, 0); rest.transform.localScale = Vector3.one * PaidPlan.CashSize; yield return null;
            // wieze ze splaconych norm: kopie tego samego stosu, po jednej wiezy na klatke
            var pillars = PaidPlan.Pillars[PaidPlan.Film - 1]; for (int k = 0; k < pillars.Length; k++)
            {
                for (int i = 0; i < pillars[k].count; i++) { var o = Instantiate(rest, room.transform); o.name = "Stos w wiezy"; made.Add(o); piles.Add(o); o.transform.localPosition = pillars[k].p + Vector3.up * (PaidPlan.Layer * i); o.transform.localRotation = Quaternion.Euler(0, PaidPlan.Askew(k, i), 0); }
                yield return null;
            }
            note = Thing("Banknot", PaidPlan.Single); note.transform.localScale = held.transform.localScale; phone = Thing("Sluchawka", PaidPlan.Phone); note.SetActive(false); phone.SetActive(false); yield return null;
            Ready = true;
        }
        GameObject Thing(string name, LossPlan.Block[] blocks)
        {
            var o = new GameObject(name); made.Add(o); o.transform.SetParent(room.boss.transform, false); foreach (var b in blocks) LossFilm.Put(made, "Klocek", LossFilm.Cube(b.size), b.c, o.transform, 0, .3f).transform.localPosition = b.p; return o;
        }
        GameObject Cash(string name, Transform parent)
        {
            var o = new GameObject(name); made.Add(o); o.transform.SetParent(parent, false); foreach (var b in PaidPlan.Cash) LossFilm.Put(made, "Paczka", LossFilm.Cube(b.size), b.c, o.transform, 0, .15f).transform.localPosition = b.p; return o;
        }
        /// Kwatera jest oswietlona tak samo jak w filmie przegranej, a jej wlasne lampy gasna na czas filmu. Pokoj pracodawcy swieci sam
        void Lights()
        {
            foreach (var b in LossPlan.Lamps)
            {
                if (b.shot != LossShot.Sleep) continue; var l = new GameObject("Swiatlo filmu").AddComponent<Light>(); l.transform.SetParent(transform, false); l.transform.localPosition = b.p; l.type = LightType.Point; l.color = b.c; l.intensity = b.i; l.range = b.range; l.shadows = LightShadows.None; l.shadowBias = .04f; l.shadowNormalBias = .3f; l.enabled = false;
                var a = new Lamp { l = l, i = b.i, p = l.transform.position, glow = 0, power = false, on = false }; mine.Add(a); bulbs.Add(b); lobby.look.lamps.Add(a);
            }
            foreach (var a in lobby.look.lamps) if (a.on && !mine.Contains(a) && Quarters.At(lobby.transform.InverseTransformPoint(a.p)) == 0) { a.on = false; out_.Add(a); }
        }
        void Sounds()
        {
            voice = Source(false); ear = Source(false); office = Source(true); clock = Source(true); office.clip = LossFilm.Load("Intro/fx_office"); clock.clip = LossFilm.Load("Intro/fx_clock");
            says = new AudioClip[PaidPlan.Voice.Length]; for (int i = 0; i < says.Length; i++) says[i] = LossFilm.Load("Loss/" + PaidPlan.Voice[i].clip); hits = new AudioClip[PaidPlan.Sounds.Length]; for (int i = 0; i < hits.Length; i++) hits[i] = LossFilm.Load("Intro/fx_" + PaidPlan.Sounds[i].clip);
            // te pliki laduja sie dopiero przy pierwszym Play i zacinaja wtedy obraz: wszystkie naraz teraz, pod czernia
            foreach (var c in says) if (c) c.LoadAudioData(); foreach (var c in hits) if (c) c.LoadAudioData(); if (office.clip) office.clip.LoadAudioData(); if (clock.clip) clock.clip.LoadAudioData();
        }
        AudioSource Source(bool loop) { var a = gameObject.AddComponent<AudioSource>(); a.spatialBlend = 0; a.playOnAwake = false; a.loop = loop; a.volume = 0; return a; }

        // ---------- przebieg ----------
        static bool Free { get { return Cutscenes.Seen(Cutscenes.PaidBy(PaidPlan.Film)); } }
        /// Pomija reszte filmu (spacja, test)
        public void Skip() { if (leaveAt < 0) leaveAt = 0; }
        void LateUpdate()
        {
            if (ended) return; float dt = Time.deltaTime; var n = GameServices.Night;
            // host skonczyl noc, swiat sie zmienil albo gra odebrala nam ekran
            if (night && (n == null || n.Part != NightPart.Paid) || g.world || !g.cut || !room.boss) { Finish(); return; }
            age = night ? Clock(age, dt, n.LossAge) : age + dt; Frames++; if (dt > Longest && age > PaidPlan.Lead) Longest = dt; PaidShot s; float now; bool on = PaidPlan.At(age, out s, out now); if (Ready && from < 0) from = age;
            // obejrzany: od pierwszego ujecia do ostatniej sekundy (sam koniec moze uciac host)
            if (from >= 0 && from < PaidPlan.Start(PaidPlan.Shots[1]) && leaveAt < 0 && age > PaidPlan.Seconds - 1) Cutscenes.Done(Cutscenes.PaidBy(PaidPlan.Film));
            if (!on) { Finish(); return; } shot = s; t = now;
            hold = Inp.Jump ? hold + dt : 0; if (hold > Hold && Free) Skip(); if (leaveAt >= 0) { leaveAt += dt; if (leaveAt > .45f) { Finish(); return; } }
            Listen(dt); if (!Ready) return; Shoot(); Faces(dt);
            // pokoj pracodawcy zapala sie dopiero klatke po wejsciu kamery, wiec lampy trzeba wybrac od nowa jeszcze chwile po cieciu
            // Zwykle lobby dostaje po pokoju pracodawcy z powrotem swoje powietrze
            if (t < .35f) { if (PaidPlan.InLobby(shot)) lobby.look.Apply(lobby.spec); lobby.look.Tick(cam.transform.position, true); }
        }
        /// Zegar hosta dochodzi z sieci i u klienta potrafi na klatke stanac albo skoczyc, a wtedy obraz szarpie. Film idzie wiec wlasnym, rownym zegarem i tylko powoli dogania hosta. Duza roznica (zacinka, pozne wejscie) = od razu na miejsce
        public static float Clock(float age, float dt, float host) { age += dt; float gap = host - age; return Mathf.Abs(gap) > .4f ? host : age + Mathf.Clamp(gap * 2 * dt, -.3f * dt, .3f * dt); }
        bool Speaks { get { return talk >= 0 && said < PaidPlan.Voice[talk].length; } }
        void Listen(float dt)
        {
            float open = leaveAt < 0 ? 1 : 1 - Mathf.Clamp01(leaveAt / .35f); if (talk >= 0) said += dt; bool early = age < PaidPlan.Lead; var lines = PaidPlan.Voice; var effects = PaidPlan.Sounds;
            // spozniona maszyna (doczytuje modele) opuszcza to, co juz minelo
            while (!early && cue < lines.Length && PaidPlan.Start(lines[cue].shot) + lines[cue].at <= age) { if (age - PaidPlan.Start(lines[cue].shot) - lines[cue].at < .5f) { talk = cue; said = 0; voice.Stop(); if (says[cue]) { voice.clip = says[cue]; voice.Play(); Heard++; } } cue++; }
            while (!early && hit < effects.Length && PaidPlan.Start(effects[hit].shot) + effects[hit].at <= age) { if (age - PaidPlan.Start(effects[hit].shot) - effects[hit].at < .3f && hits[hit]) { ear.PlayOneShot(hits[hit], effects[hit].loud * Options.Effects); Played++; } hit++; }
            float under = Speaks ? .5f : 1; voice.volume = Options.Effects * open; ear.volume = open; Bed(office, early ? 0 : PaidPlan.Office(shot) * under * open, dt); Bed(clock, early ? 0 : PaidPlan.Clock(shot) * under * open, dt);
        }
        static void Bed(AudioSource a, float to, float dt) { a.volume = Mathf.MoveTowards(a.volume, to * Options.Effects, dt * 1.4f); if (a.volume > 0 && !a.isPlaying && a.clip) a.Play(); else if (a.volume <= 0 && a.isPlaying) a.Stop(); }

        // ---------- kadr ----------
        static readonly Color Fog = new Color(.008f, .014f, .017f), Top = new Color(.050f, .072f, .082f), Low = new Color(.030f, .034f, .038f);
        void Shoot()
        {
            bool office_ = PaidPlan.InOffice(shot), bed = PaidPlan.InBed(shot); var v = PaidPlan.Camera(shot, t); var zero = office_ ? room.transform : lobby.transform; cam.fieldOfView = v.fov; cam.transform.position = zero.TransformPoint(v.p); cam.transform.rotation = zero.rotation * Quaternion.LookRotation(v.at - v.p);
            for (int i = 0; i < mine.Count; i++) { mine[i].on = bed; mine[i].i = bulbs[i].i; }
            foreach (var r in sleeper.parts) r.forceRenderingOff = !bed; for (int i = 0; i < 2; i++) { /* oko od strony kamery */ bool shut = bed && !(i == 0 && PaidPlan.Peeks(shot, t)); if (lids[i].activeSelf != shut) lids[i].SetActive(shut); }
            room.Stare = PaidPlan.Stares(shot, t); held.SetActive(PaidPlan.HasStack(shot)); rest.SetActive(office_); note.SetActive(PaidPlan.HasNote(shot, t)); phone.SetActive(PaidPlan.HasPhone(shot)); foreach (var o in piles) if (o.activeSelf != office_) o.SetActive(office_);
            if (PaidPlan.InLobby(shot)) { cam.backgroundColor = Look.Back(lobby.spec.fog); return; }
            if (bed) { lying.Pose(LossShot.Sleep, t); Look.Air(Fog, Top, Low, .012f, new Color(.2f, .2f, .2f)); Shader.SetGlobalVector("_CaveAmbSide", Vector4.zero); cam.backgroundColor = Look.Back(Fog); return; }
            // tuz po cieciu pokoj jeszcze spi, jest wtedy czarno
            if (!room.boss.gameObject.activeInHierarchy) return; IntroFilm.Act(room.boss, PaidPlan.Boss(shot, t)); held.transform.localPosition = PaidPlan.Held(shot, t); held.transform.localRotation = Quaternion.Euler(PaidPlan.Tilt(shot, t), 0, 0);
            if (note.activeSelf) { note.transform.localPosition = PaidPlan.NoteAt(t); note.transform.localRotation = Quaternion.Euler(PaidPlan.NoteTilt, 0, 0); } if (phone.activeSelf) { phone.transform.localPosition = PaidPlan.PhoneAt(t); phone.transform.localRotation = Quaternion.Euler(-8, 0, 0); }
        }
        void Faces(float dt) { if (PaidPlan.InOffice(shot)) bossFace.Tick(PaidPlan.Mood(shot, t), Speaks && PaidPlan.BossSays(PaidPlan.Voice[talk]) ? .8f : 0, dt); }

        // ---------- koniec ----------
        void Finish() { if (ended) return; Restore(); var f = done; done = null; Destroy(gameObject); if (f != null) f(); }
        void Restore()
        {
            if (ended) return; ended = true; RenderPipelineManager.beginCameraRendering -= Veil; RenderPipelineManager.endCameraRendering -= Unveil; Unveil(default, null); if (lobby && lobby.look != null) { foreach (var a in mine) lobby.look.lamps.Remove(a); foreach (var a in out_) a.on = true; }
            // pracodawca zostaje w grze: dostaje z powrotem spokojna twarz i puste rece
            if (room) { room.Stare = true; if (bossFace != null && room.boss) bossFace.Tick(FaceMood.Calm, 0, 10); } if (held) held.SetActive(false); if (rest) rest.SetActive(false); if (note) note.SetActive(false); if (phone) phone.SetActive(false); foreach (var o in piles) if (o) o.SetActive(false);
            if (pl) { pl.lamp.enabled = lamp; pl.spill.enabled = spill; if (pl.cam == cam && real) { real.enabled = true; pl.cam = real; Gfx.Watch(real); } } if (cam) cam.enabled = false; if (Now == this) Now = null;
            if (lobby && g && !g.world) { lobby.look.Apply(lobby.spec); if (real) { real.backgroundColor = Look.Back(lobby.spec.fog); lobby.look.Tick(real.transform.position, true); } }
        }
        void OnDisable() { Restore(); }
        void OnDestroy() { Restore(); foreach (var x in made) if (x) Destroy(x); }

        // ---------- ekran ----------
        GUIStyle say, small, head, sum; static readonly Color Green = new Color(.45f, .95f, .50f);
        void OnGUI()
        {
            if (ended || Event.current.type != EventType.Repaint) return; float k = Screen.height / 900f, W = Screen.width / k; const float H = 900; var scale = Matrix4x4.Scale(new Vector3(k, k, 1)); GUI.matrix = scale;
            if (say == null) { var a = Resources.Load<Font>("CaveTest/MapFont"); var b = Resources.Load<Font>("CaveTest/MapTitle"); say = new GUIStyle(GUI.skin.label) { font = a, fontSize = 27, alignment = TextAnchor.MiddleCenter, wordWrap = false }; small = new GUIStyle(say) { fontSize = 17, alignment = TextAnchor.MiddleRight }; head = new GUIStyle(say) { font = b, fontSize = 96, clipping = TextClipping.Overflow }; sum = new GUIStyle(say) { fontSize = 40 }; }
            float dark = !Ready || age < PaidPlan.Lead ? 1 : Mathf.Max(PaidPlan.Dark(shot, t), leaveAt / .35f); if (dark > .003f) LossFilm.Box(new Rect(0, 0, W, H), new Color(0, 0, 0, Mathf.Clamp01(dark))); LossFilm.Box(new Rect(0, 0, W, Bars), Color.black); LossFilm.Box(new Rect(0, H - Bars, W, Bars), Color.black); if (leaveAt >= 0) return;
            if (Ready && PaidPlan.Stamped(shot) && t > PaidPlan.Stamp)
            {
                // przybite jak pieczatka: najpierw duze, potem na swoim miejscu
                float q = t - PaidPlan.Stamp, big = .8f + 1.2f * Mathf.Pow(1 - Mathf.Clamp01(q / .09f), 2), x = Mathf.Sin(q * 60) * 5 * Mathf.Exp(-q * 14); var c = Green; c.a = 1 - dark; const string word = "QUOTA PAID"; GUI.matrix = scale * Matrix4x4.TRS(new Vector3(W / 2 + x, 150, 0), Quaternion.Euler(0, 0, -2), new Vector3(big, big, 1)); LossFilm.Put(new Rect(-500, -60, 1000, 120), word, head, c);
                float half = head.CalcSize(new GUIContent(word)).x / 2 + 30; foreach (float y in new[] { -66f, 60f }) LossFilm.Box(new Rect(-half, y, half * 2, 6), c); LossFilm.Box(new Rect(-half, -66, 6, 132), c); LossFilm.Box(new Rect(half - 6, -66, 6, 132), c); GUI.matrix = scale;
                float w = t - PaidPlan.Next; if (w > 0 && next > 0) { var d = Parlor.Amber; d.a *= (1 - dark) * Mathf.Clamp01(w / .2f); LossFilm.Put(new Rect(0, 690, W, 50), "Next quota: $" + next, sum, d); }
            }
            if (Speaks) LossFilm.Put(new Rect(0, H - Bars - 62, W, 44), PaidPlan.Voice[talk].text, say, Parlor.Cream); if (!Ready) return;
            if (!Free) { if (hold > .15f) { /* gorny pas: na dolnym stoja napisy */ small.fontSize = 24; LossFilm.Put(new Rect(W - 630, 12, 600, 38), Cutscenes.Locked, small, Parlor.Cream); small.fontSize = 17; } return; }
            LossFilm.Put(new Rect(W - 400, H - 50, 370, 30), "[Space] Hold to skip", small, Parlor.Faint); if (hold > 0) LossFilm.Box(new Rect(W - 30 - 160 * Mathf.Clamp01(hold / Hold), H - 18, 160 * Mathf.Clamp01(hold / Hold), 3), Parlor.Amber);
        }
    }
}
