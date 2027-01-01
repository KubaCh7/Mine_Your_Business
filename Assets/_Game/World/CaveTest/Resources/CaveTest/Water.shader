// Metna woda: im glebiej, tym ciemniej; lampy odbijaja sie w falach. Uv siatki = prad (x, z w metrach na sekunde).
// Fala w Vert to ten sam wzor co WaterSim.Wave w C#, kregi (_CaveRing...) ustawia CavePhysics/Waters.cs.
Shader "CaveTest/Water"
{
    Properties
    {
        _Tex ("Waves", 2D) = "gray" {}
        _Deep ("Deep", Color) = (.004,.050,.062,1)
        _Shallow ("Shallow", Color) = (.02,.21,.22,1)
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
            CBUFFER_START(UnityPerMaterial) half4 _Deep, _Shallow; float _Murk; CBUFFER_END
            #define RINGS 16
            float _CaveWaveT; float4 _CaveRingP[RINGS], _CaveRingF[RINGS]; // P: miejsce i czas, F.x: sila
            struct VIn { float4 p : POSITION; float2 flow : TEXCOORD0; };
            struct VOut { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float2 flow : TEXCOORD1; };
            VOut Vert(VIn i)
            {
                VOut o; o.ws = TransformObjectToWorld(i.p.xyz); float t = _CaveWaveT;
                o.ws.y += .022 * sin(o.ws.x * .9 + t * 1.3) + .018 * sin(o.ws.z * 1.1 - t * 1.1) + .014 * sin(o.ws.x * .5 + o.ws.z * .8 - t * .9);
                o.flow = i.flow; o.cs = TransformWorldToHClip(o.ws); return o;
            }
            float2 Slope(float2 u, float t)
            {
                float2 a = SAMPLE_TEXTURE2D(_Tex, sampler_Tex, u * .043 + t * float2(.006, .004)).rg - .5, b = SAMPLE_TEXTURE2D(_Tex, sampler_Tex, u.yx * .11 - t * float2(.011, .007)).rg - .5; return a * .30 + b * .20;
            }
            // Kregi: fala biegnie od srodka i slabnie. xy = nachylenie, z = piana na grzbiecie
            float3 Rings(float3 p)
            {
                float3 s = 0;
                for (int k = 0; k < RINGS; k++)
                {
                    float f = _CaveRingF[k].x, age = _CaveWaveT - _CaveRingP[k].w; if (f <= 0 || age < 0 || age > 2.6 || abs(p.y - _CaveRingP[k].y) > 1.5) continue;
                    float2 d = p.xz - _CaveRingP[k].xz; float r = length(d) + 1e-3, w = (r - age * 1.7) * 3.2, e = exp(-w * w * .22) * f * saturate(1 - age / 2.6); s.xy += d / r * (cos(w * 2.2) * e * .55); s.z += e * e * saturate(1 - age);
                }
                return s;
            }
            half4 Frag(VOut i, bool front : SV_IsFrontFace) : SV_Target
            {
                float t = _CaveWaveT; float2 u = i.ws.xz; float fast = length(i.flow);
                // prad niesie fale: dwie przesuniete kopie, ktore na zmiane zanikaja, zeby wzor sie nie rozciagal
                float2 n2; if (fast > .02) { float p = frac(t * .4), q = frac(t * .4 + .5); n2 = lerp(Slope(u - i.flow * p * 2.5, t), Slope(u - i.flow * q * 2.5 + 7.3, t), abs(1 - 2 * p)) * (1 + saturate(fast * .5)); } else n2 = Slope(u, t);
                float2 r = float2(cos(u.x * .9 + t * 1.3) + cos(u.x * .5 + u.y * .8 - t), cos(u.y * 1.1 - t * 1.1) + cos(u.y * .6 - u.x * .7 + t * .8)); float3 ring = Rings(i.ws);
                float up = GetCameraPositionWS().y > i.ws.y ? 1 : -1; float3 n = normalize(float3(n2.x + r.x * .022 - ring.x, up, n2.y + r.y * .022 - ring.y));
                float2 sp = GetNormalizedScreenSpaceUV(i.cs); float thick = max(0, LinearEyeDepth(SampleSceneDepth(sp), _ZBufferParams) - i.cs.w), k = 1 - exp(-thick * _Murk); float3 v = GetWorldSpaceNormalizeViewDir(i.ws); float fr = pow(1 - saturate(dot(n, v)), 4);
                // piana: waski pas przy brzegu z postrzepiona krawedzia, smugi w szybkim nurcie i grzbiety kregow
                float rough = SAMPLE_TEXTURE2D(_Tex, sampler_Tex, u * .35 - i.flow * t * .12).b, edge = smoothstep(.20, .04, thick + rough * .10) * .16, streak = saturate(fast - .6) * smoothstep(.62, .8, rough) * .12, foam = edge + streak + saturate(ring.z) * .22;
                half3 c = lerp(_Shallow.rgb, _Deep.rgb, saturate(k * 1.2)) + foam; CaveWet = .55; half4 o = CaveShade(i.ws, i.cs, n, c, 0, .93 - saturate(foam * 3) * .5, 1, 0);
                o.rgb += CaveGlow(i.ws, reflect(-v, n), 26) * (.25 + fr) * .9;
                // the stylized light has no mirror image of the surroundings, so water adds its own: the dark air, and the lamps once more along the whole path of the reflected ray
                if (_CaveStyle > .5) { float3 m = reflect(-v, n); m.y = abs(m.y) * up; o.rgb += CaveAmbient(m) * (.10 + 1.5 * fr) + CaveGlow(i.ws, m, 60) * (.20 + fr) * .9; }
                // od spodu: jasna, falujaca tafla, ktora przy ukosnym patrzeniu odbija juz tylko glebie
                if (up < 0) { float open = smoothstep(.35, .8, saturate(dot(n, v))); o.rgb = lerp(_Deep.rgb * 1.6, _Shallow.rgb * 1.5 + o.rgb * .35, open); o.a = lerp(.96, .55, open); return o; }
                // wlasny kolor wody, zeby w slabym swietle nie byla szara jak skala
                o.rgb += lerp(_Shallow.rgb, _Deep.rgb, k) * (.16 + .20 * _CaveDim);
                // in a dark cave the bank has to be found without a lamp: the shallow water at the edge glows a little
                o.rgb += _Shallow.rgb * (_CaveDim * .55 * (exp(-thick * 2.2) * (.6 + .8 * rough) + edge * 3)) / (1 + i.cs.w * .03); o.a = saturate(.42 + k * .55 + fr * .4 + foam); return o;
            }
            ENDHLSL
        }
    }
}
