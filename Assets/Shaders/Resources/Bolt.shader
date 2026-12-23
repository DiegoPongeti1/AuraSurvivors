// Fita de energia para raios, rastros e bastões: miolo quase branco e claridade colorida em volta.
Shader "AuraSurvivors/Bolt"
{
    Properties
    {
        _Intensity ("Intensidade do miolo (alimenta o bloom)", Float) = 2.6
        _Core ("Finura do miolo", Float) = 9
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        Blend One One

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
                float _Core;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float middle = 1.0 - saturate(abs(input.uv.y - 0.5) * 2.0);
                float core = pow(middle, _Core) + 0.35 * pow(middle, _Core * 0.45);
                float glow = middle * middle * 0.45;
                float3 tint = input.color.rgb;
                float3 color = tint * glow + lerp(tint, float3(1, 1, 1), 0.55) * core * _Intensity;
                return half4(color * input.color.a, 1);
            }
            ENDHLSL
        }
    }
}
