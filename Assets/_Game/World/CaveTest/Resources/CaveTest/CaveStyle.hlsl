#ifndef CAVETEST_STYLE
#define CAVETEST_STYLE
// The stylized look: clean facets, each in its own shade, light in three soft steps, violet shadows, light edges and glowing ore.
// Everything here is a plain function, like in CaveGrain.hlsl. Look.cs switches it: _CaveStyle 1 = this look, 0 = the painted one from before (start the game with -oldlook).
float3 CaveSatur(float3 c, float k) { return max(0, lerp(dot(c, float3(.30, .59, .11)), c, k)); }
// Paint of one facet. k = 0..1 number of the facet, up = 0 at the ground .. 1 high above, ao = 0 in corners, big = how much the facets differ
float3 CavePaint(float3 c, float k, float up, float ao, float big)
{
    k -= .5; c = CaveSatur(c, 1.3) * (1 + k * .26 * big) * float3(1 + k * .18 * big, 1, 1 - k * .18 * big);
    return c * lerp(float3(.74, .70, .98), float3(1.12, 1.04, .92), up) * lerp(float3(.42, .36, .60), 1, smoothstep(0, .95, ao));
}
// Light in three steps, each with a short soft border
float CaveSteps(float nd) { return smoothstep(-.18, .16, nd) * .42 + smoothstep(.22, .42, nd) * .33 + smoothstep(.62, .80, nd) * .30; }
// Layers of stone: wide, lightly waved bands
float CaveBands(float3 p) { float y = p.y * 1.15 + sin(p.x * .35 + p.z * .22) * .55 + sin(p.z * .9 - p.x * .4) * .18; return frac(sin(floor(y) * 78.3) * 437.5) - .5; }
// Light inside of a crystal: bright where the eye looks through to the far side, and on the rim
float CaveGemLight(float3 n, float3 v, float k) { float3 r = refract(-v, n, .62); return .18 + .50 * pow(saturate(dot(r, normalize(float3(.2, -.7, -.3)))), 3) + .55 * pow(1 - saturate(dot(n, v)), 2) + .22 * k; }
#endif
