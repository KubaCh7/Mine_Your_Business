using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// The dents of this cave on this machine. The host decides about every blow (Core, CaveOres) and sends the list,
    /// here it only becomes visible. The same dents in the same order give the same wall everywhere.
    public partial class World
    {
        readonly List<Dent> dents = new List<Dent>(); readonly Dictionary<MeshFilter, DentMesh> dented = new Dictionary<MeshFilter, DentMesh>(); 
        readonly List<Scar> scars = new List<Scar>(); readonly List<MeshFilter> faces = new List<MeshFilter>(), near = new List<MeshFilter>(); readonly List<DentMesh> rock = new List<DentMesh>();
        /// Every blow changes a mesh as a whole, and a piece of the cave is far too big for that. So what is hit moves out of the piece into small meshes, cell by cell
        class Broken { public DentMesh all; public Mesh first, rest; public readonly List<Part> parts = new List<Part>(); public readonly List<MeshFilter> cells = new List<MeshFilter>(), backs = new List<MeshFilter>(); }
        class Part { public List<int> t = new List<int>(); public Bounds box; public bool hit, backed; }
        readonly Dictionary<MeshFilter, Broken> broken = new Dictionary<MeshFilter, Broken>(); readonly List<MeshFilter> whole = new List<MeshFilter>(); const float Cell = 2.5f;
        public int Dented { get { return dents.Count; } }

        /// Can a pickaxe still break something off here: a wall with rock behind it, nothing hanging on it, and not at the deepest yet
        public bool CanDent(Vector3 p, Vector3 n)
        {
            if (!cave.Diggable(p, n) || plan != null && !plan.Bare(p, .35f)) return false; float deep; Dents.Push(dents, p, out deep); return deep < Cave.Deepest * .74f;
        }
        public void Dent(WallDent w)
        {
            patchFrame = -1; var d = new Dent { at = w.Point, n = w.Normal, r = w.Radius, deep = w.Depth }; dents.Add(d);
            float reach = d.r * 1.5f + .4f; // as far as the face of a hollow looks for rock (Scar.Add)
            whole.Clear(); foreach (var f in Around(d.at, reach)) if (!dented.ContainsKey(f)) whole.Add(f); foreach (var f in whole) Break(f, d.at, reach); Support(d.at, reach + Margin);
            near.Clear(); rock.Clear(); foreach (var f in Around(d.at, reach)) { DentMesh m; if (dented.TryGetValue(f, out m)) { near.Add(f); rock.Add(m); } }
            int at = scars.FindIndex(x => x.Takes(d)); if (at < 0) { at = scars.Count; scars.Add(new Scar(d)); faces.Add(null); } scars[at].Add(d, dents, rock); Show(at); foreach (var f in near) if (dented[f].Add(d, scars)) { Show(f, dented[f]); foreach (var s in skins) if (s.f == f) { s.box = f.sharedMesh.bounds; break; } }
        }
        /// The visible rock on the straight line that runs against n into the wall at p. The rock stands out of the wall that stops a player, and dents lie behind it
        public Vector3 Front(Vector3 p, Vector3 n)
        {
            const float before = .8f, max = 1.5f; var o = p + n * before; Gather(p); float best = DentMesh.Ray(patch, patchT, o, -n, max);
            for (int i = 0; i < scars.Count; i++) if ((scars[i].c - p).sqrMagnitude < 9) best = DentMesh.Ray(scars[i].v, scars[i].t, o, -n, best);
            return best < max ? o - n * best : p;
        }
        /// The triangles of the rock within Reachable of patchAt. An ore asks for its wall about eight times in one frame, once for every small piece round it, and each time copying whole pieces of the cave with thousands of triangles made the game stutter
        readonly List<Vector3> patch = new List<Vector3>(); readonly List<int> patchT = new List<int>(); Vector3 patchAt; int patchFrame = -1; const float Reachable = 2.5f;
        void Gather(Vector3 p)
        {
            if (patchFrame == Time.frameCount && (p - patchAt).sqrMagnitude < 2.25f) return; patchFrame = Time.frameCount; patchAt = p; patch.Clear(); patchT.Clear(); Vector3 lo = p - Vector3.one * Reachable, hi = p + Vector3.one * Reachable;
            foreach (var f in Around(p, Reachable))
            {
                DentMesh m; List<Vector3> v = tv; List<int> t = tt; if (dented.TryGetValue(f, out m)) { v = m.v; t = m.t; } else { f.sharedMesh.GetVertices(tv); f.sharedMesh.GetTriangles(tt, 0); }
                for (int i = 0; i < t.Count; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]]; if (a.x < lo.x && b.x < lo.x && c.x < lo.x || a.x > hi.x && b.x > hi.x && c.x > hi.x || a.y < lo.y && b.y < lo.y && c.y < lo.y || a.y > hi.y && b.y > hi.y && c.y > hi.y || a.z < lo.z && b.z < lo.z && c.z < lo.z || a.z > hi.z && b.z > hi.z && c.z > hi.z) continue;
                    int k = patch.Count; patch.Add(a); patch.Add(b); patch.Add(c); patchT.Add(k); patchT.Add(k + 1); patchT.Add(k + 2);
                }
            }
        }
        static readonly List<Vector3> tv = new List<Vector3>(); static readonly List<int> tt = new List<int>();
        IEnumerable<MeshFilter> Around(Vector3 p, float r)
        {
            if (skins == null)
            {
                skins = new List<Skin>(); foreach (var g in pieces.Values)
                {
                    if (!g) continue; var f = g.GetComponent<MeshFilter>(); if (f.sharedMesh) skins.Add(new Skin { f = f, piece = g, box = f.sharedMesh.bounds });
                    foreach (Transform c in g.transform) { var k = c.GetComponent<MeshFilter>(); if (k && k.sharedMesh && c.name != Backs) skins.Add(new Skin { f = k, piece = g, box = k.sharedMesh.bounds }); }
                }
            }
            foreach (var s in skins) if (s.box.SqrDistance(p) < r * r && s.piece.activeSelf) yield return s.f;
        }
        /// Everything of the rock that is drawn, with the space it takes up: asking thousands of meshes for it at every blow is slow
        class Skin { public MeshFilter f; public GameObject piece; public Bounds box; }
        List<Skin> skins;
        Broken Cells(MeshFilter f)
        {
            Broken b; if (!broken.TryGetValue(f, out b))
            {
                b = new Broken { first = f.sharedMesh, all = Read(f.sharedMesh) }; var cells = new Dictionary<Vector3Int, Part>(); var v = b.all.v; var t = b.all.t;
                for (int k = 0; k < t.Count; k += 3)
                {
                    Vector3 x = v[t[k]], y = v[t[k + 1]], z = v[t[k + 2]]; var key = Vector3Int.FloorToInt((x + y + z) / (3 * Cell)); Part c; if (!cells.TryGetValue(key, out c)) { c = new Part { box = new Bounds(x, Vector3.zero) }; cells[key] = c; b.parts.Add(c); }
                    c.box.Encapsulate(x); c.box.Encapsulate(y); c.box.Encapsulate(z); c.t.Add(t[k]); c.t.Add(t[k + 1]); c.t.Add(t[k + 2]);
                }
                broken[f] = b;
            }
            return b;
        }
        /// Farther than a dent reaches, so a slanting look through a slit still ends at rock
        const float Margin = 1.2f; const string Backs = "Backing";
        /// The backing of the rock within r of p (see Cave.Backing). Every cell gets it once, and it never moves
        void Support(Vector3 p, float r)
        {
            whole.Clear(); foreach (var f in Around(p, r)) if (pieces.ContainsValue(f.gameObject)) whole.Add(f);
            foreach (var f in whole)
            {
                var b = Cells(f); foreach (var c in b.parts)
                {
                    if (c.backed || c.box.SqrDistance(p) >= r * r) continue; c.backed = true; var d = cave.Backing(b.all, c.t); if (d.t.Count == 0) continue; var g = new GameObject(Backs); g.transform.SetParent(f.transform, false); var k = g.AddComponent<MeshFilter>(); var draw = g.AddComponent<MeshRenderer>();
                    draw.sharedMaterial = skin; draw.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; var m = new Mesh { name = "backing", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; merged.Add(m); k.sharedMesh = m; Show(k, d); b.backs.Add(k);
                }
            }
        }
        /// The cells of this piece within r of p get meshes of their own. The first mesh still stops the players
        void Break(MeshFilter f, Vector3 p, float r)
        {
            var b = Cells(f);
            bool any = false; var old = f.GetComponent<MeshRenderer>(); var home = f.transform.parent == shell ? f.transform : f.transform.parent;
            foreach (var c in b.parts)
            {
                if (c.hit || c.box.SqrDistance(p) >= r * r) continue; c.hit = any = true; var part = new DentMesh(); var moved = new Dictionary<int, int>();
                foreach (int x in c.t) { int y; if (!moved.TryGetValue(x, out y)) { y = part.v.Count; moved[x] = y; part.v.Add(b.all.v[x]); part.n.Add(b.all.n[x]); part.uv.Add(b.all.uv[x]); part.look.Add(b.all.look[x]); } part.t.Add(y); }
                var g = new GameObject("Dented"); g.transform.SetParent(home, false); var k = g.AddComponent<MeshFilter>(); var draw = g.AddComponent<MeshRenderer>(); draw.sharedMaterial = old.sharedMaterial; draw.shadowCastingMode = old.shadowCastingMode; var m = new Mesh { name = "dented", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.MarkDynamic(); merged.Add(m);
                k.sharedMesh = m; part.Start(); dented[k] = part; b.cells.Add(k); Show(k, part); skins.Add(new Skin { f = k, piece = home.gameObject, box = m.bounds });
            }
            if (!any) return; if (!b.rest) { b.rest = Instantiate(b.first); b.rest.name = "rest"; merged.Add(b.rest); merged.Add(b.first); f.sharedMesh = b.rest; }
            tt.Clear(); foreach (var c in b.parts) if (!c.hit) tt.AddRange(c.t); b.rest.SetTriangles(tt, 0);
        }
        /// The piece has a new mesh, after a blast: the dents in the old one are gone
        void Mend(MeshFilter f)
        {
            patchFrame = -1; skins = null; Broken b; if (!broken.TryGetValue(f, out b)) return; broken.Remove(f); b.cells.AddRange(b.backs); foreach (var k in b.cells) { dented.Remove(k); merged.Remove(k.sharedMesh); Destroy(k.sharedMesh); k.gameObject.SetActive(false); k.transform.SetParent(null, false); Destroy(k.gameObject); }
            if (b.rest) { merged.Remove(b.rest); merged.Remove(b.first); Destroy(b.rest); Destroy(b.first); }
        }
        static DentMesh Read(Mesh m) { var o = new DentMesh(); m.GetVertices(o.v); m.GetNormals(o.n); m.GetUVs(0, o.uv); m.GetColors(o.look); m.GetTriangles(o.t, 0); return o; }
        /// The face of a hollow: for the eye only, like the blocks round it
        void Show(int i)
        {
            var s = scars[i]; var f = faces[i]; if (!f)
            {
                var g = new GameObject("Hollow"); g.transform.SetParent(shell, false); f = faces[i] = g.AddComponent<MeshFilter>(); var m = new Mesh { name = "hollow" }; m.MarkDynamic(); merged.Add(m); f.sharedMesh = m;
                var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = skin; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var k = f.sharedMesh; k.Clear(); k.SetVertices(s.v); k.SetNormals(s.no); k.SetUVs(0, s.uv); k.SetColors(s.look); k.SetTriangles(s.t, 0); k.RecalculateBounds();
        }
        void Show(MeshFilter f, DentMesh d)
        {
            var m = f.sharedMesh; m.Clear(); m.SetVertices(d.v); m.SetNormals(d.n); m.SetUVs(0, d.uv); m.SetColors(d.look); m.SetTriangles(d.t, 0); m.RecalculateBounds();
        }
    }
}
