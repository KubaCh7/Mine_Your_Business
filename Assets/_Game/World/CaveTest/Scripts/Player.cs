using UnityEngine;
namespace CaveTest
{
    public class Player : MonoBehaviour
    {
        public CharacterController cc; public Camera cam; public Light lamp, spill; public float health = 100, air = 1;
        /// Trzesienie kamery; w ustawieniach mozna je wylaczyc
        public float shake { get { return Options.Shake ? shook : 0; } set { shook = value; } } float shook;
        public bool fly, locked, swimming, underwater; public Game game;
        float born, vy, pitch, yaw, bob, stepD, peak; bool soft, ground = true; float crash, hit, hitAt = -9, sway, airT; Vector3 push, vel; public MinerBody body;
        /// Upadek z wiekszej wysokosci (w metrach) zamienia gracza w bezwladne cialo
        public const float Far = 5;
        public const float Beam = 170;
        public static Player Create(Game g)
        {
            var o = new GameObject("Player"); var p = o.AddComponent<Player>(); p.game = g; p.born = Time.time; p.cc = o.AddComponent<CharacterController>(); p.cc.height = 1.8f; p.cc.radius = .34f; p.cc.center = new Vector3(0, .9f, 0); p.cc.stepOffset = .5f; p.cc.slopeLimit = 55;
            var c = new GameObject("Camera") { tag = "MainCamera" }; c.transform.SetParent(o.transform, false); c.transform.localPosition = new Vector3(0, 1.62f, 0); p.cam = c.AddComponent<Camera>(); p.cam.fieldOfView = 75; p.cam.nearClipPlane = .06f; p.cam.farClipPlane = 420; p.cam.clearFlags = CameraClearFlags.SolidColor; c.AddComponent<AudioListener>(); var cull = new float[32]; cull[Loose.Small] = 42; cull[28] = 42; cull[29] = 85; p.cam.layerCullDistances = cull; p.cam.layerCullSpherical = true;
            var l = new GameObject("Helmet lamp"); l.transform.SetParent(c.transform, false); l.transform.localPosition = new Vector3(.12f, .16f, .05f); l.transform.localRotation = Quaternion.Euler(3, 0, 0); p.lamp = l.AddComponent<Light>(); p.lamp.type = LightType.Spot; p.lamp.range = 40; p.lamp.spotAngle = 70; p.lamp.innerSpotAngle = 34; p.lamp.intensity = Beam; p.lamp.color = new Color(1, .94f, .85f); p.lamp.shadows = LightShadows.Soft; p.lamp.shadowBias = .05f; p.lamp.shadowNormalBias = .4f; p.lamp.shadowNearPlane = .15f; p.lamp.cookie = Props.cookie;
            // slaba poswiata wokol gracza, zeby poza snopem swiatla bylo widac zarysy
            var h = new GameObject("Lamp spill"); h.transform.SetParent(c.transform, false); h.transform.localPosition = new Vector3(0, .1f, .2f); p.spill = h.AddComponent<Light>(); p.spill.type = LightType.Point; p.spill.range = 7; p.spill.intensity = 1.3f; p.spill.color = new Color(1, .88f, .72f); p.spill.shadows = LightShadows.None; return p;
        }
        public void Teleport(Vector3 p, float y) { if (transform.parent) transform.SetParent(null, true); hang = climb = false; swing = null; cout = -1; cc.enabled = false; transform.position = p; cc.enabled = true; peak = p.y; yaw = y; pitch = 0; vy = 0; crash = 0; airT = 0; ground = true; hitAt = -9; legs = 1; push = vel = Vector3.zero; health = 100; air = 1; shake = 0; transform.rotation = Quaternion.Euler(0, y, 0); }
        public void Settle() { peak = transform.position.y; health = Mathf.Max(health, 20); locked = false; fly = false; }
        public void Face(Vector3 d) { d.y = 0; if (d.sqrMagnitude > 1e-4f) yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; pitch = 0; }
        /// Sila nog po upadku: 1 = zwykly chod. Rosnie sama
        public float legs = 1; float gait;
        /// Rozgladanie sie, gdy cialo wstaje, i kierunek, w ktory gracz patrzy
        public void Aim(Vector2 l) { yaw += l.x; pitch = Mathf.Clamp(pitch - l.y, -88, 88); } public Quaternion Facing { get { return Quaternion.Euler(0, yaw, 0); } } public Quaternion Sight { get { return Quaternion.Euler(pitch, yaw, 0); } }
        /// Puszcza line i drabine
        public void Loosen() { hang = climb = false; swing = null; cout = -1; vel = push = Vector3.zero; vy = 0; }
        /// Pochylenie glowy w stopniach (test garderoby)
        public void Tilt(float p) { pitch = p; }
        /// Przenosi gracza razem z pociagiem: nowe miejsce i obrot o tyle, o ile obrocil sie wagon
        public void Carry(Vector3 p, float turn) { cc.enabled = false; transform.position = p; cc.enabled = true; peak = p.y; yaw += turn; vy = 0; vel = push = Vector3.zero; transform.rotation = Quaternion.Euler(0, yaw, 0); }
        public void Hurt(float d, Vector3 kick) { health -= d; push += kick; shake = Mathf.Max(shake, .5f); if (health <= 0) game.Faint(); }
        public void Bounce(float v) { vy = v; soft = true; }
        public bool Grounded { get { return cc.isGrounded; } }
        /// Predkosc w pionie, czy gracz jest w powietrzu (male uskoki sie nie licza) i jak gleboko ugina nogi po ladowaniu
        public float Lift { get { return vy; } } public bool Airborne { get { return airT > .12f || airT > 0 && vy > 2; } }
        public float Squash { get { float t = Time.time - hitAt, a = Mathf.Clamp01((hit - 3.5f) / 10); return t < .07f ? a * t / .07f : a * Mathf.Pow(Mathf.Clamp01(1 - (t - .07f) / Mathf.Lerp(.28f, .6f, a)), 2); } }
        /// Dokad gracz chce isc, nawet jezeli cos go blokuje
        public Vector3 Want { get { return vel; } }
        // ---------- lina i drabina ----------
        /// Lina, ktora gracz trzyma albo wlasnie lapie
        /// Sterowanie z testu automatycznego
        public Vector2 auto; public bool autoJump;
        public Swing swing; bool hang, climb, runs; Vector3 run; Vector3 pivot, rv, c0, c1, cx; float rope, hangT, ck, cout = -1;
        public bool Hanging { get { return hang; } } public bool Climbing { get { return climb; } } public bool Free_ { get { return !hang && !climb && !swing; } }
        public Vector3 Hands { get { return transform.position + Vector3.up * 1.95f; } }
        public void Hang(Vector3 p, Vector3 to) { hang = true; pivot = p; rope = Mathf.Max(3, (Hands - p).magnitude); rv = to * 5; run = to; runs = true; hangT = 0; vy = 0; }
        void LetGo(float jump) { if (hang) { vel = new Vector3(rv.x, 0, rv.z) * 1.08f; vy = rv.y * .7f + jump; } hang = climb = false; swing = null; peak = transform.position.y; soft = true; }
        /// Wahadlo: grawitacja, rozpedzanie klawiszami i stala dlugosc liny
        void Swinging(Vector3 dir, float dt, bool jump)
        {
            hangT += dt; if (runs)
            {
                // rozbieg do krawedzi z lina w rekach
                cc.Move((run * 5 + Vector3.down * 2.5f) * dt); rope = Mathf.Max(3, (Hands - pivot).magnitude); peak = transform.position.y; rv = run * 5.4f; if (!cc.isGrounded) runs = false; else if (hangT > 1.3f) LetGo(0); return;
            }
            var h = Hands; rv += (Vector3.down * 13 + dir * 5) * dt; rv *= 1 - .06f * dt; var q = h + rv * dt; q = pivot + (q - pivot).normalized * rope; var n = (q - pivot).normalized; rv -= n * Vector3.Dot(rv, n); var was = transform.position; cc.Move(q - h); var got = transform.position - was; if ((got - (q - h)).sqrMagnitude > .0009f) rv *= .86f; peak = transform.position.y;
            if (jump && hangT > .25f) LetGo(3.6f); else if (cc.isGrounded && hangT > 1) LetGo(0);
        }
        public void Climb(Vector3 low, Vector3 high, Vector3 exit, bool down) { climb = true; c0 = low; c1 = high; cx = exit; ck = down ? 1 : 0; cout = -1; vel = Vector3.zero; vy = 0; Face((exit - low)); }
        void Climbs(float move, float dt, bool jump)
        {
            float H = Mathf.Max(1, c1.y - c0.y); peak = transform.position.y; if (cout >= 0) { cout += dt * 2.6f; var to = cx + Vector3.up * .08f; transform.position = Vector3.Lerp(transform.position, to, Mathf.Clamp01(dt * 9)); if (cout >= 1) { cc.enabled = false; transform.position = to; cc.enabled = true; climb = false; cout = -1; soft = true; } return; }
            ck += move * dt * 2.7f / H; bob += Mathf.Abs(move) * dt * 5; var want = Vector3.Lerp(c0, c1, Mathf.Clamp01(ck)); cc.enabled = false; transform.position = Vector3.Lerp(transform.position, want, Mathf.Clamp01(dt * 12)); cc.enabled = true; if (ck >= 1 && move > 0) cout = 0; else if (ck <= 0 && move < 0) LetGo(0); else if (jump) LetGo(1.5f);
        }
        /// lampa przygasa na bliskich rzeczach, zeby ich nie przepalac
        void Dim(float dt)
        {
            RaycastHit h; float d = Physics.Raycast(cam.transform.position, cam.transform.forward, out h, 12) ? h.distance : 12; float want = Beam * Mathf.Clamp(Mathf.Pow(d / 9, 1.5f), .03f, 1); lamp.intensity = Mathf.Lerp(lamp.intensity, want, dt * 7);
        }
        /// Ciezsze rzeczy (stolki, beczki, skrzynie) przesuwaja sie, gdy gracz na nie wejdzie
        void OnControllerColliderHit(ControllerColliderHit h)
        {
            var r = h.collider.attachedRigidbody; if (!r || r.isKinematic || h.moveDirection.y < -.4f) return; var d = new Vector3(h.moveDirection.x, 0, h.moveDirection.z); if (d.sqrMagnitude < .01f) return; r.WakeUp(); float v = Mathf.Min(3.4f, vel.magnitude) * Mathf.Clamp(9 / r.mass, .22f, .9f); var now = r.linearVelocity; if (Vector3.Dot(now, d) < v) r.AddForceAtPosition(d * (v - Vector3.Dot(now, d)) * r.mass * .5f, h.point, ForceMode.Impulse);
        }
        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f); shake = Mathf.MoveTowards(shake, 0, dt * .5f); Dim(dt); Look.Head(lamp); if (locked) return;
            if (Cursor.lockState == CursorLockMode.Locked) { var l = Inp.Look; if (Time.time - born < .6f || l.sqrMagnitude > 3600 * Options.Sense * Options.Sense) l = Vector2.zero; yaw += l.x; pitch = Mathf.Clamp(pitch - l.y, -88, 88); }
            // twarde ladowanie; liczone klatke pozniej, bo grzyb albo gejzer moze jeszcze odbic gracza
            if (crash > 0) { float d = crash; crash = 0; if (!soft && vy <= 0) { health -= Mathf.Max(0, d - 8) * 6; shake = Mathf.Max(shake, .5f); if (body && body.Crash(vel, health <= 0)) return; if (health <= 0) { game.Faint(); return; } } }
            legs = Mathf.MoveTowards(legs, 1, dt * .55f); transform.rotation = Quaternion.Euler(0, yaw, 0); if (Inp.Lamp) lamp.enabled = spill.enabled = !lamp.enabled; if (Inp.Fly) { fly = !fly; vy = 0; }
            var mv = Inp.Move + auto; bool jump = Inp.Jump || autoJump; autoJump = false; var dir = transform.right * mv.x + transform.forward * mv.y; if (dir.sqrMagnitude > 1) dir.Normalize(); float sp = (Inp.Run ? 7.2f : 4.3f) * legs;
            float w = game.WaterY; swimming = transform.position.y + 1.05f < w; underwater = transform.position.y + 1.55f < w;
            if (hang) Swinging(dir, dt, jump); else if (climb) Climbs(mv.y, dt, jump); else if (fly) { cc.enabled = false; transform.position += (cam.transform.forward * mv.y + transform.right * mv.x + Vector3.up * (Inp.Jump ? 1 : 0)) * (Inp.Run ? 40 : 16) * dt; cc.enabled = true; }
            else if (swimming) { peak = transform.position.y; vy = Mathf.MoveTowards(vy, Inp.Jump ? 2.6f : pitch > 30 && mv.y > 0 ? -2.2f : Mathf.Clamp((w - 1.35f - transform.position.y) * 1.4f, -1, 1.2f), dt * 9); vel = Vector3.Lerp(vel, dir * (Inp.Run ? 3.6f : 2.6f), dt * 4); cc.Move((vel + Vector3.up * vy) * dt); }
            else
            {
                if (cc.isGrounded && vy < 0) vy = -3; if (cc.isGrounded && jump && vy <= 0) vy = 7f * Mathf.Lerp(.6f, 1, legs); vy -= 18 * dt; if (transform.position.y + .5f < w) sp *= .6f; vel = Vector3.Lerp(vel, dir * sp, dt * (cc.isGrounded ? 9 : 3)); push = Vector3.Lerp(push, Vector3.zero, dt * 4); var f = cc.Move((vel + push + Vector3.up * vy) * dt); if ((f & CollisionFlags.Above) != 0 && vy > 0) vy = 0;
                float y = transform.position.y; if (!cc.isGrounded) { peak = Mathf.Max(peak, y); airT += dt; } else { if (peak - y > Far && !soft && Time.time - born > 2) crash = peak - y; if (!ground) { hit = -vy; hitAt = Time.time; } peak = y; airT = 0; if (vy <= 0) soft = false; } ground = cc.isGrounded;
                if (cc.isGrounded) { float v = new Vector3(cc.velocity.x, 0, cc.velocity.z).magnitude; stepD += v * dt; }
            }
            if (underwater && !fly) { air -= dt / 22; if (air <= 0) { air = 0; health -= dt * 14; if (health <= 0) game.Faint(); } } else { air = Mathf.MoveTowards(air, 1, dt * .4f); health = Mathf.MoveTowards(health, 100, dt * 1.5f); }
            if (hang || climb || fly || swimming) { airT = 0; ground = true; }
            // glowa opada przy ladowaniu, a w locie lekko pochyla sie w strone ruchu
            sway = Mathf.Lerp(sway, Airborne ? Mathf.Clamp(-vy * .32f, -2.2f, 4) : 0, dt * 6); float dip = Squash;
            // glowa kolysze sie w rytmie krokow ciala, wiec dlonie nie plywaja w obrazie: najwyzej, gdy stopy sie mijaja
            float step = 0, going = new Vector2(cc.velocity.x, cc.velocity.z).magnitude; bool land = !climb && !hang && !fly && !swimming && !Airborne; if (!climb && body && body.miner && body.miner.Step(out step)) bob += Mathf.DeltaAngle(bob * Mathf.Rad2Deg, (step - body.miner.pose.walk.Top) * 360) * Mathf.Deg2Rad * (1 - Mathf.Exp(-dt * 18)); else if (land) bob += going * dt * 1.75f;
            gait = Mathf.MoveTowards(gait, climb || land && going > .4f ? 1 : 0, dt * 5);
            float s = shake * shake; cam.transform.localPosition = new Vector3(-Mathf.Cos(bob) * .026f * gait, 1.62f + Mathf.Abs(Mathf.Cos(bob)) * .034f * gait - dip * .24f + (body && body.miner ? body.miner.pose.walk.Sag : 0), 0) + new Vector3(Mathf.PerlinNoise(Time.time * 22, 1) - .5f, Mathf.PerlinNoise(2, Time.time * 24) - .5f, 0) * s * .55f; cam.transform.localRotation = Quaternion.Euler(pitch + sway + dip * 7, 0, (Mathf.PerlinNoise(Time.time * 18, 5) - .5f) * s * 9);
        }
    }
}
