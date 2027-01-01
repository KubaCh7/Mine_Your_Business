using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CaveTest
{
    /// Miejsce dla menu glownego w grze sieciowej, zanim istnieje gracz i lobby: kamera menu, powietrze, efekty obrazu i grafika.
    /// Znika, gdy tylko gra buduje lobby, i wraca po wyjsciu do menu. Wersja solo go nie uzywa, tam menu patrzy kamera gracza.
    public class MenuStage : MonoBehaviour
    {
        public Camera cam; public Look look; public VolumeProfile post; int mask; Color back; float near, far;

        public static MenuStage Create(Camera cam)
        {
            Props.Load(); var o = new GameObject("Scena menu"); var s = o.AddComponent<MenuStage>(); s.cam = cam; s.mask = cam.cullingMask; s.back = cam.backgroundColor; s.near = cam.nearClipPlane; s.far = cam.farClipPlane;
            var spec = Lobby.Weather(); cam.cullingMask = ~(1 << 5); cam.nearClipPlane = .06f; cam.farClipPlane = 420; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = spec.fog;
            var d = cam.GetUniversalAdditionalCameraData(); d.renderPostProcessing = true; d.requiresDepthTexture = true; d.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            s.post = Game.Post(o.transform); Gfx.Begin(o, null, cam, d); RenderSettings.skybox = null; RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.reflectionIntensity = 0;
            s.look = new Look(); s.look.Apply(spec); cam.backgroundColor = Look.Back(spec.fog); Look.Water(-999); Options.Begin(s.post, cam); return s;
        }
        void Update() { look.Tick(cam.transform.position); }
        void OnDestroy() { if (post) Destroy(post); if (!cam) return; cam.cullingMask = mask; cam.backgroundColor = back; cam.nearClipPlane = near; cam.farClipPlane = far; }
    }
}
