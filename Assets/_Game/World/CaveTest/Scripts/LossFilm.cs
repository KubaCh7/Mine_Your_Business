using System;
using System.Collections;
using System.Collections.Generic;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CaveTest
{
    /// Film przegranej: ekipa zasnela z niezaplacona norma, w nocy przychodza ludzie szefa. Gra wola go przez Game.Loss na kazdej maszynie, gdy ekran jest juz czarny.
    /// Ten sam film jest tez nagroda (Won): gdy ekipa splacila ostatnia norme, ci sami ludzie przychodza tak samo, ale z pistoletu wyskakuje choragiewka i zaczyna sie impreza. Co wtedy jest inaczej, mowi WinPlan.
    /// Czasy, kamery, pozy i kwestie sa w LossPlan. Obraz zalezy tylko od wieku filmu (INight.LossAge, zegar hosta), wiec wszyscy widza to samo w tej samej chwili.
    /// Nikt naprawde nie ginie i nic nie idzie do sieci: film ma wlasna kamere i wlasnych aktorow, a ciala graczy leza w tym czasie w lozkach i sa schowane tylko dla tej kamery.
    /// Przytrzymana spacja pomija film u siebie, jesli ten komputer juz raz go obejrzal (Cutscenes); ta maszyna czeka wtedy w ciemnosci na reszte.
    [DefaultExecutionOrder(60)]
    public class LossFilm : MonoBehaviour
    {
        const float Hold = .7f, Bars = 62;
        /// Trwajacy film albo null. Stan dla testu
        public static LossFilm Now { get; private set; } public LossShot shot { get; private set; } public float t { get; private set; } public bool Ready { get; private set; } public Camera Eye => cam; public bool Won { get; private set; }
        /// Tylko dla testu: film wywolany poza noca jest filmem wygranej
        public static bool Test { get; set; }
        /// Ile kwestii i efektow zagralo w ostatnim filmie. Dla testu
        public static int Heard { get; private set; } public static int Played { get; private set; }
        /// Ile klatek mial ostatni film i w ilu z nich obraz stal w miejscu, bo zegar nie poszedl do przodu. Dla testu
        public static int Frames { get; private set; } public static int Still { get; private set; }

        Game g; Action done; Player pl; Lobby lobby; Camera real, cam; Miner sleeper, hatter; LossSleeper lying; readonly Miner[] men = new Miner[LossPlan.Men]; readonly LossWalker[] walkers = new LossWalker[LossPlan.Men]; readonly List<Transform> helmets = new List<Transform>(); readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>(); GameObject gun, flash, rain; Mesh fall; Vector3[] fallAt; Color[] fallCol; readonly List<GameObject> puddles = new List<GameObject>(); readonly List<GameObject> drops = new List<GameObject>(), stains = new List<GameObject>(); Texture2D splat; readonly GameObject[] lids = new GameObject[2];
        readonly List<Lamp> mine = new List<Lamp>(), out_ = new List<Lamp>(); readonly List<Renderer> veiled = new List<Renderer>(), all = new List<Renderer>(); AudioSource voice, ear, clock, hum, pour, patter, far; AudioClip[] boots; int step; AudioClip[] says, hits; LossPlan.Cue[] lines; LossPlan.Hit[] effects; LossPlan.Bulb[] bulbs; MinerFace mask; readonly MinerFace[] masks = new MinerFace[LossPlan.Men]; int cue, hit, talk = -1; float said, age, held, from = -1, leaveAt = -1; bool ended, night, first = true, lamp, spill; int target, paid;
        // film wygranej: gornicy (pierwszy to spiacy), tancerze razem z ludzmi szefa, choragiewka, konfetti i tort
        readonly List<Miner> guests = new List<Miner>(); readonly List<MinerFace> smiles = new List<MinerFace>(); readonly List<WinDancer> dance = new List<WinDancer>(); readonly List<Renderer> caps = new List<Renderer>(); readonly List<GameObject> hats = new List<GameObject>(); GameObject cloth, rod, paper, cake; Mesh sheet; Vector3[] sheetAt, sheetUp; int crew = 1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() { Now = null; Heard = Played = 0; Test = false; Game.Loss = Play; }
        /// done oddaje ta maszyne grze i jest wolane najwyzej raz
        public static void Play(Game g, Action done)
        {
            var n = GameServices.Night; bool real = n != null && (n.Part == NightPart.Loss || n.Part == NightPart.Win);
            // testy innych rzeczy skracaja noc do kilku sekund: na film nie ma tam czasu
            // zawsze przed nowym filmem: poprzedni oddaje graczowi kamere
            ShortFilm.Close(); if (n != null && n.Part == NightPart.Short) { ShortFilm.Play(g, done); return; }
            if (n != null && n.Part == NightPart.Paid) { PaidFilm.Play(g, done); return; }
            if (Now || g.world || !g.lobby || real && n.LossSeconds < LossPlan.Seconds * .5f) { done(); return; }
            var x = new GameObject("Film przegranej").AddComponent<LossFilm>(); Now = x; x.g = g; x.done = done; x.pl = g.player; x.lobby = g.lobby; x.night = real; x.Won = real ? n.Part == NightPart.Win : Test; x.crew = Crew; Heard = Played = Frames = Still = 0; x.transform.SetParent(g.lobby.transform, false); var q = GameServices.Quota; if (q != null) { x.target = q.Target; x.paid = q.Earned; } x.Begin();
        }

        // ---------- przygotowanie ----------
        /// Wlasna kamera, tak jak intro w grze sieciowej
        void Begin()
        {
            real = pl.cam; lamp = pl.lamp.enabled; spill = pl.spill.enabled; pl.lamp.enabled = pl.spill.enabled = false; var c = new GameObject("Kamera filmu") { tag = "MainCamera" }.AddComponent<Camera>(); c.CopyFrom(real); c.layerCullDistances = real.layerCullDistances; c.transform.SetParent(transform, false); c.nearClipPlane = .03f; var d = c.GetUniversalAdditionalCameraData(); d.renderPostProcessing = true; d.requiresDepthTexture = true; real.enabled = false; pl.cam = cam = c; Gfx.Watch(c);
            RenderPipelineManager.beginCameraRendering += Veil; RenderPipelineManager.endCameraRendering += Unveil;
        }
        void Veil(ScriptableRenderContext x, Camera c)
        {
            if (c != cam) return; Hide(pl.transform); foreach (var p in PlayerRegistry.All) if (p != null && p.Body) Hide(p.Body);
        }
        void Hide(Transform body) { body.GetComponentsInChildren(true, all); foreach (var r in all) if (!r.forceRenderingOff) { r.forceRenderingOff = true; veiled.Add(r); } }
        void Unveil(ScriptableRenderContext x, Camera c) { if (veiled.Count == 0) return; foreach (var r in veiled) if (r) r.forceRenderingOff = false; veiled.Clear(); }

        IEnumerator Start()
        {
            // kazda postac w osobnej klatce, pod czernia z poczatku filmu
            Sounds(); Lights(); yield return null;
            sleeper = Miner.Create("Spiacy", transform); if (!sleeper) { Finish(); yield break; } sleeper.SetBigHead(false); Rest(sleeper); Place(sleeper.transform, LossPlan.Bed, LossPlan.BedAhead, LossPlan.BedUp); Lids(sleeper, lids, made); lying = new LossSleeper(sleeper); mask = new MinerFace(sleeper); mask.Tick(FaceMood.Calm, 0, 10); yield return null;
            for (int i = 0; i < men.Length; i++) { men[i] = Miner.Create("Czlowiek szefa " + (i + 1), transform); men[i].Apply(LossPlan.Looks[i]); Rest(men[i]); walkers[i] = new LossWalker(men[i], i); masks[i] = new MinerFace(men[i]); yield return null; }
            Gun(); Rain(); yield return null; if (Won) { yield return Guests(); Ready = true; yield break; }
            Blood(); hatter = Miner.Create("Kask", transform); hatter.Apply("Eyes_Angry,Mouth_Grumpy,,,Hat_MinerHelmet,,Top_Suit,,Bottom_TrackPants,Shoes_DressShoes,,,,;1F1A18;D9A07A;0||0"); hatter.transform.localPosition = new Vector3(0, -40, 0); foreach (var r in hatter.parts) r.forceRenderingOff = true; yield return null; yield return null;
            Helmets(); Ready = true;
        }
        /// Impreza: pozostali gornicy w swoich ubraniach, czapeczki, choragiewka, konfetti i tort
        IEnumerator Guests()
        {
            guests.Add(sleeper); smiles.Add(mask);
            foreach (var o in PlayerRegistry.All)
            {
                if (guests.Count >= crew) break; var body = o.Body ? o.Body.GetComponentInChildren<Miner>(true) : null; if (!body || GameServices.LocalBody != null && o.Body == GameServices.LocalBody.Root) continue;
                var m = Miner.Create("Gosc " + guests.Count, transform); m.Apply(body.Code); m.SetBigHead(false); Rest(m); guests.Add(m); smiles.Add(new MinerFace(m)); yield return null;
            }
            crew = guests.Count; for (int i = 0; i < men.Length + crew; i++) { bool boss = i < men.Length; int k = boss ? i : i - men.Length; var m = boss ? men[k] : guests[k]; dance.Add(new WinDancer(m, WinPlan.Late(boss, k), WinPlan.Big(boss))); hats.Add(Hat(m, i)); }
            cloth = Solid("Choragiewka", new List<LossPlan.Block>(WinPlan.Cloth), null, transform); rod = Solid("Drazek", new List<LossPlan.Block> { new LossPlan.Block { p = new Vector3(0, 0, .5f), size = new Vector3(.007f, .007f, 1), c = new Color(.55f, .38f, .20f) } }, null, transform); cake = Solid("Tort", null, WinPlan.Sweet, transform); cake.transform.localPosition = WinPlan.Cake; Quiet(cloth); Quiet(rod); Show(cloth, false); Show(rod, false); Show(cake, false); Sheet();
        }
        /// Kilka bryl w jednej siatce, kazda w swoim kolorze
        GameObject Solid(string name, List<LossPlan.Block> blocks, WinPlan.Ring[] rings, Transform parent)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var uv = new List<Vector2>(); var id = new List<int>();
            if (blocks != null) foreach (var b in blocks) { var m = Cube(b.size); int o = v.Count; var q = Quaternion.Euler(b.tilt, 0, 0); foreach (var x in m.vertices) v.Add(b.p + q * x); foreach (var x in m.normals) n.Add(q * x); foreach (var x in m.triangles) id.Add(o + x); Destroy(m); Dye(c, uv, v.Count, b.c, 0); }
            if (rings != null) foreach (var b in rings)
            {
                // kazda scianka ma wlasne wierzcholki, wiec bryla jest kanciasta jak reszta swiata
                const int N = 14; for (int i = 0; i < N; i++)
                {
                    float a0 = i * 2 * Mathf.PI / N, a1 = (i + 1) * 2 * Mathf.PI / N; var d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)); var d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)); var up = Vector3.up * b.tall; var side = ((d0 + d1).normalized * b.tall + Vector3.up * (b.low - b.high)).normalized; int o = v.Count;
                    v.Add(b.p + d0 * b.low); v.Add(b.p + d1 * b.low); v.Add(b.p + up + d0 * b.high); v.Add(b.p + up + d1 * b.high); for (int k = 0; k < 4; k++) n.Add(side); id.AddRange(new[] { o, o + 2, o + 1, o + 1, o + 2, o + 3 }); if (b.high <= 0) continue; v.Add(b.p + up); v.Add(b.p + up + d0 * b.high); v.Add(b.p + up + d1 * b.high); for (int k = 0; k < 3; k++) n.Add(Vector3.up); id.AddRange(new[] { o + 4, o + 6, o + 5 });
                }
                Dye(c, uv, v.Count, b.c, b.glow);
            }
            var all_ = new Mesh { name = name }; all_.SetVertices(v); all_.SetNormals(n); all_.SetTriangles(id, 0); all_.RecalculateBounds(); var made_ = Put(name, all_, Color.white, parent); all_.SetColors(c); all_.SetUVs(0, uv); return made_;
        }
        static void Dye(List<Color> c, List<Vector2> uv, int to, Color k, float glow) { k = k.linear; k.a = 0; while (c.Count < to) { c.Add(k); uv.Add(new Vector2(glow, 0)); } }
        /// Czapeczka prosto na glowie: kask i kaszkiet na czas imprezy znikaja, a brzeg czapeczki lezy na wlosach dookola, wiec kok chowa sie w srodku. Irokez przebija papier, dlatego tez znika
        /// Mierzona w ukladzie kosci glowy z pliku modelu, wiec nie zalezy od pozy, w ktorej postac teraz stoi
        GameObject Hat(Miner m, int i)
        {
            var head = m.pose.head; var rest = Quaternion.identity; float size = head.lossyScale.x / m.transform.lossyScale.x; var rim = new float[WinPlan.Rim]; foreach (var r in m.parts)
            {
                if (!r.gameObject.activeInHierarchy) continue; if (r.name.StartsWith("Hat_", StringComparison.Ordinal) || r.name == "Hair_Mohawk") { caps.Add(r); continue; }
                if (!r.name.StartsWith("Hair_", StringComparison.Ordinal) && r.name != "Body_Head") continue; int k = Array.IndexOf(r.bones, head); if (k < 0) continue;
                var bind = r.sharedMesh.bindposes[k]; rest = (m.transform.worldToLocalMatrix * r.transform.localToWorldMatrix * bind.inverse).rotation; var v = r.sharedMesh.vertices; for (int j = 0; j < v.Length; j++) v[j] = rest * bind.MultiplyPoint3x4(v[j]) * size; WinPlan.Feel(v, r.sharedMesh.triangles, rim);
            }
            float top = WinPlan.Seat(rim); if (top <= 0) Debug.LogError("CaveTest: nie widac czubka glowy, czapeczka zostaje na ziemi"); var o = Solid("Czapeczka", null, WinPlan.Hat(i), m.transform); var up = Quaternion.Inverse(rest); o.transform.position = head.TransformPoint(up * new Vector3(0, top, 0) / size); o.transform.rotation = head.rotation * up * Quaternion.Euler(0, 0, WinPlan.Tip(i)); o.transform.SetParent(head, true); Show(o, false); return o;
        }
        void Sheet()
        {
            // kartka jest widoczna z obu stron, wiec kazda ma dwie strony z wlasnym swiatlem
            int n = WinPlan.Papers; sheetAt = new Vector3[n * 8]; sheetUp = new Vector3[n * 8]; var c = new List<Color>(); var uv = new List<Vector2>(); var id = new List<int>(); for (int i = 0; i < n; i++) { int o = i * 8; id.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3, o + 4, o + 6, o + 5, o + 4, o + 7, o + 6 }); Dye(c, uv, o + 8, WinPlan.Bright[i % WinPlan.Bright.Length], .06f); }
            sheet = new Mesh { name = "Konfetti" }; sheet.MarkDynamic(); sheet.vertices = sheetAt; sheet.SetTriangles(id, 0); paper = Put("Konfetti", sheet, Color.white, transform); sheet.SetColors(c); sheet.SetUVs(0, uv); sheet.bounds = new Bounds(new Vector3(27.5f, 6, 4), new Vector3(12, 8, 12)); Quiet(paper); Show(paper, false);
        }
        void Throw()
        {
            for (int i = 0; i < WinPlan.Papers; i++) { Vector3 p, a, b; WinPlan.Confetti(i, shot, t, out p, out a, out b); int o = i * 8; var u = Vector3.Cross(b, a).normalized; sheetAt[o] = sheetAt[o + 4] = p - a - b; sheetAt[o + 1] = sheetAt[o + 5] = p - a + b; sheetAt[o + 2] = sheetAt[o + 6] = p + a + b; sheetAt[o + 3] = sheetAt[o + 7] = p + a - b; for (int k = 0; k < 4; k++) { sheetUp[o + k] = u; sheetUp[o + 4 + k] = -u; } }
            sheet.vertices = sheetAt; sheet.normals = sheetUp;
        }
        internal static void Rest(Miner m) { foreach (var r in m.parts) r.updateWhenOffscreen = true; }
        internal static void Place(Transform a, Vector3 p, Vector3 ahead, Vector3 up) { a.localPosition = p; a.localRotation = Quaternion.LookRotation(ahead, up); }
        T Keep<T>(T x) where T : UnityEngine.Object { made.Add(x); return x; }
        /// Siatka w kolorze: ten sam shader co pokoj szefa, kolor w wierzcholkach
        GameObject Put(string n, Mesh m, Color c, Transform parent, float glow = 0, float smooth = 0) { return Put(made, n, m, c, parent, glow, smooth); }
        /// made = co skasowac po filmie
        internal static GameObject Put(List<UnityEngine.Object> made, string n, Mesh m, Color c, Transform parent, float glow = 0, float smooth = 0)
        {
            var col = new Color[m.vertexCount]; var uv = new Vector2[m.vertexCount]; c = c.linear; c.a = 0; for (int i = 0; i < col.Length; i++) { col[i] = c; uv[i] = new Vector2(glow, smooth); } m.colors = col; m.uv = uv; var mat = Props.New("Boss", null); made.Add(mat); made.Add(m); mat.SetFloat("_FloorY", BossRoom.Floor);
            var o = new GameObject(n); o.transform.SetParent(parent, false); o.AddComponent<MeshFilter>().sharedMesh = m; o.AddComponent<MeshRenderer>().sharedMaterial = mat; return o;
        }
        /// Zamkniete powieki spiacego: dwie skorupki na galkach oczu, przypiete do glowy
        internal static void Lids(Miner sleeper, GameObject[] lids, List<UnityEngine.Object> made)
        {
            const int N = 14, M = 8; var skin = sleeper.SkinColor * .95f; skin.a = 1;
            for (int s = 0; s < 2; s++)
            {
                var v = new Vector3[(N + 1) * (M + 1)]; var no = new Vector3[v.Length]; var id = new List<int>(); var z = LossPlan.LidSize;
                for (int i = 0; i <= N; i++) for (int k = 0; k <= M; k++) { float a = i * 2 * Mathf.PI / N, b = k * Mathf.PI / M; var q = new Vector3(Mathf.Cos(a) * Mathf.Sin(b), Mathf.Cos(b), Mathf.Sin(a) * Mathf.Sin(b)); v[i * (M + 1) + k] = Vector3.Scale(q, z); no[i * (M + 1) + k] = new Vector3(q.x / z.x, q.y / z.y, q.z / z.z).normalized; }
                for (int i = 0; i < N; i++) for (int k = 0; k < M; k++) { int a = i * (M + 1) + k, b = a + M + 1; Tri(id, v, no, a, b, a + 1); Tri(id, v, no, b, b + 1, a + 1); }
                var m = new Mesh { name = "Powieka", vertices = v, normals = no, triangles = id.ToArray() }; m.RecalculateBounds(); var o = lids[s] = Put(made, "Powieka", m, skin, sleeper.transform);
                // animacja jeszcze nie ruszyla, postac jest w pozie z pliku: glowa prosto
                var at = LossPlan.Lid; if (s == 1) at.x = -at.x; o.transform.localPosition = at; o.transform.localRotation = Quaternion.identity; o.transform.SetParent(sleeper.pose.head, true);
            }
        }
        static void Tri(List<int> to, Vector3[] v, Vector3[] n, int a, int b, int c) { bool flip = Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), n[a] + n[b] + n[c]) < 0; to.Add(a); to.Add(flip ? c : b); to.Add(flip ? b : c); }
        /// Pistolet z klockow i blysk z lufy: gwiazda, ktora sama swieci
        void Gun()
        {
            gun = new GameObject("Pistolet"); gun.transform.SetParent(transform, false); gun.transform.localScale = Vector3.one * LossPlan.GunSize; foreach (var b in LossPlan.Gun) { var o = Put("Klocek", Cube(b.size), b.c, gun.transform, 0, b.c.maxColorComponent > 0 ? .55f : 0); o.transform.localPosition = b.p; o.transform.localRotation = Quaternion.Euler(b.tilt, 0, 0); }
            const int N = 9; var v = new Vector3[N * 2 + 1]; var no = new Vector3[v.Length]; var id = new List<int>(); no[0] = Vector3.forward; for (int i = 0; i < N * 2; i++) { float a = i * Mathf.PI / N, r = i % 2 == 0 ? .10f + .09f * LossPlan.Chance(i, 5) : .045f; v[i + 1] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0); no[i + 1] = Vector3.forward; }
            for (int i = 0; i < N * 2; i++) Tri(id, v, no, 0, i + 1, (i + 1) % (N * 2) + 1); var m = new Mesh { name = "Blysk", vertices = v, normals = no, triangles = id.ToArray() }; m.RecalculateBounds(); flash = Put("Blysk", m, new Color(1, .86f, .55f), transform, 7); Quiet(flash); Show(gun, false); Show(flash, false);
        }
        static void Quiet(GameObject o) { o.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off; }
        internal static Mesh Cube(Vector3 z)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var id = new List<int>(); for (int a = 0; a < 3; a++) for (int s = -1; s <= 1; s += 2)
            {
                Vector3 d = Vector3.zero, e = Vector3.zero, f = Vector3.zero; d[a] = s * .5f; e[(a + 1) % 3] = .5f; f[(a + 2) % 3] = .5f; int o = v.Count; foreach (var q in new[] { d - e - f, d + e - f, d + e + f, d - e + f }) { v.Add(Vector3.Scale(q, z)); n.Add(d * 2); } var w = v.ToArray(); var u = n.ToArray(); Tri(id, w, u, o, o + 1, o + 2); Tri(id, w, u, o, o + 2, o + 3);
            }
            var m = new Mesh { name = "Klocek" }; m.SetVertices(v); m.SetNormals(n); m.SetTriangles(id, 0); m.RecalculateBounds(); return m;
        }
        /// Krople w powietrzu, plamy na lozku i scianie oraz krople na obrazie
        void Blood()
        {
            for (int i = 0; i < LossPlan.Drops; i++) { var o = Put("Kropla", Cube(Vector3.one), LossPlan.Blood, transform, 0, .2f); o.transform.localRotation = Quaternion.Euler(360 * LossPlan.Chance(i, 6), 360 * LossPlan.Chance(i, 7), 0); Quiet(o); Show(o, false); drops.Add(o); }
            for (int k = 0; k < LossPlan.Stains.Length; k++)
            {
                var s = LossPlan.Stains[k]; var o = Put("Plama", Patch(k, s.r), LossPlan.Blood * .8f, transform, 0, .25f); o.transform.localPosition = s.p; o.transform.localRotation = Quaternion.FromToRotation(Vector3.up, s.n); Quiet(o); Show(o, false); stains.Add(o);
            }
            const int W = 384, H = 216; var px = new Color32[W * H]; for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 0);
            for (int i = 0; i < 46; i++)
            {
                // wiecej przy brzegach, zeby srodek byl czytelny. Duze maja zaciek w dol (y tekstury rosnie do gory)
                float a = 2 * Mathf.PI * LossPlan.Chance(i, 10), far = .55f + .5f * LossPlan.Chance(i, 11), x = (.5f + .5f * far * Mathf.Cos(a)) * W, y = (.5f + .5f * far * Mathf.Sin(a)) * H, r = 1.5f + 15 * Mathf.Pow(LossPlan.Chance(i, 12), 4), run = r > 5 ? r * (1 + 3 * LossPlan.Chance(i, 13)) : 0; int x0 = Mathf.Max(0, (int)(x - r - 1)), x1 = Mathf.Min(W - 1, (int)(x + r + 1)), y0 = Mathf.Max(0, (int)(y - r - run - 1)), y1 = Mathf.Min(H - 1, (int)(y + r + 1));
                for (int q = y0; q <= y1; q++) for (int p = x0; p <= x1; p++) { float dx = p - x, dy = q - y, d = r - Mathf.Sqrt(dx * dx + dy * dy); if (run > 0 && dy < 0 && -dy < run) d = Mathf.Max(d, r * .28f - Mathf.Abs(dx)); byte e = (byte)(255 * Mathf.Clamp01(d * .8f)); if (e > px[q * W + p].a) px[q * W + p].a = e; }
            }
            splat = Keep(new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp }); splat.SetPixels32(px); splat.Apply();
        }
        /// Deszcz: jedna siatka smug i rozpryskow, ukladana co klatke, oraz kaluze, w ktorych odbija sie lampa
        void Rain()
        {
            for (int k = 0; k < LossPlan.Puddles.Length; k++) { var q = LossPlan.Puddles[k]; var o = Put("Kaluza", Patch(k + 60, q.w), new Color(.075f, .085f, .095f), transform, 0, .92f); o.transform.localPosition = new Vector3(q.x, q.y, q.z); o.transform.localRotation = Quaternion.Euler(0, 71 * k, 0); o.transform.localScale = new Vector3(.75f, 1, 1.25f); Quiet(o); Show(o, false); puddles.Add(o); }
            int n = LossPlan.Rain + LossPlan.Splashes * 2; fallAt = new Vector3[n * 4]; fallCol = new Color[n * 4]; var uv = new Vector2[n * 4]; var id = new int[n * 6];
            for (int i = 0; i < n; i++) { int v = i * 4, x = i * 6; uv[v + 1] = Vector2.right; uv[v + 2] = Vector2.up; uv[v + 3] = Vector2.one; id[x] = v; id[x + 1] = v + 2; id[x + 2] = v + 1; id[x + 3] = v + 1; id[x + 4] = v + 2; id[x + 5] = v + 3; }
            fall = Keep(new Mesh { name = "Deszcz" }); fall.MarkDynamic(); fall.vertices = fallAt; fall.colors = fallCol; fall.uv = uv; fall.triangles = id; fall.bounds = new Bounds(new Vector3(19, 6, -2), new Vector3(16, 14, 24));
            var m = Keep(Props.New("Smoke", Props.water)); m.SetFloat("_Self", .22f); m.SetFloat("_Rag", 0); m.SetFloat("_Soft", 9); m.SetFloat("_Gain", 1.3f); rain = new GameObject("Deszcz"); rain.transform.SetParent(transform, false); rain.AddComponent<MeshFilter>().sharedMesh = fall; rain.AddComponent<MeshRenderer>().sharedMaterial = m; Quiet(rain); Show(rain, false);
        }
        /// Kazda smuga stoi bokiem do kamery eye (uklad lobby)
        void Pour(Vector3 eye)
        {
            for (int i = 0; i < LossPlan.Rain; i++) { Vector3 a, b; float k; LossPlan.Streak(i, age, out a, out b, out k); Quad(i, a, b, Vector3.Cross(b - a, eye - b).normalized * .006f, .42f * k); }
            // rozprysk to dwie kropelki odskakujace na boki
            for (int i = 0; i < LossPlan.Splashes * 2; i++) { Vector3 a, b; float k; LossPlan.Spray(i, age, out a, out b, out k); Quad(LossPlan.Rain + i, a, b, Vector3.Cross(b - a, eye - b).normalized * .004f, .6f * k); }
            fall.vertices = fallAt; fall.colors = fallCol;
        }
        void Quad(int i, Vector3 a, Vector3 b, Vector3 side, float alpha) { int v = i * 4; if (alpha <= 0) side = Vector3.zero; fallAt[v] = a - side; fallAt[v + 1] = a + side; fallAt[v + 2] = b - side; fallAt[v + 3] = b + side; var c = new Color(.62f, .72f, .80f, alpha); for (int k = 0; k < 4; k++) fallCol[v + k] = c; }
        /// Plaska plama z poszarpanym brzegiem
        static Mesh Patch(int k, float size)
        {
            const int N = 22; var v = new Vector3[N + 1]; var n = new Vector3[N + 1]; var id = new List<int>(); n[0] = Vector3.up; for (int i = 0; i < N; i++) { float a = i * 2 * Mathf.PI / N, r = size * Ragged(k, i); v[i + 1] = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r); n[i + 1] = Vector3.up; }
            for (int i = 0; i < N; i++) Tri(id, v, n, 0, i + 1, (i + 1) % N + 1); var m = new Mesh { name = "Plama", vertices = v, normals = n, triangles = id.ToArray() }; m.RecalculateBounds(); return m;
        }
        /// Poszarpany brzeg plamy
        static float Ragged(int k, int i) { float c = LossPlan.Chance(k * 31 + i, 8); return .62f + .26f * LossPlan.Chance(k * 31 + i / 2, 9) + (c > .78f ? .45f * c : 0); }
        static int Crew { get { return Mathf.Clamp(PlayerRegistry.All.Count, 1, 4); } }
        /// Tyle kaskow na lozku, ilu bylo gornikow
        void Helmets()
        {
            SkinnedMeshRenderer hat = null; foreach (var r in hatter.parts) if (r.name == "Hat_MinerHelmet") hat = r; if (!hat) { Debug.LogError("CaveTest: brak kasku w modelu gornika"); return; }
            var raw = new Mesh(); hat.BakeMesh(raw, true); var to = hatter.transform.worldToLocalMatrix * hat.transform.localToWorldMatrix; var v = raw.vertices; var n = raw.normals; for (int i = 0; i < v.Length; i++) { v[i] = to.MultiplyPoint3x4(v[i]); n[i] = to.MultiplyVector(n[i]).normalized; } raw.vertices = v; raw.normals = n; raw.RecalculateBounds(); var c = raw.bounds.center; c.y = raw.bounds.min.y; for (int i = 0; i < v.Length; i++) v[i] -= c; raw.vertices = v; raw.RecalculateBounds(); Keep(raw);
            int crew = Crew; for (int i = 0; i < crew; i++)
            {
                var o = new GameObject("Kask po gorniku " + (i + 1)); o.transform.SetParent(transform, false); o.AddComponent<MeshFilter>().sharedMesh = raw; o.AddComponent<MeshRenderer>().sharedMaterials = hat.sharedMaterials; float x = i - (crew - 1) / 2f; Place(o.transform, LossPlan.Row + new Vector3(x * LossPlan.RowStep, 0, i % 2 == 0 ? -.05f : .05f), new Vector3(.2f * x, 0, -1), Vector3.up); o.transform.localScale = Vector3.one * LossPlan.HelmetSize; helmets.Add(o.transform);
            }
        }
        /// Lampy ujec sa dla gry zwyklymi lampami lobby, a te w kwaterze gasna na czas nocy
        void Lights()
        {
            bulbs = Won ? WinPlan.Lamps : LossPlan.Lamps; foreach (var b in bulbs)
            {
                var l = new GameObject("Swiatlo filmu").AddComponent<Light>(); l.transform.SetParent(transform, false); l.transform.localPosition = b.p; l.type = LightType.Point; l.color = b.c; l.intensity = b.i; l.range = b.range; l.shadows = LightShadows.None; l.shadowBias = .04f; l.shadowNormalBias = .3f; l.enabled = false;
                var a = new Lamp { l = l, i = b.i, p = l.transform.position, glow = 0, power = false, on = false }; mine.Add(a); lobby.look.lamps.Add(a);
            }
            foreach (var a in lobby.look.lamps) if (a.on && !mine.Contains(a) && Quarters.At(lobby.transform.InverseTransformPoint(a.p)) == 0) { a.on = false; out_.Add(a); }
        }
        void Sounds()
        {
            voice = Source(false); ear = Source(false); clock = Source(true); hum = Source(true); pour = Source(true); patter = Source(true); pour.clip = Load("Loss/fx_rain"); patter.clip = Load("Loss/fx_rain_in");
            var back = new GameObject("Kroki z tylu"); back.transform.SetParent(transform, false); far = back.AddComponent<AudioSource>(); far.spatialBlend = 0; far.playOnAwake = false; back.AddComponent<AudioLowPassFilter>().cutoffFrequency = 900; boots = new AudioClip[LossPlan.Boots]; for (int i = 0; i < boots.Length; i++) boots[i] = Load("Loss/fx_boot_" + (i + 1));
            clock.clip = Load("Intro/fx_clock"); hum.clip = Load("Intro/fx_dark");
            lines = Won ? WinPlan.Voice : LossPlan.Lines(Crew); effects = Won ? WinPlan.Sounds : LossPlan.Sounds; says = new AudioClip[lines.Length]; for (int i = 0; i < says.Length; i++) says[i] = Load("Loss/" + lines[i].clip); hits = new AudioClip[effects.Length]; for (int i = 0; i < hits.Length; i++) hits[i] = Load(WinPlan.File(effects[i].clip));
        }
        AudioSource Source(bool loop) { var a = gameObject.AddComponent<AudioSource>(); a.spatialBlend = 0; a.playOnAwake = false; a.loop = loop; a.volume = 0; return a; }
        internal static AudioClip Load(string n) { var c = Resources.Load<AudioClip>("CaveTest/" + n); if (!c) Debug.LogError("CaveTest: brak nagrania " + n + " (git lfs pull?)"); return c; }

        // ---------- przebieg ----------
        /// Ktory to film dla Cutscenes i ile trwa
        string Film { get { return Won ? Cutscenes.Win : Cutscenes.Loss; } } float Total { get { return LossPlan.Seconds + (Won ? WinPlan.More : 0); } }
        bool Free { get { return Cutscenes.Seen(Film); } }
        /// Pomija reszte filmu (spacja, test)
        public void Skip() { if (leaveAt < 0) leaveAt = 0; }
        /// Ludzie szefa musza stac na miejscu, zanim Miner ulozy im poze w LateUpdate
        void Update()
        {
            if (ended || !Ready) return; var n = GameServices.Night; if (night && n == null) return; LossShot s; float now; if (!LossPlan.At(night ? n.LossAge : age + Time.deltaTime, out s, out now, Won ? WinPlan.More : 0)) return; for (int i = 0; i < men.Length; i++) { walkers[i].Tick(s, now, Time.deltaTime); if (walkers[i].Boot() && leaveAt < 0) Boot(i); }
            if (Won && WinPlan.Party(s)) Gather();
        }
        /// Ciezkie, mokre buty: ten na przedzie glosno, dwaj za nim cicho i glucho
        void Boot(int i) { var c = boots[(step++ * 2 + i) % boots.Length]; if (c) (i == 0 ? ear : far).PlayOneShot(c, LossPlan.Step(i, (men[i].transform.position - cam.transform.position).magnitude) * (Speaks ? .6f : 1) * Options.Effects); }
        /// Lektor mowi: reszta jest ciszej
        bool Speaks { get { return talk >= 0 && said < lines[talk].length; } }
        void LateUpdate()
        {
            if (ended) return; float dt = Time.deltaTime; var n = GameServices.Night;
            // host skonczyl noc, swiat sie zmienil albo gra odebrala nam ekran
            if (night && (n == null || n.Part != NightPart.Loss && n.Part != NightPart.Win) || g.world || !g.cut) { Finish(); return; }
            float was = age; age = night ? n.LossAge : age + dt; Frames++; if (age <= was) Still++; LossShot s; float now; bool on = LossPlan.At(age, out s, out now, Won ? WinPlan.More : 0); /* obejrzany: od pierwszego ujecia do ostatniej sekundy (sam koniec moze uciac host) */ if (Ready && from < 0) from = age; if (from >= 0 && from < LossPlan.Start((LossShot)1) && leaveAt < 0 && age > Total - 1) Cutscenes.Done(Film); if (!on) { Finish(); return; } bool fresh = first || s != shot; first = false; shot = s; t = now;
            held = Inp.Jump ? held + dt : 0; if (held > Hold && Free) Skip(); if (leaveAt >= 0) { leaveAt += dt; if (leaveAt > .45f) { Finish(); return; } }
            Listen(dt); if (!Ready) return; Shoot(); Faces(dt); if (fresh) lobby.look.Tick(cam.transform.position, true);
        }
        void Listen(float dt)
        {
            float open = leaveAt < 0 ? 1 : 1 - Mathf.Clamp01(leaveAt / .35f); if (talk >= 0) said += dt; bool early = age < LossPlan.Lead;
            // spozniona maszyna (doczytuje modele) opuszcza to, co juz minelo
            while (!early && cue < says.Length && LossPlan.Start(lines[cue].shot) + lines[cue].at <= age) { if (age - LossPlan.Start(lines[cue].shot) - lines[cue].at < .5f) { talk = cue; said = 0; voice.Stop(); if (says[cue]) { voice.clip = says[cue]; voice.Play(); Heard++; } } cue++; }
            while (!early && hit < hits.Length && LossPlan.Start(effects[hit].shot) + effects[hit].at <= age) { if (age - LossPlan.Start(effects[hit].shot) - effects[hit].at < .3f && hits[hit]) { ear.PlayOneShot(hits[hit], effects[hit].loud * Options.Effects); Played++; } hit++; }
            bool speaks = Speaks; float under = speaks ? .5f : 1; voice.volume = Options.Effects * open; ear.volume = far.volume = open; /* muzyka z imprezy gra dalej pod lektorem, tylko ciszej */ if (Won && WinPlan.Party(shot)) ear.volume *= speaks && t < WinPlan.Hush ? .32f : 1; Bed(clock, early ? 0 : (Won ? WinPlan.Clock(shot, t) : LossPlan.Clock(shot, t)) * under * open, dt); Bed(hum, early ? 0 : (Won ? WinPlan.Hum(shot, t) : LossPlan.Hum(shot, t)) * under * open, dt); float wet = speaks ? .7f : 1; Bed(pour, early ? 0 : LossPlan.Pour(shot, t) * wet * open, dt); Bed(patter, early ? 0 : (Won ? WinPlan.Patter(shot, t) : LossPlan.Patter(shot, t)) * wet * open, dt);
        }
        /// Strzal ucisza wszystko od razu, reszta zmienia sie lagodnie
        void Bed(AudioSource a, float to, float dt) { a.volume = Mathf.MoveTowards(a.volume, to * Options.Effects, dt * (to <= 0 && shot == LossShot.Gun ? 12 : 1.4f)); if (a.volume > 0 && !a.isPlaying && a.clip) a.Play(); else if (a.volume <= 0 && a.isPlaying) a.Stop(); }

        // ---------- kadr ----------
        static readonly Color Fog = new Color(.008f, .014f, .017f), Top = new Color(.050f, .072f, .082f), Low = new Color(.030f, .034f, .038f), DayTop = new Color(.15f, .14f, .12f), DayLow = new Color(.09f, .075f, .06f);
        void Shoot()
        {
            var v = Won ? WinPlan.Camera(shot, t, crew) : LossPlan.Camera(shot, t); cam.fieldOfView = v.fov; cam.transform.localPosition = v.p; cam.transform.localRotation = Quaternion.LookRotation(v.at - v.p) * Quaternion.Euler(0, 0, Won ? 0 : LossPlan.Roll(shot, t)); bool dark = Won ? WinPlan.Night(shot, t) : LossPlan.Night(shot), party = Won && WinPlan.Party(shot);
            Look.Air(Fog, dark ? Top : DayTop, dark ? Low : DayLow, .012f, new Color(.2f, .2f, .2f)); Shader.SetGlobalVector("_CaveAmbSide", Vector4.zero); cam.backgroundColor = Look.Back(Fog);
            for (int i = 0; i < mine.Count; i++) { mine[i].on = bulbs[i].shot == shot; mine[i].i = bulbs[i].i * (Won ? WinPlan.Shade(shot, t, i) : LossPlan.Shade(shot, t, i)); }
            // spiacy: w ujeciu Gun kamera jest w jego glowie, a rano go juz nie ma
            bool lies = shot != LossShot.Walk && shot < LossShot.Gun; Show(sleeper, lies || party); if (lies) lying.Pose(shot, t); bool shut = LossPlan.Shut(shot, t); foreach (var l in lids) Show(l, lies && shut);
            bool come = LossPlan.Crew(shot); for (int i = 0; i < men.Length; i++) { Show(men[i], come || party); if (come) walkers[i].Look(shot); }
            if (Won) Celebrate(party, v.p);
            var w = Won ? WinPlan.Pistol(shot, t) : LossPlan.Pistol(shot, t); Show(gun, w.on); float bang = Won ? 0 : LossPlan.Flash(shot, t); Show(flash, bang > 0); if (w.on)
            {
                Place(gun.transform, w.p, w.ahead, w.up); Vector3 r, l; var p = Won ? WinPlan.Hold(t, out r, out l) : LossPlan.Hold(t, out r, out l); var a = men[1].transform; p.right = a.InverseTransformPoint(transform.TransformPoint(r)); p.left = a.InverseTransformPoint(transform.TransformPoint(l)); p.palmR = a.InverseTransformDirection(transform.TransformDirection(p.palmR)); p.palmL = a.InverseTransformDirection(transform.TransformDirection(p.palmL)); IntroFilm.Act(men[1], p);
                if (bang > 0) { flash.transform.localPosition = LossPlan.Muzzle(t); flash.transform.localRotation = Quaternion.LookRotation(v.p - flash.transform.localPosition) * Quaternion.Euler(0, 0, t > LossPlan.Shot2 ? 40 : 0); flash.transform.localScale = Vector3.one * (.6f + .6f * bang); }
            }
            for (int i = 0; i < drops.Count; i++) { Vector3 q; float z; bool fly = LossPlan.Drop(i, shot, t, out q, out z); Show(drops[i], fly); if (fly) { drops[i].transform.localPosition = q; drops[i].transform.localScale = Vector3.one * z; } }
            bool pours = LossPlan.Wet(shot); Show(rain, pours); if (pours) Pour(v.p); foreach (var x in puddles) Show(x, pours);
            if (Won) return; foreach (var x in stains) Show(x, shot == LossShot.Helmets);
            foreach (var h in helmets) Show(h.gameObject, shot == LossShot.Helmets);
        }
        /// Choragiewka z lufy, konfetti i taniec
        void Celebrate(bool party, Vector3 eye)
        {
            float out__ = WinPlan.Flag(shot, t); Show(cloth, out__ > 0); Show(rod, out__ > 0); bool flies = party || out__ > 0; Show(paper, flies); if (flies) Throw(); Show(cake, party); foreach (var h in hats) Show(h, party);
            if (out__ > 0) { Quaternion q; var p = WinPlan.Banner(t, eye, out q); var ahead = WinPlan.Pistol(shot, t).ahead; cloth.transform.localPosition = p; cloth.transform.localRotation = q; cloth.transform.localScale = new Vector3(Mathf.Min(1, out__), out__, 1); float far_ = WinPlan.Rod * out__; Place(rod.transform, p - ahead * far_, ahead, Vector3.up); rod.transform.localScale = new Vector3(1, 1, far_); }
            for (int i = 1; i < guests.Count; i++) Show(guests[i], party); if (!party) return; foreach (var r in caps) r.forceRenderingOff = true; for (int i = 0; i < dance.Count; i++) dance[i].Pose(t);
        }
        /// Tancerze staja na swoich miejscach jeszcze przed animacja
        void Gather() { for (int i = 0; i < dance.Count; i++) { bool boss = i < men.Length; int k = boss ? i : i - men.Length; var m = boss ? men[k] : guests[k]; Place(m.transform, WinPlan.Spot(boss, k, crew), WinPlan.Ahead(boss, k, crew), Vector3.up); m.Play("Idle"); } }
        /// Miny, te same co u graczy w grze. Spiacy ma zamkniete oczy pod powiekami z Lids, wiec jego twarz rusza sie dopiero po przebudzeniu
        void Faces(float dt)
        {
            if (Won && WinPlan.Party(shot)) { foreach (var f in smiles) f.Tick(WinPlan.Mood(shot, t), 0, dt); foreach (var f in masks) f.Tick(FaceMood.Calm, 0, dt); return; }
            if (!LossPlan.Shut(shot, t)) mask.Tick(LossPlan.Mood(shot, t), 0, dt); if (!LossPlan.Crew(shot)) return;
            bool speaks = talk >= 0 && said < lines[talk].length && (lines[talk].shot == LossShot.Face || lines[talk].shot == LossShot.Gun); for (int i = 0; i < masks.Length; i++) masks[i].Tick(Won ? WinPlan.MenMood(shot, t, i) : LossPlan.MenMood(shot, t, i), speaks && i == LossPlan.Speaker ? .8f : 0, dt);
        }
        /// Postac chowamy bez wylaczania: po wlaczeniu Animator pokazalby przez klatke poze z pliku
        static void Show(Miner m, bool on) { foreach (var r in m.parts) r.forceRenderingOff = !on; }
        static void Show(GameObject o, bool on) { if (o.activeSelf != on) o.SetActive(on); }

        // ---------- koniec ----------
        void Finish() { if (ended) return; Restore(); var f = done; done = null; Destroy(gameObject); if (f != null) f(); }
        void Restore()
        {
            if (ended) return; ended = true; RenderPipelineManager.beginCameraRendering -= Veil; RenderPipelineManager.endCameraRendering -= Unveil; Unveil(default, null); if (lobby && lobby.look != null) { foreach (var a in mine) lobby.look.lamps.Remove(a); foreach (var a in out_) a.on = true; }
            if (pl) { pl.lamp.enabled = lamp; pl.spill.enabled = spill; if (pl.cam == cam && real) { real.enabled = true; pl.cam = real; Gfx.Watch(real); } } if (cam) cam.enabled = false; if (Now == this) Now = null;
            if (lobby && g && !g.world) { lobby.look.Apply(lobby.spec); if (real) { real.backgroundColor = Look.Back(lobby.spec.fog); lobby.look.Tick(real.transform.position, true); } }
        }
        void OnDisable() { Restore(); }
        void OnDestroy() { Restore(); foreach (var x in made) if (x) Destroy(x); }

        // ---------- ekran ----------
        GUIStyle say, small, head, sum; static readonly Color Red = new Color(1, .42f, .30f), Green = new Color(.45f, .95f, .50f);
        void OnGUI()
        {
            if (ended || Event.current.type != EventType.Repaint) return; float k = Screen.height / 900f, W = Screen.width / k; const float H = 900; var scale = Matrix4x4.Scale(new Vector3(k, k, 1)); GUI.matrix = scale;
            if (say == null) { var a = Resources.Load<Font>("CaveTest/MapFont"); var b = Resources.Load<Font>("CaveTest/MapTitle"); say = new GUIStyle(GUI.skin.label) { font = a, fontSize = 27, alignment = TextAnchor.MiddleCenter, wordWrap = false }; small = new GUIStyle(say) { fontSize = 17, alignment = TextAnchor.MiddleRight }; head = new GUIStyle(say) { font = b, fontSize = 96, clipping = TextClipping.Overflow }; sum = new GUIStyle(say) { fontSize = 30 }; }
            float dark = !Ready ? 1 : Mathf.Max(Won ? WinPlan.Dark(shot, t) : LossPlan.Dark(shot, t), leaveAt / .35f); if (Ready && leaveAt < 0 && !Won) Wound(W, H); if (dark > .003f) Box(new Rect(0, 0, W, H), new Color(0, 0, 0, Mathf.Clamp01(dark))); Box(new Rect(0, 0, W, Bars), Color.black); Box(new Rect(0, H - Bars, W, Bars), Color.black); if (leaveAt >= 0) return;
            float end = LossPlan.Length(LossShot.Helmets) + (Won ? WinPlan.More : 0); if (Ready && shot == LossShot.Helmets && t > LossPlan.Stamp)
            {
                // przybite jak pieczatka: najpierw duze, potem na swoim miejscu
                float q = t - LossPlan.Stamp, big = 1 + 1.4f * Mathf.Pow(1 - Mathf.Clamp01(q / .09f), 2), x = Mathf.Sin(q * 60) * 5 * Mathf.Exp(-q * 14), a = Mathf.Clamp01((end - t) / .5f); GUI.matrix = scale * Matrix4x4.TRS(new Vector3(W / 2 + x, Won ? WinPlan.High : 235, 0), Quaternion.Euler(0, 0, Won ? -2 : -4), new Vector3(big, big, 1) * (Won ? .8f : 1)); var c = Won ? Green : Red; string word = Won ? "DEBT PAID" : "GAME OVER"; c.a = a * (Won ? 1 - Mathf.Clamp01((t - WinPlan.Crash) / .15f) : 1); Put(new Rect(-500, -60, 1000, 120), word, head, c); float half = head.CalcSize(new GUIContent(word)).x / 2 + 30; foreach (float y in new[] { -66f, 60f }) Box(new Rect(-half, y, half * 2, 6), c); Box(new Rect(-half, -66, 6, 132), c); Box(new Rect(half - 6, -66, 6, 132), c); GUI.matrix = scale;
                if (Won) { float w = t - WinPlan.Bill; if (w > 0) { var d = Parlor.Cream; d.a *= a * Mathf.Clamp01(w / .3f); Put(new Rect(0, H - Bars - 112, W, 44), "New debt: $" + WinPlan.Price + " (cake)", sum, d); } }
                else if (q > .5f && target > 0) { var d = Parlor.Cream; d.a *= a * Mathf.Clamp01((q - .5f) / .3f); Put(new Rect(0, 330, W, 44), "Quota $" + target + ".  Paid $" + paid + ".", sum, d); }
            }
            if (talk >= 0 && said < lines[talk].length) Put(new Rect(0, H - Bars - 62, W, 44), lines[talk].text, say, Parlor.Cream);
            if (Ready && !(shot == LossShot.Helmets && t > LossPlan.Stamp) && !Free) { if (held > .15f) { /* gorny pas: na dolnym stoja napisy */ small.fontSize = 24; Put(new Rect(W - 630, 12, 600, 38), Cutscenes.Locked, small, Parlor.Cream); small.fontSize = 17; } }
            else if (Ready && !(shot == LossShot.Helmets && t > LossPlan.Stamp)) { Put(new Rect(W - 400, H - 50, 370, 30), "[Space] Hold to skip", small, Parlor.Faint); if (held > 0) Box(new Rect(W - 30 - 160 * Mathf.Clamp01(held / Hold), H - 18, 160 * Mathf.Clamp01(held / Hold), 3), Parlor.Amber); }
        }
        /// Postrzelony widzi na czerwono, a blysk na chwile oslepia
        void Wound(float W, float H)
        {
            float red = LossPlan.Red(shot, t), bang = LossPlan.Flash(shot, t); if (red > 0) Box(new Rect(0, 0, W, H), new Color(.55f, 0, .01f, red)); if (LossPlan.Splat(shot, t)) { GUI.color = new Color(.36f, .005f, .015f, .93f); GUI.DrawTexture(new Rect(0, 0, W, H), splat); GUI.color = Color.white; }
            if (bang > 0) Box(new Rect(0, 0, W, H), new Color(1, .93f, .78f, .55f * bang * bang));
        }
        internal static void Put(Rect r, string s, GUIStyle g, Color c) { GUI.color = new Color(0, 0, 0, .8f * c.a); GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), s, g); GUI.color = c; GUI.Label(r, s, g); GUI.color = Color.white; }
        internal static void Box(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
    }
}
