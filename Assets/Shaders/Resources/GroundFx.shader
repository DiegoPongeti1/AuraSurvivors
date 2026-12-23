// Tudo o que os golpes desenham no chão, num shader só: onda de choque, magma, gelo, aviso de
// perigo, campo em volta de alguém e marca de raio. A coordenada de textura vai de -1 a 1 no disco.
// A mistura é pré-multiplicada: cor sozinha ilumina, cor com alfa cobre.
Shader "AuraSurvivors/GroundFx"
{
    Properties
    {
        _Color ("Cor", Color) = (1,1,1,1)
        _Style ("Desenho", Float) = 0
        _Age ("Progresso", Range(0,1)) = 0
        _Fade ("Visibilidade", Range(0,1)) = 1
        _Seed ("Semente", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        Offset -2, -2
        Blend One OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Procedural.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Style, _Age, _Fade, _Seed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float fog : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            // Distância até a borda da célula mais próxima: linhas de cristal.
            float Cells(float2 p)
            {
                float2 cell = floor(p), local = frac(p);
                float best = 8.0, second = 8.0;
                for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 offset = float2(x, y);
                        float d = length(offset + ProcHash2(cell + offset) * 0.85 + 0.075 - local);
                        if (d < best) { second = best; best = d; }
                        else if (d < second) second = d;
                    }
                return second - best;
            }

            // Frente que corre para fora, com rastro riscado atrás dela.
            float4 Shockwave(float2 p, float r, float angle)
            {
                float front = 0.9 * sqrt(saturate(_Age * 1.2));
                float d = r - front;
                float crest = exp(-d * d * 420.0);
                float streaks = ProcNoise(float2(angle * 7.0 + _Seed, r * 3.0 - _Age * 6.0));
                float wake = step(d, 0.0) * saturate(1.0 + d * 3.2) * streaks * 0.45;
                float left = (1.0 - _Age) * (1.0 - _Age);
                float3 color = _Color.rgb * (crest * 2.6 + wake) + crest * crest * 0.9;
                return float4(color * left, crest * left * 0.25) * _Color.a;
            }

            // Crosta escura rachada, com veios que escorrem e borda viva.
            float4 Magma(float2 p, float r, float2 ground)
            {
                float ragged = ProcNoise(ground * 1.6) * 0.65 + ProcNoise(ground * 4.1) * 0.35;
                float edge = r * 1.12 + (ragged - 0.5) * 0.5;
                float mask = 1.0 - smoothstep(0.80, 0.94, edge);
                float2 flow = ground * 1.7 + float2(_Time.y * 0.18, -_Time.y * 0.13);
                float melt = ProcNoise(flow) * 0.6 + ProcNoise(flow * 2.4 + 3.0) * 0.4;
                float vein = 1.0 - smoothstep(0.0, 0.13, abs(melt - 0.5));
                float hot = smoothstep(0.55, 0.85, melt) * saturate(1.2 - r);
                float breath = 0.85 + 0.15 * sin(_Time.y * 5.0 + _Seed);
                float3 color = float3(0.10, 0.025, 0.02);
                color += _Color.rgb * (vein * 1.9 + hot * 1.5) * breath;
                color += float3(1.0, 0.65, 0.2) * vein * hot * 1.2;
                color += _Color.rgb * smoothstep(0.60, 0.86, edge) * 0.9;
                return float4(color, 0.92) * (mask * saturate(_Color.a * 1.2));
            }

            // Placa de gelo com fissuras claras e brilho nas bordas.
            float4 Frost(float2 p, float r, float2 ground)
            {
                float spikes = abs(frac(atan2(p.y, p.x) * 2.86 + _Seed) - 0.5);
                float edge = r * 1.08 + (ProcNoise(ground * 2.2) - 0.5) * 0.34 + spikes * 0.12;
                float mask = 1.0 - smoothstep(0.84, 0.92, edge);
                float crack = 1.0 - smoothstep(0.02, 0.09, Cells(ground * 1.25));
                float cloud = ProcFbm(ground * 0.9);
                float glint = step(0.986, ProcHash(floor(ground * 11.0) + floor(_Time.y * 2.0)));
                float3 color = lerp(_Color.rgb * 0.55, _Color.rgb * 1.02, cloud);
                color = lerp(color, float3(0.95, 1.0, 1.05), crack * 0.85);
                color += _Color.rgb * smoothstep(0.66, 0.90, edge) * 0.5 + glint * 1.2;
                return float4(color, 1.0) * (mask * saturate(_Color.a + 0.12));
            }

            // Círculo que se enche até o golpe. Precisa aparecer na neve e na terra: escurece e brilha.
            float4 Warning(float2 p, float r, float angle)
            {
                float outline = smoothstep(0.90, 0.94, r) * (1.0 - smoothstep(0.97, 1.0, r));
                float filled = 1.0 - smoothstep(_Age - 0.02, _Age, r);
                float sweep = exp(-pow((r - _Age) * 22.0, 2.0));
                float inside = 1.0 - smoothstep(0.96, 1.0, r);
                float dash = 0.75 + 0.25 * step(0.0, sin(angle * 12.0 + _Time.y * 5.0));
                float rush = 0.75 + 0.25 * sin(_Time.y * lerp(8.0, 34.0, _Age));
                float3 color = _Color.rgb * (outline * 2.6 * dash + filled * 0.55 * rush + sweep * 1.3 + 0.10) * inside;
                float cover = (0.16 + filled * 0.24 + outline * 0.6) * inside;
                return float4(color, cover);
            }

            // Anel com braços que giram, para nevasca e couraça.
            float4 Field(float2 p, float r, float angle)
            {
                float turn = angle - _Time.y * 2.6 + r * 3.4;
                float arms = pow(0.5 + 0.5 * sin(turn * 3.0), 3.0);
                float mist = ProcNoise(float2(angle * 3.0 - _Time.y * 2.0, r * 5.0 + _Time.y));
                float rim = exp(-pow((r - 0.9) * 13.0, 2.0));
                float inside = 1.0 - smoothstep(0.93, 1.0, r);
                float body = arms * smoothstep(0.15, 0.85, r) * (0.35 + 0.65 * mist);
                float3 color = _Color.rgb * (rim * 1.5 + body * 0.75) * inside;
                return float4(color, (rim * 0.35 + body * 0.22) * inside) * _Color.a;
            }

            // Riscos de raio saindo do centro.
            float4 Scorch(float2 p, float r, float angle)
            {
                float sum = 0.0;
                for (int i = 0; i < 6; i++)
                {
                    float way = (i + ProcHash(float2(i, _Seed)) * 0.7) * 1.0472;
                    float wobble = (ProcNoise(float2(r * 7.0 + _Seed * 3.0, i * 5.3)) - 0.5) * 0.8;
                    float away = abs(atan2(sin(angle - way - wobble), cos(angle - way - wobble))) * r;
                    float reach = 0.6 + 0.4 * ProcHash(float2(i + 9.0, _Seed));
                    sum += (1.0 - smoothstep(0.006, 0.05, away)) * (1.0 - smoothstep(reach * 0.6, reach, r));
                }
                float core = exp(-r * r * 26.0);
                float left = (1.0 - _Age) * (1.0 - _Age);
                float burn = (1.0 - smoothstep(0.1, 0.75, r)) * (1.0 - _Age) * 0.35;
                return float4(_Color.rgb * (saturate(sum) * 2.6 + core * 2.2) * left, burn) * _Color.a;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 p = input.uv;
                float r = length(p), angle = atan2(p.y, p.x);
                float2 ground = input.positionWS.xz + _Seed;
                float4 color;
                int style = (int)round(_Style);
                if (style == 0) color = Shockwave(p, r, angle);
                else if (style == 1) color = Magma(p, r, ground);
                else if (style == 2) color = Frost(p, r, ground);
                else if (style == 3) color = Warning(p, r, angle);
                else if (style == 4) color = Field(p, r, angle);
                else color = Scorch(p, r, angle);
                // A névoa apaga em vez de pintar: o disco já é translúcido.
                float visible = 1.0;
                #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                    visible = saturate(ComputeFogIntensity(input.fog) + 0.15);
                #endif
                return color * (_Fade * visible);
            }
            ENDHLSL
        }
    }
}
