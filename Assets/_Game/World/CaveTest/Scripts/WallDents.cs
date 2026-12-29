using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// The dents of this cave on this machine. The host decides about every blow (Core, CaveOres) and sends the list,
    /// here it only becomes visible. The same dents in the same order give the same wall everywhere.
    public partial class World
    {
        readonly List<Dent> dents = new List<Dent>(); readonly Dictionary<MeshFilter, DentMesh> dented = new Dictionary<MeshFilter, DentMesh>(); readonly Dictionary<MeshFilter, Mesh> shown = new Dictionary<MeshFilter, Mesh>();
        readonly List<Scar> scars = new List<Scar>(); readonly List<MeshFilter> faces = new List<MeshFilter>(), near = new List<MeshFilter>(); readonly List<DentMesh> rock = new List<DentMesh>();
        public int Dented { get { return dents.Count; } }

        /// Can a pickaxe still break something off here: a wall with rock behind it, nothing hanging on it, and not at the deepest yet
        public bool CanDent(Vector3 p, Vector3 n)
        {
            if (!cave.Diggable(p, n) || plan != null && !plan.Bare(p, .35f)) return false; float deep; Dents.Push(dents, p, out deep); return deep < Cave.Deepest * .74f;
        }
        public void Dent(WallDent w)
        {
            var d = new Dent { at = w.Point, n = w.Normal, r = w.Radius, deep = w.Depth }; dents.Add(d);
            near.Clear(); rock.Clear(); foreach (var f in Around(d.at, d.r + .3f)) { DentMesh m; if (!dented.TryGetValue(f, out m) || shown[f] != f.sharedMesh) { m = Read(f.sharedMesh); dented[f] = m; shown[f] = f.sharedMesh; } near.Add(f); rock.Add(m); }
            int at = scars.FindIndex(x => x.Takes(d)); if (at < 0) { at = scars.Count; scars.Add(new Scar(d)); faces.Add(null); } scars[at].Add(d, dents, rock); Show(at); foreach (var f in near) if (dented[f].Add(d, scars)) Show(f, dented[f]);
        }
        /// The visible rock on the straight line that runs against n into the wall at p. The rock stands out of the wall that stops a player, and dents lie behind it
        public Vector3 Front(Vector3 p, Vector3 n)
        {
            const float before = .8f, max = 1.5f; var o = p + n * before; float best = max;
            foreach (var f in Around(p, .8f)) { DentMesh m; if (dented.TryGetValue(f, out m) && shown[f] == f.sharedMesh) best = DentMesh.Ray(m.v, m.t, o, -n, best); else { f.sharedMesh.GetVertices(tv); f.sharedMesh.GetTriangles(tt, 0); best = DentMesh.Ray(tv, tt, o, -n, best); } }
            for (int i = 0; i < scars.Count; i++) if ((scars[i].c - p).sqrMagnitude < 9) best = DentMesh.Ray(scars[i].v, scars[i].t, o, -n, best);
            return best < max ? o - n * best : p;
        }
        static readonly List<Vector3> tv = new List<Vector3>(); static readonly List<int> tt = new List<int>();
        IEnumerable<MeshFilter> Around(Vector3 p, float r)
        {
            foreach (var g in pieces.Values)
            {
                if (!g || !g.activeSelf) continue; var f = g.GetComponent<MeshFilter>(); if (f.sharedMesh && f.sharedMesh.bounds.SqrDistance(p) < r * r) yield return f;
                foreach (Transform c in g.transform) { var k = c.GetComponent<MeshFilter>(); if (k && k.sharedMesh && k.sharedMesh.bounds.SqrDistance(p) < r * r) yield return k; }
            }
        }
        static DentMesh Read(Mesh m) { var o = new DentMesh(); m.GetVertices(o.v); m.GetNormals(o.n); m.GetUVs(0, o.uv); m.GetColors(o.look); m.GetTriangles(o.t, 0); o.Start(); return o; }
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
            var m = shown[f]; if (!merged.Contains(m) || m.name != "dented")
            {
                // the first dent gets a mesh of its own: the old one still stops the players
                merged.Add(m); m = new Mesh { name = "dented", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.MarkDynamic(); merged.Add(m);
            }
            m.Clear(); m.SetVertices(d.v); m.SetNormals(d.n); m.SetUVs(0, d.uv); m.SetColors(d.look); m.SetTriangles(d.t, 0); m.RecalculateBounds(); f.sharedMesh = m; shown[f] = m;
        }
    }
}
