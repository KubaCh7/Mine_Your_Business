using System;
using System.Collections;
using System.Collections.Generic;
using MineYourBusiness.Player;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CaveTest
{
    /// Mieszkancy miasta w intro. W pliku intro.bytes ludzie sa z pudelek, wiec przy wczytaniu wycinamy ich z siatki, a na ich miejsca stawiamy postacie z gry (Miner).
    /// Kilka osob blisko kamery i przechodnie ruszaja sie naprawde, reszta to siatki wypieczone raz z tego samego modelu, zeby tlum nic nie kosztowal.
    public class IntroCrowd
    {
        /// Miejsce po czlowieku z pudelek: czesc sceny, w ktorej stal, punkt miedzy stopami i wzrost wzgledem zwyklego (1.8 m)
        struct Spot { public Transform parent; public Vector3 p; public float size, yaw; }
        const int Box = 24, Poses = 3;
        static readonly float[] Tall = { .84f, .60f, .30f, .09f };
        /// Kto mieszka w miescie: kod wygladu jak w garderobie. Bez Janusza, bo on siedzi w mieszkaniu
        static readonly string[] Looks =
        {
            "Eyes_Normal,Mouth_Smile,Hair_Long,,,,Top_Hoodie,,Bottom_Jeans,Shoes_WorkBoots,,,,;6B3A22;EAB28C;-0.6|Top_Hoodie=2F7F7A|0",
            "Eyes_Normal,Mouth_Grumpy,Hair_Short,Beard_Full,Hat_FlatCap,,Top_WorkJacket,,Bottom_Jeans,Shoes_WorkBoots,,,,;4A3222;D9A07A;0.3||0",
            "Eyes_Sleepy,Mouth_Smile,Hair_Bun,,,,Top_Flannel,,Bottom_TrackPants,Shoes_DressShoes,,,,Neck_Scarf;1F1A18;A06E4A;0|Top_Flannel=C98A2E|0",
            "Eyes_Normal,Mouth_Smile,Hair_Afro,,,,Top_TShirt,,Bottom_Shorts,Shoes_SocksSandals,,,,;1B1614;8A5A3C;-0.3|Top_TShirt=D8A23A|0",
            "Eyes_Angry,Mouth_Grumpy,,Beard_Braided,Hat_Beanie,,Top_WorkJacket,,Bottom_Overalls,Shoes_Wellies,Gloves_Work,,,;8A3F1E;E2A27C;0.6|Top_WorkJacket=47603A|0",
            "Eyes_Normal,Mouth_Smile,Hair_Short,Beard_Handlebar,,,Top_Suit,,Bottom_TrackPants,Shoes_DressShoes,,,,;B8B0A4;EAB28C;0.5||0",
            "Eyes_Normal,Mouth_GapTooth,Hair_Mullet,,Hat_BucketHat,,Top_Hoodie,,Bottom_Jeans,Shoes_Wellies,,Back_Backpack,,;8C6A3A;C98D64;-0.4|Top_Hoodie=8C2F2C|0",
            "Eyes_Normal,Mouth_Smile,Hair_Long,,Hat_Ushanka,,Top_WorkJacket,,Bottom_TrackPants,Shoes_WorkBoots,,,,Neck_Scarf;C79A4B;F0C09C;-0.2|Top_WorkJacket=34507A|0",
            "Eyes_Angry,Mouth_Smile,Hair_Short,Beard_Goatee,,Eyewear_Sunglasses,Top_TShirt,,Bottom_Jeans,Shoes_DressShoes,,,,Neck_GoldChain;1F1A18;A06E4A;0|Top_TShirt=7A2E4E|0",
            "Eyes_Sleepy,Mouth_Grumpy,,Beard_Full,Hat_MinerHelmet,,Top_Flannel,Vest_HiVis,Bottom_Overalls,Shoes_WorkBoots,Gloves_Work,,Belt_ToolBelt,;7A7268;E2A27C;0.4||0",
            "Eyes_Crazy,Mouth_Smile,Hair_Mohawk,,,,Top_Hoodie,,Bottom_Jeans,Shoes_WorkBoots,,,,;3FAE5A;EAB28C;-0.8|Top_Hoodie=3A3550|0",
            "Eyes_Normal,Mouth_Smile,Hair_Bun,,,,Top_Suit,,Bottom_Jeans,Shoes_DressShoes,,,,;8A3F1E;F0C09C;-0.7|Top_Suit=5A3A5E|0",
        };
        /// Miny mieszkancow, zeby nie wszyscy mieli te sama twarz
        static readonly FaceMood[] Moods = { FaceMood.Happy, FaceMood.Tired, FaceMood.Strain, FaceMood.Drunk, FaceMood.Sad, FaceMood.Calm, FaceMood.Scared };
        readonly List<MinerFace> faces = new List<MinerFace>(); float before;
        /// Kolejnosc wygladow: sasiedzi sa rozni, a zielony irokez trafia sie dwa razy rzadziej niz reszta
        static int Look(int i) { int c = (i * 7 + 4) % 23; return c < 12 ? c : c == 22 ? 11 : c - 12; }
        static Vector3 V(float x, float y, float z) { return new Vector3(x, y, z); }
        /// Pudelka staly w ladach, w doniczkach i z glowa w markizie. Postac z gry jest wieksza, wiec idzie na wolne miejsce: skad, dokad
        static readonly Vector3[] Moves =
        {
            V(-5.76f, -1.65f, 7.73f), V(-2.6f, -4.835f, 27.15f), V(-6.83f, 3.52f, 5.67f), V(-2.2f, 1.28f, 37.15f), V(-6.78f, 3.52f, 7.34f), V(-2.5f, -8.6f, 22.4f),
            V(-7.98f, -7.39f, 17.93f), V(3.1f, -5.025f, 27.15f), V(4.97f, -5.11f, 18.83f), V(-1, 1.28f, 37.15f), V(5.1f, -5.11f, 20.26f), V(2.4f, -8.6f, 22.2f),
            V(6.11f, -.13f, 20.46f), V(.15f, -4.925f, 27.15f), V(6.35f, -8.6f, 23.22f), V(-.6f, -8.6f, 22.4f), V(-6.39f, .42f, 14.14f), V(-6.6f, .42f, 14.74f),
            V(-10.64f, 8.66f, 10.71f), V(-10.84f, 8.66f, 10.71f), V(-6.76f, 3.16f, 20.28f), V(-6.76f, 3.16f, 20.38f), V(-7.57f, -4.76f, 26.37f), V(-7.86f, -4.76f, 26.97f),
            V(5.7f, 8.42f, 14.45f), V(5.7f, 8.42f, 15.15f), V(5.56f, -10.35f, 17.69f), V(5.66f, -10.35f, 17.09f), V(6.61f, 5.27f, 20.25f), V(6.61f, 5.27f, 20.95f),
            V(1.7f, -8.6f, 42.63f), V(2, -8.6f, 41.93f), V(6.06f, -8.6f, 21.62f), V(5.26f, -8.6f, 21.62f), V(3.87f, -8.6f, 24.11f), V(4.25f, -8.6f, 24.13f),
            V(-2.87f, -8.6f, 39.67f), V(-2.82f, -8.6f, 39.17f), V(1.12f, -8.6f, 27.8f), V(2.03f, -8.6f, 28.12f), V(-1.39f, -8.6f, 25.35f), V(-1.79f, -8.6f, 26.35f),
            V(3.85f, -8.6f, 23.15f), V(3.49f, -8.6f, 22.71f), V(.98f, -8.6f, 26.38f), V(.13f, -8.6f, 26.07f), V(3.76f, -8.6f, 23.77f), V(3.53f, -8.6f, 23.68f),
            V(.78f, -8.6f, 27.18f), V(1.89f, -8.6f, 26.45f), V(1.83f, -8.6f, 27.34f), V(2.74f, -8.6f, 27.76f), V(1.08f, -2.54f, 11.15f), V(-2.05f, -2.48f, 11.15f), V(-.72f, -2.5f, 11.15f), V(-.15f, -2.515f, 11.15f),
        };
        /// Osoby na kladce przed oknem kamera mija z bliska, wiec te zyja: stoja w petli Idle
        static bool Near(Spot s) { return s.parent.name == "miasto" && s.p.z > 11 && s.p.z < 11.4f; }

        readonly List<Spot> spots = new List<Spot>(); readonly List<Transform> still = new List<Transform>(); readonly List<float> turn = new List<float>(); readonly List<Object> made = new List<Object>();
        /// Ilu ludzi z pudelek wycieto i ile postaci stoi na ich miejscu. Dla testu
        public static int Cut { get; private set; } public static int Placed { get; private set; }
        public IntroCrowd() { Cut = Placed = 0; }

        // ---------- wycinanie ----------
        static bool Span(Vector3[] v, int from, float want) { float a = float.MaxValue, b = float.MinValue; for (int i = from; i < from + Box; i++) { a = Mathf.Min(a, v[i].y); b = Mathf.Max(b, v[i].y); } return Mathf.Abs(b - a - want) < .012f; }
        /// Czlowiek w pliku to kolejne pudelka: nogi, tulow, glowa, wlosy. Oddaje trojkaty bez nich, a miejsca zapamietuje
        public int[] Strip(Transform part, Vector3[] v, int[] t)
        {
            var gone = new bool[v.Length]; bool any = false, walker = part.name.StartsWith("przechodzien", StringComparison.Ordinal);
            for (int i = 0; i + Box * 4 <= v.Length; i++)
            {
                float size = 0; foreach (float k in new[] { 1, .9f }) { bool ok = true; for (int b = 0; b < 4 && ok; b++) ok = Span(v, i + b * Box, Tall[b] * k); if (ok) { size = k; break; } }
                if (size == 0) continue; Vector3 a = v[i], c = v[i]; for (int q = i; q < i + Box; q++) { a = Vector3.Min(a, v[q]); c = Vector3.Max(c, v[q]); }
                // przechodzien niosl tez skrzynke. Postac z gry idzie z wolnymi rekami, wiec skrzynka znika razem z nim
                int end = walker ? v.Length : i + Box * 4; for (int q = i; q < end; q++) gone[q] = true; any = true; Cut++; spots.Add(new Spot { parent = part, p = new Vector3((a.x + c.x) / 2, a.y, (a.z + c.z) / 2), size = size }); i = end - 1;
            }
            if (!any) return t; var left = new List<int>(t.Length); for (int i = 0; i < t.Length; i += 3) if (!gone[t[i]]) { left.Add(t[i]); left.Add(t[i + 1]); left.Add(t[i + 2]); } return left.ToArray();
        }

        // ---------- ustawianie ----------
        /// Stale "losowanie", zeby kazdy zobaczyl to samo miasto
        static float Dice(int i, int salt) { return Mathf.Repeat(Mathf.Sin(i * 12.9898f + salt * 78.233f) * 43758.547f, 1); }
        /// Postacie sa szersze od pudelek, wiec sasiadow trzeba odrobine rozsunac i obrocic w strone, w ktora maja na co patrzec
        void Arrange()
        {
            for (int i = 0; i < spots.Count; i++) if (spots[i].parent.name == "miasto") for (int k = 0; k < Moves.Length; k += 2) if ((Moves[k] - spots[i].p).sqrMagnitude < .01f) { var s = spots[i]; s.p = Moves[k + 1]; spots[i] = s; break; }
            for (int n = 0; n < 6; n++) for (int i = 0; i < spots.Count; i++) for (int j = i + 1; j < spots.Count; j++)
            {
                var a = spots[i]; var b = spots[j]; if (a.parent != b.parent || Mathf.Abs(a.p.y - b.p.y) > .4f) continue; var d = b.p - a.p; d.y = 0; float far = d.magnitude; if (far > .72f) continue; d = far < .01f ? Vector3.right : d / far; if (Mathf.Abs(d.z) < .3f) d = new Vector3(Mathf.Sign(d.x), 0, 0); d *= (.72f - far) / 2; a.p -= d; b.p += d; spots[i] = a; spots[j] = b;
            }
            for (int i = 0; i < spots.Count; i++)
            {
                var s = spots[i]; float r = Dice(i, 1), wide = (r - .5f) * 2; bool city = s.parent.name == "miasto";
                // targ na dole: kazdy patrzy gdzie indziej. Balkony patrza na ulice, kladki i kabina w strone okna Janusza
                if (city && s.p.y < -8) s.yaw = r * 360; else if (city && Mathf.Abs(s.p.x) > 4.5f) s.yaw = (s.p.x < 0 ? 90 : -90) + (s.p.x < 0 ? 1 : -1) * 35 + wide * 35; else s.yaw = 180 + wide * 40; if (Near(s) || city && s.p.z > 19.6f && s.p.z < 19.7f) s.p.z += .1f; spots[i] = s;
            }
        }
        /// Tworzy postacie. Trwa kilkanascie klatek czerni przed filmem
        public IEnumerator Fill(Transform home, Material paint)
        {
            Arrange(); if (spots.Count == 0) { Debug.LogError("CaveTest: w intro.bytes nie ma ludzi z pudelek, miasto zostaje puste"); yield break; }
            var model = Miner.Create("Model tlumu", home); if (!model) yield break; model.transform.localPosition = new Vector3(0, -40, 0); foreach (var r in model.parts) r.forceRenderingOff = true; var bake = new Mesh[Looks.Length, Poses]; var mask = new MinerFace(model);
            for (int k = 0; k < Looks.Length; k++) { model.Apply(Looks[k]); yield return null; yield return null; mask.Dress(); for (int q = 0; q < Poses; q++) { mask.Tick(Moods[(k * Poses + q) % Moods.Length], 0, 10); bake[k, q] = Bake(model, q, k); } }
            Object.Destroy(model.gameObject);
            for (int i = 0; i < spots.Count; i++)
            {
                var s = spots[i]; bool walker = s.parent.name.StartsWith("przechodzien", StringComparison.Ordinal); int look = Look(i); Transform x;
                if (walker || Near(s))
                {
                    var m = Miner.Create("Mieszkaniec " + i, s.parent); m.Apply(Looks[look]); faces.Add(new MinerFace(m)); m.Play(walker ? "Walk" : "Idle", walker ? .8f : .85f + Dice(i, 3) * .3f); foreach (var r in m.parts) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; x = m.transform; x.localPosition = s.p; x.localRotation = Quaternion.Euler(0, walker ? 0 : s.yaw, 0);
                }
                else
                {
                    var o = new GameObject("Mieszkaniec " + i); x = o.transform; x.SetParent(s.parent, false); x.localPosition = s.p; x.localRotation = Quaternion.Euler(0, s.yaw, 0); o.AddComponent<MeshFilter>().sharedMesh = bake[look, i % Poses]; var r = o.AddComponent<MeshRenderer>(); r.sharedMaterial = paint; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; still.Add(x); turn.Add(s.yaw);
                }
                x.localScale *= s.size * (.94f + Dice(i, 4) * .1f); Placed++;
            }
        }
        /// Nieruchome postacie lekko przestepuja z nogi na noge, zeby tlum nie wygladal jak zdjecie
        public void Live(float t) { float dt = Mathf.Max(0, t - before); before = t; for (int i = 0; i < faces.Count; i++) faces[i].Tick(Moods[i % Moods.Length], i % 3 == 1 ? .6f : 0, dt); for (int i = 0; i < still.Count; i++) still[i].localRotation = Quaternion.Euler(0, turn[i] + Mathf.Sin(t * (.5f + Dice(i, 5) * .5f) + i) * 7, Mathf.Sin(t * (.9f + Dice(i, 6) * .6f) + i * 2) * 1.2f); }

        // ---------- pieczenie ----------
        static Color Dye(Miner m, Material a) { string n = a.name; return n == "Hair" ? m.HairColor : n == "Skin" ? m.SkinColor : n.StartsWith("Tint_", StringComparison.Ordinal) ? m.PartColor(n.Substring(5)) : a.GetColor("_BaseColor"); }
        /// Jedna siatka z calej ubranej postaci. Kolory ida w wierzcholki w tym samym zapisie co reszta miasta: rgb liniowo, a = metal, uv = swiecenie i gladkosc
        Mesh Bake(Miner m, int pose, int look)
        {
            var head = m.pose.head; var was = head.rotation; head.rotation = Quaternion.AngleAxis(pose == 1 ? 32 : pose == 2 ? -38 : 0, m.transform.up) * Quaternion.AngleAxis(pose == 0 ? 0 : 8, m.transform.right) * was;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var uv = new List<Vector2>(); var t = new List<int>(); var pv = new List<Vector3>(); var pn = new List<Vector3>(); var raw = new Mesh();
            foreach (var r in m.parts)
            {
                if (!r.gameObject.activeSelf) continue; r.BakeMesh(raw, true); raw.GetVertices(pv); raw.GetNormals(pn); var to = m.transform.worldToLocalMatrix * r.transform.localToWorldMatrix; var ms = r.sharedMaterials; var map = new int[pv.Count];
                for (int k = 0; k < raw.subMeshCount && k < ms.Length; k++)
                {
                    if (!ms[k]) continue; var col = Dye(m, ms[k]).linear; col.a = ms[k].GetFloat("_Metal"); var g = new Vector2(0, ms[k].GetFloat("_Smooth") * .6f); for (int i = 0; i < map.Length; i++) map[i] = -1;
                    foreach (int i in raw.GetTriangles(k)) { if (map[i] < 0) { map[i] = v.Count; v.Add(to.MultiplyPoint3x4(pv[i])); n.Add(to.MultiplyVector(pn[i]).normalized); c.Add(col); uv.Add(g); } t.Add(map[i]); }
                }
            }
            Object.Destroy(raw); head.rotation = was; var me = new Mesh { name = "Mieszkaniec " + look + "." + pose, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; me.SetVertices(v); me.SetNormals(n); me.SetColors(c); me.SetUVs(0, uv); me.SetTriangles(t, 0); me.RecalculateBounds(); me.UploadMeshData(true); made.Add(me); return me;
        }
        public void Free() { foreach (var x in made) if (x) Object.Destroy(x); made.Clear(); }
    }
}
