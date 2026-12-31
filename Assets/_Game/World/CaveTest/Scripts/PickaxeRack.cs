using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// Network game: the rack in front of the lift where the crew's pickaxes hang at the start of a run. Every machine builds the same one; the pickaxes on it belong to the network (LooseKeeper).
    /// Its place is LobbyPlaces.PickaxeRack. The front is local -Z, towards the way from the square to the lift.
    public class PickaxeRack : MonoBehaviour
    {
        public const int Hooks = 4;
        // The head of a pickaxe is 71 cm wide and hangs along the rack. Middle = height of the middle of a pickaxe, Out = how far in front of the board it hangs, HeadLow = the underside of its head above the middle, Handle = the handle beside it.
        const float Step = .77f, Middle = 1.15f, Out = -.09f, HeadLow = .33f, Handle = -.07f, Peg = .02f, Wide = 3.1f, High = 2.05f;
        /// LooseItem.ServerPlace hangs the middle of a pickaxe this far above the hook
        const float Hang = .347f;
        readonly List<Object> made = new List<Object>();

        /// Where pickaxe i hangs, for IGoods.ServerPlace: turned upside down like the hook of the shop, so it hangs with the head up
        public static void Hook(int i, out Vector3 surface, out Quaternion rotation)
        {
            Vector3 p, size; float yaw, front; Lobby.Place(LobbyPlaces.PickaxeRack, out p, out yaw, out size, out front); var q = Quaternion.Euler(0, yaw, 0);
            surface = p + q * new Vector3(X(i), Middle - Hang, Out); rotation = q * Quaternion.Euler(0, 90, 0) * Quaternion.Euler(180, 0, 0);
        }
        static float X(int i) { return (i - (Hooks - 1) * .5f) * Step; }

        public static PickaxeRack Create(Lobby l)
        {
            Vector3 p, size; float yaw, front; if (!Lobby.Place(LobbyPlaces.PickaxeRack, out p, out yaw, out size, out front)) return null; var o = new GameObject("Pickaxe rack"); o.transform.SetParent(l.transform, false); o.transform.localPosition = p; o.transform.localRotation = Quaternion.Euler(0, yaw, 0); var r = o.AddComponent<PickaxeRack>(); r.Build(l); return r;
        }
        void Build(Lobby l)
        {
            var frame = new Mt(0x2C2E31, .6f, .4f); var steel = new Mt(0x6B7078, .6f, .6f); var wood = new Mt(0x6A4A2C, .25f); var dark = new Mt(0x553A22, .25f); var paint = new Mt(0xD9982B, .4f, .1f); var lit = new Mt(0xFFC27A, .5f, 0, 2.2f); var s = new Slab();
            // the feet go into the ground, which is not quite level here
            foreach (float d in new[] { -1f, 1f }) { float x = d * (Wide / 2 - .06f); s.Box(new Vector3(x, High / 2 - .06f, .08f), new Vector3(.12f, High + .12f, .12f), frame, .02f); s.Box(new Vector3(x, -.02f, 0), new Vector3(.16f, .16f, .45f), frame, .02f); }
            for (int i = 0; i < 4; i++) s.Box(new Vector3(0, .62f + i * .3f, .07f), new Vector3(Wide - .24f, .28f, .05f), i % 2 == 0 ? wood : dark, .012f);
            // the roof board with a lamp under its edge
            s.Box(new Vector3(0, High, -.02f), new Vector3(Wide, .1f, .34f), paint, .02f); s.Box(new Vector3(0, High - .065f, -.13f), new Vector3(Wide - .5f, .03f, .05f), lit);
            for (int i = 0; i < Hooks; i++) for (int e = -1; e <= 1; e += 2)
                {
                    // two pegs under the head, one on each side of the handle, with their ends turned up
                    var a = new Vector3(X(i) + Handle + e * .1f, Middle + HeadLow - Peg, .05f); var b = new Vector3(a.x, a.y, Out - .09f); s.Pipe(a, b, Peg, Peg, 8, steel); s.Pipe(b + Vector3.down * Peg, b + Vector3.up * .05f, Peg, Peg, 8, steel);
                }
            var mesh = s.Build("Pickaxe rack"); made.Add(mesh); var mat = Props.New("Boss", null); mat.SetFloat("_FloorY", BossRoom.Floor); made.Add(mat);
            var body = new GameObject("Frame", typeof(MeshFilter), typeof(MeshRenderer)); body.transform.SetParent(transform, false); body.GetComponent<MeshFilter>().sharedMesh = mesh; body.GetComponent<MeshRenderer>().sharedMaterial = mat;
            // behind the pickaxes only, so nothing is between them and the player
            gameObject.layer = 29; // props: voices pass, VoiceWalls only counts the Default layer
            var box = gameObject.AddComponent<BoxCollider>(); box.center = new Vector3(0, High / 2, .085f); box.size = new Vector3(Wide, High, .11f);
            var lamp = new GameObject("Swiatlo").AddComponent<Light>(); lamp.transform.SetParent(transform, false); lamp.transform.localPosition = new Vector3(0, High - .15f, -.75f); lamp.type = LightType.Point; lamp.color = new Color(1, .76f, .48f); lamp.intensity = 3; lamp.range = 6; lamp.shadows = LightShadows.None; lamp.enabled = false;
            l.look.lamps.Add(new Lamp { l = lamp, i = 3, p = lamp.transform.position, f = Flick.Steady, glow = 0 });
        }
        void OnDestroy() { foreach (var x in made) if (x) Destroy(x); }
    }
}
