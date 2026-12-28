using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    /// Szybki pociag towarowy w lobby. Czeka w mgle: gdy ktos wejdzie na tory, wypada z tunelu i nie hamuje.
    /// Cialem potraconego gracza zajmuje sie MinerBody.Struck. W grze sieciowej o przejezdzie decyduje host (ITrain), a o trafieniu komputer gracza, ktory stoi na torach.
    [DefaultExecutionOrder(-15)]
    public class FreightTrain : MonoBehaviour
    {
        /// Predkosc (m/s), jak gleboko w tunelu startuje przod i odstep wagonow
        public const float Speed = 45, Depth = 40, Gap = 10.2f; const float Nose = 5.3f; static readonly string[] Set = { "t2_loco", "t2_ore", "t2_box", "t2_ore", "t2_ore", "t2_box" };
        Game game; Transform body; Light head; float s, rest; int go = 1; bool hit; public bool Running { get; private set; } public int hits;
        float Length { get { return Gap * Set.Length; } }

        public static FreightTrain Create(Game g)
        {
            var o = new GameObject("Pociag towarowy"); var f = o.AddComponent<FreightTrain>(); f.game = g; var rb = o.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false; rb.interpolation = RigidbodyInterpolation.None; f.body = new GameObject("Sklad").transform; f.body.SetParent(o.transform, false);
            for (int i = 0; i < Set.Length; i++) { var c = Train.Part(Set[i], f.body, new Vector3(-Gap * i, 0, 0)); Train.Box(c.transform, 0, 2.05f, 0, i == 0 ? 10.4f : 10.2f, i == 0 ? 3.7f : 2.9f, 3.3f); }
            var l = f.head = new GameObject("Reflektor").AddComponent<Light>(); l.transform.SetParent(f.body, false); l.transform.localPosition = new Vector3(5.2f, 2.2f, 0); l.transform.localRotation = Quaternion.Euler(3, 90, 0); l.type = LightType.Spot; l.spotAngle = 80; l.innerSpotAngle = 34; l.color = new Color(1, .92f, .76f); l.intensity = 0; l.range = 60; l.shadows = LightShadows.None; f.body.gameObject.SetActive(false); return f;
        }
        /// Czy gracz stoi na torach w lobby (ponizej krawedzi peronu, miedzy wlotami albo w tunelu)
        bool OnRails(Player p, out float along)
        {
            var q = p.transform.position - Lobby.Track; along = Vector3.Dot(q, Lobby.Dir); float side = Vector3.Dot(q, Vector3.Cross(Vector3.up, Lobby.Dir)); return !game.world && !game.busy && !p.locked && !p.fly && !(p.body && p.body.Down) && Mathf.Abs(side) < 1.75f && q.y > -.9f && q.y < .5f && Mathf.Abs(along) < Lobby.Mouth + Depth;
        }
        /// Tor jest wolny, dopoki zwykly pociag nie wyjechal jeszcze z glebi tunelu
        bool Free { get { var t = game.train; return t.stage == Train.Stage.Away || t.stage == Train.Stage.Ordered; } }

        void FixedUpdate()
        {
            if (!Running || game.Net) return; if (game.world || !game.lobby.gameObject.activeSelf) { Stop(); return; } s += Speed * Time.fixedDeltaTime; if (s > Lobby.Mouth + Depth + Length) { Stop(); return; } Put(false);
        }
        void Update()
        {
            var p = game.player; float at; bool on = OnRails(p, out at); if (game.Net) Shared();
            if (!Running) { rest -= Time.deltaTime; if (on && rest <= 0 && Free) Go(at); return; }
            float x = go * at; // miejsce gracza na torze, liczone w kierunku jazdy
            float near = Mathf.Max(0, Mathf.Max(x - s, s - Length - x)); p.shake = Mathf.Max(p.shake, .55f * Mathf.Clamp01(1 - near / 45) * Mathf.Clamp01(1.4f - (p.transform.position - Lobby.Track - Lobby.Dir * at).magnitude / 14)); head.intensity = Mathf.MoveTowards(head.intensity, 420, Time.deltaTime * 900);
            Look.Beam(transform.position + transform.right * (Nose + .1f) + Vector3.up * 2, new Color(2.2f, 1.9f, 1.4f));
            if (!on || hit || x > s + .5f || x < s - Length) return;
            // w kierunku jazdy, w gore i w strone peronu, zeby cialo nie spadlo w przepasc
            hit = true; hits++; game.Struck(Lobby.Dir * (go * 14.5f) + Vector3.right * 3.5f + Vector3.up * 5, "Express freight. It does not stop here.");
        }
        /// Gra sieciowa: miejsce na torze wynika z zegara hosta, wiec u wszystkich pociag jest w tym samym miejscu
        void Shared()
        {
            var l = MineYourBusiness.Core.GameServices.Train; bool on = false; float at = 0; if (l != null && l.FreightWay != 0 && !game.world && !game.busy && game.lobby.gameObject.activeSelf) { float e = (float)(l.Now - l.FreightStart); at = -(Lobby.Mouth + Depth) + Speed * e; on = e >= 0 && at <= Lobby.Mouth + Depth + Length; }
            if (!on) { if (Running) Stop(); return; } if (!Running) Begin(l.FreightWay); s = at; Put(true);
        }
        void Go(float at)
        {
            // jedzie z blizszego tunelu; gdy zamowiony pociag juz czeka z tylu, zawsze przed nim, w te sama strone. Kto wszedl w glab tunelu, tego goni z drugiej strony.
            go = at > 0 ? -1 : 1; if (game.train.stage == Train.Stage.Ordered) go = 1; if (Mathf.Abs(at) > Lobby.Mouth + 6) go = at > 0 ? 1 : -1;
            if (game.Net) { rest = 1; var l = MineYourBusiness.Core.GameServices.Train; if (l != null) l.CallFreight(go); } else Begin(go);
        }
        void Begin(int way)
        {
            go = way; s = -(Lobby.Mouth + Depth); hit = false; Running = true; head.intensity = 0; Put(true); body.gameObject.SetActive(true); MineYourBusiness.Core.LocalSounds.Play(MineYourBusiness.Core.SoundId.TrainHorn, transform.position);
        }
        /// s = polozenie przodu na torze w kierunku jazdy
        void Put(bool now)
        {
            var d = Lobby.Dir * go; var at = Lobby.Track + d * (s - Nose); var q = Quaternion.LookRotation(Vector3.Cross(d, Vector3.up), Vector3.up); var rb = GetComponent<Rigidbody>(); if (now) { transform.SetPositionAndRotation(at, q); if (!game.Net) rb.interpolation = RigidbodyInterpolation.Interpolate; } else rb.MovePosition(at);
        }
        void Stop() { Running = false; rest = 1.5f; GetComponent<Rigidbody>().interpolation = RigidbodyInterpolation.None; body.gameObject.SetActive(false); Look.Beam(Vector3.zero, Color.black); }
    }
}
