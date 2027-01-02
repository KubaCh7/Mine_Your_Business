using System;
using System.Collections.Generic;

namespace MineYourBusiness.Audio
{
    // Every sound of this folder, worked out in code like the piano and the cave events, so there are no files and no
    // licences. Plain arithmetic without Unity: it runs on a background thread, and the sounds can be written to files
    // and listened to without the game. The same name always gives the same samples.
    public static class SoundTones
    {
        public const int Rate = 32000;

        public readonly struct Recipe
        {
            public readonly string Name;
            public readonly bool Loop;
            public readonly Func<float[]>[] Takes;   // several takes of one sound, so that it does not repeat itself
            public Recipe(string name, bool loop, params Func<float[]>[] takes) { Name = name; Loop = loop; Takes = takes; }
        }

        // In the order they are made: what the menu and the lobby need comes first.
        public static readonly Recipe[] All =
        {
            Loop("menu_music", Music), Loop("train_inside", TrainInside),
            Loop("lobby", LobbyAir), Loop("lift_motor", LiftMotor), One("lift_start", LiftStart), One("lift_stop", LiftStop),
            One("screen_on", () => Beeps(620, 930)), One("screen_off", () => Beeps(700, 470)), One("lamp", Lamp), Loop("fire", Fire),
            One("pickup", () => Grab(1), () => Grab(2), () => Grab(3)),
            One("scan", Scan), One("cash", () => Cash(1), () => Cash(2)), One("sale", Sale), One("clerk", () => Mumble(1), () => Mumble(2), () => Mumble(3)),
            One("horn", TrainHorn), One("horn_freight", FreightHorn), Loop("train_roll", TrainRoll), Loop("train_idle", TrainIdle), Loop("freight", Freight),
            One("rail_joint", () => Joint(1), () => Joint(2)), One("train_brake", Brake), One("door_open", DoorOpen), One("door_close", DoorClose), One("door_beep", () => Beeps(1040, 1040)),
            Loop("cave_rusty", RustyAir), Loop("cave_fungal", FungalAir), Loop("cave_flooded", FloodedAir), Loop("stream", Stream), Loop("underwater", Underwater),
            One("drip", () => Drip(1), () => Drip(2), () => Drip(3), () => Drip(4)), One("pebbles", () => Pebbles(1), () => Pebbles(2)), One("beams", () => Beams(1), () => Beams(2)), One("spores", () => Spores(1), () => Spores(2)), One("bubbles", () => Bubbles(1), () => Bubbles(2)),
            One("far_groan", () => FarGroan(1), () => FarGroan(2), () => FarGroan(3)), One("far_boom", () => FarBoom(1), () => FarBoom(2)), One("far_knock", () => FarKnock(1), () => FarKnock(2), () => FarKnock(3)), One("far_wind", () => FarWind(1), () => FarWind(2)),
            One("far_iron", () => FarIron(1), () => FarIron(2)), One("far_choir", () => FarChoir(1), () => FarChoir(2)), One("far_deep", () => FarDeep(1), () => FarDeep(2)),
            One("hit_ore", () => HitOre(1), () => HitOre(2), () => HitOre(3)), One("hit_wall", () => HitWall(1), () => HitWall(2), () => HitWall(3)), One("hit_blocked", () => HitBlocked(1), () => HitBlocked(2)), One("ore_loose", OreLoose), One("swing", () => Swing(1), () => Swing(2), () => Swing(3)),
            One("hurt", () => Hurt(1), () => Hurt(2), () => Hurt(3)), One("death", Death), One("heartbeat", Heartbeat), One("gulp", Gulp), One("bandage", Bandage), One("gasp", Gasp),
            One("splash", Splash), One("wade", () => Wade(1), () => Wade(2), () => Wade(3)), One("bounce", Bounce), One("rope", () => Rope(1), () => Rope(2)),
            Loop("cart_roll", CartRoll), Loop("railcart_roll", RailCart), One("cart_bang", CartBang),
            One("ore_paid", OrePaid), One("pipe", Pipe), One("quota_paid", QuotaPaid), One("game_over", GameOver)
        };

        private static Recipe One(string name, params Func<float[]>[] takes) => new Recipe(name, false, takes);
        private static Recipe Loop(string name, Func<float[]> take) => new Recipe(name, true, take);

        // ---------- tools ----------

        private sealed class Noise
        {
            private uint s;
            public Noise(uint seed) => s = seed * 2654435761u + 1;
            public float White() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s / 2147483648f - 1; }
            public float Unit() => White() * .5f + .5f;
            public float Between(float a, float b) => a + (b - a) * Unit();
        }

        // A state variable filter: low, band and high come out together, and the pitch may move with every sample.
        private struct Filter
        {
            private float a, b;
            public float Low, Band, High;
            public void Step(float x, float hz, float q)
            {
                float g = (float)Math.Tan(Math.PI * Math.Min(hz, Rate * .45f) / Rate), k = 1 / q, h = 1 / (1 + g * (g + k));
                High = (x - (g + k) * a - b) * h;
                Band = g * High + a; a = g * High + Band;
                Low = g * Band + b; b = g * Band + Low;
            }
        }

        private static float[] New(float seconds) => new float[(int)(seconds * Rate)];
        private static float Sin(double turns) => (float)Math.Sin(turns * 2 * Math.PI);
        private static float Exp(float x) => (float)Math.Exp(x);
        private static float Smooth(float a, float b, float x) { x = Math.Max(0, Math.Min(1, (x - a) / (b - a))); return x * x * (3 - 2 * x); }

        // A struck body: tones that die away one by one, each given as pitch, loudness, seconds.
        private static void Ring(float[] d, float at, float gain, params float[] tones)
        {
            int s = (int)(at * Rate);
            for (int k = 0; k + 2 < tones.Length; k += 3)
            {
                double w = 2 * Math.PI * tones[k] / Rate, c = 2 * Math.Cos(w), a = 0, b = Math.Sin(w);
                float e = gain * tones[k + 1], fall = Exp(-1f / (tones[k + 2] * Rate));
                for (int i = s, n = 0; i < d.Length && Math.Abs(e) > 1e-5f; i++, n++) { d[i] += (float)a * e * Math.Min(1, n / 24f); double x = c * b - a; a = b; b = x; e *= fall; }
            }
        }

        // A burst of filtered noise. band false: everything below hz.
        private static void Puff(float[] d, float at, float gain, float hz, float q, bool band, float rise, float fall, uint seed, float to = 0)
        {
            var r = new Noise(seed); var f = new Filter(); int s = (int)(at * Rate); if (to <= 0) to = hz;
            for (int i = 0; s + i < d.Length; i++)
            {
                float t = i / (float)Rate, e = t < rise ? t / rise : Exp(-(t - rise) / fall); if (t > rise && e < .0008f) break;
                float k = Math.Min(1, t / (rise + fall * 2)); f.Step(r.White(), hz + (to - hz) * k, q);
                if (s + i >= 0) d[s + i] += (band ? f.Band : f.Low) * e * gain;
            }
        }

        // A tone whose pitch slides.
        private static void Slide(float[] d, float at, float gain, float from, float to, float seconds, float rise, float fall)
        {
            int s = (int)(at * Rate), n = (int)(seconds * Rate); double ph = 0;
            for (int i = 0; i < n && s + i < d.Length; i++) { float t = i / (float)n; ph += (from + (to - from) * t) / Rate; d[s + i] += Sin(ph) * gain * Math.Min(1, t / rise) * Math.Min(1, (1 - t) / fall); }
        }

        // A heavy blow: a dull knock and a low thump that drops.
        private static void Thud(float[] d, float at, float gain, float hz, float fall, uint seed)
        {
            Puff(d, at, gain * .8f, hz * 9, .7f, false, .001f, fall * .35f, seed); int s = (int)(at * Rate); double ph = 0;
            for (int i = 0; s + i < d.Length; i++) { float t = i / (float)Rate, e = Exp(-t / fall); if (e < .001f) break; ph += hz * (1 + 1.6f * Exp(-t * 45)) / Rate; d[s + i] += Sin(ph) * e * gain * Math.Min(1, i / 40f); }
        }

        private static float[] Level(float[] d, float peak = .85f)
        {
            float mean = 0; foreach (float x in d) mean += x; mean /= d.Length; float top = 1e-5f;
            for (int i = 0; i < d.Length; i++) { d[i] -= mean; top = Math.Max(top, Math.Abs(d[i])); }
            for (int i = 0; i < d.Length; i++) d[i] *= peak / top; return d;
        }
        private static float[] End(float[] d, float fadeIn = .001f, float fadeOut = .03f)
        {
            Level(d); int a = Math.Max(1, (int)(fadeIn * Rate)), b = Math.Max(1, (int)(fadeOut * Rate));
            for (int i = 0; i < d.Length; i++) d[i] *= Math.Min(1, Math.Min(i / (float)a, (d.Length - 1 - i) / (float)b)); return d;
        }
        // The end runs into the beginning.
        private static float[] Close(float[] d, float blend, float peak = .7f)
        {
            // what no speaker plays only takes the room from the rest
            var f = new Filter(); for (int i = 0; i < d.Length; i++) { f.Step(d[i], 52, .7f); d[i] = f.High; }
            int k = (int)(blend * Rate), n = d.Length - k; var o = new float[n]; Array.Copy(d, o, n);
            for (int i = 0; i < k; i++) { float t = i / (float)k; o[i] = d[i] * (float)Math.Sqrt(t) + d[n + i] * (float)Math.Sqrt(1 - t); }
            return Level(o, peak);
        }
        // What comes back from the walls of a tunnel: a few soft, dull repeats.
        private static void Echo(float[] d, float gap, float back, float hz)
        {
            int g = (int)(gap * Rate); var f = new Filter(); for (int i = g; i < d.Length; i++) { f.Step(d[i - g], hz, .7f); d[i] += f.Low * back; }
        }

        // ---------- mining ----------

        private static float[] HitOre(uint n)
        {
            var d = New(.75f); float p = 1 + .06f * (n - 2f);
            Puff(d, 0, 1.1f, 3400 * p, .8f, true, .0004f, .012f, n); Thud(d, 0, .75f, 135 * p, .06f, n + 10);
            Ring(d, 0, .34f, 1730 * p, 1, .11f, 2590 * p, .8f, .16f, 3870 * p, .6f, .10f, 5230 * p, .35f, .06f);
            var r = new Noise(n + 20); for (int i = 0; i < 7; i++) Puff(d, .05f + .35f * r.Unit(), .10f + .09f * r.Unit(), r.Between(2200, 4800), 3, true, .0005f, .008f, n * 40 + (uint)i);
            return End(d);
        }
        private static float[] HitWall(uint n)
        {
            var d = New(.8f); float p = 1 + .08f * (n - 2f);
            Puff(d, 0, 1.2f, 1500 * p, .7f, true, .0005f, .022f, n + 3); Thud(d, 0, 1, 92 * p, .085f, n + 13); Ring(d, 0, .11f, 2150 * p, 1, .05f, 3300 * p, .7f, .04f);
            var r = new Noise(n + 23); for (int i = 0; i < 12; i++) Puff(d, .06f + .5f * r.Unit() * r.Unit(), .08f + .13f * r.Unit(), r.Between(700, 2300), 2, true, .001f, .014f, n * 60 + (uint)i);
            return End(d, .0005f, .1f);
        }
        private static float[] HitBlocked(uint n)
        {
            var d = New(.6f); float p = n == 1 ? 1 : 1.07f; Puff(d, 0, .8f, 2600, .8f, true, .0004f, .01f, n + 5); Thud(d, 0, .5f, 170 * p, .035f, n + 15);
            Ring(d, 0, .5f, 940 * p, 1, .09f, 1510 * p, .8f, .13f, 2470 * p, .6f, .15f, 4030 * p, .3f, .08f); return End(d);
        }
        private static float[] OreLoose()
        {
            var d = New(1.3f); Thud(d, 0, 1, 70, .13f, 31); Puff(d, 0, 1.3f, 1100, .7f, true, .0005f, .05f, 32); var r = new Noise(33);
            for (int i = 0; i < 26; i++) Puff(d, .04f + .8f * r.Unit() * r.Unit(), .15f + .3f * r.Unit(), r.Between(500, 2600), 2, true, .001f, .02f, 340 + (uint)i);
            Ring(d, .1f, .10f, 1960, 1, .35f, 2940, .8f, .30f, 4410, .5f, .22f); return End(d, .0005f, .2f);
        }
        private static float[] Swing(uint n)
        {
            var d = New(.34f); var r = new Noise(n + 41); var f = new Filter(); float top = 900 + 130 * n;
            for (int i = 0; i < d.Length; i++) { float t = i / (float)d.Length, e = Smooth(0, .55f, t) * (1 - Smooth(.6f, 1, t)); f.Step(r.White(), 260 + top * e, 1.3f); d[i] = f.Band * e * e; }
            return End(d, .01f, .04f);
        }
        private static float[] Grab(uint n)
        {
            var d = New(.28f); float p = .9f + .1f * n; Puff(d, 0, .5f, 700 * p, .8f, true, .02f, .035f, n + 50); Thud(d, .045f, .7f, 150 * p, .03f, n + 55); Puff(d, .05f, .3f, 2400 * p, 1.5f, true, .001f, .012f, n + 58); return End(d);
        }

        // ---------- the train ----------

        // Two reeds a third apart, breathing in together, with the tunnel behind them.
        private static float[] Reeds(float seconds, float bend, params float[] hz)
        {
            var d = New(seconds + 1.4f); var phase = new double[hz.Length]; var f = new Filter(); var r = new Noise(61);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, e = Smooth(0, .11f, t) * (1 - Smooth(seconds - .22f, seconds, t)), x = 0; if (t > seconds) break;
                for (int k = 0; k < hz.Length; k++) { phase[k] += hz[k] * (1 - bend * (1 - Smooth(0, .16f, t)) - bend * Smooth(seconds - .25f, seconds, t)) * (1 + .002f * Sin(t * 5.3 + k)) / Rate; double q = phase[k]; x += Sin(q) + .62f * Sin(2 * q) + .5f * Sin(3 * q) + .3f * Sin(4 * q) + .22f * Sin(5 * q) + .12f * Sin(7 * q); }
                f.Step(x + r.White() * .25f, 2300, .7f); d[i] = f.Low * e;
            }
            Echo(d, .19f, .34f, 1300); return End(d, .004f, .4f);
        }
        private static float[] TrainHorn() => Reeds(1.25f, .05f, 233, 294, 349);
        private static float[] FreightHorn() => Reeds(2.6f, .07f, 139, 175, 208, 277);

        private static float[] TrainRoll()
        {
            var d = New(4.4f); var r = new Noise(71); var q = new Noise(72); Filter low = new Filter(), mid = new Filter();
            for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; low.Step(r.White(), 130, .8f); mid.Step(q.White(), 620 + 60 * Sin(t * .5), 1.1f); d[i] = low.Low * 2.6f + mid.Band * .30f * (.75f + .25f * Sin(t * 2.5)) + .10f * Sin(t * 58) + .06f * Sin(t * 87); }
            return Close(d, .4f);
        }
        private static float[] TrainInside()
        {
            var d = New(6.5f); var r = new Noise(75); var q = new Noise(76); Filter low = new Filter(), air = new Filter();
            for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; low.Step(r.White(), 95, .8f); air.Step(q.White(), 420, .6f); d[i] = low.Low * 3 * (.85f + .15f * Sin(t / 3)) + air.Band * .10f + .10f * Sin(t * 49) * (.7f + .3f * Sin(t * .5)); }
            return Close(d, .5f);
        }
        private static float[] TrainIdle()
        {
            var d = New(2.4f); var r = new Noise(78); var f = new Filter();
            for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; f.Step(r.White(), 900, .7f); d[i] = Sin(50 * t) * .5f + Sin(100 * t) * .35f + Sin(150 * t) * .16f + Sin(300 * t) * .05f + f.Low * .10f * (.8f + .2f * Sin(t * 1.5)); } return Close(d, .4f, .6f);
        }
        private static float[] Freight()
        {
            var d = New(2.7f); var r = new Noise(81); var q = new Noise(82); Filter low = new Filter(), mid = new Filter();
            for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; low.Step(r.White(), 170, .8f); mid.Step(q.White(), 900, .7f); d[i] = low.Low * 2.6f + mid.Band * .55f + .18f * Sin(t * 41); }
            for (int i = 0; i < 12; i++) { float at = i * .2267f; Thud(d, at, .75f, 88, .035f, 83 + (uint)i); Thud(d, at + .055f, .6f, 96, .03f, 99 + (uint)i); } return Close(d, .05f, .85f);
        }
        private static float[] Joint(uint n)
        {
            var d = New(.4f); for (int i = 0; i < 2; i++) { float at = i * .115f; Thud(d, at, 1 - .25f * i, n == 1 ? 84 : 91, .045f, n * 7 + (uint)i); Ring(d, at, .13f, 610, 1, .05f, 1130, .7f, .04f, 2050, .3f, .03f); } return End(d, .001f, .08f);
        }
        private static float[] Brake()
        {
            var d = New(4.4f); var r = new Noise(121); Filter f = new Filter(), g = new Filter(); double a = 0, b = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, u = t / 4.4f, e = Smooth(0, .25f, u) * (1 - Smooth(.86f, .98f, u)), w = r.White(); float hz = 1480 - 260 * u + 14 * Sin(t * 6.1);
                a += hz / Rate; b += hz * 1.503 / Rate; f.Step(w, hz * 1.5f, 7); g.Step(w, 420, .8f); d[i] = e * ((Sin(a) * .30f + Sin(b) * .14f) * (.55f + .45f * Sin(t * 23) * Sin(t * 3.1)) + f.Band * .22f + g.Band * .30f);
            }
            Puff(d, 4.0f, .5f, 3000, .7f, true, .02f, .10f, 122, 1500); return End(d, .02f, .1f);
        }
        private static float[] DoorOpen()
        {
            var d = New(1.35f); Puff(d, 0, .9f, 4200, .7f, true, .01f, .13f, 131, 1800); Thud(d, .08f, .5f, 120, .04f, 132);
            var r = new Noise(133); var f = new Filter(); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, e = Smooth(.12f, .3f, t) * (1 - Smooth(.95f, 1.1f, t)); f.Step(r.White(), 420 + 80 * Sin(t * 9), 1.4f); d[i] += f.Band * .55f * e + Sin(74 * t) * .06f * e; }
            Thud(d, 1.05f, .65f, 105, .05f, 134); return End(d, .002f, .1f);
        }
        private static float[] DoorClose()
        {
            var d = New(1.75f); var r = new Noise(141); var f = new Filter(); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, e = Smooth(0, .15f, t) * (1 - Smooth(1.35f, 1.45f, t)); f.Step(r.White(), 470 + 70 * Sin(t * 8), 1.4f); d[i] = f.Band * .5f * e; }
            Thud(d, 1.4f, 1.1f, 82, .08f, 142); Ring(d, 1.4f, .12f, 390, 1, .09f, 870, .7f, .06f); Puff(d, 1.46f, .5f, 3600, .7f, true, .01f, .07f, 143, 1700); return End(d, .01f, .06f);
        }

        // ---------- the lift ----------

        private static float[] LiftMotor()
        {
            var d = New(3.4f); var r = new Noise(151); Filter f = new Filter(), g = new Filter();
            for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; f.Step(r.White(), 210, .8f); double p = 62 * t; float saw = (float)(p - Math.Floor(p)) * 2 - 1; g.Step(saw, 420, 1.2f); d[i] = g.Low * .45f + Sin(124 * t) * .18f + Sin(372 * t) * .05f + f.Low * 1.1f + Sin(248 * t) * .06f * (.5f + .5f * Sin(5 * t)); }
            for (int i = 0; i < 9; i++) Ring(d, .05f + i * .3667f, .05f, 1320, 1, .02f, 2210, .6f, .015f); return Close(d, .1f, .65f);
        }
        private static float[] LiftStart() { var d = New(.9f); Thud(d, 0, 1, 78, .09f, 161); Ring(d, 0, .22f, 330, 1, .14f, 705, .7f, .10f, 1340, .4f, .06f); Puff(d, .12f, .3f, 300, 1, true, .2f, .15f, 162, 700); return End(d, .001f, .15f); }
        private static float[] LiftStop() { var d = New(1.2f); Thud(d, 0, 1.1f, 58, .14f, 166); Ring(d, 0, .25f, 262, 1, .22f, 548, .7f, .16f, 1105, .35f, .08f); Thud(d, .17f, .35f, 90, .05f, 167); Puff(d, .22f, .32f, 3200, .7f, true, .02f, .14f, 168, 1500); return End(d, .001f, .2f); }

        // ---------- the air of a place ----------

        private static float[] LobbyAir()
        {
            var d = New(12.6f); var r = new Noise(171); var q = new Noise(172); Filter low = new Filter(), fan = new Filter();
            for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; low.Step(r.White(), 120, .7f); fan.Step(q.White(), 340 + 30 * Sin(t / 6), .8f); d[i] = low.Low * 1.8f + fan.Band * .25f * (.8f + .2f * Sin(t * 1.0833)) + (Sin(50 * t) * .10f + Sin(100 * t) * .07f) * (.75f + .25f * Sin(t / 4)); }
            // far away somebody still works
            var n = new Noise(173); for (int i = 0; i < 5; i++) { float at = 1 + i * 2.2f + n.Unit(); Ring(d, at, .035f + .02f * n.Unit(), 410 + 90 * n.Unit(), 1, .35f, 930, .5f, .22f, 1710, .25f, .12f); }
            return Close(d, .6f);
        }
        private static float[] RustyAir()
        {
            var d = New(16.8f); var r = new Noise(181); var q = new Noise(182); Filter low = new Filter(), wind = new Filter();
            for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, gust = .55f + .45f * Sin(t / 8.0 + .1) * Sin(t / 5.3333); low.Step(r.White(), 90, .7f); wind.Step(q.White(), 260 + 150 * gust, 3.2f); d[i] = low.Low * 2 + wind.Band * .20f * gust + Sin(41 * t) * .05f * (.6f + .4f * Sin(t / 4)); }
            return Close(d, .8f);
        }
        private static float[] FungalAir()
        {
            var d = New(16.8f); var r = new Noise(191); var q = new Noise(192); Filter low = new Filter(), soft = new Filter(); float[] hum = { 110, 164.8f, 220.7f, 329.1f };
            for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, x = 0; for (int k = 0; k < hum.Length; k++) x += Sin(hum[k] * t + .3 * Sin(t / (3 + k))) * (.5f + .5f * Sin(t / (8.0 - k) + k * .27)) / (k + 1.6f); low.Step(r.White(), 110, .7f); soft.Step(q.White(), 700, .5f); d[i] = low.Low * 1.6f + x * .10f + soft.Band * .05f * (.6f + .4f * Sin(t / 5.3333)); }
            return Close(d, .8f);
        }
        private static float[] FloodedAir()
        {
            var d = New(16.8f); var r = new Noise(201); var q = new Noise(202); Filter low = new Filter(), wet = new Filter();
            for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; low.Step(r.White(), 120, .7f); wet.Step(q.White(), 520 + 120 * Sin(t / 5.3333), 1.1f); d[i] = low.Low * 1.9f + wet.Band * .16f * (.6f + .4f * Sin(t * .5) * Sin(t / 8)); }
            var n = new Noise(203); for (int i = 0; i < 16; i++) Blip(d, n.Unit() * 15.5f, .03f + .05f * n.Unit(), n.Between(700, 1500)); return Close(d, .8f);
        }
        // One drop: a bubble that closes, so its tone climbs.
        private static void Blip(float[] d, float at, float gain, float hz)
        {
            int s = (int)(at * Rate); double ph = 0; for (int i = 0; s + i < d.Length; i++) { float t = i / (float)Rate, e = Exp(-t / .022f); if (e < .002f) break; ph += hz * (1 + 9 * t) / Rate; d[s + i] += Sin(ph) * e * gain * Math.Min(1, i / 30f); }
        }
        private static float[] Drip(uint n)
        {
            var d = New(1.3f); var r = new Noise(n + 210); float hz = 620 + 210 * n; Blip(d, .01f, 1, hz); if (n % 2 == 0) Blip(d, .10f, .35f, hz * 1.35f); Puff(d, .01f, .10f, 3500, 1, true, .001f, .01f, n + 215); Echo(d, .13f + .02f * r.Unit(), .30f, 1600); return End(d, .001f, .3f);
        }
        private static float[] Pebbles(uint n)
        {
            var d = New(2.2f); var r = new Noise(n + 220); float at = 0; for (int i = 0; i < 13; i++) { at += .03f + .16f * r.Unit() * (1 + i * .04f); Puff(d, at, (.5f + .5f * r.Unit()) * (1 - i * .05f), r.Between(900, 2600), 3, true, .0005f, .013f, n * 90 + (uint)i); Ring(d, at, .10f * (1 - i * .06f), r.Between(1200, 2400), 1, .018f); } Echo(d, .16f, .28f, 1500); return End(d, .001f, .3f);
        }
        // Old timber and iron that settles: low, slow, far away. Nothing like the monster's claws or breath.
        private static float[] Beams(uint n)
        {
            var d = New(3.2f); var r = new Noise(n + 230); var f = new Filter(); double ph = 0; float len = 1.5f + .3f * n;
            for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, e = Smooth(0, .3f, t) * (1 - Smooth(len - .5f, len, t)); ph += (23 + 7 * n + 9 * Sin(t * .8) + 3 * Sin(t * 3.7)) / Rate; float saw = (float)(ph - Math.Floor(ph)), kick = saw < .12f ? 1 - saw / .12f : 0; f.Step(kick * (.7f + .3f * r.White()), 310 + 50 * n, 6); d[i] = f.Band * e; }
            Thud(d, len, .10f, 75, .08f, n + 235); Echo(d, .21f, .4f, 700); return End(d, .02f, .5f);
        }
        private static float[] Spores(uint n) { var d = New(1.3f); Puff(d, 0, 1, 520 + 90 * n, .8f, true, .07f, .16f, n + 240, 240); Slide(d, .01f, .22f, 190, 95, .16f, .2f, .6f); Echo(d, .14f, .2f, 900); return End(d, .004f, .3f); }
        private static float[] Bubbles(uint n) { var d = New(1.6f); var r = new Noise(n + 250); float at = .02f; for (int i = 0; i < 9; i++) { Blip(d, at, .4f + .5f * r.Unit(), r.Between(260, 620)); at += .04f + .15f * r.Unit(); } Echo(d, .17f, .25f, 900); return End(d, .001f, .3f); }

        // ---------- far away in the cave ----------

        // Things that happen where nobody is: slow, dull and with a long tail. Nothing here sounds like the claws, the
        // breath or the steps of a monster, so the real one can still be told from the cave.

        private static float[] Hall(float[] d, float back, float hz)
        {
            Echo(d, .231f, back, hz); Echo(d, .377f, back * .8f, hz * .8f); Echo(d, .613f, back * .6f, hz * .6f); return End(d, .02f, 1.2f);
        }
        // The rock takes the load: a low tone that rubs, sinks and gives way.
        private static float[] FarGroan(uint n)
        {
            var d = New(7); var r = new Noise(n + 700); Filter f = new Filter(), g = new Filter(); double ph = 0; float len = 2.9f + .5f * n, hz = 58 + 9 * n;
            for (int i = 0; i < len * Rate; i++)
            {
                float t = i / (float)Rate, u = t / len, e = Smooth(0, .35f, u) * (1 - Smooth(.7f, 1, u)); ph += hz * (1.12f - .34f * u + .05f * Sin(t * .9) + .02f * Sin(t * 5.1)) / Rate;
                float saw = (float)(ph - Math.Floor(ph)) * 2 - 1, x = saw * (.72f + .28f * r.White()); f.Step(x, 250 + 90 * Sin(t * .37 + n * .2), 3.5f); g.Step(x, 520 - 160 * u, 5); d[i] = (f.Band + .35f * g.Band) * e;
            }
            return Hall(d, .64f, 900);
        }
        // Something heavy comes down a long way off, and the mine answers.
        private static float[] FarBoom(uint n)
        {
            var d = New(7.5f); Thud(d, .05f, .8f, 66 + 9 * n, .22f, n + 710); if (n == 2) Thud(d, .62f, .5f, 61, .2f, n + 712);
            var r = new Noise(n + 714); var f = new Filter(); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, e = Smooth(.05f, .5f, t) * Exp(-t / 1.1f); if (t > 5) break; f.Step(r.White(), 340 - 30 * t, .9f); d[i] += f.Low * 2.6f * e; }
            var q = new Noise(n + 718); for (int i = 0; i < 9; i++) Puff(d, .7f + 2.2f * q.Unit(), .05f + .07f * q.Unit(), q.Between(500, 1100), 2.5f, true, .001f, .02f, n * 50 + 720 + (uint)i);
            return Hall(d, .62f, 750);
        }
        // Somebody knocks on a prop, where nobody works any more. Each take has its own rhythm.
        private static float[] FarKnock(uint n)
        {
            var d = New(6); float[] at = n == 1 ? new[] { .05f, .75f, 1.45f } : n == 2 ? new[] { .05f, .36f, 1.62f } : new[] { .05f, 1.18f }; float p = .9f + .07f * n;
            for (int i = 0; i < at.Length; i++) { float k = i == at.Length - 1 ? 1 : .8f; Thud(d, at[i], .8f * k, 118 * p, .05f, n * 10 + 730 + (uint)i); Ring(d, at[i], .30f * k, 236 * p, 1, .09f, 417 * p, .7f, .06f, 690 * p, .3f, .035f); }
            return Hall(d, .66f, 1100);
        }
        // Air that finds its way through a shaft.
        private static float[] FarWind(uint n)
        {
            var d = New(8); var r = new Noise(n + 760); var q = new Noise(n + 762); Filter a = new Filter(), b = new Filter(); float len = 6.2f;
            for (int i = 0; i < len * Rate; i++) { float t = i / (float)Rate, u = t / len, e = Smooth(0, .45f, u) * (1 - Smooth(.55f, 1, u)), hz = 235 + 30 * n + 170 * Smooth(0, .5f, u) * (1 - Smooth(.5f, 1, u)) + 12 * Sin(t * .7); a.Step(r.White(), hz, 16); b.Step(q.White(), hz * 1.49f, 20); d[i] = (a.Band + .5f * b.Band) * e; }
            return Hall(d, .5f, 900);
        }
        // Old rails and pipes that bend: tones that do not belong together and beat against each other.
        private static float[] FarIron(uint n)
        {
            var d = New(7.5f); float p = n == 1 ? 1 : .84f; var r = new Noise(n + 770); var f = new Filter(); double ph = 0; float len = 1.9f;
            for (int i = 0; i < len * Rate; i++) { float t = i / (float)Rate, u = t / len, e = Smooth(0, .5f, u) * (1 - Smooth(.75f, 1, u)); ph += (31 + 8 * u + 3 * Sin(t * 2.3)) / Rate; float saw = (float)(ph - Math.Floor(ph)), kick = saw < .1f ? 1 : 0; f.Step(kick * (.6f + .4f * r.White()), 395 * p + 60 * u, 14); d[i] = f.Band * e * .8f; }
            Ring(d, 1.75f, .22f, 173 * p, 1, 1.5f, 181 * p, .8f, 1.4f, 388 * p, .7f, .9f, 407 * p, .5f, .8f, 713 * p, .2f, .4f); return Hall(d, .58f, 1000);
        }
        // The fungi hum for themselves: a few high, soft tones a little too close to each other.
        private static float[] FarChoir(uint n)
        {
            var d = New(8.5f); float b = n == 1 ? 311.1f : 277.2f; float[] hz = { b, b * 1.0595f, b * 1.4983f, b * .5f }; float len = 7;
            for (int i = 0; i < len * Rate; i++) { float t = i / (float)Rate, x = 0; for (int k = 0; k < hz.Length; k++) { float u = Math.Max(0, Math.Min(1, (t - k * .6f) / (len - k * .6f))); x += Sin(hz[k] * t * (1 - .0011 * t) + .25 * Sin(t * (.45 + .1 * k))) * Smooth(0, .5f, u) * (1 - Smooth(.55f, 1, u)) / (1 + .5f * k); } d[i] = x; }
            return Hall(d, .55f, 1000);
        }
        // Deep under the water something large turns over.
        private static float[] FarDeep(uint n)
        {
            var d = New(8); var r = new Noise(n + 790); var f = new Filter(); double ph = 0; float len = 3.6f + .5f * n, hz = 92 - 9 * n;
            for (int i = 0; i < len * Rate; i++) { float t = i / (float)Rate, u = t / len, e = Smooth(0, .3f, u) * (1 - Smooth(.5f, 1, u)); ph += hz * (1 + .45f * Smooth(0, .4f, u) - .55f * Smooth(.4f, 1, u) + .012f * Sin(t * 4.3)) / Rate; f.Step(r.White(), 170, .9f); d[i] = (Sin(ph) + .55f * Sin(2 * ph) + .28f * Sin(3 * ph) + .12f * Sin(5 * ph) + f.Low * .5f) * e; }
            return Hall(d, .62f, 650);
        }
        private static float[] Stream()
        {
            var d = New(5.6f); var r = new Noise(261); var q = new Noise(262); Filter a = new Filter(), b = new Filter(); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; a.Step(r.White(), 480 + 90 * Sin(t * .4), .8f); b.Step(q.White(), 1700 + 300 * Sin(t * .8), .9f); d[i] = a.Band * .8f + b.Band * .28f * (.7f + .3f * Sin(t * 3.4) * Sin(t * 1.2)); }
            var n = new Noise(263); for (int i = 0; i < 60; i++) Blip(d, n.Unit() * 5.4f, .10f + .14f * n.Unit(), n.Between(380, 1100)); return Close(d, .5f);
        }
        private static float[] Underwater()
        {
            var d = New(6.6f); var r = new Noise(271); var f = new Filter(); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; f.Step(r.White(), 190 + 50 * Sin(t / 3), .9f); d[i] = f.Low * 1.6f + Sin(63 * t) * .05f; } var n = new Noise(272); for (int i = 0; i < 14; i++) Blip(d, n.Unit() * 6.2f, .08f + .09f * n.Unit(), n.Between(170, 420)); return Close(d, .5f);
        }
        private static float[] Fire()
        {
            var d = New(5.5f); var r = new Noise(281); var q = new Noise(282); Filter f = new Filter(), g = new Filter(); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; f.Step(r.White(), 240, .8f); g.Step(q.White(), 1500, .6f); d[i] = f.Low * .9f * (.7f + .3f * Sin(t * 1.4) * Sin(t * 3.2)) + g.Band * .05f; }
            var n = new Noise(283); for (int i = 0; i < 45; i++) Puff(d, n.Unit() * 5.3f, .12f + .5f * n.Unit() * n.Unit(), n.Between(1400, 4200), 2, true, .0004f, .005f + .008f * n.Unit(), 300 + (uint)i); return Close(d, .2f);
        }

        // ---------- the body ----------

        // A voice: a buzzing throat through two mouth shapes.
        private static void Voice(float[] d, float at, float seconds, float gain, float from, float to, float mouth1, float mouth2, float breath, uint seed)
        {
            var r = new Noise(seed); Filter a = new Filter(), b = new Filter(); double ph = 0; int s = (int)(at * Rate), n = (int)(seconds * Rate);
            for (int i = 0; i < n && s + i < d.Length; i++) { float u = i / (float)n, t = i / (float)Rate; ph += (from + (to - from) * u) * (1 + .025f * Sin(t * 31) + .02f * r.White()) / Rate; float saw = 1 - 2 * (float)(ph - Math.Floor(ph)), x = saw * (1 - breath) + r.White() * breath; a.Step(x, mouth1, 5); b.Step(x, mouth2, 6); d[s + i] += (a.Band + b.Band * .55f) * gain * Smooth(0, .14f, u) * (1 - Smooth(.45f, 1, u)); }
        }
        private static float[] Hurt(uint n) { var d = New(.55f); Thud(d, 0, .6f, 105, .05f, n + 310); Voice(d, .02f, .28f + .04f * n, 1, 150 + 14 * n, 96, 560 + 60 * n, 1150, .25f, n + 315); return End(d, .002f, .08f); }
        private static float[] Death() { var d = New(2.1f); Voice(d, 0, .95f, 1, 165, 62, 610, 1080, .30f, 321); Thud(d, .72f, 1, 62, .13f, 322); Puff(d, .74f, .4f, 900, .8f, true, .002f, .07f, 323); Thud(d, .93f, .4f, 85, .06f, 324); Echo(d, .18f, .22f, 900); return End(d, .004f, .4f); }
        private static float[] Heartbeat() { var d = New(.7f); Thud(d, .01f, 1, 48, .075f, 331); Thud(d, .24f, .7f, 43, .085f, 332); var f = new Filter(); for (int i = 0; i < d.Length; i++) { f.Step(d[i], 170, .7f); d[i] = f.Low; } return End(d, .004f, .1f); }
        private static float[] Gulp() { var d = New(1.25f); for (int i = 0; i < 3; i++) { float at = .03f + i * .38f; Slide(d, at, .8f, 210 + 20 * i, 420, .075f, .3f, .4f); Slide(d, at + .085f, .5f, 340, 180, .06f, .3f, .5f); Puff(d, at + .02f, .22f, 800, 1.5f, true, .01f, .03f, 341 + (uint)i); } return End(d, .002f, .06f); }
        private static float[] Bandage() { var d = New(1.5f); var r = new Noise(351); var f = new Filter(); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, turn = t * 2.4f % 1, e = Smooth(0, .25f, turn) * (1 - Smooth(.45f, .9f, turn)); f.Step(r.White(), 1500 + 900 * turn, .9f); d[i] = f.Band * e; } Puff(d, 1.22f, 1.2f, 3200, .8f, true, .03f, .035f, 352); return End(d, .01f, .1f); }
        private static float[] Gasp() { var d = New(1.2f); Puff(d, 0, 1, 900, 1.6f, true, .28f, .05f, 361, 2100); Voice(d, .02f, .3f, .3f, 210, 300, 650, 1500, .7f, 362); Puff(d, .5f, .5f, 1300, 1.2f, true, .12f, .15f, 363, 600); return End(d, .02f, .15f); }

        // ---------- water, ropes and carts ----------

        private static float[] Splash() { var d = New(1.6f); Thud(d, 0, .7f, 75, .08f, 371); Puff(d, 0, 1.2f, 900, .6f, true, .008f, .14f, 372, 2200); Puff(d, .12f, .5f, 2600, .7f, true, .06f, .25f, 373, 1400); var r = new Noise(374); for (int i = 0; i < 22; i++) Blip(d, .15f + 1.1f * r.Unit(), .06f + .12f * r.Unit(), r.Between(450, 1500)); return End(d, .001f, .3f); }
        private static float[] Wade(uint n) { var d = New(.6f); Puff(d, 0, .9f, 700 + 90 * n, .8f, true, .05f, .07f, n + 380, 1500); var r = new Noise(n + 385); for (int i = 0; i < 6; i++) Blip(d, .05f + .35f * r.Unit(), .15f + .15f * r.Unit(), r.Between(420, 1000)); return End(d, .01f, .1f); }
        private static float[] Bounce() { var d = New(.7f); double ph = 0; for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; ph += (105 + 190 * Smooth(0, .3f, t) + 16 * Sin(t * 14)) / Rate; d[i] = (Sin(ph) + .3f * Sin(2 * ph)) * Exp(-t * 6.5f) * Math.Min(1, t * 120); } Puff(d, 0, .5f, 500, .8f, true, .01f, .06f, 391); return End(d, .002f, .1f); }
        private static float[] Rope(uint n) { var d = New(.8f); var r = new Noise(n + 400); var f = new Filter(); double ph = 0; for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate, u = t / .8f; ph += (62 + 14 * n + 34 * u) / Rate; float saw = (float)(ph - Math.Floor(ph)), kick = saw < .1f ? 1 : 0; f.Step(kick * (.6f + .4f * r.White()), 950 + 200 * u, 4); d[i] = f.Band * Smooth(0, .2f, u) * (1 - Smooth(.6f, 1, u)); } return End(d, .01f, .1f); }
        private static float[] CartRoll()
        {
            var d = New(2.5f); var r = new Noise(411); var f = new Filter(); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; f.Step(r.White(), 300, .8f); d[i] = f.Low * .9f + .05f * Sin(520 * t + .5 * Sin(3.3333 * t)) * (.5f + .5f * Sin(1.6667 * t)); }
            var n = new Noise(412); for (int i = 0; i < 17; i++) { float at = i * .14f + .05f * n.Unit(); Puff(d, at, .25f + .3f * n.Unit(), n.Between(500, 1300), 2, true, .001f, .016f, 420 + (uint)i); Ring(d, at, .06f, n.Between(800, 1500), 1, .03f); } return Close(d, .1f);
        }
        private static float[] RailCart()
        {
            var d = New(2.6f); var r = new Noise(441); var q = new Noise(442); Filter f = new Filter(), g = new Filter(); for (int i = 0; i < d.Length; i++) { float t = i / (float)Rate; f.Step(r.White(), 240, .8f); g.Step(q.White(), 1900, 2); d[i] = f.Low * 1.3f + g.Band * .10f * (.6f + .4f * Sin(4 * t)) + .06f * Sin(74 * t); }
            for (int i = 0; i < 5; i++) { Thud(d, i * .5f, .45f, 130, .03f, 450 + (uint)i); Thud(d, i * .5f + .13f, .38f, 140, .028f, 460 + (uint)i); Ring(d, i * .5f, .05f, 980, 1, .05f, 2140, .6f, .03f); } return Close(d, .1f);
        }
        private static float[] CartBang() { var d = New(1.3f); Thud(d, 0, 1, 95, .08f, 471); Puff(d, 0, .8f, 1900, .7f, true, .0005f, .02f, 472); Ring(d, 0, .4f, 342, 1, .22f, 731, .8f, .18f, 1187, .6f, .15f, 1911, .4f, .10f, 3077, .2f, .06f); Thud(d, .16f, .35f, 120, .05f, 473); return End(d, .0005f, .25f); }

        // ---------- the shop, the quota and the screens ----------

        private static float[] Beeps(float a, float b) { var d = New(.16f); Slide(d, 0, 1, a, a, .055f, .1f, .25f); Slide(d, .07f, 1, b, b, .07f, .1f, .5f); for (int i = 0; i < d.Length; i++) d[i] = (float)Math.Tanh(d[i] * 1.8f); return End(d, .001f, .02f); }
        private static float[] Lamp() { var d = New(.09f); Puff(d, 0, 1, 3200, 1.2f, true, .0003f, .004f, 481); Ring(d, .001f, .35f, 1850, 1, .008f); Puff(d, .028f, .5f, 2300, 1.2f, true, .0003f, .004f, 482); return End(d, .0003f, .01f); }
        private static float[] Scan() { var d = New(.13f); Slide(d, 0, 1, 1760, 1760, .1f, .03f, .15f); for (int i = 0; i < d.Length; i++) d[i] = (float)Math.Tanh(d[i] * 1.5f); return End(d, .002f, .02f); }
        private static float[] Cash(uint n) { var d = New(.6f); var r = new Noise(n + 490); for (int i = 0; i < 9; i++) Puff(d, .01f + i * .042f + .012f * r.Unit(), .4f + .4f * r.Unit(), r.Between(2400, 4200), .9f, true, .004f, .012f, n * 100 + (uint)i); Thud(d, .42f, .35f, 160, .03f, n + 495); return End(d, .002f, .06f); }
        private static void Bell(float[] d, float at, float gain, float hz) => Ring(d, at, gain, hz, 1, .55f, hz * 2.01f, .5f, .32f, hz * 2.76f, .35f, .22f, hz * 5.4f, .15f, .08f);
        private static float[] Sale() { var d = New(1.5f); Puff(d, 0, .7f, 2300, .8f, true, .0005f, .015f, 501); Thud(d, .02f, .6f, 170, .035f, 502); Bell(d, .10f, .6f, 1568); Bell(d, .19f, .6f, 2093); Thud(d, .33f, .5f, 120, .05f, 503); var r = new Noise(504); for (int i = 0; i < 6; i++) Ring(d, .36f + .22f * r.Unit(), .08f, r.Between(3800, 6200), 1, .05f); return End(d, .0005f, .3f); }
        // The clerk talks like a clerk: tones without words.
        private static float[] Mumble(uint n) { var d = New(1.05f); var r = new Noise(n + 510); float at = 0, p = 118 + 9 * n; for (int i = 0; i < 5; i++) { float l = .10f + .10f * r.Unit(); Voice(d, at, l, .8f + .2f * r.Unit(), p * r.Between(.92f, 1.2f), p * r.Between(.82f, 1.05f), r.Between(320, 720), r.Between(950, 1900), .08f, n * 20 + (uint)i); at += l * .85f + .03f; } return End(d, .004f, .08f); }
        private static float[] OrePaid() { var d = New(1.7f); var r = new Noise(521); for (int i = 0; i < 6; i++) { float at = i * .085f; Thud(d, at, .7f - .08f * i, 120 + 12 * i, .05f, 522 + (uint)i); Ring(d, at, .10f, 480 + 60 * r.Unit(), 1, .09f, 1130, .6f, .06f); } Bell(d, .72f, .40f, 1318); Bell(d, .84f, .45f, 1760); return End(d, .001f, .3f); }
        private static float[] Pipe() { var d = New(1.1f); Puff(d, 0, 1, 260, 1.4f, true, .16f, .06f, 531, 900); Thud(d, .24f, .8f, 110, .07f, 532); Ring(d, .24f, .16f, 236, 1, .25f, 472, .6f, .18f, 910, .3f, .1f); return End(d, .01f, .2f); }
        private static float Note(int key) => 440 * (float)Math.Pow(2, (key - 69) / 12.0);
        private static float[] QuotaPaid() { var d = New(3.4f); int[] k = { 60, 64, 67, 72 }; for (int i = 0; i < 4; i++) { Bell(d, i * .13f, .42f, Note(k[i] + 12)); String(d, i * .13f, .5f, Note(k[i]), 1.1f); } for (int i = 0; i < 4; i++) String(d, .62f, .45f, Note(k[i]), 1.5f); Bell(d, .62f, .35f, Note(84)); String(d, .62f, .5f, Note(48), 1.6f); return End(d, .001f, .6f); }
        private static float[] GameOver() { var d = New(4.6f); int[] k = { 57, 56, 53, 45 }; for (int i = 0; i < 4; i++) { String(d, i * .55f, .7f, Note(k[i]), i == 3 ? 2.2f : .8f); String(d, i * .55f, .4f, Note(k[i] - 12), i == 3 ? 2.2f : .8f); } Thud(d, 1.65f, .7f, 46, .4f, 541); Echo(d, .27f, .3f, 900); return End(d, .001f, .9f); }

        // ---------- the tune of the menu ----------

        private static void String(float[] d, float at, float gain, float hz, float fall)
        {
            for (int k = 1; k <= 7; k++) { float f = hz * k * (float)Math.Sqrt(1 + .0004f * k * k); if (f > 9000) break; Ring(d, at, gain * (float)Math.Pow(k, -1.35), f, 1, fall / (1 + .45f * (k - 1))); }
        }
        // Sixteen slow bars in A minor on an old piano that stands too deep underground, with a bowed drone below. It
        // wraps round: what still rings at the end is laid over the beginning.
        private static float[] Music()
        {
            const float beat = .72f, bar = beat * 3; const int bars = 16; int n = (int)(bars * bar * Rate), tail = 5 * Rate; var d = new float[n + tail];
            int[][] chord = { new[] { 45, 60, 64 }, new[] { 45, 60, 64 }, new[] { 41, 57, 60 }, new[] { 41, 57, 60 }, new[] { 38, 57, 62 }, new[] { 38, 57, 65 }, new[] { 40, 56, 62 }, new[] { 40, 56, 59 } };
            // key, bar, beat of every note of the tune
            float[] tune = { 76, 0, 0, 74, 0, 2, 72, 1, 0, 69, 1, 1.5f, 72, 2, 0, 69, 2, 2, 65, 3, 0, 69, 4, 0, 72, 4, 1.5f, 74, 5, 0, 77, 5, 2, 76, 6, 0, 74, 6, 1.5f, 71, 7, 0, 76, 8, 0, 81, 8, 2, 79, 9, 0, 76, 9, 1.5f, 77, 10, 0, 76, 10, 2, 72, 11, 0, 74, 12, 0, 77, 12, 1.5f, 76, 13, 0, 74, 13, 2, 72, 14, 0, 71, 14, 1.5f, 69, 15, 0 };
            var r = new Noise(551); for (int b = 0; b < bars; b++) { var c = chord[b == 15 ? 0 : b % 8]; float at = b * bar; String(d, at + .01f * r.Unit(), .42f, Note(c[0]), 1.5f); for (int k = 1; k < 3; k++) for (int q = 1; q < 3; q++) String(d, at + q * beat + .018f * r.Unit(), .13f + .03f * r.Unit(), Note(c[k]), .8f); }
            for (int i = 0; i + 2 < tune.Length; i += 3) String(d, tune[i + 1] * bar + tune[i + 2] * beat + .02f * r.Unit(), .40f + .07f * r.Unit(), Note((int)tune[i]), 1.5f);
            Echo(d, .31f, .26f, 1200); var o = new float[n]; Array.Copy(d, o, n); for (int i = 0; i < tail; i++) o[i] += d[n + i];
            // whole turns of the drone fit into the tune, so the seam is not heard
            float len = bars * bar, low = (float)Math.Round(55 * len) / len; for (int i = 0; i < n; i++) { float t = i / (float)Rate; o[i] += (Sin(low * t) * .05f + Sin(2 * low * t) * .03f) * (.6f + .4f * Sin(t * 3 / len)); }
            return Level(o, .7f);
        }

        // For checks outside the game: every take by its name.
        public static IEnumerable<KeyValuePair<string, Func<float[]>>> Each()
        {
            foreach (var r in All) for (int i = 0; i < r.Takes.Length; i++) yield return new KeyValuePair<string, Func<float[]>>(r.Takes.Length == 1 ? r.Name : r.Name + "_" + (i + 1), r.Takes[i]);
        }
    }
}
