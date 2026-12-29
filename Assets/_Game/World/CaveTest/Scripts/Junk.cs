// Luzne graty w jaskini maja fizyke: mozna je przepychac, kopac, podniesc [E], rzucic [LPM], wysadzic dynamitem, a na wodzie plywaja.
using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    public partial class World
    {
        /// Masa, ksztalt (b pudelko, c wypukla bryla) i czy plywa
        static readonly Dictionary<string, string> Heavy = new Dictionary<string, string> { { "barrel", "14:b:1" }, { "drum", "22:b:0" }, { "crate", "15:b:1" }, { "jerry", "5:b:1" }, { "toolbox", "8:b:0" }, { "spool", "18:b:1" }, { "trash", "4:b:1" }, { "boots", "1.2:b:1" }, { "tyres", "16:b:1" }, { "sacks", "26:b:0" }, { "pallet", "12:b:1" }, { "radio", "2:b:0" }, { "ropecoil", "3:b:1" }, { "barrow", "20:b:0" }, { "lantern", "1.6:b:0" }, { "bench", "18:b:1" }, { "planks", "9:b:1" }, { "bones", "1:b:0" }, { "armchair", "24:b:1" }, { "brazier", "30:b:0" }, { "fern", "4:b:1" } };
        static readonly Dictionary<string, string> Called = new Dictionary<string, string> { { "drum", "drum" }, { "jerry", "canister" }, { "trash", "bin" }, { "tyres", "tyres" }, { "ropecoil", "rope" }, { "planks", "planks" }, { "fern", "plant" } };
        class Bit { public Loose l; public bool floats; public Lamp lamp; public Vector3 off; }
        readonly List<Bit> bits = new List<Bit>(); public int Bits { get { return bits.Count; } } public Loose hand; int turnB; readonly Collider[] close = new Collider[24];
        public int BitCount { get { return bits.Count; } }
        public Loose BitAt(int i) { return i >= 0 && i < bits.Count ? bits[i].l : null; }

        void Junk()
        {
            var l = new List<Transform>(); foreach (Transform t in deco) if (Heavy.ContainsKey(t.name)) l.Add(t);
            foreach (var t in l)
            {
                var a = Heavy[t.name].Split(':'); foreach (var c in t.GetComponents<Collider>()) DestroyImmediate(c); if (t.position.y < water - .3f) continue; var o = Loose.Make(t.gameObject, "loose:" + a[0] + ":" + a[1], null); string s; o.nice = Called.TryGetValue(t.name, out s) ? s : t.name; o.place = Loose.InCave; o.index = bits.Count; o.floats = a[2] == "1"; var b = new Bit { l = o, floats = o.floats };
                if (t.name == "lantern" || t.name == "brazier") { float bd = 1.8f; foreach (var x in look.lamps) { float d = (x.p - t.position).magnitude; if (d < bd && x.l && Mathf.Abs(x.p.x - t.position.x) + Mathf.Abs(x.p.z - t.position.z) < .5f) { bd = d; b.lamp = x; } } if (b.lamp != null) b.off = b.lamp.p - t.position; } bits.Add(b);
            }
        }
        /// Wybuch rozrzuca graty zamiast je niszczyc
        void Blow(Vector3 c, float r) { foreach (var b in bits) { if (!b.l || !b.l.gameObject.activeSelf) continue; var d = b.l.rb.worldCenterOfMass - c; float k = d.magnitude; if (k > r + 6.5f) continue; if (hand == b.l) LetFall(Vector3.zero); b.l.rb.WakeUp(); float v = Mathf.Lerp(15, 2.5f, k / (r + 6.5f)) * Mathf.Clamp(14 / (b.l.rb.mass + 6), .45f, 1.3f); b.l.rb.linearVelocity = (d.normalized + Vector3.up * .55f) * v; b.l.rb.angularVelocity = Random.insideUnitSphere * 9; } }
        void FixedUpdate()
        {
            if (water < -900) return; foreach (var b in bits) { if (!b.floats || !b.l || b.l.held) continue; var p = b.l.transform.position; float d = water - p.y; if (d < -.4f) continue; if (b.l.rb.IsSleeping()) { if (d > .12f) b.l.rb.WakeUp(); else continue; } float k = Mathf.Clamp01((d + .1f) * 2.2f); b.l.rb.AddForce(Vector3.up * (k * 13.5f + (k > 0 ? Mathf.Sin(Time.time * 1.3f + p.x) * .25f : 0)), ForceMode.Acceleration); b.l.rb.linearVelocity *= 1 - k * .045f; b.l.rb.angularVelocity *= 1 - k * .05f; }
        }
        void Tinker()
        {
            var pl = game.player; var p = pl.transform.position;
            // lampa jedzie razem z latarnia; co spadlo w otchlan, znika
            for (int i = 0; i < 12 && bits.Count > 0; i++) { turnB = (turnB + 1) % bits.Count; var b = bits[turnB]; if (!b.l) continue; if (b.l.transform.position.y < cave.Lowest - 12) { if (b.lamp != null && b.lamp.l) { Destroy(b.lamp.l.gameObject); b.lamp.alive = false; } Destroy(b.l.gameObject); } }
            foreach (var b in bits) if (b.lamp != null && b.l && b.lamp.l && (b.l.held || !b.l.rb.IsSleeping())) { b.lamp.p = b.l.transform.position + Vector3.up * b.off.y; b.lamp.l.transform.position = b.lamp.p; }
            if (!pl.locked && !pl.fly) { var v = pl.Want; int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * .22f, p + Vector3.up * 1.45f, .40f, close, 1 << Loose.Small); for (int i = 0; i < n; i++) { var r = close[i].attachedRigidbody; if (!r) continue; var d = r.worldCenterOfMass - p; d.y = 0; if (d.sqrMagnitude < 1e-4f) d = pl.transform.forward; var kick = d.normalized * Mathf.Max(1.1f, v.magnitude * .85f) + Vector3.up * .7f; if (Loose.Push != null && Loose.Push(r, kick)) continue; var l = r.GetComponent<Loose>(); if (!l || !l.light || l.held) continue; l.Kick(kick); } }
            if (!hand) return; if (!hand.gameObject.activeInHierarchy) { hand = null; return; } var c = pl.cam.transform; var want = c.position + c.forward * 1.25f + c.right * .22f - c.up * .3f; var q = want - hand.rb.worldCenterOfMass; if (q.magnitude > 2.6f || pl.locked || pl.Hanging || pl.Climbing) { LetFall(Vector3.zero); return; }
            hand.rb.linearVelocity = q * 13; hand.rb.angularVelocity *= .82f; if (Inp.Click && Cursor.lockState == CursorLockMode.Locked) LetFall(c.forward * Mathf.Lerp(11, 4.5f, Mathf.Clamp01(hand.rb.mass / 14)) + Vector3.up * 1.2f);
        }
        void LetFall(Vector3 v) { if (!hand) return; var h = hand; hand = null; h.Hold(false); h.rb.linearVelocity = v.sqrMagnitude > .1f ? v : Vector3.ClampMagnitude(h.rb.linearVelocity, 1.5f); if (v.sqrMagnitude > .1f) h.rb.angularVelocity = Random.insideUnitSphere * 5; }
        string Lift(out System.Action act)
        {
            act = null; if (hand) { act = () => LetFall(Vector3.zero); return "[E] Put down   [LMB] Throw"; } if (game.Net) return null; var c = game.player.cam.transform; RaycastHit h; if (!Physics.SphereCast(c.position, .10f, c.forward, out h, 2.5f)) return null; var l = h.rigidbody ? h.rigidbody.GetComponent<Loose>() : null; if (!l || l.rb.isKinematic || l.rb.mass > 19 || game.player.HandsFull) return null; act = () => { hand = l; l.Hold(true); }; return "[E] Pick up " + l.nice;
        }

        // ---------- znak rozpoznawczy hali ----------
        /// Rusty: ogromny krysztal na srodku hali. Flooded: slup wody lecacy ze stropu do jeziora.
        void Heart(Vector3 g)
        {
            bool a = P(.5f); float s = Rf(2.2f, 2.7f); if (Rust) { Crystal(g - Vector3.up * .5f, Vector3.up, s, a, false); Shine(g + Vector3.up * 4, a ? "crysb" : "crysa", 4.2f, null).haze = 4; for (int i = 0; i < 7; i++) { float an = i * .9f + Rf(-.2f, .2f); Vector3 q; var d = Dir(an); if (cave.Ground(g + d * Rf(2.2f, 3.6f) + Vector3.up * 2, out q)) Crystal(q, (Vector3.up + d * Rf(.25f, .7f)).normalized, Rf(.8f, 1.5f), a, i % 3 == 0); } for (int i = 0; i < 4; i++) Drop("shard" + cave.Ri(0, 5), g + Dir(i * 1.6f + Rf(0, .6f)) * Rf(3, 4.2f), Rf(0, 360), Rf(.7f, 1.2f), -9, false); }
            else { for (int i = 0; i < 6; i++) { float an = i * 1.05f; Drop(i % 2 == 0 ? "mite2" : "mite4", g + Dir(an) * (i == 0 ? 0 : Rf(1.6f, 3)), Rf(0, 360), i == 0 ? 1.9f : Rf(.7f, 1.3f), -9, false); if (i % 2 == 1) Candles(g + Dir(an + .5f) * Rf(2, 3.2f), Rf(1, 1.4f)); } Shine(g + Vector3.up * 3, "warm", .9f, null); }
            var o = new GameObject("Srodek hali"); o.transform.SetParent(deco, false); o.transform.position = g + Vector3.up * 2; var b = o.AddComponent<CapsuleCollider>(); b.radius = Rust ? s * .85f : 1.2f; b.height = 7; plots.Add(Lot(g, 0, 0, 0, Rust ? 3.4f : 2.8f, Rust ? 3.4f : 2.8f, -1, 6)); Take(g, Rust ? 4.2f : 3.6f); if (Wet) foreach (var x in cave.landmark.bumps) if (x.kind == BumpKind.Lake) { Column(x.p); break; }
        }
        void Column(Vector3 p)
        {
            Vector3 c; p.y = water + 1; if (cave.Sample(p) < .5f || !cave.Ceiling(p, out c) || c.y - water < 7) return; float H = c.y - water + .8f, w = Rf(.9f, 1.5f); const int K = 9; int R = 4 + Mathf.RoundToInt(H / 3); var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>(); var t = new List<int>(); var bend = new float[K]; for (int i = 0; i < K; i++) bend[i] = Rf(.75f, 1.25f); System.Func<int, int, Vector3> at = (r, i) => new Vector3(p.x, c.y + .8f - H * r / R, p.z) + Dir(i * 6.283f / K) * w * bend[i % K] * (.7f + .5f * r / R);
            for (int r = 0; r < R; r++) for (int i = 0; i < K; i++) { int o = v.Count; v.Add(at(r, i)); v.Add(at(r, i + 1)); v.Add(at(r + 1, i)); v.Add(at(r + 1, i + 1)); var no = Dir((i + .5f) * 6.283f / K); for (int k = 0; k < 4; k++) { n.Add(no); u.Add(new Vector2(.5f + ((i + (k & 1)) % 3 - 1) * .28f, r == 0 && k < 2 ? 0 : c.y + .8f - v[o + k].y)); } t.AddRange(new[] { o, o + 1, o + 2, o + 1, o + 3, o + 2 }); }
            var g = new GameObject("Wodospad"); g.transform.SetParent(transform, false); g.AddComponent<MeshFilter>().sharedMesh = Props.Build("slup wody", v, n, u, t.ToArray()); var m = g.AddComponent<MeshRenderer>(); if (!fm) { fm = Props.New("Fall", null); fm.SetColor("_Color", cave.spec.river); fm.SetFloat("_Self", .06f); } m.sharedMaterial = fm; m.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; splash.Add(new Vector4(p.x, water, p.z, w * 2)); Shine(new Vector3(p.x, water + 2.2f, p.z) + Flat(cave.landmark.pos - p) * (w + 1.2f), "river", 2, null).haze = 5; Shine(new Vector3(p.x, c.y - 3, p.z) + Flat(cave.landmark.pos - p) * (w + 1), "river", 1, null);
        }
    }
}
