// Metna woda: im glebiej, tym ciemniej; lampy odbijaja sie w falach.
Shader "CaveTest/Water"
{
    Properties
    {
        _Tex ("Waves", 2D) = "gray" {}
        _Deep ("Deep", Color) = (.012,.030,.034,1)
        _Shallow ("Shallow", Color) = (.05,.12,.12,1)
        _Murk ("Murk", Float) = .55
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" }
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
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #define _ENVIRONMENTREFLECTIONS_OFF 1
            #include "CaveCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _Deep, _Shallow; float _Murk; CBUFFER_END
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; };
            VOut Vert(float4 p : POSITION) { VOut o; o.ws = TransformObjectToWorld(p.xyz); o.cs = TransformWorldToHClip(o.ws); return o; }
            half4 Frag(VOut i, bool front : SV_IsFrontFace) : SV_Target
            {
                float t = _Time.y; float2 u = i.ws.xz, a = SAMPLE_TEXTURE2D(_Tex, sampler_Tex, u * .043 + t * float2(.006, .004)).rg - .5, b = SAMPLE_TEXTURE2D(_Tex, sampler_Tex, u.yx * .11 - t * float2(.011, .007)).rg - .5; float2 r = float2(cos(u.x * .9 + t * 1.3) + cos(u.x * .5 + u.y * .8 - t), cos(u.y * 1.1 - t * 1.1) + cos(u.y * .6 - u.x * .7 + t * .8));
                float up = GetCameraPositionWS().y > i.ws.y ? 1 : -1; float3 n = normalize(float3(a.x * .30 + b.x * .20 + r.x * .022, up, a.y * .30 + b.y * .20 + r.y * .022));
                float2 sp = GetNormalizedScreenSpaceUV(i.cs); float thick = max(0, LinearEyeDepth(SampleSceneDepth(sp), _ZBufferParams) - i.cs.w), k = 1 - exp(-thick * _Murk); float3 v = GetWorldSpaceNormalizeViewDir(i.ws); float fr = pow(1 - saturate(dot(n, v)), 4);
                half3 c = lerp(_Shallow.rgb, _Deep.rgb, saturate(k * 1.2)) + smoothstep(.16, .02, thick) * .10; half4 o = CaveShade(i.ws, i.cs, n, c, 0, .93, 1, 0);
                o.rgb += CaveGlow(i.ws, reflect(-v, n), 26) * (.25 + fr) * .9; o.a = saturate(.35 + k * .62 + fr * .4); return o;
            }
            ENDHLSL
        }
    }
}
