#ifndef CAVETEST_GRAIN
#define CAVETEST_GRAIN
// Hand-painted surface for the whole game: flat low-poly shapes, but the colour looks brushed on instead of poured like plastic.
// _CaveGrain is made in Grain.cs. R = angular dabs of paint, G = fine grit, B = scratches and chips (1 = none), A = big stains. All four have the average .5 (B .9).
// Plain functions only, so that the same text also compiles as GLSL in a preview outside Unity.

// One look-up per surface: low-poly faces are flat, so the main direction of the face is enough. The seam hides on the edge of the face.
float2 CavePlane(float3 p, float3 n) { float3 a = abs(n); return a.y > a.x && a.y > a.z ? p.xz : a.x > a.z ? p.zy + float2(.37, .11) : p.xy + float2(.71, .53); }

// Colour of stone. g = grain up close, b = the same picture, large. Returns the brightness factor; warm shifts the hue a little.
float3 CaveStone(float4 g, float4 b, float near)
{
    float v = (g.r - .5) * .19 * near + (g.g - .5) * .13 * near + (b.r - .5) * .20 + (b.a - .5) * .30; v -= (1. - g.b) * .20 * near;
    float hue = (b.a - .5) * .16 + (g.r - .5) * .07 * near; return (1. + v) * float3(1. + hue, 1., 1. - hue * 1.2);
}
// Worn edge: chipped by the grain instead of an even line like on a moulded toy
float CaveChip(float4 g, float4 b) { return smoothstep(.34, .72, g.r * .55 + g.g * .20 + b.r * .25); }

// Moss or patina grows over the edges of the faces in ragged spots instead of colouring whole triangles. m = how much of it the place wants (about 0..1)
float CaveMoss(float m, float4 g, float4 b) { return smoothstep(.56, .74, m + (b.a - .5) * .62 + (b.r - .5) * .22 + (g.r - .5) * .20); }

// Light laid on like chalk on rough paper: soft steps whose border follows the grain (t = -1..1). k = strength
float CaveChalk(float lum, float t, float k)
{
    float l = log2(max(lum, .0004)) * 1.7, s = l + t * .55, q = floor(s) + smoothstep(.22, .78, frac(s)); return exp2((q - l) * k / 1.7);
}
float CaveTooth(float4 g, float4 b) { return (g.g - .5) * 1.2 + (g.r - .5) * .9 + (b.r - .5); }
// Strong light loses its colour first, as on film; without this a lamp turns every rock into one flat orange
float3 CaveFilm(float3 c) { float l = dot(c, float3(.30, .59, .11)); return lerp(c, l * float3(1.10, 1., .86), .32 * smoothstep(.10, .75, l)); }
#endif
