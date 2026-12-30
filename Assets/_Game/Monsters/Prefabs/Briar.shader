Shader "Mine Your Business/Briar"
{
    Properties
    {
        [HideInInspector] _Cull("Cull", Float) = 0
        [HideInInspector] _BaseColor("Tint", Color) = (1,1,1,1)
        [HideInInspector] _BaseMap("Base", 2D) = "white" {}
    }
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
            struct Output { float4 pos:SV_POSITION; half3 rgb:COLOR; float fog:TEXCOORD0; float3 local:TEXCOORD1; half fur:TEXCOORD2; };
            Output Vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Output o;
                o.local = v.pos.xyz;
                o.fur = (1-smoothstep(.058,.17,v.tint.r))*(1-saturate(v.tint.a*5));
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
                float sheen = smoothstep(.003,.018,v.tint.b) * (1-smoothstep(.13,.25,v.tint.r));
                float gloss = pow(saturate(dot(n,normalize(eye+float3(.27,.44,.12)))),26);
                o.rgb = v.tint.rgb * (min(light,1.8) + v.tint.a*2.7 + rim*.53)
                      + sheen * half3(.28,.34,.43) * (.21*rim + .21*gloss) * min(1,light);
                return o;
            }
            float Hash(float3 p)
            {
                p = frac(p * float3(.1031,.103,.0973));
                p += dot(p,p.yzx+33.33);
                return frac((p.x+p.y)*p.z);
            }
            float Mottle(float3 p)
            {
                float3 cell=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                float4 a=float4(Hash(cell),Hash(cell+float3(0,1,0)),Hash(cell+float3(0,0,1)),Hash(cell+float3(0,1,1)));
                cell.x++;
                float4 b=float4(Hash(cell),Hash(cell+float3(0,1,0)),Hash(cell+float3(0,0,1)),Hash(cell+float3(0,1,1)));
                float4 plane=lerp(a,b,f.x);
                float2 column=lerp(plane.xz,plane.yw,f.y);
                return lerp(column.x,column.y,f.z)-.5;
            }
            half4 Frag(Output i):SV_Target
            {
                float coarse=Mottle(i.local*22);
                float3 fibres=i.local*float3(177,14,156);
                float fade=saturate(1-length(fwidth(fibres))*.38);
                float grain=Mottle(fibres+coarse*2.7)*fade;
                half3 col=i.rgb*(1+coarse*(.19+.57*i.fur)+grain*.87*i.fur);
                return half4(MixFog(col,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
