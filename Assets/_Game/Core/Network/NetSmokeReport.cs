using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Core
{
    // The bug report page and the number of players, one window. Nothing is stored and nobody is counted.
    //   -netsmoke host -report [-out <folder>] [-shots <folder>]   needs the internet, talks to the real server as a test
    //   -netsmoke host -reportdead                                 no server: the menu lives on and the text stays
    //   -netsmoke host -report -esc                                typing under Esc in a game, nothing is sent
    public partial class NetSmoke
    {
        private bool reportRun;

        private IEnumerator ReportPage()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-esc") >= 0) { yield return ReportEsc(); yield break; }
            bool dead = Array.IndexOf(Environment.GetCommandLineArgs(), "-reportdead") >= 0;
            CaveTest.MainMenu front = null;
            yield return Until(() =>
            {
                if (!menu) menu = FindFirstObjectByType<CaveTest.NetMenu>();
                front = menu ? menu.Front : null;
                return front && front.Live;
            }, 30f, "the main menu is up");
            if (failed) yield break;
            Check(Hotline.Test, "the run talks to the server as a test");

            string clean = BugReport.Clean(@"Could not open C:\Users\Jan Nowak\save.json, host 192.168.0.10:7777 [fe80::1c2:3ff:fe4:5] code QX7T9M jan@mail.com https://a.b/c?token=1 eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9 by nowak", new[] { "Nowak" });
            bool leak = false;
            foreach (string bad in new[] { "Users", "nowak", "Nowak", "192.", "fe80", "QX7T9M", "@", "token", "eyJ" }) leak |= clean.Contains(bad);
            Check(!leak && clean.StartsWith("Could not open <path>"), "errors lose paths, names, addresses and codes: " + clean);

            if (dead) { yield return Wait(4f); Check(Headcount.Online < 0, "no server, so no number of players"); }
            else yield return Until(() => Headcount.Online >= 0, 20f, "the server says how many play");
            Step("players now: " + Headcount.Online);
            Check(front.Find("REPORT A BUG"), "the main menu has the button");
            yield return Wait(.5f);
            yield return Snap("report_title");

            expected = "Report test";
            Debug.LogError("Report test: this error is made on purpose, 192.168.0.10");
            expected = null;
            front.Do(CaveTest.MainMenu.Cmd.Enter);
            Check(front.page == CaveTest.MainMenu.Page.Report && front.Picked == "TEXT", "the button opens the page, the text field is chosen");
            Check(Array.Exists(BugReport.Errors, s => s.StartsWith("Report test") && s.Contains("<address>")), "the page shows the error without the address");
            BugReport.Send();
            Check(BugReport.State == BugReport.Phase.Writing, "an empty report is not sent");
            BugReport.Put("Test of the report page.\nZażółć gęślą jaźń, \"quotes\" and a long line that has to be broken because it does not fit into the field on the right side.");
            string written = BugReport.Text;
            yield return Wait(.5f);
            yield return Snap("report_page");
            front.Do(CaveTest.MainMenu.Cmd.Back);
            Check(front.page == CaveTest.MainMenu.Page.Title && front.Picked == "REPORT A BUG", "Esc goes back to the button");
            front.Do(CaveTest.MainMenu.Cmd.Enter);
            Check(BugReport.Text == written, "the text waits");
            front.Find("SEND");
            front.Do(CaveTest.MainMenu.Cmd.Enter);
            Check(BugReport.State == BugReport.Phase.Sending, "SEND sends");
            float slow = 0f, start = Time.realtimeSinceStartup;
            yield return null;
            while (BugReport.State == BugReport.Phase.Sending && Time.realtimeSinceStartup - start < 20f) { yield return null; slow = Mathf.Max(slow, Time.unscaledDeltaTime); }
            Check(slow < .25f, "the menu does not stop while it sends, longest frame " + (slow * 1000f).ToString("0", Plain) + " ms");
            if (dead) Check(BugReport.State == BugReport.Phase.Failed && BugReport.Trouble != "" && BugReport.Text == written, "the player reads why and keeps the text: " + BugReport.Trouble);
            else Check(BugReport.State == BugReport.Phase.Sent && BugReport.Text == "", "the report arrived " + BugReport.Trouble);
            yield return Wait(.5f);
            yield return Snap("report_after");
        }

        // The same page under Esc: letters go into the field and nowhere else.
        private IEnumerator ReportEsc()
        {
            Devices();
            yield return MenuReady();
            if (failed) yield break;
            var hosting = connection.HostAsync();
            yield return Until(() => hosting.IsCompleted && InLobby() && Players == 1 && !CaveTest.IntroFilm.Now, 90f, "a game for one is open");
            if (failed) yield break;
            menu = FindFirstObjectByType<CaveTest.NetMenu>();
            var front = menu.Front;
            yield return Wait(3f);
            Check(!GameServices.LocalBody.InputLocked, "the player can walk before Esc");
            yield return Tap(Key.Escape);
            yield return Until(() => front.page == CaveTest.MainMenu.Page.Pause, 5f, "Esc opened the pause menu");
            if (failed) yield break;
            yield return Until(() => Headcount.Online >= 0, 20f, "the server says how many play");
            yield return Wait(.5f);
            yield return Snap("report_esc_menu");
            Check(front.Find("REPORT A BUG"), "the pause menu has the button");
            yield return Tap(Key.Enter);
            yield return Until(() => front.page == CaveTest.MainMenu.Page.Report, 5f, "Enter opened the page");
            if (failed) yield break;
            string before = BugReport.Text;
            Vector3 stood = GameServices.LocalBody.Root.position;
            foreach (char c in "wsWS ad żółć ąęśźń")
            {
                var key = char.ToLowerInvariant(c) switch { 'w' => Key.W, 's' => Key.S, 'a' => Key.A, 'd' => Key.D, ' ' => Key.Space, 'ż' => Key.Z, 'ó' => Key.O, 'ł' => Key.L, 'ć' => Key.C, 'ą' => Key.A, 'ę' => Key.E, 'ś' => Key.S, 'ź' => Key.X, _ => Key.N };
                InputSystem.QueueStateEvent(keys, new KeyboardState(key));
                InputSystem.QueueTextEvent(keys, c);
                yield return Wait(.12f);
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                yield return Wait(.05f);
            }
            yield return Wait(.5f);
            Check(BugReport.Text == before + "wsWS ad żółć ąęśźń", "every letter is in the field: " + BugReport.Text);
            Check(front.page == CaveTest.MainMenu.Page.Report && front.Picked == "TEXT", "the menu stays on the field, it is on " + front.Picked);
            Vector3 moved = GameServices.LocalBody.Root.position - stood;
            Check(moved.magnitude < .05f, "the player stands still, moved " + moved.magnitude.ToString("0.00", Plain) + " m");
            yield return Snap("report_esc_page");
            yield return Tap(Key.Escape);
            yield return Until(() => front.page == CaveTest.MainMenu.Page.Pause, 5f, "Esc goes back to the pause menu");
            yield return Tap(Key.Escape);
            yield return Until(() => !front.On, 5f, "Esc closes the pause menu");
            yield return Wait(.5f);
            Check(!GameServices.LocalBody.InputLocked, "the player can walk again");
        }
    }
}
