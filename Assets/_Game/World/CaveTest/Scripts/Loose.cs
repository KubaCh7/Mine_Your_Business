using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Przedmiot z fizyka: mozna go potracic, podniesc [E], odlozyc i rzucic [lewy przycisk myszy]. Szklo tlucze sie o podloge.
    /// Etykieta z Blendera: loose:masa:ksztalt[:g]   b = pudelko, c = dokladna wypukla bryla (kubki, stolki), s = kula, g = szklo
    public class Loose : MonoBehaviour
    {
        public Rigidbody rb; public bool glass, held; public new bool light; public string nice = "it"; Vector3 home; Quaternion turn; float back = -1; MeshRenderer view; Collider col; public LobbyLife life; int naps, layer;
        /// Warstwa drobiazgow: gracz przez nie przechodzi. Hands = warstwa samego gracza.
        public const int Small = 27, Man = 26;
        static PhysicsMaterial wood, ball;
        static readonly Dictionary<string, string> Names = new Dictionary<string, string> { { "mug", "mug" }, { "beer", "beer" }, { "bot", "bottle" }, { "stool", "stool" }, { "duck", "duck" }, { "g_box", "box" }, { "bigbox", "crate" }, { "g_can", "can" }, { "g_lamp", "lantern" }, { "g_rope", "rope" }, { "g_tool", "toolbox" }, { "g_jerry", "canister" }, { "g_batt", "battery" }, { "g_torch", "flashlight" }, { "g_bag", "sack" }, { "g_plate", "plate" }, { "g_glass", "glass" }, { "g_ball", "ball" }, { "g_cone", "cone" }, { "helmet", "helmet" }, { "boots", "boots" }, { "radio", "radio" }, { "books", "books" }, { "burger", "burger" }, { "ramen", "ramen" }, { "guitar", "guitar" }, { "cue", "cue" }, { "chips", "chips" }, { "cards", "cards" }, { "ashtray", "ashtray" }, { "drum", "drum" }, { "barrel", "barrel" }, { "tyre", "tyre" }, { "frypan", "pan" }, { "wrench", "wrench" } };

        public static Loose Make(GameObject g, string tag, LobbyLife life)
        {
            var a = tag.Split(':'); var l = g.AddComponent<Loose>(); l.life = life; float m = float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture); l.glass = a.Length > 3 && a[3] == "g"; l.light = m < 3.5f; l.view = g.GetComponent<MeshRenderer>(); var mesh = g.GetComponent<MeshFilter>().sharedMesh; var b = mesh.bounds;
            if (!wood) { wood = new PhysicsMaterial("CaveTest drobiazg") { dynamicFriction = .55f, staticFriction = .6f, bounciness = .12f }; ball = new PhysicsMaterial("CaveTest bila") { dynamicFriction = .08f, staticFriction = .08f, bounciness = .75f, bounceCombine = PhysicsMaterialCombine.Maximum }; }
            if (a[2] == "s") { var c = g.AddComponent<SphereCollider>(); c.center = b.center; c.radius = Mathf.Max(b.extents.x, Mathf.Max(b.extents.y, b.extents.z)); l.col = c; c.sharedMaterial = ball; }
            else if (a[2] == "c") { var c = g.AddComponent<MeshCollider>(); c.convex = true; c.sharedMesh = mesh; l.col = c; c.sharedMaterial = wood; }
            else { var c = g.AddComponent<BoxCollider>(); c.center = b.center; c.size = b.size * .98f; l.col = c; c.sharedMaterial = wood; }
            var r = l.rb = g.AddComponent<Rigidbody>(); r.mass = m; r.interpolation = RigidbodyInterpolation.Interpolate; r.linearDamping = a[2] == "s" ? .35f : .05f; r.angularDamping = a[2] == "s" ? .6f : .25f; r.maxDepenetrationVelocity = 1.2f; r.maxAngularVelocity = 18; r.sleepThreshold = .02f; l.home = g.transform.localPosition; l.turn = g.transform.localRotation;
            // drobiazgi nie blokuja gracza, tylko sa przez niego kopane; ciezsze rzeczy sie przepycha
            l.layer = g.layer = l.light ? Small : g.layer; string n = g.name; foreach (var cutoff in new[] { "L_", "N9.", "P_", "Q_" }) if (n.StartsWith(cutoff)) n = n.Substring(cutoff.Length); foreach (var k in Names) if (n.StartsWith(k.Key)) { l.nice = k.Value; break; } r.Sleep(); return l;
        }
        /// Na starcie wszystko spi na swoim miejscu, dopoki ktos tego nie ruszy
        void FixedUpdate() { if (naps < 2) { naps++; rb.Sleep(); } else enabled = false; }
        /// Trzymany przedmiot nie moze zahaczac o gracza
        public void Hold(bool on) { held = on; rb.useGravity = !on; gameObject.layer = on ? Small : layer; if (on) rb.WakeUp(); }
        public void Kick(Vector3 v) { if (rb.isKinematic) return; rb.WakeUp(); rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, v, .6f); rb.angularVelocity += new Vector3(v.z, 0, -v.x) * 2.2f; }
        public void Home() { if (rb.isKinematic) return; gameObject.SetActive(true); transform.localPosition = home; transform.localRotation = turn; rb.linearVelocity = rb.angularVelocity = Vector3.zero; rb.Sleep(); view.enabled = true; col.enabled = true; back = -1; Hold(false); rb.Sleep(); }
        public bool Moved { get { return (transform.localPosition - home).sqrMagnitude > .01f; } }
        public bool Gone { get { return back > 0 || rb.isKinematic; } } // kinematyczne = przypiete w jadacym pociagu
        void OnCollisionEnter(Collision c) { if (glass && !held && !Gone && c.relativeVelocity.magnitude > 4.6f) Smash(); }
        public void Smash() { back = Time.time + 40; view.enabled = false; col.enabled = false; rb.linearVelocity = Vector3.zero; rb.Sleep(); foreach (Transform t in transform) t.gameObject.SetActive(false); life.Shards(transform.position); if (life.hand == this) life.hand = null; held = false; rb.useGravity = true; gameObject.layer = layer; }
        /// Rozbite szklo i rzeczy, ktore wpadly w przepasc, wracaja na miejsce
        public void Tick(Vector3 eye) { if (Gone) { if (Time.time > back && (home - eye).sqrMagnitude > 49) { foreach (Transform t in transform) t.gameObject.SetActive(true); Home(); } } else if (transform.position.y < -14) Home(); }
    }
}
