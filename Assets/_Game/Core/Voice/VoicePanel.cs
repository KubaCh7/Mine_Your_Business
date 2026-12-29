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

            internal MicBox() : base("Voice panel", TermTheme.Ice, 92, 17) { }

            protected override void Draw()
            {
                C.Clear(T.Back);
                C.Frame(0, 0, W, H, T.Mid);
                var ink = Tone(Mood, T.Ink);
                // The microphone: a head, a cradle and a foot.
                C.Box(7, 3, 4, 6, ink);
                C.Box(5, 7, 1, 3, ink);
                C.Box(12, 7, 1, 3, ink);
                C.Box(6, 10, 6, 1, ink);
                C.Box(8, 11, 2, 2, ink);
                C.Box(6, 13, 6, 1, ink);
                if (Crossed) C.Line(4, 13, 13, 3, T.Bad);
                if (Level >= 0f) BarAt(18, 5, W - 24, 7, Level, Level > .8f ? TermTone.Bad : Level > .45f ? TermTone.Warn : TermTone.Normal);
                else C.Text(18, 5, Line, ink);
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
