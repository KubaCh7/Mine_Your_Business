using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    // One water of a cave: a pool, a river, a flooded gallery. Each has its own level and current.
    public sealed class WaterBody : MonoBehaviour
    {
        Bounds box; Vector3 current; System.Func<Vector3, Vector3> flows; Mesh mesh; Material look; const float Cell = .8f; const int Most = 150;
        public float Level { get; private set; } public Vector3 CurrentAt(Vector3 p) { return flows != null ? flows(p) : current; }

        internal void Setup(Bounds b, float surface, Vector3 flow, System.Func<Vector3, Vector3> field, bool draw)
        {
            box = b; Level = surface; current = flow; flows = field; if (!draw) return; int nx = Mathf.Clamp(Mathf.CeilToInt(b.size.x / Cell), 1, Most), nz = Mathf.Clamp(Mathf.CeilToInt(b.size.z / Cell), 1, Most); var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>(); var t = new List<int>(); // uv: the current, for the shader
            for (int j = 0; j <= nz; j++) for (int i = 0; i <= nx; i++) { v.Add(new Vector3(Mathf.Lerp(b.min.x, b.max.x, i / (float)nx), surface, Mathf.Lerp(b.min.z, b.max.z, j / (float)nz))); n.Add(Vector3.up); var c = CurrentAt(v[v.Count - 1]); u.Add(new Vector2(c.x, c.z)); if (i == nx || j == nz) continue; int a = i + j * (nx + 1); t.Add(a); t.Add(a + nx + 1); t.Add(a + nx + 2); t.Add(a); t.Add(a + nx + 2); t.Add(a + 1); }
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); mesh = Props.Build("water", v, n, u, t.ToArray()); gameObject.AddComponent<MeshFilter>().sharedMesh = mesh; var r = gameObject.AddComponent<MeshRenderer>(); look = Props.New("Water", Props.water); r.sharedMaterial = look; r.shadowCastingMode = ShadowCastingMode.Off;
        }
        // The level can rise or sink while the game runs (a flood, a pump). Call it with the same number on every machine.
        public void SetLevel(float y) { if (mesh) transform.position = Vector3.up * (transform.position.y + y - Level); Level = y; }
        internal bool Holds(Vector3 p) { return p.x > box.min.x && p.x < box.max.x && p.z > box.min.z && p.z < box.max.z && p.y > box.min.y - 1 && p.y < Level + 4; }
        internal float Surface(Vector3 p) { return Level + WaterSim.Wave(p.x, p.z, Time.time); }
        void OnDestroy() { if (mesh) Destroy(mesh); if (look) Destroy(look); }
    }

    // Rings and drops on any water. The rings are drawn by Water.shader.
    sealed class Splashes
    {
        const int Most = 16; readonly Vector4[] rings = new Vector4[Most]; readonly Vector4[] force = new Vector4[Most]; int next; bool news = true; ParticleSystem drops;
        public void Ring(Vector3 p, float strength) { rings[next] = new Vector4(p.x, p.y, p.z, Time.time); force[next] = new Vector4(strength, 0, 0, 0); next = (next + 1) % Most; news = true; }
        public void Hit(Vector3 p, float strength)
        {
            Ring(p, .5f + strength); var rig = CaveRig.On; if (!rig) return; if (!drops) { drops = EventRunner.Spray(rig.transform, "Splash", Vector3.zero, new Color(.75f, .9f, .95f, .8f), 0, .8f, .07f, 0, 1.3f, Vector3.one * .1f, true, 1); }
            var e = new ParticleSystem.EmitParams(); int n = Mathf.RoundToInt(Mathf.Lerp(18, 90, strength)); for (int i = 0; i < n; i++) { float a = Random.value * 6.283f, r = Random.Range(.1f, .55f); var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); e.position = p + d * r; e.velocity = d * Random.Range(.4f, 2.4f) + Vector3.up * Random.Range(1.5f, 3 + 4.5f * strength); drops.Emit(e, 1); }
        }
        public void Send() { if (!news) return; news = false; Shader.SetGlobalVectorArray("_CaveRingP", rings); Shader.SetGlobalVectorArray("_CaveRingF", force); }
        public void Clear() { for (int i = 0; i < Most; i++) { rings[i] = Vector4.zero; force[i] = Vector4.zero; } Shader.SetGlobalVectorArray("_CaveRingP", rings); Shader.SetGlobalVectorArray("_CaveRingF", force); }
    }

    sealed class Swimmer : IBodyDriver
    {
        ILocalBody body; Swim s; bool deep;
        public void Begin(ILocalBody b) { body = b; s = default(Swim); s.Speed = b.Velocity; }
        public Hold Hold { get { return new Hold(HoldKind.Swim, 0, 0, false, deep); } }
        public bool Crouched { get { return false; } }
        public bool HandsBusy { get { return true; } }

        public bool Drive(in BodyInput input, float dt, out Vector3 leave)
        {
            leave = Vector3.zero; var world = GameServices.World; if (body == null || !body.Root || world == null) return false; var cc = body.Controller; int n = Mathf.Clamp(Mathf.CeilToInt(dt * 90), 1, 12); float h = dt / n, level = 0;
            var w = CaveRig.BodyAt(body.Root.position); var flow = w ? w.CurrentAt(body.Root.position) : Vector3.zero; float load = body.HeavyLoad ? .4f : body.HandsFull ? .7f : 1; bool side = false;
            for (int i = 0; i < n; i++)
            {
                var p = body.Root.position; level = world.WaterAt(p); var want = s.Move(level - p.y, input.Look * Vector3.forward, input.Look * Vector3.right, input.Move, input.Jump, input.Low, input.Run, load, flow, h); var was = p; var f = cc.Move(want);
                if ((f & CollisionFlags.Sides) != 0) { side = true; var got = (body.Root.position - was) / h; s.Speed.x = got.x; s.Speed.z = got.z; } if ((f & CollisionFlags.Above) != 0) s.Speed.y = Mathf.Min(0, s.Speed.y);
            }
            float depth = level - body.Root.position.y; deep = depth > 1.75f;
            // up onto a bank or a jetty: against the edge at the surface, with the jump key
            if (input.Jump && side && depth < Swim.Float + .35f) { var a = input.Look * Vector3.forward; a.y = 0; leave = a.normalized * 2.6f + Vector3.up * Swim.Climb; return false; }
            if (depth < Swim.Out) { leave = s.Speed; return false; } return true;
        }
    }
}
