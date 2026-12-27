using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CaveTest
{
    /// Garderoba na caly ekran. Model stoi w malym studiu gleboko pod lobby i ma wlasna kamere, a WardrobePage rysuje reszte.
    public class Wardrobe : MonoBehaviour
    {
        /// Miniatura na monitorach w kwaterach: gornik gracza obracajacy sie w miejscu
        public const int TW = 64, TH = 104, Turns = 16; public readonly Color32[][] turn = new Color32[Turns][];
        public Miner miner; public WardrobePage page; Camera cam; Light[] lamps; RenderTexture big, small; Texture2D copy, lines; Rect at; float yaw = 20, idle, next, height = .95f, far = 4.4f; Vector2 last; int shot; bool open;

        public static Wardrobe Create(Transform parent)
        {
            var o = new GameObject("Garderoba"); o.transform.SetParent(parent, false); o.transform.position = new Vector3(0, -300, 0); var w = o.AddComponent<Wardrobe>(); w.miner = Miner.Create("Model", o.transform); if (!w.miner) { Destroy(o); return null; }
            foreach (var r in w.miner.parts) { r.updateWhenOffscreen = true; r.shadowCastingMode = ShadowCastingMode.Off; }
            w.page = new WardrobePage(new Canvas("Garderoba", WardrobePage.W, WardrobePage.H, FilterMode.Point), w.miner) { changed = w.Changed };
            var c = new GameObject("Kamera garderoby"); c.transform.SetParent(o.transform, false); w.cam = c.AddComponent<Camera>(); w.cam.enabled = false; w.cam.fieldOfView = 28; w.cam.nearClipPlane = .1f; w.cam.farClipPlane = 12; w.cam.clearFlags = CameraClearFlags.SolidColor; w.cam.backgroundColor = WardrobePage.Back; w.cam.allowHDR = false;
            var d = c.AddComponent<UniversalAdditionalCameraData>(); d.renderPostProcessing = false; d.renderShadows = false; d.volumeLayerMask = 0;
            w.lamps = new[] { w.Lamp(new Vector3(1.6f, 2.6f, 2.4f), new Color(1, .93f, .82f), 13), w.Lamp(new Vector3(-2.2f, 1.3f, 1.8f), new Color(.62f, .86f, 1), 5), w.Lamp(new Vector3(-1.2f, 2.2f, -1.9f), new Color(.35f, 1, .72f), 11), w.Lamp(new Vector3(1.5f, 1.2f, -1.8f), new Color(.35f, 1, .72f), 6) };
            w.Floor(); w.big = new RenderTexture(WardrobePage.PW * 4, WardrobePage.PH * 4, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "Model w garderobie" }; w.small = new RenderTexture(TW, TH, 24, RenderTextureFormat.ARGB32) { name = "Miniatura" }; w.copy = new Texture2D(TW, TH, TextureFormat.RGBA32, false);
            w.lines = new Texture2D(1, 4, TextureFormat.RGBA32, false) { name = "linie", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat }; w.lines.SetPixels32(new[] { new Color32(0, 0, 0, 60), new Color32(0, 0, 0, 60), new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0) }); w.lines.Apply(false); return w;
        }
        void OnDestroy() { if (big) { big.Release(); Destroy(big); } if (small) { small.Release(); Destroy(small); } Destroy(copy); Destroy(lines); if (page != null) Destroy(page.c.tex); if (grid) Destroy(grid); if (floor) Destroy(floor); }
        /// Swieca tylko w chwili robienia zdjecia, zeby nie zabieraly miejsca lampom lobby
        Light Lamp(Vector3 p, Color c, float i) { var l = new GameObject("Swiatlo garderoby").AddComponent<Light>(); l.transform.SetParent(transform, false); l.transform.localPosition = p; l.type = LightType.Point; l.color = c; l.intensity = i; l.range = 8; l.shadows = LightShadows.None; l.enabled = false; return l; }
        Material grid; Mesh floor;
        /// Swiecace kregi i promienie pod nogami
        void Floor()
        {
            const int N = 48; var v = new System.Collections.Generic.List<Vector3>(); var t = new System.Collections.Generic.List<int>(); Action<Vector3, Vector3, Vector3> strip = (a, b, side) => { int k = v.Count; v.Add(a - side); v.Add(a + side); v.Add(b - side); v.Add(b + side); t.AddRange(new[] { k, k + 1, k + 2, k + 2, k + 1, k + 3, k, k + 2, k + 1, k + 2, k + 3, k + 1 }); };
            Func<int, float, Vector3> P = (i, r) => new Vector3(Mathf.Cos(i * Mathf.PI * 2 / N) * r, 0, Mathf.Sin(i * Mathf.PI * 2 / N) * r); foreach (float r in new[] { .55f, .62f, 1f, 1.6f }) for (int i = 0; i < N; i++) strip(P(i, r), P(i + 1, r), P(i, .006f)); for (int i = 0; i < N; i += 4) strip(P(i, .62f), P(i, 1.6f), P(i + N / 4, .005f));
            floor = new Mesh { name = "Krag garderoby" }; floor.SetVertices(v); floor.SetTriangles(t, 0); var no = new Vector3[v.Count]; for (int i = 0; i < no.Length; i++) no[i] = Vector3.up; floor.normals = no; floor.RecalculateBounds();
            grid = Props.New("Miner", null); grid.SetColor("_BaseColor", Color.black); grid.SetColor("_Emission", new Color(.16f, .62f, .42f)); var g = new GameObject("Krag"); g.transform.SetParent(transform, false); g.transform.localPosition = Vector3.down * .06f; g.AddComponent<MeshFilter>().sharedMesh = floor; var m = g.AddComponent<MeshRenderer>(); m.sharedMaterial = grid; m.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---------- otwieranie i zapis ----------
        public void Open() { open = true; idle = 0; yaw = 20; miner.Apply(MinerLook.Saved); last = Inp.Point; }
        /// Zapisuje wyglad i przebiera gracza
        public void Close(MinerBody body) { if (!open) return; open = false; MinerLook.Saved = miner.Code; if (body) body.miner.Apply(MinerLook.Saved); shot = 0; }
        void Changed(bool big) { next = 0; if (big) miner.Play("Cheer", 1, true); }

        // ---------- mysz i klawisze ----------
        public void Keys()
        {
            var m = Inp.Point; page.mouse = Pixel(m); var win = new Rect(WardrobePage.PX, WardrobePage.PY, WardrobePage.PW, WardrobePage.PH);
            if (Inp.Up) page.Row(-1); if (Inp.Down) page.Row(1); if (Inp.Left) page.Step(-1); if (Inp.Right) page.Step(1); if (Inp.New) page.Shuffle(); if (Inp.Wheel != 0) page.Wheel(Inp.Wheel); if (Inp.Click) page.Click();
            if (Inp.Hold && win.Contains(page.mouse)) { yaw -= (m.x - last.x) * .45f * 900 / Screen.height; idle = 0; } last = m;
        }
        Vector2 Pixel(Vector2 m) { if (at.width < 1) return -Vector2.one; float k = Screen.height / 900f; return new Vector2((m.x / k - at.x) / at.width * WardrobePage.W, ((Screen.height - m.y) / k - at.y) / at.height * WardrobePage.H); }

        // ---------- zdjecia modelu ----------
        void Snap(RenderTexture to, float angle, float h, float dist)
        {
            miner.transform.localRotation = Quaternion.Euler(0, angle, 0); cam.transform.localPosition = new Vector3(0, h + dist * .07f, dist); cam.transform.localRotation = Quaternion.LookRotation(new Vector3(0, -.07f, -1)); foreach (var l in lamps) l.enabled = true; cam.targetTexture = to; cam.Render(); cam.targetTexture = null; foreach (var l in lamps) l.enabled = false;
        }
        void LateUpdate()
        {
            if (open)
            {
                // kamera sama podjezdza do czesci, ktora sie zmienia
                float h = .98f, d = 4.6f; int r = page.row; if (r >= 2 && r <= 7) { h = 1.58f; d = 2.2f; } else if (r == 8 || r == 9 || r == 12 || r == 14 || r == 15) { h = 1.08f; d = 3f; } else if (r == 13) { h = 1.05f; d = 3.2f; } else if (r == 10 || r == 11) { h = .48f; d = 2.7f; } if (miner.BigHead && r >= 2 && r <= 7) { h = 1.68f; d = 3f; }
                float k = 1 - Mathf.Exp(-Time.deltaTime * 6); height = Mathf.Lerp(height, h, k); far = Mathf.Lerp(far, d, k); idle += Time.deltaTime; if (idle > 2.5f) yaw = Mathf.LerpAngle(yaw, (r == 13 ? 150 : 0) + Mathf.Sin(Time.time * .6f) * 28, 1 - Mathf.Exp(-Time.deltaTime * 1.5f)); Snap(big, yaw, height, far); return;
            }
            // po zmianie wygladu nowe miniatury na monitory, jedna na klatke
            if (shot >= Turns) return; Snap(small, shot * 360f / Turns, .98f, 4.6f); var old = RenderTexture.active; RenderTexture.active = small; copy.ReadPixels(new Rect(0, 0, TW, TH), 0, 0); RenderTexture.active = old; turn[shot++] = copy.GetPixels32();
        }

        // ---------- ekran ----------
        public void Draw(float sw, float sh, float show, float t)
        {
            // wlacza sie jak stary kineskop: kreska, a potem caly obraz
            float w = Mathf.Min(sw, sh * 16 / 9), h = w * 9 / 16; at = new Rect((sw - w) / 2, (sh - h) / 2, w, h); float ox = Mathf.Clamp01(show * 2.4f), oy = Mathf.Clamp01((show - .38f) / .62f); oy = oy * oy * (3 - 2 * oy); Fill(new Rect(0, 0, sw, sh), new Color(.010f, .018f, .014f, Mathf.Clamp01(show * 3)));
            var r = new Rect(at.x + w * (1 - ox) / 2, at.y + h * (1 - Mathf.Max(oy, .006f)) / 2, w * ox, h * Mathf.Max(oy, .006f)); if (oy < .02f) { Fill(r, new Color(.85f, 1, .92f)); return; }
            float u = r.width / WardrobePage.W, v = r.height / WardrobePage.H; GUI.DrawTexture(new Rect(r.x + WardrobePage.PX * u, r.y + WardrobePage.PY * v, WardrobePage.PW * u, WardrobePage.PH * v), big, ScaleMode.StretchToFill, false);
            if (t > next) { page.Paint(t, .05f); page.c.Send(); next = t + .05f; } GUI.DrawTexture(r, page.c.tex); GUI.DrawTextureWithTexCoords(r, lines, new Rect(0, 0, 1, 180)); float band = Mathf.Repeat(t * .13f, 1.3f) - .15f; Fill(new Rect(r.x, r.y + r.height * Mathf.Clamp01(band), r.width, r.height * .11f * Mathf.Clamp01((1 - band) * 9)), new Color(1, 1, 1, .02f));
        }
        static void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
    }
}
