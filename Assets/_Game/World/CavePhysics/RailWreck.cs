using System;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    // What is left of a runaway cart lies across the rails. Whoever stands at it shoves it aside with E, and the way is free.
    // The host picks the side and the place, so it ends up in the same spot for everybody.
    public sealed class RailWreck : MonoBehaviour
    {
        // The model: half its length and width with the loose wheels, and the place of the big box in it
        const float HalfLong = 1.6f, HalfWide = 1.05f, High = 1.1f;
        // From the middle of the rails to the middle of the wreck: half a cart, half a wreck and a hand between them
        internal const float Clear = 1.75f; const float Most = 2.3f, Time_ = .9f, Reach = 1.3f, After = 8;

        internal int Key { get; private set; } internal bool Off { get; private set; }
        internal bool Sliding { get { return Off && Time.time - since < Time_; } }
        // Heard on every machine, when it starts to move
        public event Action<Vector3> Shoved;

        CaveRig rig; TrackPath track; float since = -99; Vector3 from, to, over, rail; Quaternion was, turn; bool hit;

        internal void Setup(CaveRig r, TrackPath t, int key, Vector3 at, Quaternion q)
        {
            rig = r; track = t; Key = key; var rb = gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true;
            CaveModels.Put("rv_cart_wreck", Vector3.zero, Quaternion.identity, Vector3.one, transform); Lay(at, q);
        }
        // Where the host has it, before anybody touched it
        internal void Lay(Vector3 at, Quaternion q) { if (Off) return; from = to = at; was = turn = q; transform.SetPositionAndRotation(at, q); }

        // ---------- the host ----------

        internal void AskShove(Vector3 who)
        {
            if (!RigNet.Host || Off) return; Vector3 at; Quaternion q; Aside(who, out at, out q); Shove(at, q); rig.net.Wreck(this, at, q);
            GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.ItemDrop, Position = transform.position, Radius = 16, SourceClientId = 0 });
        }

        // Away from whoever shoves. With rock right behind it, it goes to the side that has more room.
        void Aside(Vector3 who, out Vector3 at, out Quaternion q)
        {
            float s = track.Nearest(transform.position); var ahead = track.Along(s); var mid = track.At(s); var right = Vector3.Cross(Vector3.up, ahead).normalized;
            float side = Vector3.Dot(transform.position - who, right) >= 0 ? 1 : -1, here = Room(mid, ahead, right * side), there = Room(mid, ahead, -right * side);
            if (here < Clear + .3f && there > here) { side = -side; here = there; }
            at = mid + right * (side * Mathf.Clamp(here - HalfWide, Clear, Most)); RaycastHit h; var up = Vector3.up; if (Solid(at + Vector3.up * 1.4f, Vector3.down, 4, out h)) { at.y = Mathf.Min(h.point.y, mid.y + .4f); if (h.normal.y > .8f) up = h.normal; }
            // its long side along the rails, turned the shorter way
            var flat = Vector3.Cross(ahead, Vector3.up).normalized; q = Quaternion.LookRotation(flat, Vector3.up); if (Quaternion.Angle(q, transform.rotation) > 90) q = Quaternion.LookRotation(-flat, Vector3.up); q = Quaternion.FromToRotation(Vector3.up, up) * q;
        }
        // Metres from the middle of the rails to the wall
        static float Room(Vector3 mid, Vector3 ahead, Vector3 way)
        {
            float room = 5; RaycastHit h; for (int i = -1; i <= 1; i++) if (Solid(mid + ahead * (i * 1.1f) + Vector3.up * .8f, way, room, out h)) room = Mathf.Min(room, h.distance); return room;
        }
        // The nearest thing that stands firm: no player, no ore, no cart, not this wreck
        static bool Solid(Vector3 p, Vector3 way, float far, out RaycastHit best)
        {
            best = default(RaycastHit); bool any = false; foreach (var h in Physics.RaycastAll(p, way, far, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) if (!h.rigidbody && !(h.collider is CharacterController) && (!any || h.distance < best.distance)) { best = h; any = true; } return any;
        }

        // ---------- everybody ----------

        internal void Shove(Vector3 at, Quaternion q)
        {
            if (Off) return; Off = true; since = Time.time; from = transform.position; was = transform.rotation; to = at; turn = q; hit = false; rail = track.At(track.Nearest(at)); over = to - from; over.y = 0; over = over.sqrMagnitude > .01f ? over.normalized : Vector3.right; var s = Shoved; if (s != null) s(from);
        }

        // It rears up, slides over the rail and drops on the other side.
        internal void Tick()
        {
            if (!Off) return; float a = Time.time - since; if (a > Time_ + After) return; float t = Mathf.Clamp01(a / Time_), k = Mathf.SmoothStep(0, 1, t), arc = Mathf.Sin(t * Mathf.PI);
            transform.SetPositionAndRotation(Vector3.Lerp(from, to, k) + Vector3.up * (arc * .35f), Quaternion.AngleAxis(26 * arc, Vector3.Cross(Vector3.up, over)) * Quaternion.Slerp(was, turn, k)); Meet(t < 1);
        }

        // The local player in its way is bowled over, and nobody gets up inside it.
        void Meet(bool moving)
        {
            var body = GameServices.LocalBody; if (body == null || !body.Root || body.Down || body.Driver != null || !Touches(body.Root.position, .2f)) return;
            if (moving) { if (!hit && Vector3.Dot(body.Root.position - transform.position, over) > 0) { hit = true; rig.Trip(body, over * 3.2f + Vector3.up * 2.4f); } return; }
            if (body.Controller.enabled && Touches(body.Root.position, 0)) body.Teleport(rail + Vector3.up * .25f, body.Root.eulerAngles.y);
        }
        bool Touches(Vector3 p, float more)
        {
            var q = transform.InverseTransformPoint(p); return Mathf.Abs(q.x) < .75f + more && Mathf.Abs(q.z) < .95f + more && q.y > -1 && q.y < High - .15f;
        }

        // ---------- the local player ----------

        internal string Offer(Vector3 p, out Action act, out float d)
        {
            act = null; d = 99; if (Off) return null; var q = transform.InverseTransformPoint(p); if (Mathf.Abs(q.y) > 1.6f) return null;
            d = new Vector2(Mathf.Max(0, Mathf.Abs(q.x) - .75f), Mathf.Max(0, Mathf.Abs(q.z) - .95f)).magnitude; if (d > Reach) return null;
            act = () => rig.net.AskShove(this); return "[E] Shove it off the rails";
        }

        // Is the way of a cart over these rails free of it? For tests.
        public bool Free
        {
            get
            {
                Physics.SyncTransforms(); float s = track.Nearest(transform.position); foreach (var c in GetComponentsInChildren<Collider>()) for (float a = -3; a <= 3; a += .5f) { var ahead = track.Along(s + a); Vector3 push; float deep; if (Overlap(c, track.At(s + a) + Vector3.up * .75f, Quaternion.LookRotation(ahead), out push, out deep)) return false; } return true;
            }
        }
        static BoxCollider gauge;
        static bool Overlap(Collider c, Vector3 at, Quaternion q, out Vector3 push, out float deep)
        {
            if (!gauge) { gauge = new GameObject("Gauge").AddComponent<BoxCollider>(); gauge.isTrigger = true; gauge.size = new Vector3(OreCart.Wide, 1.1f, OreCart.Long); }
            return Physics.ComputePenetration(gauge, at, q, c, c.transform.position, c.transform.rotation, out push, out deep) && deep > .01f;
        }
        void OnDestroy() { if (gauge) Destroy(gauge.gameObject); }
    }
}
