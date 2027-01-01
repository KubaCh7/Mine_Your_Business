#ifndef CAVETEST_DUST
#define CAVETEST_DUST
// Pyl na skalnej ziemi: kolor ciemniejszy od skal, nierownosci, ziarenka i odcisniete slady.
// Slady sa w jednej malej teksturze wokol gracza, wiec koszt nie zalezy od ich liczby. Wartosci _Dust... ustawia Dust.cs.
half4 _DustCol;      // rgb kolor pylu, a = jasnosc zwyklej podlogi (0 = pylu nie ma)
float4 _DustArea;    // xy rog obszaru sladow, z = 1 / bok, w = wielkosc piksela w metrach
float _DustBase;     // wysokosc, wzgledem ktorej zapisane sa slady
TEXTURE2D(_DustTrack); SAMPLER(sampler_DustTrack); // R wgniecenie, G walek na brzegu, B wysokosc * A, A maska
TEXTURE2D(_DustTex); SAMPLER(sampler_DustTex);     // RG nachylenie, B wysokosc, A odcien ziarenek

// 1 = dno sladu, wartosci ujemne = usypany brzeg. y chroni przed sladami z innego pietra
float DustPress(float2 xz, float y)
{
    float2 u = (xz - _DustArea.xy) * _DustArea.z, e = abs(u - .5); float side = saturate((.5 - max(e.x, e.y)) * 16); if (side <= 0) return 0;
    float4 t = SAMPLE_TEXTURE2D_LOD(_DustTrack, sampler_DustTrack, u, 0); float h = (t.b / max(t.a, .004) - .5) * 32 + _DustBase; return abs(h - y) < .6 ? (t.r - t.g * .5) * side : 0;
}
// dry = 0 w kaluzach i przy wodzie, tone = jasnosc scianki z siatki, ao = cien w zakamarkach
void CaveDustOn(float3 P, float3 sn, float dry, float tone, float ao, inout half3 c, inout float3 N, inout float sm)
{
    float2 gx = ddx(P.xz), gy = ddy(P.xz); float d = _DustCol.a > 0 ? smoothstep(.70, .86, sn.y) * dry : 0; if (d < .004) return;
    float4 g = SAMPLE_TEXTURE2D_GRAD(_DustTex, sampler_DustTex, P.xz * .667, gx * .667, gy * .667); float2 s = (g.xy * 2 - 1) * .9; float h = g.b;
    // drugi raz, wiekszy, obrocony i rozmyty (dalsze mipmapy): same lagodne fale, i zeby wzor sie nie powtarzal
    float4 b = SAMPLE_TEXTURE2D_LOD(_DustTex, sampler_DustTex, float2(P.z, -P.x) * .137, max(2.6, log2(max(length(gx), length(gy)) * 70))); float2 q = b.xy * 2 - 1; s += float2(-q.y, q.x) * .9; h = lerp(h, b.b, .5);
    float p = DustPress(P.xz, P.y); if (p != 0) { float e = max(_DustArea.w, .012); s -= float2(DustPress(P.xz + float2(e, 0), P.y) - p, DustPress(P.xz + float2(0, e), P.y) - p) * (.022 / e); }
    half3 k = _DustCol.rgb * lerp(1, clamp(tone / _DustCol.a, .6, 1.4), .45) * lerp(.72, 1.28, g.a) * lerp(.80, 1.20, h); k *= 1 - .42 * saturate(p) + .30 * saturate(-p * 2);
    c = lerp(c, k * lerp(.30, 1.06, ao), d); N = normalize(lerp(N, normalize(lerp(sn, float3(0, 1, 0), .35) + float3(-s.x, 0, -s.y)), d)); sm = lerp(sm, .04, d);
}
// The stylized floor is clean, so only the footprints are left: darker where the boot went in, lighter on the rim
void CavePrints(float3 P, float3 sn, float dry, inout half3 c, inout float3 N)
{
    float d = _DustCol.a > 0 ? smoothstep(.70, .86, sn.y) * dry : 0; if (d < .004) return; float p = DustPress(P.xz, P.y); if (p == 0) return;
    float e = max(_DustArea.w, .012); float2 s = float2(DustPress(P.xz + float2(e, 0), P.y) - p, DustPress(P.xz + float2(0, e), P.y) - p) * (.022 / e);
    c *= 1 + d * (.30 * saturate(-p * 2) - .42 * saturate(p)); N = normalize(N + float3(s.x, 0, s.y) * d);
}
#endif
