using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Core
{
    // The cutscene of a lost game (CaveTest.LossFilm).
    // -loss: one window, -netsmoke host -loss -shots <folder>. The film alone, from the lobby, without the three trips
    // before it: the whole of it with pictures, then once more and skipped.
    // -sleep -cutscene: the real thing at the end of the sleep test, in two windows. Each writes the age of the film at
    // every cut, so the logs of both show whether they saw it at the same time.
    public sealed partial class NetSmoke
    {
        private bool lossRun;

        private static CaveTest.LossFilm LossNow => CaveTest.LossFilm.Now;

        // Two pictures of every shot, near its beginning and near its end.
        private IEnumerator WatchLoss(string who)
        {
            yield return Until(() => LossNow && LossNow.Ready, 5f, "loss: the actors stand");
            if (failed) yield break;
            Check(Camera.allCameras.Count(c => c.targetTexture == null) == 1, "loss: one camera draws the film");
            for (var shot = CaveTest.LossShot.Walk; shot <= CaveTest.LossShot.Helmets && !failed; shot++)
            {
                float length = CaveTest.LossPlan.Length(shot);
                yield return Until(() => LossNow && LossNow.shot == shot, 12f, "loss: " + shot + " on the " + who + ", server time " + Line.Now.ToString("0.00", Plain));
                yield return Until(() => !LossNow || LossNow.shot != shot || LossNow.t > length * .3f, 6f, "loss: into " + shot);
                yield return Snap("loss_" + who + "_" + (int)shot + "a_" + shot);
                yield return Until(() => !LossNow || LossNow.shot != shot || LossNow.t > length * .62f, 6f, "loss: further into " + shot);
                yield return Snap("loss_" + who + "_" + (int)shot + "b_" + shot);
            }
            yield return Until(() => !LossNow, 8f, "loss: the film is over");
            Check(CaveTest.LossFilm.Heard == CaveTest.LossPlan.Voice.Length, "loss: every line was said (" + CaveTest.LossFilm.Heard + " of " + CaveTest.LossPlan.Voice.Length + ")");
            Check(CaveTest.LossFilm.Played == CaveTest.LossPlan.Sounds.Length, "loss: every sound was played (" + CaveTest.LossFilm.Played + " of " + CaveTest.LossPlan.Sounds.Length + ")");
            // The picture follows the clock of the host: a clock that stands for a frame is a film that stutters.
            Check(CaveTest.LossFilm.Still < CaveTest.LossFilm.Frames * .05f, "loss: the picture moved in every frame (" + CaveTest.LossFilm.Frames + " frames, " + (CaveTest.LossFilm.Frames / CaveTest.LossPlan.Seconds).ToString("0", Plain) + " a second, " + CaveTest.LossFilm.Still + " stood still)");
        }

        private IEnumerator LossRun()
        {
            Devices();
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Day != null && Line != null, 60f, "the host stands in the lobby");
            if (failed) yield break;
            yield return Wait(1.5f);
            var game = FindFirstObjectByType<CaveTest.Game>();
            var eyes = game.player.cam;
            int lamps = game.lobby.look.lamps.Count, lit = game.lobby.look.lamps.Count(a => a.on), done = 0;
            for (int round = 0; round < 2; round++)
            {
                game.cut = true;
                done = 0;
                CaveTest.Game.Loss(game, () => { done++; game.cut = false; });
                if (round == 0) yield return WatchLoss("alone");
                else
                {
                    yield return Until(() => LossNow && LossNow.shot == CaveTest.LossShot.Door, 20f, "loss: the second time, until somebody comes in");
                    Check(CaveTest.Cutscenes.Seen(CaveTest.Cutscenes.Loss), "loss: it counts as seen after the first time");
                    CaveTest.Cutscenes.Trial.Clear();
                    InputSystem.QueueStateEvent(keys, new KeyboardState(Key.Space));
                    yield return Wait(1.5f);
                    Check(LossNow, "loss: holding space does not skip it when it was not seen");
                    CaveTest.Cutscenes.Done(CaveTest.Cutscenes.Loss);
                    yield return Until(() => !LossNow, 3f, "loss: holding space skips it once it was seen");
                    InputSystem.QueueStateEvent(keys, new KeyboardState());
                }
                if (failed) yield break;
                yield return Wait(.3f);
                Check(done == 1 && !game.cut, "loss: it said once that it is done (" + done + ")");
                Check(game.player.cam == eyes && eyes.enabled && Camera.allCameras.Count(c => c.targetTexture == null) == 1, "loss: the player has the own camera again");
                Check(game.lobby.look.lamps.Count == lamps && game.lobby.look.lamps.Count(a => a.on) == lit, "loss: the lamps of the lobby are as before (" + game.lobby.look.lamps.Count + " of " + lamps + ")");
                Check(!GameObject.Find("Film przegranej"), "loss: nothing of the film is left");
                yield return Snap("loss_after_" + round);
            }
        }
    }
}
