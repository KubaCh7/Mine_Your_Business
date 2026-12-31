using UnityEngine;

namespace CaveTest
{
    /// Stol w scenie: ustawia bile i kij wedlug Pool, zamienia mysz i klawisze na uderzenie, rysuje napisy.
    /// Bile nie maja fizyki Unity. Ruch liczy Pool i tylko wtedy, gdy cos sie toczy.
    public class PoolTable : MonoBehaviour, IParlorSeat
    {
        const float Felt = .87f, Y = Felt + Pool.R; public readonly Pool game = new Pool(System.Environment.TickCount); public MeshRenderer lamp;
        readonly Transform[] ball = new Transform[16]; readonly float[] fall = new float[16]; Transform cue, line, ring; AudioSource[] voice; AudioClip hit, rail, drop; int turn; float quiet;
        bool on, held, top, up, mice; float angle, lift = 24, power, spin, hold, strike = -1, shown; Vector2 spot; Vector3 eye, look; Vector3 from; Pool.Phase was;

        public static PoolTable Create(Transform parent)
        {
            var g = Props.Put("par_pool_table", Parlor.Table, Quaternion.identity, Vector3.one, parent); var x = g.AddComponent<PoolTable>(); var c = g.AddComponent<BoxCollider>(); c.center = new Vector3(0, .49f, 0); c.size = new Vector3(3.3f, .88f, 1.87f);
            for (int i = 0; i < 16; i++) { x.ball[i] = Props.Put("par_ball_" + i, Vector3.zero, Random.rotationUniform, Vector3.one, g.transform).transform; }
            x.cue = Props.Put("par_cue", Vector3.zero, Quaternion.identity, Vector3.one, g.transform, false).transform; x.line = Props.Put("par_aim_line", Vector3.zero, Quaternion.identity, Vector3.one, g.transform, false).transform; x.ring = Props.Put("par_aim_ring", Vector3.zero, Quaternion.identity, Vector3.one, g.transform, false).transform; x.Tools(false); x.game.heard = x.Hear; x.Place(0); return x;
        }
        void Tools(bool show) { cue.gameObject.SetActive(show); line.gameObject.SetActive(show); ring.gameObject.SetActive(show); }
        static Vector3 At(Vector2 p, float y) { return new Vector3(p.x, y, p.y); }

        // ---------- bile ----------
        void Update()
        {
            bool roll = game.phase == Pool.Phase.Rolling; if (!roll && quiet <= 0) return; float dt = Mathf.Min(Time.deltaTime, .1f); game.Tick(dt); quiet = roll ? .5f : quiet - dt; Place(dt);
        }
        /// Ustawia modele tam, gdzie sa bile; wbite wpadaja w luze i znikaja
        void Place(float dt)
        {
            for (int i = 0; i < 16; i++)
            {
                var b = game.balls[i]; var t = ball[i]; if (!b.sunk) { fall[i] = 0; if (!t.gameObject.activeSelf) t.gameObject.SetActive(true); t.localPosition = At(b.p, Y); float w = b.w.magnitude; if (w > 1e-3f && dt > 0) t.localRotation = Quaternion.AngleAxis(w * dt / Pool.R * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, At(b.w, 0))) * t.localRotation; continue; }
                if (fall[i] >= 1) { if (t.gameObject.activeSelf) t.gameObject.SetActive(false); continue; } fall[i] = dt > 0 ? Mathf.Min(1, fall[i] + dt * 4) : 1; var h = Pool.Holes[b.hole]; var p = Vector2.Lerp(b.p, new Vector2(h.x, h.y), fall[i] * 1.6f); t.localPosition = At(p, Y - .13f * fall[i] * fall[i]); if (dt <= 0) t.gameObject.SetActive(false);
            }
        }
        /// Po zmianie stanu z zewnatrz (nowa partia, Unpack)
        public void Refresh() { Place(0); }

        // ---------- dzwiek ----------
        void Hear(Pool.Sound s, Vector2 p, float k) { Hear(s, p, k, s == Pool.Sound.Hit ? "pool_hit" : s == Pool.Sound.Rail ? "pool_rail" : "pool_pocket"); }
        /// recording: a name from SoundFiles. The computed knock plays when it is not there
        void Hear(Pool.Sound s, Vector2 p, float k, string recording)
        {
            if (voice == null) { voice = new AudioSource[5]; for (int i = 0; i < voice.Length; i++) voice[i] = Synth.Source(transform, 1.5f, 16); hit = Synth.Knock("Bila", 2300, .012f, .25f); rail = Synth.Knock("Banda", 170, .03f, .45f); drop = Synth.Knock("Luza", 120, .07f, .55f); }
            var a = voice[turn = (turn + 1) % voice.Length]; a.transform.localPosition = At(p, Felt); a.pitch = Random.Range(.94f, 1.06f); a.volume = Options.Effects * (s == Pool.Sound.Pocket ? .55f : Mathf.Clamp01(.05f + Mathf.Sqrt(k) * (s == Pool.Sound.Hit ? .8f : .5f))); var c = MineYourBusiness.Audio.SoundBank.Get(recording); a.clip = c ? c : s == Pool.Sound.Hit ? hit : s == Pool.Sound.Rail ? rail : drop; a.Play();
        }

        // ---------- gracz ----------
        public Vector3 Eye { get { return transform.TransformPoint(eye); } } public Quaternion Gaze { get { var d = look - eye; return Quaternion.LookRotation(transform.TransformDirection(d), Mathf.Abs(d.x) + Mathf.Abs(d.z) < .1f ? Vector3.forward : Vector3.up); } }
        public void Enter() { on = true; held = up = false; power = 0; strike = -1; was = game.phase; spot = game.balls[0].p; if (game.phase == Pool.Phase.Aim) Face(); View(1); shown = Time.time; }
        public void Leave() { on = false; Tools(false); if (lamp) lamp.forceRenderingOff = false; strike = -1; }
        /// Celuje w najblizsza bile, ktora wolno uderzyc
        void Face() { float best = 1e9f; for (int i = 1; i < 16; i++) { var b = game.balls[i]; if (b.sunk || !game.Mine(i, game.turn)) continue; var d = b.p - game.balls[0].p; if (d.sqrMagnitude < best) { best = d.sqrMagnitude; angle = Mathf.Atan2(d.y, d.x); } } spin = 0; }
        public bool Play(float dt)
        {
            bool mouse = Cursor.lockState == CursorLockMode.Locked || Inp.test; var m = mouse ? Inp.Hand : Vector2.zero; bool press = Inp.Hold && mouse; if (press && !mice) up = true; mice = mouse; if (Inp.Esc) { if (held) { held = false; up = true; power = 0; Game.Lock(true); } else return false; } if (!press) up = false;
            if (game.phase != was) { was = game.phase; shown = Time.time; if (was == Pool.Phase.Aim) Face(); if (was == Pool.Phase.Place) { spot = game.balls[0].p; up = press; } }
            if (Inp.New && game.phase != Pool.Phase.Rolling && strike < 0) { game.Rack(); Place(0); Face(); was = game.phase; held = false; power = 0; }
            top = Inp.Jump || game.phase == Pool.Phase.Place;
            if (game.phase == Pool.Phase.Aim) Aim(dt, m, press); else if (game.phase == Pool.Phase.Place) Drop(dt, m, press); else if (game.phase == Pool.Phase.Over && press && !up) { game.Rack(); Place(0); Face(); up = true; }
            Show(); View(1 - Mathf.Exp(-dt * 8)); if (lamp) lamp.forceRenderingOff = eye.y > 2; return true;
        }
        void Aim(float dt, Vector2 m, bool press)
        {
            if (strike >= 0) { strike += dt; if (strike > .07f) { strike = -1; from = At(game.balls[0].p, 0); Fire(power); power = 0; } return; }
            if (held) { if (press) { hold += dt; power = Mathf.PingPong(hold / 1.4f, 1); } else { held = false; if (power > .03f) strike = 0; else power = 0; } return; }
            angle -= m.x * Mathf.Deg2Rad * (Inp.Run ? .08f : .5f); lift = Mathf.Clamp(lift - m.y * .5f, 13, 55); spin = Mathf.Clamp(spin + Inp.Move.y * dt * 1.6f, -1, 1); if (press && !up) { held = true; hold = 0; power = 0; }
        }
        /// Uderza biala bile w kierunku, w ktory patrzy kij
        public bool Fire(float k) { bool ok = game.Shoot(new Pool.Shot { angle = angle, power = k, spin = spin }); if (ok) { from = At(game.balls[0].p, 0); Hear(Pool.Sound.Hit, game.balls[0].p, k * 1.5f, "pool_cue"); } return ok; }
        public void Turn(float a) { angle = a; }
        void Drop(float dt, Vector2 m, bool press) { spot += m * .010f + Inp.Move * dt * .6f; bool ok = game.Put(spot, press && !up); spot = game.balls[0].p; Place(0); if (press) { if (ok) shown = -9; up = true; } }

        // ---------- widok ----------
        void Show()
        {
            bool aim = on && game.phase == Pool.Phase.Aim; if (cue.gameObject.activeSelf != aim) Tools(aim); if (!aim) return; var p = game.balls[0].p; var d = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            // im blizej bandy za bila, tym stromiej trzymany kij
            float room = 9; if (d.x != 0) room = Mathf.Min(room, (p.x * Mathf.Sign(d.x) + Pool.A) / Mathf.Abs(d.x)); if (d.y != 0) room = Mathf.Min(room, (p.y * Mathf.Sign(d.y) + Pool.B) / Mathf.Abs(d.y)); float tilt = Mathf.Lerp(16, 5, room / .5f) * Mathf.Deg2Rad;
            var f = At(d * Mathf.Cos(tilt), -Mathf.Sin(tilt)); float pull = strike >= 0 ? Mathf.Lerp(power * .30f, -.01f, strike / .07f) : power * .30f; cue.localRotation = Quaternion.LookRotation(f); cue.localPosition = At(p, Y + spin * .016f) - f * (Pool.R + .014f + pull);
            Vector2 end; int n = game.Trace(angle, out end); float gap = (end - p).magnitude, len = Mathf.Max(0, gap - Pool.R * 2); line.gameObject.SetActive(len > .01f); line.localPosition = At(p + d * Pool.R, Felt + .004f); line.localRotation = Quaternion.LookRotation(At(d, 0)); line.localScale = new Vector3(1, 1, Mathf.Max(.01f, len)); ring.localPosition = At(end, Felt + .005f); ring.localScale = Vector3.one * (n > 0 && !game.Mine(n, game.turn) ? .55f : 1);
        }
        void View(float k)
        {
            var d = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)); var b = At(game.balls[0].p, Y); Vector3 e, l; if (top) { e = new Vector3(0, 2.75f, 0); l = new Vector3(0, Felt, 0); }
            else if (game.phase == Pool.Phase.Aim) { float a = lift * Mathf.Deg2Rad; e = b + (Vector3.up * Mathf.Sin(a) - d * Mathf.Cos(a)) * 1.15f; l = b + d * .4f; }
            else { e = game.phase == Pool.Phase.Rolling ? from - d * 1.2f : new Vector3(-2.2f, 0, 0); e.x = Mathf.Clamp(e.x, -2.6f, 2.6f); e.z = Mathf.Clamp(e.z, -2, 2); e.y = 1.9f; l = new Vector3(0, Felt, 0); }
            if (k >= 1) { eye = e; look = l; } else { eye = Vector3.Lerp(eye, e, k); look = Vector3.Lerp(look, l, k); }
        }
        public void Draw(float w, float h, Parlor ui)
        {
            string who = Pool.Name(game.turn), side = game.open ? "any ball" : game.Rest(game.turn) == 0 ? "the 8 ball" : (game.turn == game.solids ? "solids" : "stripes") + ", " + game.Rest(game.turn) + " left";
            if (game.phase == Pool.Phase.Over) { ui.Title(70, w, Pool.Name(game.winner) + " wins!", Parlor.Amber); ui.Text(116, w, game.news, Parlor.Cream); ui.Help(h - 70, w, "[LMB] Play again   [Esc] Leave"); return; }
            ui.Text(24, w, who + "   -   " + side, Parlor.Cream); if (game.news.Length > 0 && Time.time - shown < 6) ui.Text(62, w, game.news, Parlor.Amber);
            if (game.phase == Pool.Phase.Rolling) { ui.Help(h - 70, w, "[Space] View from above   [Esc] Leave"); return; } if (game.phase == Pool.Phase.Place) { ui.Help(h - 70, w, "Move the white ball with the mouse   [LMB] Put it down   [Esc] Leave"); return; }
            ui.Help(h - 70, w, "Mouse: aim   [Shift] Slow aim   Hold [LMB]: power, let go to shoot   [W/S] Spin   [Space] From above   [R] New game   [Esc] Leave");
            var r = new Rect(w / 2 - 160, h - 104, 320, 16); Parlor.Fill(r, new Color(0, 0, 0, .55f)); Parlor.Fill(new Rect(r.x + 2, r.y + 2, 316 * power, 12), Color.Lerp(new Color(.45f, .75f, .35f), new Color(.85f, .28f, .16f), power));
            if (Mathf.Abs(spin) > .04f) ui.Label(new Rect(w / 2 + 172, h - 114, 190, 34), (spin > 0 ? "Follow " : "Draw ") + Mathf.RoundToInt(Mathf.Abs(spin) * 100) + "%", Parlor.Cream);
        }
        void OnDestroy() { if (hit) { Destroy(hit); Destroy(rail); Destroy(drop); } }
    }
}
