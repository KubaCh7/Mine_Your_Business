using System.Collections;
using System.Collections.Generic;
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
    /// "pier": in Flooded Shaft, up and down the ladders of the first two piers with [E].
    /// "ladder": in a cave, up and down the first ladder with [E].
    /// "places": the floor kept in the lobby for the shop and the storage rack is free; saves net_places.png, the lobby seen from above.
    /// "abyss": in a cave with a chasm, the player drops into it and dies at the bottom, or is pulled back up in god mode.
    /// "ores": the ores of many caves, see NetTestOres.cs. "pits": the spider pits of many caves, see NetTestPits.cs. "routes": the ways of the monster, see NetTestRoutes.cs.
    /// "tutorial": the recordings, subtitles and marks of the tutorial, see NetTestTutorial.cs.
    /// "stairs": in the lobby, on foot from the square up both flights beside the bar and along the gallery to the doors of the crew quarters.
    /// Log: Logs/CaveTest/net_screens.txt or net_lift.txt, last line "END errors n". A failed check is also a Debug.LogError.
    public partial class NetTest : MonoBehaviour
    {
        Game g; ILocalBody body; StreamWriter log; int errors;

        public static void Run(Game game, ILocalBody b, string what)
        {
            var t = game.gameObject.AddComponent<NetTest>(); t.g = game; t.body = b; Directory.CreateDirectory(AutoTest.Dir);
            t.log = new StreamWriter(Path.Combine(AutoTest.Dir, "net_" + what + ".txt"), false) { AutoFlush = true }; t.W("START " + what); t.StartCoroutine(what == "lift" ? t.Ride() : what == "places" ? t.Places() : what == "ladder" ? t.Ladder() : what == "pier" ? t.Pier() : what == "stairs" ? t.Stairs() : what == "abyss" ? t.Chasm() : what == "ores" ? t.Ores() : what == "pits" ? t.Pits() : what == "routes" ? t.Routes() : what == "tutorial" ? t.Lessons() : t.Screens());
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

        // ---------- a fall into the chasm ----------
        IEnumerator Chasm()
        {
            yield return null; var w = g.world; Ok(w, "a cave is loaded"); if (!w) { End(); yield break; } var z = w.cave.zones.Find(x => !x.exit); if (z == null) { W("this cave has no chasm"); End(); yield break; }
            // a free column of air down to the bed, away from the walkways
            bool found = false; var top = Vector3.zero; for (int i = 0; i < 240 && !found; i++) { var p = z.At(i * .7f, (i % 24) * .03f); float bed = w.cave.BedAt(z, p.x, p.z); if (bed > z.floor + 2.5f) continue; p.y = z.floor + 12; found = !Physics.CheckSphere(p, 1.2f, MinerBody.Solid, QueryTriggerInteraction.Ignore) && !Physics.SphereCast(p, .6f, Vector3.down, out _, p.y - bed - 2, MinerBody.Solid, QueryTriggerInteraction.Ignore); if (found) top = p; }
            Ok(found, "there is free air over the bottom of the chasm"); if (!found) { End(); yield break; }
            Ok(g.Alive, "the player is alive before the fall"); g.player.Teleport(top, 0); float t = Time.time, low = top.y; bool up = false, god = TeamPerks.Mine(TeamPerk.God); while (g.Alive && Time.time - t < 8) { float y = g.player.transform.position.y; low = Mathf.Min(low, y); up |= y > top.y + 2; if (god && y > low + 3) break; yield return null; }
            if (god) { yield return new WaitForSeconds(1); Ok(g.Alive, "god mode: the fall did not kill"); Ok(g.player.transform.position.y > low + 3, "god mode: the player was pulled back up from " + N(low) + " to " + N(g.player.transform.position.y)); End(); yield break; }
            Ok(!g.Alive, "the fall killed, after " + N(Time.time - t) + " s and " + N(top.y - low) + " m"); Ok(!up, "nobody was pulled back up"); Ok(top.y - low > 4, "it died at the bottom and not at the edge"); End();
        }

        // ---------- a ladder in the cave ----------
        IEnumerator Ladder()
        {
            yield return null; var w = g.world; Ok(w, "a cave is loaded"); if (!w) { End(); yield break; } if (w.ladders.Count == 0) { W("this cave has no ladder"); End(); yield break; }
            Vector3 low = w.ladders[0][0], high = w.ladders[0][1], back = g.player.transform.position; float yaw = body.Root.eulerAngles.y; System.Action act; System.Func<Vector3, Vector3, float> flat = (a, b) => { a.y = b.y = 0; return (a - b).magnitude; };
            g.player.Teleport(low + Vector3.up * .1f, yaw); yield return new WaitForSeconds(.5f); string hint = w.Hint(g.player.transform.position, out act); Ok(hint != null && hint.StartsWith("[E] Climb") && act != null, "the ladder offers [E] at its foot: " + hint);
            if (act != null) act(); yield return new WaitForSeconds(1.3f); var p = g.player.transform.position; Ok(Mathf.Abs(p.y - high.y) < 1.2f && flat(p, high) < 2.5f, "the player stands at the top, " + N(p.y - low.y) + " m above the foot (the ladder is " + N(high.y - low.y) + " m)"); Ok(!g.player.locked && !body.InputLocked, "input is free again at the top");
            hint = w.Hint(p, out act); Ok(hint == "[E] Climb down" && act != null, "the ladder offers the way down: " + hint); if (act != null) act(); yield return new WaitForSeconds(1.3f);
            p = g.player.transform.position; Ok(Mathf.Abs(p.y - low.y) < 1.2f && flat(p, low) < 2.5f, "the player stands at the foot again, " + N(p.y - low.y) + " m above it"); g.player.Teleport(back, yaw); End();
        }

        // ---------- the ladder of a pier: out of the water and back ----------
        IEnumerator Pier()
        {
            yield return null; var w = g.world; Ok(w && w.piers.Count > 0, "a cave with a pier is loaded: " + (w ? w.piers.Count : 0)); if (!w || w.piers.Count == 0) { End(); yield break; }
            Vector3 back = g.player.transform.position; float yaw = body.Root.eulerAngles.y; System.Action act; System.Func<Vector3, Vector3, float> flat = (a, b) => { a.y = b.y = 0; return (a - b).magnitude; };
            foreach (var q in w.piers.GetRange(0, Mathf.Min(2, w.piers.Count)))
            {
                Vector3 wet = q[0], deck = q[1], look = deck - wet; look.y = 0; float face = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg; g.player.Teleport(new Vector3(wet.x, w.water - 1.3f, wet.z), face); yield return new WaitForSeconds(1.2f);
                var p = g.player.transform.position; string hint = w.Hint(p, out act); Ok(hint == "[E] Climb up" && act != null, "in the water, " + N(deck.y - p.y) + " m below the deck, swimming " + g.player.swimming + ": " + hint); if (act != null) act(); yield return new WaitForSeconds(1.2f);
                p = g.player.transform.position; Ok(Mathf.Abs(p.y - deck.y) < .3f && flat(p, deck) < .5f, "it stands on the deck, " + N(p.y - deck.y) + " m off its height"); Ok(!g.player.locked && !body.InputLocked, "input is free again on the deck");
                g.player.Teleport(deck + Vector3.up * .1f, face + 180); yield return new WaitForSeconds(.4f); g.player.Tilt(50); yield return null; yield return null; hint = w.Hint(g.player.transform.position, out act); Ok(hint == "[E] Climb down" && act != null, "looking at the ladder: " + hint); if (act != null) act(); yield return new WaitForSeconds(1.2f);
                p = g.player.transform.position; Ok(p.y < deck.y - 1 && flat(p, wet) < 1.5f, "it is in the water again, " + N(deck.y - p.y) + " m below the deck"); Ok(w.Hint(p, out act) == "[E] Climb up", "and can climb up again");
            }
            g.player.Teleport(back, yaw); End();
        }

        // ---------- the stairs to the beds ----------
        /// Pushes the body along the floor to a point, as fast as a player walks.
        IEnumerator March(Vector3 to, string what)
        {
            const float Speed = 4; var root = body.Root; float t = 0, way = 0, fall = to.y < root.position.y - 1 ? 4 : 1, last = root.position.y; Vector3 d; d = to - root.position; d.y = 0; float limit = d.magnitude / Speed * 1.6f + 1;
            while (t < limit) { d = to - root.position; d.y = 0; if (d.magnitude < .25f) break; var from = root.position; body.Controller.Move((d.normalized * Speed + Vector3.down * fall) * Time.deltaTime); way += (root.position - from).magnitude; last = root.position.y; t += Time.deltaTime; yield return null; }
            Ok(d.magnitude < .25f && Mathf.Abs(last - to.y) < .35f, what + ": " + N(t) + " s, " + N(way) + " m, now at height " + N(last) + " (wanted " + N(to.y) + "), " + N(d.magnitude) + " m left");
        }
        IEnumerator Stairs()
        {
            yield return new WaitForSeconds(.5f); var back = g.player.transform.position; float yaw = body.Root.eulerAngles.y;
            for (int k = 0; k < LobbyNew.Beds.Length; k++)
            {
                float a = LobbyNew.Beds[k] * Mathf.Deg2Rad; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); string name = "stairs " + LobbyNew.Beds[k].ToString("0.0", CultureInfo.InvariantCulture);
                // quarters 0 and 1 lie on the side of the first flight, 2 and 3 on the side of the second; the nearer door first
                int near = k == 0 ? 0 : 3, far = k == 0 ? 1 : 2; const float Deck = 4.24f; g.player.Teleport(d * (LobbyNew.StairLow - 2) + Vector3.up * .15f, yaw); yield return new WaitForSeconds(.4f);
                yield return StartCoroutine(March(d * 21.9f + Vector3.up * Deck, name + " up"));
                foreach (int q in new[] { near, far }) { Quarters.Middle(q, out var mid, out _); float s = (q % 2 == 0 ? 1 : -1) * 2, b = q < 2 ? 0 : -45 * Mathf.Deg2Rad; System.Func<float, Vector3> at = r => new Vector3(Mathf.Cos(b) * r - Mathf.Sin(b) * s, Deck, Mathf.Sin(b) * r + Mathf.Cos(b) * s); yield return StartCoroutine(March(at(21.2f), name + " to the door of quarter " + q)); if (g.lobby.quarters.IsOpen(q)) { yield return StartCoroutine(March(at(23.4f), name + " through the door of quarter " + q)); yield return StartCoroutine(March(mid, name + " into quarter " + q)); yield return StartCoroutine(March(at(23.4f), name + " back to the door of quarter " + q)); yield return StartCoroutine(March(at(21.2f), name + " out of quarter " + q)); } }
                yield return StartCoroutine(March(d * 21.9f + Vector3.up * Deck, name + " back to the top")); yield return StartCoroutine(March(d * (LobbyNew.StairLow - 1.5f), name + " down"));
            }
            g.player.Teleport(back, yaw); End();
        }

        // ---------- places kept for other systems ----------
        /// Flat floor under the whole footprint and the strip in front of it, and nothing standing in either
        static bool Fits(Vector3 p, float yaw, Vector3 size, float front, out float floor) { string why; return Fits(p, yaw, size, front, out floor, false, out why); }
        /// tell = say in why what is wrong, for the places that are really in use
        static bool Fits(Vector3 p, float yaw, Vector3 size, float front, out float floor, bool tell, out string why)
        {
            int ground = ~((1 << Loose.Man) | (1 << Loose.Small) | (1 << 2)), solid = ~((1 << Loose.Man) | (1 << 2)); var q = Quaternion.Euler(0, yaw, 0); RaycastHit hit; float lo = 1e9f, hi = -1e9f; floor = p.y; why = "";
            for (int i = -1; i <= 1; i++) for (int k = -1; k <= 2; k++) { var o = q * new Vector3(i * size.x * .5f, 0, k <= 1 ? k * size.z * .5f : -(size.z * .5f + front)); if (!Physics.Raycast(p + o + Vector3.up * 1.2f, Vector3.down, out hit, 2.2f, ground, QueryTriggerInteraction.Ignore) || hit.normal.y < .95f) { why = "no flat floor"; return false; } lo = Mathf.Min(lo, hit.point.y); hi = Mathf.Max(hi, hit.point.y); }
            if (hi - lo > .06f) { why = "the floor is uneven by " + N(hi - lo) + " m"; return false; } floor = lo; var mid = new Vector3(p.x, lo, p.z);
            Vector3 c1 = mid + Vector3.up * (size.y * .5f + .1f), h1 = new Vector3(size.x * .5f + .1f, size.y * .5f - .05f, size.z * .5f + .1f), c2 = mid + q * new Vector3(0, 1.1f, -(size.z * .5f + front * .5f)), h2 = new Vector3(size.x * .5f, .95f, front * .5f);
            if (!Physics.CheckBox(c1, h1, q, solid, QueryTriggerInteraction.Ignore) && !Physics.CheckBox(c2, h2, q, solid, QueryTriggerInteraction.Ignore)) return true;
            if (tell) { foreach (var c in Physics.OverlapBox(c1, h1, q, solid, QueryTriggerInteraction.Ignore)) why += " inside: " + c.name + " " + c.bounds.min.ToString("0.0") + " to " + c.bounds.max.ToString("0.0"); foreach (var c in Physics.OverlapBox(c2, h2, q, solid, QueryTriggerInteraction.Ignore)) why += " in front: " + c.name + " " + c.bounds.min.ToString("0.0") + " to " + c.bounds.max.ToString("0.0"); }
            return false;
        }
        IEnumerator Places()
        {
            foreach (var b in g.lobby.GetComponentsInChildren<QuotaBoard>()) b.gameObject.SetActive(false); foreach (var b in g.lobby.GetComponentsInChildren<PickaxeRack>()) b.gameObject.SetActive(false); yield return new WaitForSeconds(.5f);
            // the shop and the rack stand on their places already: the question is whether the lobby itself leaves them free
            var placed = new List<Collider>(); foreach (var c in FindObjectsByType<Collider>(FindObjectsSortMode.None)) if (c.enabled && c.GetComponentInParent<Unity.Netcode.NetworkObject>()) { c.enabled = false; placed.Add(c); }
            const float X0 = -56, Z0 = -34, S = .2f; const int PW = 460, PH = 340; var px = new Color32[PW * PH]; int ground = ~((1 << Loose.Man) | (1 << Loose.Small) | (1 << 2)), solid = ~((1 << Loose.Man) | (1 << 2)); RaycastHit hit;
            // the lobby from above, one pixel per 20 cm: green = floor with room to stand (brighter = higher), red = something stands there, black = no floor
            for (int j = 0; j < PH; j++) for (int i = 0; i < PW; i++)
                {
                    var at = new Vector3(X0 + (i + .5f) * S, 2.4f, Z0 + (j + .5f) * S); var c = new Color32(0, 0, 0, 255);
                    if (Physics.Raycast(at, Vector3.down, out hit, 6, ground, QueryTriggerInteraction.Ignore) && hit.normal.y > .7f) { bool free = !Physics.CheckBox(hit.point + Vector3.up * 1.6f, new Vector3(S * .5f, 1.3f, S * .5f), Quaternion.identity, solid, QueryTriggerInteraction.Ignore); byte v = (byte)Mathf.Clamp(110 + hit.point.y * 45, 40, 255); c = free ? new Color32(0, v, (byte)(v / 3), 255) : new Color32(v, 0, 0, 255); }
                    px[i + j * PW] = c;
                }
            System.Action<Vector3, Color32> dot = (p, c) => { int i = (int)((p.x - X0) / S), j = (int)((p.z - Z0) / S); if (i >= 0 && j >= 0 && i < PW && j < PH) px[i + j * PW] = c; };
            // every place a thing of that size could stand, as a faint dot, for whoever has to move a place later
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-placesearch") >= 0) foreach (string name in Lobby.Places)
                {
                    if (name == MineYourBusiness.Core.LobbyPlaces.QuotaBoard) continue;
                    Vector3 p0, size; float yaw0, front, floor; Lobby.Place(name, out p0, out yaw0, out size, out front); int found = 0;
                    for (int turn = 0; turn < 9; turn++) for (float x = -48; x <= 30; x += .5f) for (float z = -30; z <= 30; z += .5f)
                            {
                                if (x * x + z * z < 64 || !Physics.Raycast(new Vector3(x, 2.4f, z), Vector3.down, out hit, 6, ground, QueryTriggerInteraction.Ignore)) continue; float yaw = turn < 8 ? turn * 45 : yaw0; var p = new Vector3(x, hit.point.y, z); if (!Fits(p, yaw, size, front, out floor)) continue;
                                found++; W("CAND " + name + " " + N(x) + " " + N(floor) + " " + N(z) + " yaw " + yaw.ToString("0")); dot(p, name == MineYourBusiness.Core.LobbyPlaces.Shop ? new Color32(60, 120, 255, 255) : new Color32(255, 220, 60, 255));
                            }
                    W("candidates for " + name + ": " + found);
                }
            foreach (string name in Lobby.Places)
            {
                if (name == MineYourBusiness.Core.LobbyPlaces.QuotaBoard) continue; // hangs on the houses
                Vector3 p, size; float yaw, front, floor; Lobby.Place(name, out p, out yaw, out size, out front); string why; bool fits = Fits(p, yaw, size, front, out floor, true, out why); if (!fits) W("in the way:" + why);
                Ok(fits, "the place kept for " + name + " at (" + N(p.x) + ", " + N(p.y) + ", " + N(p.z) + ") facing " + yaw.ToString("0") + " is flat and free, with " + N(front) + " m of free floor in front"); Ok(Mathf.Abs(floor - p.y) < .06f, "its height is the floor's: " + N(p.y) + " against " + N(floor));
                bool away = p.x * p.x + p.z * p.z > 49 && Vector3.Distance(p, Lobby.Spawn) > 4 && Vector3.Distance(p, Lobby.Desk) > 5; Ok(away, "it keeps clear of the lift, the lobby places of the players and the train terminal");
                // the outline in white, the served side in orange
                var q = Quaternion.Euler(0, yaw, 0); for (float u = -.5f; u <= .5f; u += .01f) { dot(p + q * new Vector3(u * size.x, 0, size.z * .5f), new Color32(255, 255, 255, 255)); dot(p + q * new Vector3(u * size.x, 0, -size.z * .5f), new Color32(255, 150, 40, 255)); dot(p + q * new Vector3(size.x * .5f, 0, u * size.z), new Color32(255, 255, 255, 255)); dot(p + q * new Vector3(-size.x * .5f, 0, u * size.z), new Color32(255, 255, 255, 255)); dot(p + q * new Vector3(u * size.x, 0, -size.z * .5f - front), new Color32(255, 150, 40, 255)); }
            }
            var tex = new Texture2D(PW, PH, TextureFormat.RGBA32, false); tex.SetPixels32(px); tex.Apply(false); File.WriteAllBytes(Path.Combine(AutoTest.Dir, "net_places.png"), tex.EncodeToPNG()); Destroy(tex); foreach (var b in g.lobby.GetComponentsInChildren<QuotaBoard>(true)) b.gameObject.SetActive(true); foreach (var b in g.lobby.GetComponentsInChildren<PickaxeRack>(true)) b.gameObject.SetActive(true); foreach (var c in placed) if (c) c.enabled = true; End();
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
