using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

namespace CaveTest
{
    /// Miejsce w barze, przy ktorym gracz siada i gra: stol do bilarda albo pianino
    public interface IParlorSeat
    {
        Vector3 Eye { get; } Quaternion Gaze { get; }
        void Enter();
        /// Sterowanie w jednej klatce. false = gracz odchodzi
        bool Play(float dt);
        void Leave();
        void Draw(float w, float h, Parlor ui);
    }

    /// Gry w barze: nowy stol zamiast starego z lobby.bytes, pianino i wspolna kamera. Modele: Resources/CaveTest/parlor.bytes (Blender).
    [DefaultExecutionOrder(-30)]
    public class Parlor : MonoBehaviour
    {
        /// Stol i pianino czekaja, az bar znow bedzie urzadzony: modele i kod sa gotowe, true stawia je z powrotem na starych miejscach
        public static readonly bool Placed = false;
        /// Srodek stolu. Stary stal na (27,6; 7,4) i przechodzil przez niego slup
        public static readonly Vector3 Table = new Vector3(27, 0, 4.9f); const int Free = 480;
        public PoolTable pool; public Piano piano; Lobby lobby; IParlorSeat seat, last; float zoom; Vector3 p0; Quaternion q0;
        public bool Busy { get { return seat != null || zoom > 0; } } public IParlorSeat Seat { get { return seat; } } Player pl { get { return lobby.game.player; } }

        // ---------- modele ----------
        /// Modele trafiaja do Props pod nazwa "par_...", a ich kolory na wolny koniec wspolnej palety. Dzieki temu nie ma nowych materialow.
        static bool Load()
        {
            if (Props.mesh == null) return false; if (Props.mesh.ContainsKey("par_pool_table")) return true;
            var file = Resources.Load<TextAsset>("CaveTest/parlor"); var raw = file ? file.bytes : null; if (raw == null || raw.Length < 2 || raw[0] != 0x1f || raw[1] != 0x8b) { Debug.LogError("CaveTest: brak pliku parlor.bytes (git lfs pull?), zostaje stary stol"); return false; }
            var mem = new MemoryStream(); using (var z = new GZipStream(new MemoryStream(raw), CompressionMode.Decompress)) z.CopyTo(mem); mem.Position = 0; var r = new BinaryReader(mem); r.ReadBytes(4); int m = r.ReadUInt16();
            var pal = (Texture2D)Props.mat.GetTexture("_Pal"); var emi = (Texture2D)Props.mat.GetTexture("_Emi"); var mg = (Texture2D)Props.mat.GetTexture("_Mg"); int N = pal.width; if (Free + m > N) { Debug.LogError("CaveTest: brak miejsca w palecie na stol"); return false; }
            for (int i = 0; i < m; i++) { Name(r); var c = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); float smooth = r.ReadSingle(), metal = r.ReadSingle(), k = Mathf.Pow(Mathf.Clamp01(r.ReadSingle() / 3), 1 / 2.2f); pal.SetPixel(Free + i, 0, c); emi.SetPixel(Free + i, 0, new Color(c.r * k, c.g * k, c.b * k)); mg.SetPixel(Free + i, 0, new Color(metal * .8f, 0, 0, smooth * .8f)); }
            pal.Apply(); emi.Apply(); mg.Apply(); int n = r.ReadUInt16();
            for (int i = 0; i < n; i++)
            {
                string name = "par_" + Name(r); int nv = r.ReadInt32(), ni = r.ReadInt32(); var v = new List<Vector3>(nv); var no = new List<Vector3>(nv); var uv = new List<Vector2>(nv); var t = new int[ni];
                for (int k = 0; k < nv; k++) { v.Add(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle())); no.Add(new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()).normalized); int s = r.ReadByte(); uv.Add(new Vector2((Free + s + .5f) / N, r.ReadByte() / 255f)); }
                for (int k = 0; k < ni; k++) t[k - k % 3 + (3 - k % 3) % 3] = r.ReadUInt16(); /* w pliku scianki sa zapisane w odwrotnej kolejnosci */ Props.mesh[name] = Props.Build(name, v, no, uv, t);
            }
            return true;
        }
        static string Name(BinaryReader r) { return Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16())); }

        // ---------- zaczepy w Lobby ----------
        /// Lobby bez rzeczy, ktore zastepuje nowy stol
        public static List<Props.Item> Clear(List<Props.Item> all) { return Placed && Load() ? all.FindAll(i => !Old(i)) : all; }
        static bool Old(Props.Item i) { return i.mesh == "L_N9.P_pool" || i.mesh == "L_N9.Lampa_bilard" || i.mesh.StartsWith("L_N9.P_g_ball", StringComparison.Ordinal) || i.mesh == "L_N9.P_cue" && i.tag.Length > 0; }
        public static Parlor Create(Lobby l)
        {
            if (!Placed || !Load()) return null; var o = new GameObject("Gry w barze"); o.transform.SetParent(l.transform, false); var x = o.AddComponent<Parlor>(); x.lobby = l; x.font = Resources.Load<Font>("CaveTest/MapFont"); x.big = Resources.Load<Font>("CaveTest/MapTitle");
            // swiatlo znad starego stolu przechodzi nad nowy
            foreach (var a in l.look.lamps) if ((a.p - new Vector3(27.6f, 2.01f, 7.4f)).sqrMagnitude < .05f) { a.p = new Vector3(Table.x, a.p.y, Table.z); a.l.transform.localPosition = a.p; }
            x.pool = PoolTable.Create(x.transform); var lamp = Props.Put("L_N9.Lampa_bilard", new Vector3(Table.x, 3.835f, Table.z), Quaternion.identity, Vector3.one, l.transform); l.life.Tag(lamp, "swing:31"); x.pool.lamp = lamp.GetComponent<MeshRenderer>(); x.piano = Piano.Create(l.transform); return x;
        }

        // ---------- wejscie i kamera ----------
        static readonly RaycastHit[] hits = new RaycastHit[16];
        /// Najblizsza rzecz, na ktora patrzy gracz. Jego wlasne cialo i drobiazgi, ktore mozna podniesc (np. stolek przy pianinie), nie zaslaniaja
        public Transform Seen()
        {
            var c = pl.cam.transform; int n = Physics.RaycastNonAlloc(c.position, c.forward, hits, 3, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore); Transform best = null; float near = 99;
            for (int i = 0; i < n; i++) { var h = hits[i]; if (h.distance >= near || h.collider.transform.IsChildOf(pl.transform) || h.rigidbody && h.rigidbody.GetComponent<Loose>()) continue; near = h.distance; best = h.collider.transform; } return best;
        }
        /// Podpowiedz, gdy gracz patrzy z bliska na stol albo pianino
        public string Hint(out Action act)
        {
            act = null; if (Busy || pl.locked) return null; var t = Seen(); if (!t) return null;
            if (t == pool.transform) { act = () => Sit(pool); return "[E] Play pool"; } if (piano && t == piano.transform) { act = () => Sit(piano); return "[E] Play the piano"; } return null;
        }
        public void Sit(IParlorSeat s) { if (Busy) return; seat = last = s; s.Enter(); }
        public void Leave() { if (seat == null) return; seat.Leave(); seat = null; }
        void Reset_() { bool was = Busy; Leave(); zoom = 0; if (was && lobby && lobby.game && pl) { pl.cam.transform.localPosition = p0; pl.cam.transform.localRotation = q0; pl.locked = false; } }
        void OnDisable() { Reset_(); }
        void LateUpdate()
        {
            if (!Busy) return; if (lobby.game.busy) { bool l = pl.locked; Reset_(); pl.locked = l; return; } float dt = Mathf.Min(Time.deltaTime, .05f); var c = pl.cam.transform; if (zoom <= 0) { p0 = c.localPosition; q0 = c.localRotation; }
            if (seat != null && zoom > .6f && !seat.Play(dt)) { Leave(); Game.Lock(true); }
            zoom = Mathf.MoveTowards(zoom, seat != null ? 1 : 0, dt * 2.4f); pl.locked = true; float k = zoom * zoom * (3 - 2 * zoom);
            c.position = Vector3.Lerp(c.parent.TransformPoint(p0), last.Eye, k); c.rotation = Quaternion.Slerp(c.parent.rotation * q0, last.Gaze, k); if (zoom <= 0) { c.localPosition = p0; c.localRotation = q0; pl.locked = false; }
        }

        // ---------- ekran ----------
        Font font, big; GUIStyle title, mid, small; public static readonly Color Cream = new Color(.96f, .90f, .78f), Faint = new Color(.96f, .90f, .78f, .62f), Amber = new Color(1, .74f, .32f);
        /// true = gracz siedzi, zwykle napisy sa schowane
        public bool Gui(float w, float h)
        {
            if (!Busy) return false; if (title == null) { title = new GUIStyle(GUI.skin.label) { font = big, fontSize = 34, alignment = TextAnchor.MiddleCenter }; mid = new GUIStyle(title) { font = font, fontSize = 22 }; small = new GUIStyle(mid) { fontSize = 17 }; }
            if (seat != null && zoom > .9f) seat.Draw(w, h, this); return true;
        }
        public void Title(float y, float w, string s, Color c) { Put(new Rect(0, y, w, 46), s, title, c); } public void Text(float y, float w, string s, Color c) { Put(new Rect(0, y, w, 34), s, mid, c); }
        public void Help(float y, float w, string s) { float x = small.CalcSize(new GUIContent(s)).x + 40; Fill(new Rect(w / 2 - x / 2, y, x, 34), new Color(.05f, .04f, .035f, .78f)); Put(new Rect(0, y, w, 34), s, small, Cream); }
        public void Label(Rect r, string s, Color c) { Put(r, s, small, c); }
        static void Put(Rect r, string s, GUIStyle g, Color c) { GUI.color = new Color(0, 0, 0, .75f * c.a); GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), s, g); GUI.color = c; GUI.Label(r, s, g); GUI.color = Color.white; }
        public static void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
    }

    /// Dzwieki liczone w kodzie, bez plikow: struny pianina i stukot bil
    public static class Synth
    {
        public const int Rate = 22050;
        static AudioClip Clip(string n, float[] d) { float top = 1e-4f; foreach (float x in d) top = Mathf.Max(top, Mathf.Abs(x)); for (int i = 0; i < d.Length; i++) d[i] *= .85f / top; var c = AudioClip.Create(n, d.Length, 1, Rate, false); c.SetData(d, 0); return c; }
        /// Struna: osiem skladowych, wyzsze gasna szybciej
        public static float[] String(float hz, float seconds)
        {
            int n = (int)(seconds * Rate); var d = new float[n]; for (int k = 1; k <= 8; k++)
            {
                float f = hz * k * Mathf.Sqrt(1 + .0004f * k * k); if (f > Rate * .45f) break; double w = 2 * Math.PI * f / Rate, c = 2 * Math.Cos(w), a = 0, b = Math.Sin(w); float e = Mathf.Pow(k, -1.25f) * (k == 7 ? .3f : 1), fall = Mathf.Exp(-(.7f + k * .55f + hz / 700) / Rate);
                for (int i = 0; i < n; i++) { d[i] += (float)a * e; double x = c * b - a; a = b; b = x; e *= fall; }
            }
            int up = Rate / 400, off = Rate / 8; for (int i = 0; i < up; i++) d[i] *= i / (float)up; for (int i = 0; i < off; i++) d[n - 1 - i] *= i / (float)off; return d;
        }
        public static AudioClip Note(float hz) { return Clip("Struna " + hz.ToString("0"), String(hz, 3)); }
        /// Krotki stuk: ton hz gasnacy w czasie fall sekund, noise = ile szumu
        public static AudioClip Knock(string name, float hz, float fall, float noise)
        {
            int n = (int)(fall * 7 * Rate); var d = new float[n]; var r = new System.Random(7); float low = 0; for (int i = 0; i < n; i++) { float t = i / (float)Rate; low = Mathf.Lerp(low, (float)r.NextDouble() * 2 - 1, .35f); d[i] = (Mathf.Sin(2 * Mathf.PI * hz * t) * (1 - noise) + low * noise * 1.6f) * Mathf.Exp(-t / fall) * Mathf.Min(1, i / 8f); } return Clip(name, d);
        }
        public static AudioSource Source(Transform t, float near, float far) { var o = new GameObject("Dzwiek"); o.transform.SetParent(t, false); var a = o.AddComponent<AudioSource>(); a.playOnAwake = false; a.spatialBlend = 1; a.dopplerLevel = 0; a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = near; a.maxDistance = far; return a; }
    }
}
