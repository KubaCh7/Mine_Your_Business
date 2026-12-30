using System;
using System.Collections;
using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CaveTest
{
    /// Film przegranej: ekipa zasnela z niezaplacona norma, w nocy przychodza ludzie szefa. Gra wola go przez Game.Loss na kazdej maszynie, gdy ekran jest juz czarny.
    /// Czasy, kamery, pozy i kwestie sa w LossPlan. Obraz zalezy tylko od wieku filmu (INight.LossAge, zegar hosta), wiec wszyscy widza to samo w tej samej chwili.
    /// Nikt naprawde nie ginie i nic nie idzie do sieci: film ma wlasna kamere i wlasnych aktorow, a ciala graczy leza w tym czasie w lozkach i sa schowane tylko dla tej kamery.
    /// Przytrzymana spacja pomija film u siebie; ta maszyna czeka wtedy w ciemnosci na reszte.
    [DefaultExecutionOrder(60)]
    public class LossFilm : MonoBehaviour
    {
        const float Hold = .7f, Bars = 62;
        /// Trwajacy film albo null. Stan dla testu
        public static LossFilm Now { get; private set; } public LossShot shot { get; private set; } public float t { get; private set; } public bool Ready { get; private set; }
        /// Ile kwestii i efektow zagralo w ostatnim filmie. Dla testu
        public static int Heard { get; private set; } public static int Played { get; private set; }

        Game g; Action done; Player pl; Lobby lobby; Camera real, cam; Miner sleeper, hatter; readonly Miner[] men = new Miner[LossPlan.Men]; readonly List<Transform> helmets = new List<Transform>(); readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>(); GameObject pillow; readonly GameObject[] lids = new GameObject[2];
        readonly List<Lamp> mine = new List<Lamp>(), out_ = new List<Lamp>(); readonly List<Renderer> veiled = new List<Renderer>(), all = new List<Renderer>(); AudioSource voice, ear, clock, hum; AudioClip[] says, hits; int cue, hit, talk = -1; float said, age, held, leaveAt = -1; bool ended, night, first = true, wide, lamp, spill; int target, paid;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() { Now = null; Heard = Played = 0; Game.Loss = Play; }
        /// done oddaje ta maszyne grze i jest wolane najwyzej raz
        public static void Play(Game g, Action done)
        {
            var n = GameServices.Night; bool real = n != null && n.Part == NightPart.Loss;
            // testy innych rzeczy skracaja noc do kilku sekund: na film nie ma tam czasu
            if (Now || g.world || !g.lobby || real && n.LossSeconds < LossPlan.Seconds * .5f) { done(); return; }
            var x = new GameObject("Film przegranej").AddComponent<LossFilm>(); Now = x; x.g = g; x.done = done; x.pl = g.player; x.lobby = g.lobby; x.night = real; Heard = Played = 0; x.transform.SetParent(g.lobby.transform, false); var q = GameServices.Quota; if (q != null) { x.target = q.Target; x.paid = q.Earned; } x.Begin();
        }

        // ---------- przygotowanie ----------
        /// Wlasna kamera, tak jak intro w grze sieciowej
        void Begin()
        {
            real = pl.cam; lamp = pl.lamp.enabled; spill = pl.spill.enabled; pl.lamp.enabled = pl.spill.enabled = false; var c = new GameObject("Kamera filmu") { tag = "MainCamera" }.AddComponent<Camera>(); c.CopyFrom(real); c.layerCullDistances = real.layerCullDistances; c.transform.SetParent(transform, false); c.nearClipPlane = .03f; var d = c.GetUniversalAdditionalCameraData(); d.renderPostProcessing = true; d.requiresDepthTexture = true; real.enabled = false; pl.cam = cam = c; Gfx.Watch(c);
            RenderPipelineManager.beginCameraRendering += Veil; RenderPipelineManager.endCameraRendering += Unveil;
        }
        void Veil(ScriptableRenderContext x, Camera c)
        {
            if (c != cam) return; Hide(pl.transform); foreach (var p in PlayerRegistry.All) if (p != null && p.Body) Hide(p.Body);
        }
        void Hide(Transform body) { body.GetComponentsInChildren(true, all); foreach (var r in all) if (!r.forceRenderingOff) { r.forceRenderingOff = true; veiled.Add(r); } }
        void Unveil(ScriptableRenderContext x, Camera c) { if (veiled.Count == 0) return; foreach (var r in veiled) if (r) r.forceRenderingOff = false; veiled.Clear(); }

        IEnumerator Start()
        {
            // kazda postac w osobnej klatce, pod czernia z poczatku filmu
            Sounds(); Lights(); yield return null;
            sleeper = Miner.Create("Spiacy", transform); if (!sleeper) { Finish(); yield break; } sleeper.SetBigHead(false); Rest(sleeper); Place(sleeper.transform, LossPlan.Bed, LossPlan.BedAhead, LossPlan.BedUp); Lids(); yield return null;
            for (int i = 0; i < men.Length; i++) { men[i] = Miner.Create("Czlowiek szefa " + (i + 1), transform); men[i].Apply(LossPlan.Looks[i]); Rest(men[i]); yield return null; }
            Pillow(); hatter = Miner.Create("Kask", transform); hatter.Apply("Eyes_Angry,Mouth_Grumpy,,,Hat_MinerHelmet,,Top_Suit,,Bottom_TrackPants,Shoes_DressShoes,,,,;1F1A18;D9A07A;0||0"); hatter.transform.localPosition = new Vector3(0, -40, 0); foreach (var r in hatter.parts) r.forceRenderingOff = true; yield return null; yield return null;
            Helmets(); Ready = true;
        }
        static void Rest(Miner m) { foreach (var r in m.parts) r.updateWhenOffscreen = true; }
        static void Place(Transform a, Vector3 p, Vector3 ahead, Vector3 up) { a.localPosition = p; a.localRotation = Quaternion.LookRotation(ahead, up); }
        T Keep<T>(T x) where T : UnityEngine.Object { made.Add(x); return x; }
        /// Siatka w kolorze: ten sam shader co pokoj szefa, kolor w wierzcholkach
        GameObject Put(string n, Mesh m, Color c, Transform parent)
        {
            var col = new Color[m.vertexCount]; var uv = new Vector2[m.vertexCount]; c = c.linear; c.a = 0; for (int i = 0; i < col.Length; i++) col[i] = c; m.colors = col; m.uv = uv; var mat = Keep(Props.New("Boss", null)); mat.SetFloat("_FloorY", BossRoom.Floor);
            var o = new GameObject(n); o.transform.SetParent(parent, false); o.AddComponent<MeshFilter>().sharedMesh = Keep(m); o.AddComponent<MeshRenderer>().sharedMaterial = mat; return o;
        }
        /// Zamkniete powieki spiacego: dwie skorupki na galkach oczu, przypiete do glowy
        void Lids()
        {
            const int N = 14, M = 8; var skin = sleeper.SkinColor * .95f; skin.a = 1;
            for (int s = 0; s < 2; s++)
            {
                var v = new Vector3[(N + 1) * (M + 1)]; var no = new Vector3[v.Length]; var id = new List<int>(); var z = LossPlan.LidSize;
                for (int i = 0; i <= N; i++) for (int k = 0; k <= M; k++) { float a = i * 2 * Mathf.PI / N, b = k * Mathf.PI / M; var q = new Vector3(Mathf.Cos(a) * Mathf.Sin(b), Mathf.Cos(b), Mathf.Sin(a) * Mathf.Sin(b)); v[i * (M + 1) + k] = Vector3.Scale(q, z); no[i * (M + 1) + k] = new Vector3(q.x / z.x, q.y / z.y, q.z / z.z).normalized; }
                for (int i = 0; i < N; i++) for (int k = 0; k < M; k++) { int a = i * (M + 1) + k, b = a + M + 1; Tri(id, v, no, a, b, a + 1); Tri(id, v, no, b, b + 1, a + 1); }
                var m = new Mesh { name = "Powieka", vertices = v, normals = no, triangles = id.ToArray() }; m.RecalculateBounds(); var o = lids[s] = Put("Powieka", m, skin, sleeper.transform);
                // animacja jeszcze nie ruszyla, postac jest w pozie z pliku: glowa prosto
                var at = LossPlan.Lid; if (s == 1) at.x = -at.x; o.transform.localPosition = at; o.transform.localRotation = Quaternion.identity; o.transform.SetParent(sleeper.pose.head, true);
            }
        }
        static void Tri(List<int> to, Vector3[] v, Vector3[] n, int a, int b, int c) { bool flip = Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), n[a] + n[b] + n[c]) < 0; to.Add(a); to.Add(flip ? c : b); to.Add(flip ? b : c); }
        /// Poduszka: dwie wypukle poduchy zszyte brzegiem, rogi troche wyciagniete
        void Pillow()
        {
            const int N = 14, M = 10; var v = new List<Vector3>(); var up = new List<Vector3>(); var id = new List<int>();
            for (int s = 1; s >= -1; s -= 2)
            {
                int o = v.Count; for (int i = 0; i <= N; i++) for (int k = 0; k <= M; k++)
                {
                    float x = i * 2f / N - 1, z = k * 2f / M - 1, h = Mathf.Pow(Mathf.Max(0, 1 - Mathf.Pow(Mathf.Abs(x), 3.5f)) * Mathf.Max(0, 1 - Mathf.Pow(Mathf.Abs(z), 3.5f)), .55f); v.Add(new Vector3(x * .5f * (1 - .1f * (1 - z * z) * Mathf.Pow(x, 4)), s * .5f * h, z * .5f * (1 - .1f * (1 - x * x) * Mathf.Pow(z, 4)))); up.Add(new Vector3(0, s, 0));
                }
                var a = v.ToArray(); var n = up.ToArray(); for (int i = 0; i < N; i++) for (int k = 0; k < M; k++) { int q = o + i * (M + 1) + k, b = q + M + 1; Tri(id, a, n, q, q + 1, b); Tri(id, a, n, b, q + 1, b + 1); }
            }
            for (int i = 0; i < v.Count; i++) v[i] = Vector3.Scale(v[i], LossPlan.PillowSize); var m = new Mesh { name = "Poduszka" }; m.SetVertices(v); m.SetTriangles(id, 0); m.RecalculateNormals(); m.RecalculateBounds(); pillow = Put("Poduszka", m, new Color(.68f, .64f, .58f), transform);
        }
        /// Tyle kaskow na lozku, ilu bylo gornikow
        void Helmets()
        {
            SkinnedMeshRenderer hat = null; foreach (var r in hatter.parts) if (r.name == "Hat_MinerHelmet") hat = r; if (!hat) { Debug.LogError("CaveTest: brak kasku w modelu gornika"); return; }
            var raw = new Mesh(); hat.BakeMesh(raw, true); var to = hatter.transform.worldToLocalMatrix * hat.transform.localToWorldMatrix; var v = raw.vertices; var n = raw.normals; for (int i = 0; i < v.Length; i++) { v[i] = to.MultiplyPoint3x4(v[i]); n[i] = to.MultiplyVector(n[i]).normalized; } raw.vertices = v; raw.normals = n; raw.RecalculateBounds(); var c = raw.bounds.center; c.y = raw.bounds.min.y; for (int i = 0; i < v.Length; i++) v[i] -= c; raw.vertices = v; raw.RecalculateBounds(); Keep(raw);
            int crew = Mathf.Clamp(PlayerRegistry.All.Count, 1, 4); for (int i = 0; i < crew; i++)
            {
                var o = new GameObject("Kask po gorniku " + (i + 1)); o.transform.SetParent(transform, false); o.AddComponent<MeshFilter>().sharedMesh = raw; o.AddComponent<MeshRenderer>().sharedMaterials = hat.sharedMaterials; float x = i - (crew - 1) / 2f; Place(o.transform, LossPlan.Row + new Vector3(x * LossPlan.RowStep, 0, i % 2 == 0 ? -.05f : .05f), new Vector3(.2f * x, 0, -1), Vector3.up); o.transform.localScale = Vector3.one * LossPlan.HelmetSize; helmets.Add(o.transform);
            }
        }
        /// Lampy ujec sa dla gry zwyklymi lampami lobby, a te w kwaterze gasna na czas nocy
        void Lights()
        {
            foreach (var b in LossPlan.Lamps)
            {
                var l = new GameObject("Swiatlo filmu").AddComponent<Light>(); l.transform.SetParent(transform, false); l.transform.localPosition = b.p; l.type = LightType.Point; l.color = b.c; l.intensity = b.i; l.range = b.range; l.shadows = LightShadows.None; l.shadowBias = .04f; l.shadowNormalBias = .3f; l.enabled = false;
                var a = new Lamp { l = l, i = b.i, p = l.transform.position, glow = 0, power = false, on = false }; mine.Add(a); lobby.look.lamps.Add(a);
            }
            foreach (var a in lobby.look.lamps) if (a.on && !mine.Contains(a) && Quarters.At(lobby.transform.InverseTransformPoint(a.p)) == 0) { a.on = false; out_.Add(a); }
        }
        void Sounds()
        {
            voice = Source(false); ear = Source(false); clock = Source(true); hum = Source(true); clock.clip = Load("Intro/fx_clock"); hum.clip = Load("Intro/fx_dark");
            says = new AudioClip[LossPlan.Voice.Length]; for (int i = 0; i < says.Length; i++) says[i] = Load("Loss/" + LossPlan.Voice[i].clip); hits = new AudioClip[LossPlan.Sounds.Length]; for (int i = 0; i < hits.Length; i++) hits[i] = Load("Intro/fx_" + LossPlan.Sounds[i].clip);
        }
        AudioSource Source(bool loop) { var a = gameObject.AddComponent<AudioSource>(); a.spatialBlend = 0; a.playOnAwake = false; a.loop = loop; a.volume = 0; return a; }
        static AudioClip Load(string n) { var c = Resources.Load<AudioClip>("CaveTest/" + n); if (!c) Debug.LogError("CaveTest: brak nagrania " + n + " (git lfs pull?)"); return c; }

        // ---------- przebieg ----------
        /// Pomija reszte filmu (spacja, test)
        public void Skip() { if (leaveAt < 0) leaveAt = 0; }
        void LateUpdate()
        {
            if (ended) return; float dt = Time.deltaTime; var n = GameServices.Night;
            // host skonczyl noc, swiat sie zmienil albo gra odebrala nam ekran
            if (night && (n == null || n.Part != NightPart.Loss) || g.world || !g.cut) { Finish(); return; }
            age = night ? n.LossAge : age + dt; LossShot s; float now; bool on = LossPlan.At(age, out s, out now); if (!on) { Finish(); return; } bool fresh = first || s != shot; first = false; shot = s; t = now;
            held = Inp.Jump ? held + dt : 0; if (held > Hold) Skip(); if (leaveAt >= 0) { leaveAt += dt; if (leaveAt > .45f) { Finish(); return; } }
            Listen(dt); if (!Ready) return; Shoot(); if (fresh) lobby.look.Tick(cam.transform.position, true);
        }
        void Listen(float dt)
        {
            float open = leaveAt < 0 ? 1 : 1 - Mathf.Clamp01(leaveAt / .35f); if (talk >= 0) said += dt; bool early = age < LossPlan.Lead;
            // spozniona maszyna (doczytuje modele) opuszcza to, co juz minelo
            while (!early && cue < says.Length && LossPlan.Start(LossPlan.Voice[cue].shot) + LossPlan.Voice[cue].at <= age) { if (age - LossPlan.Start(LossPlan.Voice[cue].shot) - LossPlan.Voice[cue].at < .5f) { talk = cue; said = 0; voice.Stop(); if (says[cue]) { voice.clip = says[cue]; voice.Play(); Heard++; } } cue++; }
            while (!early && hit < hits.Length && LossPlan.Start(LossPlan.Sounds[hit].shot) + LossPlan.Sounds[hit].at <= age) { if (age - LossPlan.Start(LossPlan.Sounds[hit].shot) - LossPlan.Sounds[hit].at < .3f && hits[hit]) { ear.PlayOneShot(hits[hit], LossPlan.Sounds[hit].loud * Options.Effects); Played++; } hit++; }
            bool speaks = talk >= 0 && said < LossPlan.Voice[talk].length; float under = speaks ? .5f : 1; voice.volume = Options.Effects * open; ear.volume = open; Bed(clock, early ? 0 : LossPlan.Clock(shot, t) * under * open, dt); Bed(hum, early ? 0 : LossPlan.Hum(shot, t) * under * open, dt);
        }
        /// Poduszka ucisza wszystko od razu, reszta zmienia sie lagodnie
        void Bed(AudioSource a, float to, float dt) { a.volume = Mathf.MoveTowards(a.volume, to * Options.Effects, dt * (to <= 0 && shot == LossShot.Pillow ? 8 : 1.4f)); if (a.volume > 0 && !a.isPlaying && a.clip) a.Play(); else if (a.volume <= 0 && a.isPlaying) a.Stop(); }

        // ---------- kadr ----------
        static readonly Color Fog = new Color(.008f, .014f, .017f), Top = new Color(.050f, .072f, .082f), Low = new Color(.030f, .034f, .038f), DayTop = new Color(.15f, .14f, .12f), DayLow = new Color(.09f, .075f, .06f);
        void Shoot()
        {
            var v = LossPlan.Camera(shot, t); cam.fieldOfView = v.fov; cam.transform.localPosition = v.p; cam.transform.localRotation = Quaternion.LookRotation(v.at - v.p); bool dark = LossPlan.Night(shot);
            Look.Air(Fog, dark ? Top : DayTop, dark ? Low : DayLow, .012f, new Color(.2f, .2f, .2f)); Shader.SetGlobalVector("_CaveAmbSide", Vector4.zero); cam.backgroundColor = Fog;
            for (int i = 0; i < mine.Count; i++) { mine[i].on = LossPlan.Lamps[i].shot == shot; mine[i].i = LossPlan.Lamps[i].i * LossPlan.Shade(shot, t, i); }
            // spiacy: w ujeciu Pillow kamera jest w jego glowie, a rano go juz nie ma
            bool lies = shot != LossShot.Walk && shot < LossShot.Pillow; Show(sleeper, lies); bool shut = LossPlan.Shut(shot, t); foreach (var l in lids) Show(l, lies && shut); if (lies && !shut && !wide) { wide = true; sleeper.look.SetPart("Eyes", "Eyes_Crazy"); }
            bool crew = LossPlan.Crew(shot); for (int i = 0; i < men.Length; i++)
            {
                Show(men[i], crew); if (!crew) continue; var m = LossPlan.Man(shot, t, i); Place(men[i].transform, m.p, m.ahead, Vector3.up); men[i].Play(m.walk ? "Walk" : "Idle", m.walk ? 1 : .6f + .05f * i);
            }
            var w = LossPlan.Pillow(shot, t); Show(pillow, w.on); if (w.on)
            {
                Place(pillow.transform, w.p, w.ahead, w.up); Vector3 r, l; var p = LossPlan.Hold(t, out r, out l); var a = men[1].transform; p.right = a.InverseTransformPoint(transform.TransformPoint(r)); p.left = a.InverseTransformPoint(transform.TransformPoint(l)); IntroFilm.Act(men[1], p);
            }
            foreach (var h in helmets) Show(h.gameObject, shot == LossShot.Helmets);
        }
        /// Postac chowamy bez wylaczania: po wlaczeniu Animator pokazalby przez klatke poze z pliku
        static void Show(Miner m, bool on) { foreach (var r in m.parts) r.forceRenderingOff = !on; }
        static void Show(GameObject o, bool on) { if (o.activeSelf != on) o.SetActive(on); }

        // ---------- koniec ----------
        void Finish() { if (ended) return; Restore(); var f = done; done = null; Destroy(gameObject); if (f != null) f(); }
        void Restore()
        {
            if (ended) return; ended = true; RenderPipelineManager.beginCameraRendering -= Veil; RenderPipelineManager.endCameraRendering -= Unveil; Unveil(default, null); if (lobby && lobby.look != null) { foreach (var a in mine) lobby.look.lamps.Remove(a); foreach (var a in out_) a.on = true; }
            if (pl) { pl.lamp.enabled = lamp; pl.spill.enabled = spill; if (pl.cam == cam && real) { real.enabled = true; pl.cam = real; Gfx.Watch(real); } } if (cam) cam.enabled = false; if (Now == this) Now = null;
            if (lobby && g && !g.world) { lobby.look.Apply(lobby.spec); if (real) { real.backgroundColor = lobby.spec.fog; lobby.look.Tick(real.transform.position, true); } }
        }
        void OnDisable() { Restore(); }
        void OnDestroy() { Restore(); foreach (var x in made) if (x) Destroy(x); }

        // ---------- ekran ----------
        GUIStyle say, small, head, sum; static readonly Color Red = new Color(1, .42f, .30f);
        void OnGUI()
        {
            if (ended || Event.current.type != EventType.Repaint) return; float k = Screen.height / 900f, W = Screen.width / k; const float H = 900; var scale = Matrix4x4.Scale(new Vector3(k, k, 1)); GUI.matrix = scale;
            if (say == null) { var a = Resources.Load<Font>("CaveTest/MapFont"); var b = Resources.Load<Font>("CaveTest/MapTitle"); say = new GUIStyle(GUI.skin.label) { font = a, fontSize = 27, alignment = TextAnchor.MiddleCenter, wordWrap = false }; small = new GUIStyle(say) { fontSize = 17, alignment = TextAnchor.MiddleRight }; head = new GUIStyle(say) { font = b, fontSize = 96, clipping = TextClipping.Overflow }; sum = new GUIStyle(say) { fontSize = 30 }; }
            float dark = !Ready ? 1 : Mathf.Max(LossPlan.Dark(shot, t), leaveAt / .35f); if (dark > .003f) Box(new Rect(0, 0, W, H), new Color(0, 0, 0, Mathf.Clamp01(dark))); Box(new Rect(0, 0, W, Bars), Color.black); Box(new Rect(0, H - Bars, W, Bars), Color.black); if (leaveAt >= 0) return;
            float end = LossPlan.Length(LossShot.Helmets); if (Ready && shot == LossShot.Helmets && t > LossPlan.Stamp)
            {
                // przybite jak pieczatka: najpierw duze, potem na swoim miejscu
                float q = t - LossPlan.Stamp, big = 1 + 1.4f * Mathf.Pow(1 - Mathf.Clamp01(q / .09f), 2), x = Mathf.Sin(q * 60) * 5 * Mathf.Exp(-q * 14), a = Mathf.Clamp01((end - t) / .5f); GUI.matrix = scale * Matrix4x4.TRS(new Vector3(W / 2 + x, 235, 0), Quaternion.Euler(0, 0, -4), new Vector3(big, big, 1)); var c = Red; c.a = a; Put(new Rect(-500, -60, 1000, 120), "GAME OVER", head, c); float half = head.CalcSize(new GUIContent("GAME OVER")).x / 2 + 30; foreach (float y in new[] { -66f, 60f }) Box(new Rect(-half, y, half * 2, 6), c); Box(new Rect(-half, -66, 6, 132), c); Box(new Rect(half - 6, -66, 6, 132), c); GUI.matrix = scale;
                if (q > .5f && target > 0) { var d = Parlor.Cream; d.a *= a * Mathf.Clamp01((q - .5f) / .3f); Put(new Rect(0, 330, W, 44), "Quota $" + target + ".  Paid $" + paid + ".", sum, d); }
            }
            if (talk >= 0 && said < LossPlan.Voice[talk].length) Put(new Rect(0, H - Bars - 62, W, 44), LossPlan.Voice[talk].text, say, Parlor.Cream);
            if (Ready && !(shot == LossShot.Helmets && t > LossPlan.Stamp)) { Put(new Rect(W - 400, H - 50, 370, 30), "[Space] Hold to skip", small, Parlor.Faint); if (held > 0) Box(new Rect(W - 30 - 160 * Mathf.Clamp01(held / Hold), H - 18, 160 * Mathf.Clamp01(held / Hold), 3), Parlor.Amber); }
        }
        static void Put(Rect r, string s, GUIStyle g, Color c) { GUI.color = new Color(0, 0, 0, .8f * c.a); GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), s, g); GUI.color = c; GUI.Label(r, s, g); GUI.color = Color.white; }
        static void Box(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
    }
}
