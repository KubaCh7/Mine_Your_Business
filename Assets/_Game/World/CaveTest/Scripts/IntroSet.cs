using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CaveTest
{
    /// Mieszkanie Janusza z widokiem na podziemne miasto: modele z Blendera (Resources/CaveTest/intro.bytes, skrypt intro_modele.py), lampy i powietrze.
    /// Istnieje tylko na czas intro i stoi gleboko pod lobby, poza zasiegiem kamery, wiec nic poza nim sie wtedy nie rysuje.
    public class IntroSet : MonoBehaviour
    {
        public const float Depth = -800;
        public readonly Dictionary<string, Transform> part = new Dictionary<string, Transform>(); readonly List<Object> made = new List<Object>(); readonly List<Lamp> mine = new List<Lamp>(); Look look; Lamp bulb, tv, warm, cold, hall; bool lit = true; Material paint; readonly IntroCrowd crowd = new IntroCrowd();
        /// Powietrze za oknem gestnieje w chlodna mgle
        static readonly Color Fog = new Color(.010f, .028f, .031f), Top = new Color(.125f, .142f, .135f), Low = new Color(.098f, .076f, .060f);

        static readonly string[] Bare = { "miasto", "wagonik", "okna_a", "okna_b", "przechodzien_a", "przechodzien_b", "kabina", "klosz", "zarowka" };

        /// Pusty wynik = brak pliku z modelami, wtedy gra rusza bez intro
        public static IntroSet Create(Lobby lobby)
        {
            var file = Resources.Load<TextAsset>("CaveTest/intro"); var raw = file ? file.bytes : null; if (raw == null || raw.Length < 2 || raw[0] != 0x1f || raw[1] != 0x8b) { Debug.LogError("CaveTest: brak pliku intro.bytes (git lfs pull?), gra rusza bez intro"); return null; }
            var o = new GameObject("Mieszkanie Janusza"); o.transform.position = new Vector3(0, Depth, 0); var s = o.AddComponent<IntroSet>(); s.look = lobby.look; s.Load(raw); Resources.UnloadAsset(file); s.Lights(); s.Steam(); return s;
        }
        void Load(byte[] raw)
        {
            // bardzo niska "podloga" wylacza w shaderze odbicia lamp z pokoju pracodawcy
            var mat = Props.New("Boss", null); mat.SetFloat("_FloorY", -10000); made.Add(mat); paint = mat; var mem = new MemoryStream(); using (var z = new GZipStream(new MemoryStream(raw), CompressionMode.Decompress)) z.CopyTo(mem); mem.Position = 0; var r = new BinaryReader(mem); r.ReadBytes(4);
            for (int k = r.ReadUInt16(); k > 0; k--)
            {
                string n = Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16())); var at = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); float yaw = r.ReadSingle(); int nv = r.ReadInt32(), ni = r.ReadInt32(); var v = new Vector3[nv]; var no = new Vector3[nv]; var c = new Color[nv]; var uv = new Vector2[nv]; var t = new int[ni];
                for (int i = 0; i < nv; i++)
                {
                    v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); no[i] = new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()).normalized; float a = r.ReadByte() / 255f, g = r.ReadByte() / 255f, b = r.ReadByte() / 255f, metal = r.ReadByte() / 255f, glow = r.ReadByte() / 255f * 4, smooth = r.ReadByte() / 255f; r.ReadByte(); c[i] = new Color(a * a, g * g, b * b, metal); uv[i] = new Vector2(glow, smooth);
                }
                for (int i = 0; i < ni; i++) t[i] = r.ReadInt32(); var g_ = new GameObject(n); t = crowd.Strip(g_.transform, v, t);
                var me = new Mesh { name = n, indexFormat = nv > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 }; me.vertices = v; me.normals = no; me.colors = c; me.uv = uv; me.triangles = t; me.RecalculateBounds(); me.UploadMeshData(true); made.Add(me);
                g_.transform.SetParent(transform, false); g_.transform.localPosition = at; g_.transform.localRotation = Quaternion.Euler(0, yaw, 0); g_.AddComponent<MeshFilter>().sharedMesh = me; var q = g_.AddComponent<MeshRenderer>(); q.sharedMaterial = mat;
                // klosz i zarowka zaslonilyby wlasna lampe, a miasto jest za daleko na cienie
                if (Array.IndexOf(Bare, n) >= 0) q.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; part[n] = g_.transform;
            }
        }
        Lamp Light_(float x, float y, float z, Color c, float i, float range, float glow = 0)
        {
            var l = new GameObject("Swiatlo").AddComponent<Light>(); l.transform.SetParent(transform, false); l.transform.localPosition = new Vector3(x, y, z); l.type = LightType.Point; l.color = c; l.intensity = i; l.range = range; l.shadows = LightShadows.None; l.shadowBias = .04f; l.shadowNormalBias = .3f; l.enabled = false;
            var a = new Lamp { l = l, i = i, p = l.transform.position, glow = glow, power = false }; mine.Add(a); look.lamps.Add(a); return a;
        }
        void Lights()
        {
            // cien daje tylko lampa nad stolem: Look wybiera do cieni lampy o zasiegu ponad 7 m, blizsze niz 22 m
            bulb = Light_(.55f, 1.80f, .04f, new Color(1, .74f, .44f), 3.1f, 7.5f, .35f); tv = Light_(-1.25f, .85f, -1.45f, new Color(.55f, .75f, 1), .7f, 5); Light_(-.6f, 1.75f, 1.45f, new Color(.45f, .90f, .85f), 1, 5); warm = Light_(.25f, 1.2f, -.75f, new Color(1, .80f, .60f), .85f, 4); cold = Light_(.25f, 1.3f, -.75f, new Color(.45f, .85f, .90f), .32f, 4); cold.on = false; hall = Light_(1.15f, 1.45f, -1.25f, new Color(1, .78f, .52f), .8f, 3.5f);
            Light_(0, 6, 27, new Color(1, .62f, .34f), 90, 26, .5f); Light_(-3, -5, 30, new Color(.40f, .90f, .80f), 75, 26, .5f); Light_(-1.5f, 1.5f, 9, new Color(1, .68f, .40f), 14, 7, .3f); Light_(2.5f, -3, 12, new Color(.40f, .90f, .80f), 14, 7, .3f);
        }
        /// Powietrze mieszkania. Wolane co klatke, bo lobby ma wlasne
        public void Air(Camera cam) { float k = lit ? 1 : .55f; Look.Air(Fog, Top * k, Low * k, .019f, new Color(.2f, .2f, .2f)); Shader.SetGlobalVector("_CaveAmbSide", new Vector4(.012f, .004f, -.006f, 0)); cam.backgroundColor = Look.Back(Fog); }
        /// Prad w mieszkaniu. Bez niego zostaje poswiata miasta
        public void Power(bool on) { if (on == lit) return; lit = on; bulb.on = tv.on = warm.on = hall.on = on; cold.on = !on; part["zarowka"].gameObject.SetActive(on); }
        /// Para znad garnkow na targu, kilkanascie czastek
        void Steam() { foreach (var p in new[] { new Vector3(-2.6f, -7, 24), new Vector3(1.2f, -7, 25) }) { var s = EventRunner.Spray(transform, "Para nad targiem", transform.position + p, new Color(.80f, .78f, .74f, .13f), 2, 5, 1.7f, .8f, -.03f, new Vector3(.6f, .1f, .6f)); s.transform.rotation = Quaternion.Euler(-90, 0, 0); } }
        /// Zamienia ludzi z pudelek na postacie z gry
        public System.Collections.IEnumerator People() { return crowd.Fill(transform, paint); }
        /// Przechodzien chodzi tam i z powrotem po wolnym kawalku kladki, od x0 do x1, i na koncach zawraca. y = wysokosc na srodku, slope = nachylenie, z = miejsce w glebi
        void Walk(string n, float t, float y, float slope, float z, float x0, float x1)
        {
            const float Round = .35f; float L = x1 - x0, d = Mathf.Repeat(t * 1.15f, L * 2), x = x0 + (d < L ? d : 2 * L - d), back = d > L * 1.5f ? d - 2 * L : d; var a = part[n]; a.localPosition = new Vector3(x, y + x * slope, z);
            a.localRotation = Quaternion.Euler(0, 90 + 180 * Mathf.SmoothStep(0, 1, (d - L + Round) / (2 * Round)) + (d < L * .5f || d > L * 1.5f ? 180 * Mathf.SmoothStep(0, 1, (back + Round) / (2 * Round)) + (d < L * .5f ? 180 : 0) : 0), 0);
        }
        void Glow(string n, bool on) { var g = part[n].gameObject; if (g.activeSelf != on) g.SetActive(on); }
        /// Ruch w tle: telewizor migocze, lampa lekko sie kolysze, wagonik sunie nad miastem, ludzie chodza po kladkach, w oknach zapalaja sie swiatla
        public void Live(float t)
        {
            crowd.Live(t);
            tv.i = .55f + .35f * Mathf.PerlinNoise(t * 3.1f, 2) + (Mathf.Repeat(t, 2.7f) < .12f ? .3f : 0); var swing = Quaternion.Euler(Mathf.Sin(t * 1.3f) * 1.6f, 0, Mathf.Cos(t * 1.1f) * 1.2f); part["klosz"].localRotation = part["zarowka"].localRotation = swing; float z = 40 - Mathf.Repeat(t * 1.5f + 8, 34); part["wagonik"].localPosition = new Vector3(-1.6f, 4.6f + (z - 3) / 44 * 1.8f, z);
            Walk("przechodzien_a", t + .4f, -2.52f, -.021f, 10.76f, .6f, 4.9f); Walk("przechodzien_b", t + .4f, 3.48f, .028f, 19.25f, 1.6f, 5.9f); part["kabina"].localPosition = new Vector3(.25f, -.5f - 6.5f * Mathf.Cos(t * .28f), 29.2f); Glow("okna_a", Mathf.Repeat(t, 7) > 2.6f); Glow("okna_b", Mathf.Repeat(t, 9) < 5);
        }
        /// Ustawia kartke, koperte albo szklanke
        public void Set(string n, IntroPlan.Thing g) { var x = part[n]; if (x.gameObject.activeSelf != g.on) x.gameObject.SetActive(g.on); if (!g.on) return; x.localPosition = g.p; x.localRotation = Quaternion.LookRotation(g.ahead, g.up); }
        void OnDestroy() { crowd.Free(); if (look != null) foreach (var a in mine) look.lamps.Remove(a); foreach (var x in made) if (x) Destroy(x); }
    }
}
