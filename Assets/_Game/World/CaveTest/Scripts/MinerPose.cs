using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Poprawki pozy po animacji: rece nie wchodza w tulow i ubrania, nogi w siebie nawzajem, a skok, lot i ladowanie maja wlasne pozy.
    /// Wszystkie kierunki sa w ukladzie postaci: x = na zewnatrz (dla obu stron), y = gora, z = przod.
    public class MinerPose
    {
        /// Sila poz 0-1. phase napedza machanie rekami w locie, flip zamienia noge prowadzaca
        public float rise, tuck, fall, land, crouch, phase; public bool flip;
        /// Ile poprawiac rece. 0 dla animacji, w ktorych rece maja byc przy ciele albo na narzedziu
        public float keep = 1;
        /// O ile spokojniejsza jest lewa reka w wyskoku i ladowaniu (0-1), gdy prawa cos trzyma. W dlugim spadaniu macha normalnie
        public float calm;
        /// Numer granej animacji. Po zmianie ruchu rece szybciej wracaja blizej ciala
        public int gait;
        /// Jak nisko schodza biodra w kucki, gdy nogi stoja na ziemi (metry)
        public float sink = .24f;
        /// Nogi stawiane na ziemi. Ma je tylko cialo gracza, model w garderobie zostaje przy animacji
        public MinerWalk walk;

        public readonly Transform root, hips, spine, chest, neck, head; public readonly Transform[] ua = new Transform[2], la = new Transform[2], ha = new Transform[2], th = new Transform[2], sh = new Transform[2], ft = new Transform[2], toe = new Transform[2];
        /// Obrot kosci reki (strona 0 = prawa; 0 ramie, 1 przedramie, 2 dlon) wzgledem ukladu: z = do palcow, y = grzbiet dloni. Mierzony w pozie, w ktorej siatka zostala podpieta do kosci: z rekami na boki
        public readonly Quaternion[,] arm = new Quaternion[2, 3];
        readonly SkinnedMeshRenderer[] parts; readonly float[][] sizes; readonly int[] fat; readonly Vector3[] tip = new Vector3[2]; readonly float[] armOut = new float[2], spread = new float[2]; const float Widest = 34; float loosen; int lastGait; readonly float[] g = new float[10];

        struct Pose { public float lean; public bool plant; public Vector2 foot; public Vector3[] d; }
        // kolejno: ramie P, L, przedramie P, L, udo P, L, lydka P, L
        static readonly Pose Rise = new Pose { lean = 7, foot = new Vector2(-.75f, .6f), d = new[] { new Vector3(.35f, .1f, .9f), new Vector3(.45f, -.45f, -.7f), new Vector3(.05f, .8f, .5f), new Vector3(.1f, -.75f, .3f), new Vector3(.1f, -.5f, .85f), new Vector3(.1f, -1, -.28f), new Vector3(.03f, -1, -.25f), new Vector3(.03f, -.8f, -.55f) } };
        static readonly Pose Tuck = new Pose { lean = 9, foot = new Vector2(-.7f, .7f), d = new[] { new Vector3(.85f, -.1f, .35f), new Vector3(.85f, -.1f, .1f), new Vector3(.45f, .55f, .6f), new Vector3(.45f, .5f, .6f), new Vector3(.16f, -.55f, .8f), new Vector3(.16f, -.85f, .45f), new Vector3(.03f, -.75f, -.6f), new Vector3(.03f, -.7f, -.7f) } };
        static readonly Pose Land = new Pose { lean = 14, plant = true, foot = new Vector2(-.6f, .8f), d = new[] { new Vector3(.6f, -.7f, .1f), new Vector3(.6f, -.7f, .1f), new Vector3(.3f, -.35f, .8f), new Vector3(.3f, -.35f, .8f), new Vector3(.22f, -.8f, .5f), new Vector3(.22f, -.8f, .5f), new Vector3(.05f, -.9f, -.35f), new Vector3(.05f, -.9f, -.35f) } };
        static readonly Pose Crouch = new Pose { lean = 32, plant = true, foot = new Vector2(-.6f, .8f), d = new[] { new Vector3(.65f, -.45f, -.45f), new Vector3(.65f, -.45f, -.45f), new Vector3(.35f, -.8f, .35f), new Vector3(.35f, -.8f, .35f), new Vector3(.35f, -.35f, .85f), new Vector3(.35f, -.35f, .85f), new Vector3(.03f, -.75f, -.62f), new Vector3(.03f, -.75f, -.62f) } };
        Pose drop = new Pose { lean = 10, foot = new Vector2(-.75f, .6f), d = new Vector3[8] };
        void Flail()
        {
            float s = Mathf.Sin(phase), k = Mathf.Cos(phase); var d = drop.d; d[0] = new Vector3(.8f, .45f + .35f * s, .25f * k); d[1] = new Vector3(.8f, .45f - .35f * s, -.25f * k); d[2] = new Vector3(.45f, .8f, .25f + .3f * k); d[3] = new Vector3(.45f, .8f, .25f - .3f * k);
            d[4] = new Vector3(.14f, -.8f, .45f + .4f * s); d[5] = new Vector3(.14f, -.8f, .45f - .4f * s); d[6] = new Vector3(.05f, -.8f, -.55f + .2f * k); d[7] = new Vector3(.05f, -.8f, -.55f - .2f * k);
        }

        // Wymiary czesci zmierzone na modelu, w cm, dla zwyklej i grubej budowy:
        // pas (pol szerokosci, przod, tyl), klatka (to samo), grubosc ramienia, przedramienia i dloni, but do srodka
        const string Girth = "Back_Backpack 23 0 47 25 0 47 0 0 0 0 30 0 62 32 0 62 0 0 0 0;Back_BeerKeg 23 0 51 17 0 59 0 0 0 0 30 0 66 22 0 79 0 0 0 0;Belt_Dynamite 27 29 23 24 29 0 0 0 0 0 35 38 30 31 44 0 0 0 0 0;Belt_ToolBelt 32 25 23 0 0 0 0 0 0 0 40 38 30 0 0 0 0 0 0 0;Body_Arms 0 0 0 17 7 7 9 7 5 0 0 0 0 20 11 8 12 9 5 0;Body_Hands 0 0 0 0 0 0 0 0 8 0 0 0 0 0 0 0 0 0 8 0;Body_Legs 24 12 12 0 0 0 0 0 0 9 29 18 14 0 0 0 0 0 0 9;Body_Torso 23 19 18 24 21 18 0 0 0 0 29 29 24 31 33 24 0 0 0 0;"
            + "Bottom_Jeans 25 21 20 0 0 0 0 0 0 10 31 32 26 0 0 0 0 0 0 10;Bottom_Overalls 26 22 21 18 24 21 0 0 0 10 32 33 27 23 37 27 0 0 0 10;Bottom_Shorts 25 21 20 0 0 0 0 0 0 13 31 32 26 0 0 0 0 0 0 13;Bottom_TrackPants 26 22 20 0 0 0 0 0 0 11 32 34 27 0 0 0 0 0 0 11;Gloves_Work 0 0 0 0 0 0 0 10 8 0 0 0 0 0 0 0 0 12 8 0;Shoes_DressShoes 0 0 0 0 0 0 0 0 0 9 0 0 0 0 0 0 0 0 0 9;Shoes_SocksSandals 0 0 0 0 0 0 0 0 0 11 0 0 0 0 0 0 0 0 0 11;Shoes_Wellies 0 0 0 0 0 0 0 0 0 13 0 0 0 0 0 0 0 0 0 13;Shoes_WorkBoots 0 0 0 0 0 0 0 0 0 12 0 0 0 0 0 0 0 0 0 12;"
            + "Top_Flannel 25 22 20 25 23 20 11 9 0 0 32 34 27 33 36 27 14 11 0 0;Top_Hoodie 26 24 21 27 25 21 12 10 8 0 32 37 27 35 39 28 15 12 8 0;Top_Suit 26 24 21 27 25 21 12 10 7 0 32 37 27 35 39 28 15 12 7 0;Top_TankTop 24 20 20 25 23 19 0 0 0 0 30 31 25 32 36 26 0 0 0 0;Top_TShirt 24 21 20 25 22 20 11 0 0 0 31 31 26 33 36 26 14 0 0 0;Top_WorkJacket 26 23 22 27 24 21 12 10 9 0 32 34 28 35 38 28 15 13 9 0;Vest_HiVis 27 25 22 28 25 22 0 0 0 0 35 38 30 36 39 30 0 0 0 0";

        public MinerPose(Transform model, SkinnedMeshRenderer[] skins)
        {
            root = model; parts = skins; var b = new Dictionary<string, Transform>(); foreach (var t in model.GetComponentsInChildren<Transform>(true)) b[t.name] = t;
            hips = b["Hips"]; spine = b["Spine"]; chest = b["Chest"]; neck = b["Neck"]; head = b["Head"]; for (int i = 0; i < 2; i++) { string s = i == 0 ? ".R" : ".L"; ua[i] = b["UpperArm" + s]; la[i] = b["LowerArm" + s]; ha[i] = b["Hand" + s]; th[i] = b["UpperLeg" + s]; sh[i] = b["LowerLeg" + s]; ft[i] = b["Foot" + s]; toe[i] = b["Toes" + s]; tip[i] = Tip(i); var rest = Quaternion.Inverse(Quaternion.LookRotation(i == 0 ? Vector3.right : Vector3.left, Vector3.up)); arm[i, 0] = rest * Bind(ua[i]); arm[i, 1] = rest * Bind(la[i]); arm[i, 2] = rest * Bind(ha[i]); }
            var size = new Dictionary<string, float[]>(); foreach (var row in Girth.Split(';')) { var f = row.Split(' '); var v = size[f[0]] = new float[20]; for (int i = 0; i < 20; i++) v[i] = int.Parse(f[i + 1]) * .01f; }
            sizes = new float[skins.Length][]; fat = new int[skins.Length]; for (int i = 0; i < skins.Length; i++) { size.TryGetValue(skins[i].name, out sizes[i]); fat[i] = skins[i].sharedMesh.blendShapeCount > 0 ? skins[i].sharedMesh.GetBlendShapeIndex("Fat") : -1; }
        }
        /// Koniec dloni w ukladzie kosci: w pozie spoczynkowej dlon jest przedluzeniem przedramienia
        Vector3 Tip(int i)
        {
            foreach (var p in parts) { int h = Array.IndexOf(p.bones, ha[i]), l = Array.IndexOf(p.bones, la[i]); if (h < 0 || l < 0) continue; var m = p.sharedMesh.bindposes; Vector3 a = m[h].inverse.GetColumn(3), c = m[l].inverse.GetColumn(3); return m[h].MultiplyPoint3x4(a + (a - c) * .494f); }
            return Vector3.zero;
        }

        /// Obrot kosci w ukladzie postaci w pozie, w ktorej siatka zostala podpieta. Sam prefab stoi w pozie z animacji, wiec nie mozna go mierzyc
        Quaternion Bind(Transform bone)
        {
            foreach (var p in parts) { int i = Array.IndexOf(p.bones, bone); if (i >= 0) return (root.worldToLocalMatrix * p.transform.localToWorldMatrix * p.sharedMesh.bindposes[i].inverse).rotation; }
            Debug.LogError("CaveTest: zadna czesc gornika nie uzywa kosci " + bone.name); return Quaternion.identity;
        }

        /// To samo dla filmu, ktory prostuje tulow w marszu (MinerWalk.Twist)
        public Quaternion Rest(Transform bone) { return Bind(bone); }

        Vector3 P(Transform t) { return root.InverseTransformPoint(t.position); }
        /// Obraca kosc tak, zeby jej koniec wskazywal kierunek d (w ukladzie postaci)
        void Aim(Transform bone, Vector3 end, Vector3 d, float w)
        {
            var a = end - bone.position; if (a.sqrMagnitude < 1e-8f || w <= 0) return; bone.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(a, root.TransformDirection(d)), w) * bone.rotation;
        }

        public void Apply(float dt)
        {
            float w = rise + tuck + fall + land + crouch; if (w > .001f) { Flail(); Jump(w); }
            if (walk != null) walk.Apply(land * .10f + crouch * sink, dt); Measure(); Arms(dt); if (walk == null || walk.On < 1) Legs();
        }
        void Jump(float sum)
        {
            float w = Mathf.Min(1, sum); float low = Mathf.Min(P(ft[0]).y, P(ft[1]).y); var ps = new[] { Rise, Tuck, drop, Land, Crouch }; var ws = new[] { rise, tuck, fall, land, crouch }; var d = new Vector3[8]; float lean = 0, plant = 0; Vector2 foot = Vector2.zero;
            for (int i = 0; i < 5; i++) { float k = ws[i] / sum; if (k <= 0) continue; lean += ps[i].lean * k; foot += ps[i].foot * k; if (ps[i].plant) plant += k; for (int j = 0; j < 8; j++) d[j] += ps[i].d[flip ? j ^ 1 : j].normalized * k; }
            float a = lean * Mathf.Deg2Rad; Aim(spine, neck.position, new Vector3(0, Mathf.Cos(a), Mathf.Sin(a)), w); Aim(neck, head.position, new Vector3(0, 1, Mathf.Sin(a) * .2f), w);
            for (int i = 0; i < 2; i++) { var side = new Vector3(i == 0 ? 1 : -1, 1, 1); float arm = i == 0 ? w : w * (1 - calm * (1 - Mathf.Clamp01(fall / sum))); Aim(ua[i], la[i].position, Vector3.Scale(d[i], side), arm); Aim(la[i], ha[i].position, Vector3.Scale(d[2 + i], side), arm); Aim(th[i], sh[i].position, Vector3.Scale(d[4 + i], side), w); Aim(sh[i], ft[i].position, Vector3.Scale(d[6 + i], side), w); Aim(ft[i], toe[i].position, new Vector3(.06f * side.x, foot.x, foot.y), w); }
            // przy ladowaniu biodra schodza w dol, a stopy zostaja na ziemi
            if (plant > 0) hips.position += root.up * ((low - Mathf.Min(P(ft[0]).y, P(ft[1]).y)) * w * plant);
        }

        /// Jak daleko za srodkiem ciala koncza sie plecy w ubraniu (metry). Dla plecaka na rudy
        public float BackDepth { get { return Mathf.Max(g[2], g[5]); } }
        /// To samo z przodu. Dla gotowki, ktora lezy na brzuchu spiacego
        public float FrontDepth { get { return Mathf.Max(g[1], g[4]); } }
        void Measure()
        {
            for (int k = 0; k < 10; k++) g[k] = 0; g[6] = .09f; g[7] = .07f; g[8] = .055f; g[9] = .09f;
            for (int i = 0; i < parts.Length; i++) { var s = sizes[i]; if (s == null || !parts[i].gameObject.activeSelf) continue; float f = fat[i] < 0 ? 0 : parts[i].GetBlendShapeWeight(fat[i]) * .01f; for (int k = 0; k < 10; k++) g[k] = Mathf.Max(g[k], Mathf.Lerp(s[k], s[k + 10], f)); }
        }
        Vector3 hp, cp;
        /// Mniej niz 1 = punkt reki o promieniu r jest w tulowiu
        float Gap(Vector3 p, float r)
        {
            if (p.y > cp.y + .12f || p.y < hp.y - .16f) return 9; float t = Mathf.Clamp01((p.y - hp.y) / Mathf.Max(.1f, cp.y - hp.y)), k = Mathf.Clamp01((p.y - hp.y - .08f) / .12f); var c = Vector3.Lerp(hp, cp, t); float x = (p.x - c.x) / (Mathf.Lerp(g[0], g[3], k) + r), z = p.z - c.z; z /= (z > 0 ? Mathf.Lerp(g[1], g[4], k) : Mathf.Lerp(g[2], g[5], k)) + r; return Mathf.Sqrt(x * x + z * z);
        }
        static Vector3 Out(Vector3 v, float deg) { float a = deg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a); return new Vector3(v.x * c - v.y * s, v.x * s + v.y * c, v.z); }
        void Arms(float dt)
        {
            hp = P(hips); cp = P(chest); float ease = 1 - Mathf.Exp(-dt * 14); if (gait != lastGait) { lastGait = gait; loosen = .6f; } loosen -= dt; float drop = dt * (loosen > 0 ? 25 : 2);
            for (int i = 0; i < 2; i++)
            {
                int k = i == 0 ? 1 : -1; Vector3 s = P(ua[i]), e = P(la[i]), h = P(ha[i]), f = root.InverseTransformPoint(ha[i].TransformPoint(tip[i])), u = e - s, l = h - e, o = f - h;
                // reka odsuwa sie tylko tyle, ile trzeba w najciasniejszym miejscu kroku, i tak zostaje. Liczenie kata od nowa w kazdej klatce szarpalo dlonia.
                float a = Mathf.Max(0, spread[i] - drop); while (a < Widest && !Clear(s, u, l, o, a * k)) a++; spread[i] = a; armOut[i] = Mathf.Lerp(armOut[i], a * keep, ease); if (armOut[i] < .1f) continue;
                // przedramie i dlon zachowuja kierunek z animacji
                Aim(ua[i], la[i].position, Out(u, armOut[i] * k), 1); Aim(la[i], ha[i].position, l, 1); if (tip[i] != Vector3.zero) Aim(ha[i], ha[i].TransformPoint(tip[i]), o, 1);
            }
        }
        bool Clear(Vector3 s, Vector3 u, Vector3 l, Vector3 o, float deg)
        {
            u = Out(u, deg); var e = s + u; return Gap(s + u, g[6] * .5f) >= 1 && Gap(s + u * .75f, g[6] * .3f) >= 1 && Gap(e + l * .5f, g[7] * .9f) >= 1 && Gap(e + l, g[7] + .01f) >= 1 && Gap(e + l + o * .6f, g[8] + .01f) >= 1 && Gap(e + l + o * 1.2f, g[8] + .01f) >= 1;
        }
        /// Gdy stopy sie mijaja, nogi rozchodza sie na szerokosc butow
        void Legs()
        {
            Vector3 a = P(ft[0]), b = P(ft[1]); float need = g[9] * 2 + .02f - (a.x - b.x), near = Mathf.Clamp01(1 - Mathf.Abs(a.z - b.z) / .35f); if (need <= 0 || near <= 0) return; float deg = Mathf.Min(6, need / 1.2f * Mathf.Rad2Deg) * near;
            for (int i = 0; i < 2; i++) Aim(th[i], sh[i].position, Out(P(sh[i]) - P(th[i]), i == 0 ? deg : -deg), 1);
        }
    }
}
