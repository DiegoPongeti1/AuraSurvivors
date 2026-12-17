// Ruídos procedurais em espaço de mundo, usados pelo chão de neve, pelo gelo e pelo detalhe das peças.
#ifndef AURA_PROCEDURAL_INCLUDED
#define AURA_PROCEDURAL_INCLUDED

float ProcHash(float2 p) { return frac(sin(dot(p, float2(41.3, 289.1))) * 15731.743); }
float ProcHash3(float3 p) { return frac(sin(dot(p, float3(41.3, 289.1, 113.7))) * 15731.743); }

float2 ProcHash2(float2 p)
{
    p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
    return frac(sin(p) * 43758.5453);
}

float ProcNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(ProcHash(i), ProcHash(i + float2(1, 0)), f.x),
                lerp(ProcHash(i + float2(0, 1)), ProcHash(i + float2(1, 1)), f.x), f.y);
}

float ProcNoise3(float3 p)
{
    float3 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = lerp(ProcHash3(i), ProcHash3(i + float3(1, 0, 0)), f.x);
    float b = lerp(ProcHash3(i + float3(0, 1, 0)), ProcHash3(i + float3(1, 1, 0)), f.x);
    float c = lerp(ProcHash3(i + float3(0, 0, 1)), ProcHash3(i + float3(1, 0, 1)), f.x);
    float d = lerp(ProcHash3(i + float3(0, 1, 1)), ProcHash3(i + float3(1, 1, 1)), f.x);
    return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
}

// Ruído fractal (4 oitavas), 0..1.
float ProcFbm(float2 p)
{
    float sum = 0.0, amp = 0.5;
    for (int i = 0; i < 4; i++)
    {
        sum += ProcNoise(p) * amp;
        p = float2(p.x * 1.6 - p.y * 1.2, p.x * 1.2 + p.y * 1.6) + 3.7;
        amp *= 0.5;
    }
    return sum / 0.9375;
}

float ProcFbm3(float3 p)
{
    float sum = 0.0, amp = 0.5;
    for (int i = 0; i < 3; i++)
    {
        sum += ProcNoise3(p) * amp;
        p = p * 2.03 + 5.1;
        amp *= 0.5;
    }
    return sum / 0.875;
}

#endif
