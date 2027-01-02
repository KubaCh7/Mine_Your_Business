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
    /// Krotka scena u pracodawcy, gdy ekipa oddala za malo. Uruchamia ja LossFilm.Play w czesci nocy NightPart.Short, gdy ekran jest juz czarny, a zaraz po niej host puszcza film przegranej.
    /// Czasy, kamery i kwestie sa w ShortPlan. Obraz zalezy tylko od wieku filmu (INight.LossAge, zegar hosta), wiec wszyscy widza to samo, takze kto stoi na gorze w lobby.
    /// Pracodawca i jego pokoj sa prawdziwe (BossRoom). Nic nie idzie do sieci. Przytrzymana spacja pomija scene u siebie, jesli ten komputer juz raz ja obejrzal (Cutscenes).
    [DefaultExecutionOrder(60)]
    public class ShortFilm : MonoBehaviour
    {
        const float Hold = .7f, Bars = 62;
        /// Trwajacy film albo null. Stan dla testu
        public static ShortFilm Now { get; private set; } public ShortShot shot { get; private set; } public float t { get; private set; } public bool Ready { get; private set; }
        /// Ile kwestii i efektow zagralo w ostatnim filmie. Dla testu
        public static int Heard { get; private set; } public static int Played { get; private set; }

        Game g; Action done; Player pl; Lobby lobby; BossRoom room; Camera real, cam; MinerFace bossFace; GameObject held;
        readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>(); readonly List<Renderer> veiled = new List<Renderer>(), all = new List<Renderer>();
        AudioSource voice, ear, office; AudioClip[] says, hits; int cue, hit, talk = -1, target, paid; float said, age, hold, from = -1, leaveAt = -1; bool ended, night, lamp, spill;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() { Now = null; Heard = Played = 0; }
        /// Konczy trwajaca scene od razu i oddaje graczowi kamere
        public static void Close() { if (Now) Now.Finish(); }
        /// done oddaje ta maszyne grze i jest wolane najwyzej raz
        public static void Play(Game g, Action done)
        {
            var n = GameServices.Night; bool real = n != null && n.Part == NightPart.Short; var lift = g.lobby ? g.lobby.lift : null;
            if (Now || g.world || !lift || !lift.room || !lift.room.boss || real && n.LossSeconds < ShortPlan.Seconds * .5f) { done(); return; }
            var x = new GameObject("Film przy oddaniu").AddComponent<ShortFilm>(); Now = x; x.g = g; x.done = done; x.pl = g.player; x.lobby = g.lobby; x.room = lift.room; x.night = real; Heard = Played = 0; x.transform.SetParent(g.lobby.transform, false); var q = GameServices.Quota; if (q != null) { x.target = q.Target; x.paid = q.Earned; } x.Begin();
        }

        // ---------- przygotowanie ----------
        void Begin()
        {
            real = pl.cam; lamp = pl.lamp.enabled; spill = pl.spill.enabled; pl.lamp.enabled = pl.spill.enabled = false; var c = new GameObject("Kamera filmu") { tag = "MainCamera" }.AddComponent<Camera>(); c.CopyFrom(real); c.layerCullDistances = real.layerCullDistances; c.transform.SetParent(transform, false); c.nearClipPlane = .03f; var d = c.GetUniversalAdditionalCameraData(); d.renderPostProcessing = true; d.requiresDepthTexture = true; real.enabled = false; pl.cam = cam = c; Gfx.Watch(c);
            RenderPipelineManager.beginCameraRendering += Veil; RenderPipelineManager.endCameraRendering += Unveil;
        }
        /// Ekipa stoi przed biurkiem: w kadrze jej nie ma
        void Veil(ScriptableRenderContext x, Camera c) { if (c != cam) return; Hide(pl.transform); foreach (var p in PlayerRegistry.All) if (p != null && p.Body) Hide(p.Body); }
        void Hide(Transform body) { body.GetComponentsInChildren(true, all); foreach (var r in all) if (!r.forceRenderingOff) { r.forceRenderingOff = true; veiled.Add(r); } }
        void Unveil(ScriptableRenderContext x, Camera c) { if (veiled.Count == 0) return; foreach (var r in veiled) if (r) r.forceRenderingOff = false; veiled.Clear(); }

        IEnumerator Start()
        {
            voice = Source(false); ear = Source(false); office = Source(true); office.clip = LossFilm.Load("Intro/fx_office"); says = new AudioClip[ShortPlan.Voice.Length]; for (int i = 0; i < says.Length; i++) says[i] = LossFilm.Load("Loss/" + ShortPlan.Voice[i].clip); hits = new AudioClip[ShortPlan.Sounds.Length]; for (int i = 0; i < hits.Length; i++) hits[i] = LossFilm.Load("Intro/fx_" + ShortPlan.Sounds[i].clip);
            foreach (var c in says) if (c) c.LoadAudioData(); foreach (var c in hits) if (c) c.LoadAudioData(); if (office.clip) office.clip.LoadAudioData();
            bossFace = new MinerFace(room.boss);
            // jedna paczka zamiast calego stosu. Kto nie oddal nic, temu szef liczy puste rece
            held = new GameObject("Jedna paczka"); made.Add(held); held.transform.SetParent(room.boss.transform, false); held.transform.localScale = Vector3.one * (PaidPlan.CashSize / PaidPlan.BossSize); int one = PaidPlan.Cash.Length / PaidPlan.Bundles; if (paid > 0 || !night) for (int i = 0; i < one; i++) { var b = PaidPlan.Cash[one * (PaidPlan.Bundles / 2) + i]; LossFilm.Put(made, "Paczka", LossFilm.Cube(b.size), b.c, held.transform, 0, .15f).transform.localPosition = b.p; }
            yield return null; Ready = true;
        }
        AudioSource Source(bool loop) { var a = gameObject.AddComponent<AudioSource>(); a.spatialBlend = 0; a.playOnAwake = false; a.loop = loop; a.volume = 0; return a; }

        // ---------- przebieg ----------
        static bool Free { get { return Cutscenes.Seen(Cutscenes.Short); } }
        /// Pomija reszte filmu (spacja, test)
        public void Skip() { if (leaveAt < 0) leaveAt = 0; }
        void LateUpdate()
        {
            if (ended) return; float dt = Time.deltaTime; var n = GameServices.Night;
            // host poszedl dalej, swiat sie zmienil albo gra odebrala nam ekran
            if (night && (n == null || n.Part != NightPart.Short) || g.world || !g.cut || !room.boss) { Finish(); return; }
            age = night ? PaidFilm.Clock(age, dt, n.LossAge) : age + dt; ShortShot s; float now; bool on = ShortPlan.At(age, out s, out now); if (Ready && from < 0) from = age;
            // obejrzany: od pierwszego ujecia do ostatniej sekundy (sam koniec moze uciac host)
            if (from >= 0 && from < ShortPlan.Start(ShortShot.Look) && leaveAt < 0 && age > ShortPlan.Seconds - 1) Cutscenes.Done(Cutscenes.Short);
            if (!on) { Finish(); return; } shot = s; t = now;
            hold = Inp.Jump ? hold + dt : 0; if (hold > Hold && Free) Skip(); if (leaveAt >= 0) { leaveAt += dt; if (leaveAt > .45f) { Finish(); return; } }
            if (!Ready) return; Listen(dt); Shoot(); bossFace.Tick(ShortPlan.Mood(shot, t), Speaks && ShortPlan.BossSays(ShortPlan.Voice[talk]) ? .8f : 0, dt);
            // pokoj pracodawcy zapala sie dopiero klatke po wejsciu kamery, wiec lampy trzeba wybrac od nowa jeszcze chwile po cieciu
            if (t < .35f) lobby.look.Tick(cam.transform.position, true);
        }
        bool Speaks { get { return talk >= 0 && said < ShortPlan.Voice[talk].length; } }
        void Listen(float dt)
        {
            float open = leaveAt < 0 ? 1 : 1 - Mathf.Clamp01(leaveAt / .35f); if (talk >= 0) said += dt; bool early = age < ShortPlan.Lead; var lines = ShortPlan.Voice; var effects = ShortPlan.Sounds;
            // spozniona maszyna opuszcza to, co juz minelo
            while (!early && cue < lines.Length && ShortPlan.Start(lines[cue].shot) + lines[cue].at <= age) { if (age - ShortPlan.Start(lines[cue].shot) - lines[cue].at < .5f) { talk = cue; said = 0; voice.Stop(); if (says[cue]) { voice.clip = says[cue]; voice.Play(); Heard++; } } cue++; }
            while (!early && hit < effects.Length && ShortPlan.Start(effects[hit].shot) + effects[hit].at <= age) { if (age - ShortPlan.Start(effects[hit].shot) - effects[hit].at < .3f && hits[hit]) { ear.PlayOneShot(hits[hit], effects[hit].loud * Options.Effects); Played++; } hit++; }
            voice.volume = Options.Effects * open; ear.volume = open; office.volume = Mathf.MoveTowards(office.volume, (early ? 0 : ShortPlan.Office * (Speaks ? .5f : 1) * open) * Options.Effects, dt * 1.4f); if (office.volume > 0 && !office.isPlaying && office.clip) office.Play();
        }

        // ---------- kadr ----------
        void Shoot()
        {
            var v = ShortPlan.Camera(shot, t); cam.fieldOfView = v.fov; cam.transform.position = room.transform.TransformPoint(v.p); cam.transform.rotation = room.transform.rotation * Quaternion.LookRotation(v.at - v.p); room.Stare = ShortPlan.Stares(shot, t);
            // tuz po wejsciu kamery pokoj jeszcze spi, jest wtedy czarno
            if (!room.boss.gameObject.activeInHierarchy) return; IntroFilm.Act(room.boss, ShortPlan.Boss(shot, t)); held.transform.localPosition = ShortPlan.Held(shot, t); held.transform.localRotation = Quaternion.Euler(ShortPlan.Tilt(shot, t), 0, 0);
        }

        // ---------- koniec ----------
        void Finish() { if (ended) return; Restore(); var f = done; done = null; Destroy(gameObject); if (f != null) f(); }
        void Restore()
        {
            if (ended) return; ended = true; RenderPipelineManager.beginCameraRendering -= Veil; RenderPipelineManager.endCameraRendering -= Unveil; Unveil(default, null);
            // pracodawca zostaje w grze: dostaje z powrotem spokojna twarz i puste rece
            if (room) { room.Stare = true; if (bossFace != null && room.boss) bossFace.Tick(FaceMood.Calm, 0, 10); } if (held) held.SetActive(false);
            if (pl) { pl.lamp.enabled = lamp; pl.spill.enabled = spill; if (pl.cam == cam && real) { real.enabled = true; pl.cam = real; Gfx.Watch(real); } } if (cam) cam.enabled = false; if (Now == this) Now = null;
            if (lobby && g && !g.world) { lobby.look.Apply(lobby.spec); if (real) { real.backgroundColor = Look.Back(lobby.spec.fog); lobby.look.Tick(real.transform.position, true); } }
        }
        void OnDisable() { Restore(); }
        void OnDestroy() { Restore(); foreach (var x in made) if (x) Destroy(x); }

        // ---------- ekran ----------
        GUIStyle say, small, head, sum; static readonly Color Red = new Color(1, .42f, .30f);
        void OnGUI()
        {
            if (ended || Event.current.type != EventType.Repaint) return; float k = Screen.height / 900f, W = Screen.width / k; const float H = 900; var scale = Matrix4x4.Scale(new Vector3(k, k, 1)); GUI.matrix = scale;
            if (say == null) { var a = Resources.Load<Font>("CaveTest/MapFont"); var b = Resources.Load<Font>("CaveTest/MapTitle"); say = new GUIStyle(GUI.skin.label) { font = a, fontSize = 27, alignment = TextAnchor.MiddleCenter, wordWrap = false }; small = new GUIStyle(say) { fontSize = 17, alignment = TextAnchor.MiddleRight }; head = new GUIStyle(say) { font = b, fontSize = 96, clipping = TextClipping.Overflow }; sum = new GUIStyle(say) { fontSize = 40 }; }
            float dark = !Ready || age < ShortPlan.Lead ? 1 : Mathf.Max(ShortPlan.Dark(shot, t), leaveAt / .35f); if (dark > .003f) LossFilm.Box(new Rect(0, 0, W, H), new Color(0, 0, 0, Mathf.Clamp01(dark))); LossFilm.Box(new Rect(0, 0, W, Bars), Color.black); LossFilm.Box(new Rect(0, H - Bars, W, Bars), Color.black); if (leaveAt >= 0) return;
            if (Ready && shot == ShortShot.Look && t > ShortPlan.Stamp)
            {
                // przybite jak pieczatka: najpierw duze, potem na swoim miejscu
                float q = t - ShortPlan.Stamp, big = .8f + 1.2f * Mathf.Pow(1 - Mathf.Clamp01(q / .09f), 2), x = Mathf.Sin(q * 60) * 5 * Mathf.Exp(-q * 14); var c = Red; c.a = 1 - dark; const string word = "QUOTA NOT PAID"; GUI.matrix = scale * Matrix4x4.TRS(new Vector3(W / 2 + x, 150, 0), Quaternion.Euler(0, 0, -3), new Vector3(big, big, 1)); LossFilm.Put(new Rect(-600, -60, 1200, 120), word, head, c);
                float half = head.CalcSize(new GUIContent(word)).x / 2 + 30; foreach (float y in new[] { -66f, 60f }) LossFilm.Box(new Rect(-half, y, half * 2, 6), c); LossFilm.Box(new Rect(-half, -66, 6, 132), c); LossFilm.Box(new Rect(half - 6, -66, 6, 132), c); GUI.matrix = scale;
                float w = t - ShortPlan.Missing; if (w > 0 && target > paid) { var d = Parlor.Amber; d.a *= (1 - dark) * Mathf.Clamp01(w / .2f); LossFilm.Put(new Rect(0, 690, W, 50), "$" + paid + " of $" + target, sum, d); }
            }
            if (Speaks) LossFilm.Put(new Rect(0, H - Bars - 62, W, 44), ShortPlan.Voice[talk].text, say, Parlor.Cream); if (!Ready) return;
            if (!Free) { if (hold > .15f) { /* gorny pas: na dolnym stoja napisy */ small.fontSize = 24; LossFilm.Put(new Rect(W - 630, 12, 600, 38), Cutscenes.Locked, small, Parlor.Cream); small.fontSize = 17; } return; }
            LossFilm.Put(new Rect(W - 400, H - 50, 370, 30), "[Space] Hold to skip", small, Parlor.Faint); if (hold > 0) LossFilm.Box(new Rect(W - 30 - 160 * Mathf.Clamp01(hold / Hold), H - 18, 160 * Mathf.Clamp01(hold / Hold), 3), Parlor.Amber);
        }
    }
}
