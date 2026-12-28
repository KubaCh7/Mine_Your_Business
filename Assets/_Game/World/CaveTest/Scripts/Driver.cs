using UnityEngine;
using UnityEngine.Rendering;

namespace CaveTest
{
    /// Maszynista w kabinie: ten sam model co gornik, w innym ubraniu. Trzyma rece na pulpicie, w jezdzie patrzy na tor, a na goscia w kabinie odwraca glowe.
    [DefaultExecutionOrder(20)]
    public class Driver : MonoBehaviour
    {
        const string Clothes = "Eyes_Sleepy,Mouth_Grumpy,,Beard_Mustache,Hat_MinerHelmet,,Top_Flannel,,Bottom_Overalls,Shoes_WorkBoots,Gloves_Work,,,Neck_Scarf;6B6660;EAB28C;1||0";
        Train train; Miner miner; float turn, nod;

        public static Driver Create(Train t, Transform car, Vector3 at)
        {
            var o = new GameObject("Maszynista"); o.transform.SetParent(car, false); o.transform.localPosition = at; o.transform.localRotation = Quaternion.Euler(0, 90, 0); var d = o.AddComponent<Driver>(); d.train = t;
            var c = o.AddComponent<CapsuleCollider>(); c.center = Vector3.up * .9f; c.height = 1.8f; c.radius = .32f; d.miner = Miner.Create("Model", o.transform); if (!d.miner) return d;
            d.miner.Apply(Clothes); foreach (var r in d.miner.parts) r.shadowCastingMode = ShadowCastingMode.Off; return d;
        }
        /// Po animacji (Miner ma wczesniejsza kolejnosc): rece na pulpit i glowa
        void LateUpdate()
        {
            if (!miner) return; var p = train.game.player.cam.transform.position; if ((p - transform.position).sqrMagnitude > 900) return; var b = miner.pose; float t = Time.time, sp = Mathf.Abs(train.v), k = Mathf.Clamp01(sp / 7);
            for (int i = 0; i < 2; i++) { float s = i == 0 ? 1 : -1; Reach(b.ua[i], b.la[i], b.ha[i], transform.TransformPoint(new Vector3(s * .27f, 1.05f + Mathf.Sin(t * 9 + i) * .006f * k, .46f + (i == 0 ? Mathf.Sin(t * .7f) * .03f : 0))), transform.right * (s * .7f) - transform.up); }
            // glowa: gosc w kabinie albo spojrzenie na tor z lekkim kiwaniem
            var q = transform.InverseTransformPoint(p); bool guest = q.magnitude < 3.2f && q.z > -1.05f; float want = guest ? Mathf.Clamp(Mathf.Atan2(q.x, q.z) * Mathf.Rad2Deg, -75, 75) : sp < .5f ? Mathf.Sin(t * .35f) * 28 : Mathf.Sin(t * .5f) * 5; float a = 1 - Mathf.Exp(-Time.deltaTime * 4); turn = Mathf.Lerp(turn, want, a); nod = Mathf.Lerp(nod, guest ? -4 : 5 + Mathf.Sin(t * 5) * 1.2f * k, a);
            b.neck.rotation = Quaternion.AngleAxis(turn * .35f, transform.up) * b.neck.rotation; b.head.rotation = Quaternion.AngleAxis(turn * .65f, transform.up) * Quaternion.AngleAxis(nod, transform.right) * b.head.rotation;
        }
        /// Zgina ramie i lokiec tak, zeby dlon trafila w punkt
        public static void Reach(Transform upper, Transform lower, Transform hand, Vector3 to, Vector3 elbow)
        {
            float a = (lower.position - upper.position).magnitude, b = (hand.position - lower.position).magnitude; var d = to - upper.position; float l = Mathf.Clamp(d.magnitude, Mathf.Abs(a - b) + .01f, a + b - .01f); d.Normalize(); float x = (a * a - b * b + l * l) / (2 * l), h = Mathf.Sqrt(Mathf.Max(0, a * a - x * x)); var side = (elbow - d * Vector3.Dot(elbow, d)).normalized; var mid = upper.position + d * x + side * h;
            Aim(upper, lower, mid); Aim(lower, hand, upper.position + d * l);
        }
        public static void Aim(Transform t, Transform end, Vector3 to) { t.rotation = Quaternion.FromToRotation(end.position - t.position, to - t.position) * t.rotation; }
    }
}
