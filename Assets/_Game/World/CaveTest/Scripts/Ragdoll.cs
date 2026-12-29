using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Bezwladne cialo gornika po upadku z wysoka. Kosci dostaja bryly, zderzenia i stawy, a po wstaniu wszystko znika.
    /// Drive to "miesnie": sila rosnie od 0 do 1 i cialo samo podnosi sie do stania, bez zadnej animacji.
    public class Ragdoll
    {
        public readonly Miner miner; readonly MinerPose b; readonly List<Rigidbody> all = new List<Rigidbody>(); readonly List<Joint> joints = new List<Joint>(); readonly List<Collider> cols = new List<Collider>(); static PhysicsMaterial skin;
        public Rigidbody Hips { get { return all[0]; } }
        /// Najszybsza czesc ciala: gdy prawie stoi, mozna wstawac
        public float Speed { get { float v = 0; foreach (var r in all) v = Mathf.Max(v, r.linearVelocity.magnitude); return v; } }
        /// Najwiekszy rozjazd stawu w metrach (dla testu)
        public float Torn { get { float d = 0; foreach (var j in joints) d = Mathf.Max(d, (j.transform.TransformPoint(j.anchor) - j.connectedBody.transform.TransformPoint(j.connectedAnchor)).magnitude); return d; } }

        // ---------- miesnie ----------
        class Muscle { public Rigidbody r; public Vector3 axis; public Quaternion rel; public int limb = -1; } readonly List<Muscle> muscles = new List<Muscle>(); readonly Vector3[] aim = new Vector3[8]; float thigh, shin, hipUp; Quaternion headRel;
        // kierunki kosci w kucki i na stojaco: ramie P, L, przedramie P, L, udo P, L, lydka P, L (x = na zewnatrz, y = gora, z = przod)
        static readonly Vector3[] Low = { new Vector3(.65f, -.45f, -.45f).normalized, new Vector3(.35f, -.8f, .35f).normalized, new Vector3(.35f, -.35f, .85f).normalized, new Vector3(.03f, -.75f, -.62f).normalized }, High = { new Vector3(.32f, -.95f, .02f).normalized, new Vector3(.14f, -.97f, .2f).normalized, new Vector3(.05f, -1, .06f).normalized, new Vector3(.03f, -1, -.1f).normalized };
        const float Ankle = .125f, Chase = .35f;
        /// Kierunek patrzenia glowy, gora glowy = gora obrazu
        public Quaternion HeadTurn { get { return b.head.rotation * Quaternion.Inverse(headRel); } }
        /// 1 = tulow pionowo
        public float Upright { get { return (Hips.rotation * Quaternion.Inverse(muscles[0].rel) * Vector3.up).y; } }
        /// Pierwsza ziemia pod biodrami
        public bool Ground(float reach, out float y) { RaycastHit h; bool on = Physics.Raycast(Hips.worldCenterOfMass + Vector3.up * .1f, Vector3.down, out h, reach + .1f, MinerBody.Solid, QueryTriggerInteraction.Ignore); y = h.point.y; return on; }
        /// Szarpniecie calym cialem: przesuniecie i obrot
        public void Throw(Vector3 v, Vector3 spin) { foreach (var r in all) { r.WakeUp(); r.AddForce(v, ForceMode.VelocityChange); } Hips.AddTorque(spin, ForceMode.VelocityChange); all[1].AddTorque(spin, ForceMode.VelocityChange); }
        /// Jeden krok fizyki. power = sila miesni, tall = 0 kucki, 1 stoi, face = w ktora strone sie ustawia, walk = predkosc w poziomie
        public void Drive(float power, float tall, Quaternion face, Vector3 walk)
        {
            if (power <= 0) return; for (int i = 0; i < 4; i++) { var d = Vector3.Slerp(Low[i], High[i], tall); aim[i * 2] = d; aim[i * 2 + 1] = new Vector3(-d.x, d.y, d.z); }
            foreach (var m in muscles)
            {
                var r = m.r; r.WakeUp(); r.AddForce(-Physics.gravity * (power * .95f), ForceMode.Acceleration); Vector3 axis; float deg;
                if (m.limb >= 0) { Vector3 now = r.rotation * m.axis, to = face * aim[m.limb]; axis = Vector3.Cross(now, to); deg = Vector3.Angle(now, to); if (axis.sqrMagnitude < 1e-6f) axis = face * Vector3.right; }
                else { float lean = (1 - tall) * (r == Hips ? 17 : r == all[1] ? 31 : 0); (face * Quaternion.Euler(lean, 0, 0) * m.rel * Quaternion.Inverse(r.rotation)).ToAngleAxis(out deg, out axis); if (deg > 180) { deg = 360 - deg; axis = -axis; } if (deg < .01f || float.IsInfinity(axis.x)) { deg = 0; axis = Vector3.up; } }
                r.AddTorque((axis.normalized * Mathf.Min(deg * Mathf.Deg2Rad / .18f, 7) - r.angularVelocity) * (power * Chase), ForceMode.VelocityChange);
            }
            // biodra ida na taka wysokosc, na jaka pozwalaja zgiete nogi, wiec stopy zostaja na ziemi
            float y; if (!Ground(1.6f, out y)) return; y += Ankle + hipUp - aim[4].y * thigh - aim[6].y * shin; var want = new Vector3(walk.x, Mathf.Clamp((y - b.hips.position.y) / .2f, -1, 1.2f), walk.z); var dv = Vector3.ClampMagnitude(want - Hips.linearVelocity, 4) * (power * .4f); Hips.AddForce(dv, ForceMode.VelocityChange); all[1].AddForce(dv * .7f, ForceMode.VelocityChange);
        }

        /// Stopy nie maja wlasnych bryl i zostaja tak, jak byly w locie (palce w dol). Przy wstawaniu ustawiaja sie plasko, zeby nie wchodzily w ziemie
        public void Feet(float k, Quaternion face)
        {
            for (int i = 0; i < 2; i++) { var now = b.toe[i].position - b.ft[i].position; if (now.sqrMagnitude < 1e-6f) continue; var to = face * new Vector3(i == 0 ? .06f : -.06f, -.6f, .8f); b.ft[i].rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(now, to), k) * b.ft[i].rotation; }
        }
        /// Najnizszy palec nad ziemia w metrach (dla testu)
        public float Toes { get { float y; return Ground(1.6f, out y) ? Mathf.Min(b.toe[0].position.y, b.toe[1].position.y) - y : 9; } }

        public Ragdoll(Miner m, Vector3 speed, Vector3 spin)
        {
            miner = m; b = m.pose; m.Limp(true); if (!skin) skin = new PhysicsMaterial("Cialo") { dynamicFriction = .7f, staticFriction = .8f, bounciness = .12f }; float fat = 1 + .35f * Mathf.Max(0, m.Build);
            // stawy pamietaja uklad, w ktorym powstaly, wiec na chwile ustawiamy srodek ich zakresu, a potem wracamy do prawdziwej pozy
            var bones = m.transform.GetComponentsInChildren<Transform>(true); var turns = new Quaternion[bones.Length]; for (int i = 0; i < bones.Length; i++) turns[i] = bones[i].localRotation;
            var R = m.transform; Vector3 right = R.right, up = R.up, fwd = R.forward; Point(b.spine, b.neck, up); Point(b.neck, b.head, up);
            for (int i = 0; i < 2; i++) { var o = i == 0 ? right : -right; var u = (o * .75f - up * .65f + fwd * .1f).normalized; Point(b.ua[i], b.la[i], u); Point(b.la[i], b.ha[i], Quaternion.AngleAxis(65, Vector3.Cross(u, fwd)) * u); var t = (o * .12f - up * .82f + fwd * .57f).normalized; Point(b.th[i], b.sh[i], t); Point(b.sh[i], b.ft[i], Quaternion.AngleAxis(65, Vector3.Cross(t, -fwd)) * t); }
            Physics.SyncTransforms(); headRel = Quaternion.Inverse(R.rotation) * b.head.rotation; thigh = (b.sh[0].position - b.th[0].position).magnitude; shin = (b.ft[0].position - b.sh[0].position).magnitude; hipUp = Vector3.Dot(b.hips.position - b.th[0].position, up);
            var hips = Body(b.hips, 14); Box(b.hips, b.hips.position + up * .03f, new Vector3(.34f * fat, .2f, .26f * fat)); var torso = Body(b.spine, 18); Box(b.spine, b.spine.position + up * .2f, new Vector3(.38f * fat, .32f, .27f * fat)); var head = Body(b.head, 5); Ball(b.head, b.head.position + up * .2f, .17f);
            foreach (var r in all) muscles.Add(new Muscle { r = r, rel = Quaternion.Inverse(R.rotation) * r.transform.rotation }); Socket(torso, hips, up, right, 20, 28, 18); Socket(head, torso, up, right, 30, 35, 25);
            for (int i = 0; i < 2; i++)
            {
                var u = Body(b.ua[i], 2.6f); Rod(b.ua[i], b.la[i].position, .06f, 0); var l = Body(b.la[i], 2); Rod(b.la[i], b.ha[i].position, .055f, .13f); var t = Body(b.th[i], 7); Rod(b.th[i], b.sh[i].position, .085f, 0); var s = Body(b.sh[i], 4.5f); Rod(b.sh[i], b.ft[i].position, .08f, .125f);
                Vector3 ud = b.la[i].position - b.ua[i].position, ld = b.ha[i].position - b.la[i].position, td = b.sh[i].position - b.th[i].position, sd = b.ft[i].position - b.sh[i].position;
                Limb(u, ud, i); Limb(l, ld, 2 + i); Limb(t, td, 4 + i); Limb(s, sd, 6 + i); Socket(u, torso, ud, fwd, 40, 75, 75); Hinge(l, u, Vector3.Cross(ud, ld)); Socket(t, hips, td, right, 15, 55, 18); Hinge(s, t, Vector3.Cross(td, sd));
            }
            for (int i = 0; i < bones.Length; i++) bones[i].localRotation = turns[i]; Physics.SyncTransforms();
            // szybkie cialo (pociag) sprawdza cala droge, zeby nie przeleciec przez sciane
            if (speed.sqrMagnitude > 64) for (int i = 0; i < 3; i++) all[i].collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            foreach (var r in all) { r.isKinematic = false; r.linearVelocity = speed + Vector3.Cross(spin, r.worldCenterOfMass - b.hips.position); r.angularVelocity = spin; }
        }
        void Limb(Rigidbody r, Vector3 d, int k) { muscles.Add(new Muscle { r = r, axis = r.transform.InverseTransformDirection(d).normalized, limb = k }); }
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

        // ---------- cialo, ktore na czyms wisi albo dokads plynie ----------
        readonly Rigidbody[] pins = new Rigidbody[2];
        /// Rece nad glowa: zwykle barki tak daleko nie siegaja i cialo wisialoby glowa w dol
        public void Hang()
        {
            for (int i = 0; i < 2; i++) { var j = b.ua[i].GetComponent<CharacterJoint>(); if (!j) continue; j.lowTwistLimit = new SoftJointLimit { limit = -170 }; j.highTwistLimit = new SoftJointLimit { limit = 170 }; j.swing1Limit = new SoftJointLimit { limit = 175 }; j.swing2Limit = new SoftJointLimit { limit = 175 }; }
        }
        /// Trzyma nadgarstek (0 = prawy) w tym miejscu. Reszta ciala zwisa
        public void Pin(int side, Vector3 wrist)
        {
            var p = pins[side]; if (p) { p.MovePosition(wrist); return; }
            var o = new GameObject("Uchwyt"); o.transform.position = wrist; p = pins[side] = o.AddComponent<Rigidbody>(); p.isKinematic = true; var arm = b.la[side].GetComponent<Rigidbody>(); if (!arm) return; arm.WakeUp();
            var j = o.AddComponent<ConfigurableJoint>(); j.autoConfigureConnectedAnchor = false; j.anchor = Vector3.zero; j.connectedBody = arm; j.connectedAnchor = arm.transform.InverseTransformPoint(b.ha[side].position); j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked; j.projectionMode = JointProjectionMode.PositionAndRotation; j.projectionDistance = .05f; j.projectionAngle = 180;
        }
        public void Loose(int side) { if (pins[side]) { pins[side].gameObject.SetActive(false); Object.Destroy(pins[side].gameObject); } pins[side] = null; }
        public void Loose() { Loose(0); Loose(1); }
        /// Lekko obraca wiszace cialo przodem w te strone, zeby nie krecilo sie w kolko
        public void Face(Quaternion face, float power)
        {
            for (int i = 0; i < 2; i++) { var r = all[i]; Vector3 now = r.rotation * Quaternion.Inverse(muscles[i].rel) * Vector3.forward, to = face * Vector3.forward; now.y = to.y = 0; if (now.sqrMagnitude < .02f) continue; float a = Vector3.SignedAngle(now, to, Vector3.up) * Mathf.Deg2Rad; r.AddTorque(Vector3.up * ((Mathf.Clamp(a * 6, -7, 7) - r.angularVelocity.y) * power), ForceMode.VelocityChange); }
            // glowa do gory, choc nogi moga latac
            var up = Hips.rotation * Quaternion.Inverse(muscles[0].rel) * Vector3.up; var tip = Vector3.Cross(up, Vector3.up); if (tip.sqrMagnitude < 1e-4f && up.y < 0) tip = face * Vector3.right; all[1].AddTorque(tip * (power * 9), ForceMode.VelocityChange); Hips.AddTorque(tip * (power * 9), ForceMode.VelocityChange);
        }
        /// Woda niesie: 1 = nic nie wazy. Przy okazji hamuje
        public void Float(float k) { foreach (var r in all) { r.WakeUp(); r.AddForce(-Physics.gravity * k - r.linearVelocity * .8f, ForceMode.Acceleration); } }
        /// Przenosi cale cialo
        public void Shift(Vector3 by) { foreach (var r in all) { r.position += by; r.transform.position = r.position; r.linearVelocity = Vector3.zero; } Physics.SyncTransforms(); }
        /// Nadaje calemu cialu predkosc, nie prostujac go
        public void Fling(Vector3 v) { var d = v - Hips.linearVelocity; foreach (var r in all) { r.WakeUp(); r.AddForce(d, ForceMode.VelocityChange); } }
        public void Ignore(Collider c) { foreach (var a in cols) Physics.IgnoreCollision(a, c); }

        /// Oddaje cialo animacji
        public void End()
        {
            Loose();
            foreach (var j in joints) if (j) Object.Destroy(j); foreach (var c in cols) if (c) { c.enabled = false; Object.Destroy(c); } foreach (var r in all) if (r) { r.isKinematic = true; r.interpolation = RigidbodyInterpolation.None; Object.Destroy(r); } if (miner) miner.Limp(false);
        }
    }
}
