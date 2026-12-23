// Clarões dos golpes (raio, magma, gelo): até oito luzes pontuais que o CombatVfx publica a cada
// quadro. Os shaders do jogo não usam as luzes extras do URP, então isto é o que ilumina o cenário.
#ifndef AURA_POWER_LIGHTS_INCLUDED
#define AURA_POWER_LIGHTS_INCLUDED

float4 _PowerLightPosition[8]; // xyz: lugar; w: alcance
float4 _PowerLightColor[8];
float _PowerLightCount;

float3 PowerLights(float3 positionWS, float3 normalWS)
{
    float3 sum = 0;
    int count = (int)_PowerLightCount;
    for (int i = 0; i < count; i++)
    {
        float3 to = _PowerLightPosition[i].xyz - positionWS;
        float distance2 = dot(to, to), range = _PowerLightPosition[i].w;
        float fall = saturate(1.0 - distance2 / (range * range));
        float facing = saturate(dot(normalWS, to * rsqrt(max(distance2, 0.01))) * 0.6 + 0.4);
        sum += _PowerLightColor[i].rgb * (fall * fall * facing);
    }
    return sum;
}

#endif
