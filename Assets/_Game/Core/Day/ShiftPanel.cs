using UnityEngine;

namespace MineYourBusiness.Core
{
    // Shows the state of the day to the local player: the shift box in the top right corner (ShiftPage) and, for a
    // few seconds, the host's notices across the top (NoticePage). Both are panels of the terminal kit.
    // They stay away while the world has locked the input (its screens, loading) and while the mouse is free,
    // because the crew terminal's own panel then uses the same corner.
    // Sits on the DayManager prefab, so every machine has one as soon as the day manager has spawned.
    [RequireComponent(typeof(DayManager))]
    public sealed class ShiftPanel : MonoBehaviour
    {
        private const float NoticeSeconds = 6f;

        private DayManager day;
        private ShiftPage page;
        private NoticePage notice;
        private TermScreen box, strip;

        // For tests: the two panels and what the box says.
        public TermScreen Box => box;
        public TermScreen Strip => strip;
        public ShiftPage Page => page;

        private void Awake() => day = GetComponent<DayManager>();

        private void OnDestroy()
        {
            box?.Free();
            strip?.Free();
        }

        private void LateUpdate()
        {
            var body = GameServices.LocalBody;
            bool playing = day.IsSpawned && body != null;
            if (box == null)
            {
                if (!playing) return;
                page = new ShiftPage();
                box = new TermScreen(page, TextAnchor.UpperRight);
                notice = new NoticePage();
                strip = new TermScreen(notice, TextAnchor.UpperCenter);
            }
            // Below the frame counter, which is at the top in stone and on the right in the thin look.
            box.Move(TextAnchor.UpperRight, Hud.Thin ? 12 : 6, Hud.Thin ? 26 : 6);
            strip.Move(TextAnchor.UpperCenter, 0, 28);
            bool show = playing && !body.InputLocked && Cursor.lockState == CursorLockMode.Locked;
            if (playing) Fill();
            box.Open = show;
            box.Tick();

            bool fresh = playing && day.Notice.Length > 0 && Time.unscaledTime - day.NoticeAt < NoticeSeconds;
            if (fresh)
            {
                notice.Text = day.Notice;
                notice.Mood = day.NoticeBad ? TermTone.Bad : TermTone.Warn;
            }
            strip.Open = show && fresh;
            strip.Tick();
        }

        private void OnGUI()
        {
            box?.Draw();
            strip?.Draw();
        }

        private void Fill()
        {
            var stage = day.Stage;
            float left = day.SecondsLeft;
            page.Days = "DAY " + day.DayInQuota + "/" + day.DaysPerQuota;
            page.Level = -1f;
            page.Mood = TermTone.Normal;
            page.Line = "";
            if (day.Phase == DayPhase.GameOver)
            {
                page.Clock = "GAME OVER";
                page.Mood = TermTone.Bad;
                page.Line = "";
                return;
            }
            if (stage == TrainStage.Waiting && day.ToCave)
            {
                // The lever was pulled: the train leaves sooner than the shift ends.
                bool pulled = day.LeverLeft >= 0f;
                if (pulled) left = Mathf.Min(left, day.LeverLeft);
                int seconds = Mathf.CeilToInt(left);
                page.Clock = "SHIFT " + (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
                page.Level = day.ShiftSeconds > 0f ? Mathf.Clamp01(left / day.ShiftSeconds) : 0f;
                page.Mood = pulled ? TermTone.Bad : day.Hurry(left);
                return;
            }
            page.Clock = day.Phase == DayPhase.Settlement ? "SETTLEMENT" : day.Phase == DayPhase.Expedition ? "SHIFT OVER" : "LOBBY";
            switch (stage)
            {
                case TrainStage.Away:
                    page.Line = "NO TRAIN";
                    break;
                case TrainStage.Coming:
                    page.Line = "TRAIN IN " + Mathf.CeilToInt(Mathf.Max(0f, day.WaitSeconds - (float)(day.Now - day.StageStart))) + " S";
                    break;
                case TrainStage.Boarding:
                    page.Line = "DOORS CLOSE IN " + Mathf.CeilToInt(left) + " S";
                    page.Mood = TermTone.Warn;
                    break;
                case TrainStage.Waiting:
                    INight night = day;
                    bool due = GameServices.Quota is { Open: true };
                    page.Line = night.Countdown >= 0f ? "NIGHT IN " + Mathf.CeilToInt(night.Countdown) + " S" :
                        due ? "PAY THE BOSS FIRST" :
                        night.InBed > 0 ? "IN BED " + night.InBed + "/" + PlayerRegistry.All.Count :
                        night.Tired ? "SLEEP IN QUARTERS" : "TRAIN WAITS";
                    if (due || night.Tired) page.Mood = TermTone.Warn;
                    break;
                default:
                    page.Line = "ON THE RAILS";
                    break;
            }
        }
    }
}
