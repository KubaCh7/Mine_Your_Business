using UnityEngine;

namespace CaveTest
{
    /// Efekty i tlo dzwiekowe intro: prawdziwe nagrania z Resources/CaveTest/Intro (fx_*.wav), autorzy w Audio/CREDITS.md. Rusza je IntroFilm.
    /// Silnik windy i cisze lobby doklada gra (GameSounds), tak jak przy zwyklej jezdzie.
    public class IntroSounds
    {
        /// Jeden efekt: rusza w ujeciu shot po at sekundach
        struct Hit { public string clip; public Shot shot; public float at, loud; }
        /// Tlo w petli: od sekundy at ujecia from do sekundy end ujecia to. fade = sekundy narastania i cichniecia
        struct Bed { public string clip; public Shot from, to; public float at, end, loud, fade; }
        static Hit On(Shot shot, float at, string clip, float loud) { return new Hit { clip = clip, shot = shot, at = at, loud = loud }; }
        static Bed Under(string clip, Shot from, float at, Shot to, float end, float loud, float fade) { return new Bed { clip = clip, from = from, at = at, to = to, end = end, loud = loud, fade = fade }; }

        /// W kolejnosci filmu. Czasy pasuja do ruchu w IntroPlan i IntroPaper
        static readonly Hit[] hits =
        {
            On(Shot.Home, 3.5f, "window", .3f), On(Shot.Home, 4.75f, "sip", .42f), On(Shot.Home, 6.45f, "cup", .5f),
            On(Shot.Door, 0, "steps_come", .34f), On(Shot.Door, .55f, "flap_open", .42f), On(Shot.Door, 1.4f, "flap_shut", .55f), On(Shot.Door, 1.88f, "mail_lands", .5f), On(Shot.Door, 2.35f, "steps_go", .34f),
            On(Shot.Read, .1f, "letter_open", .55f),
            On(Shot.Letter, 0, "sheet", .4f), On(Shot.Letter, 9.1f, "rustle", .16f),
            On(Shot.Dark, .45f, "letter_down", .42f), On(Shot.Dark, 1.45f, "bulb", .75f), On(Shot.Dark, 1.9f, "power_off", .8f), On(Shot.Dark, 3.8f, "chair", .24f),
            On(Shot.Office, .1f, "hall", .8f),
            On(Shot.Boss, 0, "boss", .26f),
            On(Shot.Nod, 1.65f, "nod", .42f),
            On(Shot.Contract, 0, "contract", .45f), On(Shot.Contract, 3.4f, "sign", .55f), On(Shot.Contract, 5.7f, "stamp", .95f),
            On(Shot.Order, .65f, "point", .5f),
            On(Shot.Leave, .1f, "lift_go", .75f), On(Shot.Leave, 2.5f, "ring", .28f),
            On(Shot.Ride, .6f, "ring", .3f), On(Shot.Ride, 2.9f, "groan", .14f), On(Shot.Ride, 3.9f, "ring", .24f),
            On(Shot.Eyes, .8f, "ring", .24f),
        };
        static readonly Bed[] beds =
        {
            Under("city", Shot.Home, 0, Shot.Home, 3.9f, .44f, 1.2f),
            Under("room", Shot.Home, 3.4f, Shot.Dark, 1.9f, .27f, .8f),
            Under("clock", Shot.Home, 4.2f, Shot.Dark, 4.2f, .85f, .8f),
            Under("dark", Shot.Dark, 1.9f, Shot.Dark, 4.2f, .22f, .5f),
            Under("office", Shot.Office, .1f, Shot.Leave, 0, .16f, .6f),
            Under("shaft", Shot.Leave, .2f, Shot.Eyes, 99, .32f, .8f),
        };
        /// Pod glosem lektora tlo cichnie do tej czesci
        const float Duck = .45f;
        /// Efekt spozniony o wiecej sekund przepada (gracz przewinal kartke)
        const float Late = .3f;

        /// Ile efektow zagralo w ostatnim filmie i ile ich jest. Dla testu
        public static int Played { get; private set; } public static int All { get { return hits.Length; } }

        readonly AudioSource ear; readonly AudioClip[] clips = new AudioClip[hits.Length]; readonly AudioSource[] loops = new AudioSource[beds.Length]; readonly float[] now = new float[beds.Length]; int next; float under = 1;

        public IntroSounds(GameObject o)
        {
            Played = 0; ear = Source(o); for (int i = 0; i < hits.Length; i++) clips[i] = Load(hits[i].clip); for (int i = 0; i < beds.Length; i++) { loops[i] = Source(o); loops[i].clip = Load(beds[i].clip); loops[i].loop = true; loops[i].volume = 0; }
        }
        static AudioSource Source(GameObject o) { var a = o.AddComponent<AudioSource>(); a.spatialBlend = 0; a.playOnAwake = false; return a; }
        static AudioClip Load(string n) { var c = Resources.Load<AudioClip>("CaveTest/Intro/fx_" + n); if (!c) Debug.LogError("CaveTest: brak efektu intro fx_" + n + " (git lfs pull?)"); return c; }
        static bool Past(Shot s, float t, Shot from, float at) { return s > from || s == from && t >= at; }

        /// Co klatke filmu. talk = mowi lektor, ride = winda jeszcze jedzie, open = 1 albo mniej, gdy pominiety film gasnie
        public void Tick(Shot s, float t, float dt, bool talk, bool ride, float open)
        {
            ear.volume = open; while (next < hits.Length && Past(s, t, hits[next].shot, hits[next].at)) { var h = hits[next]; if (h.shot == s && t - h.at < Late && clips[next]) { ear.PlayOneShot(clips[next], h.loud * Options.Effects); Played++; } next++; }
            under = Mathf.MoveTowards(under, talk ? Duck : 1, dt * 2.5f);
            for (int i = 0; i < beds.Length; i++)
            {
                var b = beds[i]; bool on = Past(s, t, b.from, b.at) && !Past(s, t, b.to, b.end) && (b.to != Shot.Eyes || ride); now[i] = Mathf.MoveTowards(now[i], on ? 1 : 0, dt / b.fade); var a = loops[i]; a.volume = now[i] * b.loud * under * open * Options.Effects; if (now[i] > 0 && !a.isPlaying && a.clip) a.Play(); else if (now[i] <= 0 && a.isPlaying) a.Stop();
            }
        }
        /// Urywa efekty przewinietej kartki
        public void Hush() { ear.Stop(); }
    }
}
