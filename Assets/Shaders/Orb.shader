// Orbe de energia: miolo claro com redemoinhos e, em volta, um halo difuso.
Shader "AuraSurvivors/Orb"
{
    Properties
    {
        _Color ("Cor", Color) = (0.3,1,0.9,1)
        _Halo ("E o halo", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destino", Float) = 10
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Back
        ZWrite Off
        Blend SrcAlpha [_DstBlend]

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _Color;
            float _Halo;
            float _DstBlend;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 local : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.local = input.positionOS.xyz;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 view = normalize(_WorldSpaceCameraPos - input.positionWS);
                float facing = saturate(dot(normalize(input.normalWS), view));
                if (_Halo > 0.5) return half4(_Color.rgb * 1.25, pow(facing, 2.6) * 0.6 * _Color.a);

                float3 p = input.local * 13.0;
                float swirl = sin(p.x + _Time.y * 11.0 + sin(p.y)) * sin(p.y - _Time.y * 8.0 + sin(p.z))
                            * sin(p.z + _Time.y * 9.0);
                float3 color = lerp(_Color.rgb, float3(1.0, 0.98, 0.9), pow(facing, 2.2) * 0.85);
                color += _Color.rgb * swirl * 0.7;
                return half4(color * 1.7, saturate(0.75 + 0.25 * facing + swirl * 0.3)); // HDR: o bloom pega
            }
            ENDHLSL
        }
    }
}
