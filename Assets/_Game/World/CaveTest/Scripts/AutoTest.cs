using System.Collections; using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CaveTest
{
    /// Automatyczny przejazd po trzech jaskiniach: zdjecia, wydarzenia, maszyny, dynamit i mapa. Wyniki w Logs/CaveTest.
    /// Dziala tez przy schowanym oknie Unity, bo sam rysuje obraz do pliku.
    public class AutoTest : MonoBehaviour
    {
        public const string Version = "v9";
        public static string Dir { get { return Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/CaveTest"); } }
        Game g; int errors; StreamWriter log; RenderTexture rt;

        void Start()
        {
            g = FindAnyObjectByType<Game>(); Directory.CreateDirectory(Dir); log = new StreamWriter(Path.Combine(Dir, "run.txt"), false) { AutoFlush = true }; Application.logMessageReceived += Got; W("START " + Version + " " + Application.unityVersion + " " + SystemInfo.graphicsDeviceName);
#if UNITY_EDITOR
            // zapis od razu na starcie: test rusza sam tylko raz, nawet jezeli ktos przerwie Play
            File.WriteAllText(Path.Combine(Dir, "done.txt"), Version);
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
            foreach (var n in new[] { "Rock", "Prop", "Water", "Smoke", "Shaft", "Fall", "Glass", "Screen" }) { var s = Resources.Load<Shader>("CaveTest/" + n); if (!s) { W("BRAK SHADERA " + n); continue; } foreach (var m in UnityEditor.ShaderUtil.GetShaderMessages(s)) W("SHADER " + n + " " + m.severity + ": " + m.message + " (" + Path.GetFileName(m.file) + ":" + m.line + ")"); }
#endif
            StartCoroutine(Run());
        }
        void OnDestroy()
        {
            Application.logMessageReceived -= Got; if (log != null) log.Close(); log = null;
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = true;
#endif
        }
        void W(string s) { if (log != null) log.WriteLine(Time.realtimeSinceStartup.ToString("0.0") + " " + s); }
        void Got(string m, string st, LogType t) { if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; if (errors < 40) W("BLAD " + m + "\n" + st); } else if (m.StartsWith("CaveTest")) W(m); }

        IEnumerator Shot(string n, float wait = .5f)
        {
            yield return new WaitForSeconds(wait); var c = g.player.cam; if (!rt) rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); c.targetTexture = rt; c.Render(); c.Render(); Save(rt, n); c.targetTexture = null;
        }
        void Save(RenderTexture r, string n) { var old = RenderTexture.active; RenderTexture.active = r; var t = new Texture2D(r.width, r.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, r.width, r.height), 0, 0); t.Apply(); RenderTexture.active = old; File.WriteAllBytes(Path.Combine(Dir, n + ".jpg"), t.EncodeToJPG(88)); Destroy(t); }
        /// Caly ekran razem z napisami; wychodzi tylko, gdy okno gry jest widoczne
        IEnumerator Screenshot(string n) { yield return new WaitForEndOfFrame(); var t = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(Dir, n + ".jpg"), t.EncodeToJPG(90)); Destroy(t); }
        void Eye(Vector3 p, Vector3 to) { g.player.locked = true; g.player.cc.enabled = false; g.player.transform.position = p - Vector3.up * 1.62f; g.player.transform.rotation = Quaternion.identity; g.player.cam.transform.localPosition = Vector3.up * 1.62f; g.player.cam.transform.rotation = Quaternion.LookRotation(to - p); }
        /// Ustawia oko nad ziemia, patrzac na punkt z podanego kierunku
        bool From(Cave c, Vector3 at, Vector3 dir, float dist, float up) { Vector3 h; for (float f = dist; f > 1.5f; f -= .5f) if (c.Ground(at + dir * f + Vector3.up * 1.7f, out h) && c.Sample(h + Vector3.up * 1.65f) > .4f) { Eye(h + Vector3.up * 1.65f, at + Vector3.up * up); return true; } return false; }
        /// Widok na cala przepasc z najwyzszej polki przy scianie
        void Overview(Cave c, Zone z)
        {
            Room r0 = z.rooms[0]; float bs = -1e9f; foreach (var r in z.rooms) { float s = z.Q(r.pos.x, r.pos.z) * 20 + r.pos.y - z.pos.y; if (s > bs && r != c.landmark) { bs = s; r0 = r; } } var d = Cave.Way2(r0.pos, z.pos); var e = c.Edge(r0, d) - d * 1.4f; Vector3 h; if (c.Ground(e + Vector3.up * 2, out h)) e = h; Eye(e + Vector3.up * 1.8f, z.pos + Vector3.down * 5);
        }
        void Fall(Cave c, Vector3 p)
        {
            float best = -1; var e = p + Vector3.up * 5; Vector3 h; for (int j = 0; j < 40; j++) for (float d = 12; d < 26; d += 3) for (float up = 3; up < 22; up += 5) { var q = p + new Vector3(Mathf.Cos(j * .157f) * d, up, Mathf.Sin(j * .157f) * d); var v = p + Vector3.up * 7 - q; if (c.Sample(q) < 1.5f || c.March(q, v.normalized, v.magnitude - 2, out h) || d + up * .3f < best) continue; best = d + up * .3f; e = q; } Eye(e, p + Vector3.up * 7);
        }
        /// Ile trwa narysowanie jednej klatki (razem z karta graficzna)
        void Speed(string n)
        {
            var c = g.player.cam; if (!rt) rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); c.targetTexture = rt; var t = new Texture2D(1, 1, TextureFormat.RGB24, false); var w = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 30; i++) c.Render(); RenderTexture.active = rt; t.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = null; W("SZYBKOSC " + n + " " + (w.Elapsed.TotalMilliseconds / 30).ToString("0.0") + " ms na klatke 1280x720"); c.targetTexture = null; Destroy(t);
        }

        // ---------- przejazd pociagiem prawdziwym krokiem gracza (kolizje, schodki, drzwi) ----------
        bool there;
        IEnumerator Walk(Vector3 to, string what, float limit = 7)
        {
            var p = g.player; float t = 0; there = false; while (t < limit) { var d = to - p.transform.position; d.y = 0; if (d.magnitude < .25f) { there = true; break; } if (p.cc.enabled) p.cc.Move(d.normalized * Mathf.Min(4.2f * Time.deltaTime, d.magnitude)); p.Face(d); t += Time.deltaTime; yield return null; }
            W("IDE " + what + ": " + (there ? "doszedl" : "NIE DOSZEDL, brakuje " + (to - p.transform.position).magnitude.ToString("0.0") + " m") + " w " + t.ToString("0.0") + " s, wysokosc " + p.transform.position.y.ToString("0.00"));
        }
        IEnumerator Until(Train.Stage st, float limit) { float t = 0; while (g.train.stage != st && t < limit) { t += Time.deltaTime; yield return null; } if (g.train.stage != st) W("NIE DOCZEKAL SIE " + st + ", jest " + g.train.stage); }
        Vector3 At(float x, float y, float z) { return g.train.transform.TransformPoint(new Vector3(x, y, z)); }
        /// Rzecz polozona w wagonie ma przejechac do jaskini i z powrotem
        Loose Cargo(Vector3 at) { var l = g.lobby.life.loose.Find(x => x && x.light && !x.glass); if (l) { l.transform.position = at; l.rb.WakeUp(); } W("LADUNEK " + (l ? l.name : "brak rzeczy")); return l; }
        void Cargo(Loose l, string when) { if (l) W("LADUNEK " + when + ": w wagonie " + g.train.Holds(l.rb.worldCenterOfMass) + ", widoczny " + l.gameObject.activeInHierarchy + ", fizyka " + !l.rb.isKinematic); }
        IEnumerator Ride()
        {
            var p = g.player; var tr = g.train; p.locked = false; W("LOBBY start na ziemi " + p.Grounded + " y " + p.transform.position.y.ToString("0.00") + " obiekty " + Props.scene.Count + " lampy " + g.lobby.look.lamps.Count); yield return StartCoroutine(Walk(new Vector3(-34.2f, 0, 3.1f), "do terminala")); p.Face(Lobby.Desk - p.transform.position); yield return StartCoroutine(Shot("0_ride_a_terminal", .1f)); W("PODPOWIEDZ komputer " + (p.transform.position - Lobby.Desk).magnitude.ToString("0.0") + " m"); g.menu = true;
            for (int i = 0; i < 3; i++) { g.lobby.screens.pick = i; yield return new WaitForSeconds(i == 0 ? 2.6f : 1.6f); yield return StartCoroutine(Screenshot("0_menu_" + (i + 1))); } W("MENU otwarte " + g.menu + " gracz zablokowany " + p.locked);
            g.menu = false; yield return new WaitForSeconds(1.4f); W("MENU zamkniete, gracz wolny " + !p.locked + " kamera " + p.cam.transform.localPosition); float t0 = Time.time; tr.Order(CaveType.RustyVein); W("ZAMOWIONY " + tr.Status); { var q0 = p.cam.transform.rotation; p.cam.transform.rotation = Quaternion.LookRotation(Lobby.Desk + Vector3.up * 1.6f - p.cam.transform.position); yield return StartCoroutine(Shot("0_ride_a2_odliczanie", .3f)); p.cam.transform.rotation = q0; } yield return StartCoroutine(Walk(new Vector3(-37.3f, 0, 1.2f), "na peron")); yield return StartCoroutine(Walk(new Vector3(-37.2f, 0, 8.15f), "pod drzwi")); p.Face(new Vector3(-.35f, 0, -1)); yield return StartCoroutine(Until(Train.Stage.Coming, 20)); while (tr.stage == Train.Stage.Coming && tr.s < -9) yield return null; yield return StartCoroutine(Shot("0_ride_b_nadjezdza", 0)); yield return StartCoroutine(Until(Train.Stage.Open, 20)); W("PRZYJECHAL po " + (Time.time - t0).ToString("0.0") + " s");
            p.Face(new Vector3(-1, 0, 0)); yield return StartCoroutine(Shot("0_ride_c_drzwi", 1.6f)); yield return StartCoroutine(Walk(At(-6, 1.1f, 0), "do wagonu", 3)); float t1 = Time.time; var box = Cargo(At(-4.2f, 1.6f, .8f)); W("W WAGONIE " + tr.Aboard + " lokalnie " + tr.transform.InverseTransformPoint(p.transform.position)); yield return StartCoroutine(Walk(At(-10.5f, 1.1f, 0), "do wagonu towarowego", 2)); p.Face(tr.transform.right); yield return StartCoroutine(Until(Train.Stage.Closing, 9)); W("DRZWI zamykaja sie po " + (Time.time - t1).ToString("0.0") + " s od wejscia"); yield return StartCoroutine(Until(Train.Stage.Leaving, 6)); yield return new WaitForSeconds(4.5f);
            yield return StartCoroutine(Shot("0_ride_d_jazda", 0)); W("JAZDA v " + tr.v.ToString("0.0") + " lokalnie " + tr.transform.InverseTransformPoint(p.transform.position) + " w srodku " + tr.Aboard); float t = 0; while (!g.busy && t < 14) { t += Time.deltaTime; yield return null; } float t2 = Time.realtimeSinceStartup; yield return new WaitForSecondsRealtime(1.2f); if (g.busy) yield return StartCoroutine(Screenshot("0_ride_e_wczytywanie")); while (g.busy) yield return null; W("WCZYTANE w " + (Time.realtimeSinceStartup - t2).ToString("0.0") + " s, swiat " + (g.world != null) + " w srodku " + tr.Aboard); if (!g.world) yield break;
            yield return new WaitForSeconds(2.5f); yield return StartCoroutine(Shot("0_ride_f_wjazd", 0)); yield return StartCoroutine(Until(Train.Stage.Open, 14)); yield return new WaitForSeconds(1.8f); W("NA STACJI lokalnie " + tr.transform.InverseTransformPoint(p.transform.position) + " w srodku " + tr.Aboard);
            var c = g.world.cave; int sd = Vector3.Dot(tr.transform.forward, c.railD) > 0 ? 1 : -1; yield return StartCoroutine(Walk(At(-6, 1.1f, 0), "do drzwi", 5)); Cargo(box, "w jaskini"); yield return StartCoroutine(Walk(At(-6, 1.1f, sd * 3.4f), "na peron w jaskini", 5)); p.Face(-c.railD - c.railF * .6f); yield return StartCoroutine(Shot("0_ride_g_stacja", .2f)); yield return StartCoroutine(Walk(At(-6, 0, sd * 7), "schodkami w dol", 5)); W("ZIEMIA " + p.Grounded + " nad stacja " + (p.transform.position.y - c.station.pos.y).ToString("0.00")); p.Face(-c.railD - c.railF * .3f); yield return StartCoroutine(Shot("0_ride_h_peron", .2f));
            yield return StartCoroutine(Walk(At(-6, 1.1f, sd * 3.4f), "z powrotem na peron", 5)); yield return StartCoroutine(Walk(At(-6, 1.1f, 0), "do pociagu", 5)); yield return StartCoroutine(Walk(At(.5f, 1.1f, -1.1f), "do dzwigni", 6)); System.Action act; string h = tr.Hint(p.transform.position, out act); W("DZWIGNIA " + h); p.Face(tr.LeverAt - p.transform.position); yield return StartCoroutine(Shot("0_ride_i_dzwignia", .1f)); if (act == null) yield break; act(); yield return StartCoroutine(Until(Train.Stage.Leaving, 9)); t = 0; while (!g.busy && t < 16) { t += Time.deltaTime; yield return null; } while (g.busy) yield return null; yield return StartCoroutine(Until(Train.Stage.Open, 14)); yield return new WaitForSeconds(1.8f); W("POWROT swiat " + (g.world == null ? "lobby" : "JASKINIA") + " w srodku " + tr.Aboard); yield return StartCoroutine(Walk(At(-1.6f, 1.1f, 0), "do drzwi", 5)); Cargo(box, "po powrocie"); yield return StartCoroutine(Walk(At(-1.6f, 0, -3.4f), "na peron w lobby", 5)); W("NA PERONIE y " + p.transform.position.y.ToString("0.00") + " rodzic " + (p.transform.parent ? "pociag" : "brak"));
            // towarowy: gracz na torach ma zostac potracony i wrocic do lobby
            g.Hub(); p.Teleport(Lobby.Track + Vector3.up * .3f, 0); t = 0; while (!g.freight.Running && t < 3) { t += Time.deltaTime; yield return null; } W("TOWAROWY ruszyl " + g.freight.Running + " po " + t.ToString("0.0") + " s"); t = 0; while (g.freight.hits == 0 && t < 4) { t += Time.deltaTime; yield return null; } W("TOWAROWY " + (g.freight.hits > 0 ? "POTRACIL" : "NIE POTRACIL") + " po " + t.ToString("0.0") + " s"); yield return StartCoroutine(Shot("0_ride_j_towarowy", .3f)); yield return new WaitForSeconds(6); W("PO POTRACENIU " + (p.transform.position - Lobby.Spawn).magnitude.ToString("0.0") + " m od startu, zablokowany " + p.locked + ", towarowy jedzie " + g.freight.Running);
        }

        /// Najdluzszy widok przez komore, z wysokosci oczu
        void Inside(Cave c, Room r)
        {
            float best = -1; Vector3 e = r.pos + Vector3.up * 1.7f, at = e, h, q; for (int i = 0; i < 26; i++) { float an = i * .2417f; var p = r.At(an, .78f); if (!c.Ground(p + Vector3.up * 3, out q) || Mathf.Abs(q.y - r.pos.y) > 3.5f || q.y < c.waterline) continue; q += Vector3.up * 1.68f; if (c.Sample(q) < .8f) continue; var d = r.pos + Vector3.up * 1.8f - q; float L = c.March(q, d.normalized, 90, out h) ? (h - q).magnitude : 90; if (L > best) { best = L; e = q; at = q + d.normalized * 10 + Vector3.up * Mathf.Min(1.6f, r.h * .06f); } } Eye(e, at);
        }
        /// Tor przeszkod: gracz naprawde lapie line, rozpedza sie i puszcza, wchodzi po drabinie, zrywa deski
        IEnumerator Course(World w, string n)
        {
            var c = w.cave; var p = g.player; Vector3 a; int i = 0; foreach (var s in w.swings)
            {
                var d = Cave.Way2(s.a, s.b); Eye(s.a - d * 2.6f + Vector3.up * 1.7f, s.b + Vector3.up * 1.6f); if (i < 2) yield return StartCoroutine(Shot(n + "s_lina" + i)); Free(s.a + Vector3.up * .1f, d); yield return new WaitForSeconds(.3f); s.Grab(p); float t = 0, far = 0; while (t < 9) { t += Time.deltaTime; p.auto = new Vector2(0, 1); var o = p.transform.position - s.a; far = Mathf.Max(far, o.x * d.x + o.z * d.z); if (p.Hanging && i == 0 && t > 1 && t < 1 + Time.deltaTime * 1.5f) { } float L = Cave.Way2(s.a, s.b).magnitude * Vector3.Distance(s.a, s.b); if (p.Hanging && o.x * d.x + o.z * d.z > L - .2f) p.autoJump = true; if (!p.swing && t > 1.5f && p.Grounded) break; yield return null; } p.auto = Vector2.zero; yield return new WaitForSeconds(.4f); W("LINA " + i + " " + (Vector3.Distance(p.transform.position, s.b) < 4.5f ? "PRZESKOCZYL" : "NIE UDALO SIE") + " szerokosc " + Vector3.Distance(s.a, s.b).ToString("0.0") + " najdalej " + far.ToString("0.0") + " y " + (p.transform.position.y - s.b.y).ToString("0.0") + " czas " + t.ToString("0.0")); i++; g.player.health = 100;
            }
            i = 0; foreach (var l in w.ladders) { var d = Cave.Way2(l[0], l[1]); if (i < 2) { Eye(l[0] - d * 3.4f + Vector3.up * 1.6f, l[0] + Vector3.up * 2.4f); yield return StartCoroutine(Shot(n + "s_drabina" + i)); } Free(l[0] + Vector3.up * .1f, d); yield return new WaitForSeconds(.3f); System.Action act; string h = w.Hint(p.transform.position, out act); if (act != null) act(); p.auto = new Vector2(0, 1); float t = 0; while (t < 8 && (p.Climbing || t < .3f)) { t += Time.deltaTime; yield return null; } p.auto = Vector2.zero; yield return new WaitForSeconds(.4f); W("DRABINA " + i + " [" + h + "] " + (Mathf.Abs(p.transform.position.y - l[1].y) < .7f ? "WSZEDL" : "NIE WSZEDL") + " wysokosc " + (l[1].y - l[0].y).ToString("0.0") + " y " + (p.transform.position.y - l[0].y).ToString("0.0")); i++; }
            i = 0; foreach (var t in c.tunnels) if (t.bar != Bar.None && t.way == Way.Gorge && t.bar != Bar.Gap && t.bar != Bar.Climb) { var d = Cave.Way2(t.pts[Mathf.Max(0, t.from - 1)], t.mid); int k = t.bar == Bar.Sump ? t.from + 2 : -1; if (Cave.Pit(t.bar)) Eye(t.p0 - d * 2.2f + Vector3.up * 1.7f, t.p1 + Vector3.up * .3f); else if (!From(c, k >= 0 ? t.pts[k + 2] : t.mid, -d, t.bar == Bar.Spring ? 6 : 4.4f, 1.3f)) continue; yield return StartCoroutine(Shot(n + "s_" + t.bar.ToString().ToLower() + i, t.bar == Bar.Steam ? 3 : .4f)); i++; }
            foreach (var m in w.rams) { var d = m.dir; Free(m.cart.transform.position - (m.path[2] - m.path[0]).normalized * 1.7f + Vector3.up * .2f, m.path[2] - m.path[0]); float t = 0, push = 0, top = 0; bool shot = false; while (t < 14 && !m.open) { t += Time.deltaTime; var to = m.cart.transform.position - p.transform.position; to.y = 0; p.Face(to); p.auto = to.magnitude > 1.7f ? new Vector2(0, 1) : Vector2.zero; top = Mathf.Max(top, m.v); if (t > push && to.magnitude < 2.6f && m.Behind) { push = t + .25f; m.Push(); } yield return null; } p.auto = Vector2.zero; for (int k = 0; k < 2 && !shot; k++) { p.locked = true; Eye(m.wall - d * 4.5f + Vector3.up * 1.7f, m.wall + Vector3.up); yield return StartCoroutine(Shot(n + "s_rozbite" + k, k == 0 ? .05f : .5f)); } W("WOZEK " + (m.open ? "ROZBIL" : "NIE ROZBIL") + " czas " + t.ToString("0.0") + " predkosc " + top.ToString("0.0")); }
            for (int e = 0; e < w.caps.Count; e++) { } foreach (var t in c.tunnels) if (t.bar == Bar.Caps) { var d = Cave.Way2(t.p0, t.p1); float L = Vector3.Distance(t.p0, t.p1), tm = 0; Free(t.p0 - d * 1.5f + Vector3.up * .2f, d); yield return new WaitForSeconds(.3f); var goal = new List<Vector3>(); foreach (var s in w.caps) if (Vector3.Distance(s.transform.position, t.mid) < 12) goal.Add(s.transform.position); goal.Add(t.p1 + d * 1.2f); int at = 0; float edge = Vector3.Dot(t.p0, d) + .1f; while (tm < 12 && at < goal.Count) { tm += Time.deltaTime; var to = goal[at] - p.transform.position; to.y = 0; p.Face(to); p.auto = to.magnitude > .25f ? new Vector2(0, 1) : Vector2.zero; if (p.Grounded && Vector3.Dot(p.transform.position, d) > edge && to.magnitude > 1.7f) p.autoJump = true; if (p.Grounded && to.magnitude < .6f) { edge = Vector3.Dot(goal[at], d) + .9f; at++; } if (p.transform.position.y < t.mid.y - 8) break; yield return null; } p.auto = Vector2.zero; W("KAPELUSZE " + (at >= goal.Count ? "PRZESKOCZYL" : "SPADL na " + at) + " czas " + tm.ToString("0.0") + " szerokosc " + L.ToString("0.0")); g.player.health = 100; }
            foreach (var s in w.springs) { var d = Cave.Way2(s[0], s[1]); Free(s[0] + Vector3.up * 2.2f, d); float t = 0, high = -99; while (t < 5) { t += Time.deltaTime; high = Mathf.Max(high, p.transform.position.y); p.auto = p.transform.position.y > s[1].y + .1f ? new Vector2(0, 1) : Vector2.zero; if (t > 1 && p.Grounded && p.transform.position.y > s[1].y - .6f) break; yield return null; } p.auto = Vector2.zero; W("WYSKOK " + (p.transform.position.y > s[1].y - .6f ? "WSKOCZYL" : "NIE WSKOCZYL") + " polka " + (s[1].y - s[0].y).ToString("0.0") + " najwyzej " + (high - s[0].y).ToString("0.0")); }
            foreach (var m in w.maws) { foreach (var u in m.bulbs) { p.Teleport(u.p + Vector3.up * .3f, 0); yield return null; u.act(); } var v = w.uses.Find(u => u.icon == "hazard" && u.text != null && (u.p - m.block.transform.position).magnitude < 5 && !u.hidden); for (int k = 0; k < m.need && v != null; k++) { v.act(); yield return new WaitForSeconds(.3f); } var q = m.petals[0].position; yield return new WaitForSeconds(2.2f); W("WROTA otwarte " + !m.t.shut + " bulwy " + m.need); if (From(c, m.t.mid, Cave.Way2(m.t.mid, m.t.pts[Mathf.Max(0, m.t.from - 1)]), 4.4f, 1.3f)) yield return StartCoroutine(Shot(n + "s_wrota_otwarte")); }
            foreach (var f in w.ferries) { f.Reset(); Free(f.raft.position + Vector3.up * .5f, f.d); float t = 0, next = .6f; while (t < 25 && f.k < f.L - 1.7f) { t += Time.deltaTime; if (t > next) { next = t + .32f; f.Pull(); } yield return null; } W("TRATWA " + (f.k >= f.L - 1.8f && f.Aboard ? "PRZEPLYNAL" : "NIE DOPLYNAL, na tratwie " + f.Aboard) + " czas " + t.ToString("0.0") + " szerokosc " + f.L.ToString("0.0")); p.auto = new Vector2(0, 1); p.Face(f.d); yield return new WaitForSeconds(.25f); p.autoJump = true; yield return new WaitForSeconds(1.2f); p.auto = Vector2.zero; W("TRATWA zejscie na brzeg y " + (p.transform.position.y - f.b.y).ToString("0.0") + " zycie " + p.health.ToString("0")); p.health = 100; }
            if (w.puffs.Count > 0) { var o = w.puffs[w.puffs.Count / 2]; Free(o.transform.position + Vector3.up * .4f, Vector3.forward); yield return new WaitForSeconds(1.2f); Eye(o.transform.position + (c.landmark.pos - o.transform.position).normalized * .01f + Vector3.up * 1.7f, o.transform.position + Vector3.forward * 4); W("PURCHAWKA pekla " + (o.state == 2) + " zycie " + p.health.ToString("0")); p.health = 100; }
            foreach (var u in w.uses.ToArray()) if (u.icon == "valve" && !u.gone) { u.act(); yield return new WaitForSeconds(3); W("BRAMA otwarta " + w.cave.tunnels.TrueForAll(t => t.bar != Bar.Gate || !t.shut)); break; }
            for (i = 0; i < 2 && i < w.rigs.Count; i++) if (From(c, w.rigs[i][0], w.rigs[i][1], 7, 2)) yield return StartCoroutine(Shot(n + "s_rusztowanie" + i)); p.locked = true;
        }
        void Free(Vector3 at, Vector3 d) { g.player.Teleport(at, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg); g.player.locked = false; g.player.cam.transform.localPosition = Vector3.up * 1.62f; }

        /// Lobby: zdjecia kazdego miejsca, wejscie do kazdego lokalu na nogach, proba fizyki
        static Vector3 Sec(float a, float x, float r, float y) { a *= Mathf.Deg2Rad; return new Vector3(r * Mathf.Cos(a) + x * Mathf.Sin(a), y, r * Mathf.Sin(a) - x * Mathf.Cos(a)); }
        IEnumerator Tour()
        {
            var p = g.player; var life = g.lobby.life; W("LOBBY przedmioty z fizyka " + life.loose.Count + " ruszone na starcie " + life.Disturbed(0)); string[] n = { "zed", "ulepszenia", "magazyn", "bar_sala", "bar", "kasyno", "kasyno_kolo" }; float[] a = { 45, 90, 135, 0, -45, -90, -135 }; bool lamp = p.lamp.enabled; p.lamp.enabled = p.spill.enabled = false;
            Eye(new Vector3(-20, 3.4f, -3), new Vector3(8, 5.2f, 2)); yield return StartCoroutine(Shot("L_plac", 3)); Speed("lobby plac"); Eye(new Vector3(-14.6f, 1.75f, -9.8f), new Vector3(-10.8f, 1, -5)); yield return StartCoroutine(Shot("L_ognisko")); Eye(new Vector3(-20, 1.75f, 0), new Vector3(-40, 3.5f, 0)); yield return StartCoroutine(Shot("L_peron")); Eye(new Vector3(-33.2f, 1.75f, 2.5f), new Vector3(-28, 4, 11)); yield return StartCoroutine(Shot("L_malowidlo"));
            for (int i = 0; i < 7; i++) { Eye(Sec(a[i], i == 0 ? -3.4f : -6.5f, 23.7f, 1.75f), Sec(a[i], 4, 30.5f, 1.3f)); yield return StartCoroutine(Shot("L_" + n[i], .8f)); if (i % 3 == 0) Speed(n[i]); }
            Eye(Sec(45, -6.5f, 21.2f, 5.9f), Sec(45, 8, 21, 5.2f)); yield return StartCoroutine(Shot("L_galeria")); Eye(Sec(0, 3.9f, 25.4f, 6), Sec(0, 7.2f, 25.2f, 5.5f)); yield return StartCoroutine(Shot("L_pokoj")); Eye(Sec(0, 4.2f, 29.9f, 5.75f), Sec(0, 3.95f, 31.6f, 5.3f)); yield return StartCoroutine(Shot("L_monitor"));
            p.lamp.enabled = p.spill.enabled = lamp; p.cam.transform.localPosition = Vector3.up * 1.62f;
            for (int i = 0; i < 7; i++) { float x = i == 6 ? 0 : 1.5f; /* drzwi do kola sa wezsze */ p.Teleport(Sec(a[i], x, 19, .3f), 0); p.locked = false; yield return new WaitForSeconds(.4f); yield return StartCoroutine(Walk(Sec(a[i], x, 24.6f, 0), "wejscie " + n[i], 4)); }
            for (int wall = -1; wall <= 1; wall += 2) { p.Teleport(new Vector3(-29.2f, .3f, 10.75f * wall), 0); p.locked = false; yield return new WaitForSeconds(.3f); yield return StartCoroutine(Walk(new Vector3(-22.7f, 4.24f, 8.05f * wall), "schody przy scianie " + wall, 8)); yield return StartCoroutine(Walk(new Vector3(-20, 4.24f, 10.1f * wall), "z podestu na galerie " + wall, 4)); }
            life.Tidy(); yield return new WaitForSeconds(.3f); foreach (var l in life.loose) l.rb.WakeUp(); yield return new WaitForSeconds(3); W("FIZYKA po obudzeniu wszystkiego przesuniete " + life.Disturbed(0) + " z " + life.loose.Count); int k = 0; foreach (var l in life.loose) if (l.Moved && k++ < 14) W("   " + l.name + " " + l.transform.position); life.Tidy(); p.Teleport(Lobby.Spawn, -90); p.locked = false; yield return new WaitForSeconds(.4f);
        }
        IEnumerator Run()
        {
            yield return new WaitForSeconds(1.5f); yield return StartCoroutine(Tour()); yield return StartCoroutine(Ride()); g.Hub(); g.player.cc.enabled = true; yield return new WaitForSeconds(.5f);
            Eye(new Vector3(-13, 3.2f, -6), new Vector3(8, 3, 6)); yield return StartCoroutine(Shot("0_lobby_plac")); Speed("lobby"); Eye(new Vector3(-14, 1.7f, 3), new Vector3(-36, 1.5f, -1)); yield return StartCoroutine(Shot("0_lobby_peron")); g.player.transform.SetParent(null, true);
            for (int k = 0; k < 3; k++)
            {
                g.Go((CaveType)k, 200 + k); while (g.busy || !g.world) yield return null; var w = g.world; var c = w.cave; w.events.next = Time.time + 9999; string n = (k + 1) + "_"; Vector3 a; yield return new WaitForSeconds(1);
                W("KOMORY " + c.rooms.Count + " scenki " + w.stages.Count + " na ziemi " + g.player.Grounded); var q = Quaternion.Euler(0, w.spawnYaw, 0); Eye(w.spawn + q * new Vector3(2.5f, 1.4f, 5.5f), w.spawn + q * new Vector3(-1, 1.2f, -3)); yield return StartCoroutine(Shot(n + "a_stacja"));
                // wielka hala, dwie najwieksze komory i dwie zwykle
                var big = c.rooms.FindAll(r => !r.open && !r.pocket && r != c.station && r != c.exit && r != c.vault); big.Sort((x, y) => (y.rx * y.rz).CompareTo(x.rx * x.rz)); int[] pick = { 0, 1, 2, big.Count / 2, big.Count - 2 }; for (int i = 0; i < 5; i++) { Inside(c, big[Mathf.Clamp(pick[i], 0, big.Count - 1)]); yield return StartCoroutine(Shot(n + "b_komora" + i)); if (i == 0) Speed("hala"); }
                int z0 = 0; foreach (var z in c.zones) { Overview(c, z); yield return StartCoroutine(Shot(n + "c_przepasc" + z0++)); } Speed("przepasc");
                var br = c.tunnels.FindAll(x => x.way == Way.Bridge); for (int i = 0; i < 2 && i < br.Count; i++) { var t = br[i]; var d = Cave.Way2(t.p0, t.p1); if (!c.Ground(t.p0 - d * 2 + Vector3.up * 1.5f, out a)) a = t.p0; Eye(a + Vector3.up * 1.7f, t.p1 + Vector3.up * .4f); yield return StartCoroutine(Shot(n + "c_most" + i)); }
                for (int i = 0; i < 1 && i < w.splash.Count; i++) { var f = w.splash[i]; Fall(c, new Vector3(f.x, f.y, f.z)); yield return StartCoroutine(Shot(n + "d_wodospad" + i, 3)); }
                for (int i = 0; i < 2 && i < w.stages.Count; i++) { var s = w.stages[(i * 5 + 2) % w.stages.Count]; if (From(c, s.Value[0], Quaternion.Euler(0, 18, 0) * s.Value[1], 5.6f, 1.1f)) { W("SCENKA " + i + " " + s.Key); yield return StartCoroutine(Shot(n + "e_scenka" + i)); } }
                var tn = c.tunnels.Find(x => x.way == Way.Gorge && x.bar == Bar.None && x.Length > 26 && x.width < 7 && !x.a.open && !x.b.open) ?? c.tunnels.Find(x => x.way == Way.Gorge); int m = Mathf.Min((tn.from + tn.to) / 2, tn.pts.Count - 5); if (c.Ground(tn.pts[m] + Vector3.up * 1.6f, out a)) { Eye(a + Vector3.up * 1.65f, tn.pts[m + 4] + Vector3.up * 1.4f); yield return StartCoroutine(Shot(n + "g_tunel")); Speed("tunel"); }
                yield return StartCoroutine(Course(w, n)); g.player.locked = true;
                // wydarzenia sa nieodwracalne, wiec ciemnosc idzie na koniec
                foreach (int e in new[] { 0, 2, 1 })
                {
                    g.player.health = 100; if (k != 1 && c.Ground(tn.pts[m] + Vector3.up * 1.6f, out a)) Eye(a + Vector3.up * 1.65f, tn.pts[m + 4] + Vector3.up * 1.4f); if (k == 0 && e == 2 && w.track.Count > 50) Eye(w.track[42] + Vector3.up * 1.7f + Vector3.Cross((w.track[43] - w.track[42]).normalized, Vector3.up) * 1.2f, w.track[48] + Vector3.up);
                    w.events.Fire(e); bool fall = k == 0 && e == 0 || k == 2 && e == 2; yield return new WaitForSeconds(fall ? 6.4f : k == 2 && e == 0 ? 5 : 2.6f); if (fall) From(c, w.events.caveAt, -w.events.caveDir, 7, 1.4f); if (k == 1 && e == 0) From(c, w.events.cloud - Vector3.up * 2, new Vector3(1, 0, .3f).normalized, 9, 2);
                    yield return StartCoroutine(Shot(n + "h_event" + (e + 1), .2f)); int bl = 0; foreach (var t in c.tunnels) if (t.blocked) bl++; var ds = c.Dist(c.station); int cutoff = 0; foreach (int q0 in ds) if (q0 == 999) cutoff++; W("WYDARZENIE " + w.events.names[e] + " napis \"" + w.events.banner + "\" ciemno " + w.dark + " zawaly " + bl + " odciete miejsca " + cutoff + " woda " + w.waterTarget.ToString("0.0"));
                    float t0 = Time.time; while (w.events.busy[e] && Time.time - t0 < 3) { g.player.health = 100; yield return null; }
                }
                // dynamit i ukryta komora
                if (c.secrets.Count > 0)
                {
                    var s = c.secrets[0]; From(c, s.wall, -s.dir, 6, 1.1f); yield return StartCoroutine(Shot(n + "i_sciana")); if (c.Ground(s.wall - s.dir * .5f + Vector3.up * 1.4f, out a)) { var sw = System.Diagnostics.Stopwatch.StartNew(); w.Arm(a, Quaternion.identity).left = .6f; yield return new WaitForSeconds(.68f); yield return StartCoroutine(Shot(n + "j_wybuch", .02f)); yield return new WaitForSeconds(5.5f); From(c, s.wall, -s.dir, 5, 1.1f); yield return StartCoroutine(Shot(n + "k_dziura")); W("DYNAMIT otwarta " + s.open + " w srodku: " + s.room.Name); }
                    g.player.health = 100;
                }
                // mapa
                g.View.Changed(); for (int fl = 0; fl < 2; fl++) { g.map = true; g.View.Set(fl); StartCoroutine(Screenshot(n + "mapa" + fl)); yield return new WaitForSeconds(.6f); if (g.View.Picture) File.WriteAllBytes(Path.Combine(Dir, n + "mapa_sama" + fl + ".png"), g.View.Picture.EncodeToPNG()); } g.map = false; StartCoroutine(Screenshot(n + "ekran")); yield return new WaitForSeconds(.3f);
            }
            W("KONIEC bledy " + errors); yield return null;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
    }
}
