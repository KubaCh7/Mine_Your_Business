#ifndef CAVETEST_GEM
#define CAVETEST_GEM
// Inside of a crystal without any real refraction: every facet shows its own cut through the stone, and the cut slides when the eye moves.
// Plain functions only, like CaveGrain.hlsl. n, v = normal and direction to the eye in the space of the object, k = 0..1 number of the facet
float CaveFacet(float3 n) { float3 q = floor(n * 9. + .5); return frac(sin(dot(q, float3(12.99, 78.23, 37.72))) * 43758.5); }
// Tone of one cut. Only whole numbers: anything between them gives noise, seen as dots on the facet
float CaveGemTone(float cut, float k) { return frac(sin(cut * 41.7 + k * 9.) * 917.3); }
float3 CaveGemBody(float3 c, float3 n, float3 v, float k)
{
    float3 r = refract(-v, n, .62); float a = dot(r, normalize(float3(k - .5, .8, .5 - frac(k * 7.3)))), s = a * 3.2 + k * 5., cut = floor(s), tone = lerp(CaveGemTone(cut, k), CaveGemTone(cut + 1., k), smoothstep(.40, .60, frac(s)));
    float rim = pow(1. - saturate(dot(n, v)), 3.), l = dot(c, float3(.30, .59, .11));
    float3 deep = c * c / max(.12, max(c.r, max(c.g, c.b))) * .55, pale = lerp(c, float3(1., 1., 1.) * max(l, .25), .35) * 1.25;
    return lerp(lerp(deep, c, smoothstep(.10, .60, tone)), pale, saturate(smoothstep(.72, .95, tone) * .7 + rim * .6));
}
#endif
