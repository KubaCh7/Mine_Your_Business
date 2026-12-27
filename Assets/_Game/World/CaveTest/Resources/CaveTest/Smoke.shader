// Kurz, para, mgla przy ziemi i zarodniki: miekkie przy scianach, podswietlane przez lampy i latarke.
Shader "CaveTest/Smoke"
{
    Properties
    {
        _Tex ("Rock texture (A blots)", 2D) = "gray" {}
        _Self ("Own light", Range(0,1)) = 0
        _Rag ("Ragged", Range(0,1)) = 1
        _Soft ("Softness", Float) = .8
        _Gain ("Gain", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Smoke"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "CaveCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial) float _Self, _Rag, _Soft, _Gain; CBUFFER_END
            struct VIn { float4 p : POSITION; half4 c : COLOR; float2 uv : TEXCOORD0; };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float2 uv : TEXCOORD1; half4 c : TEXCOORD2; float3 l : TEXCOORD3; };
            VOut Vert(VIn i) { VOut o; o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.uv = i.uv; o.c = i.c; o.l = CaveLightAt(o.ws); return o; }
            half4 Frag(VOut i) : SV_Target
            {
                float2 q = i.uv * 2 - 1; float n = SAMPLE_TEXTURE2D(_Tex, sampler_Tex, i.uv * .31 + i.ws.xz * .013 + _Time.y * .004).a, a = i.c.a * pow(saturate(1 - dot(q, q)), 1.4) * lerp(1, smoothstep(.18, .80, n) * 1.5, _Rag);
                float depth = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.cs)), _ZBufferParams); a *= saturate((depth - i.cs.w) * _Soft) * saturate((i.cs.w - .3) * .9);
                float3 c = i.c.rgb * _Gain * lerp(i.l, 1, _Self); return half4(CaveAir(c, i.ws, 0), saturate(a));
            }
            ENDHLSL
        }
    }
}
