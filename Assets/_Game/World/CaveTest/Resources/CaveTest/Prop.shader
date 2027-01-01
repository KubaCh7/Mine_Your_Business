// Przedmioty: kolor z palety, a na nim rdza, rysy, kurz i cien w zakamarkach. Tez bez rozkladania UV.
Shader "CaveTest/Prop"
{
    Properties
    {
        _Pal ("Colours", 2D) = "white" {}
        _Emi ("Light", 2D) = "black" {}
        _Mg ("Metal, kind, -, smooth", 2D) = "black" {}
        _Glow ("Light strength", Float) = 1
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
            #include "CaveGem.hlsl"
            CBUFFER_START(UnityPerMaterial) float _Glow; CBUFFER_END
            TEXTURE2D(_Pal); SAMPLER(sampler_Pal); TEXTURE2D(_Emi); SAMPLER(sampler_Emi); TEXTURE2D(_Mg); SAMPLER(sampler_Mg);
            struct VIn { float4 p : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; float3 os : TEXCOORD3; float3 on : TEXCOORD4; nointerpolation float k : TEXCOORD5; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            VOut Vert(VIn i) { VOut o = (VOut)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n); o.uv = i.uv; o.os = i.p.xyz * CaveSize(); o.on = i.n; o.k = CaveFacet(i.n); return o; }
            // brud liczony z polozenia na przedmiocie, wiec nie plywa, gdy cos spada albo jedzie
            float H3(float3 p) { p = frac(p * .3183099 + float3(.71, .113, .419)); p *= 17; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float Nz(float3 p) { float3 b = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(lerp(H3(b), H3(b + float3(1, 0, 0)), f.x), lerp(H3(b + float3(0, 1, 0)), H3(b + float3(1, 1, 0)), f.x), f.y), lerp(lerp(H3(b + float3(0, 0, 1)), H3(b + float3(1, 0, 1)), f.x), lerp(H3(b + float3(0, 1, 1)), H3(b + float3(1, 1, 1)), f.x), f.y), f.z); }
            half4 Frag(VOut i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 pu = float2(i.uv.x, .5); half3 c = SAMPLE_TEXTURE2D(_Pal, sampler_Pal, pu).rgb, e = SAMPLE_TEXTURE2D(_Emi, sampler_Emi, pu).rgb; half4 mg = SAMPLE_TEXTURE2D(_Mg, sampler_Mg, pu); float ao = i.uv.y, soft = step(.17, mg.g); float3 n = normalize(i.n), v = GetWorldSpaceNormalizeViewDir(i.ws);
                // czysty kolor: ciemniej przy ziemi i w zakamarkach, kazdy egzemplarz ma troche inny odcien
                float own = frac(sin(dot(float3(UNITY_MATRIX_M[0].w, UNITY_MATRIX_M[1].w, UNITY_MATRIX_M[2].w), float3(12.99, 78.23, 37.72))) * 43758.5), low = saturate((i.ws.y - UNITY_MATRIX_M[1].w) * .9);
                c *= lerp(1, (.88 + .22 * own) * lerp(.72, 1.06, low), soft) * lerp(.30, 1.05, ao); c = lerp(c, _CaveDust.rgb, smoothstep(.72, .84, i.n.y) * soft * .22);
                if (_CaveStyle > .5)
                {
                    // one clean colour per facet. In the mines some facets of old metal are rusty as a whole instead of in spots
                    half3 q = SAMPLE_TEXTURE2D(_Pal, sampler_Pal, pu).rgb; float2 f = frac(float2(own * 7.3 + i.k, own * 3.1 + i.k * 5.7)), m2 = float2(mg.r, mg.a); float lit = saturate(max(e.r, max(e.g, e.b)) * 4);
                    if (_CaveDirt > .5 && mg.b > .1) { if (mg.b < .45) { float ru = step(.52, f.x); q = lerp(q, lerp(half3(.20, .075, .030), half3(.095, .040, .024), f.y), ru * .85); m2 *= 1 - ru; } else q *= .62 + .36 * f.x; }
                    q *= lerp(1, (.90 + .20 * own) * lerp(.80, 1.05, low), soft); q = CavePaint(q, i.k, CaveUp(i.ws.y), ao, .8);
                    float damp = _CaveWater > -900 ? smoothstep(.5, 0, i.ws.y - _CaveWater) : 0; q *= lerp(1, .62, damp);
                    return CaveShadeNew(i.ws, i.cs, n, q * (1 - lit * .5), m2.x, lerp(m2.y, .7, damp), 1, CaveSatur(e, 1.2) * (_Glow * 1.35 * lerp(.45, 1.1, saturate(dot(n, v))) * lerp(.35, 1, ao)));
                }
                float rough = mg.a * .8, met = mg.r * .6;
                // farba kladziona pedzlem: te same plamy i rysy co na skale, tylko drobniejsze i slabsze. To, co swieci, zostaje czyste
                float3 gn = normalize(i.on); float4 g = CaveGrainAt(i.os + own * 3, gn, 1.1), b = CaveGrainAt(i.os + own * 3, gn, .30); float paint = 1 - saturate(max(e.r, max(e.g, e.b)) * 4);
                c *= lerp(1, CaveStone(g, b, 1), paint * .85); rough *= lerp(.50, 1, saturate(met * 2)) * (.55 + .9 * b.a); float shine = lerp(.45, 1, saturate(met * 2));
                if (_CaveDirt > .5 && mg.b > .1)
                {
                    float3 q = i.os / CaveSize() + own * 7; float away = length(i.ws - GetCameraPositionWS()); float big = Nz(q * 2.3), mid = Nz(q * 7.1 + 3.7), run = Nz(float3(q.x * 13, q.y * 1.3, q.z * 13)); float pat = big * .6 + mid * .4;
                    if (mg.b < .45) // metal i farba: rdza w plamach, zacieki w dol, starta farba, tlusty brud
                    {
                        float fine = .5; [branch] if (_CaveLow < .5 || away < 25) fine = Nz(q * 29); // dalej ziarno jest mniejsze niz piksel
                        float ru = smoothstep(.47, .70, pat + (run - .5) * .26 + (fine - .5) * .22 + (1 - ao) * .3), core = smoothstep(.58, .74, pat + (fine - .5) * .2); half3 rc = lerp(half3(.150, .058, .026), half3(.062, .028, .018), core);
                        c = lerp(c * lerp(.72, 1.08, run), rc * lerp(.6, 1.05, ao), ru * .92); c *= lerp(1, .5, smoothstep(.60, .78, run) * (1 - ru)); rough = lerp(rough, .08, ru); met *= 1 - ru;
                    }
                    else if (mg.b < .8) // drewno: sloje, ciemne plamy wilgoci, sadza
                    {
                        float gr = .5; [branch] if (_CaveLow < .5 || away < 35) gr = Nz(q * 21); c *= lerp(.62, .92, gr) * lerp(.40, 1, smoothstep(.34, .62, pat)); c = lerp(c, dot(c, half3(.3, .5, .2)) * half3(1.02, .98, .92), smoothstep(.45, .8, mid) * .45); rough *= .5;
                    }
                    else c *= lerp(.62, 1.08, pat * .7 + mid * .3); // liny, liscie, kapelusze: lekkie przybrudzenie
                }
                float wet = _CaveWater > -900 ? smoothstep(.5, 0, i.ws.y - _CaveWater) : 0; c *= lerp(1, .62, wet);
                return CaveShadeOn(i.ws, i.cs, n, c, met, lerp(rough, .7, wet), ao, e * (_Glow * lerp(.45, 1.1, saturate(dot(n, v))) * lerp(.35, 1, ao)), max(shine, wet), CaveTooth(g, b) * .8, .34 * paint, 1);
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
            CBUFFER_START(UnityPerMaterial) float _Glow; CBUFFER_END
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
            CBUFFER_START(UnityPerMaterial) float _Glow; CBUFFER_END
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
            CBUFFER_START(UnityPerMaterial) float _Glow; CBUFFER_END
            ENDHLSL
        }
    }
}
