using UnityEngine;

namespace CaveTest
{
    /// Taniec na filmie wygranej. Kroki sa w WinPlan.Dance, tu jest tylko to, co robia kosci: biodra sie bujaja, a stopy stoja tam, gdzie stanely, i odrywaja sie na zmiane. Gdy muzyka gasnie, postac wraca do zwyklego stania.
    public class WinDancer
    {
        readonly Miner m; readonly float late, big; readonly Vector3[] stand = new Vector3[2]; readonly Quaternion[] flat = new Quaternion[2], hang = new Quaternion[2]; readonly Vector3[] rest = new Vector3[2]; bool set;
        public WinDancer(Miner miner, float late, float big) { m = miner; this.late = late; this.big = big; }

        /// Po animacji Idle (Miner ma wczesniejsza kolejnosc). Postac stoi juz na swoim miejscu
        public void Pose(float t)
        {
            var b = m.pose; var r = b.root; var p = WinPlan.Dance(t, late, big); float go = 1 - p.calm; p.hips *= go; p.yaw *= go; p.lean *= go; p.tilt *= go; p.nod = Mathf.Lerp(p.drop, p.nod, go); p.footR *= go; p.footL *= go;
            for (int i = 0; i < 2; i++) { rest[i] = r.InverseTransformPoint(b.ha[i].position); hang[i] = b.ha[i].localRotation; }
            if (!set) { set = true; for (int i = 0; i < 2; i++) { stand[i] = r.InverseTransformPoint(b.ft[i].position); stand[i].x = i == 0 ? Mathf.Max(stand[i].x, .15f) : Mathf.Min(stand[i].x, -.15f); flat[i] = Quaternion.Inverse(r.rotation) * b.ft[i].rotation; } }
            b.hips.position += r.TransformDirection(p.hips); LossSleeper.Turn(b.hips, r.up, p.yaw); LossSleeper.Turn(b.spine, r.right, p.lean); LossSleeper.Turn(b.chest, r.up, -p.yaw * 1.6f); LossSleeper.Turn(b.chest, r.forward, p.tilt); LossSleeper.Turn(b.neck, r.up, p.yaw * .6f); LossSleeper.Turn(b.head, r.forward, -p.tilt * 1.4f); LossSleeper.Turn(b.head, r.right, p.nod - p.lean);
            for (int i = 0; i < 2; i++)
            {
                float k = i == 0 ? 1 : -1, up = i == 0 ? p.footR : p.footL; var at = stand[i] + Vector3.up * up; at.y += WinPlan.Rug(r.localPosition + r.localRotation * stand[i]);
                Driver.Reach(b.th[i], b.sh[i], b.ft[i], r.TransformPoint(at), r.TransformDirection(new Vector3(.22f * k, 0, 1))); b.ft[i].rotation = Quaternion.AngleAxis(up * 160, r.right) * r.rotation * flat[i];
                var to = i == 0 ? p.right : p.left; Driver.Reach(b.ua[i], b.la[i], b.ha[i], r.TransformPoint(Vector3.Lerp(rest[i], to + new Vector3(p.hips.x, p.hips.y, 0), go)), r.TransformDirection(new Vector3(.8f * k, -.8f, -.25f))); b.ha[i].localRotation = Quaternion.Slerp(hang[i], Quaternion.identity, go);
            }
        }
    }
}
