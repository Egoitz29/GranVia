// Fogonazos, estelas, humo y tajos. Alfa premultiplicado: con _Additive = 1 solo suma luz, con 0 también tapa.
Shader "GranVia/Arsenal/WeaponFx"
{
    Properties
    {
        _MainTex("Forma", 2D) = "white" {}
        _Intensity("Intensidad", Float) = 1
        _Additive("Aditivo", Range(0, 1)) = 1
        _Lit("Se oscurece de noche", Range(0, 1)) = 0
        _Soft("Metros para fundirse con lo que toca", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Intensity, _Additive, _Lit, _Soft;
            CBUFFER_END
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            struct Attributes { float4 position : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 position : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float depth : TEXCOORD1; };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position.xyz);
                output.color = input.color;
                output.uv = input.uv;
                output.depth = -TransformWorldToView(TransformObjectToWorld(input.position.xyz)).z;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float4 shape = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;
                if (_Soft > 0.0)
                {
                    float scene = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(input.position)), _ZBufferParams);
                    shape.a *= saturate((scene - input.depth) / _Soft);
                }

                float3 light = lerp(1.0, saturate(GetMainLight().color * 0.45 + SampleSH(float3(0, 1, 0)) * 0.8), _Lit);
                return half4(shape.rgb * shape.a * _Intensity * light, shape.a * (1.0 - _Additive));
            }
            ENDHLSL
        }
    }
}
