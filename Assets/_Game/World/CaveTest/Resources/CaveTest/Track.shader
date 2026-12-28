// Rysuje slady butow do tekstury wokol gracza (patrz Dust.cs). Nie uzywa macierzy kamery, tylko obszaru _DustArea.
Shader "CaveTest/Track"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One One
            BlendOp Max
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _DustArea;
            struct VIn { float4 p : POSITION; float4 uv : TEXCOORD0; };
            struct VOut { float4 cs : SV_POSITION; float4 uv : TEXCOORD0; };
            VOut Vert(VIn i)
            {
                VOut o; float2 u = (i.p.xz - _DustArea.xy) * _DustArea.z * 2 - 1;
            #if UNITY_UV_STARTS_AT_TOP
                u.y = -u.y;
            #endif
                o.cs = float4(u, .5, 1); o.uv = i.uv; return o;
            }
            float Oval(float2 p, float2 r) { return (length(p / r) - 1) * min(r.x, r.y); }
            // uv.xy = miejsce wzgledem stopy w metrach, z = sila, w = zapisana wysokosc
            float4 Frag(VOut i) : SV_Target
            {
                float a = Oval(i.uv.xy - float2(0, .050), float2(.060, .092)), b = Oval(i.uv.xy - float2(0, -.095), float2(.047, .050)), m = saturate(.5 + .5 * (b - a) / .03), d = lerp(b, a, m) - .03 * m * (1 - m);
                float sole = smoothstep(.006, -.010, d), rim = smoothstep(-.002, .010, d) * smoothstep(.034, .010, d), bar = lerp(.62, 1, smoothstep(-.35, .35, sin(i.uv.y * 210))), w = step(.004, max(sole, rim));
                return float4(sole * bar * i.uv.z, rim * i.uv.z, i.uv.w * w, w);
            }
            ENDHLSL
        }
    }
}
