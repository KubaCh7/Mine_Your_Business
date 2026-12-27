using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Bezwladne cialo gornika po upadku z wysoka. Kosci dostaja bryly, zderzenia i stawy, a po wstaniu wszystko znika.
    public class Ragdoll
    {
        public readonly Miner miner; readonly MinerPose b; readonly List<Rigidbody> all = new List<Rigidbody>(); readonly List<Joint> joints = new List<Joint>(); readonly List<Collider> cols = new List<Collider>(); static PhysicsMaterial skin;
        public Rigidbody Hips { get { return all[0]; } }
        /// Najszybsza czesc ciala: gdy prawie stoi, mozna wstawac
        public float Speed { get { float v = 0; foreach (var r in all) v = Mathf.Max(v, r.linearVelocity.magnitude); return v; } }
        /// Najwiekszy rozjazd stawu w metrach (dla testu)
        public float Torn { get { float d = 0; foreach (var j in joints) d = Mathf.Max(d, (j.transform.TransformPoint(j.anchor) - j.connectedBody.transform.TransformPoint(j.connectedAnchor)).magnitude); return d; } }

        public Ragdoll(Miner m, Vector3 speed, Vector3 spin)
        {
            miner = m; b = m.pose; m.Limp(true); if (!skin) skin = new PhysicsMaterial("Cialo") { dynamicFriction = .7f, staticFriction = .8f, bounciness = .12f }; float fat = 1 + .35f * Mathf.Max(0, m.Build);
            // stawy pamietaja uklad, w ktorym powstaly, wiec na chwile ustawiamy srodek ich zakresu, a potem wracamy do prawdziwej pozy
            var bones = m.transform.GetComponentsInChildren<Transform>(true); var turns = new Quaternion[bones.Length]; for (int i = 0; i < bones.Length; i++) turns[i] = bones[i].localRotation;
            var R = m.transform; Vector3 right = R.right, up = R.up, fwd = R.forward; Point(b.spine, b.neck, up); Point(b.neck, b.head, up);
            for (int i = 0; i < 2; i++) { var o = i == 0 ? right : -right; var u = (o * .75f - up * .65f + fwd * .1f).normalized; Point(b.ua[i], b.la[i], u); Point(b.la[i], b.ha[i], Quaternion.AngleAxis(65, Vector3.Cross(u, fwd)) * u); var t = (o * .12f - up * .82f + fwd * .57f).normalized; Point(b.th[i], b.sh[i], t); Point(b.sh[i], b.ft[i], Quaternion.AngleAxis(65, Vector3.Cross(t, -fwd)) * t); }
            Physics.SyncTransforms();
            var hips = Body(b.hips, 14); Box(b.hips, b.hips.position + up * .03f, new Vector3(.34f * fat, .2f, .26f * fat)); var torso = Body(b.spine, 18); Box(b.spine, b.spine.position + up * .2f, new Vector3(.38f * fat, .32f, .27f * fat)); var head = Body(b.head, 5); Ball(b.head, b.head.position + up * .2f, .17f);
            Socket(torso, hips, up, right, 20, 28, 18); Socket(head, torso, up, right, 30, 35, 25);
            for (int i = 0; i < 2; i++)
            {
                var u = Body(b.ua[i], 2.6f); Rod(b.ua[i], b.la[i].position, .06f, 0); var l = Body(b.la[i], 2); Rod(b.la[i], b.ha[i].position, .055f, .13f); var t = Body(b.th[i], 7); Rod(b.th[i], b.sh[i].position, .085f, 0); var s = Body(b.sh[i], 4.5f); Rod(b.sh[i], b.ft[i].position, .08f, .07f);
                Vector3 ud = b.la[i].position - b.ua[i].position, ld = b.ha[i].position - b.la[i].position, td = b.sh[i].position - b.th[i].position, sd = b.ft[i].position - b.sh[i].position;
                Socket(u, torso, ud, fwd, 40, 75, 75); Hinge(l, u, Vector3.Cross(ud, ld)); Socket(t, hips, td, right, 15, 55, 18); Hinge(s, t, Vector3.Cross(td, sd));
            }
            for (int i = 0; i < bones.Length; i++) bones[i].localRotation = turns[i]; Physics.SyncTransforms();
            foreach (var r in all) { r.isKinematic = false; r.linearVelocity = speed + Vector3.Cross(spin, r.worldCenterOfMass - b.hips.position); r.angularVelocity = spin; }
        }
        static void Point(Transform t, Transform end, Vector3 d) { t.rotation = Quaternion.FromToRotation(end.position - t.position, d) * t.rotation; }
        Rigidbody Body(Transform t, float mass)
        {
            var r = t.gameObject.AddComponent<Rigidbody>(); r.isKinematic = true; r.mass = mass; r.linearDamping = .05f; r.angularDamping = .6f; r.interpolation = RigidbodyInterpolation.Interpolate; r.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; r.solverIterations = 14; r.solverVelocityIterations = 4; r.maxDepenetrationVelocity = 2.5f; r.maxAngularVelocity = 14; all.Add(r); return r;
        }
        void Keep(Collider c) { c.sharedMaterial = skin; c.gameObject.layer = 2; cols.Add(c); }
        /// Kosci z pliku maja wlasne osie i skale, wiec wymiary przeliczamy na najblizsza os
        static int Axis(Transform t, Vector3 d) { d = t.InverseTransformDirection(d); float x = Mathf.Abs(d.x), y = Mathf.Abs(d.y), z = Mathf.Abs(d.z); return x > y && x > z ? 0 : y > z ? 1 : 2; }
        void Box(Transform t, Vector3 at, Vector3 size) { var R = miner.transform; var c = t.gameObject.AddComponent<BoxCollider>(); var s = Vector3.one * .2f; s[Axis(t, R.right)] = size.x; s[Axis(t, R.up)] = size.y; s[Axis(t, R.forward)] = size.z; c.center = t.InverseTransformPoint(at); c.size = s / t.lossyScale.x; Keep(c); }
        void Ball(Transform t, Vector3 at, float r) { var c = t.gameObject.AddComponent<SphereCollider>(); c.center = t.InverseTransformPoint(at); c.radius = r / t.lossyScale.x; Keep(c); }
        void Rod(Transform t, Vector3 end, float r, float more) { var c = t.gameObject.AddComponent<CapsuleCollider>(); var d = end - t.position; float l = d.magnitude + more; c.direction = Axis(t, d); c.center = t.InverseTransformPoint(t.position + d.normalized * l * .5f); c.radius = r / t.lossyScale.x; c.height = Mathf.Max(l, r * 2) / t.lossyScale.x; Keep(c); }
        void Socket(Rigidbody r, Rigidbody to, Vector3 twist, Vector3 swing, float tw, float s1, float s2)
        {
            var j = r.gameObject.AddComponent<CharacterJoint>(); j.anchor = Vector3.zero; j.axis = r.transform.InverseTransformDirection(twist).normalized; j.swingAxis = r.transform.InverseTransformDirection(swing).normalized; j.lowTwistLimit = new SoftJointLimit { limit = -tw }; j.highTwistLimit = new SoftJointLimit { limit = tw }; j.swing1Limit = new SoftJointLimit { limit = s1 }; j.swing2Limit = new SoftJointLimit { limit = s2 }; j.enableProjection = true; j.projectionDistance = .03f; j.projectionAngle = 20; j.connectedBody = to; joints.Add(j);
        }
        void Hinge(Rigidbody r, Rigidbody to, Vector3 axis) { var j = r.gameObject.AddComponent<HingeJoint>(); j.anchor = Vector3.zero; j.axis = r.transform.InverseTransformDirection(axis).normalized; j.limits = new JointLimits { min = -65, max = 65 }; j.useLimits = true; j.connectedBody = to; joints.Add(j); }

        /// Oddaje cialo animacji
        public void End()
        {
            foreach (var j in joints) if (j) Object.Destroy(j); foreach (var c in cols) if (c) { c.enabled = false; Object.Destroy(c); } foreach (var r in all) if (r) { r.isKinematic = true; r.interpolation = RigidbodyInterpolation.None; Object.Destroy(r); } if (miner) miner.Limp(false);
        }
    }
}
