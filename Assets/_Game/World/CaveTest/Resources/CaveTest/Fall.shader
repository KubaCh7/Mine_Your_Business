// Wodospad low-poly: plaskie wstegi, smugi plyna w dol, piana u gory i na dole. Bez tekstur.
Shader "CaveTest/Fall"
{
    Properties
    {
        _Color ("Water", Color) = (.2,.6,1,1)
        _Self ("Own light", Float) = .1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+5" }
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
            #include "CaveCommon.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _Color; float _Self; CBUFFER_END
            struct VIn { float4 p : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; float3 l : TEXCOORD3; };
            VOut Vert(VIn i) { VOut o = (VOut)0; o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n); o.uv = i.uv; o.l = CaveLightAt(o.ws); return o; }
            float Hash1(float x) { return frac(sin(x * 127.1) * 43758.5); }
            // jedna warstwa smug: kazda kolumna ma wlasne tempo i dlugosc
            float Streak(float2 uv, float cols, float len, float speed) { float c = floor(uv.x * cols), r = Hash1(c + cols), v = uv.y / len - _Time.y * speed / len * (.8 + .4 * r) + r * 9, k = frac(v), h = Hash1(floor(v) * 3.7 + c * 1.9), e = abs(frac(uv.x * cols) - .5) * 2; return step(.35, h) * smoothstep(0, .12, k) * smoothstep(1, .5, k) * smoothstep(1, .7, e) * h; }
            half4 Frag(VOut i) : SV_Target
            {
                // uv.x w poprzek, uv.y = metry od gory
                float a = Streak(i.uv, 9, 3.2, 7), b = Streak(i.uv + 3.3, 17, 2.1, 9), edge = smoothstep(0, .10, i.uv.x) * smoothstep(1, .90, i.uv.x), lip = smoothstep(1.6, 0, i.uv.y); float3 n = normalize(i.n); float side = .75 + .35 * (n.x * .6 + n.z * .8);
                float foam = saturate(a * .75 + b * .55 + lip * .5); float3 c = lerp(_Color.rgb * .34, lerp(_Color.rgb, 1, .26), foam) * side; c = c * (i.l * 1.5 + _Self);
                return half4(CaveAir(c, i.ws, 1), edge * saturate(.58 + foam * .4));
            }
            ENDHLSL
        }
    }
}
