// Sombreamento de desenho animado: duas faixas de luz, luz de borda e contorno.
// Textura, brilho, sombra pintada nos vértices e contorno liso são opcionais (desligados por padrão).
Shader "AuraSurvivors/Toon"
{
    Properties
    {
        _BaseColor ("Cor", Color) = (1,1,1,1)
        _BaseMap ("Textura", 2D) = "white" {}
        _ShadeColor ("Cor da sombra (multiplica)", Color) = (0.55,0.5,0.65,1)
        _RimColor ("Luz de borda", Color) = (0,0,0,1)
        _GlossColor ("Brilho", Color) = (0,0,0,1)
        _EmissionColor ("Emissao", Color) = (0,0,0,1)
        _OutlineColor ("Cor do contorno", Color) = (0.03,0.02,0.05,1)
        _OutlineWidth ("Espessura do contorno", Float) = 0.006
        _VertexShade ("Sombra das dobras (vermelho do vertice)", Float) = 0
        _SmoothOutline ("Contorno pelas tangentes", Float) = 0
        _Recolor ("Recolorir (cabelo dourado)", Range(0,1)) = 0
        _RecolorTint ("Cor nova", Color) = (1,0.86,0.25,1)
        _RecolorShade ("Sombra da cor nova", Color) = (0.95,0.60,0.28,1)
        _RecolorGlow ("Brilho da cor nova", Color) = (0.30,0.20,0.02,1)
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
            float4 _GlossColor;
            float4 _EmissionColor;
            float4 _OutlineColor;
            float _OutlineWidth;
            float _VertexShade;
            float _SmoothOutline;
            float _Recolor;
            float4 _RecolorTint;
            float4 _RecolorShade;
            float4 _RecolorGlow;
        CBUFFER_END
        float _Eruption; // global: escurece junto com o vale, mas menos

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0;
            float4 color : COLOR;
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 normalWS : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            float2 uv : TEXCOORD2;
            float fold : TEXCOORD3;
        };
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
                output.uv = input.uv;
                output.fold = input.color.r * _VertexShade;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                Light light = GetMainLight();
                float facing = dot(normal, light.direction);
                float lit = smoothstep(-0.02, 0.06, facing);

                float3 base = _BaseColor.rgb * SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                // Transformação: troca a cor mantendo o desenho dos fios (pela luminância da textura).
                float luma = dot(base, float3(0.299, 0.587, 0.114));
                float strands = saturate(0.55 + (luma - 0.45) * 1.1);
                base = lerp(base, _RecolorTint.rgb * strands, _Recolor);
                float3 shade = lerp(_ShadeColor.rgb, _RecolorShade.rgb, _Recolor);
                float3 color = base * lerp(shade, float3(1,1,1), lit);
                color += base * smoothstep(0.78, 0.86, facing) * 0.18;
                color = lerp(color, base * shade * 0.85, saturate(input.fold));

                float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float rim = smoothstep(0.58, 0.72, 1.0 - saturate(dot(normal, view)));
                color += _RimColor.rgb * rim;
                float3 halfway = normalize(light.direction + view);
                color += _GlossColor.rgb * smoothstep(0.93, 0.97, dot(normal, halfway)) * lit;
                color *= lerp(float3(1,1,1), float3(0.70, 0.52, 0.55), _Eruption);
                color += _EmissionColor.rgb;
                color += _RecolorGlow.rgb * _Recolor * (0.8 + 0.2 * sin(_Time.y * 9.0));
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
                Varyings output = (Varyings)0;
                float3 position = TransformObjectToWorld(input.positionOS.xyz);
                // Nas quinas vivas a normal se divide e o contorno abriria; a tangente guarda a normal lisa.
                float3 outward = _SmoothOutline > 0.5 ? input.tangentOS.xyz : input.normalOS;
                float3 normal = normalize(TransformObjectToWorldNormal(outward));
                output.positionWS = position + normal * _OutlineWidth;
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = normal;
                // Sem contorno, a casca fica dentro do modelo e não pode aparecer por cima dele.
                if (_OutlineWidth <= 0) output.positionCS = float4(0, 0, 0, 0);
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
