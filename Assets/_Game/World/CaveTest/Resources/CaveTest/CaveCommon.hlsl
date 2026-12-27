#ifndef CAVETEST_COMMON
#define CAVETEST_COMMON
// Wspolne dla skaly, przedmiotow, wody i dymu: swiatlo otoczenia, mgla i poswiata lamp w zakurzonym powietrzu.
// Wartosci _Cave... ustawia Look.cs (Shader.SetGlobal...).
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

#define LAMPS 16
half4 _CaveFog;                 // rgb kolor, a gestosc
half4 _CaveAmbTop, _CaveAmbLow, _CaveAmbSide; // swiatlo z gory, z dolu i roznica miedzy bokami (kazda scianka ma inny odcien cienia)
half4 _CaveDust;                // kurz osiadajacy na przedmiotach
float _CaveWater;               // wysokosc lustra wody
float _CaveDirt;                // 1 = brudne, zardzewiale przedmioty (jaskinia), 0 = lobby
float _CaveLampN;
float _CaveGlowN;               // ile pierwszych lamp ma poswiate widoczna w kadrze
float _CaveLow;                 // 1 = niska jakosc (Gfx.cs)
float4 _CaveLampP[LAMPS];       // xyz pozycja, w promien poswiaty
float4 _CaveLampC[LAMPS];       // rgb kolor * moc, w zasieg swiatla
float4 _CaveHeadP, _CaveHeadD, _CaveHeadC; // latarka gracza: pozycja, kierunek (w = cos kata), kolor

half3 CaveAmbient(float3 n) { return max(0, lerp(_CaveAmbLow.rgb, _CaveAmbTop.rgb, n.y * .5 + .5) + _CaveAmbSide.rgb * (n.x * .62 + n.z * .78)); }

// Ile swiatla lamp rozprasza sie w kurzu na odcinku od oka do punktu (dokladna calka, bez probkowania)
float3 CaveGlowOf(float3 eye, float3 v, float len, int count)
{
    float3 c = 0;
    for (int i = 0; i < LAMPS; i++)
    {
        if (i >= count) break;
        float3 q = eye - _CaveLampP[i].xyz; float b = dot(v, q), h2 = max(dot(q, q) - b * b, .09), R = _CaveLampP[i].w, win = saturate(1 - h2 / (R * R)), h = sqrt(h2);
        if (win > 0) c += _CaveLampC[i].rgb * (win * win * (atan((len + b) / h) - atan(b / h)) / h);
    }
    return c;
}
float3 CaveGlow(float3 eye, float3 v, float len) { return CaveGlowOf(eye, v, len, (int)_CaveLampN); }
// Gesta mgla w tunelach pociagu: rosnie od wlotu w glab. Ustawia ja Look.Tunnel, a swiatlo nadjezdzajacego pociagu Look.Beam.
float4 _CaveTunP, _CaveTunD, _CaveTunK, _CaveTunB, _CaveTunC; // P: srodek, w = odleglosc wlotu; D: kierunek w glab, w = 1 gdy tunel jest z obu stron; K: gdzie mgla sie zaczyna i jak szybko gestnieje; B: lampa; C: jej kolor
float CaveTunnel(float3 eye, float3 ws)
{
    if (_CaveTunK.y < .01) return 0;
    float3 r = ws - _CaveTunP.xyz; float a = dot(r, _CaveTunD.xyz), e = dot(eye - _CaveTunP.xyz, _CaveTunD.xyz); float2 q = r.xz - _CaveTunD.xz * a; if (_CaveTunD.w > .5 && a < 0) { a = -a; e = -e; }
    float x = max(0, min(a - _CaveTunP.w, abs(a - e)) - _CaveTunK.x) / _CaveTunK.y; return (1 - exp(-x * x)) * saturate((4.6 - length(q)) * 1.6);
}
float3 CaveBeam(float3 eye, float3 v, float fog)
{
    if (_CaveTunC.r + _CaveTunC.g < .001 || fog < .01) return 0;
    float3 l = _CaveTunB.xyz - eye; float t = dot(l, v); if (t < 0) return 0;
    return _CaveTunC.rgb * (fog * pow(abs(1 - CaveTunnel(eye, _CaveTunB.xyz)), .35) / (1 + max(0, dot(l, l) - t * t) * .35));
}
float3 CaveAir(float3 col, float3 ws, float glow)
{
    float3 eye = GetCameraPositionWS(), d = ws - eye; float len = max(length(d), 1e-3), f = 1 - exp(-pow(abs(len * _CaveFog.a), 1.5));
    float tun = CaveTunnel(eye, ws); return lerp(lerp(col, _CaveFog.rgb, f), _CaveFog.rgb + float3(.020, .024, .024), tun) + CaveGlowOf(eye, d / len, len, (int)_CaveGlowN) * (glow * (1 - .85 * tun)) + CaveBeam(eye, d / len, tun);
}
// Uproszczone swiatlo lamp i latarki w punkcie (dla dymu i pylu)
float3 CaveLightAt(float3 p)
{
    float3 c = _CaveAmbTop.rgb + _CaveAmbLow.rgb;
    for (int i = 0; i < LAMPS; i++)
    {
        if (i >= (int)_CaveLampN) break;
        float3 q = p - _CaveLampP[i].xyz; float d2 = dot(q, q), r = _CaveLampC[i].w, k = saturate(1 - d2 * d2 / (r * r * r * r)); c += _CaveLampC[i].rgb * (k * k * 34 / (d2 + .8));
    }
    float3 h = p - _CaveHeadP.xyz; float hd = max(length(h), .2), a = saturate((dot(h / hd, _CaveHeadD.xyz) - _CaveHeadD.w) / (1 - _CaveHeadD.w)); return c + _CaveHeadC.rgb * (a * a / (hd * hd + 3));
}

// ---------- tekstura rzutowana z trzech stron ----------
TEXTURE2D(_Tex); SAMPLER(sampler_Tex); // RG = nachylenie, B = wypuklosc, A = plamy
float3 TriW(float3 n) { float3 w = pow(abs(n), 4); return w / (w.x + w.y + w.z); }
void Tri(float3 p, float3 w, out float3 slope, out float2 ha)
{
    half4 x = SAMPLE_TEXTURE2D(_Tex, sampler_Tex, p.zy), y = SAMPLE_TEXTURE2D(_Tex, sampler_Tex, p.xz + .37), z = SAMPLE_TEXTURE2D(_Tex, sampler_Tex, p.xy + .71);
    float2 a = x.xy * 2 - 1, b = y.xy * 2 - 1, c = z.xy * 2 - 1;
    slope = w.x * float3(0, a.y, a.x) + w.y * float3(b.x, 0, b.y) + w.z * float3(c.x, c.y, 0); ha = w.x * x.zw + w.y * y.zw + w.z * z.zw;
}
float Blots(float3 p, float3 w) { return SAMPLE_TEXTURE2D(_Tex, sampler_Tex, p.zy + .13).a * w.x + SAMPLE_TEXTURE2D(_Tex, sampler_Tex, p.xz + .59).a * w.y + SAMPLE_TEXTURE2D(_Tex, sampler_Tex, p.xy + .83).a * w.z; }
float3 Bend(float3 n, float3 slope, float k) { return normalize(n - (slope - n * dot(n, slope)) * k); }

// ---------- swiatlo URP + mgla ----------
half4 CaveShade(float3 ws, float4 cs, float3 n, half3 albedo, half metal, half smooth, half occ, half3 emission)
{
    InputData d = (InputData)0; d.positionWS = ws; d.positionCS = cs; d.normalWS = n; d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(ws); d.bakedGI = CaveAmbient(n); d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(cs); d.shadowMask = half4(1, 1, 1, 1);
    SurfaceData s = (SurfaceData)0; s.albedo = albedo; s.metallic = metal; s.smoothness = smooth; s.normalTS = half3(0, 0, 1); s.occlusion = occ; s.alpha = 1;
    float3 c = UniversalFragmentPBR(d, s).rgb; float fr = pow(1 - saturate(dot(n, d.viewDirectionWS)), 5); c += CaveAmbient(reflect(-d.viewDirectionWS, n)) * (smooth * smooth * occ * (.06 + fr)) * 1.5;
    // oswietlone rzeczy nie moga sie przepalac: rozblask maja tylko prawdziwe zrodla swiatla
    float top = max(c.r, max(c.g, c.b)); if (top > .5) c *= (.5 + .6 * (1 - exp(-(top - .5) / .9))) / top; c += emission;
    return half4(CaveAir(c, ws, 1), 1);
}
#endif
