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

    /// Ubrania w MinerCharacter.fbx miejscami leza dokladnie na sobie (kamizelka i podkoszulek koncza sie pod szyja na tej samej wysokosci),
    /// wiec karta graficzna co klatke losuje, ktore widac, i postac miga. Kazda warstwa jest tu o kilka mm grubsza od tej pod spodem.
    /// Przesuniecie idzie po wspolnych wierzcholkach, wiec nie robi szpar, a wagi kosci i ksztalty zostaja bez zmian.
    public static class Layers
    {
        /// Milimetry na zewnatrz. Liczby sa dobrane do modelu: przy tych zadna para ubran nie lezy na sobie w zadnej budowie ciala. Brak wpisu = 0
        static readonly Dictionary<string, float> Out = new Dictionary<string, float>
        {
            { "Hair", 1 }, { "Shoes", 1 }, { "Gloves", 1 }, { "Neck", 1 }, { "Vest", 6 }, { "Bottom", 1 }, { "Bottom_Jeans", 4 }, { "Bottom_Overalls", 5 },
            { "Eyewear", 2 }, { "Belt", 5 }, { "Hat", 3 }, { "Back", 7 }
        };
        static readonly Dictionary<Mesh, Mesh> done = new Dictionary<Mesh, Mesh>();

        public static float Of(string part) { float mm; return Out.TryGetValue(part, out mm) || Out.TryGetValue(part.Split('_')[0], out mm) ? mm : 0; }

        /// metre = ile jednostek siatki ma metr
        public static Mesh Lift(Mesh src, string part, float metre)
        {
            float by = Of(part) * .001f * metre; if (!src || by <= 0) return src; Mesh m; if (done.TryGetValue(src, out m) && m) return m; if (!src.isReadable) { Debug.LogWarning("CaveTest: model ubrania bez dostepu do siatki: " + part); return src; }
            var v = src.vertices; var spot = new Dictionary<Vector3Int, int>(); var id = new int[v.Length]; var faces = new List<List<Vector3>>();
            for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] / (metre * 1e-5f)); if (!spot.TryGetValue(k, out id[i])) { spot[k] = id[i] = faces.Count; faces.Add(new List<Vector3>()); } }
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var t = src.GetTriangles(s); for (int i = 0; i < t.Length; i += 3)
                {
                    // dluga, waska scianka ma malutkie pole, a Vector3.normalized zeruje krotkie wektory
                    var n = Vector3.Cross((v[t[i + 1]] - v[t[i]]) * (100 / metre), (v[t[i + 2]] - v[t[i]]) * (100 / metre)); float size = n.magnitude; if (size < 1e-5f) continue; n /= size;
                    for (int k = 0; k < 3; k++) { var all = faces[id[t[i + k]]]; if (!all.Exists(q => Vector3.Dot(q, n) > .999f)) all.Add(n); }
                }
            }
            // kazda scianka ma sie odsunac o tyle samo, wiec rog idzie dalej niz srodek sciany
            var move = new Vector3[faces.Count]; for (int i = 0; i < move.Length; i++)
            {
                var way = Vector3.zero; foreach (var n in faces[i]) way += n; float size = way.magnitude; if (size < 1e-3f) continue; way /= size; float least = 1; foreach (var n in faces[i]) least = Mathf.Min(least, Vector3.Dot(way, n)); move[i] = way * (by / Mathf.Max(least, .35f));
            }
            for (int i = 0; i < v.Length; i++) v[i] += move[id[i]]; m = Object.Instantiate(src); m.name = src.name; m.vertices = v; m.RecalculateBounds(); return done[src] = m;
        }
    }
}
