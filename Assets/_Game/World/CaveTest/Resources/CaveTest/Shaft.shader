// Snop swiatla z gory: dodaje sie do obrazu, znika na brzegach, przy ziemi i z bliska. Bez tekstur.
Shader "CaveTest/Shaft"
{
    Properties
    {
        _Color ("Color", Color) = (1,.9,.7,1)
        _Power ("Strength", Float) = .16
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "CaveCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _Color; float _Power; CBUFFER_END
            struct VIn { float4 p : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; };
            VOut Vert(VIn i) { VOut o = (VOut)0; o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n); o.uv = i.uv; return o; }
            half4 Frag(VOut i) : SV_Target
            {
                float3 v = GetWorldSpaceNormalizeViewDir(i.ws); float side = abs(dot(normalize(i.n.xz), normalize(v.xz + 1e-5))), len = length(i.ws - GetCameraPositionWS()); float gap = max(0, LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.cs)), _ZBufferParams) - i.cs.w);
                float ray = .75 + .25 * sin(i.uv.x * 44 + _Time.y * .25) * sin(i.uv.x * 17 - _Time.y * .16), a = side * side * side * smoothstep(1, .55, i.uv.y) * smoothstep(0, .06, i.uv.y) * saturate(gap * .35) * saturate(len * .12) * exp(-len * _CaveFog.a * .5) * ray;
                return half4(_Color.rgb * (_Power * a), 0);
            }
            ENDHLSL
        }
    }
}
