using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace MineYourBusiness.Audio
{
    // Turns the recipes of SoundTones into clips. The arithmetic runs next to the game, and a frame makes at most one
    // clip, so nothing stutters. Until a sound is ready the game is simply quiet there.
    internal static class SoundBank
    {
        private sealed class Sound { public AudioClip[] Clips; public int Last = -1; }
        private struct Made { public string Name; public int Take; public float[] Data; public bool Loop; }

        private static Dictionary<string, Sound> sounds;
        private static ConcurrentQueue<Made> waiting;

        internal static int Missing { get; private set; }

        internal static void Begin()
        {
            if (sounds != null) return;
            sounds = new Dictionary<string, Sound>();
            var queue = waiting = new ConcurrentQueue<Made>();
            Missing = 0;
            foreach (var recipe in SoundTones.All)
            {
                sounds[recipe.Name] = new Sound { Clips = new AudioClip[recipe.Takes.Length] };
                Missing += recipe.Takes.Length;
            }
            Task.Run(() =>
            {
                try
                {
                    foreach (var recipe in SoundTones.All)
                        for (int i = 0; i < recipe.Takes.Length; i++)
                            queue.Enqueue(new Made { Name = recipe.Name, Take = i, Data = recipe.Takes[i](), Loop = recipe.Loop });
                }
                catch (Exception e) { Debug.LogException(e); }
            });
        }

        internal static void Tick()
        {
            if (waiting == null || !waiting.TryDequeue(out var made)) return;
            var clip = AudioClip.Create("Sound " + made.Name, made.Data.Length, 1, SoundTones.Rate, false);
            clip.SetData(made.Data, 0);
            clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
            sounds[made.Name].Clips[made.Take] = clip;
            Missing--;
        }

        // Another take than the last one. Null while the sound is not ready.
        internal static AudioClip Get(string name)
        {
            if (sounds == null) return null;
            if (!sounds.TryGetValue(name, out var sound))
            {
                Debug.LogError("There is no sound called " + name);
                return null;
            }
            int count = sound.Clips.Length, take = count == 1 ? 0 : UnityEngine.Random.Range(0, count);
            if (take == sound.Last && count > 1) take = (take + 1) % count;
            sound.Last = take;
            return sound.Clips[take];
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() { sounds = null; waiting = null; Missing = 0; }
    }
}
