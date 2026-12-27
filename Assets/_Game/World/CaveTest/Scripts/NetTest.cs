using System.Collections;
using System.Globalization;
using System.IO;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// Network mode self-test, started through NetWorld.SelfTest by the editor smoke test of scene Main.
    /// It does what a player does with [E] at a wardrobe computer and at the lift, and checks how the world and the
    /// networked body hand over the input lock, the mouse and the camera.
    /// "screens": the wardrobe screen and the lift screen, opened and closed. "lift": one ride down on the platform.
    /// Log: Logs/CaveTest/net_screens.txt or net_lift.txt, last line "END errors n". A failed check is also a Debug.LogError.
    public class NetTest : MonoBehaviour
    {
        Game g; ILocalBody body; StreamWriter log; int errors;

        public static void Run(Game game, ILocalBody b, string what)
        {
            var t = game.gameObject.AddComponent<NetTest>(); t.g = game; t.body = b; Directory.CreateDirectory(AutoTest.Dir);
            t.log = new StreamWriter(Path.Combine(AutoTest.Dir, "net_" + what + ".txt"), false) { AutoFlush = true }; t.W("START " + what); t.StartCoroutine(what == "lift" ? t.Ride() : t.Screens());
        }
        void OnDestroy() { if (log != null) { log.Close(); log = null; } }
        void W(string s) { if (log != null) log.WriteLine(Time.realtimeSinceStartup.ToString("0.0", CultureInfo.InvariantCulture) + " " + s); }
        void Ok(bool ok, string what) { W((ok ? "OK   " : "FAIL ") + what); if (!ok) { errors++; Debug.LogError("CaveTest net test: " + what); } }
        void End() { W("END errors " + errors); if (log != null) { log.Close(); log = null; } Destroy(this); }
        static string N(float v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }
        /// Puts the player on the floor below a point, looking along a direction
        bool Stand(Vector3 from, Vector3 look)
        {
            RaycastHit h; if (!Physics.Raycast(from, Vector3.down, out h, 4, ~((1 << Loose.Man) | (1 << Loose.Small) | (1 << 2)), QueryTriggerInteraction.Ignore)) return false;
            look.y = 0; g.player.Teleport(h.point + Vector3.up * .06f, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg); return true;
        }

        IEnumerator Screens()
        {
            yield return new WaitForSeconds(.5f); var eye = body.Eyes.transform; System.Action act; string hint;
            // ---------- wardrobe computer ----------
            var closets = g.lobby.screens.Closets; Ok(closets.Count > 0, "wardrobe computers exist: " + closets.Count); if (closets.Count == 0) { End(); yield break; }
            var s = closets[0]; var f = s.forward; f.y = 0; f.Normalize(); Ok(Stand(s.position - f * 1.15f, f), "stood in front of a wardrobe computer"); yield return new WaitForSeconds(.6f);
            hint = g.lobby.life.Hint(out act); Ok(hint == "[E] Change your look" && act != null, "the wardrobe offers [E]: " + hint); Ok(body.UseTaken, "the body is told that the world takes E here");
            var home = eye.localPosition; var at = body.Root.position; if (act != null) act(); yield return new WaitForSeconds(1.7f);
            Ok(g.lobby.screens.dress && g.lobby.screens.Full > .99f, "the wardrobe screen is open"); Ok(g.player.locked && body.InputLocked, "input is locked while the wardrobe screen is open"); Ok(Cursor.lockState == CursorLockMode.None, "the mouse is free on the wardrobe screen: " + Cursor.lockState);
            Ok((eye.position - s.position).magnitude < 1.1f, "the camera moved to the monitor, " + N((eye.position - s.position).magnitude) + " m away"); Ok((body.Root.position - at).magnitude < .05f, "the body stayed in place while locked");
            g.lobby.screens.Leave(); yield return new WaitForSeconds(1.7f);
            Ok(!g.lobby.screens.dress && g.lobby.screens.Full <= 0, "the wardrobe screen is closed"); Ok(!g.player.locked && !body.InputLocked, "input is free again after the wardrobe"); Ok(Cursor.lockState == CursorLockMode.Locked, "the mouse is back in the game after the wardrobe: " + Cursor.lockState);
            Ok((eye.localPosition - home).magnitude < .08f, "the camera is back in the head, off by " + N((eye.localPosition - home).magnitude) + " m");
            // ---------- lift computer (the same place as in Lift.Build) ----------
            var lift = g.lobby.lift; Ok(lift, "the lift exists"); if (!lift) { End(); yield break; }
            var d = new Vector3(1, 0, 1).normalized; var glass = lift.transform.TransformPoint(d * 4.447f + new Vector3(1, 0, -1).normalized * -.22f + Vector3.up * 1.315f);
            Ok(Stand(glass - d * 1.15f + Vector3.up * .5f, d), "stood in front of the lift computer"); yield return new WaitForSeconds(.6f);
            hint = lift.Hint(out act); Ok(hint == "[E] Lift controls" && act != null, "the lift offers [E]: " + hint); home = eye.localPosition; if (act != null) act(); yield return new WaitForSeconds(1.7f);
            Ok(lift.open && lift.Full > .99f, "the lift screen is open"); Ok(g.player.locked && body.InputLocked, "input is locked while the lift screen is open"); Ok(Cursor.lockState == CursorLockMode.None, "the mouse is free on the lift screen: " + Cursor.lockState);
            lift.open = false; yield return new WaitForSeconds(1.7f);
            Ok(lift.Full <= 0 && !g.player.locked && !body.InputLocked, "the lift screen is closed and input is free"); Ok(Cursor.lockState == CursorLockMode.Locked, "the mouse is back in the game after the lift screen: " + Cursor.lockState);
            Ok((eye.localPosition - home).magnitude < .08f, "the camera is back in the head, off by " + N((eye.localPosition - home).magnitude) + " m"); End();
        }

        IEnumerator Ride()
        {
            yield return new WaitForSeconds(.5f); var lift = g.lobby.lift; Ok(lift, "the lift exists"); if (!lift) { End(); yield break; }
            Ok(Stand(new Vector3(2.2f, 2, 0), Vector3.left), "stood on the lift platform"); yield return new WaitForSeconds(.6f); var p = g.player;
            float above = p.transform.position.y - lift.Y, worst = 0, t = 0; bool rode = false; Ok(lift.On(p.transform.position) && body.Controller.isGrounded, "the player stands on the platform, " + N(above) + " m above its level");
            lift.Send(true); while (t < 17 && !(lift.Moving == 0 && lift.Down)) { yield return null; t += Time.deltaTime; if (lift.Moving == 0) continue; if (p.Mount) rode = true; if (t > .4f) worst = Mathf.Max(worst, Mathf.Abs(p.transform.position.y - lift.Y - above)); }
            Ok(lift.Down, "the platform reached the bottom after " + N(t) + " s, level " + N(lift.Y)); Ok(rode, "the platform carried the body"); Ok(worst < .35f, "the body stayed on the platform floor during the ride, worst gap " + N(worst) + " m");
            yield return new WaitForSeconds(.5f); Ok(lift.On(p.transform.position) && body.Controller.isGrounded, "the player stands on the platform at the bottom, y " + N(p.transform.position.y)); Ok(!g.lobby.Lost(p.transform.position), "the lobby does not count the player as fallen"); End();
        }
    }
}
