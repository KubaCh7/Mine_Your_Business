using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace CaveTest
{
    /// Sprawdza garderobe sam: podchodzi do kazdego komputera, otwiera ekran, przebiera gornika, zapisuje i robi zdjecia do Logs/CaveTest (M_*.jpg).
    public class MinerTest : MonoBehaviour
    {
        public const string Version = "m7"; Game g; StreamWriter log; int errors; string before;

        IEnumerator Start()
        {
            g = FindAnyObjectByType<Game>(); Directory.CreateDirectory(AutoTest.Dir); log = new StreamWriter(Path.Combine(AutoTest.Dir, "miner.txt"), false) { AutoFlush = true }; Application.logMessageReceived += Got; before = MinerLook.Saved; Inp.test = true; File.WriteAllText(Path.Combine(AutoTest.Dir, "miner_done.txt"), Version); W("START " + Version);
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = false; var sh = Resources.Load<Shader>("CaveTest/Miner"); if (!sh) W("BRAK SHADERA"); else foreach (var m in UnityEditor.ShaderUtil.GetShaderMessages(sh)) W("SHADER " + m.severity + ": " + m.message + " " + m.line);
#endif
            yield return new WaitForSeconds(1.5f); yield return StartCoroutine(Run()); yield return StartCoroutine(Moves()); MinerLook.Saved = before; W("KONIEC bledy " + errors);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
        void OnDestroy()
        {
            Inp.test = false; Application.logMessageReceived -= Got; if (log != null) log.Close(); log = null; if (before != null) MinerLook.Saved = before;
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = true;
#endif
        }
        void W(string s) { if (log != null) log.WriteLine(Time.realtimeSinceStartup.ToString("0.0") + " " + s); }
        void Got(string m, string st, LogType t) { if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; if (errors < 30) W("BLAD " + m + "\n" + st); } }
        IEnumerator Shot(string n) { yield return new WaitForEndOfFrame(); var t = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(AutoTest.Dir, "M_" + n + ".jpg"), t.EncodeToJPG(90)); Destroy(t); }

        /// Staje przed komputerem i patrzy na szybe, tak jak zrobilby to gracz
        void Stand(Transform s) { var f = s.forward; f.y = 0; f.Normalize(); var p = s.position - f * 1.25f; p.y = 4.45f; g.player.Teleport(p, Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg); }
        IEnumerator Run()
        {
            Quarters.Everyone = true; yield return new WaitForSeconds(.7f); var sc = g.lobby.screens; var all = sc.Closets; W("KOMPUTERY " + all.Count + " cialo gracza " + (g.lobby.body != null)); if (g.lobby.body == null) yield break; int ok = 0;
            foreach (var s in all) { Stand(s); yield return new WaitForSeconds(.35f); Action act; string h = g.lobby.life.Hint(out act); if (h != null && h.Contains("look") && act != null) ok++; else W("BRAK PODPOWIEDZI przy " + s.position + " [" + h + "] gracz " + g.player.transform.position); }
            W("PODPOWIEDZI " + ok + "/" + all.Count); Stand(all[0]); yield return new WaitForSeconds(.6f); yield return StartCoroutine(Shot("1_monitor")); Action go; g.lobby.life.Hint(out go); if (go == null) yield break; go(); yield return new WaitForSeconds(2.2f); W("OTWARTE " + sc.dress + " pelny ekran " + sc.Full + " gracz zablokowany " + g.player.locked); yield return StartCoroutine(Shot("2_garderoba"));
            var p = sc.closet.page; var m = sc.closet.miner; string was = m.Code; int bad = 0; int[] rows = { 1, 6, 8, 11, 13 };
            for (int i = 0; i < 16; i++) { int n = i < 2 ? 4 : 9; for (int k = 0; k < n; k++) { p.Step(1); yield return null; } if (Array.IndexOf(rows, i) >= 0) { yield return new WaitForSeconds(1.4f); yield return StartCoroutine(Shot("3_czesc" + i.ToString("00"))); } p.Row(1); yield return null; }
            for (int i = 0; i < 4; i++) { p.Shuffle(); yield return new WaitForSeconds(1.3f); yield return StartCoroutine(Shot("4_losowy" + i)); string code = m.Code; m.Apply(code); if (m.Code != code) { bad++; W("ZLY ZAPIS " + code + " / " + m.Code); } }
            string look = m.Code; W("ZMIANA " + (look != was) + " zle zapisy " + bad + " kod " + look); sc.Leave(); yield return new WaitForSeconds(1.6f); W("ZAMKNIETE, gracz wolny " + !g.player.locked + " ekran " + sc.Full + " zapisane " + (MinerLook.Saved == look) + " cialo przebrane " + (g.lobby.body.miner.Code == look) + " kursor " + Cursor.lockState); yield return StartCoroutine(Shot("5_monitor_po"));
            // gracz patrzy na swoje nogi, potem idzie
            g.player.Tilt(68); yield return new WaitForSeconds(.5f); yield return StartCoroutine(Shot("6_w_dol")); g.player.Teleport(Lobby.Spawn, -90); g.player.Tilt(48); g.player.auto = new Vector2(0, 1); yield return new WaitForSeconds(1); yield return StartCoroutine(Shot("7_idzie")); g.player.auto = Vector2.zero; g.player.Tilt(0); yield return new WaitForSeconds(.4f); yield return StartCoroutine(Shot("8_plac"));
        }

        // ---------- ruch, upadek, lustra ----------
        /// Zdjecie z kamery stojacej obok gracza. Gra o niej nie wie, wiec sterowanie i kamera gracza dzialaja normalnie.
        IEnumerator Side(string n, Vector3 from, float up = 1)
        {
            yield return new WaitForEndOfFrame(); var o = new GameObject("Kamera testu"); var c = o.AddComponent<Camera>(); c.enabled = false; c.fieldOfView = 45; c.nearClipPlane = .1f; c.farClipPlane = 200; c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = g.player.cam.backgroundColor; var rt = RenderTexture.GetTemporary(900, 900, 24); c.targetTexture = rt;
            var b = g.lobby.body; var at = b.rag != null ? b.rag.Hips.position : g.player.transform.position + Vector3.up * up; c.transform.position = at + from; c.transform.LookAt(at); b.Whole(true); c.Render(); b.Whole(false); var old = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(900, 900, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 900, 900), 0, 0); RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt); Destroy(o); File.WriteAllBytes(Path.Combine(AutoTest.Dir, "M_" + n + ".jpg"), t.EncodeToJPG(88)); Destroy(t);
        }
        IEnumerator Moves()
        {
            if (g.lobby.body == null) yield break; var p = g.player; var body = g.lobby.body; var miner = body.miner; string worn = miner.Code; var side = new Vector3(-1.6f, .5f, 2.4f);
            // konczyny: chudy, zwykly i gruby, w miejscu i w biegu
            float was = miner.Build; foreach (float k in new[] { 0f, 1f }) { miner.look.SetBuild(k); p.Teleport(Lobby.Spawn, 0); yield return new WaitForSeconds(.8f); yield return StartCoroutine(Side("A_stoi" + k, side)); p.auto = new Vector2(0, 1); yield return new WaitForSeconds(.7f); yield return StartCoroutine(Side("A_idzie" + k, side)); p.auto = Vector2.zero; } miner.look.SetBuild(was);
            // skok
            p.Teleport(Lobby.Spawn, 0); yield return new WaitForSeconds(.6f); float y0 = p.transform.position.y, top = 0; bool flew = false; p.autoJump = true; float t0 = Time.time; int shot = 0; float[] when = { .08f, .36f, .62f, .84f }; while (Time.time - t0 < 1.5f) { top = Mathf.Max(top, p.transform.position.y - y0); flew |= p.Airborne; if (shot < 4 && Time.time - t0 > when[shot]) { yield return StartCoroutine(Side("B_skok" + shot, side)); shot++; } yield return null; }
            W("SKOK wysokosc " + top.ToString("0.00") + " w powietrzu " + flew + " pozy po ladowaniu " + (miner.pose.rise + miner.pose.fall + miner.pose.tuck + miner.pose.land + miner.pose.crouch).ToString("0.000"));
            // upadki: 4 m bez bezwladnego ciala, 7 m (tu gracz rzuca sie i podskakuje) i 12 m z nim, 30 m konczy sie smiercia
            foreach (float h in new[] { 4f, 7f, 12f, 30f })
            {
                p.Teleport(Lobby.Spawn + Vector3.up * h, 0); t0 = Time.time; p.auto = Vector2.zero; bool fell = false, faint = false, hopped = false; float torn = 0, fast = 0, up = -1; shot = 0; Vector3 low = Vector3.zero; while (Time.time - t0 < 11) { if (body.rag != null) { if (!fell) { fell = true; up = Time.time; } torn = Mathf.Max(torn, body.rag.Torn); fast = Mathf.Max(fast, body.rag.Speed); low = body.rag.Hips.position; float a = Time.time - up; if (h == 7 && a > .8f) { p.auto = a < 2.4f ? new Vector2(0, 1) : Vector2.zero; if (a > 1.6f && !hopped) hopped = p.autoJump = true; } if (shot < 5 && a > new[] { .12f, .5f, 1.5f, 2.7f, 3.6f }[shot]) { yield return StartCoroutine(Side("C_upadek" + h + "_" + shot, side * 1.2f)); yield return StartCoroutine(Shot("C_oczy" + h + "_" + shot)); if (body.rag != null) W("STOPY " + h + "_" + shot + " palce nad ziemia " + body.rag.Toes.ToString("0.00") + " m, oko " + (p.cam.transform.position.y - Lobby.Spawn.y).ToString("0.00")); shot++; } } else if (!fell && p.Grounded && Time.time - t0 > .5f && !body.Down) { yield return new WaitForSeconds(.1f); if (!body.Down) { yield return StartCoroutine(Side("C_ladowanie" + h, side)); break; } } else if (fell && !body.Down) { faint = (p.transform.position - Lobby.Spawn).magnitude < .3f && p.health > 99; break; } yield return null; }
                p.auto = Vector2.zero; yield return new WaitForSeconds(.3f); W("UPADEK " + h + " m: cialo " + fell + " czas " + (fell ? Time.time - up : 0).ToString("0.0") + " s, rozjazd stawow " + torn.ToString("0.000") + " predkosc " + fast.ToString("0.0") + " biodra " + low + " potem gracz " + p.transform.position + " zdrowie " + p.health.ToString("0") + " omdlenie " + faint + " wolny " + (!p.locked && !Inp.down && p.cc.enabled) + " bryly zostaly " + miner.GetComponentsInChildren<Collider>(true).Length);
            }
            // potracenie: cialo leci, oczy sie zamykaja, gracz budzi sie w lobby, a pociag zostaje taki, jaki byl
            p.Teleport(Lobby.Spawn + new Vector3(3, 0, 0), 0); yield return new WaitForSeconds(.5f); var stage = g.train.stage; bool hit = body.Struck(new Vector3(-9, 4, 2), "TEST"), twice = body.Struck(Vector3.forward, "TEST"); t0 = Time.time; float dark = 0; shot = 0; while (body.Down && Time.time - t0 < 8) { dark = Mathf.Max(dark, body.lids.shut); if (shot < 3 && Time.time - t0 > new[] { .4f, 1.6f, 2.5f }[shot]) { yield return StartCoroutine(Shot("F_pociag" + shot)); shot++; } yield return null; }
            W("POTRACENIE przyjete " + hit + " drugi raz " + twice + " czas " + (Time.time - t0).ToString("0.0") + " s, powieki " + dark.ToString("0.00") + " w lobby " + ((p.transform.position - Lobby.Spawn).magnitude < .5f) + " zdrowie " + p.health.ToString("0") + " pociag bez zmian " + (g.train.stage == stage)); yield return StartCoroutine(Shot("F_budzi_sie")); yield return new WaitForSeconds(2); W("OCZY OTWARTE " + (body.lids.shut <= 0) + " wolny " + (!p.locked && !Inp.down && p.cc.enabled));
            // nogi: w kazda strone ta krawedz podeszwy, na ktorej stoi but, ma zostac w miejscu i nie wchodzic w ziemie
            p.Teleport(Lobby.Spawn, 0); yield return new WaitForSeconds(.6f); W("DOMYSLNY STROJ " + MinerLook.Default); int way = 0; var walk = miner.pose.walk; foreach (var go in new[] { new Vector2(0, 1), new Vector2(1, 0), new Vector2(0, -1), new Vector2(-1, 1) })
            {
                p.Teleport(Lobby.Spawn, 0); p.auto = go; yield return new WaitForSeconds(.5f); var last = new Vector3[4]; var held = new bool[2]; float slip = 0, time = 0, deep = 0, high = 0, worst = 0; RaycastHit floor; int steps = walk.Steps; var at0 = p.transform.position; t0 = Time.time;
                while (Time.time - t0 < 1)
                {
                    yield return new WaitForEndOfFrame(); worst = Mathf.Max(worst, Time.deltaTime);
                    for (int i = 0; i < 2; i++) { Vector3 tip = walk.Sole(i, true), heel = walk.Sole(i, false); bool on = walk.On > .99f && walk.Planted(i); if (on && held[i]) { var d = tip.y < heel.y ? tip - last[i] : heel - last[i + 2]; d.y = 0; slip += d.magnitude; time += Time.deltaTime; } var low = tip.y < heel.y ? tip : heel; if (on && Physics.Raycast(low + Vector3.up * .4f, Vector3.down, out floor, 1, MinerBody.Solid, QueryTriggerInteraction.Ignore)) { deep = Mathf.Max(deep, floor.point.y - low.y); high = Mathf.Max(high, low.y - floor.point.y); } held[i] = on; last[i] = tip; last[i + 2] = heel; }
                }
                float gone = (p.transform.position - at0).magnitude; W("NOGI " + go + " droga " + gone.ToString("0.0") + " m, kroki " + (walk.Steps - steps) + ", poslizg podeszwy " + (slip / Mathf.Max(.01f, time)).ToString("0.00") + " m/s, pod ziemia " + (deep * 100).ToString("0.0") + " cm, nad ziemia " + (high * 100).ToString("0.0") + " cm, cialo wzgledem gracza " + (miner.transform.localPosition.y * 100).ToString("0.0") + " cm, najdluzsza klatka " + (worst * 1000).ToString("0") + " ms"); yield return StartCoroutine(Side("G_nogi" + way++, side)); p.auto = Vector2.zero; t0 = Time.time; yield return new WaitForSeconds(.35f); while (Time.time - t0 < 2 && !(walk.Planted(0) && walk.Planted(1))) yield return null; W("STOI po " + (Time.time - t0).ToString("0.00") + " s, obie stopy na ziemi " + (walk.Planted(0) && walk.Planted(1)));
            }
            yield return new WaitForSeconds(.6f); yield return StartCoroutine(Side("G_stoi", side));
            // skret dodany po animacji ma zniknac w nastepnej klatce, inaczej glowa kreci sie w kolko
            foreach (var bone in new[] { miner.pose.hips, miner.pose.spine, miner.pose.chest, miner.pose.neck, miner.pose.head }) { var q0 = bone.localRotation; float most = 0; for (int i = 0; i < 40; i++) { yield return new WaitForEndOfFrame(); most = Mathf.Max(most, Quaternion.Angle(q0, bone.localRotation)); bone.localRotation = Quaternion.AngleAxis(7, Vector3.up) * bone.localRotation; } W("SKRET " + bone.name + " najwiecej " + most.ToString("0") + " stopni " + (most < 20 ? "OK" : "SUMUJE SIE")); }
            // dlonie: ile bujaja sie na boki. W samej animacji okolo 4,5 cm w chodzie
            foreach (float k in new[] { 0f, 1f }) { miner.look.SetBuild(k); p.Teleport(Lobby.Spawn, 0); p.auto = new Vector2(0, 1); yield return new WaitForSeconds(.9f); float lo = 9, hi = -9, jump = 0, last = 9, worst = 0; t0 = Time.time; while (Time.time - t0 < 1.2f) { yield return new WaitForEndOfFrame(); float x = miner.transform.InverseTransformPoint(miner.pose.ha[0].position).x; lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x); if (last < 9) jump = Mathf.Max(jump, Mathf.Abs(x - last) / Mathf.Max(.001f, Time.deltaTime)); last = x; worst = Mathf.Max(worst, Time.deltaTime); } p.auto = Vector2.zero; W("DLON budowa " + k + " na boki " + ((hi - lo) * 100).ToString("0.0") + " cm, najszybciej " + (jump * 100).ToString("0") + " cm/s, najdluzsza klatka " + (worst * 1000).ToString("0") + " ms"); } miner.look.SetBuild(was);
            p.Teleport(Lobby.Spawn, 0);
            p.auto = new Vector2(0, 1); yield return new WaitForSeconds(.8f); yield return StartCoroutine(Side("D_po_upadku_idzie", side)); p.auto = Vector2.zero;
            // lustra: przed kazdym stajemy i sprawdzamy, czy liczy odbicie
            Quarters.Everyone = true; yield return new WaitForSeconds(.7f); var ms = g.lobby.mirrors; int ok = 0; for (int i = 0; i < ms.all.Count; i++) { var m = ms.all[i]; var q = m.position + m.forward * 1.7f; q.y = 4.45f; var f = -m.forward; p.Teleport(q, Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg); yield return new WaitForSeconds(.4f); int n = ms.drawn; yield return null; yield return null; bool on = ms.drawn > n, near = (p.transform.position - q).magnitude < .5f; if (on && near) ok++; else W("LUSTRO " + i + " liczy " + on + " gracz " + p.transform.position + " mial stac " + q); if (i == 0 || i == 5 || i == 13) yield return StartCoroutine(Shot("E_lustro" + i)); }
            W("LUSTRA " + ok + "/" + ms.all.Count); var m0 = ms.all[0]; var s0 = m0.position + m0.forward * 2.6f + m0.right * .7f; s0.y = 4.45f; var f0 = m0.position - s0; p.Teleport(s0, Mathf.Atan2(f0.x, f0.z) * Mathf.Rad2Deg); yield return new WaitForSeconds(.5f); yield return StartCoroutine(Shot("E_lustro_bok")); p.autoJump = true; yield return new WaitForSeconds(.35f); yield return StartCoroutine(Shot("E_lustro_skok")); miner.Apply(worn);
            float slow = 0; int frames = 0; t0 = Time.realtimeSinceStartup; while (frames < 60) { slow = Mathf.Max(slow, Time.unscaledDeltaTime); frames++; yield return null; } W("PRZED LUSTREM srednio " + ((Time.realtimeSinceStartup - t0) / 60 * 1000).ToString("0.0") + " ms, najwolniej " + (slow * 1000).ToString("0.0"));
        }
    }
}
