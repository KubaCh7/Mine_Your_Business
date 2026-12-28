Shader "Mine Your Business/Brood"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct Input { float4 pos:POSITION; float3 n:NORMAL; float4 tint:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 pos:SV_POSITION; half3 rgb:COLOR; float fog:TEXCOORD0; };
            Output Vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Output o;
                float3 w = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(w);
                o.fog = ComputeFogFactor(o.pos.z);
                float3 n = TransformObjectToWorldNormal(v.n);
                float3 eye = GetWorldSpaceNormalizeViewDir(w);
                n *= dot(n,eye) < 0 ? -1 : 1;
                Light sun = GetMainLight();
                float3 light = 0.18 + SampleSH(n) + sun.color * saturate(dot(n,sun.direction));
                #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = w;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(ComputeScreenPos(o.pos).xy / o.pos.w * _ScaledScreenParams.xy);
                    uint count = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light l = GetAdditionalLight(lightIndex, w);
                        light += l.color * l.distanceAttenuation * saturate(dot(n,l.direction));
                    LIGHT_LOOP_END
                #endif
                float facing = saturate(dot(n,eye));
                float rim = pow(1-facing,3);
                float chitin = smoothstep(.003,.018,v.tint.b) * (1-smoothstep(.13,.25,v.tint.r));
                float gloss = pow(saturate(dot(n,normalize(eye+float3(.27,.44,.12)))),26);
                o.rgb = v.tint.rgb * (min(light,1.8) + v.tint.a*2.7 + rim*.53)
                      + chitin * half3(.28,.34,.43) * (.25*rim + .49*gloss) * min(1,light);
                return o;
            }
            half4 Frag(Output i):SV_Target { return half4(MixFog(i.rgb,i.fog),1); }
            ENDHLSL
        }
    }
}
