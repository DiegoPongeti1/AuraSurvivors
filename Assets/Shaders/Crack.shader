// Rachadura no chão: fenda escura com o miolo aceso na cor da aura.
// Na textura, R é a fenda e G é o miolo.
Shader "AuraSurvivors/Crack"
{
    Properties
    {
        _MainTex ("Fenda", 2D) = "black" {}
        _Dark ("Cor da fenda", Color) = (0.13,0.075,0.05,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        Offset -2, -2
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _Dark;
            float4 _Glow; // por rachadura: rgb = brilho (já apagando), a = opacidade

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float4 crack = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                float3 color = _Dark.rgb + _Glow.rgb * crack.g * 1.6;
                color = MixFog(color, input.fog);
                return half4(color, crack.r * _Glow.a * (0.72 + 0.28 * crack.g));
            }
            ENDHLSL
        }
    }
}
