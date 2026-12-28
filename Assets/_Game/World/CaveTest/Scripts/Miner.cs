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
        const string Key = "CaveTest.miner"; static string trial;
        /// Zapisano nowy wyglad
        public static event Action Changed;
        /// Wyglad kogos, kto jeszcze nic nie wybral. Gra sieciowa daje kazdemu graczowi inny
        public static string Default = Preset(1);
        public static string Preset(int i) { return CharacterCustomizer.Presets[(int)Mathf.Repeat(i, CharacterCustomizer.Presets.Length)] + "||0"; }
        public static string Saved
        {
            get { return trial ?? PlayerPrefs.GetString(Key, Default); }
            set { trial = null; PlayerPrefs.SetString(Key, value); PlayerPrefs.Save(); if (Changed != null) Changed(); }
        }
        /// Wyglad tylko na to uruchomienie, bez zapisu: dwa okna testu na jednym komputerze maja wspolny zapis
        public static void Try(string code) { trial = code; if (Changed != null) Changed(); }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { trial = null; Changed = null; Default = Preset(1); }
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
        PlayableGraph graph; AnimationMixerPlayable mixer; AnimationClipPlayable[] clips; float[] weight; List<Material> owned = new List<Material>(); int current = -1; bool once, limp; Animator puppet; Transform[] bones; Quaternion[] lay; Vector3 layHips; float wake = 1; public MinerPose pose;
        static GameObject prefab;

        public bool BigHead { get; private set; }
        public static bool Ready { get { if (!prefab) prefab = Resources.Load<GameObject>("CaveTest/Miner"); return prefab; } }

        /// cave = false zostawia materialy z pliku modelu: dla rak przed kamera i dla scen bez swiatla jaskin
        public static Miner Create(string name, Transform parent, bool cave = true)
        {
            if (!Ready) { Debug.LogError("CaveTest: brak prefabu Miner. Uruchom menu Szyb 09 > Build miner prefab."); return null; }
            var o = Instantiate(prefab, parent, false); o.name = name; var m = o.AddComponent<Miner>();
            m.look = o.GetComponent<CharacterCustomizer>(); m.parts = o.GetComponentsInChildren<SkinnedMeshRenderer>(true); m.pose = new MinerPose(o.transform, m.parts); if (cave) m.Paint(); m.Animate(o.GetComponent<MinerModel>().clips); m.Apply(MinerLook.Saved); return m;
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
            var f = (code ?? "").Split('|'); if (f.Length != 3 || !look.ApplyCode(f[0])) { look.ApplyCode(CharacterCustomizer.Presets[1]); f = new[] { "", "", "0" }; }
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
            int i; if (!index.TryGetValue(clip, out i)) return; if (once && !single) return; clips[i].SetSpeed(speed); if (i == current && !single) return; current = i; once = single; clips[i].SetTime(0);
        }
        void Update()
        {
            if (current < 0) return; if (clips[current].GetSpeed() < 0 && clips[current].GetTime() < 0) clips[current].SetTime(clips[current].GetTime() + clips[current].GetAnimationClip().length); if (once && clips[current].GetTime() >= clips[current].GetAnimationClip().length - .2f) { once = false; Play("Idle"); }
            float sum = 0; for (int i = 0; i < weight.Length; i++) { weight[i] = Mathf.MoveTowards(weight[i], i == current ? 1 : 0, Time.deltaTime * Fade); sum += weight[i]; }
            for (int i = 0; i < weight.Length; i++) mixer.SetInputWeight(i, sum > 0 ? weight[i] / sum : 0);
        }
        float Weight(string clip) { int i; return index.TryGetValue(clip, out i) ? weight[i] : 0; }
        /// Po animacji: poprawki pozy, a zaraz po upadku plynne przejscie z miejsca, w ktorym lezalo cialo
        void LateUpdate()
        {
            if (limp) return; pose.keep = Mathf.Clamp01(1 - Weight("Mine") - Weight("Drink") - Weight("Cheer") - Weight("Death")); pose.Apply(Time.deltaTime); if (wake >= 1) return;
            float k = wake * wake * (3 - 2 * wake); var now = new Quaternion[bones.Length]; for (int i = 0; i < now.Length; i++) now[i] = bones[i].rotation; pose.hips.position = Vector3.Lerp(layHips, pose.hips.position, k); for (int i = 0; i < now.Length; i++) bones[i].rotation = Quaternion.Slerp(lay[i], now[i], k); wake = Mathf.MoveTowards(wake, 1, Time.deltaTime / Rise);
        }
        public const float Rise = .95f;
        /// true = cialem rusza fizyka (Ragdoll), false = wraca animacja
        public void Limp(bool on)
        {
            if (on == limp) return; limp = on; puppet.enabled = !on; if (on) { wake = 1; return; }
            bones = pose.hips.GetComponentsInChildren<Transform>(true); lay = Array.ConvertAll(bones, b => b.rotation); layHips = pose.hips.position; wake = 0;
        }
        /// Od razu do zwyklej pozy, np. po przeniesieniu gracza
        public void Snap() { wake = 1; }
        void OnDestroy() { if (graph.IsValid()) graph.Destroy(); foreach (var m in owned) Destroy(m); }
    }

    /// Cialo gracza widziane z jego oczu. Glowa jest ukryta, bo w niej siedzi kamera; widac ja w lustrze i po upadku z wysoka.
    [DefaultExecutionOrder(-60)]
    public class MinerBody : MonoBehaviour
    {
        const float Back = -.24f; public Miner miner; public Ragdoll rag; Player player; bool shown = true, face, air, dead; float t, rising = -1, speed; Vector3 start, eye; Quaternion eyeTurn; SkinnedMeshRenderer[] heads;
        static readonly string[] Head = { "Body_Head", "Eyes_", "Mouth_", "Hair_", "Beard_", "Hat_", "Eyewear_", "Neck_Scarf" };
        /// Lezy albo wstaje
        public bool Down { get { return rag != null || rising >= 0; } }

        public static MinerBody Create(Player p)
        {
            Inp.down = false; var m = Miner.Create("Gornik", p.transform); if (!m) return null; var b = p.gameObject.AddComponent<MinerBody>(); b.miner = m; b.player = p; p.body = b; m.transform.localPosition = new Vector3(0, 0, Back);
            // lampa jest na kasku, wiec cien wlasnego ciala zaslanialby caly snop swiatla
            foreach (var r in m.parts) { r.shadowCastingMode = ShadowCastingMode.Off; r.updateWhenOffscreen = true; r.gameObject.layer = 2; }
            b.heads = Heads(m); foreach (var r in b.heads) r.forceRenderingOff = true; return b;
        }
        void OnDestroy() { Inp.down = false; }
        void Show(bool on) { if (on == shown) return; shown = on; foreach (var r in miner.parts) r.enabled = on; }
        void Face(bool on) { if (on == face) return; face = on; foreach (var r in heads) r.forceRenderingOff = !on; }
        /// Czesci, ktore zaslanialyby kamere siedzaca w glowie
        public static SkinnedMeshRenderer[] Heads(Miner m) { return Array.FindAll(m.parts, r => Array.Exists(Head, h => r.name.StartsWith(h, StringComparison.Ordinal))); }
        /// Lustro prosi o cala postac, a zaraz potem oddaje ukryte czesci
        public void Whole(bool on) { foreach (var r in miner.parts) r.enabled = on || shown; foreach (var r in heads) r.forceRenderingOff = !on && !face; }

        void LateUpdate()
        {
            float dt = Time.deltaTime; if (rag != null) { Lie(dt); return; } if (rising >= 0) { GetUp(dt); return; }
            // cialo widac tylko wtedy, gdy kamera naprawde jest w glowie i patrzy tam, gdzie gracz (nie w menu, nie w locie)
            var c = player.cam.transform; Show(!player.fly && !player.swimming && (c.localPosition - new Vector3(0, 1.62f, 0)).sqrMagnitude < .1f && Vector3.Dot(c.right, transform.right) > .8f); Jump(dt);
            var life = player.game.lobby ? player.game.lobby.life : null; var v = player.cc.velocity; v.y = 0; float s = speed = player.locked || player.transform.parent && !player.Grounded ? 0 : v.magnitude;
            if (player.Climbing) miner.Play("Walk", .8f); else if (life && life.hand) miner.Play("Carry", s > .3f ? 1.3f : .6f); else if (s > 5.6f) miner.Play("Run", s / 6); else if (s > .4f) miner.Play("Walk", Mathf.Max(.7f, s / 2.6f)); else miner.Play("Idle");
        }

        // ---------- skok ----------
        void Jump(float dt)
        {
            var p = miner.pose; float v = player.Lift; bool now = player.Airborne; if (now && !air) p.flip = !p.flip; air = now; float up = now ? Mathf.Clamp01((v - .8f) / 3.5f) : 0, dn = now ? Mathf.Clamp01((-v - 4.5f) / 5) : 0, a = 1 - Mathf.Exp(-dt * (now ? 13 : 18));
            p.rise = Mathf.Lerp(p.rise, up, a); p.fall = Mathf.Lerp(p.fall, dn, a); p.tuck = Mathf.Lerp(p.tuck, now ? 1 - up - dn : 0, a); p.phase += dt * Mathf.Lerp(7, 15, Mathf.Clamp01(-v / 16));
            // w biegu nogi maja od razu lapac krok, wiec przysiad jest plytszy
            float q = now ? 0 : player.Squash * (speed > 2 ? .55f : 1); p.crouch = Mathf.Clamp01(q * 1.7f - .7f); p.land = Mathf.Clamp01(q * 1.8f) * (1 - p.crouch);
        }

        // ---------- upadek z wysoka ----------
        /// Zamienia gracza w bezwladne cialo. false = teraz sie nie da (np. w pociagu)
        public bool Crash(Vector3 push, bool faint)
        {
            if (Down || !miner || player.transform.parent || player.locked) return false; dead = faint; t = 0; start = player.transform.position; var c = player.cam.transform; eye = c.position; eyeTurn = c.rotation; player.locked = Inp.down = true; player.cc.enabled = false; Show(true);
            var p = miner.pose; p.rise = p.tuck = p.fall = p.land = p.crouch = 0; rag = new Ragdoll(miner, Vector3.ClampMagnitude(push * 1.15f, 7) + Vector3.down * 2, transform.right * UnityEngine.Random.Range(1.2f, 2.2f) + transform.up * UnityEngine.Random.Range(-1.5f, 1.5f)); return true;
        }
        /// Ktos inny przeniosl albo odblokowal gracza (omdlenie, powrot do lobby): bez wstawania
        bool Taken { get { return !player.locked || player.game.busy || (player.transform.position - start).sqrMagnitude > .01f; } }
        void Cancel() { if (rag != null) rag.End(); rag = null; rising = -1; miner.Snap(); miner.pose.crouch = 0; Inp.down = false; player.cc.enabled = true; Face(false); if (!player.game.busy) player.locked = false; }
        void Lie(float dt)
        {
            if (Taken) { Cancel(); return; } t += dt; Vector3 at, to; View(rag.Hips.position, out at, out to); float k = Mathf.Clamp01(t / .5f); Place(at, to, k * k * (3 - 2 * k));
            if (dead && t > 2.4f) { Cancel(); player.game.Faint(); return; } if (dead || t < 1.7f || rag.Speed > .4f && t < 4.2f) return;
            // miejsce do stania: ziemia pod biodrami, o ile gracz sie tam zmiesci
            var h = rag.Hips.position; int mask = ~((1 << 2) | (1 << Loose.Small) | (1 << Loose.Man)); RaycastHit hit; var p = start; if (Physics.SphereCast(h + Vector3.up * .45f, .2f, Vector3.down, out hit, 4, mask, QueryTriggerInteraction.Ignore)) { var g = new Vector3(h.x, hit.point.y + .06f, h.z); if (!Physics.CheckCapsule(g + Vector3.up * .5f, g + Vector3.up * 1.45f, .3f, mask, QueryTriggerInteraction.Ignore)) p = g; } else if (h.y < start.y - 2) p = h;
            rag.End(); rag = null; player.Carry(p, 0); start = player.transform.position; rising = 0; var c = player.cam.transform; eye = c.position; eyeTurn = c.rotation;
        }
        void GetUp(float dt)
        {
            if (Taken) { Cancel(); return; } rising += dt; miner.Play("Idle"); float k = Mathf.Clamp01(rising / (Miner.Rise + .1f)), e = k * k * (3 - 2 * k); miner.pose.crouch = Mathf.Sin(k * Mathf.PI) * .9f; var c = player.cam.transform; c.position = Vector3.Lerp(eye, player.transform.position + Vector3.up * 1.62f, e); c.rotation = Quaternion.Slerp(eyeTurn, player.transform.rotation, e); Hide(); if (k < 1) return;
            rising = -1; miner.pose.crouch = 0; Face(false); Inp.down = false; player.locked = false; player.Settle();
        }
        /// Kamera cofa sie za cialo i omija sciany
        void View(Vector3 body, out Vector3 at, out Vector3 to)
        {
            to = body + Vector3.up * .25f; var d = -transform.forward * 2.7f + Vector3.up * 1.5f + transform.right * .5f; RaycastHit h; float l = d.magnitude; if (Physics.SphereCast(to, .18f, d / l, out h, l, ~((1 << 2) | (1 << Loose.Small) | (1 << Loose.Man)), QueryTriggerInteraction.Ignore)) l = Mathf.Max(.5f, h.distance); at = to + d.normalized * l;
        }
        void Place(Vector3 at, Vector3 to, float k) { var c = player.cam.transform; c.position = Vector3.Lerp(eye, at, k); c.rotation = Quaternion.Slerp(eyeTurn, Quaternion.LookRotation(to - c.position), k); Hide(); }
        void Hide() { Face((player.cam.transform.position - miner.pose.head.position).sqrMagnitude > .55f * .55f); }
    }
}
