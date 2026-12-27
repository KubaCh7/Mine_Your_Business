using UnityEngine;

namespace MineYourBusiness.Player
{
    // Keep a separate history for each cue, even when impacts overlap.
    internal struct SoundVariation
    {
        private float last;

        public void Play(AudioSource source, AudioClip clip, float pitch, float gain, float spread = .065f)
        {
            float offset = Random.Range(-spread, spread);
            if (Mathf.Abs(offset - last) < spread * .4f)
                offset = last > 0 ? Random.Range(-spread, -spread * .4f) : Random.Range(spread * .4f, spread);
            last = offset;
            source.clip = clip;
            source.pitch = pitch * (1f + offset);
            source.volume = gain * Random.Range(.89f, 1f);
            AcousticWall.Play(source);
        }
    }
}
