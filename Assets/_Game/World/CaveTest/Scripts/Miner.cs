using System;
using System.Collections.Generic;
using System.Globalization;
using MineYourBusiness.World;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// Wyglad gornika jako tekst: "kod ubran|kolory czesci|wielka glowa". Zapisany na komputerze gracza;
    /// ten sam tekst idzie w grze sieciowej do innych graczy (PlayerMiner).
    public static class MinerLook
    {
        const string Key = "CaveTest.miner2", Old = "CaveTest.miner"; static string trial;
        /// Zapisano nowy wyglad
        public static event Action Changed;
        /// Wyglad kogos, kto jeszcze nic nie wybral. Janusz: podkoszulek, dresy, skarpety w sandalach, wasy i zloty lancuch
        public static string Default = Preset(0);
        public static string Preset(int i) { return CharacterCustomizer.Presets[(int)Mathf.Repeat(i, CharacterCustomizer.Presets.Length)] + "||0"; }
        public static string Saved
        {
            get
            {
                // wczesniejszy domyslny brygadzista tez zamienia sie w Janusza, ale wlasny stroj gracza zostaje
                if (trial != null) return trial; if (PlayerPrefs.HasKey(Key)) return PlayerPrefs.GetString(Key); var was = PlayerPrefs.GetString(Old, ""); return was == "" || was == CharacterCustomizer.Presets[1] + "||0" ? Default : was;
            }
            set { trial = null; PlayerPrefs.SetString(Key, value); PlayerPrefs.Save(); if (Changed != null) Changed(); }
        }
        /// Wyglad tylko na to uruchomienie, bez zapisu: dwa okna testu na jednym komputerze maja wspolny zapis
        public static void Try(string code) { trial = code; if (Changed != null) Changed(); }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { trial = null; Changed = null; Default = Preset(0); }
    }

    /// Jedna postac gornika: ubrania (CharacterCustomizer), kolory i animacje.
    /// Uzywana dwa razy: jako cialo gracza i jako model na ekranie garderoby.
    [DefaultExecutionOrder(-50)]
    public class Miner : MonoBehaviour
    {
        const float Fade = 6;
        public CharacterCustomizer look; public SkinnedMeshRenderer[] parts;
        readonly SortedDictionary<string, Color> tints = new SortedDictionary<string, Color>(StringComparer.Ordinal);
        readonly Dictionary<string, int> index = new Dictionary<string, int>();
        PlayableGraph graph; AnimationMixerPlayable mixer; AnimationClipPlayable[] clips; float[] weight; List<Material> owned = new List<Material>(); int current = -1; bool once, limp, stride; float slip; Animator puppet; Transform[] bones; Quaternion[] lay; Vector3 layHips; bool local; float wake = 1; Quaternion neck; public MinerPose pose;
        static GameObject prefab;

        public bool BigHead { get; private set; }
        public static bool Ready { get { if (!prefab) prefab = Resources.Load<GameObject>("CaveTest/Miner"); return prefab; } }

        /// cave = false zostawia materialy z pliku modelu: dla rak przed kamera i dla scen bez swiatla jaskin
        public static Miner Create(string name, Transform parent, bool cave = true)
        {
            if (!Ready) { Debug.LogError("CaveTest: brak prefabu Miner. Uruchom menu Szyb 09 > Build miner prefab."); return null; }
            var o = Instantiate(prefab, parent, false); o.name = name; var m = o.AddComponent<Miner>();
            m.look = o.GetComponent<CharacterCustomizer>(); m.parts = o.GetComponentsInChildren<SkinnedMeshRenderer>(true); foreach (var r in m.parts) if (r.name.StartsWith("Hair_", StringComparison.Ordinal)) r.sharedMesh = HairCap.Close(r.sharedMesh); foreach (var r in m.parts) r.sharedMesh = Layers.Lift(r.sharedMesh, r.name, 1 / (o.transform.worldToLocalMatrix * r.transform.localToWorldMatrix).MultiplyVector(Vector3.right).magnitude); m.pose = new MinerPose(o.transform, m.parts); m.neck = m.pose.neck.localRotation; if (cave) m.Paint(); m.Animate(o.GetComponent<MinerModel>().clips); m.Apply(MinerLook.Saved); return m;
        }
        /// Te same kolory co w pliku, ale z naszym shaderem (mgla i swiatlo jaskin). Nazwy materialow musza zostac, bo szuka po nich CharacterCustomizer.
        void Paint()
        {
            var made = new Dictionary<Material, Material>();
            foreach (var r in parts)
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    var a = ms[i]; if (!a) continue; Material b;
                    if (!made.TryGetValue(a, out b))
                    {
                        b = made[a] = Props.New("Miner", null); b.name = a.name; b.SetColor("_BaseColor", a.HasProperty("_BaseColor") ? a.GetColor("_BaseColor") : a.color);
                        if (a.HasProperty("_Metallic")) b.SetFloat("_Metal", a.GetFloat("_Metallic")); if (a.HasProperty("_Smoothness")) b.SetFloat("_Smooth", a.GetFloat("_Smoothness"));
                        if (a.IsKeywordEnabled("_EMISSION") && a.HasProperty("_EmissionColor")) b.SetColor("_Emission", a.GetColor("_EmissionColor"));
                    }
                    ms[i] = b;
                }
                r.sharedMaterials = ms;
            }
            owned = new List<Material>(made.Values);
        }

        // ---------- wyglad ----------
        public string Worn(string slot) { return Fields()[0].Split(',')[Array.IndexOf(CharacterCustomizer.Slots, slot)]; }
        string[] Fields() { return look.GetCode().Split(';'); }
        public Color HairColor { get { return Hex(Fields()[1]); } }
        public Color SkinColor { get { return Hex(Fields()[2]); } }
        public float Build { get { return float.Parse(Fields()[3], CultureInfo.InvariantCulture); } }
        static Color Hex(string s) { Color c; ColorUtility.TryParseHtmlString("#" + s, out c); return c; }
        public void SetBigHead(bool on) { BigHead = on; look.SetBigHead(on ? 1 : 0); }

        Material TintOf(string part) { foreach (var r in parts) if (r.name == part) foreach (var m in r.sharedMaterials) if (m && m.name == "Tint_" + part) return m; return null; }
        public bool CanTint(string part) { return part != CharacterCustomizer.None && TintOf(part); }
        public Color PartColor(string part) { Color c; return tints.TryGetValue(part, out c) ? c : TintOf(part).GetColor("_BaseColor"); }
        public void SetPartColor(string part, Color c) { tints[part] = c; look.SetPartColor(part, c); }
        public void ClearTints() { foreach (var p in tints.Keys) look.SetPartColor(p, TintOf(p).GetColor("_BaseColor")); tints.Clear(); }

        public string Code { get { var l = new List<string>(); foreach (var t in tints) l.Add(t.Key + "=" + ColorUtility.ToHtmlStringRGB(t.Value)); return look.GetCode() + "|" + string.Join(",", l) + "|" + (BigHead ? "1" : "0"); } }
        public void Apply(string code)
        {
            var f = (code ?? "").Split('|'); if (f.Length != 3 || !look.ApplyCode(f[0])) { look.ApplyCode(CharacterCustomizer.Presets[0]); f = new[] { "", "", "0" }; }
            ClearTints(); SetBigHead(f[2] == "1");
            foreach (var t in f[1].Split(',')) { var q = t.Split('='); Color c; if (q.Length == 2 && CanTint(q[0]) && ColorUtility.TryParseHtmlString("#" + q[1], out c)) SetPartColor(q[0], c); }
        }

        // ---------- animacje ----------
        void Animate(AnimationClip[] source)
        {
            var a = puppet = GetComponent<Animator>(); if (!a) a = puppet = gameObject.AddComponent<Animator>(); a.applyRootMotion = false; a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create("Gornik"); graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime); mixer = AnimationMixerPlayable.Create(graph, source.Length); clips = new AnimationClipPlayable[source.Length]; weight = new float[source.Length];
            for (int i = 0; i < source.Length; i++) { clips[i] = AnimationClipPlayable.Create(graph, source[i]); graph.Connect(clips[i], 0, mixer, i); string n = source[i].name; index[n.Substring(n.LastIndexOf('|') + 1)] = i; }
            AnimationPlayableOutput.Create(graph, "Ruch", a).SetSourcePlayable(mixer); graph.Play(); Play("Idle"); if (current >= 0) { weight[current] = 1; mixer.SetInputWeight(current, 1); }
        }
        /// Idle, Walk, Run, Mine, Carry, Cheer, Drink, Death. single = zagraj raz i wroc do Idle
        public void Play(string clip, float speed = 1, bool single = false)
        {
            int i; stride = false; if (!index.TryGetValue(clip, out i)) return; if (once && !single) return; clips[i].SetSpeed(speed); if (i == current && !single) return; current = i; once = single; clips[i].SetTime(0);
        }
        void Update()
        {
            // zadna animacja nie rusza szyja, wiec Animator jej nie prostuje i skrety z kazdej klatki by sie sumowaly (glowa krecila sie w kolko)
            if (!limp) pose.neck.localRotation = neck; if (current < 0) return; if (clips[current].GetSpeed() < 0 && clips[current].GetTime() < 0) clips[current].SetTime(clips[current].GetTime() + clips[current].GetAnimationClip().length); if (once && clips[current].GetTime() >= clips[current].GetAnimationClip().length - .2f) { once = false; Play("Idle"); }
            if (stride) { slip = Mathf.Lerp(slip, 0, 1 - Mathf.Exp(-Time.deltaTime * 9)); clips[current].SetTime(Mathf.Repeat(pose.walk.Next(Time.deltaTime) + slip, 1) * clips[current].GetAnimationClip().length); }
            float sum = 0; for (int i = 0; i < weight.Length; i++) { weight[i] = Mathf.MoveTowards(weight[i], i == current ? 1 : 0, Time.deltaTime * Fade); sum += weight[i]; }
            for (int i = 0; i < weight.Length; i++) mixer.SetInputWeight(i, sum > 0 ? weight[i] / sum : 0);
        }
        /// Rece w rytmie krokow: animacja stoi, a jej miejsce ustawia Update wedlug nog
        public void Stride(string clip)
        {
            int i; if (!index.TryGetValue(clip, out i)) { Play(clip, 0); return; }
            bool on = stride && i == current; float at = (float)(clips[i].GetTime() / clips[i].GetAnimationClip().length); Play(clip, 0); stride = i == current; if (!stride || on) return;
            // ladowanie po skoku: ta animacja grala w powietrzu swoim tempem i nadal ja widac, wiec rece dochodza do rytmu nog plynnie, a nie skokiem w jednej klatce
            slip = weight[i] > 0 ? Mathf.Repeat(at - pose.walk.Phase + .5f, 1) - .5f : 0;
        }
        /// Miejsce w cyklu krokow (0-1) dla chodu i biegu; false, gdy postac nie idzie
        public bool Step(out float at) { at = 0; int i; if (!limp && pose.walk != null && pose.walk.On > .5f) { at = pose.walk.Phase; return pose.walk.Speed > .35f; } if (limp || current < 0 || !(index.TryGetValue("Walk", out i) && i == current || index.TryGetValue("Run", out i) && i == current)) return false; at = Mathf.Repeat((float)(clips[i].GetTime() / clips[i].GetAnimationClip().length), 1); return true; }
        float Weight(string clip) { int i; return index.TryGetValue(clip, out i) ? weight[i] : 0; }
        /// Po animacji: poprawki pozy, a zaraz po upadku plynne przejscie z miejsca, w ktorym lezalo cialo
        void LateUpdate()
        {
            if (limp) return; pose.gait = current; pose.keep = Mathf.Clamp01(1 - Weight("Mine") - Weight("Drink") - Weight("Cheer") - Weight("Death")); pose.Apply(Time.deltaTime); if (wake >= 1) return;
            // ulozenie lezacego ciala trzymamy wzgledem gracza, bo moze on juz isc
            if (!local) { local = true; var inv = Quaternion.Inverse(transform.rotation); for (int i = 0; i < lay.Length; i++) lay[i] = inv * lay[i]; layHips = transform.InverseTransformPoint(layHips); }
            float k = wake * wake * (3 - 2 * wake); var now = new Quaternion[bones.Length]; for (int i = 0; i < now.Length; i++) now[i] = bones[i].rotation; pose.hips.position = Vector3.Lerp(transform.TransformPoint(layHips), pose.hips.position, k); for (int i = 0; i < now.Length; i++) bones[i].rotation = Quaternion.Slerp(transform.rotation * lay[i], now[i], k); wake = Mathf.MoveTowards(wake, 1, Time.deltaTime / Rise);
        }
        const float Rise = .35f;
        /// true = cialem rusza fizyka (Ragdoll), false = wraca animacja
        public void Limp(bool on)
        {
            if (on == limp) return; limp = on; puppet.enabled = !on; if (on) { wake = 1; return; }
            bones = pose.hips.GetComponentsInChildren<Transform>(true); lay = Array.ConvertAll(bones, b => b.rotation); layHips = pose.hips.position; local = false; wake = 0;
        }
        /// Od razu do zwyklej pozy, np. po przeniesieniu gracza
        public void Snap() { wake = 1; }
        void OnDestroy() { if (graph.IsValid()) graph.Destroy(); foreach (var m in owned) Destroy(m); }
    }

    /// Cialo gracza widziane z jego oczu. Glowa jest ukryta, bo w niej siedzi kamera; widac ja tylko w lustrze.
    [DefaultExecutionOrder(-60)]
    public class MinerBody : MonoBehaviour
    {
        const float Back = -.24f; public Miner miner; public Ragdoll rag; Player player; public readonly Eyelids lids = new Eyelids(); bool shown = true, air, dead; float t, free = -1, rising = -1, after = -1, wait, speed; string why; Vector3 start, eye; Vector2 look; Quaternion view; SkinnedMeshRenderer[] heads;
        static readonly string[] Head = { "Body_Head", "Eyes_", "Mouth_", "Hair_", "Beard_", "Hat_", "Eyewear_", "Neck_Scarf" };
        /// Lezy albo wstaje
        public bool Down { get { return rag != null; } }

        public static MinerBody Create(Player p)
        {
            Inp.down = false; var m = Miner.Create("Gornik", p.transform); if (!m) return null; var b = p.gameObject.AddComponent<MinerBody>(); b.miner = m; m.pose.walk = new MinerWalk(m.pose); b.player = p; p.body = b; /* kapsula gracza unosi sie nad ziemia o skinWidth, a cialo ma na niej stac */ m.transform.localPosition = new Vector3(0, -p.cc.skinWidth, Back);
            // lampa jest na kasku, wiec cien wlasnego ciala zaslanialby caly snop swiatla
            foreach (var r in m.parts) { r.shadowCastingMode = ShadowCastingMode.Off; r.updateWhenOffscreen = false; r.localBounds = new Bounds(Vector3.zero, Vector3.one * (5 / Mathf.Max(1e-4f, Mathf.Abs((r.rootBone ? r.rootBone : r.transform).lossyScale.x)))); r.gameObject.layer = 2; }
            b.heads = Heads(m); foreach (var r in b.heads) r.forceRenderingOff = true; return b;
        }
        void OnDestroy() { Inp.down = false; }
        void Show(bool on) { if (on == shown) return; shown = on; foreach (var r in miner.parts) r.enabled = on; }
        /// Czesci, ktore zaslanialyby kamere siedzaca w glowie
        public static SkinnedMeshRenderer[] Heads(Miner m) { return Array.FindAll(m.parts, r => Array.Exists(Head, h => r.name.StartsWith(h, StringComparison.Ordinal))); }
        /// Lustro prosi o cala postac, a zaraz potem oddaje ukryte czesci
        public void Whole(bool on) { foreach (var r in miner.parts) r.enabled = on || shown; foreach (var r in heads) r.forceRenderingOff = !on; }

        void LateUpdate()
        {
            float dt = Time.deltaTime; lids.Tick(dt); player.cam.nearClipPlane = Down || after >= 0 ? .03f : .06f; // lezac, oko jest tuz nad ziemia
            if (rag != null) { miner.pose.walk.Stop(); Lie(dt); return; } if (after >= 0) Settle(dt);
            // cialo widac tylko wtedy, gdy kamera naprawde jest w glowie i patrzy tam, gdzie gracz (nie w menu, nie w locie)
            var c = player.cam.transform; Show(after >= 0 || !player.fly && !player.swimming && (c.localPosition - new Vector3(0, 1.62f, 0)).sqrMagnitude < .1f && Vector3.Dot(c.right, transform.right) > .8f); Jump(dt);
            var life = player.game.lobby ? player.game.lobby.life : null; var v = player.cc.velocity; v.y = 0; bool stuck = player.locked || player.transform.parent && !player.Grounded; float s = speed = stuck ? 0 : v.magnitude;
            var walk = miner.pose.walk; var own = stuck ? Vector3.zero : player.cc.velocity; walk.Tick(own, player.Free_ && !player.fly && !player.swimming && !player.Airborne, dt); if (walk.On > .5f) s = walk.Speed;
            if (player.Climbing) miner.Play("Walk", .8f); else if (life && life.hand) miner.Play("Carry", s > .3f ? 1.3f : .6f); else if (walk.On > .5f && s > .35f) miner.Stride(s > 5.6f ? "Run" : "Walk"); else if (s > 5.6f) miner.Play("Run", s / 6); else if (s > .4f) miner.Play("Walk", Mathf.Max(.7f, s / 2.6f)); else miner.Play("Idle");
        }

        // ---------- skok ----------
        void Jump(float dt)
        {
            var p = miner.pose; float v = player.Lift; bool now = player.Airborne; if (now && !air) p.flip = !p.flip; air = now; float up = now ? Mathf.Clamp01((v - .8f) / 3.5f) : 0, dn = now ? Mathf.Clamp01((-v - 4.5f) / 5) : 0, a = 1 - Mathf.Exp(-dt * (now ? 13 : 18));
            p.rise = Mathf.Lerp(p.rise, up, a); p.fall = Mathf.Lerp(p.fall, dn, a); p.tuck = Mathf.Lerp(p.tuck, now ? 1 - up - dn : 0, a); p.phase += dt * Mathf.Lerp(7, 15, Mathf.Clamp01(-v / 16));
            // w biegu nogi maja od razu lapac krok, wiec przysiad jest plytszy
            float q = now ? 0 : player.Squash * (speed > 2 ? .55f : 1); p.crouch = Mathf.Clamp01(q * 1.7f - .7f); p.land = Mathf.Clamp01(q * 1.8f) * (1 - p.crouch);
        }

        // ---------- upadek, potracenie i smierc ----------
        /// Zamienia gracza w bezwladne cialo. false = teraz sie nie da (np. w pociagu)
        public bool Crash(Vector3 push, bool faint) { return Fall(Vector3.ClampMagnitude(push * 1.15f, 7) + Vector3.down * 2, faint, null); }
        /// Uderzenie pociagu, zawsze smiertelne. velocity = predkosc, z jaka odlatuje cialo (m/s, w swiecie), text = napis po przebudzeniu. false = gracz lezy, siedzi w wagonie albo jest zablokowany
        public bool Struck(Vector3 velocity, string text) { if (player.fly || !Fall(Vector3.ClampMagnitude(velocity, 18), true, text)) return false; player.health = 0; player.shake = 1; return true; }
        /// Zagrozenie z jaskini (Game.Hit): dziala tez na gracza, ktorego cos trzyma w miejscu (locked)
        public bool Hit(Vector3 velocity, int damage, bool canKill, string text)
        {
            float left = player.health - damage; if (!canKill) left = Mathf.Max(left, Mathf.Min(player.health, 10)); if (player.fly || !Fall(Vector3.ClampMagnitude(velocity, 18), left <= 0, text, true)) return false; player.health = Mathf.Max(0, left); return true;
        }
        bool Fall(Vector3 speed, bool kill, string text, bool held = false)
        {
            if (Down || !miner || player.transform.parent || player.locked && !held || player.game.busy) return false; dead = kill; why = text; t = 0; free = rising = after = -1; player.Loosen(); start = player.transform.position; var c = player.cam.transform; eye = c.position; view = c.rotation; look = Vector2.zero; player.locked = Inp.down = true; player.autoJump = false; player.cc.enabled = false; Show(true); lids.Clear();
            var p = miner.pose; p.rise = p.tuck = p.fall = p.land = p.crouch = 0; rag = new Ragdoll(miner, speed, transform.right * UnityEngine.Random.Range(1.2f, 2.2f) + transform.up * UnityEngine.Random.Range(-1.5f, 1.5f)); return true;
        }
        /// Ktos inny przeniosl albo odblokowal gracza (powrot do lobby): bez wstawania
        bool Taken { get { return !player.locked || player.game.busy || (player.transform.position - start).sqrMagnitude > .01f; } }
        void Cancel() { if (rag != null) rag.End(); rag = null; free = rising = after = -1; miner.Snap(); Inp.down = false; player.cc.enabled = true; if (!player.game.busy) player.locked = false; }

        // Czasy: Limp = sama bezwladnosc, Flop = rzucanie sie na lezaco, Rise = powrot sily i wstawanie, Blend = przejscie do zwyklego chodu
        const float Limp = .8f, Flop = 1.4f, Rise = 2.1f, Blend = .35f;
        /// To, od czego odbija sie cialo i kamera (bez gracza i drobiazgow)
        public const int Solid = ~((1 << 2) | (1 << Loose.Small) | (1 << Loose.Man));
        /// 0 = bezwladny, 1 = pelna sila. Do napisow i testow
        public float Power { get { return rising < 0 ? 0 : Ease(rising / 1.2f); } }
        static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }
        /// Kierunek do przodu, nawet gdy ktos lezy na plecach i patrzy w gore
        static Vector3 Ahead(Quaternion q) { var f = q * Vector3.forward; if (Mathf.Abs(f.y) > .7f) f = q * Vector3.up * (f.y < 0 ? 1 : -1); f.y = 0; return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward; }
        Vector3 Want() { var m = Vector2.ClampMagnitude(Inp.LieMove + player.auto, 1); if (rising >= 0) return player.Facing * new Vector3(m.x, 0, m.y); var f = Ahead(view); return f * m.y + Vector3.Cross(Vector3.up, f) * m.x; }

        void FixedUpdate() { if (rag != null && rising >= 0 && !dead) rag.Drive(Power, Ease((rising - .8f) / 1.2f), player.Facing, Want() * (2.2f * Power)); }
        void Lie(float dt)
        {
            if (Taken) { Cancel(); return; } t += dt; var h = rag.Hips.position; var g = player.game; bool lost = !g.world && g.lobby.Lost(h) || h.y < start.y - 90;
            if (dead) { lids.Dying(t); Look(dt); if (t > Eyelids.Dead) Die(); return; }
            if (g.world && g.world.Abyss(h)) { Cancel(); g.world.Rescue(player); return; }
            if (lost) { dead = true; why = why ?? "That was close. Mind the gap."; t = 1.2f; return; }
            // w wodzie cialo wyplywa od razu, plywac mozna bez wstawania
            if (h.y + .3f < g.WaterY) { Vector3 swim = h - Vector3.up * .7f, floor; if (Fits(h, out floor) && floor.y > swim.y) swim = floor; Stand(swim); return; }
            float y; bool near = rag.Ground(.75f, out y); if (free < 0) { if (t > Limp && near && (rag.Hips.linearVelocity.magnitude < 2.5f || t > 2.6f) || t > 7) free = 0; } else { free += dt; Struggle(dt, near); }
            if (rising < 0 && free > Flop && (near && rag.Hips.linearVelocity.magnitude < 2.2f || free > 3.2f)) { rising = 0; player.Face(Ahead(rag.HeadTurn)); }
            if (rising >= 0) { rising += dt; player.Aim(Inp.LieLook); rag.Feet(1 - Mathf.Exp(-dt * 9 * Power), player.Facing); } Look(dt); if (rising > Rise && rag.Upright > .9f && rag.Ground(1.1f, out y) || rising > 4.2f) Stand(Spot());
        }
        /// Lezacy gracz przepycha sie klawiszami i podskakuje calym cialem
        void Struggle(float dt, bool near)
        {
            wait -= dt; bool hop = Inp.LieJump || player.autoJump; player.autoJump = false; if (!near || wait > 0) return; var d = Want(); var roll = Vector3.Cross(Vector3.up, d) * 2.5f;
            if (hop) { rag.Throw(Vector3.up * 3.4f + d * 1.5f, roll); wait = .9f; if (rising >= 0) rising = Mathf.Max(0, rising - .7f); } else if (rising < 0 && d.sqrMagnitude > .04f) { rag.Throw(d * 1.5f + Vector3.up * .9f, roll); wait = .5f; }
        }
        void Die() { Cancel(); player.game.Respawn(why); lids.Wake(); }

        /// Miejsce do stania: ziemia pod biodrami, a gdy tam ciasno, najblizsze wolne miejsce obok
        Vector3 Spot()
        {
            return Spot(rag.Hips.position + player.Facing * new Vector3(0, 0, -Back), start);
        }
        /// To samo dla gracza sieciowego. h = nad tym punktem szukamy ziemi, start = gdy nigdzie nie ma miejsca
        public static Vector3 Spot(Vector3 h, Vector3 start)
        {
            Vector3 p; if (Fits(h, out p)) return p; for (int r = 1; r <= 4; r++) for (int i = 0; i < 8; i++) if (Fits(h + Quaternion.Euler(0, i * 45, 0) * Vector3.forward * (r * .35f), out p)) return p; return start;
        }
        static bool Fits(Vector3 h, out Vector3 p)
        {
            RaycastHit hit; p = h; if (!Physics.SphereCast(h + Vector3.up * .3f, .2f, Vector3.down, out hit, 4, Solid, QueryTriggerInteraction.Ignore)) return false; p.y = hit.point.y + .06f; return !Physics.CheckCapsule(p + Vector3.up * .5f, p + Vector3.up * 1.45f, .3f, Solid, QueryTriggerInteraction.Ignore);
        }
        /// Koniec bezwladnosci: gracz znow chodzi, na poczatku wolno, a cialo i kamera w chwile dochodza do zwyklej pozy
        void Stand(Vector3 p)
        {
            if (rising < 0) player.Face(Ahead(rag.HeadTurn)); eye = player.cam.transform.position - p; view = player.cam.transform.rotation; rag.End(); rag = null; free = rising = -1; Inp.down = false; player.Carry(p, 0); player.locked = false; player.Settle(); player.legs = .3f; after = 0; Settle(0);
        }

        // ---------- oczy lezacego ----------
        /// Kamera siedzi w glowie bezwladnego ciala i obraca sie razem z nia. Gdy wraca sila, wzrok wraca pod kontrole myszy
        void Look(float dt)
        {
            if (rising < 0) { var l = Inp.LieLook; look = new Vector2(Mathf.Clamp(look.x + l.x, -55, 55), Mathf.Clamp(look.y - l.y, -45, 45)); } else look = Vector2.MoveTowards(look, Vector2.zero, dt * 60);
            var head = miner.pose.head.position; var turn = rag.HeadTurn; view = Quaternion.Slerp(view, turn * Quaternion.Euler(look.y, look.x, 0), 1 - Mathf.Exp(-dt * (t < .4f ? 9 : 15))); var c = player.cam.transform; c.rotation = Quaternion.Slerp(view, player.Sight, rising < 0 ? 0 : Ease((rising - .6f) / 1.3f));
            // oko jest przed srodkiem glowy, ale nigdy za sciana ani pod ziemia
            var mid = head + turn * new Vector3(0, .2f, 0); var at = turn * new Vector3(0, .06f, .13f); float d = at.magnitude; RaycastHit hit; if (Physics.SphereCast(mid, .08f, at / d, out hit, d, Solid, QueryTriggerInteraction.Ignore)) d = hit.distance; var spot = mid + at.normalized * d;
            if (Physics.Raycast(spot + Vector3.up * .3f, Vector3.down, out hit, .4f, Solid, QueryTriggerInteraction.Ignore)) spot.y = Mathf.Max(spot.y, hit.point.y + .1f); c.position = Vector3.Lerp(eye, spot, Ease(t / .25f));
        }
        void Settle(float dt)
        {
            after += dt; float k = Ease(after / Blend); if (after >= Blend || player.locked || player.fly) { after = -1; return; } var c = player.cam.transform; c.position = Vector3.Lerp(player.transform.position + eye, c.position, k); c.rotation = Quaternion.Slerp(view, c.rotation, k);
        }
    }
}
