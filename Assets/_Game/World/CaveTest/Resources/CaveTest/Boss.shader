// Pokoj pracodawcy: gladkie, ciemne i polerowane powierzchnie. Kolor, metal, polysk i swiecenie siedza w wierzcholkach (BossMesh.cs).
// _Mirror = 1 rysuje ten sam pokoj odbity w podlodze: swiatlo liczone jest wtedy dla prawdziwego miejsca nad podloga.
Shader "CaveTest/Boss"
{
    Properties
    {
        _FloorY ("Floor height", Float) = 0
        _Mirror ("Reflection", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #define BOSS_DATA CBUFFER_START(UnityPerMaterial) float _FloorY; float _Mirror; CBUFFER_END
        ENDHLSL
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
            #include "BossCommon.hlsl"
            BOSS_DATA
            struct VIn { float4 p : POSITION; float3 n : NORMAL; float4 c : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; float4 c : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            VOut Vert(VIn i) { VOut o = (VOut)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n); o.uv = i.uv; o.c = i.c; return o; }
            half4 Frag(VOut i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.n), c = i.c.rgb; float metal = i.c.a, glow = i.uv.x, smooth = i.uv.y;
                if (_Mirror > .5)
                {
                    float3 p = float3(i.ws.x, 2 * _FloorY - i.ws.y, i.ws.z), m = float3(n.x, -n.y, n.z);
                    return half4(CaveAir(c * (CaveAmbient(m) + BossLight(p, m)) + c * glow, i.ws, 0), 1);
                }
                float3 v = GetWorldSpaceNormalizeViewDir(i.ws); float3 e = BossShine(i.ws - float3(0, _FloorY, 0), n, v, c, smooth, metal) * saturate(1 - glow) + c * glow;
                return CaveShade(i.ws, i.cs, n, c, metal * .55, smooth * .85, 1, e);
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
            BOSS_DATA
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
            BOSS_DATA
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
            BOSS_DATA
            ENDHLSL
        }
    }
}
