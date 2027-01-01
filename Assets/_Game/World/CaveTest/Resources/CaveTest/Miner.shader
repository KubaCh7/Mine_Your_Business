// Gornik: gladkie kolory z modelu, swiatlo i mgla takie same jak na reszcie gry.
// Nazwa _BaseColor musi zostac, bo przez nia CharacterCustomizer farbuje wlosy, skore i ubrania.
Shader "CaveTest/Miner"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (1, 1, 1, 1)
        _Emission ("Light", Color) = (0, 0, 0, 1)
        _Metal ("Metal", Range(0, 1)) = 0
        _Smooth ("Smooth", Range(0, 1)) = .2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #define MINER_DATA CBUFFER_START(UnityPerMaterial) float4 _BaseColor; float4 _Emission; float _Metal; float _Smooth; CBUFFER_END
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
            MINER_DATA
            float _MinerTrue; // 1 = network game: a lamp in the face does not turn dark skin into light skin
            struct VIn { float4 p : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            VOut Vert(VIn i)
            {
                VOut o = (VOut)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n); return o;
            }
            half4 Frag(VOut i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 c; float3 n = normalize(i.n);
                if (_CaveStyle > .5) c = CaveShadeNew(i.ws, i.cs, normalize(lerp(n, GetWorldSpaceNormalizeViewDir(i.ws), .10)), CavePaint(_BaseColor.rgb, .5, CaveUp(i.ws.y), 1, 0), _Metal, _Smooth * lerp(.7, 1, _Metal), 1, CaveSatur(_Emission.rgb, 1.2) * 1.35);
                else c = CaveShadeOn(i.ws, i.cs, n, _BaseColor.rgb, _Metal * .6, _Smooth * lerp(.45, .8, _Metal), 1, _Emission.rgb, lerp(.45, 1, _Metal), 0, 0, 1); // cloth and skin are matt, only metal shines
                // CaveShade holds every colour under the same brightness. Here the limit follows the colour itself, so dark stays darker than light.
                float own = max(_BaseColor.r, max(_BaseColor.g, _BaseColor.b)) * 1.3 + .03 + max(_Emission.r, max(_Emission.g, _Emission.b)), top = max(c.r, max(c.g, c.b)), knee = own * .6;
                if (_MinerTrue > .5 && top > knee) c.rgb *= (knee + (own - knee) * (1 - exp(-(top - knee) / (own - knee)))) / top;
                return c;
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
            HLSLPROGRAM
            #pragma vertex PassVert
            #pragma fragment PassFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #define CAVE_SHADOW 1
            #include "CavePasses.hlsl"
            MINER_DATA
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
            MINER_DATA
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
            MINER_DATA
            ENDHLSL
        }
    }
}
