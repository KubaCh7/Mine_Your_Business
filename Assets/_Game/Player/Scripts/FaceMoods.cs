using UnityEngine;

namespace MineYourBusiness.Player
{
    // What a miner can look like. The order is sent over the network.
    public enum FaceMood : byte
    {
        Calm, Scared, Terror, Pain, Weak, Drunk, Tired, Strain, Happy, Sad, Drinking, Dazed, Dead
    }

    // The expressions themselves, and the small movements that keep a face alive.
    internal static class FaceMoods
    {
        internal static FacePose Of(FaceMood mood) => mood switch
        {
            // Something hunts nearby.
            FaceMood.Scared => new FacePose { Open = 1f, Wide = .75f, Tiny = .6f, BrowLeft = .55f, BrowRight = .55f, Worried = 1f, Jaw = .16f, Smile = -.75f, Broad = .5f },
            // Falling, grabbed.
            FaceMood.Terror => new FacePose { Open = 1f, Wide = 1f, Tiny = 1f, BrowLeft = 1f, BrowRight = 1f, Worried = .8f, Jaw = 1f, Round = .35f },
            // Just got hurt.
            FaceMood.Pain => new FacePose { CloseLeft = 1f, CloseRight = 1f, Squint = 1f, Angry = 1f, BrowLeft = -.2f, BrowRight = -.2f, Jaw = .4f, Broad = 1f, Smile = -.9f },
            // Little health left or a wound that bleeds.
            FaceMood.Weak => new FacePose { CloseLeft = .45f, CloseRight = .62f, Worried = 1f, Jaw = .12f, Smile = -1f, LookY = -.25f },
            FaceMood.Drunk => new FacePose { CloseLeft = .62f, CloseRight = .3f, Cross = .75f, BrowLeft = .1f, BrowRight = .85f, Worried = .25f, Smile = .35f, Skew = 1f, Jaw = .22f },
            // Out of breath.
            FaceMood.Tired => new FacePose { CloseLeft = .5f, CloseRight = .5f, Worried = .75f, Jaw = .55f, Round = .45f, LookY = -.35f },
            // A blow with the pickaxe, a crystal, a cart.
            FaceMood.Strain => new FacePose { CloseLeft = .35f, CloseRight = .35f, Squint = .8f, Angry = 1f, BrowLeft = -.25f, BrowRight = -.25f, Broad = .7f, Smile = -.7f, Jaw = .12f },
            FaceMood.Happy => new FacePose { CloseLeft = 1f, CloseRight = 1f, Squint = 1f, BrowLeft = .8f, BrowRight = .8f, Smile = 1f, Broad = .35f, Jaw = .7f },
            FaceMood.Sad => new FacePose { CloseLeft = .3f, CloseRight = .3f, Worried = 1f, Smile = -1f, LookY = -.5f },
            FaceMood.Drinking => new FacePose { CloseLeft = .8f, CloseRight = .8f, BrowLeft = .7f, BrowRight = .7f, Round = .9f, Jaw = .2f },
            // Knocked over.
            FaceMood.Dazed => new FacePose { CloseLeft = .1f, CloseRight = .55f, Open = .4f, Cross = 1f, Tiny = .4f, BrowLeft = .7f, Worried = .7f, Jaw = .4f, Skew = .6f, Smile = -.3f },
            FaceMood.Dead => new FacePose { Open = .5f, CloseLeft = .12f, CloseRight = .4f, LookY = 1f, Worried = .3f, Jaw = .7f, Skew = .5f },
            _ => default
        };

        // How long the owner's machine keeps a face up after its reason has gone.
        internal static float Hold(FaceMood mood) => mood switch
        {
            FaceMood.Pain => .9f, FaceMood.Happy => 3.5f, FaceMood.Sad => 3.5f, FaceMood.Scared => 1.6f, FaceMood.Strain => .35f, _ => .25f
        };

        // Eyes that are shut or wide with fear do not blink.
        internal static bool Blinks(FaceMood mood) => mood is not (FaceMood.Terror or FaceMood.Pain or FaceMood.Happy or FaceMood.Dead or FaceMood.Drinking);

        // Trembling, panting, swaying.
        internal static void Move(FaceMood mood, float t, ref FacePose p)
        {
            switch (mood)
            {
                case FaceMood.Scared:
                    p.Jaw += .07f * Mathf.Sin(t * 41f);
                    p.LookX += Mathf.Clamp(Mathf.Sin(t * 2.3f) * 3f, -1f, 1f) * .55f;
                    break;
                case FaceMood.Terror:
                    p.Jaw += .06f * Mathf.Sin(t * 47f);
                    break;
                case FaceMood.Pain:
                case FaceMood.Strain:
                    p.Broad += .08f * Mathf.Sin(t * 37f);
                    break;
                case FaceMood.Tired:
                    p.Jaw += .25f * Mathf.Sin(t * 7.5f);
                    p.BrowLeft += .15f * Mathf.Sin(t * 7.5f);
                    p.BrowRight += .15f * Mathf.Sin(t * 7.5f);
                    break;
                case FaceMood.Drunk:
                    p.LookX += .35f * Mathf.Sin(t * .9f);
                    p.CloseLeft += .2f * Mathf.Sin(t * .7f);
                    p.CloseRight += .2f * Mathf.Sin(t * .55f + 1f);
                    break;
                case FaceMood.Happy:
                    p.Jaw += .15f * Mathf.Sin(t * 13f);
                    break;
            }
        }

        // Speech on top of an expression. open: 0-1, how wide the voice opens the mouth now.
        internal static void Speak(float open, float t, ref FacePose p)
        {
            if (open <= 0f) return;
            // The loudness comes a few times a second. The syllables in between are made up.
            float beat = .5f + .5f * Mathf.Sin(t * 21f) * Mathf.Sin(t * 8.3f + 1f);
            p.Jaw = Mathf.Clamp01(Mathf.Max(p.Jaw * .5f, open * (.3f + .7f * beat)));
            p.Round = Mathf.Lerp(p.Round, .5f + .5f * Mathf.Sin(t * 5.1f), .55f * open);
            p.BrowLeft += .22f * open * Mathf.Sin(t * 2.7f);
            p.BrowRight += .22f * open * Mathf.Sin(t * 2.7f);
        }
    }
}
