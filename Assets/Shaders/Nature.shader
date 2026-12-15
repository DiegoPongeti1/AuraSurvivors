// Cenário: duas faixas de luz, sombras, névoa, emissão e balanço ao vento.
// A coordenada V da textura diz quanto cada vértice balança; a cor do vértice tinge o chão.
Shader "AuraSurvivors/Nature"
{
    Properties
    {
        _BaseColor ("Cor", Color) = (1,1,1,1)
        _ShadeColor ("Cor da sombra (multiplica)", Color) = (0.45,0.4,0.6,1)
        _EmissionColor ("Emissao", Color) = (0,0,0,1)
        _Wind ("Forca do vento", Float) = 0
        _Pulse ("Pulsacao da emissao", Float) = 0
        _UseVertexColor ("Usar cor do vertice", Float) = 0
        _FogAmount ("Quanto a nevoa afeta", Range(0,1)) = 1
        [Enum(Off,0,Back,2)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull [_Cull]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _ShadeColor;
            float4 _EmissionColor;
            float _Wind;
            float _Pulse;
            float _UseVertexColor;
            float _FogAmount;
            float _Cull;
        CBUFFER_END

        float4 _SeeThroughTarget; // global: peito do personagem; w = 1 quando ativo
        float _Eruption; // global: escurece o vale quando o vulcao entra em furia

        float3 WindWS(float3 positionWS, float weight)
        {
            float phase = _Time.y * 1.7 + positionWS.x * 0.23 + positionWS.z * 0.31;
            float sway = sin(phase) + 0.35 * sin(phase * 2.7 + 1.3);
            positionWS.xz += float2(1.0, 0.6) * sway * weight * _Wind;
            return positionWS;
        }
        ENDHLSL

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

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; };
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
                float3 positionWS = WindWS(TransformObjectToWorld(input.positionOS.xyz), input.uv.y);
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = _UseVertexColor > 0.5 ? input.color : float4(1,1,1,1);
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            // Recorta, em pontilhado, o que está entre a câmera e o personagem (menos o chão).
            void SeeThrough(float3 positionWS, float2 pixel)
            {
                if (_SeeThroughTarget.w < 0.5 || _UseVertexColor > 0.5) return;
                float3 toTarget = _SeeThroughTarget.xyz - _WorldSpaceCameraPos;
                float distanceToTarget = length(toTarget);
                float3 direction = toTarget / distanceToTarget;
                float3 fromCamera = positionWS - _WorldSpaceCameraPos;
                float along = dot(fromCamera, direction);
                if (along <= 0.0 || along > distanceToTarget - 0.9) return;
                float keep = smoothstep(0.9, 2.1, length(fromCamera - direction * along));
                float noise = frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
                clip(keep + 0.18 - noise);
            }

            half4 frag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                SeeThrough(input.positionWS, input.positionCS.xy);
                float3 normal = normalize(input.normalWS);
                normal *= IS_FRONT_VFACE(face, 1.0, -1.0);
                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float lit = smoothstep(-0.05, 0.12, dot(normal, light.direction)) * light.shadowAttenuation;

                float3 albedo = _BaseColor.rgb * input.color.rgb;
                float3 color = albedo * lerp(_ShadeColor.rgb, float3(1,1,1), lit) * lerp(float3(1,1,1), light.color, 0.5);
                color += albedo * saturate(normal.y) * 0.08; // luz do céu

                float flicker = 1.0 + _Pulse * (sin(_Time.y * 2.3 + input.positionWS.y * 0.35 + input.positionWS.x * 0.2)
                                              + 0.5 * sin(_Time.y * 5.1 + input.positionWS.z * 0.45));
                color *= lerp(float3(1,1,1), float3(0.42, 0.25, 0.29), _Eruption);
                color += _EmissionColor.rgb * flicker * (1.0 + _Eruption * 0.8);
                color = lerp(color, MixFog(color, input.fog), _FogAmount);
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };

            float4 vert(Attributes input) : SV_POSITION
            {
                float3 positionWS = WindWS(TransformObjectToWorld(input.positionOS.xyz), input.uv.y);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return positionCS;
            }

            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
