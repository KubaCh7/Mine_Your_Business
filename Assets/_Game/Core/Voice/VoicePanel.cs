using UnityEngine;

namespace MineYourBusiness.Core
{
    // The small microphone in the bottom right corner: open with the loudness, muted, or no voice at all.
    // It shows from the second player on and stays away together with the other panels of the game.
    internal sealed class VoicePanel
    {
        private sealed class MicBox : TermPage
        {
            internal string Line = "";
            internal float Level = -1f;
            internal TermTone Mood;
            internal bool Crossed;

            internal MicBox() : base("Voice panel", TermTheme.Ice, 8, 8) { }

            public override Vector2 Slab => new(176, 36);
            protected override void Draw() { }

            public override void Carve()
            {
                Sketch.Picture(Crossed ? "mic_off" : "mic", new Rect(140, 0, 36, 36));
                if (Level >= 0f) Sketch.Meter(Level > .8f ? "line_red" : "line", 20, 18, 112, 11, Level);
                else Sketch.Text(new Rect(0, 0, 132, 36), Line, Sketch.Fit(Line, 11, 132), ShiftPage.Tint(Mood), TextAnchor.MiddleRight);
            }
        }

        private readonly VoiceChat chat;
        private MicBox box;
        private TermScreen screen;

        internal VoicePanel(VoiceChat chat) => this.chat = chat;

        internal void Free() => screen?.Free();

        internal void Tick()
        {
            if (screen == null)
            {
                if (chat.State == VoiceChat.Status.Idle) return;
                box = new MicBox();
                screen = new TermScreen(box, TextAnchor.LowerRight);
            }
            var body = GameServices.LocalBody;
            screen.Open = chat.State != VoiceChat.Status.Idle && body is { InputLocked: false } && !Hud.Hidden &&
                Cursor.lockState == CursorLockMode.Locked;
            string key = CaveTest.Binds.Name(UnityEngine.InputSystem.Key.V);
            box.Level = -1f;
            box.Crossed = true;
            box.Mood = TermTone.Warn;
            switch (chat.State)
            {
                case VoiceChat.Status.Connecting:
                    box.Line = "VOICE...";
                    box.Crossed = false;
                    break;
                case VoiceChat.Status.Failed:
                    box.Line = "NO VOICE";
                    box.Mood = TermTone.Bad;
                    break;
                default:
                    if (chat.Talking)
                    {
                        box.Level = chat.Level;
                        box.Crossed = false;
                        box.Mood = TermTone.Normal;
                    }
                    else if (VoiceOptions.Mode == TalkMode.Push)
                    {
                        box.Line = "HOLD " + key;
                        box.Crossed = false;
                        box.Mood = TermTone.Normal;
                    }
                    else box.Line = "MUTED " + key;
                    break;
            }
            screen.Tick();
        }

        internal void Draw() => screen?.Draw();
    }
}
