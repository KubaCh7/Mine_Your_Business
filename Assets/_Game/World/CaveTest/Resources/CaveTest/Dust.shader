// Wystajace ziarenka pylu wokol gracza. Male z daleka i wdeptane w slady.
Shader "CaveTest/Dust"
{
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
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #define _ENVIRONMENTREFLECTIONS_OFF 1
            #include "CaveCommon.hlsl"
            #include "CaveDust.hlsl"
            float4 _DustNear; // xyz gracz, w = zasieg ziarenek
            struct VIn { float4 p : POSITION; float3 n : NORMAL; float4 c : TEXCOORD0; };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float tone : TEXCOORD2; };
            VOut Vert(VIn i)
            {
                VOut o; float k = saturate((_DustNear.w - distance(i.c.xyz, _DustNear.xyz)) / (_DustNear.w * .35)); k *= 1 - .85 * saturate(DustPress(i.c.xz, i.c.y) * 1.5);
                o.ws = i.c.xyz + i.p.xyz * k; o.cs = TransformWorldToHClip(o.ws); o.n = i.n; o.tone = i.c.w; return o;
            }
            half4 Frag(VOut i) : SV_Target { return CaveShadeOn(i.ws, i.cs, normalize(i.n), _DustCol.rgb * i.tone, 0, .04, .9, 0, 0, 0, 0, 1); }
            ENDHLSL
        }
    }
}
