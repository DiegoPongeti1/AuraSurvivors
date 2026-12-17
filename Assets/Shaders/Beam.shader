// Feixe e esferas de energia (aditivo): o miolo é branco e vai para azul na borda, conforme o
// ângulo da superfície com a câmera; listras correm ao longo do feixe. UV.x vai da origem (0) à
// ponta (1); _Length (metros) mantém as listras no mesmo tamanho em qualquer comprimento.
Shader "AuraSurvivors/Beam"
{
    Properties
    {
        _Core ("Miolo", Color) = (1,1,1,1)
        _Color ("Cor", Color) = (0.35,0.72,1,1)
        _Edge ("Borda", Color) = (0.10,0.35,1,1)
        _Intensity ("Intensidade", Float) = 1.5
        _Length ("Comprimento (m)", Float) = 1
        _Scroll ("Velocidade das listras", Float) = 9
        _Alpha ("Visibilidade", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Procedural.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Core, _Color, _Edge;
                float _Intensity, _Length, _Scroll, _Alpha;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 view = normalize(_WorldSpaceCameraPos - input.positionWS);
                float facing = saturate(abs(dot(normalize(input.normalWS), view)));
                float along = input.uv.x * _Length;
                float streaks = ProcNoise(float2(along * 0.9 - _Time.y * _Scroll, input.uv.y * 7.0))
                              * 0.6 + ProcNoise(float2(along * 2.3 - _Time.y * _Scroll * 1.7, input.uv.y * 13.0)) * 0.4;

                float3 color = _Edge.rgb * pow(facing, 0.6) * 0.7;
                color += _Color.rgb * pow(facing, 1.4) * (0.65 + 0.7 * streaks);
                color += _Core.rgb * pow(facing, 4.0) * 1.3;
                color *= _Intensity * _Alpha;
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
