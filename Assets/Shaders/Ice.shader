// Lago congelado: placas de gelo (células de Voronoi em escala de mundo) com rachaduras brancas,
// azul mais fundo no meio das placas, bolhas presas, reflexo do céu pelo ângulo e cintilância.
// A cor do vértice escurece/clareia por região (o modelo grava neve na margem, por exemplo).
Shader "AuraSurvivors/Ice"
{
    Properties
    {
        _Light ("Gelo claro", Color) = (0.72,0.90,0.97,1)
        _Deep ("Gelo fundo", Color) = (0.20,0.52,0.72,1)
        _Crack ("Rachadura", Color) = (0.93,0.98,1,1)
        _Sky ("Reflexo", Color) = (0.80,0.88,1,1)
        _Scale ("Tamanho das placas (m)", Float) = 6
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
            #include "PowerLights.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Light, _Deep, _Crack, _Sky;
                float _Scale;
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

            float2 Hash2(float2 p)
            {
                p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return frac(sin(p) * 43758.5453);
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(41.3, 289.1))) * 15731.743); }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1,0)), f.x), lerp(Hash(i + float2(0,1)), Hash(i + float2(1,1)), f.x), f.y);
            }

            // Distância até a borda da célula mais próxima (F2 - F1) e o centro da célula.
            float3 Voronoi(float2 p)
            {
                float2 cell = floor(p), local = frac(p);
                float best = 8.0, second = 8.0;
                float2 id = 0;
                for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 offset = float2(x, y);
                        float2 site = offset + Hash2(cell + offset) * 0.85 + 0.075;
                        float d = length(site - local);
                        if (d < best) { second = best; best = d; id = cell + offset; }
                        else if (d < second) second = d;
                    }
                return float3(second - best, Hash(id), best);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 p = input.positionWS.xz / _Scale;
                // Rachaduras tortas: o ponto é empurrado por ruído antes do Voronoi.
                float2 warp = float2(Noise(p * 1.7), Noise(p * 1.7 + 9.1)) - 0.5;
                float3 big = Voronoi(p + warp * 0.55);
                float3 small = Voronoi(p * 2.6 + warp);

                float plate = big.y;
                float3 ice = lerp(_Deep.rgb, _Light.rgb, saturate(0.25 + big.z * 0.9 + plate * 0.35));
                ice = lerp(ice, _Light.rgb * 1.05, smoothstep(0.55, 0.8, Noise(p * 6.0)) * 0.35); // véus brancos
                // Bolhas presas no gelo.
                float bubbles = smoothstep(0.92, 0.97, Noise(input.positionWS.xz * 3.1)) * 0.5;
                ice = lerp(ice, _Crack.rgb, bubbles);

                float crack = 1.0 - smoothstep(0.02, 0.07, big.x);
                float hair = (1.0 - smoothstep(0.01, 0.035, small.x)) * 0.55 * Noise(p * 3.0 + 4.0);
                ice = lerp(ice, _Crack.rgb, saturate(crack + hair));
                // Sombra fina ao lado da rachadura (dá profundidade).
                ice *= 1.0 - (smoothstep(0.07, 0.11, big.x) - smoothstep(0.11, 0.2, big.x)) * 0.18;
                // Pó de neve que o vento arrasta sobre o gelo, em faixas compridas.
                float2 wind = normalize(float2(0.8, 0.6));
                float2 xz = input.positionWS.xz;
                float2 streak = float2(dot(xz, wind) * 0.07, dot(xz, float2(-wind.y, wind.x)) * 0.42);
                float dust = smoothstep(0.58, 0.86, Noise(streak * 2.2) * 0.6 + Noise(xz * 0.35 + 7.0) * 0.4);
                dust *= 0.55 + 0.45 * Noise(xz * 4.0);
                ice = lerp(ice, float3(0.93, 0.96, 1.0), dust * 0.8);

                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float3 normal = normalize(input.normalWS);
                float3 view = normalize(_WorldSpaceCameraPos - input.positionWS);
                float shade = lerp(0.62, 1.0, light.shadowAttenuation);
                float3 color = ice * input.color.rgb * shade * lerp(float3(1,1,1), light.color, 0.35);

                float fresnel = pow(1.0 - saturate(dot(normal, view)), 4.0);
                color = lerp(color, _Sky.rgb, fresnel * 0.55);
                float3 halfway = normalize(light.direction + view);
                float glint = smoothstep(0.985, 0.995, dot(normal, halfway)) * light.shadowAttenuation;
                float sparkle = step(0.995, Hash(floor(input.positionWS.xz * 9.0) + floor(_Time.y * 2.0))) * 0.8;
                color += (glint * 0.5 + sparkle * fresnel) * float3(1,1,1);

                color += ice * PowerLights(input.positionWS, normal);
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
            float4 vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
