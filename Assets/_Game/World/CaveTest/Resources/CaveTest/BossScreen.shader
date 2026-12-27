// Swiecacy panel w pokoju pracodawcy: ostre piksele, obraz dodawany do tla (czern = przezroczyste).
Shader "CaveTest/BossScreen"
{
    Properties
    {
        _Tex ("Picture", 2D) = "black" {}
        _Power ("Brightness", Float) = 1.5
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "CaveCommon.hlsl"
            CBUFFER_START(UnityPerMaterial) float4 _Tex_TexelSize; float _Power; CBUFFER_END
            // _Tex jest zadeklarowane w CaveCommon
            struct VIn { float4 p : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float2 uv : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            VOut Vert(VIn i) { VOut o = (VOut)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.uv = i.uv; return o; }
            half4 Frag(VOut i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 px = i.uv * _Tex_TexelSize.zw - .5, w = max(fwidth(px), 1e-4), k = saturate((frac(px) - .5) / w + .5); float3 c = SAMPLE_TEXTURE2D(_Tex, sampler_Tex, (floor(px) + .5 + k) * _Tex_TexelSize.xy).rgb;
                float len = length(i.ws - GetCameraPositionWS()); return half4(c * _Power * exp(-pow(abs(len * _CaveFog.a), 1.5)), 1);
            }
            ENDHLSL
        }
    }
}
