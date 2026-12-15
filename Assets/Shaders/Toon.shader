// Sombreamento de desenho animado: duas faixas de luz, luz de borda e contorno.
Shader "AuraSurvivors/Toon"
{
    Properties
    {
        _BaseColor ("Cor", Color) = (1,1,1,1)
        _ShadeColor ("Cor da sombra (multiplica)", Color) = (0.55,0.5,0.65,1)
        _RimColor ("Luz de borda", Color) = (0,0,0,1)
        _EmissionColor ("Emissao", Color) = (0,0,0,1)
        _OutlineColor ("Cor do contorno", Color) = (0.03,0.02,0.05,1)
        _OutlineWidth ("Espessura do contorno", Float) = 0.006
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _ShadeColor;
            float4 _RimColor;
            float4 _EmissionColor;
            float4 _OutlineColor;
            float _OutlineWidth;
        CBUFFER_END
        float _Eruption; // global: escurece junto com o vale, mas menos

        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
        struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1; };
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                Light light = GetMainLight();
                float facing = dot(normal, light.direction);
                float lit = smoothstep(-0.02, 0.06, facing);

                float3 color = _BaseColor.rgb * lerp(_ShadeColor.rgb, float3(1,1,1), lit);
                color += _BaseColor.rgb * smoothstep(0.78, 0.86, facing) * 0.18;

                float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float rim = smoothstep(0.58, 0.72, 1.0 - saturate(dot(normal, view)));
                color += _RimColor.rgb * rim;
                color *= lerp(float3(1,1,1), float3(0.70, 0.52, 0.55), _Eruption);
                color += _EmissionColor.rgb;
                return half4(color, 1);
            }
            ENDHLSL
        }

        // Casca invertida ligeiramente maior que o modelo, desenhada atrás dele.
        Pass
        {
            Name "Outline"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 position = TransformObjectToWorld(input.positionOS.xyz);
                float3 normal = normalize(TransformObjectToWorldNormal(input.normalOS));
                output.positionWS = position + normal * _OutlineWidth;
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = normal;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return half4(_OutlineColor.rgb, 1);
            }
            ENDHLSL
        }
    }
}
