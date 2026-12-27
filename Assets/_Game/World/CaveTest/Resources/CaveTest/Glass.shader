// Brudna szyba: lekko zabarwiona, widac przez nia wnetrze, a pod katem lapie swiatlo lamp.
Shader "CaveTest/Glass"
{
    Properties
    {
        _Pal ("Colours", 2D) = "white" {}
        _Emi ("Light", 2D) = "black" {}
        _Dirt ("Opacity", Float) = .30
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "CaveCommon.hlsl"
            CBUFFER_START(UnityPerMaterial) float _Dirt; CBUFFER_END
            TEXTURE2D(_Pal); SAMPLER(sampler_Pal); TEXTURE2D(_Emi); SAMPLER(sampler_Emi);
            struct VIn { float4 p : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; float3 l : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            VOut Vert(VIn i) { VOut o = (VOut)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n); o.uv = i.uv; o.l = CaveLightAt(o.ws); return o; }
            half4 Frag(VOut i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 pu = float2(i.uv.x, .5); float3 c = SAMPLE_TEXTURE2D(_Pal, sampler_Pal, pu).rgb, e = SAMPLE_TEXTURE2D(_Emi, sampler_Emi, pu).rgb; float f = pow(1 - abs(dot(normalize(i.n), GetWorldSpaceNormalizeViewDir(i.ws))), 3);
                float3 q = c * i.l * .55 + i.l * f * .30 + e; return half4(CaveAir(q, i.ws, 0), saturate(_Dirt + f * .45));
            }
            ENDHLSL
        }
    }
}
