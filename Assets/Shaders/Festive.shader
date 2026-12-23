// Peças do mapa de Natal: duas faixas de luz, cor por vértice (sombra pintada no modelo), brilho
// especular em faixa (bolas, gelo, fitas), luz de borda e emissão que pisca com fase própria.
// UV.x = fase do pisca-pisca (0..1); UV.y = quanto o vértice balança no vento.
Shader "AuraSurvivors/Festive"
{
    Properties
    {
        _BaseColor ("Cor", Color) = (1,1,1,1)
        _ShadeColor ("Cor da sombra (multiplica)", Color) = (0.45,0.5,0.7,1)
        _EmissionColor ("Emissao", Color) = (0,0,0,1)
        _RimColor ("Luz de borda", Color) = (0,0,0,1)
        _Gloss ("Brilho", Range(0,1)) = 0
        _Wind ("Forca do vento", Float) = 0
        _Pulse ("Pisca-pisca", Float) = 0
        _FogAmount ("Quanto a nevoa afeta", Range(0,1)) = 1
        [Enum(Nenhum,0,Pedra,1,Madeira,2,Neve,3,Gelo,4)] _Detail ("Detalhe", Float) = 0
        _DetailStrength ("Forca do detalhe", Range(0,2)) = 1
        [Enum(Off,0,Back,2)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull [_Cull]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _ShadeColor;
            float4 _EmissionColor;
            float4 _RimColor;
            float _Gloss;
            float _Wind;
            float _Pulse;
            float _FogAmount;
            float _Cull;
            float _Detail;
            float _DetailStrength;
        CBUFFER_END

        float4 _SeeThroughTarget; // global: peito do personagem; w = 1 quando ativo

        float3 WindWS(float3 positionWS, float weight)
        {
            float phase = _Time.y * 1.4 + positionWS.x * 0.23 + positionWS.z * 0.31;
            float sway = sin(phase) + 0.35 * sin(phase * 2.7 + 1.3);
            positionWS.xz += float2(1.0, 0.6) * sway * weight * _Wind;
            return positionWS;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Procedural.hlsl"
            #include "PowerLights.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 color : TEXCOORD2;
                float fog : TEXCOORD3;
                float phase : TEXCOORD4;
                float3 restWS : TEXCOORD5; // posição sem o vento: o desenho do detalhe não escorrega
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 restWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 positionWS = WindWS(restWS, input.uv.y);
                output.positionWS = positionWS;
                output.restWS = restWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                output.fog = ComputeFogFactor(output.positionCS.z);
                output.phase = input.uv.x;
                return output;
            }

            // Recorta, em pontilhado, o que está entre a câmera e o personagem.
            void SeeThrough(float3 positionWS, float2 pixel)
            {
                // O que está rente ao chão não tapa ninguém.
                if (_SeeThroughTarget.w < 0.5 || positionWS.y < _SeeThroughTarget.y - 0.9) return;
                float3 toTarget = _SeeThroughTarget.xyz - _WorldSpaceCameraPos;
                float distanceToTarget = length(toTarget);
                float3 direction = toTarget / distanceToTarget;
                float3 fromCamera = positionWS - _WorldSpaceCameraPos;
                float along = dot(fromCamera, direction);
                if (along <= 0.0 || along > distanceToTarget - 0.9) return;
                float keep = smoothstep(0.9, 2.1, length(fromCamera - direction * along));
                float noise = frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
                clip(keep + 0.18 - noise);
            }

            // Textura procedural pelo tipo de material. Devolve quanto multiplicar a cor (x)
            // e quanto de cintilância/veio claro somar (y).
            float2 Detail(float3 p, float3 normal, float dist)
            {
                int kind = (int)round(_Detail);
                float near = 1.0 - smoothstep(18.0, 55.0, dist);
                if (kind == 1) // pedra: grão, manchas de líquen frio e furinhos
                {
                    float grain = ProcFbm3(p * 1.7);
                    float speck = ProcNoise3(p * 14.0);
                    float pits = smoothstep(0.78, 0.9, speck) * near;
                    float blotch = smoothstep(0.45, 0.75, ProcNoise3(p * 0.45 + 9.0));
                    return float2(lerp(0.80, 1.12, grain) * (1.0 - pits * 0.3) * lerp(1.0, 0.9, blotch), 0.0);
                }
                if (kind == 2) // madeira: linhas de veio (curvas de nível de um ruído esticado) e nós
                {
                    float n = ProcFbm3(p * float3(1.3, 0.35, 1.3)) * 9.0 + ProcNoise3(p * 0.8) * 2.0;
                    float stripe = smoothstep(0.0, 0.18, frac(n)) * smoothstep(1.0, 0.6, frac(n));
                    float fiber = ProcNoise3(p * float3(24.0, 3.0, 24.0));
                    return float2(lerp(0.78, 1.06, stripe) * lerp(0.92, 1.05, fiber * near + (1.0 - near) * 0.5), 0.0);
                }
                if (kind == 3) // neve: grão leve e cristais que piscam
                {
                    float grain = ProcNoise3(p * 6.0);
                    float3 cell = floor(p * 10.0);
                    float facing = frac(ProcHash3(cell) * 31.0 + dot(normalize(_WorldSpaceCameraPos - p), float3(5.3, 3.1, 4.7)) * 1.4);
                    float flash = smoothstep(0.975, 1.0, facing) * (1.0 - smoothstep(8.0, 26.0, dist));
                    return float2(lerp(0.95, 1.03, grain), flash * 0.9);
                }
                if (kind == 4) // gelo: névoa interna e veios brancos
                {
                    float cloud = ProcFbm3(p * 0.9);
                    float vein = ProcFbm3(p * 2.2 + 4.0);
                    float streak = (1.0 - smoothstep(0.0, 0.05, abs(vein - 0.5))) * near;
                    return float2(lerp(0.86, 1.08, cloud), streak * 0.28);
                }
                return float2(1.0, 0.0);
            }

            half4 frag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                SeeThrough(input.positionWS, input.positionCS.xy);
                float3 normal = normalize(input.normalWS);
                normal *= IS_FRONT_VFACE(face, 1.0, -1.0);
                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float3 view = normalize(_WorldSpaceCameraPos - input.positionWS);
                float lit = smoothstep(-0.05, 0.12, dot(normal, light.direction)) * light.shadowAttenuation;

                float3 albedo = _BaseColor.rgb * input.color.rgb;
                float2 detail = Detail(input.restWS, normal, length(_WorldSpaceCameraPos - input.positionWS));
                albedo *= lerp(1.0, detail.x, _DetailStrength);
                float3 color = albedo * lerp(_ShadeColor.rgb, float3(1,1,1), lit) * lerp(float3(1,1,1), light.color, 0.5);
                color += albedo * saturate(normal.y) * 0.10; // luz do céu

                // Reflexo da luz em faixa dura: o ponto branco das bolas e o brilho do gelo.
                float3 halfway = normalize(light.direction + view);
                float spec = smoothstep(0.90, 0.93, dot(normal, halfway)) * _Gloss * (0.35 + 0.65 * lit);
                color += spec * lerp(float3(1,1,1), light.color, 0.3) * 0.9;

                float rim = smoothstep(0.55, 0.85, 1.0 - saturate(dot(normal, view)));
                color += _RimColor.rgb * rim * (0.4 + 0.6 * lit);
                color += detail.y * _DetailStrength * (0.3 + 0.7 * lit);

                // Cada lâmpada pisca no seu tempo; _Pulse 0 deixa a emissão fixa.
                float blink = 0.5 + 0.5 * sin(_Time.y * 3.1 + input.phase * 6.2832);
                blink = lerp(1.0, 0.25 + 1.1 * blink * blink, saturate(_Pulse));
                color += _EmissionColor.rgb * blink;
                color += albedo * PowerLights(input.positionWS, normal);
                color = lerp(color, MixFog(color, input.fog), _FogAmount);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };

            float4 vert(Attributes input) : SV_POSITION
            {
                float3 positionWS = WindWS(TransformObjectToWorld(input.positionOS.xyz), input.uv.y);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return positionCS;
            }

            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
