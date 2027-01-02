using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Core
{
    // The scene at the boss when the crew hands over too little (CaveTest.ShortFilm).
    // -short: one window, -netsmoke host -short -shots <folder>. The film alone from the lobby with pictures, and once
    // more and skipped. How it comes about, and the losing cutscene right behind it: -sleep -cutscene, two windows.
    public sealed partial class NetSmoke
    {
        private bool shortRun;

        private static CaveTest.ShortFilm ShortNow => CaveTest.ShortFilm.Now;

        private IEnumerator WatchShort()
        {
            yield return Until(() => ShortNow && ShortNow.Ready, 5f, "short: the boss sits there");
            if (failed) yield break;
            Check(Camera.allCameras.Count(c => c.targetTexture == null) == 1, "short: one camera draws the film");
            for (var shot = CaveTest.ShortShot.Count; shot <= CaveTest.ShortShot.Look && !failed; shot++)
            {
                float length = CaveTest.ShortPlan.Length(shot);
                yield return Until(() => ShortNow && ShortNow.shot == shot, 12f, "short: " + shot);
                yield return Until(() => !ShortNow || ShortNow.shot != shot || ShortNow.t > length * .3f, 9f, "short: into " + shot);
                yield return Snap("short_" + (int)shot + "a_" + shot);
                yield return Until(() => !ShortNow || ShortNow.shot != shot || ShortNow.t > length * .75f, 9f, "short: further into " + shot);
                yield return Snap("short_" + (int)shot + "b_" + shot);
            }
            yield return Until(() => !ShortNow, 8f, "short: the film is over");
            int lines = CaveTest.ShortPlan.Voice.Length, sounds = CaveTest.ShortPlan.Sounds.Length;
            Check(CaveTest.ShortFilm.Heard == lines, "short: every line was said (" + CaveTest.ShortFilm.Heard + " of " + lines + ")");
            Check(CaveTest.ShortFilm.Played == sounds, "short: every sound was played (" + CaveTest.ShortFilm.Played + " of " + sounds + ")");
        }

        private IEnumerator ShortRun()
        {
            Devices();
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Day != null && Line != null, 60f, "the host stands in the lobby");
            if (failed) yield break;
            yield return Wait(1.5f);
            Check(Mathf.Approximately(Settings.shortSeconds, CaveTest.ShortPlan.Seconds), "short: the host waits as long as the film lasts");
            var game = FindFirstObjectByType<CaveTest.Game>();
            var eyes = game.player.cam;
            for (int round = 0; round < 2; round++)
            {
                int done = 0;
                game.cut = true;
                CaveTest.ShortFilm.Play(game, () => { done++; game.cut = false; });
                if (round == 0) yield return WatchShort();
                else
                {
                    yield return Until(() => ShortNow && ShortNow.Ready && ShortNow.t > .5f, 8f, "short: the second time");
                    Check(CaveTest.Cutscenes.Seen(CaveTest.Cutscenes.Short), "short: it counts as seen after the first time");
                    InputSystem.QueueStateEvent(keys, new KeyboardState(Key.Space));
                    yield return Until(() => !ShortNow, 3f, "short: holding space skips it");
                    InputSystem.QueueStateEvent(keys, new KeyboardState());
                }
                if (failed) yield break;
                yield return Wait(.3f);
                Check(done == 1 && !game.cut, "short: it said once that it is done (" + done + ")");
                Check(game.player.cam == eyes && eyes.enabled && Camera.allCameras.Count(c => c.targetTexture == null) == 1, "short: the player has the own camera again");
                Check(!GameObject.Find("Film przy oddaniu") && !GameObject.Find("Jedna paczka"), "short: nothing of the film is left");
            }
        }
    }
}
