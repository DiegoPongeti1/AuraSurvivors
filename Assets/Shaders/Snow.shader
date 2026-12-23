// Chão de neve: a cor do vértice dá a região (trilha, vila, margem, serra) e o resto é procedural
// em espaço de mundo: montes macios, ondas de vento, grão fino, rocha nas encostas íngremes,
// cascalho nas trilhas, sombra azulada (luz atravessando a neve) e cristais que cintilam conforme a câmera anda.
Shader "AuraSurvivors/Snow"
{
    Properties
    {
        _BaseColor ("Cor", Color) = (1,1,1,1)
        _ShadeColor ("Cor da sombra (multiplica)", Color) = (0.58,0.66,0.90,1)
        _SkyColor ("Reflexo do ceu", Color) = (0.80,0.88,1,1)
        _RockColor ("Rocha", Color) = (0.40,0.44,0.55,1)
        _RockLight ("Rocha clara", Color) = (0.60,0.64,0.74,1)
        _Relief ("Relevo", Range(0,2)) = 1
        _Sparkle ("Cintilancia", Range(0,3)) = 1.2
        _WindDir ("Direcao do vento (xz)", Vector) = (0.8,0,0.6,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Procedural.hlsl"
            #include "PowerLights.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _ShadeColor, _SkyColor, _RockColor, _RockLight, _WindDir;
                float _Relief, _Sparkle;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 color : TEXCOORD2;
                float fog : TEXCOORD3;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            // Altura do detalhe da neve (em "metros de faz de conta"): montes, ondas de vento e grão.
            float SnowHeight(float2 p, float fine, out float lumps)
            {
                float2 wind = normalize(_WindDir.xz);
                float along = dot(p, wind), across = dot(p, float2(-wind.y, wind.x));
                float drifts = ProcNoise(p * 0.16) * 0.6 + ProcNoise(p * 0.33 + 5.0) * 0.3;
                lumps = ProcFbm(p * 0.75 + 7.3);
                // Ondas que o vento esculpe (sastrugi), só em manchas.
                float ripples = sin(along * 4.6 + across * 0.35 + ProcNoise(p * 0.6) * 6.0);
                float patch = smoothstep(0.42, 0.72, ProcNoise(p * 0.11 + 3.0));
                float grain = ProcNoise(p * 6.5) * 0.035 + ProcNoise(p * 17.0) * 0.012;
                return drifts + lumps * 0.32 + (ripples * 0.045 * patch + grain) * fine;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 positionWS = input.positionWS;
                float2 p = positionWS.xz;
                float3 geometric = normalize(input.normalWS);
                float3 toCamera = _WorldSpaceCameraPos - positionWS;
                float dist = length(toCamera);
                float3 view = toCamera / dist;
                float fine = 1.0 - smoothstep(14.0, 48.0, dist); // detalhe fino some longe (evita chuvisco)

                // Normal perturbada pelo relevo (diferença finita).
                const float e = 0.06;
                float lumps, unused;
                float h = SnowHeight(p, fine, lumps);
                float hx = SnowHeight(p + float2(e, 0), fine, unused);
                float hz = SnowHeight(p + float2(0, e), fine, unused);
                float2 slope = float2(hx - h, hz - h) / e * _Relief;
                float3 normal = normalize(geometric + float3(-slope.x, 0.0, -slope.y) * 0.8);

                // Região pelo vértice; trilha de terra (mais quente que azul) recebe cascalho.
                float3 albedo = _BaseColor.rgb * input.color.rgb;
                float dirt = saturate((input.color.r - input.color.b) * 6.0 + 0.15);
                float pebbles = smoothstep(0.72, 0.8, ProcNoise(p * 7.0 + 11.0)) * fine;
                albedo *= 1.0 - dirt * (pebbles * 0.35 + (ProcNoise(p * 2.3) - 0.5) * 0.25);
                // Manchas de neve fofa (mais clara) e velha (um tico acinzentada).
                float age = ProcNoise(p * 0.05 + 21.0);
                albedo *= lerp(0.94, 1.04, smoothstep(0.3, 0.7, age));

                // Rocha nas encostas íngremes, com estratos; a neve fica por cima nas partes viradas para cima.
                float steep = 1.0 - smoothstep(0.58, 0.8, geometric.y + (ProcNoise(p * 0.4) - 0.5) * 0.25);
                float strata = ProcNoise(float2(positionWS.y * 1.6 + ProcNoise(p * 0.25) * 3.0, dot(p, float2(0.7, 0.7)) * 0.08));
                float3 rock = lerp(_RockColor.rgb, _RockLight.rgb, smoothstep(0.3, 0.8, strata));
                rock *= 0.85 + 0.3 * ProcNoise(p * 3.1 + positionWS.y);
                albedo = lerp(albedo, rock, steep);

                Light light = GetMainLight(TransformWorldToShadowCoord(positionWS));
                float ndl = dot(normal, light.direction);
                float lit = smoothstep(-0.15, 0.45, ndl) * light.shadowAttenuation;
                float3 color = albedo * lerp(_ShadeColor.rgb, float3(1, 1, 1), lit) * lerp(float3(1, 1, 1), light.color, 0.5);
                color += albedo * saturate(normal.y) * 0.07; // luz do céu

                // Nas covinhas a luz atravessa a neve e sai azul.
                float cavity = saturate((lumps - 0.45) * -3.0) * (1.0 - steep);
                color *= lerp(float3(1, 1, 1), float3(0.86, 0.93, 1.06), cavity);

                // Reflexo do céu rasante.
                float fresnel = pow(1.0 - saturate(dot(normal, view)), 4.0) * (1.0 - steep);
                color = lerp(color, _SkyColor.rgb * lerp(0.8, 1.05, lit), fresnel * 0.4);

                // Brilho suave do sol na neve compactada.
                float3 halfway = normalize(light.direction + view);
                color += pow(saturate(dot(normal, halfway)), 48.0) * 0.12 * light.shadowAttenuation * (1.0 - steep);

                // Cristais: cada célula tem um "espelhinho" que só acende num certo ângulo.
                float2 cellPos = p * 11.0;
                float2 cell = floor(cellPos);
                float2 site = ProcHash2(cell) * 0.7 + 0.15;
                float seed = ProcHash(cell + 17.0);
                float facing = frac(seed * 31.0 + dot(view, float3(5.3, 3.1, 4.7)) * 1.4 + dot(light.direction, float3(2.0, 1.0, 1.5)));
                float flash = smoothstep(0.965, 1.0, facing) * smoothstep(0.16, 0.02, length(frac(cellPos) - site));
                float sparkle = flash * _Sparkle * (0.25 + 0.75 * lit) * (1.0 - smoothstep(9.0, 30.0, dist))
                              * (1.0 - steep) * (1.0 - dirt * 0.8);
                color += sparkle * float3(0.95, 0.98, 1.0);

                color += albedo * PowerLights(positionWS, normal);
                color = MixFog(color, input.fog);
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };

            float4 vert(Attributes input) : SV_POSITION
            {
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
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
