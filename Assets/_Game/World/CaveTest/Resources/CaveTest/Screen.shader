// Ekran kineskopu: obraz z kodu (Screens.cs), linie, poswiata luminoforu, ciemniejsze rogi i odblask na wypuklej szybie.
Shader "CaveTest/Screen"
{
    Properties
    {
        _Tex ("Picture", 2D) = "black" {}
        _Power ("Brightness", Float) = 1.7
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
            #include "CaveCommon.hlsl"
            CBUFFER_START(UnityPerMaterial) float _Power; CBUFFER_END
            // _Tex jest zadeklarowane w CaveCommon
            struct VIn { float4 p : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            VOut Vert(VIn i) { VOut o = (VOut)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n); o.uv = i.uv; return o; }
            half4 Frag(VOut i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.uv, q = uv * 2 - 1; float px = length(fwidth(uv)) * 144;
                float3 c = SAMPLE_TEXTURE2D(_Tex, sampler_Tex, uv).rgb;
                // rozmyta poswiata wokol jasnych znakow
                float3 g = 0; for (int k = 0; k < 6; k++) { float a = k * 1.047; g += SAMPLE_TEXTURE2D(_Tex, sampler_Tex, uv + float2(cos(a) * .012, sin(a) * .016)).rgb; } c += g * .055;
                // linie obrazu znikaja z daleka, zeby nie migotaly; wolny jasny pas idacy po ekranie
                float ln = .5 + .5 * cos(uv.y * 144 * 6.2832); c *= lerp(1, .72 + .36 * ln, saturate(1.1 - px)); float roll = frac(uv.y + _Time.y * .11); c *= 1 + .10 * smoothstep(.9, 1, roll);
                float vig = saturate(1 - pow(abs(q.x), 6) * .55 - pow(abs(q.y), 6) * .55); c = (c + float3(.010, .014, .013)) * vig * _Power;
                // szyba: odblask lampy u gory i jasny brzeg pod katem
                float3 v = GetWorldSpaceNormalizeViewDir(i.ws), n = normalize(i.n); float f = pow(1 - saturate(dot(n, v)), 4); float sh = smoothstep(.10, 0, abs(q.x * .55 + q.y - .95)) * step(q.x, .35) * .035; c += f * float3(.10, .11, .10) + sh;
                return half4(CaveAir(c, i.ws, 0), 1);
            }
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
            CBUFFER_START(UnityPerMaterial) float _Power; CBUFFER_END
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
            CBUFFER_START(UnityPerMaterial) float _Power; CBUFFER_END
            ENDHLSL
        }
    }
}
