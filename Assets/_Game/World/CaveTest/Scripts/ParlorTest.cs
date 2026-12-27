using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace CaveTest
{
    /// Sprawdza bilard i pianino sam: siada, uderza, gra game i wychodzi. Zdjecia i log w Logs/CaveTest (B_*.jpg, parlor.txt). Menu: Szyb 09 > Test pool and piano.
    public class ParlorTest : MonoBehaviour
    {
        Game g; StreamWriter log; int errors; RenderTexture rt;
        IEnumerator Start()
        {
            g = FindAnyObjectByType<Game>(); Directory.CreateDirectory(AutoTest.Dir); log = new StreamWriter(Path.Combine(AutoTest.Dir, "parlor.txt"), false) { AutoFlush = true }; Application.logMessageReceived += Got; W("START b1 " + Application.unityVersion); Inp.test = true; yield return new WaitForSeconds(1.5f); yield return StartCoroutine(Run()); W("KONIEC bledy " + errors); Inp.test = false;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
        void OnDestroy() { Inp.test = false; Application.logMessageReceived -= Got; if (log != null) log.Close(); log = null; if (rt) { rt.Release(); Destroy(rt); } }
        void W(string s) { if (log != null) log.WriteLine(Time.realtimeSinceStartup.ToString("0.0") + " " + s); }
        void Got(string m, string st, LogType t) { if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; W("BLAD " + m + "\n" + st); } }
        IEnumerator Shot(string n) { yield return new WaitForEndOfFrame(); var c = g.player.cam; if (!rt) rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); c.targetTexture = rt; c.Render(); c.Render(); var old = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(1280, 720, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); t.Apply(); RenderTexture.active = old; c.targetTexture = null; File.WriteAllBytes(Path.Combine(AutoTest.Dir, n + ".jpg"), t.EncodeToJPG(90)); Destroy(t); }
        /// Staje w miejscu p i patrzy na punkt to; zwraca podpowiedz z ekranu
        IEnumerator Look(Vector3 p, Vector3 to, string want)
        {
            g.player.Teleport(p, 0); g.player.Face(to - p); var eye = p + Vector3.up * 1.62f; var d = to - eye; g.player.Tilt(Mathf.Atan2(-d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg); yield return new WaitForSeconds(.5f); Action act; string h = g.lobby.parlor.Hint(out act); W("PODPOWIEDZ " + (h ?? "brak") + (h == want ? " OK" : " ZLE, mialo byc " + want)); if (h != want) { var c = g.player.cam.transform; W("   gracz " + g.player.transform.position + " oko " + c.position + " patrzy " + c.forward + " zablokowany " + g.player.locked + " zajety " + g.lobby.parlor.Busy + " widzi " + g.lobby.parlor.Seen()); foreach (var x in Physics.RaycastAll(c.position, c.forward, 4)) W("   promien " + x.distance.ToString("0.00") + " " + x.collider.name + " warstwa " + x.collider.gameObject.layer + " " + x.collider.GetType().Name); } if (act != null) act(); yield return new WaitForSeconds(1.2f);
        }
        IEnumerator Run()
        {
            var b = g.lobby.parlor; W("GRY " + (b != null) + " pianino " + (b && b.piano)); if (!b) yield break; var t = Parlor.Table; int old = 0; foreach (Transform c in g.lobby.transform) if (c.name == "L_N9.P_pool") old++; W("STARY STOL " + (old == 0 ? "zniknal" : "ZOSTAL"));
            var hits = Physics.OverlapBox(t + Vector3.up * .8f, new Vector3(1.65f + 1.2f, .5f, .935f + 1.2f), Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore); foreach (var h in hits) if (h.transform != b.pool.transform && !h.GetComponent<CharacterController>()) W("BLISKO STOLU " + h.name);
            yield return StartCoroutine(Look(t + new Vector3(-2.3f, .1f, 1.3f), t + new Vector3(-1.3f, .9f, .6f), "[E] Play pool")); W("PRZY STOLE " + (b.Seat == (IParlorSeat)b.pool)); yield return StartCoroutine(Shot("B_1_celowanie"));
            W("ROZBICIE " + b.pool.Fire(.95f)); yield return new WaitForSeconds(.6f); yield return StartCoroutine(Shot("B_2_rozbicie")); float w = 0; while (b.pool.game.phase == Pool.Phase.Rolling && w < 20) { w += Time.deltaTime; yield return null; } W("PO " + w.ToString("0.0") + " s " + b.pool.game.phase + " " + b.pool.game.news); yield return new WaitForSeconds(1); yield return StartCoroutine(Shot("B_3_po_rozbiciu"));
            b.Leave(); yield return new WaitForSeconds(1); W("ODSZEDL " + !b.Busy + " wolny " + !g.player.locked); yield return StartCoroutine(Look(new Vector3(29.9f, .1f, 2.95f), new Vector3(31.2f, .9f, 3.4f), "[E] Play the piano")); W("PRZY PIANINIE " + (b.Seat == (IParlorSeat)b.piano)); if (!b.piano) yield break;
            foreach (int k in new[] { 0, 4, 7, 12, 16, 19, 24 }) { b.piano.Press(k); yield return new WaitForSeconds(.15f); } yield return StartCoroutine(Shot("B_4_pianino")); for (int i = 0; i < Piano.Keys; i++) b.piano.Release(i); b.Leave(); yield return new WaitForSeconds(1); W("ODSZEDL " + !b.Busy + " wolny " + !g.player.locked); g.Hub();
        }
    }
}
