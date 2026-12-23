// Cristal facetado: cada face pega a luz de um jeito, a borda acende e o miolo tem luz própria.
Shader "AuraSurvivors/Gem"
{
    Properties
    {
        _Color ("Cor", Color) = (0.3,0.8,1,1)
        _Glow ("Luz propria", Range(0,3)) = 0.8
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        Pass
        {
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Glow;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float height : TEXCOORD2;
                float fog : TEXCOORD3;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.height = input.positionOS.y;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                float3 view = normalize(_WorldSpaceCameraPos - input.positionWS);
                Light light = GetMainLight();
                float facing = saturate(dot(normal, view));
                float lit = saturate(dot(normal, light.direction) * 0.5 + 0.5);

                float3 color = _Color.rgb * lerp(0.30, 1.0, lit * lit);
                color += _Color.rgb * _Glow * (0.35 + 0.65 * facing * facing); // o miolo aparece de frente
                color += (_Color.rgb + 0.25) * pow(1.0 - facing, 3.0) * 0.9;   // borda acesa
                float flash = pow(saturate(dot(reflect(-view, normal), light.direction)), 18.0);
                color += flash * 1.4;
                color += _Color.rgb * smoothstep(0.4, 1.4, input.height) * 0.35; // ponta mais clara
                return half4(MixFog(color, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
