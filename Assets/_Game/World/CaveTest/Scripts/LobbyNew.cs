using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

namespace CaveTest
{
    /// Poprawki lobby bez ruszania lobby.bytes: co z niego pomijamy i co stawiamy w zamian.
    /// Nowe modele (Resources/CaveTest/lobbynew.bytes) powstaja w Blenderze, skrypt lobby_modele.py.
    public static class LobbyNew
    {
        const string N9 = "L_N9.", Rail = "L_S09.Balustrada_2m";
        /// Podloga galerii i promien, na ktorym stoja jej barierki
        const float Deck = 4.24f, Ring = 20.17f;
        static readonly HashSet<string> Gone = new HashSet<string> { "L_S09.Schody_35", N9 + "WINDA_Szlaban", N9 + "WINDA_Slupek_szlabanu", N9 + "P_planter2", N9 + "P_ventf0", N9 + "P_ventf1", N9 + "Wozek_suwnicy", N9 + "Ladunek_suwnicy", N9 + "Suwnica.001", N9 + "P_drone0", N9 + "P_drone1", N9 + "P_blade" };

        /// Czego z modelu lobby juz nie stawiamy
        public static bool Skip(Props.Item i)
        {
            var c = Middle(i); if (Bare(i.mesh, c) || Quarters.Holds(i.mesh, c) == Quarters.Never || Washing(i.mesh, c)) return true;
            // barierki na dwoch koncach galerii ustepuja miejsca nowym schodom
            return Gone.Contains(i.mesh) || i.mesh == Rail && i.p.x < -20;
        }

        // ---------- puste budynki ----------
        /// Sciany, slupy i lampy pod sufitem, ktore zostaja w pustych budynkach
        static readonly string[] Shell = { "L_Dom_", "L_Klin_", "L_Naroznik_", "tite", N9 + "Sala_", N9 + "Front_", N9 + "Slup_", N9 + "Szczyt", N9 + "Lampy_", N9 + "P_pend" };
        /// Odleglosc od srodka placu mierzona po osmiokacie: sciany frontowe stoja na 22 m, tylne na 32.4 m
        public static float Out(Vector3 p) { float x = Mathf.Abs(p.x), z = Mathf.Abs(p.z); return Mathf.Max(x, Mathf.Max(z, (x + z) * .7071f)); }
        /// Parter magazynu, sklepu Zed's Gear, baru albo kasyna. Ulepszenia (90 stopni) i strona peronu (180) zostaja, jak byly.
        static bool Hall(Vector3 p) { float r = Out(p); if (p.y > 4.1f || p.y < -1 || r < 21.95f || r > 32.6f || p.x < -31.5f) return false; int side = Mathf.RoundToInt(Mathf.Atan2(p.z, p.x) * Mathf.Rad2Deg / 45); return side != 2 && Mathf.Abs(side) != 4; }
        /// Rzecz z wyposazenia pustego budynku. Modele zostaja w lobby.bytes, wiec wystarczy zmienic Hall, zeby wrocily.
        static bool Bare(string mesh, Vector3 c) { if (!Hall(c)) return false; foreach (var s in Shell) if (mesh.StartsWith(s, System.StringComparison.Ordinal)) return false; return true; }
        /// Sznur z praniem, ktory zaslanialby ekran kloty
        static bool Washing(string mesh, Vector3 c) { return c.y > 9.6f && c.y < 12 && c.x > 17 && c.x < 19.1f && c.z > 4.6f && c.z < 9.4f && (mesh.StartsWith(N9 + "Sznur") || mesh.StartsWith(N9 + "P_cloth")); }
        /// Srodek przedmiotu w lobby
        public static Vector3 Middle(Props.Item i) { Mesh m; return Props.mesh.TryGetValue(i.mesh, out m) ? i.p + i.q * Vector3.Scale(m.bounds.center, i.s) : i.p; }
        /// Lampa po zabranym wyposazeniu. W pustych budynkach swieca tylko te, ktore wisza pod sufitem na kablach.
        public static bool Skip(Props.Bulb b)
        {
            if (Lift.Bare(b.p) || Quarters.At(b.p) == Quarters.Never) return true; if (!Hall(b.p)) return false;
            if (Chandelier(b)) return false; foreach (var i in Props.scene) if (i.mesh == N9 + "P_pend" && new Vector2(i.p.x - b.p.x, i.p.z - b.p.z).sqrMagnitude < .1f) return false; return true;
        }

        /// Dwa mocne swiatla kasyna spod zyrandola i znad ruletki. Zostaja, tylko pod zwykla lampa, bo bez nich sala jest za ciemna.
        static bool Chandelier(Props.Bulb b) { return b.kind == 0 && b.w > 125 && b.p.y > 2.45f && b.p.z < -17 && b.p.x < 2; }

        public static void Build(Lobby l)
        {
            if (!Load()) return; var t = l.transform; Banners(t); Posts(t); foreach (var b in Props.lights) if (Hall(b.p) && Chandelier(b)) Props.Put(N9 + "P_pend", new Vector3(b.p.x, 3.8f, b.p.z), Quaternion.identity, Vector3.one, t);
            // schody przy scianie z kaczka i przy scianie z kartami; kolizja to osobna, gladka rampa
            foreach (var n in new[] { "schody", "schody2" }) { Props.Put(n, Vector3.zero, Quaternion.identity, Vector3.one, t); Hull(n + "_kol", Vector3.zero, Quaternion.identity, 1, t); }
            foreach (float a in Beds) Flight(a, t);
            // trzy rogi galerii po starych schodach: dwa odcinki barierki schodza sie w narozniku, a przy schodach do kwater koncza sie na ich poreczy
            foreach (float a in new[] { 22.5f, 112.5f, -67.5f })
                for (int k = -1; k <= 1; k += 2)
                {
                    float side = (a + k * 22.5f) * Mathf.Deg2Rad; var n = new Vector3(Mathf.Cos(side), 0, Mathf.Sin(side)); var c = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), 0, Mathf.Sin(a * Mathf.Deg2Rad)) * (Ring / Mathf.Cos(22.5f * Mathf.Deg2Rad)); var s = new Vector3(-n.z, 0, n.x) * -k;
                    // stare barierki koncza sie 6 m od srodka boku, naroznik jest 8.35 m od niego
                    float gap = System.Array.IndexOf(Beds, a) >= 0 ? 1.1f : 0, len = 2.355f - gap; Props.Solid(Props.Put(Rail, c - s * (gap + len * .5f) + Vector3.up * Deck, Quaternion.LookRotation(n), new Vector3(len * .5f, 1, 1), t), false);
                }
            // donice z drzewami w tych samych miejscach
            Pot(new Vector3(12.6f, .02f, 0), 90, 1.1f, t); Pot(new Vector3(-11.83f, .04f, 6.29f), 298, .95f, t);
            // wentylatory nad wlotami tuneli: wysuniete przed skale, z pelna obudowa
            for (int k = -1; k <= 1; k += 2) { var q = Quaternion.LookRotation(Vector3.forward * k); var p = new Vector3(-38.8f, 10.1f, 19.3f * k); Props.Put("wentylator", p, q, Vector3.one, t); l.life.Tag(Props.Put("smigla", p, q, Vector3.one, t), "spin:f:" + (k < 0 ? "120" : "-150")); }
            // konce tasm: rzeczy wjezdzaja do oslony i z niej wyjezdzaja
            foreach (float x in new[] { -6.28f, -2.34f, 2.34f, 6.28f }) Props.Put("oslona", new Vector3(x, .97f, 30.6f), Quaternion.identity, Vector3.one, t);
            CartLine.Create(t);
        }
        /// Rogi galerii (stopnie), z ktorych schodza schody na plac: po jednym z kazdej strony czterech otwieranych kwater, zeby do lozka nie chodzic naokolo
        public static readonly float[] Beds = { 22.5f, -67.5f };
        /// Odleglosc od srodka placu: dol schodow i ostatni stopien, ktory dotyka galerii
        public const float StairLow = 16.01f, StairHigh = 21.1f;
        /// Stary model schodow, wysuniety o .7 m do galerii, bo w lobby.bytes konczyl sie przed nia dziura. Porecze i stopnie maja swoja kolizje, a po noskach stopni idzie gladka rampa.
        static void Flight(float a, Transform t)
        {
            const float Top = 4.221f; var d = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), 0, Mathf.Sin(a * Mathf.Deg2Rad)); var q = Quaternion.LookRotation(d); Props.Solid(Props.Put("L_S09.Schody_35", d * 16.27f, q, new Vector3(1, 1.207f, 1.271f), t), false);
            var run = d * (StairHigh - StairLow) + Vector3.up * Top; var g = new GameObject("schody_rampa"); g.transform.SetParent(t, false); g.transform.localRotation = Quaternion.LookRotation(run); g.transform.localPosition = d * StairLow + run * .5f - g.transform.localRotation * Vector3.up * .04f; g.AddComponent<BoxCollider>().size = new Vector3(1.84f, .08f, run.magnitude);
        }
        static void Pot(Vector3 p, float yaw, float s, Transform t) { var q = Quaternion.Euler(0, yaw, 0); Props.Put("donica", p, q, Vector3.one * s, t); Hull("donica_kol", p, q, s, t); }
        /// Niewidoczna, uproszczona kolizja
        static void Hull(string n, Vector3 p, Quaternion q, float s, Transform t) { var g = new GameObject(n); g.transform.SetParent(t, false); g.transform.localPosition = p; g.transform.localRotation = q; g.transform.localScale = Vector3.one * s; g.AddComponent<MeshCollider>().sharedMesh = Props.mesh[n]; }

        /// Dwa sztandary z kilofami sa sklejone z barierka peronu, wiec wycinamy ich trojkaty
        static void Banners(Transform root)
        {
            foreach (Transform t in root)
            {
                if (t.name != N9 + "Peron_barierka") continue; var f = t.GetComponent<MeshFilter>(); var src = f.sharedMesh; var v = src.vertices; var id = src.triangles; var keep = new List<int>(id.Length);
                for (int i = 0; i < id.Length; i += 3) { var p = v[id[i]]; if (p.x > -36.2f && p.x < -34 && Mathf.Abs(Mathf.Abs(p.z) - 6.4f) < .4f) continue; keep.Add(id[i]); keep.Add(id[i + 1]); keep.Add(id[i + 2]); }
                // nowa siatka zostaje w slowniku, zeby drugie wejscie do lobby nie robilo kolejnej
                if (keep.Count == id.Length) return; var m = Object.Instantiate(src); m.name = src.name; m.triangles = keep.ToArray(); Props.mesh[src.name] = f.sharedMesh = m; var c = t.GetComponent<MeshCollider>(); if (c) c.sharedMesh = m; return;
            }
        }

        /// Filary w pustych salach (slup, stopa, glowica i zastrzaly) sa sklejone z podloga i scianami, wiec wycinamy ich trojkaty razem z kolizja. Belki pod sufitem zostaja.
        static void Posts(Transform root)
        {
            var halls = new HashSet<string> { N9 + "Sala_STORAGE", N9 + "Sala_GEAR", N9 + "Sala_BAR", N9 + "Sala_CASINO" };
            foreach (Transform t in root)
            {
                if (!halls.Contains(t.name)) continue; var f = t.GetComponent<MeshFilter>(); var src = f.sharedMesh; var v = src.vertices; var id = src.triangles;
                // osobne bryly: trojkaty, ktore maja wspolne wierzcholki
                var same = new Dictionary<Vector3, int>(); var up = new int[v.Length]; for (int i = 0; i < v.Length; i++) { int k; if (!same.TryGetValue(v[i], out k)) same[v[i]] = k = i; up[i] = k; }
                System.Func<int, int> top = a => { while (up[a] != a) a = up[a] = up[up[a]]; return a; }; for (int i = 0; i < id.Length; i += 3) { up[top(id[i])] = top(id[i + 1]); up[top(id[i + 1])] = top(id[i + 2]); }
                var body = new Dictionary<int, Bounds>(); foreach (int i in id) { int k = top(i); Bounds b; if (body.TryGetValue(k, out b)) b.Encapsulate(v[i]); else b = new Bounds(v[i], Vector3.zero); body[k] = b; }
                var posts = new List<Vector3>(); foreach (var b in body.Values) if (b.size.y > 3.4f && Mathf.Max(b.size.x, b.size.z) < .8f) posts.Add(b.center);
                var cut = new HashSet<int>(); foreach (var x in body)
                {
                    var b = x.Value; if (Mathf.Max(b.size.x, b.size.z) > 1.1f || !(b.size.y > 3.4f || b.min.y > 2.7f || b.min.y < .05f && b.size.y > .2f)) continue;
                    foreach (var p in posts) if (new Vector2(p.x - b.center.x, p.z - b.center.z).sqrMagnitude < .49f) { cut.Add(x.Key); break; }
                }
                if (cut.Count == 0) continue; var keep = new List<int>(id.Length); for (int i = 0; i < id.Length; i += 3) if (!cut.Contains(top(id[i]))) { keep.Add(id[i]); keep.Add(id[i + 1]); keep.Add(id[i + 2]); }
                // jak przy sztandarach: nowa siatka zostaje w slowniku na nastepne wejscie do lobby
                var m = Object.Instantiate(src); m.name = src.name; m.triangles = keep.ToArray(); Props.mesh[src.name] = f.sharedMesh = m; var c = t.GetComponent<MeshCollider>(); if (c) c.sharedMesh = m;
            }
        }

        // ---------- wczytywanie ----------
        static bool Load()
        {
            if (Props.mesh.ContainsKey("schody")) return true; var file = Resources.Load<TextAsset>("CaveTest/lobbynew"); if (file == null) { Debug.LogError("CaveTest: brak pliku lobbynew.bytes"); return false; }
            var mem = new MemoryStream(); using (var z = new GZipStream(new MemoryStream(file.bytes), CompressionMode.Decompress)) z.CopyTo(mem); mem.Position = 0; var r = new BinaryReader(mem); r.ReadBytes(4);
            var col = new float[r.ReadUInt16()]; for (int i = 0; i < col.Length; i++) col[i] = Props.Uv(Str(r)).x;
            for (int k = r.ReadUInt16(); k > 0; k--)
            {
                string n = Str(r); int nv = (int)r.ReadUInt32(), ni = (int)r.ReadUInt32(); var v = new List<Vector3>(nv); var no = new List<Vector3>(nv); var uv = new List<Vector2>(nv); var t = new int[ni];
                for (int i = 0; i < nv; i++) v.Add(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle())); for (int i = 0; i < nv; i++) no.Add(new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()).normalized);
                var m = r.ReadBytes(nv); var ao = r.ReadBytes(nv); for (int i = 0; i < nv; i++) uv.Add(new Vector2(col[m[i]], ao[i] / 255f)); for (int i = 0; i < ni; i++) t[i] = r.ReadUInt16(); Props.mesh[n] = Props.Build(n, v, no, uv, t);
            }
            return true;
        }
        static string Str(BinaryReader r) { return Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16())); }
    }

    /// Kolejka podwieszona pod sufitem: wozki wyjezdzaja z jednego tunelu, jada nad placem i znikaja w drugim. Zawsze w te sama strone.
    public class CartLine : MonoBehaviour
    {
        /// X = os toru, High = wysokosc toru, From i To = miejsca schowane za czarnym tlem wlotow, Mouth = przody wlotow
        const float X = 8.4f, High = 14, From = -23.6f, To = 22.4f, MouthA = -21, MouthB = 19.7f, Speed = 1.5f, Gap = 29; const int Carts = 2;
        readonly Transform[] cart = new Transform[Carts], load = new Transform[Carts]; float at;

        public static CartLine Create(Transform root)
        {
            var g = new GameObject("Kolejka"); g.transform.SetParent(root, false); var c = g.AddComponent<CartLine>(); var t = g.transform;
            Props.Put("L_N9.Suwnica.001", new Vector3(X - 9.1f, High - 12.6f, 0), Quaternion.identity, Vector3.one, t);
            Props.Put("wlot", new Vector3(X, High - 2.75f, MouthA), Quaternion.Euler(0, 180, 0), Vector3.one, t); Props.Put("wlot", new Vector3(X, High - 2.75f, MouthB), Quaternion.identity, Vector3.one, t);
            for (int i = 0; i < Carts; i++)
            {
                var w = c.cart[i] = Props.Put("L_N9.Wozek_suwnicy", Vector3.zero, Quaternion.identity, Vector3.one, t).transform; var h = c.load[i] = Props.Put("zawiesie", Vector3.zero, Quaternion.identity, Vector3.one, w).transform;
                Props.Put(i % 2 == 0 ? "L_N9.P_cart_o" : "L_N9.P_cart_e", new Vector3(0, -2.48f, 0), Quaternion.Euler(0, 90, 0), Vector3.one, h);
            }
            c.Place(); return c;
        }
        void Update() { at = Mathf.Repeat(at + Time.deltaTime * Speed, Gap * Carts); Place(); }
        void Place()
        {
            for (int i = 0; i < Carts; i++)
            {
                float s = Mathf.Repeat(at + i * Gap, Gap * Carts); bool on = s < To - From; if (cart[i].gameObject.activeSelf != on) cart[i].gameObject.SetActive(on); if (!on) continue;
                cart[i].localPosition = new Vector3(X, High, From + s); load[i].localRotation = Quaternion.Euler(Mathf.Sin(s * .9f) * .8f, 0, Mathf.Sin(s * .6f + i) * .5f);
            }
        }
    }
}
