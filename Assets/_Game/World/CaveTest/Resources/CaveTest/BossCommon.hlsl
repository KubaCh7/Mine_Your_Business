#ifndef CAVETEST_BOSS
#define CAVETEST_BOSS
// Wspolne dla scian i szkla w pokoju pracodawcy. Lampy pokoju wysyla BossRoom.cs (Shader.SetGlobal...).
#define BOSS_LAMPS 24
float4 _BossLampP[BOSS_LAMPS]; // xyz miejsce, w zasieg
float4 _BossLampC[BOSS_LAMPS]; // rgb kolor * moc
float _BossLampN;

// Proste swiatlo lamp pokoju, uzywane tylko w odbiciu
float3 BossLight(float3 p, float3 n)
{
    float3 c = 0;
    for (int i = 0; i < BOSS_LAMPS; i++)
    {
        if (i >= (int)_BossLampN) break;
        float3 q = _BossLampP[i].xyz - p; float d2 = max(dot(q, q), .05), r2 = _BossLampP[i].w * _BossLampP[i].w, k = saturate(1 - (d2 * d2) / (r2 * r2)); c += _BossLampC[i].rgb * (k * k / d2 * saturate(dot(n, q / sqrt(d2))));
    }
    return c;
}
// Odbicie linii swiatla na suficie i wielkiej aureoli w wypolerowanej scianie. p = miejsce liczone od podlogi pokoju
float3 BossShine(float3 p, float3 n, float3 v, float3 c, float smooth, float metal)
{
    float3 r = reflect(-v, n); float w = .10 + (1 - smooth) * 1.6, s = .02 + .05 * saturate(r.y * .5 + .5);
    if (r.y > .03 && p.y < 12) { float t = (12.05 - p.y) / r.y; float2 q = p.xz + r.xz * t; float a = (abs(q.x) - 3.4) / (w + t * .012); s += exp(-a * a) * smoothstep(8.5, 10, q.y) * smoothstep(41, 39, q.y) * (.35 + .9 * smooth); }
    if (r.z > .05 && p.z < 42) { float t = (43.1 - p.z) / r.z; float2 q = p.xy + r.xy * t - float2(0, 6.6); float a = (length(q) - 4.48) / (w + t * .012); s += exp(-a * a) * (.35 + .9 * smooth); }
    float f = .05 + .95 * pow(1 - saturate(dot(n, v)), 5); return s * smooth * smooth * lerp(f.xxx * float3(.95, .97, 1), c * .9 + f * .3, metal);
}
#endif
