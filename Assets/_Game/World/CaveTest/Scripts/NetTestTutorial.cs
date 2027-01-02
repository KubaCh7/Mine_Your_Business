using System.Collections;
using MineYourBusiness.Core;
using UnityEngine;

namespace CaveTest
{
    /// "tutorial": every recording is there and as long as the script says, the subtitles fit it, every mark lies in the lobby.
    /// Started with -tutorial (-netsmoke world -selftest tutorial -tutorial) it also waits for the first line, skips it, waits for the next one and ends the tutorial.
    public partial class NetTest
    {
        IEnumerator Lessons()
        {
            var tut = g.GetComponent<Tutorial>(); Ok(tut, "the game has a tutorial"); if (!tut) { End(); yield break; }
            Ok(System.Enum.GetValues(typeof(Lesson)).Length == TutorialPlan.Count, "every step has a line: " + TutorialPlan.Count);
            for (int i = 0; i < TutorialPlan.Count; i++)
            {
                var s = TutorialPlan.Steps[i]; var c = tut.Clip(i); Ok(c && Mathf.Abs(c.length - s.length) < .2f, s.clip + ": " + (c ? N(c.length) : "missing") + " s, script " + N(s.length) + " s");
                bool order = s.text.Length == s.from.Length && s.from[0] == 0; for (int k = 1; k < s.from.Length && order; k++) order = s.from[k] > s.from[k - 1] && s.from[k] < s.length; Ok(order, s.clip + ": the subtitles follow each other");
            }
            var bounds = new Bounds(new Vector3(0, 5, 0), new Vector3(100, 40, 100));
            foreach (var l in new[] { Lesson.Pickaxe, Lesson.Quota, Lesson.Train, Lesson.Bay }) { Vector3 p; bool there = tut.Where(l, out p); Ok(there && bounds.Contains(p), "the mark for " + l + " is in the lobby: " + p); }
            Ok(LocalHands.Mine != null, "the player tells what it carries");
            string all = ""; for (int i = 0; i < 50; i++) all = Options.With(all, "game-" + i, i); all = Options.With(all, "game-20", 7);
            Ok(Options.HeardIn(all, "game-20") == 7 && Options.HeardIn(all, "game-49") == 49 && Options.HeardIn(all, "game-4") == 0 && Options.HeardIn("", "game-1") == 0 && all.Split(';').Length == 40, "every game keeps its own steps, the oldest drop out");
            if (tut.enabled)
            {
                float end = Time.realtimeSinceStartup + 12; while (tut.At < 0 && Time.realtimeSinceStartup < end) yield return null; Ok(tut.At == (int)Lesson.Welcome, "the first step plays: " + tut.At);
                yield return new WaitForSeconds(1); tut.Skip(); Ok(tut.At < 0 && Options.Tutorial && Options.Lessons == 1 << (int)Lesson.Welcome, "only the step on the screen is skipped");
                end = Time.realtimeSinceStartup + 6; while (tut.At < 0 && Time.realtimeSinceStartup < end) yield return null; Ok(tut.At > (int)Lesson.Welcome, "the next step still comes: " + tut.At);
                Tutorial.Set(false); yield return null; Ok(tut.At < 0 && !Options.Tutorial, "it can be ended"); Tutorial.Set(true); Ok(Options.Lessons == 0, "turned on again it starts over");
            }
            End();
        }
    }
}
