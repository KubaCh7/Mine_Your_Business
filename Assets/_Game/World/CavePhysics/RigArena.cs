using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    // A place far away from the lobby with one of everything CaveRig makes, for the automated test (NetSmokeRig).
    // The same on every machine.
    public static class RigArena
    {
        public static readonly Vector3 O = new Vector3(400, 60, 0);
        public const float Slope = .07f, TrackLength = 44;
        public static OreCart TheCart; public static HangRope Swing; public static DownRope Shaft; public static WaterBody Pool, River; public static RopeRail Fence; public static RailWreck Wreck, Walled;
        static Transform root;

        public static void Build()
        {
            root = new GameObject("Rig arena").transform; CaveRig.Open(root, 4711);
            // a gap five metres wide with a rope over it
            Slab(-14, -2.5f, -4, 4, 0); Slab(2.5f, 14, -4, 4, 0); Slab(-3, 3, -4, 4, -12); Swing = CaveRig.HangingRope(O + new Vector3(0, 7.5f, 0), 6.7f);
            // a shaft ten metres deep
            Slab(-12, -2.5f, 26, 34, 0); Slab(2.5f, 8, 26, 34, 0); Slab(-2.5f, 2.5f, 26, 27.5f, 0); Slab(-2.5f, 2.5f, 32.5f, 34, 0); Slab(-4, 4, 26, 34, -10); Shaft = CaveRig.Descent(O + new Vector3(0, 3.5f, 30), O + new Vector3(-3.1f, 0, 30), O + new Vector3(0, -10, 30));
            // rails downhill
            var pts = new List<Vector3>(); for (int i = 0; i <= TrackLength; i++) pts.Add(Rail(i)); var mid = (Rail(-4) + Rail(TrackLength + 24)) * .5f; Box(mid - Vector3.up * .5f, new Vector3(TrackLength + 28, 1, 10), Quaternion.Euler(0, 0, -Mathf.Atan(Slope) * Mathf.Rad2Deg)); TheCart = CaveRig.Cart(CaveRig.Track(pts), 8);
            // a rope railing across a floor
            Slab(-10, 10, 74, 82, 0); Fence = CaveRig.Railing(new[] { O + new Vector3(0, 0, 75), O + new Vector3(0, 0, 78), O + new Vector3(0, 0, 81) });
            // still water and a stream
            Basin(92, -5); Pool = CaveRig.Water(new Bounds(O + new Vector3(8, -2.7f, 92), new Vector3(16, 4.6f, 10)), O.y - .4f); Basin(110, -3); River = CaveRig.Water(new Bounds(O + new Vector3(8, -1.7f, 110), new Vector3(16, 2.6f, 10)), O.y - .4f, p => new Vector3(0, 0, 1.2f));
            // two wrecks on level rails, one of them with a wall behind it
            Slab(-14, 14, 121, 131, 0); pts = new List<Vector3>(); for (int i = -12; i <= 12; i++) pts.Add(O + new Vector3(i, 0, 126)); var level = CaveRig.Track(pts); Box(O + new Vector3(7, 1.5f, 128.1f), new Vector3(6, 3, 1), Quaternion.identity);
            Wreck = CaveRig.Wreck(level, 1, O + new Vector3(-6, 0, 126), Quaternion.Euler(0, 70, 0)); Walled = CaveRig.Wreck(level, 2, O + new Vector3(7, 0, 126), Quaternion.Euler(0, 200, 0));
            Physics.SyncTransforms();
        }
        public static Vector3 Rail(float along) { return O + new Vector3(-22 + along, -along * Slope, 60); }
        static void Basin(float z, float deep) { Slab(-8, 0, z - 5, z + 5, 0); Slab(0, 16, z - 5, z + 5, deep); Slab(16, 17, z - 5, z + 5, .5f); Slab(0, 16, z - 6, z - 5, .5f); Slab(0, 16, z + 5, z + 6, .5f); }
        // Solid ground with its top at y
        static void Slab(float x0, float x1, float z0, float z1, float y) { float h = y < -1 ? 1 : 9; if (y == 0 && z0 >= 26 && z1 <= 34) h = 10.5f; Box(O + new Vector3((x0 + x1) * .5f, y - h * .5f, (z0 + z1) * .5f), new Vector3(x1 - x0, h, z1 - z0), Quaternion.identity); }
        static void Box(Vector3 c, Vector3 s, Quaternion q) { var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.transform.SetParent(root, false); g.transform.SetPositionAndRotation(c, q); g.transform.localScale = s; g.GetComponent<MeshRenderer>().sharedMaterial = CaveModels.mat; var m = g.GetComponent<MeshFilter>().mesh; var u = new Vector2[m.vertexCount]; for (int i = 0; i < u.Length; i++) u[i] = CaveModels.Uv("ro2", .6f); m.uv = u; }
        public static void Clear() { if (root) Object.Destroy(root.gameObject); }
    }
}
