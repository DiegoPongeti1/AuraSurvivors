// Céu de entardecer: gradiente, halo na direção do vulcão, nuvens de cinza e estrelas.
Shader "AuraSurvivors/Sky"
{
    Properties
    {
        _Horizon ("Horizonte", Color) = (0.95,0.45,0.22,1)
        _Middle ("Meio", Color) = (0.38,0.17,0.36,1)
        _Top ("Alto", Color) = (0.05,0.05,0.16,1)
        _Glow ("Halo do vulcao", Color) = (1,0.35,0.08,1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _Horizon, _Middle, _Top, _Glow;
            float _Eruption; // global: 0 vale calmo, 1 vulcao em furia

            struct Varyings { float4 positionCS : SV_POSITION; float3 direction : TEXCOORD0; };

            Varyings vert(float4 positionOS : POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS.xyz);
                output.direction = positionOS.xyz;
                return output;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1,0)), f.x),
                            lerp(Hash(i + float2(0,1)), Hash(i + float2(1,1)), f.x), f.y);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 d = normalize(input.direction);
                float h = saturate(d.y);
                float e = _Eruption;
                float3 horizon = lerp(_Horizon.rgb, float3(0.13, 0.016, 0.01), e);
                float3 color = lerp(horizon, lerp(_Middle.rgb, float3(0.028, 0.006, 0.012), e), smoothstep(0.0, 0.18, h));
                color = lerp(color, lerp(_Top.rgb, float3(0.008, 0.004, 0.008), e), smoothstep(0.14, 0.55, h));

                float toVolcano = saturate(dot(d, normalize(float3(0, 0.28, 1))));
                float flicker = 1.0 + 0.18 * sin(_Time.y * 9.0) * sin(_Time.y * 4.3);
                color += _Glow.rgb * pow(toVolcano, lerp(9.0, 45.0, e)) * lerp(0.55, 0.5 * flicker, e);

                float2 cloudUv = d.xz / (d.y + 0.18) * 2.2 + float2(_Time.y * 0.012, 0) + e * float2(0, -_Time.y * 0.07);
                float cloud = Noise(cloudUv) * 0.6 + Noise(cloudUv * 2.7) * 0.3 + Noise(cloudUv * 6.1) * 0.1;
                float cover = smoothstep(0.52, 0.80, cloud) * smoothstep(0.02, 0.20, h) * (1.0 - smoothstep(0.45, 0.8, h));
                // Na erupcao, um teto de cinzas toma o ceu todo.
                cover = lerp(cover, smoothstep(0.30, 0.66, cloud) * smoothstep(0.0, 0.10, h), e);
                float3 ash = lerp(float3(0.13, 0.07, 0.12), float3(0.025, 0.012, 0.016), e);
                float3 cloudColor = lerp(ash, _Glow.rgb * 0.5, pow(toVolcano, lerp(4.0, 28.0, e)));
                color = lerp(color, cloudColor, cover * lerp(0.75, 0.92, e));

                float2 cell = floor(d.xz / (d.y + 0.3) * 220.0);
                float star = step(0.9965, Hash(cell)) * smoothstep(0.28, 0.6, h) * (1.0 - cover);
                color += star * 0.7 * (1.0 - e);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
