// Pegada na neve: um quadradinho deitado no chão que multiplica a cor da neve por baixo
// (Blend DstColor SrcColor: 0.5 não muda nada, menos escurece, mais clareia).
// O formato da bota é desenhado aqui: sola + calcanhar afundados, ranhuras do solado e a
// borda de neve empurrada para fora. A luz do sol bate de lado e faz sombra dentro da pegada.
// UV: u atravessa o pé (-1..1, espelhado no pé direito), v vai do calcanhar (-1) aos dedos (1).
// Cor do vértice: a = quanto a pegada ainda aparece (a neve vai cobrindo), r = sorteio.
Shader "AuraSurvivors/SnowPrint"
{
    Properties
    {
        _Tint ("Fundo da pegada", Color) = (0.78,0.85,0.98,1)
        _Depth ("Profundidade", Range(0,2)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-60" "IgnoreProjector"="True" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Blend DstColor SrcColor
            ZWrite Off
            ZTest LEqual
            Offset -2, -2
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Procedural.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Depth;
            CBUFFER_END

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
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 forwardWS : TEXCOORD2; // w = -1 no pé direito (u espelhado)
                float2 uv : TEXCOORD3;
                float4 color : TEXCOORD4;
                float fog : TEXCOORD5;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.forwardWS = float4(TransformObjectToWorldDir(input.tangentOS.xyz), input.tangentOS.w);
                output.uv = input.uv;
                output.color = input.color;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            float Ellipse(float2 q, float2 center, float2 radius)
            {
                return (length((q - center) / radius) - 1.0) * min(radius.x, radius.y);
            }

            // Distância (negativa dentro) ao contorno da bota.
            float Boot(float2 q)
            {
                float sole = Ellipse(q, float2(0.06, 0.30), float2(0.80, 0.62));
                float heel = Ellipse(q, float2(-0.02, -0.60), float2(0.66, 0.36));
                float k = 0.18; // junta as duas partes com uma cintura suave
                float h = saturate(0.5 + 0.5 * (heel - sole) / k);
                return lerp(heel, sole, h) - k * h * (1.0 - h);
            }

            // Altura: afundado dentro, ranhuras no solado, borda empurrada para fora com torrões.
            float Height(float2 q, float seed)
            {
                float d = Boot(q);
                float inside = smoothstep(0.02, -0.16, d);
                float tread = (step(0.0, sin(q.y * 23.0 + seed * 6.0)) * 0.5) * smoothstep(-0.12, -0.26, d);
                float crumbs = ProcNoise(q * 9.0 + seed * 40.0);
                float rim = smoothstep(0.30, 0.0, d) * smoothstep(-0.06, 0.04, d) * (0.6 + 0.6 * crumbs);
                return -inside + tread * 0.18 + rim * 0.32;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 q = input.uv;
                float seed = input.color.r;
                float fade = input.color.a;
                q += (float2(ProcNoise(q * 3.0 + seed * 10.0), ProcNoise(q * 3.0 + 5.0 + seed * 10.0)) - 0.5) * 0.08; // contorno torto

                float d = Boot(q);
                if (d > 0.34) return half4(0.5, 0.5, 0.5, 1);

                const float e = 0.025;
                float h = Height(q, seed);
                float gu = (Height(q + float2(e, 0), seed) - h) / e;
                float gv = (Height(q + float2(0, e), seed) - h) / e;

                float3 up = normalize(input.normalWS);
                float3 forward = normalize(input.forwardWS.xyz - up * dot(input.forwardWS.xyz, up));
                float3 right = cross(up, forward) * input.forwardWS.w;
                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float3 l = float3(dot(light.direction, right), dot(light.direction, forward), dot(light.direction, up));

                // u mede meia largura (~6 cm) e v meio comprimento (~15 cm): o declive em u é mais forte.
                float3 n = normalize(float3(-gu * 1.1, -gv * 0.5, 1.0));
                n.xy *= _Depth * fade;
                n = normalize(n);
                float sun = light.shadowAttenuation;
                float flatLight = 0.55 + 0.6 * saturate(l.z) * sun;
                float bent = 0.55 + 0.6 * saturate(dot(n, l)) * sun;
                float3 ratio = bent / flatLight;

                float inside = smoothstep(0.02, -0.16, d);
                float3 tint = lerp(float3(1, 1, 1), _Tint.rgb, inside);
                float3 src = 0.5 * ratio * tint;

                float strength = fade * saturate(1.0 - d / 0.34);
                float distanceFade = 1.0 - smoothstep(30.0, 55.0, length(_WorldSpaceCameraPos - input.positionWS));
                src = lerp(float3(0.5, 0.5, 0.5), src, strength * distanceFade);
                src = MixFogColor(src, float3(0.5, 0.5, 0.5), input.fog); // longe, a névoa apaga a pegada
                return half4(saturate(src), 1);
            }
            ENDHLSL
        }
    }
}
