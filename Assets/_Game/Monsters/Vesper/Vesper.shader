Shader "Mine Your Business/Vesper"
{
    Properties
    {
        [HideInInspector] _Bleed("Inner ear haemorrhage", Float) = 0
        [HideInInspector] _Cull("Cull", Float) = 0
        [HideInInspector] _BaseColor("Tint", Color) = (1,1,1,1)
        [HideInInspector] _BaseMap("Base", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #define _SPECULAR_SETUP 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float _Bleed;
            struct Vertex
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 ear : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Interpolator
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float3 local : TEXCOORD2;
                half4 color : COLOR;
                half4 lighting : TEXCOORD3;
                float2 ear : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Interpolator Vert(Vertex v)
            {
                Interpolator o = (Interpolator)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs pos = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.local = v.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                o.ear = v.ear;
                o.lighting = half4(VertexLighting(o.positionWS, o.normalWS), ComputeFogFactor(pos.positionCS.z));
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
                float3 cell = floor(p);
                float3 f = frac(p);
                f = f * f * (3 - 2 * f);
                float4 base = float4(Hash(cell), Hash(cell+float3(0,1,0)),
                    Hash(cell+float3(0,0,1)), Hash(cell+float3(0,1,1)));
                cell.x++;
                float4 next = float4(Hash(cell), Hash(cell+float3(0,1,0)),
                    Hash(cell+float3(0,0,1)), Hash(cell+float3(0,1,1)));
                float4 plane = lerp(base, next, f.x);
                float2 column = lerp(plane.xz, plane.yw, f.y);
                return lerp(column.x, column.y, f.z) - .5;
            }

            half4 Frag(Interpolator i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                InputData input = (InputData)0;
                input.positionWS = i.positionWS;
                input.positionCS = i.positionCS;
                half3 n = normalize(i.normalWS) * IS_FRONT_VFACE(face, 1, -1);
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                // Object-space mottling and broken specular highlights. Fade the grain before it aliases.
                float3 p = i.local * 330;
                half detail = saturate(1.0 - length(fwidth(p)) * .45);
                half3 grain = half3(Hash(floor(p)), Hash(floor(p+17.6)), Hash(floor(p+39.2))) - .5;
                half rough = 1 - smoothstep(.49, .69, i.color.a);
                input.normalWS = normalize(n + grain * ((.025 + .13 * rough) * detail));
                input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                input.vertexLighting = i.lighting.rgb;
                input.bakedGI = SampleSH(input.normalWS);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1,1,1,1);

                SurfaceData surface = (SurfaceData)0;
                half hide = 1 - smoothstep(.49, .63, i.color.a);
                float blotch = Mottle(i.local * 27.1);
                float striae = Mottle(i.local * float3(171,93,135) + 1.9 * blotch);
                half ridge = (blotch * .65 + striae * .56) * hide;
                surface.albedo = SRGBToLinear(i.color.rgb) * max(.15, 1 + ridge + grain.x * detail * rough * .44);
                surface.specular = lerp(.046, .011, hide).xxx;
                surface.smoothness = saturate(i.color.a + grain.y * detail * .15 * rough + ridge * .23);
                if (_Bleed > .01)
                {
                    float y = i.ear.y;
                    float x = i.ear.x - .084*y*y + .016*sin(6.283*y);
                    float track = abs(x + .012*sin(16*y) + .007*sin(39*y) + .007*striae);
                    float vein = abs(x - .06*sin(5*y) - .014*cos(21*y) - .006*striae);
                    float film = 1 - smoothstep(.001, .011+.012*_Bleed, min(track,vein*1.72));
                    float spread = saturate(9*(_Bleed*1.25 - y + .14*blotch));
                    float wound = saturate((.27-y+striae*.08)*3)*saturate(1.0-abs(x)*9);
                    half red = saturate((film+wound)*spread);
                    surface.albedo = lerp(surface.albedo, half3(.12,.002,.003) * (.55 + striae*.6), red);
                    surface.smoothness = lerp(surface.smoothness, .79, red);
                    surface.specular = lerp(surface.specular, .042, red);
                }
                surface.occlusion = 1;
                surface.alpha = 1;
                surface.normalTS = half3(0,0,1);
                half4 result = UniversalFragmentPBR(input, surface);
                result.rgb = MixFog(result.rgb, i.lighting.w);
                return result;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
