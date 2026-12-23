// Partícula redonda e suave (fumaça, brasas), com a cor definida pelo sistema de partículas.
Shader "AuraSurvivors/Particle"
{
    Properties
    {
        _Softness ("Suavidade", Float) = 1.6
        _Intensity ("Intensidade (acima de 1 alimenta o bloom)", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destino", Float) = 10
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha [_DstBlend]

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Softness;
                float _DstBlend;
                float _Intensity;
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
                float distance01 = saturate(length(input.uv - 0.5) * 2.0);
                float alpha = pow(1.0 - distance01, _Softness);
                return half4(input.color.rgb * _Intensity, input.color.a * alpha);
            }
            ENDHLSL
        }
    }
}
