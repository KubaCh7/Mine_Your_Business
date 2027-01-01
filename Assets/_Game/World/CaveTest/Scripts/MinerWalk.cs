using UnityEngine;

namespace CaveTest
{
    /// Nogi gracza. Stopa staje w jednym miejscu na ziemi i czeka, az cialo nad nia przejdzie, a druga leci tam, gdzie gracz za chwile bedzie.
    /// Dzieki temu kroki pasuja do kierunku i predkosci (takze bokiem i tylem), stopy leza na schodach i skosach, a buty sie nie slizgaja.
    /// Koszt: dwa promienie w dol na krok, reszta to liczenie dwoch nog. Rece i glowa zostaja z animacji.
    public class MinerWalk
    {
        class Leg { public Vector3 at, from, to, up = Vector3.up, upTo = Vector3.up, ankle; public float yaw, yawFrom, yawTo, pitch, slide, high; public bool down = true, aimed; }
        readonly MinerPose b; readonly Leg[] legs = { new Leg(), new Leg() }; Vector3 v, was, push; float w, phase, drop, level, twist, turn, fix = -1; int fixing; bool ready;
        readonly float thigh, shin, hipUp; readonly Vector3 toes; const float Side = .125f, Ankle = .11f, Tip = .19f, Heel = -.09f;

        /// Ile nogi rzadza cialem (0 = sama animacja) i jak bardzo gracz idzie (0 = stoi)
        public float On { get { return w; } } public float Going { get; private set; }
        /// Miejsce w cyklu dwoch krokow (0-1), wspolne dla nog, rak i kolysania glowy, oraz moment, w ktorym cialo jest najwyzej
        public float Phase { get { return phase; } } public float Top { get { return Contact + Duty * .5f + .25f * Jog; } }
        /// Ostatni krok: ile ich bylo, gdzie i ktora noga. Z tego pyl robi slady
        public int Steps { get; private set; } public Vector3 Mark { get; private set; } public bool Left { get; private set; }
        /// Miejsce w cyklu za dt sekund. Animator liczy rece przed nogami, wiec dostaje faze z wyprzedzeniem i dlonie nie spozniaja sie po zacieciu
        public float Next(float dt) { return Going > 0 && Speed > .35f ? Mathf.Repeat(phase + dt / Cycle, 1) : phase; }
        /// Czubek i pieta podeszwy, liczone z kosci (dla testu)
        public Vector3 Sole(int i, bool tip) { var e = b.toe[i].position - b.ft[i].position; var r = Vector3.Cross(Vector3.up, Flat(e)).normalized; var f = Quaternion.AngleAxis(-Mathf.Atan2(.075f, .104f) * Mathf.Rad2Deg, r) * e.normalized; return b.ft[i].position + f * (tip ? Tip : Heel) - Vector3.Cross(f, r) * Ankle; }
        /// Czy ta stopa stoi teraz na ziemi (dla testu)
        public bool Planted(int i) { return legs[i].down; }
        /// O ile cialo zostaje w pionie za graczem, zeby stopnie schodow nie szarpaly biodrami i kamera
        public float Sag { get { return ready ? (level - b.root.position.y) * w : 0; } }
        /// Predkosc liczona wzgledem podlogi (pociag i winda sie nie licza)
        public float Speed { get { return new Vector2(v.x, v.z).magnitude; } }

        // w animacji prawa reka jest najbardziej z przodu tuz po poczatku cyklu, wtedy laduje lewa stopa
        const float Contact = .06f; float Duty { get { return Mathf.Lerp(.60f, .27f, Mathf.InverseLerp(.8f, 5.5f, Speed)); } } float Jog { get { return Mathf.InverseLerp(.56f, .44f, Duty); } }
        /// Film przegranej: dlugosc kroku wzgledem gracza (wiecej = rzadsze i dluzsze kroki) i ugiecie kolan (0 = proste nogi). U gracza oba sa 1
        public float Stride = 1, Soft = 1;
        /// Film przegranej: ile zostaje ze skrecania i kolysania tulowia na boki (0 = brzuch i krawat ida prosto). U gracza 1
        public float Twist = 1;
        /// Droga ciala nad stojaca stopa i czas dwoch krokow
        float Reach { get { return Stride * Mathf.Lerp(.30f, .84f, Mathf.InverseLerp(.4f, 6.5f, Speed)); } } float Cycle { get { return Mathf.Clamp(Reach / (Mathf.Max(Speed, .3f) * Duty), .34f, 1.1f); } }

        public MinerWalk(MinerPose pose)
        {
            b = pose; thigh = (b.sh[0].position - b.th[0].position).magnitude; shin = (b.ft[0].position - b.sh[0].position).magnitude; hipUp = Vector3.Dot(b.hips.position - b.th[0].position, b.root.up); toes = new Vector3(0, -.075f, .104f).normalized;
        }
        public void Stop() { w = 0; ready = false; Going = 0; v = Vector3.zero; }

        static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }
        static Vector3 Flat(Vector3 a) { a.y = 0; return a; }
        static float Yaw(Vector3 d) { return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }
        static Vector3 Ground(Vector3 p, float floor, out Vector3 up)
        {
            RaycastHit h; up = Vector3.up; p.y = floor; if (Physics.Raycast(p + Vector3.up * .6f, Vector3.down, out h, 1.2f, MinerBody.Solid, QueryTriggerInteraction.Ignore)) { p.y = h.point.y; if (h.normal.y > .6f) up = h.normal; } return p;
        }

        /// Raz na klatke, przed poprawka pozy. move = wlasny ruch gracza w m/s, on = stoi albo idzie po ziemi
        public void Tick(Vector3 move, bool on, float dt)
        {
            var root = b.root.position; if (dt <= 0) return; if (!on && w <= 0) { ready = false; Going = 0; v = Vector3.zero; was = root; return; }
            if (!ready || (root - was).sqrMagnitude > 2.25f) Begin(root);
            // to, czego gracz nie przeszedl sam, zrobila podloga (pociag, winda, tratwa): stopy jada razem z nia
            var ride = root - was - move * dt; was = root; if (on && ride.sqrMagnitude > 1e-5f && Mathf.Abs(ride.y) + Flat(ride).magnitude < 1.5f) { if (Flat(ride).sqrMagnitude < 1e-5f) ride.x = ride.z = 0; foreach (var l in legs) { l.at += ride; l.from += ride; l.to += ride; l.high += ride.y; } level += ride.y; }
            level = Mathf.Clamp(Mathf.Lerp(level, root.y, 1 - Mathf.Exp(-dt * 11)), root.y - .2f, root.y + .2f);
            w = Mathf.MoveTowards(w, on ? 1 : 0, dt * (on ? 7 : 11)); var last = v; v = Vector3.Lerp(v, Flat(move), 1 - Mathf.Exp(-dt * 13)); push = Vector3.Lerp(push, Vector3.ClampMagnitude((v - last) / dt, 25), 1 - Mathf.Exp(-dt * 7)); float s = Speed; bool go = s > .35f; Going = Mathf.MoveTowards(Going, go ? 1 : 0, dt * 6);
            // miednica skreca w strone ruchu; przy cofaniu patrzy do przodu, a kroki ida do tylu
            float face = Yaw(b.root.forward), side = go ? Mathf.DeltaAngle(face, Yaw(v)) : 0; if (Mathf.Abs(side) > 105) side -= 180 * Mathf.Sign(side); turn = Mathf.Lerp(turn, Mathf.Clamp(side * .75f, -52, 52), 1 - Mathf.Exp(-dt * 9)); twist = face + turn;
            if (go) { if (fix >= 0) fix = -1; phase = Mathf.Repeat(phase + dt / Cycle, 1); Leg_(0, .5f, dt); Leg_(1, 0, dt); } else Rest(dt);
        }
        void Begin(Vector3 root)
        {
            ready = true; was = root; turn = 0; twist = Yaw(b.root.forward); fix = -1; push = Vector3.zero; drop = 0; level = root.y; for (int i = 0; i < 2; i++) { var l = legs[i]; l.at = Ground(b.ft[i].position, root.y, out l.up); l.yaw = twist; l.pitch = 0; l.down = true; l.aimed = false; }
        }
        Vector3 Home(int i) { return b.root.position + Quaternion.Euler(0, twist, 0) * new Vector3(i == 0 ? Side : -Side, 0, 0); }

        /// Jedna noga w marszu. late = o ile czesc cyklu ta noga jest pozniej (prawa o pol)
        void Leg_(int i, float late, float dt)
        {
            var l = legs[i]; /* do przodu: ladowanie na piecie i odbicie z palcow, do tylu odwrotnie */ float ahead = v.sqrMagnitude > .01f ? Vector3.Dot(v.normalized, Quaternion.Euler(0, twist, 0) * Vector3.forward) * .5f + .5f : 1, off = Mathf.Lerp(-16, 36, ahead), land = Mathf.Lerp(16, -12, ahead), duty = Duty, c = Cycle, q = Mathf.Repeat(phase - Contact - late, 1);
            if (q < duty)
            {
                if (!l.down) Touch(i, true); float k = q / duty; l.pitch = Mathf.Lerp(l.pitch, k < .55f ? 0 : Mathf.Lerp(0, off, (k - .55f) / .45f), 1 - Mathf.Exp(-dt * 30));
                // za daleko od ciala (nagly zwrot): stopa dojezdza zamiast rozciagac noge
                var far = Flat(l.at - Home(i)); if (far.magnitude > .62f) l.at -= far.normalized * (far.magnitude - .62f); return;
            }
            float u = (q - duty) / (1 - duty); if (l.down) { l.down = false; l.aimed = false; l.from = l.at; l.yawFrom = l.yaw; l.slide = l.pitch; l.high = Ground(Home(i) + v * ((1 - duty) * c) + v.normalized * (Reach * .42f), b.root.position.y, out l.upTo).y; }
            // cel: tam, gdzie cialo bedzie przy ladowaniu, i jeszcze kawalek dalej. Wysokosc ziemi mierzona na starcie i drugi raz w polowie lotu
            var goal = Home(i) + v * ((1 - u) * (1 - duty) * c) + v.normalized * (Reach * .42f); if (!l.aimed && u > .55f) { l.aimed = true; l.to = Ground(goal, b.root.position.y, out l.upTo); } else if (!l.aimed) l.to.y = l.high; goal.y = l.to.y; l.to = goal; l.high = Mathf.Lerp(l.high, goal.y, 1 - Mathf.Exp(-dt * 25)); l.yawTo = twist;
            float e = Mathf.Lerp(Ease(u), u, .35f), lift = Mathf.Lerp(.07f, .20f, Mathf.InverseLerp(.5f, 7, Speed)); var now = l.at; l.at = Vector3.Lerp(l.from, l.to, e); l.at.y = Mathf.Lerp(l.from.y, l.high, l.high > l.from.y ? Ease(u * 1.6f) : Ease(u * 1.6f - .6f)) + lift * Mathf.Sin(Mathf.PI * Mathf.Pow(u, .8f)); l.at = now + Vector3.ClampMagnitude(l.at - now, (6 + Speed * 1.5f) * dt); l.up = Vector3.Slerp(l.up, l.upTo, u); l.yaw = Mathf.LerpAngle(l.yawFrom, l.yawTo, Ease(u)); l.pitch = Mathf.Lerp(l.slide, land, Ease(u * 1.15f));
        }
        void Touch(int i, bool count)
        {
            var l = legs[i]; if (!l.aimed || Flat(l.at - l.to).sqrMagnitude > .01f) l.to = Ground(l.at, b.root.position.y, out l.upTo); l.at = l.to; l.up = l.upTo; l.yaw = l.yawTo; l.down = true; l.aimed = false; if (!count) return; Steps++; Mark = l.at; Left = i == 1;
        }
        /// Na postoju stopy stoja. Gdy gracz sie obroci albo zatrzyma w rozkroku, dostawia po kolei te, ktora stoi gorzej
        void Rest(float dt)
        {
            if (fix < 0)
            {
                float worst = 0; for (int i = 0; i < 2; i++) { var l = legs[i]; float bad = l.down ? Flat(l.at - Home(i)).magnitude / .13f + Mathf.Abs(Mathf.DeltaAngle(l.yaw, twist)) / 38 : 9; if (bad > worst) { worst = bad; fixing = i; } l.pitch = Mathf.MoveTowards(l.pitch, 0, dt * 260); }
                // nastepny marsz zaczyna noga, ktora teraz nie jest dostawiana
                if (worst < 1) return; var f = legs[fixing]; fix = 0; f.down = false; f.from = f.at; f.yawFrom = f.yaw; f.slide = f.pitch; f.to = Ground(Home(fixing), b.root.position.y, out f.upTo); f.yawTo = twist; phase = Mathf.Repeat(Contact + (fixing == 0 ? 0 : .5f) + .3f, 1);
            }
            var g = legs[fixing]; fix += dt / .2f; float u = Mathf.Min(1, fix); g.at = Vector3.Lerp(g.from, g.to, Ease(u)); g.at.y += .07f * Mathf.Sin(Mathf.PI * u); g.yaw = Mathf.LerpAngle(g.yawFrom, g.yawTo, Ease(u)); g.up = Vector3.Slerp(g.up, g.upTo, u); g.pitch = Mathf.Lerp(g.slide, 0, u); if (u >= 1) { g.aimed = true; Touch(fixing, false); fix = -1; }
        }

        // ---------- poza ----------
        /// Zabiera kosci skret na boki, ktory dala jej animacja: brzuch wisi na spine, a krawat na chest. rest = obrot kosci w pozie z pliku
        void Straight(Transform bone, ref Quaternion rest) { if (rest.x == 0 && rest.y == 0 && rest.z == 0 && rest.w == 0) rest = Quaternion.Inverse(b.Rest(bone)); bone.rotation = Quaternion.AngleAxis((Twist - 1) * w * Mathf.DeltaAngle(Yaw(b.root.forward), Yaw(bone.rotation * rest * Vector3.forward)), Vector3.up) * bone.rotation; }
        Quaternion hips0, spine0, chest0;
        /// Po animacji: ustawia miednice, a potem zgina nogi tak, zeby stopy trafily na swoje miejsca. squat = przysiad po ladowaniu
        public void Apply(float squat, float dt)
        {
            if (w <= .001f || !ready) return; float m = Going, s = Speed; var up = Vector3.up; var root = b.root.position; var was0 = b.ft[0].position; var was1 = b.ft[1].position; if (Twist < 1) { Straight(b.hips, ref hips0); Straight(b.spine, ref spine0); Straight(b.chest, ref chest0); } Quaternion chest = b.spine.rotation;
            // przechyl w strone przyspieszenia i biegu, lekkie kolysanie bioder w rytmie krokow
            var lean = Vector3.ClampMagnitude(v * 1.1f + push * .35f, 9) * w; var tip = Quaternion.AngleAxis(lean.magnitude, Vector3.Cross(up, lean.sqrMagnitude > 1e-6f ? lean : b.root.forward)); float beat = Mathf.Sin((phase - Contact) * Mathf.PI * 2 + Mathf.PI * .5f) * m * w * Twist; var fwd = b.root.forward;
            b.hips.rotation = tip * Quaternion.AngleAxis(turn * w + beat * 6, up) * Quaternion.AngleAxis(Mathf.Sin((phase - Contact) * Mathf.PI * 2) * 3 * m * w * Twist, fwd) * b.hips.rotation; /* tulow skreca sie juz w animacji, mocniejszy skret bujal dlonmi na boki */ b.spine.rotation = Quaternion.AngleAxis(beat, up) * Quaternion.Slerp(Quaternion.identity, tip, .8f) * chest;
            for (int i = 0; i < 2; i++) { var l = legs[i]; float a = l.pitch * Mathf.Deg2Rad; var ahead = Quaternion.Euler(0, l.yaw, 0) * Vector3.forward; l.ankle = l.at + l.up * Ankle; /* but jest sztywny: przetacza sie po czubku albo po piecie i nie wchodzi w ziemie */ float edge = a > 0 ? Tip : Heel; l.ankle += ahead * (edge * (1 - Mathf.Cos(a)) + Ankle * Mathf.Sin(a)) + up * (edge * Mathf.Sin(a) - Ankle * (1 - Mathf.Cos(a))); }
            // biodra: naturalna wysokosc, troche nizej w biegu i tak nisko, zeby stojaca noga siegala ziemi
            float tall = Ankle + thigh + shin + hipUp - .012f, bob = Mathf.Cos((phase - Top) * Mathf.PI * 4) * Mathf.Lerp(.008f, .022f, Jog) * m, want = level + tall - (.015f + .014f * s) * m * Soft - squat + bob, limit = want, reach = (thigh + shin) * .992f;
            var hip = b.hips.position; hip.x = Mathf.Lerp(hip.x, root.x, .5f * m * w); hip.z = Mathf.Lerp(hip.z, root.z, .5f * m * w); for (int i = 0; i < 2; i++) { var l = legs[i]; if (!l.down) continue; var j = hip + (b.th[i].position - b.hips.position); float d = Flat(l.ankle - j).sqrMagnitude; limit = Mathf.Min(limit, l.ankle.y + Mathf.Sqrt(Mathf.Max(.04f, reach * reach - d)) + (hip.y - j.y)); }
            drop = Mathf.Lerp(drop, Mathf.Min(.20f, want - limit), 1 - Mathf.Exp(-dt * 15)); float idle = Mathf.Min(hip.y + level - root.y, level + tall); hip.y = Mathf.Lerp(b.hips.position.y, Mathf.Lerp(idle, want, m) - drop, w); b.hips.position = Vector3.Lerp(b.hips.position, hip, w);
            Bend(0, was0); Bend(1, was1);
        }
        /// Zgiecie jednej nogi: biodro, kolano (zawsze w strone palcow), kostka, a na koncu stopa plasko na ziemi
        void Bend(int i, Vector3 anim)
        {
            var l = legs[i]; var j = b.th[i].position; var to = Vector3.Lerp(anim, l.ankle, w) - j; /* na schodach stopa nie podchodzi pod sam pas */ to.y = Mathf.Min(to.y, -.25f - .25f * Mathf.Max(0, -Vector3.Dot(to, Quaternion.Euler(0, twist, 0) * Vector3.forward))); float d = Mathf.Clamp(to.magnitude, .12f, (thigh + shin) * .998f); var n = to.normalized; var yaw = Quaternion.Euler(0, Mathf.LerpAngle(twist, l.yaw, .5f), 0); var pole = Vector3.Cross(n, yaw * new Vector3(1, 0, i == 0 ? -.12f : .12f)).normalized;
            float x = (thigh * thigh - shin * shin + d * d) / (2 * d), h = Mathf.Sqrt(Mathf.Max(0, thigh * thigh - x * x)); var knee = j + n * x + pole * h; Aim(b.th[i], b.sh[i].position, knee); Aim(b.sh[i], b.ft[i].position, j + n * d);
            var flat = Quaternion.FromToRotation(Vector3.up, l.up) * Quaternion.Euler(0, l.yaw, 0) * Quaternion.Euler(l.pitch, 0, 0) * toes; Aim(b.ft[i], b.toe[i].position, b.ft[i].position + Vector3.Slerp((b.toe[i].position - b.ft[i].position).normalized, flat, w));
        }
        static void Aim(Transform bone, Vector3 end, Vector3 to) { bone.rotation = Quaternion.FromToRotation(end - bone.position, to - bone.position) * bone.rotation; }
    }
}
