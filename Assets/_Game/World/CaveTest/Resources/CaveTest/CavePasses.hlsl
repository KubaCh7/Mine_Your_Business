#ifndef CAVETEST_PASSES
#define CAVETEST_PASSES
// Cienie, glebia i normalne: takie same dla skaly i przedmiotow
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
struct PIn { float4 p : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
struct POut { float4 cs : SV_POSITION; float3 n : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
#ifdef CAVE_SHADOW
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
float3 _LightDirection, _LightPosition;
POut PassVert(PIn i)
{
    POut o = (POut)0; UNITY_SETUP_INSTANCE_ID(i); float3 ws = TransformObjectToWorld(i.p.xyz), n = TransformObjectToWorldNormal(i.n);
#if _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 l = normalize(_LightPosition - ws);
#else
    float3 l = _LightDirection;
#endif
    o.cs = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(ws, n, l))); return o;
}
half4 PassFrag(POut i) : SV_Target { return 0; }
#else
POut PassVert(PIn i) { POut o = (POut)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.cs = TransformObjectToHClip(i.p.xyz); o.n = TransformObjectToWorldNormal(i.n); return o; }
half4 PassFrag(POut i) : SV_Target { return half4(normalize(i.n), 0); }
#endif
#endif
