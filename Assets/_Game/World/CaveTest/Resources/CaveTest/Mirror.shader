// Szyba lustra: gotowe odbicie z Mirrors.cs, lekko chlodne, z ciemniejszym brzegiem i smugami.
Shader "CaveTest/Mirror"
{
    Properties
    {
        _Tex ("Reflection", 2D) = "black" {}
        _Show ("Reflection strength", Range(0, 1)) = 1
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
            CBUFFER_START(UnityPerMaterial) float _Show; CBUFFER_END
            // _Tex jest zadeklarowane w CaveCommon
            struct VIn { float4 p : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            VOut Vert(VIn i) { VOut o = (VOut)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n); o.uv = i.uv; return o; }
            half4 Frag(VOut i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.uv, q = abs(uv * 2 - 1);
                // _Tex ma gotowy obraz; bez niego (daleko) zostaje ciemna szyba
                float3 c = SAMPLE_TEXTURE2D(_Tex, sampler_Tex, uv).rgb * float3(.90, .95, .93) * _Show + float3(.012, .016, .017);
                float edge = max(smoothstep(.93, .97, q.x), smoothstep(.965, .985, q.y)); c = lerp(c, c * 1.25 + .012, edge); c *= 1 - .35 * smoothstep(.985, 1, max(q.x, q.y));
                return half4(c, 1);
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
            CBUFFER_START(UnityPerMaterial) float _Show; CBUFFER_END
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
            CBUFFER_START(UnityPerMaterial) float _Show; CBUFFER_END
            ENDHLSL
        }
    }
}
