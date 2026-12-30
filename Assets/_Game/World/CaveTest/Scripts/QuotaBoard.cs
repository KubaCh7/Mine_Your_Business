using System.Collections.Generic;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// Network game: the wide quota screen above the balcony of the bar. It shows the trips left before the quota is due, the value of all the ore in the lobby against the quota, and the percentage. Every machine builds its own and reads IQuotaState; nothing here is sent.
    /// It hangs on the three houses and faces the square. Its place (LobbyPlaces.QuotaBoard) is the middle of the lower edge.
    public class QuotaBoard : MonoBehaviour
    {
        const int PW = 320, PH = 128; const float Wide = 13.4f, High = Wide * PH / PW, Rim = .22f;
        static readonly Color32 Off = new Color32(0, 0, 0, 255), Green = TermTheme.Hex(0x2BFF5C), Dim = TermTheme.Hex(0x2BFF5C, .42f), Faint = TermTheme.Hex(0x2BFF5C, .14f), Pale = TermTheme.Hex(0xE6FFE9), Amber = TermTheme.Hex(0xFFA83C), Red = TermTheme.Hex(0xFF5030), Ember = TermTheme.Hex(0xFF5030, .42f);
        TermCanvas c; readonly List<Object> made = new List<Object>(); Light glow; Lobby lobby; float next, shown = -1; bool blink;

        public static QuotaBoard Create(Lobby l)
        {
            Vector3 p, size; float yaw, front; if (!Lobby.Place(LobbyPlaces.QuotaBoard, out p, out yaw, out size, out front)) return null; var o = new GameObject("Quota board"); o.transform.SetParent(l.transform, false); o.transform.localPosition = p; o.transform.localRotation = Quaternion.Euler(0, yaw, 0); var b = o.AddComponent<QuotaBoard>(); b.lobby = l; b.Build(); return b;
        }
        T Keep<T>(T x) where T : Object { made.Add(x); return x; }
        void Build()
        {
            var frame = new Mt(0x2C2E31, .6f, .4f); var black = new Mt(0x050607, .3f); var steel = new Mt(0x6B7078, .6f, .6f); var lit = new Mt(0x2BFF5C, .5f, 0, 1.6f); float mid = Rim + High / 2; var s = new Slab();
            s.Box(new Vector3(0, mid, 0), new Vector3(Wide + .04f, High + .04f, .22f), black);
            foreach (float d in new[] { -1f, 1f })
            {
                s.Box(new Vector3(d * (Wide + Rim) / 2, mid, 0), new Vector3(Rim, High + Rim * 2, .34f), frame, .04f); s.Box(new Vector3(0, mid + d * (High + Rim) / 2, 0), new Vector3(Wide, Rim, .34f), frame, .04f); s.Box(new Vector3(d * (Wide + Rim) / 2, mid, -.175f), new Vector3(.05f, High * .6f, .012f), lit);
                // arms back to the houses
                foreach (float x in new[] { -5.8f, 0, 5.8f }) { s.Box(new Vector3(x, mid + d * 1.5f, .75f), new Vector3(.18f, .18f, 1.3f), steel, .03f); s.Box(new Vector3(x, mid + d * 1.5f, .14f), new Vector3(.5f, .5f, .08f), steel, .02f); }
            }
            var mat = Keep(Props.New("Boss", null)); mat.SetFloat("_FloorY", BossRoom.Floor); var body = new GameObject("Frame", typeof(MeshFilter), typeof(MeshRenderer)); body.transform.SetParent(transform, false); body.GetComponent<MeshFilter>().sharedMesh = Keep(s.Build("Quota board")); body.GetComponent<MeshRenderer>().sharedMaterial = mat;
            Wall(new Vector3(0, mid, 0), new Vector3(Wide + Rim * 2, High + Rim * 2, .34f));
            c = new TermCanvas("Quota board", PW, PH); var pic = Keep(Props.New("BossScreen", c.tex)); var up = Vector3.up * mid;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); foreach (var q in new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) }) { v.Add(up + new Vector3((q.x - .5f) * Wide, (q.y - .5f) * High, -.118f)); n.Add(Vector3.back); uv.Add(q); }
            var glass = new GameObject("Screen", typeof(MeshFilter), typeof(MeshRenderer)); glass.transform.SetParent(transform, false); glass.GetComponent<MeshFilter>().sharedMesh = Keep(Props.Build("Quota screen", v, n, uv, new[] { 0, 1, 2, 0, 2, 3 })); var r = glass.GetComponent<MeshRenderer>(); r.sharedMaterial = pic; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // a little of its light on the roof and the balcony
            glow = new GameObject("Glow").AddComponent<Light>(); glow.transform.SetParent(transform, false); glow.transform.localPosition = new Vector3(0, .6f, -2.6f); glow.type = LightType.Point; glow.color = new Color(.35f, 1, .5f); glow.intensity = 4; glow.range = 11; glow.shadows = LightShadows.None;
        }
        void Wall(Vector3 p, Vector3 s) { var b = gameObject.AddComponent<BoxCollider>(); b.center = p; b.size = s; }
        void OnDestroy() { if (c != null) c.Free(); foreach (var x in made) if (x) Destroy(x); }

        void Update()
        {
            if (Time.time < next || c == null) return; next = Time.time + .1f; var eye = lobby.game.player.cam.transform.position; bool near = (eye - transform.position).sqrMagnitude < 3600; if (glow.enabled != near) glow.enabled = near; if (!near) return;
            blink = Mathf.Repeat(Time.time, 1.2f) < .8f; var q = GameServices.Quota; if (q == null) { c.Clear(Off); c.Mid(50, "NO SIGNAL", Dim, 4); c.Send(); shown = -1; return; } Draw(q); c.Send();
        }
        void Draw(IQuotaState q)
        {
            int all = q.Stash + q.Earned, days = q.DaysLeft; var day = GameServices.Day; bool lost = day != null && day.Phase == DayPhase.GameOver, due = days == 0 && !lost, enough = all >= q.Target;
            // the number counts up and down instead of jumping
            shown = shown < 0 || Mathf.Abs(all - shown) < 2 ? all : Mathf.Lerp(shown, all, .28f); int sum = Mathf.RoundToInt(shown); var main = lost ? Red : enough ? Green : due ? Amber : Green;
            c.Clear(Off); for (int y = 0; y < PH; y += 4) c.Box(0, y, PW, 1, Faint); c.Frame(0, 0, PW, PH, Dim); c.Box(0, 0, PW, 18, Faint); c.Text(8, 2, "QUOTA", Pale, 2); c.Right(PW - 8, 2, "DEBT HOLE", Dim, 2);
            if (lost) { c.Mid(42, "QUOTA MISSED", blink ? Red : Ember, 4); c.Mid(94, "ORDER A TRAIN TO RESTART", Pale, 2); return; }
            // three columns: the days, the money, the percentage
            c.Center(39, 24, days == 1 ? "DAY" : "DAYS", Dim, 2); c.Center(39, 44, days.ToString(), due && !blink ? Dim : due ? Amber : Pale, 4); c.Center(39, 75, "LEFT", Dim, 2); c.Box(76, 24, 1, 63, Dim); c.Box(240, 24, 1, 63, Dim);
            string s = "$" + sum; int z = TermCanvas.Wide(s, 5) <= 150 ? 5 : TermCanvas.Wide(s, 4) <= 150 ? 4 : 3; c.Center(158, 26 + (35 - 7 * z) / 2, s, main, z); c.Center(158, 70, "OF $" + q.Target, Pale, 2);
            float k = shown / Mathf.Max(1, q.Target); int pc = Mathf.FloorToInt(k * 100 + .001f); c.Center(279, 44, (pc > 999 ? 999 : pc) + "%", main, 3);
            c.Frame(8, 92, PW - 16, 14, Dim); int cells = Mathf.Clamp(Mathf.FloorToInt(k * 50 + .001f), 0, 50); for (int i = 0; i < 50; i++) c.Box(10 + i * 6, 94, 5, 10, i < cells ? main : Faint);
            string line; var tone = Pale; if (due) { line = enough ? "TAKE THE ORE TO THE BOSS" : "NO TRAIN BEFORE YOU PAY"; tone = blink ? enough ? Green : Amber : Dim; } else if (q.Paid) { line = q.Change > 0 ? "PAID. CASH IS ON THE LIFT" : "PAID. NEXT QUOTA IS UP"; tone = Green; } else line = "ONE TRIP IS ONE DAY"; c.Mid(110, line, tone, 2);
        }
    }
}
