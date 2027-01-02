using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CaveTest
{
    public enum GfxLevel { Low, Medium, High }

    /// Jakosc grafiki: niska i srednia maja wygladac jak wysoka, tylko taniej. F9 zmienia poziom, F8 pokazuje i chowa licznik klatek.
    /// Dla menu ustawien: Level i Set, VSync, Cap, Counter. Wszystko zapisuje sie samo.
    /// Inne skrypty tylko czytaja Gfx.Level i ewentualnie sluchaja Gfx.Changed. Shadery maja globalna liczbe _CaveLow (1 = niska jakosc).
    /// Ustawienia projektu zostaja nietkniete: na czas gry dziala kopia pliku URP, a po wyjsciu wraca oryginal.
    public class Gfx : MonoBehaviour
    {
        const string Key = "CaveTest.gfx";
        static GfxLevel level; static bool known;
        public static event Action Changed;

        /// Pierwszy raz poziom dobiera sie sam do karty graficznej, potem pamieta wybor gracza
        public static GfxLevel Level
        {
            get { if (!known) { known = true; level = PlayerPrefs.HasKey(Key) ? (GfxLevel)Mathf.Clamp(PlayerPrefs.GetInt(Key), 0, 2) : Guess(); } return level; }
        }
        public static void Set(GfxLevel l, bool save = true)
        {
            known = true; level = l; if (save) PlayerPrefs.SetInt(Key, (int)l);
            if (me) me.Apply(); if (Changed != null) Changed();
        }
        static GfxLevel Guess()
        {
            int mb = SystemInfo.graphicsMemorySize; string n = SystemInfo.graphicsDeviceName.ToLowerInvariant();
            // Mac z chipem Apple nie podaje w nazwie, ile ma pamieci dla obrazu, a pelny ekran Retina to duzo punktow: zwykly chip i Air dostaja srednie, Pro, Max i Ultra wysokie.
            if (n.Contains("apple")) return n.Contains("pro") || n.Contains("max") || n.Contains("ultra") ? GfxLevel.High : GfxLevel.Medium;
            bool weak = n.Contains("intel") && !n.Contains("arc") || n.Contains("radeon(tm) graphics") || n.Contains("vega") && mb < 7000;
            return weak || mb < 3500 || SystemInfo.processorCount <= 4 ? GfxLevel.Low : mb < 7000 ? GfxLevel.Medium : GfxLevel.High;
        }
        // ---------- rowne tempo klatek ----------
        // Bez ograniczenia mocna karta robi setki nierownych klatek na sekunde, wiec obraz szarpie, a smieci w pamieci rosna szybciej.
        const string SyncKey = "CaveTest.vsync", CapKey = "CaveTest.cap", CounterKey = "CaveTest.counter";
        /// Tyle klatek, ile pokazuje monitor (domyslnie tak)
        public static bool VSync { get { return PlayerPrefs.GetInt(SyncKey, 1) == 1; } set { PlayerPrefs.SetInt(SyncKey, value ? 1 : 0); if (me) me.Pace(); } }
        /// Najwiecej klatek na sekunde, gdy VSync jest wylaczony; 0 = bez ograniczenia
        public static int Cap { get { return PlayerPrefs.GetInt(CapKey, 0); } set { PlayerPrefs.SetInt(CapKey, Mathf.Max(0, value)); if (me) me.Pace(); } }
        /// Licznik klatek u gory ekranu (domyslnie widoczny)
        public static bool Counter { get { return PlayerPrefs.GetInt(CounterKey, 1) == 1; } set { PlayerPrefs.SetInt(CounterKey, value ? 1 : 0); if (me && me.meter) me.meter.enabled = value; } }
        /// Test w ukrytym oknie narzuca swoja liczbe klatek (0 = ustawienia gracza): z VSync Windows daje takiemu oknu tylko kilka klatek na sekunde
        public static int Forced;
        void Pace()
        {
            if (Forced > 0) { QualitySettings.vSyncCount = 0; Application.targetFrameRate = Forced; return; }
            // okno gry w edytorze nie slucha vSyncCount, wiec tam pilnujemy liczby klatek monitora
            bool sync = VSync; int hz = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value); if (hz < 30) hz = 60;
            QualitySettings.vSyncCount = sync && !Application.isEditor ? 1 : 0; Application.targetFrameRate = sync ? Application.isEditor ? hz : -1 : Cap > 0 ? Cap : -1;
        }
        static T Pick<T>(T low, T medium, T high) { return Level == GfxLevel.Low ? low : Level == GfxLevel.Medium ? medium : high; }

        // ---------- liczby dla innych skryptow ----------
        // Lampy, poswiaty i dym sa takie same na kazdym poziomie, bo to one robia klimat. Oszczedzamy na tym, czego nie widac (Detail.cs).
        /// Ile lamp moze swiecic naraz (n = ile chce dane miejsce)
        public static int Lamps(int n) { return n; }
        /// Ile lamp ma poswiate w kurzu
        public static int Halos { get { return 16; } }
        /// Ile lamp, oprocz latarki gracza, rzuca cienie. Druga gasnie dopiero, gdy slaby komputer mimo wszystko nie wyrabia
        public static int Shadows { get { return Trial == "no lamp shadows" ? 0 : Level == GfxLevel.Low && scale <= Floor + .01f && Floor < Top ? 1 : 2; } }
        /// Mnoznik ilosci czastek
        public static float Haze { get { return 1; } }
        /// Kazdy przedmiot z Props.Put trafia tutaj, zeby w oddali mogl dostac prostsza siatke
        public static void Small(Renderer r) { Detail.Add(r); }
        /// Cienie lamp: srednie rozmycie zamiast najdrozszego
        public static void Soft(Light l) { l.GetUniversalAdditionalLightData().softShadowQuality = Pick(SoftShadowQuality.Medium, SoftShadowQuality.Medium, SoftShadowQuality.UsePipelineSettings); }
        /// Czy kula jest w kadrze gracza. Zapas jest na szybki obrot glowy. Wysoka jakosc: zawsze tak
        public static bool Sees(Vector3 p, float r)
        {
            if (Level == GfxLevel.High || !me || !me.Eye) return true; var c = me.Eye; if (me.seen != Time.frameCount) { me.seen = Time.frameCount; GeometryUtility.CalculateFrustumPlanes(c, me.planes); }
            r += 2 + (p - c.transform.position).magnitude * .2f; for (int i = 0; i < 4; i++) if (me.planes[i].GetDistanceToPoint(p) < -r) return false; return true;
        }

        // ---------- render scale: how many pixels the world is drawn with. Menus and the HUD always use the full window ----------
        const string RenderKey = "CaveTest.render";
        /// The player's own choice in percent; 0 = auto: the scale follows the window and the speed of the graphics card
        public static int Render { get { return PlayerPrefs.GetInt(RenderKey, 0); } set { PlayerPrefs.SetInt(RenderKey, value); if (me) me.Fresh(); } }
        /// 0 = not asked yet, 1 = other card, 2 = ordinary Apple chip, 3 = Apple Pro, Max or Ultra
        static int chip; static bool Apple { get { return Chip > 1; } } static bool BigApple { get { return Chip > 2; } }
        static int Chip { get { if (chip == 0) { string n = SystemInfo.graphicsDeviceName.ToLowerInvariant(); chip = !n.Contains("apple") ? 1 : n.Contains("pro") || n.Contains("max") || n.Contains("ultra") ? 3 : 2; } return chip; } }
        /// Most pixels worth drawing, in millions. A Retina screen has 4 to 8 million of them, far more than the eye can tell apart in a moving picture
        static float Budget { get { return Apple ? BigApple ? Pick(2.1f, 3.7f, 5) : Pick(1.6f, 2.3f, 3) : Pick(2.1f, 3.7f, 1000); } }
        /// Auto begins here ...
        static float Auto { get { return Mathf.Clamp(Mathf.Sqrt(Budget * 1e6f / Mathf.Max(1, (float)Screen.width * Screen.height)), .5f, 1); } }
        static float Top { get { return Render > 0 ? Mathf.Clamp(Render / 100f, .5f, 1) : Auto; } }
        /// ... and goes no lower than this: never under 720 lines, unless the window itself is smaller
        static float Floor { get { return Render > 0 ? Top : Mathf.Min(Top, Mathf.Max(.5f, 720f / Mathf.Max(1, Screen.height))); } }
        static float scale = 1; /// A test holds the scale where it is
        public static bool hold; public static int Steps { get { return 2; } } public static float Sharpness { get { return scale; } }
        /// For tests: 0 = where auto begins, 1 = the lowest
        public static void Force(int step) { scale = step > 0 ? Floor : Top; if (me) me.Resize(); }
        /// For the test "-netsmoke frames -probe": one part of the picture switched off or made cheaper
        public static string Trial = "";
        /// For the test "-load 2": so many times more pixels across and down than the scale says, which makes a strong card behave like a weak one
        public static float Load = 1;
        // 60 frames a second leave 16.7 ms. With VSync a frame that misses it by a hair waits for the next picture of the monitor, so 60 falls to 30 at once:
        // the time of a frame says little then, and the graphics card is asked for its own time.
        const float Window = 1; float sum, from, cardSum; int count, cards, wide, high; readonly ScalePilot pilot = new ScalePilot(); readonly FrameTiming[] card = new FrameTiming[1];

        /// Every second: too slow because of the graphics card = fewer pixels. If that did not help, the processor is to blame and the sharpness comes back
        void Adapt()
        {
            if (Screen.width != wide || Screen.height != high) Fresh();
            if (hold || Forced > 0 || Render > 0 || !Application.isFocused && Load == 1 || game && game.busy || Time.timeSinceLevelLoad < 5) { Clean(); return; }
            FrameTimingManager.CaptureFrameTimings(); if (FrameTimingManager.GetLatestTimings(1, card) > 0 && card[0].gpuFrameTime > .1) { cardSum += (float)card[0].gpuFrameTime; cards++; }
            float now = Time.unscaledTime; if (now < from) return; sum += Time.unscaledDeltaTime * 1000; count++; if (now < from + Window) return;
            // Metal counts two overlapping frames, so its number is 1.2 to 1.7 times the real cost (measured on an M4 Pro)
            // a limit the player has chosen is not slowness, and neither is a monitor of 50 Hz
            float hz = (float)Screen.currentResolution.refreshRateRatio.value, ms = sum / count, gpu = cards * 2 > count ? cardSum / cards * (Apple ? .8f : 1) : 0, slow = Mathf.Max(18.5f, VSync ? hz > 30 ? 1150f / hz : 0 : Cap > 0 ? 1150f / Cap : 0); Clean();
            float to = pilot.Next(now, scale, Top, Floor, ms, gpu, slow); if (to != scale) { scale = to; Resize(); }
        }
        void Clean() { sum = cardSum = 0; count = cards = 0; from = Time.unscaledTime + .4f; }
        void Fresh() { wide = Screen.width; high = Screen.height; scale = Top; pilot.Reset(); Clean(); Resize(); }
        void Resize()
        {
            if (!copy) return; copy.renderScale = scale * Load; copy.upscalingFilter = scale * Load < 1 ? UpscalingFilterSelection.FSR : source.upscalingFilter;
        }
        /// See Trial. Names that this method does not know leave the picture as it is
        public static void Try(string what)
        {
            Trial = what; if (!me || !me.copy) return; me.Apply(); hold = true; if (what == "lowest scale") Force(1); else if (what == "full window" || what == "as before") { scale = 1; me.Resize(); }
            foreach (var f in me.ssao) if (f) f.SetActive(what != "no corner shade"); if (what == "half corner shade") me.Occlusion(true); if (what == "as before") me.Occlusion(Level == GfxLevel.Low); if (what == "no edges") Shader.SetGlobalFloat("_CaveLow", 1);
            if (me.view) { me.view.renderPostProcessing = what != "no effects"; me.view.renderShadows = what != "no shadows"; if (what == "no smoothing") me.view.antialiasing = AntialiasingMode.None; }
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.shadows == LightShadows.Soft) { if (what == "cheap soft shadows") l.GetUniversalAdditionalLightData().softShadowQuality = SoftShadowQuality.Low; else Soft(l); }
            if (me.copy.scriptableRenderer is UniversalRenderer u) u.depthPrimingMode = what == "depth first" ? DepthPrimingMode.Forced : DepthPrimingMode.Disabled;
        }

        static Gfx me; Game game; Player player; Camera cam; Camera Eye { get { return player ? player.cam : cam; } } UniversalAdditionalCameraData view; UniversalRenderPipelineAsset copy, source; RenderPipelineAsset before; int fps, sync, seen = -1; readonly Plane[] planes = new Plane[6];
        readonly List<ScriptableRendererFeature> ssao = new List<ScriptableRendererFeature>(); readonly List<string> ssaoWas = new List<string>(); FrameMeter meter; Detail detail;

        /// g = gra albo null, gdy to dopiero menu przed polaczeniem (MenuStage); wtedy liczy sie kamera cam
        public static Gfx Begin(GameObject o, Game g, Camera cam, UniversalAdditionalCameraData view)
        {
            var x = o.AddComponent<Gfx>(); me = x; x.game = g; x.player = g ? g.player : null; x.cam = cam; x.view = view; x.fps = Application.targetFrameRate; x.sync = QualitySettings.vSyncCount; x.before = QualitySettings.renderPipeline;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp)
            {
                x.source = urp; x.copy = Instantiate(urp); x.copy.name = urp.name + " (CaveTest)"; QualitySettings.renderPipeline = x.copy;
                // 12 scian cieni dwoch lamp i latarka po 512 mieszcza sie w atlasie 2048. Tyle i tak wychodzilo po zmniejszeniu przez Unity, wiec obraz jest ten sam
                JsonUtility.FromJsonOverwrite("{\"m_AdditionalLightsShadowResolutionTierHigh\":512}", x.copy);
                foreach (var d in x.copy.rendererDataList) if (d) foreach (var f in d.rendererFeatures) if (f is ScreenSpaceAmbientOcclusion) { x.ssao.Add(f); x.ssaoWas.Add(JsonUtility.ToJson(f)); }
            }
            x.detail = Detail.Create(o, cam); x.meter = o.AddComponent<FrameMeter>(); x.meter.enabled = Counter; if (g && (Application.isEditor || Debug.isDebugBuild)) g.gameObject.AddComponent<FrameLog>().game = g; x.Pace(); x.Apply(); return x;
        }
        /// Pierwszy widok kazdego materialu przycina gre, bo karta dopiero go przygotowuje. Dlatego na starcie ogladamy wazne miejsca w malym, niewidocznym obrazku
        IEnumerator Start() { if (!player) yield break; yield return null; yield return Warm(Lobby.Spawn + Vector3.up * 1.6f, new Vector3(0, 1.8f, 0), new Vector3(28, 1.8f, 3), new Vector3(0, 6, 0)); var m = FindAnyObjectByType<Mirrors>(); if (m) yield return m.Warm(); }
        /// How far the unseen pictures reach, one after another. Everything new in one picture is prepared in one go, so the first place is looked at a bit further each time: several short waits instead of a long one
        public static readonly float[] Reach = { 2.5f, 5, 9, 16, 1e5f };
        public static IEnumerator Warm(params Vector3[] at)
        {
            for (int n = 0; n < at.Length; n++) for (int i = 0; i < 4; i++) for (int j = n == 0 ? 0 : Reach.Length - 1; j < Reach.Length; j++)
                {
                    var p = at[n];
                    if (!me || !me.player) yield break; var c = me.player.cam; var t = c.transform; var p0 = t.localPosition; var q0 = t.localRotation; var old = c.targetTexture; var rt = RenderTexture.GetTemporary(480, 270, 24, RenderTextureFormat.ARGB32);
                    t.SetPositionAndRotation(p, Quaternion.Euler(8, i * 90, 0)); c.targetTexture = rt; float far = c.farClipPlane; c.farClipPlane = Mathf.Min(far, Reach[j]); c.Render(); c.farClipPlane = far; c.targetTexture = old; t.localPosition = p0; t.localRotation = q0; RenderTexture.ReleaseTemporary(rt); yield return null;
                }
        }
        /// Film ma w grze sieciowej wlasna kamere: na ten czas dostaje te sama jakosc i to od niej licza sie dalekie przedmioty
        public static void Watch(Camera c) { if (!me) return; me.view = c.GetUniversalAdditionalCameraData(); me.detail.Watch(c); me.Smooth(); }
        void Smooth() { if (view) { view.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; view.antialiasingQuality = Pick(AntialiasingQuality.Low, AntialiasingQuality.Medium, AntialiasingQuality.High); } }
        /// back = give the project its own numbers again. In the game the corners are a bit darker and softer, so that things stand on the ground instead of floating
        void Occlusion(bool half, bool back = false) { for (int i = 0; i < ssao.Count; i++) if (ssao[i]) { JsonUtility.FromJsonOverwrite(ssaoWas[i], ssao[i]); if (!back) JsonUtility.FromJsonOverwrite("{\"m_Settings\":{" + (Look.Stylized ? "\"Intensity\":0.9,\"Radius\":0.45" : "\"Intensity\":0.5,\"Radius\":0.3") + (half ? ",\"Downsample\":true" : "") + "}}", ssao[i]); } }
        void OnDestroy()
        {
            // wszystko, co wspolne z reszta projektu, wraca na swoje miejsce
            Occlusion(false, true); if (copy) { if (QualitySettings.renderPipeline == copy) QualitySettings.renderPipeline = before; Destroy(copy); }
            Application.targetFrameRate = fps; QualitySettings.vSyncCount = sync; Shader.SetGlobalFloat("_CaveLow", 0); hold = false; scale = 1; if (me == this) me = null;
        }
        void Update()
        {
            Adapt(); var k = Keyboard.current; if (k == null || Inp.test) return;
            if (k.f9Key.wasPressedThisFrame) { Set((GfxLevel)(((int)Level + 1) % 3)); if (game) game.Note("Graphics: " + Level, 2.5f); }
            if (k.f8Key.wasPressedThisFrame) Counter = !Counter;
        }

        void Apply()
        {
            bool low = Level == GfxLevel.Low, high = Level == GfxLevel.High; Shader.SetGlobalFloat("_CaveLow", low ? 1 : 0);
            // zaden shader w grze nie czyta kopii obrazu, wiec nie robimy jej na zadnym poziomie
            if (copy) copy.supportsCameraOpaqueTexture = false; Fresh();
            Occlusion(!high); Smooth();
            if (player) Soft(player.lamp); if (!high) Merge.Use(false); detail.Use(!high); if (high) Merge.Use(true);
        }
    }

    /// Decides once a second with what share of the pixels the world is drawn. Plain numbers in, one number out, so a test can feed it any computer
    public class ScalePilot
    {
        const float Goal = 13, Wait = 20, Keep = 600; float last, before, rest, good, climbed = -99, from, bad, badAt, pause = 120; bool tried;
        public void Reset() { tried = false; rest = good = 0; climbed = -99; bad = 0; pause = 120; }
        /// ms = time of a frame, gpu = what the graphics card needed for it (0 = it does not say), slow = from here on a frame is too slow
        public float Next(float now, float scale, float top, float floor, float ms, float gpu, float slow)
        {
            float cost = gpu > 0 ? gpu : ms;
            // fewer pixels did not help, so it is not the card: back again, and leave it alone for a while
            if (tried) { tried = false; if (ms > slow && cost > last * .95f) { rest = now + pause; pause = Keep; good = now; bad = 0; return before; } }
            if (ms > slow)
            {
                good = now; if (now < rest || scale <= floor + .01f || gpu > 0 && gpu < Goal) return scale;
                // climbing back was a mistake: one step down again, and no further than that for ten minutes
                if (now - climbed < 5) { bad = scale; badAt = now; climbed = -99; return from; }
                last = cost; before = scale; tried = true; return Mathf.Max(floor, gpu > 0 ? Mathf.Min(scale * Mathf.Sqrt(Goal / gpu), scale * .94f) : floor);
            }
            if (scale >= top || now <= good + Wait) return scale;
            float up = Mathf.Min(top, scale + .08f); if (bad > 0 && up > bad - .01f) { if (now < badAt + Keep) return scale; bad = 0; }
            if (gpu > 0 && gpu * up * up / (scale * scale) > Goal) { good = now; return scale; }
            good = climbed = now; from = scale; return up;
        }
    }

    /// Licznik klatek u gory ekranu: klatki na sekunde, a pod spodem czas klatki i najgorsza klatka z ostatniej pol sekundy. W cienkim wygladzie w prawym gornym rogu, bez najgorszej klatki
    public class FrameMeter : MonoBehaviour
    {
        float sum, worst, until; int n; string main = "", more = "", brief = ""; GUIStyle big, small;
        void Awake() { useGUILayout = false; }
        void OnEnable() { sum = worst = 0; n = 0; until = Time.unscaledTime + .5f; main = "... FPS"; more = brief = ""; }
        void Update()
        {
            float d = Time.unscaledDeltaTime * 1000; sum += d; worst = Mathf.Max(worst, d); n++; if (Time.unscaledTime < until) return;
            main = (1000 * n / sum).ToString("0") + " FPS"; more = (sum / n).ToString("0.0") + " ms   worst " + worst.ToString("0") + " ms   " + Gfx.Level + (Gfx.Sharpness < 1 ? " " + (Gfx.Sharpness * 100).ToString("0") + "%" : "") + "   [F8]"; brief = (sum / n).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms"; sum = worst = 0; n = 0; until = Time.unscaledTime + .5f;
        }
        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return; if (MineYourBusiness.Core.Hud.Thin) { Thin(); return; } if (big == null) { big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold }; small = new GUIStyle(big) { fontStyle = FontStyle.Normal }; }
            float k = Screen.height / 900f; GUI.depth = -50; big.fontSize = Mathf.RoundToInt(24 * k); small.fontSize = Mathf.RoundToInt(13 * k); Put(new Rect(0, 4 * k, Screen.width, 34 * k), main, big, k); Put(new Rect(0, 33 * k, Screen.width, 22 * k), more, small, k);
        }
        void Thin()
        {
            GUI.depth = -50; float k = MineYourBusiness.Core.Stone.Unit, w = MineYourBusiness.Core.Sketch.Wide(brief, 10); MineYourBusiness.Core.Stone.Begin(Screen.width - 330 * k, 32 * k, k);
            MineYourBusiness.Core.Sketch.Text(new Rect(0, 0, 300, 18), brief, 10, Color.white, TextAnchor.LowerRight); MineYourBusiness.Core.Sketch.Text(new Rect(0, 0, 300 - w - 8, 18), main, 16, Color.white, TextAnchor.LowerRight); MineYourBusiness.Core.Stone.End();
        }
        static void Put(Rect r, string s, GUIStyle g, float k) { GUI.color = new Color(0, 0, 0, .8f); GUI.Label(new Rect(r.x + k, r.y + k, r.width, r.height), s, g); GUI.color = Color.white; GUI.Label(r, s, g); }
    }
}
