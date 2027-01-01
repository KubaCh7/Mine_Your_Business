// Ore and gems: in the wall, in the hand and on the floor of the lobby. A smooth material without metal is a crystal, metal is a worn nugget,
// and everything rough (stone around the ore, bank notes) is matt and painted. Set by OreShapes.Paint.
Shader "CaveTest/Gem"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (1, 1, 1, 1)
        _Metallic ("Metal", Range(0, 1)) = 0
        _Smoothness ("Smooth", Range(0, 1)) = .8
        _Glow ("Own glow in a dark cave", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #define GEM_DATA CBUFFER_START(UnityPerMaterial) float4 _BaseColor; float _Metallic; float _Smoothness; float _Glow; CBUFFER_END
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
            #include "CaveGem.hlsl"
            GEM_DATA
            struct VIn { float4 p : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float3 os : TEXCOORD2; float3 on : TEXCOORD3; nointerpolation float k : TEXCOORD4; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            VOut Vert(VIn i)
            {
                VOut o = (VOut)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n); o.os = i.p.xyz * CaveSize(); o.on = i.n; o.k = CaveFacet(i.n); return o;
            }
            half4 Frag(VOut i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.n), on = normalize(i.on), v = GetWorldSpaceNormalizeViewDir(i.ws); half3 c = _BaseColor.rgb;
                float gem = smoothstep(.30, .50, _Smoothness) * (1 - smoothstep(.14, .24, _Metallic)), metal = smoothstep(.14, .30, _Metallic), k = i.k;
                // metal, stone and paper are painted like everything else, a crystal stays clean
                float4 g = CaveGrainAt(i.os, on, 2.2), b = CaveGrainAt(i.os, on, .6); half3 dull = c * CaveStone(g, b, 1) * (.86 + .28 * k), body = CaveGemBody(c, on, normalize(TransformWorldToObjectDir(v)), k); c = lerp(dull, body, gem);
                // coal and other black stone: some facets are lighter and all are glossy, otherwise it cannot be told from dark rock
                float black = smoothstep(.06, .025, dot(_BaseColor.rgb, half3(.30, .59, .11))) * (1 - gem) * smoothstep(.15, .30, _Smoothness); c = lerp(c, half3(.105, .115, .140), black * smoothstep(.45, .75, k) * .8);
                // facets flash one by one in the light of the helmet lamp
                float3 l = _CaveHeadP.xyz - i.ws; float d = max(length(l), .2); l /= d; float cone = saturate((dot(-l, _CaveHeadD.xyz) - _CaveHeadD.w) / max(.001, 1 - _CaveHeadD.w)), flash = pow(saturate(dot(n, normalize(l + v))), lerp(60, 140, gem)) * cone / (d * d + 3);
                half3 e = _CaveHeadC.rgb * lerp(dull, 1, gem) * (flash * (gem * .9 + metal * .5)) + body * (gem * .055);
                // in the dark a facet of an ore lights up for a moment now and then, so that it is not lost outside the lamp
                if (_CaveDim > 0) { float t = _Time.y * (.5 + .5 * k) + k * 60 + dot(floor(TransformObjectToWorld(float3(0, 0, 0)) * 2), float3(1.7, 2.9, 4.1)); e += lerp(c, 1, .25) * (max(gem, metal) * _CaveDim * (.03 + .9 * pow(saturate(sin(t)), 40)) * smoothstep(26, 8, d)); }
                // rare ores glow a little by themselves in their own colour (OreShapes.Materials sets how much)
                if (_CaveDim > 0) e += _BaseColor.rgb / max(.05, max(_BaseColor.r, max(_BaseColor.g, _BaseColor.b))) * (_Glow * (.55 + .9 * k));
                // scenes without a cave have no light of the cave: take the light of the scene
                if (_CaveFog.a <= 0) e += c * SampleSH(n);
                if (_CaveStyle > .5)
                {
                    // a crystal glows from the inside in its own colour. In a dark mine less and only from nearby, so that ore still has to be looked for
                    half3 pure = _BaseColor.rgb, q = lerp(CavePaint(pure, k, .6, 1, 1), CaveSatur(pure, 1.5) * (.5 + .9 * k), gem); q = lerp(q, half3(.105, .115, .140), black * smoothstep(.45, .75, k) * .8);
                    e += CaveSatur(pure, 1.5) * (gem * CaveGemLight(on, normalize(TransformWorldToObjectDir(v)), k) * (_CaveDim > 0 ? .75 * smoothstep(24, 4, d) : 1.5));
                    return CaveShadeNew(i.ws, i.cs, n, q, _Metallic * (1 - gem), lerp(max(_Smoothness, metal * .6), .95, gem), 1, e);
                }
                return CaveShadeOn(i.ws, i.cs, n, c, _Metallic, lerp(_Smoothness * lerp(lerp(.5, .8, metal), .95, gem) * lerp(.6 + .8 * b.a, 1, gem), .72, black), 1, e, lerp(lerp(lerp(.3, 1, metal), 1, gem), 1.6, black), CaveTooth(g, b) * .8, .3 * (1 - gem), 1 - gem); // a gem keeps its full colour even right under the lamp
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
            GEM_DATA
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
            GEM_DATA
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
            GEM_DATA
            ENDHLSL
        }
    }
}
