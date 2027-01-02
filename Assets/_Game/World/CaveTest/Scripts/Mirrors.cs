using System.Collections;
using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CaveTest
{
    /// Lustra w kwaterach, po jednym na lewo od kazdego komputera garderoby. Odbicie liczy tylko to lustro, przed ktorym stoi gracz.
    [DefaultExecutionOrder(100)]
    public class Mirrors : MonoBehaviour
    {
        const float W = 1, H = 1.95f, Floor = 4.24f, Seen = 6.5f; const int PW = 512, PH = 1000;
        public readonly List<Transform> all = new List<Transform>(); public int drawn; readonly List<MeshRenderer> glass = new List<MeshRenderer>(); Lobby lobby; Camera cam; RenderTexture rt; Material live, dull, frame, strip; Mesh quad; int now = -1; System.Action render; readonly Plane[] planes = new Plane[6];

        public static Mirrors Create(Lobby l)
        {
            var o = new GameObject("Lustra"); o.transform.SetParent(l.transform, false); var m = o.AddComponent<Mirrors>(); m.lobby = l; m.Setup(); return m;
        }
        void Setup()
        {
            rt = new RenderTexture(PW, PH, 24, RenderTextureFormat.DefaultHDR) { antiAliasing = 2, name = "Lustro", filterMode = FilterMode.Bilinear }; live = Props.New("Mirror", null); live.SetTexture("_Tex", rt); dull = Props.New("Mirror", null); dull.SetFloat("_Show", 0);
            frame = Props.New("Miner", null); frame.SetColor("_BaseColor", new Color(.16f, .13f, .10f)); frame.SetFloat("_Metal", .5f); strip = Props.New("Miner", null); strip.SetColor("_BaseColor", Color.black); strip.SetColor("_Emission", new Color(1.5f, 1.2f, .85f));
            quad = new Mesh { name = "Szyba lustra" }; quad.vertices = new[] { new Vector3(-W / 2, -H / 2, 0), new Vector3(W / 2, -H / 2, 0), new Vector3(-W / 2, H / 2, 0), new Vector3(W / 2, H / 2, 0) }; quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) }; quad.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward }; quad.triangles = new[] { 1, 3, 2, 1, 2, 0 }; quad.RecalculateBounds();
            var c = new GameObject("Kamera lustra"); c.transform.SetParent(transform, false); cam = c.AddComponent<Camera>(); cam.enabled = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.cullingMask = ~(1 << 5); cam.targetTexture = rt; var d = c.AddComponent<UniversalAdditionalCameraData>(); d.renderPostProcessing = false; d.renderShadows = false; d.volumeLayerMask = 0;
            foreach (var s in lobby.screens.Closets)
            {
                // wolna sciana jest 2.4 m w lewo od srodka ekranu i 1.03 m za jego szyba
                var f = s.forward; f.y = 0; f.Normalize(); var right = new Vector3(f.z, 0, -f.x); var at = s.position - right * 2.4f + f * .97f; at.y = Floor + .14f + H / 2; var g = new GameObject("Lustro"); g.transform.SetParent(transform, false); g.transform.position = at; g.transform.rotation = Quaternion.LookRotation(-f, Vector3.up); g.AddComponent<MeshFilter>().sharedMesh = quad; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = dull; r.shadowCastingMode = ShadowCastingMode.Off;
                Block(g.transform, new Vector3(0, 0, -.09f), new Vector3(W + .02f, H + .02f, .16f), frame, true); for (int i = -1; i <= 1; i += 2) { Block(g.transform, new Vector3(i * (W / 2 + .035f), 0, -.07f), new Vector3(.07f, H + .14f, .22f), frame, false); Block(g.transform, new Vector3(0, i * (H / 2 + .035f), -.07f), new Vector3(W, .07f, .22f), frame, false); }
                Block(g.transform, new Vector3(0, H / 2 + .12f, .03f), new Vector3(.7f, .05f, .07f), strip, false); all.Add(g.transform); glass.Add(r);
                var l = new GameObject("Swiatlo lustra").AddComponent<Light>(); l.transform.SetParent(g.transform, false); l.transform.localPosition = new Vector3(0, H / 2 + .05f, .45f); l.type = LightType.Point; l.color = new Color(1, .86f, .68f); l.intensity = 1.5f; l.range = 4.5f; l.shadows = LightShadows.None; l.enabled = false; lobby.look.lamps.Add(new Lamp { l = l, i = 1.5f, p = l.transform.position, f = Flick.Steady, glow = 0, room = 9 });
            }
        }
        static void Block(Transform t, Vector3 p, Vector3 s, Material m, bool solid) { var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = "Rama"; if (!solid) Destroy(g.GetComponent<Collider>()); g.transform.SetParent(t, false); g.transform.localPosition = p; g.transform.localScale = s; var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; }
        void OnDestroy() { if (rt) { rt.Release(); Destroy(rt); } foreach (var m in new[] { live, dull, frame, strip }) if (m) Destroy(m); if (quad) Destroy(quad); }

        void LateUpdate()
        {
            var main = lobby.game.player.cam; var eye = main.transform.position; int best = -1; float near = Seen;
            for (int i = 0; i < all.Count; i++) { var p = all[i].InverseTransformPoint(eye); if (p.z > .06f && p.z < near && Mathf.Abs(p.x) < 4 && Mathf.Abs(p.y) < 3) { near = p.z; best = i; } }
            if (best >= 0 && lobby.screens.Full >= 1) best = -1; if (best >= 0) { GeometryUtility.CalculateFrustumPlanes(main, planes); if (!GeometryUtility.TestPlanesAABB(planes, glass[best].bounds)) best = -1; }
            if (best != now) { if (now >= 0) glass[now].sharedMaterial = dull; if (best >= 0) glass[best].sharedMaterial = live; now = best; } if (best < 0) return;
            live.SetFloat("_Show", Mathf.Clamp01((Seen - near) / 1.2f)); Draw(all[best], main);
        }
        /// The first picture in a mirror made a Mac stand still for a second, because the graphics card prepares everything for it then. So a few are drawn unseen while the lobby starts, each reaching further (see Gfx.Reach)
        public IEnumerator Warm()
        {
            foreach (float reach in Gfx.Reach) { Peek(Mathf.Min(reach, 22)); yield return null; }
        }
        void Peek(float far)
        {
            if (now >= 0 || all.Count == 0 || !lobby.game.player) return; var eye = lobby.game.player.cam.transform; var net = GameServices.LocalBody; cam.ResetProjectionMatrix(); cam.nearClipPlane = .1f; cam.farClipPlane = far; cam.fieldOfView = 70; cam.aspect = W / H;
            cam.transform.SetPositionAndRotation(all[0].TransformPoint(new Vector3(0, 0, .1f)), all[0].rotation); cam.Render();
            var d = eye.forward; d.y = 0; if (d.sqrMagnitude < .01f) return; d.Normalize(); cam.transform.SetPositionAndRotation(eye.position + d * 2, Quaternion.LookRotation(-d)); if (lobby.game.Net && net != null) net.Reflect(render ??= cam.Render); else cam.Render();
        }
        /// Kamera stoi w odbitym oku i patrzy przez szybe jak przez okno, dlatego obraz jest od razu lustrzany.
        void Draw(Transform m, Camera main)
        {
            var e = m.InverseTransformPoint(main.transform.position); float d = e.z, n = d + .012f, k = n / d, far = 22; cam.transform.SetPositionAndRotation(m.TransformPoint(new Vector3(e.x, e.y, -d)), m.rotation); cam.nearClipPlane = n; cam.farClipPlane = n + far; cam.aspect = W / H; cam.backgroundColor = main.backgroundColor;
            cam.projectionMatrix = Matrix4x4.Frustum((-W / 2 - e.x) * k, (W / 2 - e.x) * k, (-H / 2 - e.y) * k, (H / 2 - e.y) * k, n, n + far); var body = lobby.body; if (body) body.Whole(true); /* w sieci cale cialo pokazuje na te chwile PlayerMiner */ var net = GameServices.LocalBody; float glow = Shader.GetGlobalFloat("_CaveGlowN"); Shader.SetGlobalFloat("_CaveGlowN", Shader.GetGlobalFloat("_CaveLampN")); if (lobby.game.Net && net != null) net.Reflect(render ??= cam.Render); else cam.Render(); Shader.SetGlobalFloat("_CaveGlowN", glow); if (body) body.Whole(false); drawn++;
        }
    }
}
