using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// Crew quarters: as many are open as there are players on the server (one in the solo scene). The four above the bar take turns, in the order of Order; the other ten of the lobby model never open and get no furniture.
    /// Every machine counts PlayerRegistry on its own, nothing is sent. A quarter stays open while a player or a thing of the crew is in it.
    /// Only where they are counts, not what was open before: somebody who joins later sees the same quarters open as everybody else.
    public class Quarters : MonoBehaviour
    {
        /// Side of the ring in degrees and which half of it: the pair above the bar's front, then the pair around the corner
        static readonly Vector2Int[] Order = { new Vector2Int(0, 1), new Vector2Int(0, -1), new Vector2Int(-45, 1), new Vector2Int(-45, -1) };
        public const int Count = 4, Never = 99, None = -1; const string Shell = "L_N9.Kwatera_", Entry = "L_S09.Wejscie_4";
        /// For the self-tests that visit every quarter: all four stay open
        public static bool Everyone;
        class Room { public readonly List<GameObject> things = new List<GameObject>(); public readonly List<Lamp> lamps = new List<Lamp>(); public GameObject shutter; public bool open = true; }
        readonly Room[] rooms = new Room[Count]; Lobby lobby; float next; Mesh mesh; Material mat; readonly Collider[] found = new Collider[64];
        public bool IsOpen(int i) { return rooms[i].open; }
        public int Open { get { int n = 0; foreach (var r in rooms) if (r.open) n++; return n; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { Everyone = false; }

        /// Which quarter a point of the lobby lies in: 0-3 = one that can open, Never = one that stays shut, None = outside
        public static int At(Vector3 p)
        {
            float r = LobbyNew.Out(p); if (p.y < 4.1f || p.y > 7.9f || r < 22 || r > 33) return None; int side = Mathf.RoundToInt(Mathf.Atan2(p.z, p.x) * Mathf.Rad2Deg / 45) * 45; if (Mathf.Abs(side) == 180) return None;
            float a = side * Mathf.Deg2Rad; int half = Mathf.Cos(a) * p.z - Mathf.Sin(a) * p.x > 0 ? 1 : -1; int i = System.Array.IndexOf(Order, new Vector2Int(side, half)); return i < 0 ? Never : i;
        }
        /// Where somebody wakes up in a quarter that can open: the middle of its floor, free for 2.2 m around in all four, facing the way out
        public static void Middle(int i, out Vector3 p, out float yaw)
        {
            var o = Order[Mathf.Clamp(i, 0, Count - 1)]; float a = o.x * Mathf.Deg2Rad, half = o.y * 4.2f; const float Out = 25.6f, Floor = 4.4f;
            p = new Vector3(Mathf.Cos(a) * Out - Mathf.Sin(a) * half, Floor, Mathf.Sin(a) * Out + Mathf.Cos(a) * half); yaw = Mathf.Atan2(-Mathf.Cos(a), -Mathf.Sin(a)) * Mathf.Rad2Deg;
        }
        /// The bed of a quarter that can open (L_S09.Lozko of the lobby model): the middle of its mattress, and the way from the pillow at the inner end to the feet
        public static void Bed(int i, out Vector3 p, out float yaw)
        {
            var o = Order[Mathf.Clamp(i, 0, Count - 1)]; float a = o.x * Mathf.Deg2Rad, half = o.y > 0 ? 6.99f : -1.01f; const float Out = 29.35f, Top = 4.86f;
            p = new Vector3(Mathf.Cos(a) * Out - Mathf.Sin(a) * half, Top, Mathf.Sin(a) * Out + Mathf.Cos(a) * half); yaw = Mathf.Atan2(Mathf.Cos(a), Mathf.Sin(a)) * Mathf.Rad2Deg;
        }
        /// Network mode: what somebody who stands beside a bed and looks at it can do. null = no bed here
        public string Hint(Vector3 p, Transform eyes, out System.Action act)
        {
            act = null; var night = GameServices.Night; int i = At(p + Vector3.up * .5f); if (night == null || i < 0 || i >= Count || !rooms[i].open) return null;
            Bed(i, out var bed, out _); var to = bed - eyes.position; if (new Vector2(bed.x - p.x, bed.z - p.z).magnitude > 2.4f || Vector3.Angle(eyes.forward, to) > 38) return null;
            if (!night.Tired) return "You are not tired. One ride with the train first";
            foreach (var o in PlayerRegistry.All) if (night.BedOf(o.ClientId) == i) return "This bed is taken";
            var bill = GameServices.Quota; act = () => night.LieDown(i); return bill != null && bill.Open ? "[E] Go to sleep  (QUOTA NOT PAID: YOU WILL NOT WAKE UP)" : "[E] Go to sleep";
        }
        /// Is it a thing in a quarter (not its walls or its way in), and in which one
        public static int Holds(string model, Vector3 middle) { return model.StartsWith(Shell) || model == Entry || model.StartsWith("L_N9.Okna") || model.StartsWith("L_Dom_") || model.StartsWith("L_Klin_") || model.StartsWith("L_Naroznik_") ? None : At(middle); }

        /// Call when the lobby stands: things = what Holds gave a number, with that number
        public static Quarters Create(Lobby l, List<KeyValuePair<int, GameObject>> things)
        {
            var o = new GameObject("Quarters"); o.transform.SetParent(l.transform, false); var q = o.AddComponent<Quarters>(); q.lobby = l; for (int i = 0; i < Count; i++) q.rooms[i] = new Room();
            foreach (var t in things) q.rooms[t.Key].things.Add(t.Value); if (l.mirrors) foreach (var m in l.mirrors.all) { int i = At(m.localPosition); if (i >= 0 && i < Count) q.rooms[i].things.Add(m.gameObject); }
            foreach (var a in l.look.lamps) { int i = At(a.p); if (i >= 0 && i < Count) q.rooms[i].lamps.Add(a); }
            q.Shutters(); q.Tick(); return q;
        }
        /// A roller shutter in every way in
        void Shutters()
        {
            var steel = new Mt(0x565C63, .45f, .5f); var dark = new Mt(0x24272B, .4f, .4f); var red = new Mt(0xFF5030, .5f, 0, 1.4f); const float W = 2.1f, H = 2.84f; var s = new Slab();
            s.Box(new Vector3(0, H / 2, 0), new Vector3(W, H, .06f), dark); for (int i = 0; i < 14; i++) s.Box(new Vector3(0, .1f + (i + .5f) * .195f, 0), new Vector3(W, .16f, .12f), steel, .03f);
            s.Box(new Vector3(0, .05f, 0), new Vector3(W, .1f, .16f), dark, .02f); foreach (float d in new[] { -1f, 1f }) s.Box(new Vector3(0, 1.66f, d * .075f), new Vector3(.5f, .05f, .02f), red);
            mesh = s.Build("Shutter"); mat = Props.New("Boss", null); mat.SetFloat("_FloorY", BossRoom.Floor);
            foreach (Transform t in lobby.transform)
            {
                if (t.name != Entry) continue; int i = At(t.localPosition + Vector3.up); if (i == None) continue; var g = new GameObject("Shutter", typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider)); g.transform.SetParent(transform, false); g.transform.localPosition = t.localPosition + t.localRotation * new Vector3(0, 0, -.12f); g.transform.localRotation = t.localRotation;
                g.GetComponent<MeshFilter>().sharedMesh = mesh; g.GetComponent<MeshRenderer>().sharedMaterial = mat; var b = g.GetComponent<BoxCollider>(); b.center = new Vector3(0, H / 2, 0); b.size = new Vector3(W, H, .16f); if (i < Count) rooms[i].shutter = g;
            }
        }
        void OnDestroy() { if (mesh) Destroy(mesh); if (mat) Destroy(mat); }
        void Update() { if (Time.time < next) return; next = Time.time + .5f; Tick(); }
        void Tick()
        {
            int want = Everyone ? Count : lobby.game.Net ? Mathf.Clamp(PlayerRegistry.All.Count, 1, Count) : 1;
            for (int i = 0; i < Count; i++)
            {
                var r = rooms[i]; bool on = i < want || Used(i); if (on != r.open) { r.open = on; foreach (var a in r.lamps) a.alive = on; if (on) foreach (var g in r.things) Show(g, true); }
                if (r.shutter && r.shutter.activeSelf == on) r.shutter.SetActive(!on);
                // again on every tick: tidying the lobby wakes loose things up. One that was carried out of the quarter stays where it is.
                if (!on) foreach (var g in r.things) if (g && g.activeSelf && (!g.GetComponent<Loose>() || At(g.transform.localPosition) == i)) Show(g, false);
            }
        }
        static void Show(GameObject g, bool on) { if (g && g.activeSelf != on) g.SetActive(on); }
        /// Is somebody, or something of the crew (ore, tools, bottles), still inside
        bool Used(int i)
        {
            foreach (var p in PlayerRegistry.All) if (p != null && p.Body && In(i, p.Body.position + Vector3.up * .9f)) return true;
            float a = Order[i].x * Mathf.Deg2Rad, half = Order[i].y * 4; var mid = new Vector3(Mathf.Cos(a) * 27.4f - Mathf.Sin(a) * half, 6, Mathf.Sin(a) * 27.4f + Mathf.Cos(a) * half);
            int n = Physics.OverlapBoxNonAlloc(transform.TransformPoint(mid), new Vector3(5.6f, 1.7f, 4), found, transform.rotation * Quaternion.Euler(0, -Order[i].x, 0), ~0, QueryTriggerInteraction.Ignore);
            for (int k = 0; k < n; k++) { if (found[k] is CharacterController) continue; var thing = found[k].GetComponentInParent<Unity.Netcode.NetworkObject>(); if (thing && !thing.IsPlayerObject && In(i, thing.transform.position + Vector3.up * .2f)) return true; }
            return false;
        }
        /// Behind the shutter of that quarter or in its way in. Somebody who leans on the shutter from outside is not.
        bool In(int i, Vector3 world)
        {
            var p = transform.InverseTransformPoint(world); var s = rooms[i].shutter;
            if (s)
            {
                float a = Order[i].x * Mathf.Deg2Rad; var q = Quaternion.Inverse(s.transform.localRotation) * (p - s.transform.localPosition);
                float deep = q.z * Mathf.Sign((Quaternion.Inverse(s.transform.localRotation) * new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a))).z);
                if (Mathf.Abs(q.x) < 1.2f && q.y > -.3f && q.y < 2.9f && deep < 1) return deep > -.3f;
            }
            return At(p) == i;
        }
    }
}
