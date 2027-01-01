using System;
using System.Collections;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The bug report page and the number of players, one window. Nothing is stored and nobody is counted.
    //   -netsmoke host -report [-out <folder>] [-shots <folder>]   needs the internet, talks to the real server as a test
    //   -netsmoke host -reportdead                                 no server: the menu lives on and the text stays
    public partial class NetSmoke
    {
        private bool reportRun;

        private IEnumerator ReportPage()
        {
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
    }
}
