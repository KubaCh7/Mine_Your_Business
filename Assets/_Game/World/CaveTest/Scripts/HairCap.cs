using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Fryzury w MinerCharacter.fbx maja na czubku otwor szerokosci ok. 5 cm. Zakrywamy go trojkatami na tych wierzcholkach, ktore juz sa,
    /// wiec wagi kosci i ksztalty (gruba i chuda postac) zostaja bez zmian. Wynik jest wspolny dla wszystkich postaci.
    public static class HairCap
    {
        static readonly Dictionary<Mesh, Mesh> done = new Dictionary<Mesh, Mesh>();

        public static Mesh Close(Mesh src)
        {
            Mesh m; if (!src || done.TryGetValue(src, out m) && m) return src ? done[src] : src; if (!src.isReadable) { Debug.LogWarning("CaveTest: model wlosow bez dostepu do siatki (Read/Write w MinerCharacter.fbx)"); return done[src] = src; }
            var v = src.vertices; float unit = src.bounds.size.magnitude; m = null;
            // wierzcholki w tym samym miejscu (rozne normalne) licza sie jako jeden
            var spot = new Dictionary<Vector3Int, int>(); var id = new int[v.Length]; for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] / (unit * 1e-4f)); if (!spot.TryGetValue(k, out id[i])) spot[k] = id[i] = i; }
            for (int s = 0; s < src.subMeshCount; s++)
            {
                // krawedzie, ktore maja scianke tylko z jednej strony, ukladaja sie w petle
                var t = new List<int>(src.GetTriangles(s)); var edge = new HashSet<long>(); for (int i = 0; i < t.Count; i++) edge.Add(Key(id[t[i]], id[t[i % 3 == 2 ? i - 2 : i + 1]]));
                var next = new Dictionary<int, int>(); var vert = new Dictionary<int, int>(); for (int i = 0; i < t.Count; i++) { int a = t[i], b = t[i % 3 == 2 ? i - 2 : i + 1]; if (id[a] == id[b] || edge.Contains(Key(id[b], id[a]))) continue; next[id[a]] = id[b]; vert[id[a]] = a; }
                bool added = false; while (next.Count > 0)
                {
                    int first = 0; foreach (var k in next.Keys) { first = k; break; } var loop = new List<int>(); int at = first, to; bool ring = false; while (next.TryGetValue(at, out to)) { next.Remove(at); loop.Add(vert[at]); at = to; if (at == first) { ring = true; break; } }
                    // otwor na szyje i twarz jest duzy, ten na czubku maly
                    if (!ring || loop.Count < 3) continue; var box = new Bounds(v[loop[0]], Vector3.zero); foreach (int i in loop) box.Encapsulate(v[i]); if (box.size.magnitude > unit * .2f) continue;
                    for (int i = 1; i + 1 < loop.Count; i++) { t.Add(loop[0]); t.Add(loop[i + 1]); t.Add(loop[i]); } added = true;
                }
                if (!added) continue; if (!m) { m = Object.Instantiate(src); m.name = src.name; } m.SetTriangles(t, s);
            }
            return done[src] = m ? m : src;
        }
        static long Key(int a, int b) { return (long)a << 32 | (uint)b; }
    }
}
