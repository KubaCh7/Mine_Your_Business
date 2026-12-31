using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Pianino w barze: 44 klawisze od C3 do G6. Pudlo zostaje z lobby.bytes, wymieniamy w nim tylko namalowane klawisze na ruchome.
    /// Wszystkie klawisze to jedna siatka, przeliczana tylko wtedy, gdy ktorys sie rusza.
    public class Piano : MonoBehaviour, IParlorSeat
    {
        public const int Keys = 44; const int White = 26, Low = 48, Every = 3, Voices = 12; const float X = 31.08f, Z = 4.05f, W = .05f, TopY = .797f, Dip = .011f; static readonly int[] Step = { 0, 2, 4, 5, 7, 9, 11 };
        readonly float[] depth = new float[Keys]; readonly bool[] down = new bool[Keys]; readonly int[] tone = new int[Inp.Tones], from = new int[Keys + 1]; Vector3[] rest, now; Mesh keys, body; bool busy;
        class Voice { public AudioSource a; public int key = -1; public float at, vol; } readonly List<Voice> voices = new List<Voice>(); readonly AudioClip[] notes = new AudioClip[Keys / Every + 1]; int ready; bool on;

        public static Piano Create(Transform lobby)
        {
            Transform t = null; foreach (Transform c in lobby) if (c.name == "L_N9.P_piano") { t = c; break; } if (!t) { Debug.LogWarning("CaveTest: brak pianina w lobby"); return null; }
            var p = t.gameObject.AddComponent<Piano>(); p.Carve(); p.Build(); for (int i = 0; i < p.tone.Length; i++) p.tone[i] = -1; return p;
        }
        /// Zdejmuje z modelu namalowane klawisze, a biala listwe pod nimi obniza i zaciemnia
        void Carve()
        {
            var f = GetComponent<MeshFilter>(); body = Instantiate(f.sharedMesh); body.name = "Pianino bez klawiszy"; var v = body.vertices; var uv = body.uv; var t = body.triangles; var k = new List<int>(t.Length); var dark = Props.mesh["par_key_black"].uv[0];
            for (int i = 0; i < t.Length; i += 3)
            {
                bool all = true, slab = true; for (int j = 0; j < 3; j++) { var q = v[t[i + j]]; if (q.x < 31.07f || q.x > 31.285f || q.y < .762f || q.y > .817f || q.z < 2.745f || q.z > 4.055f) all = false; if (q.z > 2.7535f && q.z < 4.0465f) slab = false; }
                if (all && !slab) continue; if (all) for (int j = 0; j < 3; j++) { int a = t[i + j]; v[a].y = Mathf.Min(v[a].y, .770f); uv[a] = new Vector2(dark.x, .5f); } for (int j = 0; j < 3; j++) k.Add(t[i + j]);
            }
            body.vertices = v; body.uv = uv; body.triangles = k.ToArray(); f.sharedMesh = body;
        }
        public static bool Black(int key) { int s = key % 12; return s == 1 || s == 3 || s == 6 || s == 8 || s == 10; }
        /// Srodek klawisza w poprzek klawiatury; basy sa po lewej rece gracza (wieksze z)
        public static float Across(int key) { int o = key / 12 * 7, s = key % 12, w = 0; while (w < 7 && Step[w] < s) w++; bool b = w >= 7 || Step[w] != s; return Z - W * (b ? o + w : o + w + .5f); }
        void Build()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i < Keys; i++) { from[i] = v.Count; var m = Props.mesh[Black(i) ? "par_key_black" : "par_key_white"]; var at = new Vector3(X, TopY, Across(i)); int b = v.Count; foreach (var q in m.vertices) v.Add(q + at); n.AddRange(m.normals); uv.AddRange(m.uv); foreach (int q in m.triangles) t.Add(q + b); }
            from[Keys] = v.Count; rest = v.ToArray(); now = v.ToArray(); keys = Props.Build("Klawisze", v, n, uv, t.ToArray()); keys.MarkDynamic(); var g = new GameObject("Klawisze"); g.layer = 28; g.transform.SetParent(transform, false); g.AddComponent<MeshFilter>().sharedMesh = keys; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = Props.mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ---------- granie ----------
        /// Wciska klawisz. W multiplayerze wystarczy wyslac innym (key, true/false)
        public void Press(int key, float loud = 1)
        {
            if (key < 0 || key >= Keys) return; down[key] = busy = true; Voice v = null; if (voices.Count < Voices) voices.Add(v = new Voice { a = Synth.Source(transform, 2, 26) }); else foreach (var x in voices) if (v == null || x.key < 0 && v.key >= 0 || (x.key < 0) == (v.key < 0) && x.at < v.at) v = x;
            foreach (var x in voices) if (x != v && x.key == key) x.key = -1; int s = Mathf.Min(key / Every, notes.Length - 1); v.key = key; v.at = Time.time; v.vol = .75f * loud; v.a.transform.localPosition = new Vector3(31.4f, 1, Across(key)); v.a.clip = Note(s); v.a.pitch = Mathf.Pow(2, (key - s * Every) / 12f); v.a.volume = v.vol * Options.Music; v.a.Play();
        }
        public void Release(int key) { if (key >= 0 && key < Keys) { down[key] = false; busy = true; } }
        AudioClip Note(int s) { var c = MineYourBusiness.Audio.SoundBank.Take("piano", s + 1); if (c) return c; if (!notes[s]) notes[s] = Synth.Note(440 * Mathf.Pow(2, (Low + s * Every - 69) / 12f)); return notes[s]; }
        void Update()
        {
            // struny liczone po jednej na klatke, zeby gra nie przyciela
            if (on && ready < notes.Length) Note(ready++); if (!busy) return; float dt = Time.deltaTime; bool move = false, live = false, pedal = on && Inp.Jump;
            for (int i = 0; i < Keys; i++) { float to = down[i] ? 1 : 0; if (down[i]) live = true; if (depth[i] == to) continue; depth[i] = Mathf.MoveTowards(depth[i], to, dt * (down[i] ? 22 : 11)); move = true; for (int k = from[i]; k < from[i + 1]; k++) { var q = rest[k]; q.y -= Dip * depth[i] * Mathf.Clamp01(1 - (q.x - X) / .2f); now[k] = q; } } if (move) keys.vertices = now;
            foreach (var v in voices) { if (!v.a.isPlaying) { v.key = -1; continue; } live = true; if (v.key >= 0 && (down[v.key] || pedal)) continue; v.vol = Mathf.MoveTowards(v.vol, 0, dt * 3.2f); v.a.volume = v.vol * Options.Music; if (v.vol <= 0) { v.a.Stop(); v.key = -1; } } busy = move || live;
        }

        // ---------- gracz ----------
        public Vector3 Eye { get { return transform.TransformPoint(new Vector3(30.55f, 1.34f, 3.4f)); } } public Quaternion Gaze { get { return transform.rotation * Quaternion.LookRotation(new Vector3(31.22f, .86f, 3.4f) - new Vector3(30.55f, 1.34f, 3.4f)); } }
        public void Enter() { on = true; } public void Leave() { on = false; for (int i = 0; i < tone.Length; i++) { Release(tone[i]); tone[i] = -1; } }
        public bool Play(float dt)
        {
            if (Inp.Esc) return false; int up = Inp.Run ? 12 : 0; for (int i = 0; i < tone.Length; i++) { bool h = Inp.Tone(i); if (h == tone[i] >= 0) continue; if (h) { tone[i] = i + up; Press(tone[i]); } else { int k = tone[i]; tone[i] = -1; if (System.Array.IndexOf(tone, k) < 0) Release(k); } } return true;
        }
        const string Lows = "ZSXDCVGBHNJM", Highs = "Q2W3ER5T6Y7UI";
        /// Sciaga: ktory klawisz komputera gra ktory dzwiek
        public void Draw(float w, float h, Parlor ui)
        {
            ui.Help(h - 58, w, "[Shift] Octave up   [Space] Pedal   [Esc] Leave"); const float K = 44, Hh = 96; float x0 = w / 2 - K * 7.5f, y = h - 172; for (int pass = 0; pass < 2; pass++) for (int i = 0; i < Inp.Tones; i++)
            {
                if (Black(i) != (pass == 1)) continue; float a = (Z - Across(i)) / W * K; bool b = pass == 1, p = tone[i] >= 0; var r = b ? new Rect(x0 + a - 14, y, 28, 56) : new Rect(x0 + a - K / 2 + 1, y, K - 2, Hh); Parlor.Fill(r, p ? Parlor.Amber : b ? new Color(.09f, .08f, .08f, .95f) : new Color(.86f, .82f, .74f, .88f)); ui.Label(new Rect(r.x, r.yMax - 32, r.width, 30), (i < 12 ? Lows[i] : Highs[i - 12]).ToString(), b && !p ? Parlor.Cream : Color.white);
            }
        }
        void OnDestroy() { foreach (var n in notes) if (n) Destroy(n); if (keys) Destroy(keys); if (body) Destroy(body); }
        void OnDisable() { on = false; for (int i = 0; i < Keys; i++) { down[i] = false; } busy = true; foreach (var v in voices) if (v.a) v.a.Stop(); }
    }
}
