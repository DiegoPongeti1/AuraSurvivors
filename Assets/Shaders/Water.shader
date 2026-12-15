// Água do lago: cor pela profundidade (uv.x), ondulação, reflexo do céu e espuma na margem.
Shader "AuraSurvivors/Water"
{
    Properties
    {
        _Shallow ("Raso", Color) = (0.16,0.56,0.62,1)
        _Deep ("Fundo", Color) = (0.03,0.20,0.40,1)
        _Sky ("Reflexo", Color) = (0.45,0.46,0.78,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _Shallow, _Deep, _Sky;
            float _Eruption; // global

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float fog : TEXCOORD2; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
                output.fog = ComputeFogFactor(output.positionCS.z);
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
                float depth = input.uv.x; // metros; negativo é terra
                clip(depth);
                float2 p = input.positionWS.xz;
                float t = _Time.y;
                float wave = Noise(p * 0.8 + float2(t * 0.35, t * 0.2)) + Noise(p * 1.9 - float2(t * 0.3, t * 0.45));
                wave *= 0.5;

                float3 view = normalize(_WorldSpaceCameraPos - input.positionWS);
                float fresnel = pow(1.0 - saturate(view.y), 3.0);

                float3 color = lerp(_Shallow.rgb, _Deep.rgb, saturate(depth * 1.6));
                color = lerp(color, _Sky.rgb, saturate(fresnel * 0.45 + (wave - 0.5) * 0.25));
                float glint = Noise(p * 4.2 + float2(-t * 0.6, t * 0.35)) * smoothstep(0.62, 0.76, wave);
                color += float3(0.7, 0.75, 0.8) * smoothstep(0.50, 0.62, glint) * 0.45;            // brilhos
                float foam = 1.0 - smoothstep(0.02, 0.09, depth + (wave - 0.5) * 0.10);
                color = lerp(color, float3(0.75, 0.88, 0.92), foam * 0.55);

                // Na erupção a água reflete o céu em brasa.
                color = lerp(color, color * float3(0.35, 0.2, 0.22) + float3(0.20, 0.03, 0.0) * fresnel, _Eruption);

                float alpha = saturate(0.55 + depth * 0.6 + fresnel * 0.3 + foam * 0.3);
                color = MixFog(color, input.fog);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
