// Skala jaskini w stylu low-poly: kazda scianka ma jeden czysty kolor (z siatki), jasniejsza krawedz i miekkie przejscie.
// Powierzchnia jest malowana i sucha jak kreda (CaveGrain.hlsl). Wilgoc i kaluze zostaja gladkie, zeby odbijaly swiatlo.
Shader "CaveTest/Rock"
{
    Properties
    {
        _Tex ("Puddle mask (A)", 2D) = "gray" {}
        _C0 ("Light rock", Color) = (.42,.34,.28,1)
        _C1 ("Dark rock", Color) = (.22,.18,.16,1)
        _C2 ("Layers", Color) = (.48,.29,.18,1)
        _C3 ("Floor dust", Color) = (.42,.35,.27,1)
        _C4 ("Moss or patina", Color) = (.25,.36,.31,1)
        _Loose ("Loose stone", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #define _ENVIRONMENTREFLECTIONS_OFF 1
            #include "CaveCommon.hlsl"
            #include "CaveDust.hlsl"
            #include "CaveGem.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _C0, _C1, _C2, _C3, _C4; float _Loose; CBUFFER_END
            struct VIn { float4 p : POSITION; float3 n : NORMAL; float4 uv : TEXCOORD0; half4 c : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float4 uv : TEXCOORD2; half4 c : TEXCOORD3; nointerpolation float k : TEXCOORD4; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            VOut Vert(VIn i) { VOut o = (VOut)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n); o.uv = i.uv; o.k = CaveFacet(i.n); if (_Loose > .5) o.uv.z *= length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x)); o.c = half4(pow(abs(i.c.rgb), 2.2), i.c.a); return o; }
            // slabe sciany do wysadzenia (najblizsze dwie): srodek i promien, kierunek w glab skaly
            float4 _CaveCrackP[2], _CaveCrackD[2];
            float2 H2(float2 p) { float3 a = frac(p.xyx * float3(.1031, .1030, .0973)); a += dot(a, a.yzx + 33.33); return frac((a.xx + a.yz) * a.zy); }
            // popekana plyta: x = odleglosc od szczeliny, y = jak szeroka jest ta szczelina, zw = losowe przechylenie kawalka
            float4 Shards(float2 x)
            {
                float2 n = floor(x), f = x - n, mg = 0, mr = 0, me = 0; float md = 9, e = 9;
                for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) { float2 g = float2(i, j), r = g + H2(n + g) * .9 - f; float d = dot(r, r); if (d < md) { md = d; mr = r; mg = g; } }
                for (int k = -2; k <= 2; k++) for (int l = -2; l <= 2; l++) { float2 g = mg + float2(l, k), r = g + H2(n + g) * .9 - f, q = r - mr; float a = dot(q, q) > 1e-5 ? dot(.5 * (mr + r), normalize(q)) : 9; if (a < e) { e = a; me = mg + g; } }
                return float4(e, H2(n * 2 + me + 31.7).x, H2(n + mg + 5.3) - .5);
            }
            half4 Frag(VOut i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 P = i.ws, sn = normalize(i.n), N = sn; float ao = i.uv.x, edge = i.uv.z, hi = saturate(i.uv.w), lo = saturate(-i.uv.w), px = length(fwidth(P)); half3 c = i.c.rgb; float we = i.c.a;
                if (_Loose > .5)
                {
                    // glazy, kolce i stalaktyty: odcien scianki siedzi w uv.y, kazdy egzemplarz jest troche inny
                    float t = i.uv.y, own = frac(sin(dot(float3(UNITY_MATRIX_M[0].w, UNITY_MATRIX_M[1].w, UNITY_MATRIX_M[2].w), float3(12.99, 78.23, 37.72))) * 43758.5);
                    c = lerp(_C1.rgb, _C0.rgb, saturate(t * .75 + own * .4)); c = lerp(c, _C2.rgb, step(.84, t) * .6); c = lerp(c, _C3.rgb, smoothstep(.70, .80, N.y) * .6); c *= .80 + .36 * frac(t * 5.3 + own); we = .15;
                }
                // farba: katowe plamy, drobne ziarno, rysy i duze zacieki. Luzne kamienie maja ja we wlasnym ukladzie, zeby nie plywala w locie
                float3 gp = P, gn = sn; if (_Loose > .5) { gp = TransformWorldToObject(P) * CaveSize(); gn = TransformWorldToObjectDir(sn); }
                float4 g = .5, b = CaveGrainAt(gp, gn, _CaveStyle > .5 ? .06 : .105);
                if (_CaveStyle > .5)
                {
                    // layers of stone, a floor in the colour of dust, moss in clean patches, light outer edges
                    float up = smoothstep(.72, .80, sn.y), lum = dot(c, half3(.30, .59, .11)), ew = max(.055, px * 1.2);
                    if (_Loose < .5) { c *= 1 + CaveBands(P) * .30 * (1 - up); c = lerp(c, lerp(c, _C3.rgb * (.5 + .9 * lum), .62) * 1.15, up * .85); }
                    if (_Loose < .5 && i.uv.y > 1.5) c = lerp(c, CaveSatur(_C4.rgb, .78) * (.36 + .38 * i.k), smoothstep(.50, .53, min(i.uv.y - 2, .73) + (b.a - .5) * .9 + (sn.y - .4) * .18) * .9);
                    c = CavePaint(c, i.k, CaveUp(P.y), ao, 1); c *= 1 + hi * (1 - smoothstep(ew * .6, ew, edge)) * .55; c *= 1 - lo * (1 - smoothstep(0, .35, edge)) * .35;
                }
                else
                {
                    // mech albo nalot: uv.y = 2 + ile go chce to miejsce (mniej niz 1.5 = siatka go nie podaje). Plamy przechodza przez krawedzie scianek
                    // Blisko lampy mech jest ciemniejszy i nierowny, a gorna granica zostawia laty golego kamienia: inaczej sciana zlewa sie w jedna jasna plame
                    if (_Loose < .5 && i.uv.y > 1.5) { half ml = dot(c, half3(.30, .59, .11));
                        c = lerp(c, _C4.rgb * lerp((.18 + 1.2 * min(ml, .12)) * (.86 + .28 * g.r), .55 + 5 * ml, smoothstep(3, 11, distance(P, _WorldSpaceCameraPos))), CaveMoss(min(i.uv.y - 2, .73), g, b) * .8); }
                    g = CaveGrainAt(gp, gn, .42); c *= CaveStone(g, b, 1); float chipped = CaveChip(g, b);
                    // krawedzie: jasne i starte na zewnatrz (nierowno, ziarno je wyszczerbia), ciemne w szczelinach
                    float w = max(.034, px * 1.3), rim = (1 - smoothstep(w * .3, w, edge)) * saturate(.05 / px), soft = 1 - smoothstep(0, .9, edge); c *= 1 + hi * (rim * 1.15 * chipped + soft * (.10 + .30 * chipped)); c *= 1 - lo * (rim * .45 + soft * .50);
                    c *= lerp(.30, 1.06, ao);
                }
                // slabe sciany: peknieta plyta
                float gap = 0; float3 tilt = 0;
                for (int k = 0; k < 2; k++)
                {
                    float3 q = P - _CaveCrackP[k].xyz, D = _CaveCrackD[k].xyz; float R = _CaveCrackP[k].w, near = 1 - length(q * float3(1, .9, 1)) / max(R, .01), face = smoothstep(.15, .45, abs(dot(sn, D))); if (near <= 0 || face <= 0 || _Loose > .5) continue;
                    float3 side = float3(-D.z, 0, D.x); float2 u = float2(dot(q, side), q.y); near *= face; float4 s = Shards(u * 1.45 + _CaveCrackD[k].w); float wd = lerp(-.05, .11, sqrt(near)) * (s.y * 1.5 + .12) - (s.y < .22 ? .05 : 0), pw = px * 1.6, cut = wd > .002 ? smoothstep(wd + pw, wd * .5 - pw * .5, s.x) * saturate(wd / pw * 1.5) : 0, chip = wd > .002 ? smoothstep(wd * 2.2 + .03, wd, s.x) * near : 0;
                    c = lerp(c, _C3.rgb * ao, near * .5) * (1 + s.z * near * 1.1 + chip * .8) * lerp(1, .03, cut); gap = max(gap, cut); tilt += (side * s.z + float3(0, s.w, 0)) * near * 1.5;
                }
                // wilgoc: kaluze w plaskich miejscach i mokry pas nad woda
                float line_ = _CaveWater > -900 ? smoothstep(1.1, 0, P.y - _CaveWater) : 0, pud = _Loose > .5 ? 0 : smoothstep(.965, .99, sn.y) * smoothstep(.98 - we * .40, 1.0 - we * .40, SAMPLE_TEXTURE2D(_Tex, sampler_Tex, P.xz * .061 + .2).a); float wet = max(line_, saturate((we * .5 - .12) * 2.6 * b.a));
                c *= lerp(1, .70, line_) * lerp(1, .42, pud); float sm = lerp(lerp(.04, .52, wet), .96, pud); N = normalize(lerp(N + tilt, float3(0, 1, 0), pud * .97));
                if (_CaveStyle > .5)
                {
                    if (_Loose < .5) CavePrints(P, sn, (1 - pud) * (1 - line_), c, N);
                    CaveWet = lerp(.10, .35, pud); return CaveShadeNew(P, i.cs, N, c, 0, max(sm, .12), 1 - gap * .8, 0);
                }
                // pyl lezy na plaskiej ziemi; na luznych glazach tylko przyciemnia gore
                if (_Loose < .5) CaveDustOn(P, sn, (1 - pud) * (1 - line_), dot(i.c.rgb, half3(.30, .59, .11)), ao, c, N, sm); else if (_DustCol.a > 0) c = lerp(c, _DustCol.rgb * lerp(.30, 1.06, ao), smoothstep(.70, .80, sn.y) * .6);
                // sciany lapia swiatlo troche bardziej miekko, zeby sasiednie scianki nie odcinaly sie jak osobne trojkaty
                N = normalize(N + GetWorldSpaceNormalizeViewDir(P) * (.30 * (1 - smoothstep(.70, .86, sn.y))));
                return CaveShadeOn(P, i.cs, N, c, 0, sm, lerp(.45, 1, ao) * (1 - gap * .8), 0, smoothstep(.05, .35, sm), CaveTooth(g, b) * (1 - pud), .42 * (1 - pud), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back
            HLSLPROGRAM
            #pragma vertex PassVert
            #pragma fragment PassFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #define CAVE_SHADOW 1
            #include "CavePasses.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _C0, _C1, _C2, _C3, _C4; float _Loose; CBUFFER_END
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex PassVert
            #pragma fragment PassFrag
            #include "CavePasses.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _C0, _C1, _C2, _C3, _C4; float _Loose; CBUFFER_END
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex PassVert
            #pragma fragment PassFrag
            #include "CavePasses.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _C0, _C1, _C2, _C3, _C4; float _Loose; CBUFFER_END
            ENDHLSL
        }
    }
}
