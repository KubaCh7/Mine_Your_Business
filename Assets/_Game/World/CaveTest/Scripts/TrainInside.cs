using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// The inside of the train: benches, racks, the stove, straps that swing and the displays above the passages. TrainInsidePlan says what stands where.
    /// Everything is local and follows from what Train already knows (speed, stage, cave), so nothing is sent over the network.
    /// Each car is one mesh with the material of the props. Straps and lanterns move, so they are separate.
    public class TrainInside : MonoBehaviour
    {
        const int PW = 160, PH = 40; const float SeeSign = 32;
        static readonly Color32 Off = new Color32(0, 0, 0, 255), Amber = TermTheme.Hex(0xFFA83C), Dim = TermTheme.Hex(0xFFA83C, .55f), Faint = TermTheme.Hex(0xFFA83C, .10f), Red = TermTheme.Hex(0xFF5030);

        class Hung { public Transform t; public float lag; public bool heavy; }
        class Fire { public Light l; public float power, phase; public bool flame; }
        Train train; TermCanvas screen; readonly List<Object> made = new List<Object>(); readonly List<Hung> hung = new List<Hung>(); readonly List<Fire> fires = new List<Fire>(); readonly List<Transform> signs = new List<Transform>(); readonly List<GameObject> packs = new List<GameObject>();
        float fore, foreV, last, pull, next; bool still;

        /// cars = the three bodies of the train; they rock on their springs and carry all of this with them
        public static TrainInside Create(Train train, List<Transform> cars)
        {
            var inside = train.gameObject.AddComponent<TrainInside>(); inside.train = train; inside.Build(cars); return inside;
        }
        T Keep<T>(T x) where T : Object { made.Add(x); return x; }

        void Build(List<Transform> cars)
        {
            var plan = new TrainInsidePlan(Props.Uv, Canvas.Lit); var strap = Keep(Props.Build("Strap", plan.strap.v, plan.strap.n, plan.strap.uv, plan.strap.t.ToArray()));
            screen = new TermCanvas("Train display", PW, PH); var picture = Keep(Props.New("BossScreen", screen.tex));
            if (cars.Count > 0) StoryProps.Train(cars[0]);
            for (int i = 0; i < cars.Count && i < plan.cars.Length; i++)
            {
                var car = plan.cars[i]; var root = cars[i]; Show("Inside", root, Glue(car, "Inside " + (i + 1)), Props.mat);
                foreach (var s in car.solid) Train.Box(root, s.p.x, s.p.y, s.p.z, s.s.x, s.s.y, s.s.z);
                foreach (var h in car.hung) Hang(root, h, strap);
                foreach (var s in car.signs) signs.Add(Show("Display", root, Keep(Glass(s)), picture).transform);
                foreach (var p in car.packs) { var g = Show("Backpack", root, BackpackModel.Shape, Props.mat); g.transform.localPosition = p; packs.Add(g); }
                foreach (var b in car.bulbs)
                {
                    var l = new GameObject("Light").AddComponent<Light>(); l.transform.SetParent(root, false); l.transform.localPosition = b.p; l.type = LightType.Point; l.color = b.c; l.intensity = b.power; l.range = b.range; l.shadows = LightShadows.None; fires.Add(new Fire { l = l, power = b.power, phase = b.p.x * 3.1f + i, flame = b.fire });
                }
            }
        }
        /// All the still things of one car in one mesh
        Mesh Glue(TrainInsidePlan.Car car, string name)
        {
            var own = Props.Build(name + " own", car.own.v, car.own.n, car.own.uv, car.own.t.ToArray()); var parts = new List<CombineInstance> { new CombineInstance { mesh = own, transform = Matrix4x4.identity } }; int n = own.vertexCount;
            foreach (var p in car.pieces)
            {
                Mesh m; if (!Props.mesh.TryGetValue(p.mesh, out m)) { Debug.LogError("CaveTest: no model " + p.mesh + " for the train"); continue; }
                parts.Add(new CombineInstance { mesh = m, transform = Matrix4x4.TRS(p.p, Quaternion.Euler(p.turn), Vector3.one * p.size) }); n += m.vertexCount;
            }
            var all = Keep(new Mesh { name = name, indexFormat = n > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 }); all.CombineMeshes(parts.ToArray(), true, true, false); all.RecalculateBounds(); all.UploadMeshData(true); Destroy(own); return all;
        }
        static GameObject Show(string name, Transform parent, Mesh mesh, Material mat)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.AddComponent<MeshFilter>().sharedMesh = mesh; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; return g;
        }
        void Hang(Transform root, TrainInsidePlan.Hung h, Mesh strap)
        {
            Transform t; if (h.lantern) { t = new GameObject("Lantern").transform; t.SetParent(root, false); Props.Put("lantern", Vector3.down * TrainInsidePlan.LanternDrop, Quaternion.Euler(0, 20, 0), Vector3.one * TrainInsidePlan.LanternSize, t, false).layer = 0; } else t = Show("Strap", root, strap, Props.mat).transform;
            t.localPosition = h.p; hung.Add(new Hung { t = t, lag = Mathf.Repeat(h.p.x * 1.7f + h.p.z * 2.3f + hung.Count * .37f, 1), heavy = h.lantern });
        }
        static Mesh Glass(TrainInsidePlan.Sign s)
        {
            // the left edge of the picture is on the left of whoever looks at it
            float w = TrainInsidePlan.SignWide / 2 * -s.face, h = TrainInsidePlan.SignHigh / 2; var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
            foreach (var q in new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) }) { v.Add(s.p + new Vector3(0, (q.y * 2 - 1) * h, (1 - q.x * 2) * w)); n.Add(Vector3.right * s.face); uv.Add(q); }
            return Props.Build("Train display", v, n, uv, new[] { 0, 1, 2, 0, 2, 3 });
        }
        void OnDestroy() { if (screen != null) screen.Free(); foreach (var x in made) if (x) Destroy(x); }

        /// Called by Train every frame in which the cars are shown. power = 1, or less when the lights dip
        public void Tick(float dt, float power)
        {
            float t = Time.time, v = train.v, k = Mathf.Clamp01(Mathf.Abs(v) / 7); if (dt <= 0) return;
            // what hangs stays behind when the train pulls away and swings forward when it brakes. The speed can jump between two stages, hence the limit
            pull = Mathf.Lerp(pull, Mathf.Clamp((v - last) / dt, -2.5f, 2.5f), 1 - Mathf.Exp(-10 * dt)); last = v; foreV += (-26 * (fore + pull * 7) - 2.4f * foreV) * dt; fore += foreV * dt;
            bool rest = k <= 0 && Mathf.Abs(fore) < .05f && Mathf.Abs(foreV) < .05f; if (!rest || !still) foreach (var h in hung)
                {
                    float w = h.heavy ? 1.9f : 2.6f, own = k * (h.heavy ? 2.6f : 4.2f); h.t.localRotation = Quaternion.Euler(own * Mathf.Sin(t * w + h.lag * 5), 0, fore * (.8f + .4f * h.lag) * (h.heavy ? .7f : 1) + own * .5f * Mathf.Sin(t * w * 1.37f + h.lag * 9));
                }
            still = rest; bool low = Gfx.Level == GfxLevel.Low;
            foreach (var f in fires) { if (f.l.enabled == low) f.l.enabled = !low; if (!low) f.l.intensity = f.power * (f.flame ? .80f + .30f * Mathf.PerlinNoise(t * 5, f.phase) : power); }
            if (t < next) return; next = t + .1f; int left = train.game.Net ? Backpacks.Hanging : packs.Count; for (int i = 0; i < packs.Count; i++) if (packs[i].activeSelf != i < left) packs[i].SetActive(i < left);
            var eye = train.game.player.cam.transform.position; foreach (var s in signs) if ((s.position - eye).sqrMagnitude < SeeSign * SeeSign) { Draw(t); break; }
        }

        // ---------- displays ----------
        void Draw(float t)
        {
            bool blink = Mathf.Repeat(t, 1) < .6f; string here = CaveSpec.Get(train.goal).title.ToUpperInvariant(), home = "DEBT HOLE", small, big; var tone = Amber;
            switch (train.stage)
            {
                case Train.Stage.Closing: small = "DOORS ARE CLOSING"; big = "STAND CLEAR"; tone = blink ? Red : Dim; break;
                case Train.Stage.Leaving: case Train.Stage.Loading: small = "NEXT STOP"; big = train.inCave ? home : here; break;
                case Train.Stage.Arriving: small = "NOW ARRIVING"; big = train.inCave ? here : home; break;
                case Train.Stage.Open when train.inCave:
                    small = here; if (!train.game.Net) { big = "LEVER = HOME"; break; }
                    int left = Mathf.CeilToInt(Train.Soon); big = "LEAVES " + left / 60 + ":" + (left % 60).ToString("00"); if (left <= 60) tone = blink ? Red : Dim; break;
                case Train.Stage.Open when train.hasGoal: small = "DOORS CLOSE IN " + Mathf.CeilToInt(Mathf.Max(0, train.BoardTime - train.inside)) + " S"; big = here; break;
                default: small = "WELCOME HOME. WIPE YOUR BOOTS"; big = home; break;
            }
            screen.Clear(Off); for (int y = 0; y < PH; y += 2) screen.Box(0, y, PW, 1, Faint);
            screen.Mid(5, small, Dim); screen.Mid(18, big, tone, TermCanvas.Wide(big, 2) <= PW - 4 ? 2 : 1); screen.Send();
        }
    }
}
