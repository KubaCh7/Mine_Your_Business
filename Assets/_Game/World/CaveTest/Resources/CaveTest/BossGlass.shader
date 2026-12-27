// Szklana podloga (pod nia jest odbity pokoj) i szyby gablot (_Pane = 1).
Shader "CaveTest/BossGlass"
{
    Properties
    {
        _FloorY ("Floor height", Float) = 0
        _Pane ("Thin pane", Float) = 0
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
            #include "BossCommon.hlsl"
            CBUFFER_START(UnityPerMaterial) float _FloorY; float _Pane; CBUFFER_END
            struct VIn { float4 p : POSITION; float3 n : NORMAL; float4 c : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float4 c : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            VOut Vert(VIn i) { VOut o = (VOut)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n); o.c = i.c; return o; }
            half4 Frag(VOut i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.n), v = GetWorldSpaceNormalizeViewDir(i.ws), p = i.ws - float3(0, _FloorY, 0); float f = pow(1 - saturate(dot(n, v)), 4);
                if (_Pane > .5) { float3 s = BossShine(p, n, v, i.c.rgb, .97, 0) * 3 + i.c.rgb * .04; return half4(CaveAir(s, i.ws, 0), saturate(.07 + f * .4 + s.r * .5)); }
                // plyty 2 x 2 m z cienka, ciemna fuga
                float2 g = abs(frac(p.xz * .5 + .5) - .5) * 2, w = fwidth(p.xz) + 1e-4; float seam = 1 - saturate(min(g.x / (.012 + w.x), g.y / (.012 + w.y))); float2 cell = floor(p.xz * .5 + .5); float own = frac(sin(dot(cell, float2(12.99, 78.23))) * 43758.5);
                half4 c = CaveShade(i.ws, i.cs, n, i.c.rgb * (.8 + .5 * own) * (1 - seam * .8), 0, .82, 1, 0); return half4(c.rgb, lerp(lerp(.80, .72, own), .34, f) + seam * .15);
            }
            ENDHLSL
        }
    }
}
