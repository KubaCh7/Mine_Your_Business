#ifndef CAVETEST_COMMON
#define CAVETEST_COMMON
// Wspolne dla skaly, przedmiotow, wody i dymu: swiatlo otoczenia, mgla i poswiata lamp w zakurzonym powietrzu.
// Wartosci _Cave... ustawia Look.cs (Shader.SetGlobal...).
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#define _SPECULAR_SETUP 1 // CaveShadeOn sets by itself how strongly a surface shines
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
#include "CaveGrain.hlsl"
#include "CaveStyle.hlsl"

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

float _CaveStyle;               // 1 = the stylized look (CaveStyle.hlsl), 0 = the look from before
float _CaveBase;                // height of the ground the player walks on, follows slowly: colours go from violet below to warm above
half4 _CaveSky;                 // rgb = colour of the air high up (_CaveFog is the one low down), a = how strongly the lamps light the stylized look
float CaveUp(float y) { return smoothstep(-1.5, 6.5, y - _CaveBase); }

float _CaveDim;                 // how much darker than the lobby this place is (0 = lobby and scenes without a cave), set by Look.Apply

// Edge of sight: a wide, faint and cold halo around the beam of the helmet lamp. Floor edges, banks and cracks stay readable in the dark, and it fades out over some 15 m
half3 CaveRim(float3 ws, float3 n)
{
    if (_CaveDim <= 0 || _CaveHeadC.r + _CaveHeadC.g < .001) return 0;
    float3 h = ws - _CaveHeadP.xyz; float d = max(length(h), .01); h /= d;
    return (_CaveAmbTop.rgb * (_CaveStyle > .5 ? 1.7 : 5) + .035) * (_CaveDim * 2 * smoothstep(.30, .85, dot(h, _CaveHeadD.xyz)) * (.35 + .65 * saturate(dot(n, -h))) / (1 + d * d / 60));
}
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
    float tun = CaveTunnel(eye, ws);
    if (_CaveStyle > .5)
    {
        float g = 1 - exp(-pow(abs(len * _CaveFog.a), 1.4)); float3 air = lerp(_CaveFog.rgb, _CaveSky.rgb, smoothstep(-.25, .5, d.y / len));
        return lerp(lerp(col, air, g), _CaveFog.rgb + float3(.016, .012, .030), tun) + CaveSatur(CaveGlowOf(eye, d / len, len, (int)_CaveGlowN), 1.25) * (glow * 1.3 * (1 - .85 * tun)) + CaveBeam(eye, d / len, tun);
    }
    // depth: what stands further away is a little lighter and takes the colour of the shadows, and only the very end melts into the dark
    float far = saturate(len * _CaveFog.a * .55) * (1 - smoothstep(.86, 1, f)); float3 veil = _CaveFog.rgb * (1 + 1.6 * far) + _CaveAmbTop.rgb * (.10 * far);
    return lerp(lerp(col, veil, f), _CaveFog.rgb + float3(.020, .024, .024), tun) + CaveGlowOf(eye, d / len, len, (int)_CaveGlowN) * (glow * (1 - .85 * tun)) + CaveBeam(eye, d / len, tun);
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

// ---------- malowana powierzchnia ----------
TEXTURE2D(_CaveGrain); SAMPLER(sampler_CaveGrain);
// size = how many times the picture repeats in a metre. p has to stick to the thing (object space for everything that moves)
float4 CaveGrainAt(float3 p, float3 n, float size)
{
    float2 o = CavePlane(0, n); return SAMPLE_TEXTURE2D_GRAD(_CaveGrain, sampler_CaveGrain, CavePlane(p, n) * size, (CavePlane(ddx(p), n) - o) * size, (CavePlane(ddy(p), n) - o) * size);
}
// Size of the object along its own axes, so that the grain is equally fine on a big and on a small copy
float3 CaveSize() { return float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21), length(UNITY_MATRIX_M._m02_m12_m22)); }

// ---------- the stylized look ----------
// Edges out of the depth and normals that URP draws for the corner shade anyway: > 0 on an edge that sticks out, < 0 in a crease
float CaveEdge(float3 ws, float4 cs)
{
#if defined(_SCREEN_SPACE_OCCLUSION) && !defined(_SURFACE_TYPE_TRANSPARENT)
    // which way the picture is stored differs between cameras, so the direction of a pixel step is measured
    float3 q = mul((float3x3)UNITY_MATRIX_V, ws - _WorldSpaceCameraPos); float2 t = q.xy / max(1e-4, -q.z); float2 way = float2(ddx(t.x) < 0 ? -1 : 1, ddy(t.y) < 0 ? -1 : 1);
    float w = cs.w; if (_CaveLow > .5 || w > 26) return 0;
    int s = (int)clamp(round(_ScaledScreenParams.y * .0065 / max(w, .5)), 1, 3); int2 p = (int2)cs.xy, a = p + int2(s, 0), b = p - int2(s, 0), c = p + int2(0, s), d = p - int2(0, s);
    float4 z = float4(LinearEyeDepth(LoadSceneDepth(a), _ZBufferParams), LinearEyeDepth(LoadSceneDepth(b), _ZBufferParams), LinearEyeDepth(LoadSceneDepth(c), _ZBufferParams), LinearEyeDepth(LoadSceneDepth(d), _ZBufferParams));
    float gap = max(abs(z.x + z.y - 2 * w), abs(z.z + z.w - 2 * w)); if (gap > w * .10) return 0;
    // the stronger of across and up, not their sum: a corner of two soft edges would otherwise shine as a dot
    float2 g = float2(dot(LoadSceneNormals(a) - LoadSceneNormals(b), UNITY_MATRIX_V[0].xyz) * way.x, dot(LoadSceneNormals(c) - LoadSceneNormals(d), UNITY_MATRIX_V[1].xyz) * way.y);
    float e = abs(g.x) > abs(g.y) ? g.x : g.y;
    e = clamp(e, -1, 1) * smoothstep(.10, .02, gap / w) * smoothstep(26, 8, w); return e * smoothstep(.36, .80, abs(e));
#else
    return 0;
#endif
}
static float CaveWet = .10;      // how brightly a lamp mirrors in something that is not metal. Water and puddles raise it before they are shaded
void CaveStepLight(Light l, float3 n, float3 v, float3 c, float size, float shine, float metal, inout float3 sum)
{
    // right at a lamp the light grows slower than in nature, otherwise every wall beside one turns white
    float3 r = CaveSatur(l.color, 1.15) * (l.distanceAttenuation / (1 + .9 * l.distanceAttenuation)); float nd = dot(n, l.direction), p = pow(saturate(dot(n, normalize(l.direction + v))), size);
    sum += r * (c * (CaveSteps(nd) * l.shadowAttenuation + .05) + lerp(CaveWet, c * 1.6 + .1, metal) * (l.shadowAttenuation * step(0, nd) * smoothstep(.35, .60, p) * shine));
}
// c = colour already painted with CavePaint
half4 CaveShadeNew(float3 ws, float4 cs, float3 n, float3 c, float metal, float smooth, float occ, float3 emission)
{
    InputData inputData = (InputData)0; inputData.positionWS = ws; inputData.positionCS = cs; inputData.normalWS = n; inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(ws); inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(cs); inputData.shadowMask = half4(1, 1, 1, 1);
    float3 v = inputData.viewDirectionWS, sum = 0; float size = lerp(12, 160, smooth), shine = smoothstep(.30, .62, smooth + metal * .35), edge = CaveEdge(ws, cs);
    CaveStepLight(GetMainLight(), n, v, c, size, shine, metal, sum);
#if defined(_ADDITIONAL_LIGHTS)
    uint count = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(count)
        CaveStepLight(GetAdditionalLight(lightIndex, ws, inputData.shadowMask), n, v, c, size, shine, metal, sum);
    LIGHT_LOOP_END
#endif
    sum = sum * _CaveSky.a + (CaveAmbient(n) + CaveRim(ws, n)) * c * occ;
    float f = pow(1 - saturate(dot(n, v)), 3); sum += (_CaveAmbTop.rgb * 1.1 + float3(.002, .006, .010)) * (f * (.35 + .65 * saturate(n.y * .5 + .5)) * occ) * (.5 + c);
    sum *= 1 + max(edge, 0) * .85 - max(-edge, 0) * .40; sum += max(edge, 0) * _CaveAmbTop.rgb * .10;
    sum *= lerp(float3(.33, .22, .50), 1, GetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV).indirectAmbientOcclusion);
    // lit things stay below real sources of light and never run into plain yellow or white: strong light is rolled off softly and bleaches the colour a little
    float top = max(sum.r, max(sum.g, sum.b)); if (top > .5) { sum *= (.5 + .4 * (1 - exp(-(top - .5) / .7))) / top; sum = CaveSatur(sum, 1 - .22 * smoothstep(.5, 1.8, top)); }
    return half4(CaveAir(sum + emission, ws, 1), 1);
}

// ---------- swiatlo URP + mgla ----------
// gloss = 0 chalk-dry, 1 ordinary shine; tooth = grain of the surface (-1..1) on which the light breaks; chalk = how strongly; film = how much strong light bleaches the colour
half4 CaveShadeOn(float3 ws, float4 cs, float3 n, half3 albedo, half metal, half smooth, half occ, half3 emission, half gloss, half tooth, half chalk, half film)
{
    // surfaces without their own painted version (water, dust, the office of the boss) only get stronger colours and the new light
    if (_CaveStyle > .5) return CaveShadeNew(ws, cs, n, CaveSatur(albedo, 1.2), metal, smooth, occ, emission);
    InputData d = (InputData)0; d.positionWS = ws; d.positionCS = cs; d.normalWS = n; d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(ws); d.bakedGI = CaveAmbient(n) + CaveRim(ws, n); d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(cs); d.shadowMask = half4(1, 1, 1, 1);
    SurfaceData s = (SurfaceData)0; s.specular = lerp(.04 * gloss, albedo, metal); s.albedo = albedo * (.96 * (1 - metal) / max(.02, 1 - max(s.specular.r, max(s.specular.g, s.specular.b)))); s.smoothness = smooth; s.normalTS = half3(0, 0, 1); s.occlusion = occ; s.alpha = 1;
    float3 c = UniversalFragmentPBR(d, s).rgb; float fr = pow(1 - saturate(dot(n, d.viewDirectionWS)), 5); c += CaveAmbient(reflect(-d.viewDirectionWS, n)) * (smooth * smooth * occ * (.06 + fr)) * 1.5 * gloss;
    c *= CaveChalk(dot(c, float3(.30, .59, .11)), tooth, chalk); c = lerp(c, CaveFilm(c), film);
    // oswietlone rzeczy nie moga sie przepalac: rozblask maja tylko prawdziwe zrodla swiatla
    float top = max(c.r, max(c.g, c.b)); if (top > .5) c *= (.5 + (.6 - .45 * _CaveDim) * (1 - exp(-(top - .5) / .9))) / top; c += emission;
    return half4(CaveAir(c, ws, 1), 1);
}
half4 CaveShade(float3 ws, float4 cs, float3 n, half3 albedo, half metal, half smooth, half occ, half3 emission) { return CaveShadeOn(ws, cs, n, albedo, metal, smooth, occ, emission, 1, 0, 0, 1); }
#endif
