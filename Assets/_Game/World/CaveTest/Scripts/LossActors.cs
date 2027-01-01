using UnityEngine;

namespace CaveTest
{
    /// Ruch aktorow filmu przegranej (LossFilm). Miejsca i czasy sa w LossPlan, tu jest tylko to, co robia kosci.
    /// Ludzie szefa ida na tych samych nogach co gracz (MinerWalk): stopa stoi na podlodze, az cialo nad nia przejdzie.
    public class LossWalker
    {
        readonly Miner m; readonly int i; readonly MinerWalk walk; LossShot shot = (LossShot)(-1); int heard; Quaternion[] calm;
        const float Step = 1 / 60f;

        public LossWalker(Miner miner, int index) { m = miner; i = index; m.pose.walk = walk = new MinerWalk(m.pose) { Stride = LossPlan.Stride, Soft = LossPlan.Soft, Twist = LossPlan.Twist }; }

        /// Raz na klatke w Update, zeby cialo stalo juz na miejscu, gdy Miner uklada poze
        public void Tick(LossShot s, float t, float dt)
        {
            // postac stoi od kilku klatek pod czernia: tak wisza rece na postoju
            if (calm == null) { var b = m.pose; calm = new[] { b.ua[0].localRotation, b.ua[1].localRotation, b.la[0].localRotation, b.la[1].localRotation, b.ha[0].localRotation, b.ha[1].localRotation }; }
            bool fresh = s != shot; shot = s;
            // poza kadrem trzyma poze marszu, zeby w nastepnym ujeciu nie przechodzil do niej na oczach widza
            if (!LossPlan.Crew(s)) { walk.Stop(); m.Stride("Walk"); return; }
            if (!LossPlan.Walks(s)) { Place(s, t); walk.Stop(); Stand(); return; }
            // ujecie zaczyna sie w srodku marszu: kroki sprzed ciecia licza sie teraz. Kazdy idzie dluzej, wiec nikt nie trzyma rowno kroku
            if (fresh) { walk.Stop(); for (float q = -1.3f - .23f * i; q < 0; q += Step) Go(s, t + q, Step); heard = walk.Steps; }
            Go(s, t, dt); if (walk.Speed > .35f) m.Stride("Walk"); else Stand();
        }
        /// Czy teraz slychac but: kazdy krok osobno
        public bool Boot() { if (walk.Steps == heard) return false; heard = walk.Steps; return true; }
        void Stand() { m.Play("Idle", .6f + .05f * i); }
        void Go(LossShot s, float t, float dt) { if (dt <= 0) return; var a = Place(s, t - dt); var b = Place(s, t); walk.Tick((b - a) / dt, true, dt); }
        Vector3 Place(LossShot s, float t) { var o = LossPlan.Man(s, t, i); m.transform.localPosition = o.p; m.transform.localRotation = Quaternion.LookRotation(o.ahead, Vector3.up); return m.transform.position; }

        /// Po animacji: w marszu rece prawie wisza, a nad lozkiem patrzy w dol na spiacego
        public void Look(LossShot s)
        {
            var b = m.pose; if (calm != null && LossPlan.Walks(s)) for (int k = 0; k < 6; k++) { var a = (k < 2 ? b.ua : k < 4 ? b.la : b.ha)[k % 2]; a.localRotation = Quaternion.Slerp(calm[k], a.localRotation, LossPlan.Swing); }
            LossSleeper.Turn(m.pose.head, m.pose.root.right, LossPlan.Gaze(s));
        }
    }

    /// Spiacy: na plecach, glowa przechylona na poduszce, jedna reka pod glowa, druga na brzuchu, jedno kolano ugiete. Oddycha.
    public class LossSleeper
    {
        readonly Miner m; readonly int[] fat; readonly float[] girth;

        public LossSleeper(Miner miner)
        {
            m = miner; fat = new int[m.parts.Length]; girth = new float[fat.Length]; for (int k = 0; k < fat.Length; k++) { var r = m.parts[k]; fat[k] = r.sharedMesh.blendShapeCount > 0 ? r.sharedMesh.GetBlendShapeIndex("Fat") : -1; if (fat[k] >= 0) girth[k] = r.GetBlendShapeWeight(fat[k]); }
        }
        /// Po animacji (Miner ma wczesniejsza kolejnosc)
        public void Pose(LossShot s, float t)
        {
            var p = LossPlan.Sleep(s, t); var b = m.pose; var r = b.root;
            for (int k = 0; k < fat.Length; k++) if (fat[k] >= 0) m.parts[k].SetBlendShapeWeight(fat[k], girth[k] * (1 - LossPlan.Belly * (1 - p.breath)));
            Turn(b.spine, r.right, p.curl); Turn(b.neck, r.right, p.lift * .5f); Turn(b.neck, r.up, p.look * .35f); Turn(b.neck, r.forward, -p.tilt * .5f);
            Turn(b.head, r.right, p.lift * .5f); Turn(b.head, r.up, p.look * .65f); Turn(b.head, r.forward, -p.tilt * .5f);
            for (int i = 0; i < 2; i++)
            {
                var a = i == 0 ? p.right : p.left; Driver.Reach(b.ua[i], b.la[i], b.ha[i], r.TransformPoint(a.at), r.TransformDirection(a.bend)); b.ha[i].rotation = Quaternion.LookRotation(r.TransformDirection(a.ahead), r.TransformDirection(a.up)) * b.arm[i, 2];
                var l = i == 0 ? p.rightLeg : p.leftLeg; Driver.Reach(b.th[i], b.sh[i], b.ft[i], r.TransformPoint(l.at), r.TransformDirection(l.bend)); b.ft[i].rotation = Quaternion.FromToRotation(b.toe[i].position - b.ft[i].position, r.TransformDirection(l.ahead)) * b.ft[i].rotation;
            }
        }
        public static void Turn(Transform b, Vector3 axis, float deg) { if (deg != 0) b.rotation = Quaternion.AngleAxis(deg, axis) * b.rotation; }
    }
}
