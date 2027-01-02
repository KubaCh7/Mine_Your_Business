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
            bool chip = n.Contains("intel") && !n.Contains("arc") || n.Contains("radeon(tm) graphics") || n.Contains("vega") && mb < 7000;
            return chip || mb < 3500 || SystemInfo.processorCount <= 4 ? GfxLevel.Low : mb < 7000 ? GfxLevel.Medium : GfxLevel.High;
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
        public static int Shadows { get { return Level == GfxLevel.Low && strain >= Scale.Length - 1 ? 1 : 2; } }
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

        // ---------- rozdzielczosc: spada tylko wtedy, gdy komputer nie wyrabia ----------
        static readonly float[] LowScale = { 1, .88f, .77f, .70f, .70f }, MediumScale = { 1, .92f, .85f }, HighScale = { 1 };
        static float[] Scale { get { return Pick(LowScale, MediumScale, HighScale); } }
        /// Ktory stopien oszczedzania dziala teraz (0 = pelna rozdzielczosc) i czy test trzyma go na sztywno
        static int strain; public static bool hold; public static int Steps { get { return Scale.Length; } } public static float Sharpness { get { return Scale[strain]; } }
        public static void Force(int step) { strain = Mathf.Clamp(step, 0, Scale.Length - 1); if (me) me.Resize(); }
        const float Slow = 20, Fine = 17.6f, Window = 2; float sum, from, last, rest, good; int count; bool tried;

        /// Co 2 sekundy: za wolno = stopien nizej; jesli to nic nie dalo, winny jest procesor i ostrosc wraca
        void Adapt()
        {
            if (hold || Level == GfxLevel.High || !Application.isFocused || game && game.busy || Time.timeSinceLevelLoad < 5) { Clean(); return; }
            float now = Time.unscaledTime; if (now < from) return; sum += Time.unscaledDeltaTime * 1000; count++; if (now < from + Window) return;
            float ms = sum / count; Clean();
            if (tried) { tried = false; if (ms > last * .97f) { strain--; Resize(); rest = now + 60; return; } }
            if (ms > Slow) { good = now; if (strain < Scale.Length - 1 && now > rest) { last = ms; tried = true; strain++; Resize(); } }
            else if (ms > Fine) good = now; else if (strain > 0 && now > good + 40) { good = now + 80; strain--; Resize(); }
        }
        void Clean() { sum = 0; count = 0; from = Time.unscaledTime + .5f; }
        void Resize()
        {
            if (!copy) return; float s = Scale[strain]; copy.renderScale = s; copy.upscalingFilter = s < 1 ? UpscalingFilterSelection.FSR : source.upscalingFilter;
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
        IEnumerator Start() { if (!player) yield break; yield return null; yield return Warm(Lobby.Spawn + Vector3.up * 1.6f, new Vector3(0, 1.8f, 0), new Vector3(28, 1.8f, 3), new Vector3(0, 6, 0)); }
        public static IEnumerator Warm(params Vector3[] at)
        {
            foreach (var p in at) for (int i = 0; i < 4; i++)
                {
                    if (!me || !me.player) yield break; var c = me.player.cam; var t = c.transform; var p0 = t.localPosition; var q0 = t.localRotation; var old = c.targetTexture; var rt = RenderTexture.GetTemporary(480, 270, 24, RenderTextureFormat.ARGB32);
                    t.SetPositionAndRotation(p, Quaternion.Euler(8, i * 90, 0)); c.targetTexture = rt; c.Render(); c.targetTexture = old; t.localPosition = p0; t.localRotation = q0; RenderTexture.ReleaseTemporary(rt); yield return null;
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
            Application.targetFrameRate = fps; QualitySettings.vSyncCount = sync; Shader.SetGlobalFloat("_CaveLow", 0); hold = false; strain = 0; if (me == this) me = null;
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
            if (copy) copy.supportsCameraOpaqueTexture = false; strain = 0; tried = false; rest = good = 0; Clean(); Resize();
            Occlusion(low); Smooth();
            if (player) Soft(player.lamp); if (!high) Merge.Use(false); detail.Use(!high); if (high) Merge.Use(true);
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
            if (Event.current.type != EventType.Repaint || Options.Film) return; if (MineYourBusiness.Core.Hud.Thin) { Thin(); return; } if (big == null) { big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold }; small = new GUIStyle(big) { fontStyle = FontStyle.Normal }; }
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
