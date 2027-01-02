using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Core
{
    // The cutscenes after the first four paid quotas (CaveTest.PaidFilm).
    // -firstquota: one window, -netsmoke host -firstquota -shots <folder>. All four films alone from the lobby with
    // pictures, the first one once more and skipped, and then two real nights: the host is told that the first and that the
    // third quota is paid, the right film runs in NightPart.Paid and the same game goes on.
    public sealed partial class NetSmoke
    {
        private bool paidRun;

        private static CaveTest.PaidFilm PaidNow => CaveTest.PaidFilm.Now;

        private IEnumerator WatchPaid()
        {
            yield return Until(() => PaidNow && PaidNow.Ready, 5f, "paid: the actors stand");
            if (failed) yield break;
            Check(Camera.allCameras.Count(c => c.targetTexture == null) == 1, "paid: one camera draws the film");
            string film = CaveTest.PaidPlan.Film > 1 ? "paid" + CaveTest.PaidPlan.Film : "paid";
            foreach (var shot in CaveTest.PaidPlan.Shots)
            {
                if (failed) yield break;
                float length = CaveTest.PaidPlan.Length(shot);
                yield return Until(() => PaidNow && PaidNow.shot == shot, 12f, "paid: " + shot);
                // Early: the room of the boss goes dark while the camera is in the quarters, here it has to be lit again.
                yield return Until(() => !PaidNow || PaidNow.shot != shot || PaidNow.t > .55f, 9f, "paid: into " + shot);
                yield return Snap(film + "_" + (int)shot + "a_" + shot);
                yield return Until(() => !PaidNow || PaidNow.shot != shot || PaidNow.t > length * .62f, 9f, "paid: further into " + shot);
                yield return Snap(film + "_" + (int)shot + "b_" + shot);
            }
            yield return Until(() => !PaidNow, 8f, "paid: the film is over");
            int lines = CaveTest.PaidPlan.Voice.Length, sounds = CaveTest.PaidPlan.Sounds.Length;
            Check(CaveTest.PaidFilm.Heard == lines, "paid: every line was said (" + CaveTest.PaidFilm.Heard + " of " + lines + ")");
            Check(CaveTest.PaidFilm.Played == sounds, "paid: every sound was played (" + CaveTest.PaidFilm.Played + " of " + sounds + ")");
            // A picture that stands for a moment is a film that stutters. The screenshots above cost a frame each, so the limit holds for the real night.
            Step("paid: " + Smooth());
        }

        private static string Smooth() => CaveTest.PaidFilm.Frames + " frames, " + (CaveTest.PaidFilm.Frames / CaveTest.PaidPlan.Seconds).ToString("0", Plain) + " a second, the longest " + (CaveTest.PaidFilm.Longest * 1000f).ToString("0", Plain) + " ms";

        private IEnumerator PaidRun()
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
            for (int i = 1; i <= CaveTest.PaidPlan.Films; i++)
            {
                CaveTest.PaidPlan.Film = i;
                Check(Mathf.Abs(FindFirstObjectByType<DayManager>().PaidSeconds(i) - CaveTest.PaidPlan.Seconds) < .01f, "paid: the host waits as long as film " + i + " lasts");
            }
            // Round 0 to 3: the films one by one. Round 4: the first one again.
            for (int round = 0; round < 5; round++)
            {
                game.cut = true;
                done = 0;
                CaveTest.PaidFilm.Play(game, () => { done++; game.cut = false; }, round % 4 + 1);
                if (round < 4) yield return WatchPaid();
                else
                {
                    yield return Until(() => PaidNow && PaidNow.shot == CaveTest.PaidShot.Smell, 20f, "paid: the second time, until he smells the money");
                    Check(CaveTest.Cutscenes.Seen(CaveTest.Cutscenes.Paid), "paid: it counts as seen after the first time");
                    CaveTest.Cutscenes.Trial.Clear();
                    InputSystem.QueueStateEvent(keys, new KeyboardState(Key.Space));
                    yield return Wait(1.5f);
                    Check(PaidNow, "paid: holding space does not skip it when it was not seen");
                    CaveTest.Cutscenes.Done(CaveTest.Cutscenes.Paid);
                    yield return Until(() => !PaidNow, 3f, "paid: holding space skips it once it was seen");
                    InputSystem.QueueStateEvent(keys, new KeyboardState());
                }
                if (failed) yield break;
                yield return Wait(.3f);
                Check(done == 1 && !game.cut, "paid: it said once that it is done (" + done + ")");
                Check(game.player.cam == eyes && eyes.enabled && Camera.allCameras.Count(c => c.targetTexture == null) == 1, "paid: the player has the own camera again");
                Check(game.lobby.look.lamps.Count == lamps && game.lobby.look.lamps.Count(a => a.on) == lit, "paid: the lamps of the lobby are as before (" + game.lobby.look.lamps.Count(a => a.on) + " of " + lit + " lit)");
                Check(!GameObject.Find("Film po normie") && !GameObject.Find("Stos na biurku") && !GameObject.Find("Stos w wiezy") && !GameObject.Find("Sluchawka"), "paid: nothing of the film is left");
                yield return Snap("paid_after_" + round);
            }

            // ---------- the real nights ----------
            // Nothing but the event itself is made up.
            DayManager.SleepOnOrder = false;
            int runs = 0, films = 0, quota = 1;
            GameEvents.RunStarted += () => runs++;
            GameEvents.DayEnded += _ => GameEvents.RaiseQuotaFilmDue(quota);
            var film = CaveTest.Game.Loss;
            CaveTest.Game.Loss = (g, finished) => { films++; film(g, finished); };
            for (int night = 1; night <= 2; night++)
            {
            quota = night == 1 ? 1 : 3;
            yield return SleepTrip(night);
            if (failed) yield break;
            ((DayManager)Day).ServerSleepNow();
            yield return Until(() => GameServices.Night.Part == NightPart.Paid, 12f, "paid: the night after quota " + quota);
            if (failed) yield break;
            float began = Time.realtimeSinceStartup;
            yield return Until(() => PaidNow && PaidNow.Ready, 5f, "paid: the film runs");
            Check(CaveTest.PaidPlan.Film == quota && GameServices.Night.PaidFilm == quota, "paid: it is the film of quota " + quota);
            yield return Until(() => GameServices.Night.Part == NightPart.Rising, CaveTest.PaidPlan.Seconds + 4f, "paid: the night goes on after the film");
            Check(Mathf.Abs(Time.realtimeSinceStartup - began - CaveTest.PaidPlan.Seconds) < 1.5f, "paid: it lasted " + (Time.realtimeSinceStartup - began).ToString("0.0", Plain) + " s");
            Check(CaveTest.PaidFilm.Longest < .05f, "paid: no frame took longer than 50 ms, " + Smooth());
            yield return Until(() => GameServices.Night.Part == NightPart.None, 8f, "paid: morning");
            Check(films == night && runs == 0 && Day.Phase == DayPhase.Lobby && Day.DayNumber == night + 1, "paid: the same game goes on, films " + films + ", new games " + runs + ":" + DayText);
            Check(!PaidNow && game.player.cam == eyes && eyes.enabled, "paid: the player has the own camera again");
            if (failed) yield break;
            }
            CaveTest.Game.Loss = film;
        }
    }
}
