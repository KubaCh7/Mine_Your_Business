using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    public enum Flick { Steady, Fire, Broken, Beacon, Weld, Arc }
    public class Lamp { public Light l; public MeshRenderer r; public float i, glow = 1, phase, shade, haze, room, order; public bool on = true, alive = true, power = true; public Vector3 p; public Flick f; public bool cave; /// Modele jaskin maja wlasna palete
        public Material Skin(bool lit) { return cave ? lit ? CaveModels.mat : CaveModels.matOff : lit ? Props.mat : Props.matOff; } }

    /// Swiatlo i powietrze: gasi dalekie lampy, robi migotanie, daje cienie najblizszym i wysyla shaderom dane o mgle i poswiacie.
    public class Look
    {
        public readonly List<Lamp> lamps = new List<Lamp>(); readonly Vector4[] pos = new Vector4[16], col = new Vector4[16], side = new Vector4[16], tint = new Vector4[16]; float sort; public Color fog, top, low; public float density;
        /// Ile lamp swieci naraz i czy gracz jest w budynku (lampy zza scian ustepuja wtedy miejsca tym z placu)
        public int lit = 44; public bool indoor; public float dim = 1; /* how strongly the lamps of the place shine: World lowers it, because caves are darker than the lobby */

        /// Czy ramie wlasnie spawa i czy cewka strzela (ustawia LobbyLife)
        public float Weld, Zap;
        Vector4 tunP, tunD;
        /// Mgla w tunelu pociagu: srodek toru, kierunek w glab, odleglosc wlotu od srodka i czy tunel jest z obu stron
        public void Tunnel(Vector3 p, Vector3 d, float mouth, bool both) { tunP = new Vector4(p.x, p.y, p.z, mouth); tunD = new Vector4(d.x, d.y, d.z, both ? 1 : 0); PushTunnel(); }
        void PushTunnel() { Shader.SetGlobalVector("_CaveTunP", tunP); Shader.SetGlobalVector("_CaveTunD", tunD); }
        /// ride 0 = gracz na peronie (mgla od samego wlotu), 1 = w wagonie (mgla dalej od oczu, zeby nie wchodzila do srodka)
        public static void Mist(float ride) { Shader.SetGlobalVector("_CaveTunK", new Vector4(Mathf.Lerp(1.5f, 14, ride), Mathf.Lerp(14, 18, ride), 0, 0)); }
        /// The inside of the train is dry: dust, drops and mist of the place around it are not drawn there (Smoke.shader). at = the middle of its first car on the rail, d = the way it drives, a and b = where the cars begin and end along it; equal = no train
        public static void Dry(Vector3 at, Vector3 d, float a, float b) { Shader.SetGlobalVector("_CaveCarP", at); Shader.SetGlobalVector("_CaveCarD", new Vector4(d.x, d.z, a, b)); }
        /// Lampa pociagu przebijajaca sie przez mgle; czarny = brak
        public static void Beam(Vector3 p, Color c) { Shader.SetGlobalVector("_CaveTunB", p); Shader.SetGlobalVector("_CaveTunC", c); }
        public void Apply(CaveSpec s) { PushTunnel(); Shader.SetGlobalFloat("_CaveDim", 1 - dim); cave = Mathf.Clamp01((1 - dim) / .45f); fog = s.fog; top = s.ambTop; low = s.ambLow; density = s.fogDensity; Shader.SetGlobalVector("_CaveAmbSide", s.ambSide); Air(fog, top, low, density, World.Hex(s.rock[3])); }
        /// The stylized look (CaveStyle.hlsl): clean facets, light in steps, violet shadows, glowing ore. The game started with -oldlook shows the painted look from before, for comparing pictures and frame rate in one build.
        public static readonly bool Stylized = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-oldlook") < 0;
        /// How far the mines leave the almost black look from before. 0 = as dark as it was, 1 = as light as the lobby
        public static readonly float MineLight = Mines();
        /// Film only: "-minelight 0.1" shoots a scene as dark as the old one
        static float Mines() { var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, "-minelight"); float v; return i >= 0 && i + 1 < a.Length && float.TryParse(a[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : .5f; }
        static float cave, ground; static bool grounded;
        static float Lum(Color c) { return c.r * .30f + c.g * .59f + c.b * .11f; }
        /// Brightness l in the violet, blue or plum tone of the style, mixed with the own tone of the place
        static Color Tone(float l, float r, float g, float b, Color own, float keep) { float k = Lum(own) > 1e-5f ? l / Lum(own) : 0; return new Color(Mathf.Lerp(r * l, own.r * k, keep), Mathf.Lerp(g * l, own.g * k, keep), Mathf.Lerp(b * l, own.b * k, keep)); }
        static void Style(ref Color fog, ref Color top, ref Color low, ref float density)
        {
            // under water and in a spore cloud the air is thick and has to keep its own colour
            float thick = Mathf.Clamp01((density - .03f) / .04f), m = cave * MineLight, f = Lum(fog), keep = Mathf.Lerp(.35f, 1, thick);
            top = Tone(Mathf.Lerp(Lum(top) * .92f, .096f, m), .86f, .91f, 1.92f, top, .35f); low = Tone(Mathf.Lerp(Lum(low) * .96f, .048f, m), 1.23f, .82f, 2.06f, low, .35f);
            float a = Mathf.Lerp(cave > 0 ? f : Mathf.Min(.036f, f * 3.5f), .036f, m), b = a * .68f; var sky = Tone(Mathf.Lerp(b, f, thick), .78f, .85f, 2.9f, fog, keep); fog = Tone(Mathf.Lerp(a, f, thick), 1.18f, .79f, 2.36f, fog, keep); density = Mathf.Max(density * .92f, .012f);
            Shader.SetGlobalVector("_CaveSky", new Vector4(sky.r, sky.g, sky.b, Mathf.Lerp(.56f, 1.35f, cave)));
        }
        /// The height where colours turn from violet to warm follows the ground under the player, slowly, so that nothing is seen to change
        void Ground(Vector3 eye, bool now) { float y = eye.y - 1.7f; ground = now || !grounded || Mathf.Abs(y - ground) > 30 ? y : Mathf.Lerp(ground, y, 1 - Mathf.Exp(-Time.deltaTime * .5f)); grounded = true; Shader.SetGlobalFloat("_CaveBase", ground); }
        /// Background of a camera in the colour of the air
        public static Color Back(Color fog) { if (!Stylized) return fog; var c = back; c.a = 1; return c.gamma; }
        static Color back;
        public static void Air(Color fog, Color top, Color low, float density, Color dust)
        {
            Shader.SetGlobalFloat("_CaveStyle", Stylized ? 1 : 0); if (Stylized) { Style(ref fog, ref top, ref low, ref density); back = fog; }
            Shader.SetGlobalVector("_CaveFog", new Vector4(fog.r, fog.g, fog.b, density)); Shader.SetGlobalVector("_CaveAmbTop", top); Shader.SetGlobalVector("_CaveAmbLow", low); Shader.SetGlobalVector("_CaveDust", dust.linear);
            // dla materialow spoza jaskini (np. modeli innych osob)
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogColor = fog; RenderSettings.fogDensity = density * .8f; RenderSettings.ambientLight = (top + low) * .5f;
        }
        /// Najblizsze slabe sciany; ich pekniecia rysuje shader skaly. Pusta lista = brak.
        public static void Weak(List<Secret> l, Vector3 eye)
        {
            float d0 = 3600, d1 = 3600; crackP[0] = crackP[1] = Vector4.zero;
            if (l != null) foreach (var s in l)
                {
                    float d = (s.wall - eye).sqrMagnitude; if (s.open || d > d1) continue; int k = d < d0 ? 0 : 1; if (k == 0) { crackP[1] = crackP[0]; crackD[1] = crackD[0]; d1 = d0; d0 = d; } else d1 = d;
                    crackP[k] = new Vector4(s.wall.x, s.wall.y + 1.25f, s.wall.z, 2.5f); crackD[k] = new Vector4(s.dir.x, 0, s.dir.z, Mathf.Repeat(s.wall.x * 3.7f + s.wall.z * 1.3f, 50));
                }
            Shader.SetGlobalVectorArray("_CaveCrackP", crackP); Shader.SetGlobalVectorArray("_CaveCrackD", crackD);
        }
        static readonly Vector4[] crackP = new Vector4[2], crackD = new Vector4[2];
        /// 1 = rdza i brud na przedmiotach (jaskinie), 0 = czyste lobby
        public static void Dirt(float k) { Shader.SetGlobalFloat("_CaveDirt", k); }
        public static void Water(float y) { Shader.SetGlobalFloat("_CaveWater", y); }
        public static void Head(Light l)
        {
            var c = l.enabled ? l.color.linear * (l.intensity * .10f) : Color.black; var d = l.transform.forward; Shader.SetGlobalVector("_CaveHeadP", l.transform.position); Shader.SetGlobalVector("_CaveHeadD", new Vector4(d.x, d.y, d.z, Mathf.Cos(l.spotAngle * .5f * Mathf.Deg2Rad))); Shader.SetGlobalVector("_CaveHeadC", c);
        }
        public void Tick(Vector3 eye, bool now = false)
        {
            Ground(eye, now);
            if (now || Time.time > sort) { sort = Time.time + .25f; lamps.RemoveAll(a => !a.l); foreach (var a in lamps) a.order = (a.p - eye).magnitude + (indoor ? 0 : a.room) - (a.shade > 0 ? 1.5f : 0); lamps.Sort((a, b) => a.order.CompareTo(b.order)); }
            // cien ma najwyzej tyle lamp, ile jest miejsc: nowa czeka, az stara zgasnie. Inaczej mapy cieni nie mieszcza sie w atlasie, Unity zmniejsza je w biegu i przycina
            int held = 0; foreach (var a in lamps) { if (now) a.shade = 0; if (a.shade > 0) held++; }
            int n = 0, off = 0, sh = 0, cap = Gfx.Lamps(lit), halos = Gfx.Halos, casters = Gfx.Shadows; float t = Time.time;
            for (int i = 0; i < lamps.Count; i++)
            {
                var a = lamps[i]; if (!a.l) continue; float d = (a.p - eye).magnitude; bool on = a.on && a.alive && i < cap && d < a.l.range + 78; if (a.l.enabled != on) a.l.enabled = on; if (!on) { if (a.shade > 0) { a.shade = 0; held--; a.l.shadows = LightShadows.None; } continue; }
                float k = 1;
                if (a.f == Flick.Fire) k = .78f + .30f * Mathf.PerlinNoise(t * 5.5f, a.phase) + .12f * Mathf.Sin(t * 17 + a.phase);
                else if (a.f == Flick.Broken) { float q = Mathf.PerlinNoise(t * 1.3f, a.phase); k = q > .60f ? Mathf.PerlinNoise(t * 31, a.phase) > .48f ? .9f : .08f : 1; if (a.r) { var m = a.Skin(k > .3f); if (a.r.sharedMaterial != m) a.r.sharedMaterial = m; } }
                else if (a.f == Flick.Weld) k = Weld * (.55f + .75f * Mathf.PerlinNoise(t * 37, a.phase)); else if (a.f == Flick.Arc) k = Zap * (.4f + .9f * Mathf.PerlinNoise(t * 29, a.phase)); else if (a.f == Flick.Beacon) k = .25f + .95f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(t * 2.6f + a.phase)), 2);
                k *= dim; a.l.intensity = a.i * k;
                // cienie tylko od najblizszych lamp, z plynnym wejsciem, zeby nic nie mrugalo
                bool s = sh < casters && d < 22 && a.l.range > 7; if (s) { sh++; if (a.shade <= 0) { if (held < casters) { held++; Gfx.Soft(a.l); } else s = false; } } a.shade = Mathf.MoveTowards(a.shade, s ? 1 : 0, Time.deltaTime * 2.5f); a.l.shadows = a.shade > .01f ? LightShadows.Soft : LightShadows.None; a.l.shadowStrength = a.shade * .92f;
                if (n + off < halos && a.glow > 0 && d < 90) { var c = a.l.color.linear; float g = a.i * k * a.glow; float R = a.haze > 0 ? a.haze : Mathf.Clamp(1.4f + a.l.range * .15f, 1.8f, 5); var P = new Vector4(a.p.x, a.p.y, a.p.z, R); var C = new Vector4(c.r * g * .0014f, c.g * g * .0014f, c.b * g * .0014f, a.l.range); if (Gfx.Sees(a.p, R)) { pos[n] = P; col[n++] = C; } else { side[off] = P; tint[off++] = C; } }
            }
            // najpierw poswiaty widoczne w kadrze (mgla liczy tylko te), za nimi reszta (dla dymu i odbic w wodzie)
            Shader.SetGlobalFloat("_CaveGlowN", n); for (int i = 0; i < off; i++) { pos[n] = side[i]; col[n++] = tint[i]; } Shader.SetGlobalFloat("_CaveLampN", n); Shader.SetGlobalVectorArray("_CaveLampP", pos); Shader.SetGlobalVectorArray("_CaveLampC", col);
        }
        /// Awaria pradu gasi tylko lampy na kable. Ogniska, swiece i latarnie swieca dalej.
        public void Power(bool on, bool all) { foreach (var a in lamps) if (a.power || all) { a.on = on; if (a.r) a.r.sharedMaterial = a.Skin(on); } }
    }
}
