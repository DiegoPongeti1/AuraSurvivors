// Poça de lava: crosta escura, veios incandescentes que escorrem e borda irregular.
Shader "AuraSurvivors/Lava"
{
    Properties
    {
        _Fade ("Calor restante", Range(0,1)) = 1
        _Seed ("Semente", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        Offset -1, -1
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _Fade, _Seed;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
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
                float2 ground = input.positionWS.xz + _Seed;
                float ragged = Noise(ground * 1.3) * 0.65 + Noise(ground * 3.4) * 0.35;
                float edge = length(input.uv) + (ragged - 0.5) * 0.85;
                float alpha = 1.0 - smoothstep(0.80, 0.90, edge);
                clip(alpha - 0.01);

                float2 flow = ground * 1.9 + float2(_Time.y * 0.22, -_Time.y * 0.16);
                float melt = Noise(flow) * 0.65 + Noise(flow * 2.3 - _Time.y * 0.3) * 0.35;
                float vein = 1.0 - smoothstep(0.02, 0.16, abs(melt - 0.52));
                float core = saturate(1.0 - edge * 1.3);

                float3 crust = float3(0.09, 0.015, 0.01);
                float3 color = lerp(crust, float3(0.85, 0.12, 0.01), smoothstep(0.34, 0.62, melt) * 0.8);
                color = lerp(color, float3(1.25, 0.55, 0.03), vein);
                color = lerp(color, float3(1.3, 1.0, 0.3), core * smoothstep(0.45, 0.75, melt));
                color += float3(0.9, 0.2, 0.0) * smoothstep(0.62, 0.82, edge) * 0.7; // borda viva
                color = lerp(crust, color, saturate(_Fade * 1.4));                    // esfria
                return half4(color, alpha * saturate(_Fade * 3.0));
            }
            ENDHLSL
        }
    }
}
