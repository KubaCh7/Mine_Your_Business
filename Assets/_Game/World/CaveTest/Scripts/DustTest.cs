using System.Collections;
using System.IO;
using UnityEngine;

namespace CaveTest
{
    /// Pyl na trzech poziomach jakosci: gracz robi pare krokow, test liczy slady i ziarenka, robi zdjecia i mierzy klatke z pylem i bez.
    /// Menu: Szyb 09 > Test dust. Wynik: Logs/CaveTest/dust.txt i zdjecia P_*.jpg.
    public class DustTest : MonoBehaviour
    {
        const int Wide = 1920, High = 1080; Game g; Dust dust; StreamWriter log; RenderTexture rt; Texture2D dot; GfxLevel was; int errors;

        IEnumerator Start()
        {
            g = FindAnyObjectByType<Game>(); dust = FindAnyObjectByType<Dust>(); was = Gfx.Level; Directory.CreateDirectory(AutoTest.Dir); log = new StreamWriter(Path.Combine(AutoTest.Dir, "dust.txt"), false) { AutoFlush = true }; Application.logMessageReceived += Got; W("START " + Application.unityVersion + " | " + SystemInfo.graphicsDeviceName);
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
            foreach (var n in new[] { "Rock", "Dust", "Track" }) { var s = Resources.Load<Shader>("CaveTest/" + n); if (!s) { W("BRAK SHADERA " + n); continue; } foreach (var m in UnityEditor.ShaderUtil.GetShaderMessages(s)) W("SHADER " + n + " " + m.severity + ": " + m.message + " (" + Path.GetFileName(m.file) + ":" + m.line + ")"); }
#endif
            rt = new RenderTexture(Wide, High, 24, RenderTextureFormat.ARGB32); dot = new Texture2D(1, 1, TextureFormat.RGB24, false); Inp.test = true; yield return new WaitForSeconds(2);
            yield return StartCoroutine(Place("lobby"));
            foreach (CaveType t in System.Enum.GetValues(typeof(CaveType)))
            {
                g.Go(t, 200 + (int)t); yield return null; float limit = Time.realtimeSinceStartup + 90; while ((g.busy || !g.world) && Time.realtimeSinceStartup < limit) yield return null;
                if (g.busy || !g.world) { W("BLAD jaskinia sie nie wczytala: " + t); continue; } yield return new WaitForSeconds(1); yield return StartCoroutine(Place(t.ToString()));
            }
            W("KONIEC bledy " + errors);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
        void OnDestroy()
        {
            if (g) { g.player.auto = Vector2.zero; Gfx.Set(was, false); } Inp.test = false; Application.logMessageReceived -= Got; if (log != null) log.Close(); log = null; if (rt) { rt.Release(); Destroy(rt); } if (dot) Destroy(dot);
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = true;
#endif
        }
        void W(string s) { if (log != null) log.WriteLine(s); }
        void Got(string m, string st, LogType t) { if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; if (errors < 30) W("BLAD " + m + "\n" + st); } }

        /// Szuka 7 m skaly bez desek, schodow i przeszkod
        bool Strip(Vector3 from, out Vector3 at, out float yaw)
        {
            for (float r = 0; r < 40; r += 2) for (int i = 0; i < 12; i++) for (yaw = 0; yaw < 360; yaw += 45)
                    {
                        var o = from + Quaternion.Euler(0, i * 30, 0) * Vector3.forward * r; var d = Quaternion.Euler(0, yaw, 0) * Vector3.forward; Vector3 h, last = Vector3.zero; at = Vector3.zero; bool ok = true;
                        for (int k = 0; k < 8 && ok; k++) { ok = dust.Rocky((k == 0 ? o : last + d), out h) && (k == 0 || Mathf.Abs(h.y - last.y) < .4f) && !Physics.CheckCapsule(h + Vector3.up * .95f, h + Vector3.up * 1.5f, .4f, ~(1 << 2), QueryTriggerInteraction.Ignore); if (k == 0) at = h + Vector3.up * .2f; last = h; }
                        if (ok) return true;
                    }
            at = from; yaw = 0; return false;
        }
        IEnumerator Place(string place)
        {
            var p = g.player; Vector3 at = Lobby.Spawn; float yaw = 90;
            // w jaskini: najblizszy stacji prosty odcinek golej skaly, bo na peronie sa deski
            if (g.world && !Strip(g.world.cave.station.pos, out at, out yaw)) { W("BLAD brak skaly do chodzenia: " + place); yield break; }
            foreach (var level in new[] { GfxLevel.High, GfxLevel.Medium, GfxLevel.Low })
            {
                Gfx.Set(level, false); Application.targetFrameRate = -1; p.Teleport(at, yaw); p.locked = false; yield return new WaitForSeconds(.8f); int before = dust.Count;
                p.auto = new Vector2(0, 1); yield return new WaitForSeconds(1.6f); p.auto = Vector2.zero; yield return new WaitForSeconds(.6f); int prints = dust.Count - before;
                // spojrzenie w dol, na wlasne slady
                p.locked = true; p.Face(at - p.transform.position); p.transform.rotation = Quaternion.LookRotation(new Vector3(at.x - p.transform.position.x, 0, at.z - p.transform.position.z) + p.transform.forward * .01f); p.cam.transform.localRotation = Quaternion.Euler(42, 0, 0); yield return new WaitForSeconds(.3f);
                double with = Draw(); Save("P_" + place + "_" + level); dust.On = false; yield return null; yield return null; double without = Draw(); if (level == GfxLevel.High) Save("P_" + place + "_bez_pylu"); dust.On = true;
                W(place + " " + level + ": slady " + prints + ", ziarenka " + dust.Grains + ", rysowanie z pylem " + with.ToString("0.00") + " ms, bez " + without.ToString("0.00") + " ms"); if (prints < 2) W("BLAD brak sladow: " + place + " " + level); p.locked = false; yield return new WaitForSeconds(.3f);
            }
        }
        /// Srednia z 30 klatek w 1920x1080, razem z karta graficzna
        double Draw() { var c = g.player.cam; c.targetTexture = rt; c.Render(); Wait(); var w = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 30; i++) c.Render(); Wait(); c.targetTexture = null; return w.Elapsed.TotalMilliseconds / 30; }
        void Wait() { var old = RenderTexture.active; RenderTexture.active = rt; dot.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = old; }
        void Save(string n)
        {
            var old = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(Wide, High, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, Wide, High), 0, 0); t.Apply(); RenderTexture.active = old; File.WriteAllBytes(Path.Combine(AutoTest.Dir, n + ".jpg"), t.EncodeToJPG(90)); Destroy(t);
        }
    }
}
