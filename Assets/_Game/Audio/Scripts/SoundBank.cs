using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace MineYourBusiness.Audio
{
    // Hands out the clips. A sound listed in SoundFiles is a real recording and is loaded from Resources; the others are
    // computed by the recipes of SoundTones. The arithmetic and the loading run next to the game, and a frame makes at
    // most one clip, so nothing stutters. Until a sound is ready the game is simply quiet there.
    internal static class SoundBank
    {
        private sealed class Sound { public AudioClip[] Clips; public int Last = -1; }
        private struct Made { public string Name; public int Take; public float[] Data; }

        private static Dictionary<string, Sound> sounds;
        private static ConcurrentQueue<Made> waiting;
        private static Queue<(string name, int take)> files;
        private static ResourceRequest loading;
        private static (string name, int take) current;

        internal static int Missing { get; private set; }

        // The trailer leaves these out: recordings that may not be used in something that is sold.
        internal static readonly HashSet<string> Muted = new HashSet<string>();

        internal static void Begin()
        {
            if (sounds != null) return;
            sounds = new Dictionary<string, Sound>();
            waiting = new ConcurrentQueue<Made>();
            files = new Queue<(string, int)>();
            loading = null;
            Missing = 0;
            var computed = new List<SoundTones.Recipe>();
            foreach (var recipe in SoundTones.All)
            {
                bool recorded = SoundFiles.Takes.TryGetValue(recipe.Name, out int takes);
                if (!recorded) { takes = recipe.Takes.Length; computed.Add(recipe); }
                sounds[recipe.Name] = new Sound { Clips = new AudioClip[takes] };
                Missing += takes;
                for (int i = 0; recorded && i < takes; i++) files.Enqueue((recipe.Name, i));
            }
            // recordings that no recipe stands behind
            foreach (var recording in SoundFiles.Takes)
            {
                if (sounds.ContainsKey(recording.Key)) continue;
                sounds[recording.Key] = new Sound { Clips = new AudioClip[recording.Value] };
                Missing += recording.Value;
                for (int i = 0; i < recording.Value; i++) files.Enqueue((recording.Key, i));
            }
            Compute(computed);
        }

        private static void Compute(List<SoundTones.Recipe> recipes)
        {
            var queue = waiting;
            Task.Run(() =>
            {
                try
                {
                    foreach (var recipe in recipes)
                        for (int i = 0; i < recipe.Takes.Length; i++)
                            queue.Enqueue(new Made { Name = recipe.Name, Take = i, Data = recipe.Takes[i]() });
                }
                catch (Exception e) { Debug.LogException(e); }
            });
        }

        internal static void Tick()
        {
            if (waiting == null) return;
            TickFiles();
            if (!waiting.TryDequeue(out var made)) return;
            var clip = AudioClip.Create("Sound " + made.Name, made.Data.Length, 1, SoundTones.Rate, false);
            clip.SetData(made.Data, 0);
            clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
            sounds[made.Name].Clips[made.Take] = clip;
            Missing--;
        }

        // One recording at a time.
        private static void TickFiles()
        {
            if (loading == null)
            {
                if (files.Count == 0) return;
                current = files.Dequeue();
                loading = Resources.LoadAsync<AudioClip>(SoundFiles.Path(current.name, current.take));
                return;
            }
            if (!loading.isDone) return;
            var clip = loading.asset as AudioClip;
            loading = null;
            Missing--;
            if (clip)
            {
                sounds[current.name].Clips[current.take] = clip;
                SoundCheck.Write("loaded " + current.name, Vector3.zero, 0, true);
                return;
            }
            Debug.LogError("There is no recording " + SoundFiles.Path(current.name, current.take) + ". The computed or the old sound plays instead.");
            if (current.take > 0) return;
            foreach (var recipe in SoundTones.All)
                if (recipe.Name == current.name)
                {
                    sounds[recipe.Name] = new Sound { Clips = new AudioClip[recipe.Takes.Length] };
                    Missing += recipe.Takes.Length;
                    // what is left of this sound's recordings goes too
                    int left = files.Count;
                    for (int i = 0; i < left; i++)
                    {
                        var file = files.Dequeue();
                        if (file.name == recipe.Name) Missing--; else files.Enqueue(file);
                    }
                    Compute(new List<SoundTones.Recipe> { recipe });
                }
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
            if (Muted.Contains(name)) return null;
            int count = sound.Clips.Length, take = count == 1 ? 0 : UnityEngine.Random.Range(0, count);
            if (take == sound.Last && count > 1) take = (take + 1) % count;
            sound.Last = take;
            return sound.Clips[take];
        }

        // One certain take, counted from 1. Null while it is not ready.
        internal static AudioClip Take(string name, int number) =>
            sounds != null && sounds.TryGetValue(name, out var sound) && number > 0 && number <= sound.Clips.Length ? sound.Clips[number - 1] : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() { sounds = null; waiting = null; files = null; loading = null; Missing = 0; }
    }
}
