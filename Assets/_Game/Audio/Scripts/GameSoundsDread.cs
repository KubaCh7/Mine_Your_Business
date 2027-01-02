using System;
using System.Collections.Generic;
using CaveTest;
using MineYourBusiness.Core;
using MineYourBusiness.Monsters;
using UnityEngine;
using Random = UnityEngine.Random;

namespace MineYourBusiness.Audio
{
    // The fear in the air: a dark bed under every cave and, now and then, something that screams, knocks or breathes in the
    // dark. All of it is picked on this machine only, so everybody hears something else, and none of it is really there.
    //
    // It must never hide what is there: as long as a monster can be heard the air goes quiet and nothing new begins, and it
    // makes room for a voice of the crew. The voice that copies a player counts as a voice, so the air does not give it away.
    //
    // Test option: -dread plays all of them one after the other, every 7 seconds.
    public sealed partial class GameSounds
    {
        private readonly struct Scare
        {
            public readonly string Sound;
            public readonly float Weight, Volume;
            public readonly bool Close;   // right behind the back instead of somewhere far

            public Scare(string sound, float weight, float volume, bool close = false)
            {
                Sound = sound;
                Weight = weight;
                Volume = volume;
                Close = close;
            }
        }

        private static readonly Scare[] Anywhere =
        {
            new Scare("far_scream", .6f, .55f), new Scare("far_moan", 1, .6f), new Scare("far_beast", .7f, .6f),
            new Scare("far_hum", .5f, .55f), new Scare("far_laugh", .3f, .5f), new Scare("boom", 1, .7f),
            new Scare("whisper", .8f, .36f, true), new Scare("breath_behind", .7f, .36f, true),
            new Scare("steps_behind", .9f, .5f, true), new Scare("skitter", .8f, .4f, true),
        };

        private static readonly Scare[] InRusty = With(
            new Scare("far_metal", 1.6f, .6f), new Scare("knock", 1.3f, .65f), new Scare("far_chain", 1, .5f),
            new Scare("far_dig", 1.2f, .6f), new Scare("far_creak", 1.2f, .55f), new Scare("far_fall", .8f, .6f));

        private static readonly Scare[] InFungal = With(
            new Scare("skitter", 1.4f, .42f, true), new Scare("far_creak", 1, .5f), new Scare("whisper", .8f, .36f, true),
            new Scare("far_fall", .6f, .55f), new Scare("knock", .5f, .55f));

        private static readonly Scare[] InFlooded = With(
            new Scare("deep_call", 1.8f, .6f), new Scare("far_splash", 1.8f, .6f), new Scare("far_metal", 1, .55f),
            new Scare("far_chain", .7f, .5f), new Scare("knock", .7f, .6f));

        // At home there is nobody in the dark, only an old place that works.
        private static readonly Scare[] InLobby =
        {
            new Scare("far_metal", 1, .32f), new Scare("far_creak", 1, .3f), new Scare("boom", 1, .36f),
            new Scare("far_chain", .7f, .26f), new Scare("knock", .6f, .32f), new Scare("far_hum", .25f, .26f),
        };

        private static Scare[] With(params Scare[] more)
        {
            var all = new Scare[Anywhere.Length + more.Length];
            Anywhere.CopyTo(all, 0);
            more.CopyTo(all, Anywhere.Length);
            return all;
        }

        private static readonly bool Parade = Array.IndexOf(Environment.GetCommandLineArgs(), "-dread") >= 0;

        private readonly Queue<string> latest = new Queue<string>();
        private float calm = 1, nextScare, listenAt, scareLoud;
        private bool dreading, creature, talk;
        private int parade;
        private AudioSource scare;
        private AudioClip scareClip;

        private void ForgetDread()
        {
            dreading = false;
            calm = 1;
            creature = talk = false;
            latest.Clear();
        }

        // 0 when the shift begins, 1 when the train is about to leave.
        private static float Late => GameServices.Day == null ? 0 : 1 - Mathf.Clamp01(GameServices.Day.SecondsLeft / 900);

        private void TickDread(bool wet, bool soft)
        {
            Prick();
            Quieten();
            // it swells and sinks by itself, slowly, and there is more of it towards the end of the shift
            float swell = Mathf.Lerp(.6f, 1, Mathf.PerlinNoise(Time.time * .05f, 3.7f));
            KeepAround("dread", wet ? "dread_flooded" : soft ? "dread_fungal" : "dread_rusty", Mathf.Lerp(.3f, .46f, Late) * swell * calm);
            if (!Due(20, 35)) return;
            if (creature || game.train.Aboard) { nextScare = Time.time + Random.Range(4f, 8f); return; }
            nextScare = Time.time + Mathf.Lerp(1, .6f, Late) * Random.Range(14f, 30f);
            Frighten(wet ? InFlooded : soft ? InFungal : InRusty);
        }

        private void TickLobbyDread()
        {
            creature = false;
            talk = Talking();
            Quieten();
            if (game.cut || menu && menu.Front && menu.Front.Live) { dreading = false; return; }
            if (!Due(25, 50)) return;
            nextScare = Time.time + Random.Range(35f, 75f);
            Frighten(InLobby);
        }

        private bool Due(float soonest, float latestStart)
        {
            if (!dreading)
            {
                dreading = true;
                nextScare = Time.time + (Parade ? 5 : Random.Range(soonest, latestStart));
            }
            return Time.time >= nextScare;
        }

        private void Frighten(Scare[] choice)
        {
            var pick = choice[0];
            if (Parade) { pick = choice[parade++ % choice.Length]; nextScare = Time.time + 7; }
            else
            {
                float sum = 0;
                foreach (var one in choice) if (Fits(one)) sum += one.Weight;
                float at = Random.value * sum;
                foreach (var one in choice)
                {
                    if (!Fits(one)) continue;
                    pick = one;
                    if ((at -= one.Weight) <= 0) break;
                }
            }
            latest.Enqueue(pick.Sound);
            if (latest.Count > 3) latest.Dequeue();

            var back = ear ? -ear.forward : Vector3.back;
            back.y = 0;
            back = back.sqrMagnitude > .01f ? back.normalized : Vector3.back;
            // what is close is behind the back, what is far can be anywhere but is rarely in front
            var way = Quaternion.Euler(0, pick.Close ? Random.Range(-35f, 35f) : Random.Range(-130f, 130f), 0) * back;
            var point = Ear + way * (pick.Close ? Random.Range(2.5f, 4.5f) : Random.Range(14f, 26f)) + Vector3.up * (pick.Close ? 0 : Random.Range(-2f, 5f));
            scare = Once(pick.Sound, point, pick.Volume * calm, pick.Close ? 20 : 70, 1, .05f, pick.Close ? 3 : 14, false, .3f);
            scareClip = scare ? scare.clip : null;
            scareLoud = scare ? scare.volume / Mathf.Max(.1f, calm) : 0;
        }

        // Not one of the last three, and nobody breathes down the neck of the dead.
        private bool Fits(Scare one) => !latest.Contains(one.Sound) && (!one.Close || game.Alive);

        private void Quieten()
        {
            float want = creature ? .35f : talk ? .6f : 1;
            calm = Mathf.MoveTowards(calm, want, Time.deltaTime * (want < calm ? 1.2f : .2f));
            // The voice may already belong to another sound.
            if (scare && (!scare.isPlaying || scare.clip != scareClip)) scare = null;
            if (scare) scare.volume = scareLoud * calm;
        }

        // Is there a monster to be heard, or somebody talking?
        private void Prick()
        {
            if (Time.time < listenAt) return;
            listenAt = Time.time + .5f;
            creature = false;
            talk = Talking();
            foreach (var source in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            {
                if (!source.isPlaying || source.volume < .04f || source.spatialBlend < .5f || source.transform.parent == transform) continue;
                float reach = Mathf.Min(source.maxDistance * .9f, 40);
                if ((source.transform.position - Ear).sqrMagnitude > reach * reach) continue;
                if (source.transform.root.name == "Monster sounds" || source.GetComponentInParent<ICaveColony>() != null) creature = true;
                else if (source.GetComponentInParent<Skinwalker>()) talk = true;
            }
        }

        private bool Talking()
        {
            var chat = VoiceChat.Instance;
            if (!chat) return false;
            var all = PlayerRegistry.All;
            for (int i = 0; i < all.Count; i++)
                if (all[i].Body && (all[i].Body.position - Ear).sqrMagnitude < 30 * 30 && chat.LoudnessOf(all[i].ClientId) > 0) return true;
            return false;
        }
    }
}
